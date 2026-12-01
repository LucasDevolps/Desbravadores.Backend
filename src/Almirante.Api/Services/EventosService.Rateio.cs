using System.Text.Json;
using Almirante.Api.Dtos;
using Almirante.Api.Entities;
using Almirante.Api.Infrastructure;
using Almirante.Api.Validation.Usuarios;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace Almirante.Api.Services;

// Rateio por item (issue #250), ajustes individuais, adicionais exclusivos e visitantes (issue #251), recebimentos por item (issue #252),
// despesas ligadas ao evento (issue #253) e indicadores conciliados (issue #254).
public sealed partial class EventosService
{
    public const string MotivoRemocaoComRecebimento = "EVENTO_PARTICIPANTE_COM_RECEBIMENTO";

    // Estado completo de um ou mais eventos, carregado de uma vez; rastreado nas alterações e sem rastreio nas consultas.
    internal sealed class EstadoEvento
    {
        public required Evento Evento { get; init; }
        public List<EventoItemCusto> Itens { get; } = [];
        public List<EventoMembro> Participantes { get; } = [];
        public List<EventoParcela> Parcelas { get; } = [];
        public List<EventoExtra> Extras { get; } = [];
        public List<Lancamento> Cobrancas { get; } = [];
        public List<Lancamento> Devolucoes { get; } = [];
        public List<Lancamento> Despesas { get; } = [];
        public List<MovimentacaoCaixa> Movimentos { get; } = [];
        public List<MovimentacaoItem> Distribuicoes { get; } = [];
        public Dictionary<Guid, string> Nomes { get; } = [];

        public static Guid Pessoa(EventoMembro p) => p.MembroId ?? p.VisitanteId!.Value;

        public Guid PessoaDoParticipante(Guid participanteId) => Pessoa(Participantes.First(p => p.Id == participanteId));

        public IEnumerable<EventoMembro> Ativos => Participantes.Where(p => p.Ativo);

        public List<MovimentoQuitacao> MovimentosAtivos(Guid lancamentoId) => Movimentos
            .Where(m => m.LancamentoId == lancamentoId && m.Ativo)
            .Select(m => new MovimentoQuitacao(m.Data, m.RegistradoEmUtc, m.Valor)).ToList();

        // Com movimentações, vale a soma das ativas; sem nenhuma (registro anterior à migração), vale o valor pago gravado no lançamento.
        public decimal Recebido(Lancamento l) => Movimentos.Any(m => m.LancamentoId == l.Id)
            ? Movimentos.Where(m => m.LancamentoId == l.Id && m.Ativo).Sum(m => m.Valor)
            : l.ValorPago ?? 0m;

        public decimal EmDevolucao(Guid cobrancaId) => Devolucoes.Where(d => d.LancamentoOrigemId == cobrancaId).Sum(d => d.Valor);

        public decimal Distribuido(Guid? parcelaId, Guid? extraId)
        {
            var ativos = Movimentos.Where(m => m.Ativo).Select(m => m.Id).ToHashSet();
            return Distribuicoes.Where(d => ativos.Contains(d.MovimentacaoId) && d.ParcelaId == parcelaId && d.ExtraId == extraId).Sum(d => d.Valor);
        }

        public Lancamento? CobrancaDe(EventoMembro p) => p.LancamentoId is { } id ? Cobrancas.FirstOrDefault(c => c.Id == id && c.Ativo) : null;

        public string? NomeDe(EventoMembro p) => Nomes.GetValueOrDefault(Pessoa(p));
    }

    private async Task<Dictionary<Guid, EstadoEvento>> CarregarEstadosAsync(IReadOnlyCollection<Evento> eventos, bool rastrear, CancellationToken ct)
    {
        IQueryable<T> Q<T>(IQueryable<T> q) where T : class => rastrear ? q : q.AsNoTracking();
        var ids = eventos.Select(e => e.Id).ToList();
        var estados = eventos.ToDictionary(e => e.Id, e => new EstadoEvento { Evento = e });
        if (ids.Count == 0)
        {
            return estados;
        }

        foreach (var i in await Q(db.EventosItensCusto).Where(i => i.Ativo && ids.Contains(i.EventoId)).OrderBy(i => i.Ordem).ToListAsync(ct))
        {
            estados[i.EventoId].Itens.Add(i);
        }

        foreach (var p in await Q(db.EventosMembros).Where(m => m.Ativo && ids.Contains(m.EventoId)).ToListAsync(ct))
        {
            estados[p.EventoId].Participantes.Add(p);
        }

        foreach (var p in await Q(db.EventosParcelas).Where(p => p.Ativo && ids.Contains(p.EventoId)).ToListAsync(ct))
        {
            estados[p.EventoId].Parcelas.Add(p);
        }

        foreach (var e in await Q(db.EventosExtras).Where(e => e.Ativo && ids.Contains(e.EventoId)).OrderBy(e => e.CriadoEmUtc).ThenBy(e => e.Id).ToListAsync(ct))
        {
            estados[e.EventoId].Extras.Add(e);
        }

        var lancamentos = await Q(db.Lancamentos)
            .Where(l => l.Ativo && ((l.EventoId != null && ids.Contains(l.EventoId.Value)) || (l.DespesaEventoId != null && ids.Contains(l.DespesaEventoId.Value))))
            .ToListAsync(ct);
        foreach (var l in lancamentos)
        {
            if (l.DespesaEventoId is { } despesaEventoId)
            {
                estados[despesaEventoId].Despesas.Add(l);
            }
            else if (l.LancamentoOrigemId is not null)
            {
                estados[l.EventoId!.Value].Devolucoes.Add(l);
            }
            else if (l.TipoFluxo == TipoFluxoLancamento.Entrada)
            {
                estados[l.EventoId!.Value].Cobrancas.Add(l);
            }
        }

        var porLancamento = lancamentos.ToDictionary(l => l.Id, l => l.DespesaEventoId ?? l.EventoId!.Value);
        var lancamentoIds = porLancamento.Keys.ToList();
        var movimentos = lancamentoIds.Count == 0 ? [] : await Q(db.MovimentacoesCaixa).Where(m => lancamentoIds.Contains(m.LancamentoId)).ToListAsync(ct);
        foreach (var m in movimentos)
        {
            estados[porLancamento[m.LancamentoId]].Movimentos.Add(m);
        }

        var movimentoIds = movimentos.Where(m => m.Ativo).Select(m => m.Id).ToList();
        var eventoDoMovimento = movimentos.ToDictionary(m => m.Id, m => porLancamento[m.LancamentoId]);
        if (movimentoIds.Count > 0)
        {
            foreach (var d in await Q(db.MovimentacoesItens).Where(d => movimentoIds.Contains(d.MovimentacaoId)).ToListAsync(ct))
            {
                estados[eventoDoMovimento[d.MovimentacaoId]].Distribuicoes.Add(d);
            }
        }

        var membros = estados.Values.SelectMany(s => s.Participantes).Where(p => p.MembroId != null).Select(p => p.MembroId!.Value).Distinct().ToList();
        var visitantes = estados.Values.SelectMany(s => s.Participantes).Where(p => p.VisitanteId != null).Select(p => p.VisitanteId!.Value)
            .Distinct().ToList();
        var nomes = new Dictionary<Guid, string>();
        if (membros.Count > 0)
        {
            foreach (var u in await db.Usuarios.AsNoTracking().Where(u => membros.Contains(u.Id)).Select(u => new { u.Id, u.Nome }).ToListAsync(ct))
            {
                nomes[u.Id] = u.Nome;
            }
        }

        if (visitantes.Count > 0)
        {
            foreach (var v in await db.Visitantes.AsNoTracking().Where(v => visitantes.Contains(v.Id)).Select(v => new { v.Id, v.Nome }).ToListAsync(ct))
            {
                nomes[v.Id] = v.Nome;
            }
        }

        foreach (var estado in estados.Values)
        {
            foreach (var p in estado.Participantes)
            {
                if (nomes.TryGetValue(EstadoEvento.Pessoa(p), out var nome))
                {
                    estado.Nomes[EstadoEvento.Pessoa(p)] = nome;
                }
            }
        }

        return estados;
    }

    // ---------- Montagem dos contratos ----------

    private static EventoDto ComporDto(EventoDto legado, EstadoEvento estado)
    {
        var despesas = estado.Despesas.OrderBy(d => d.Vencimento).ThenBy(d => d.Id).Select(d =>
        {
            var pago = estado.Recebido(d);
            return new EventoDespesaDto(d.Id, d.Favorecido, d.MembroId, d.Descricao, d.DespesaItemId, d.Valor, d.Vencimento, d.Status, pago,
                d.Status == StatusLancamento.Pago ? 0m : RateioRegras.Saldo(d.Valor, pago));
        }).ToList();
        var compromissado = despesas.Sum(d => d.Valor);
        var despesasPagas = despesas.Sum(d => d.Pago);
        var saldoAPagar = despesas.Sum(d => d.Saldo);
        var devolvido = estado.Devolucoes.Sum(d => estado.Recebido(d));
        var aguardando = estado.Devolucoes.Where(d => d.Status != StatusLancamento.Pago).Sum(d => d.Valor);

        if (estado.Evento.ModalidadeCobranca != ModalidadeCobrancaEvento.RateioPorItem)
        {
            return legado with
            {
                Despesas = despesas,
                Indicadores = new EventoIndicadoresDto(legado.TotalEstimado, legado.TotalEstimado, legado.TotalPago, legado.ValorAReceber,
                    devolvido, aguardando, compromissado, despesasPagas, saldoAPagar),
            };
        }

        var custos = estado.Itens.OrderBy(i => i.Ordem).Select(i =>
        {
            var parcelas = estado.Parcelas.Where(p => p.ItemId == i.Id && p.Ativo).ToList();
            var despesasDoItem = despesas.Where(d => d.ItemId == i.Id).ToList();
            return new EventoCustoDto(i.Id, i.Ordem, i.Titulo, i.Modalidade, i.Valor,
                RateioRegras.CustoDoItem(i.Modalidade, i.Valor, parcelas.Select(p => p.Valor)), parcelas.Count(p => p.Elegivel),
                despesasDoItem.Sum(d => d.Valor), despesasDoItem.Sum(d => d.Pago));
        }).ToList();

        var participantes = estado.Ativos.OrderBy(EstadoEvento.Pessoa).Select(p => Composicao(estado, p)).ToList();
        var cobrancas = estado.Cobrancas.Where(c => c.Ativo).ToList();
        var recebido = cobrancas.Sum(estado.Recebido);
        var saldo = cobrancas.Sum(c => RateioRegras.Saldo(c.Valor, estado.Recebido(c)));
        var totalCobrado = cobrancas.Sum(c => c.Valor);
        return legado with
        {
            ModalidadeCobranca = ModalidadeCobrancaEvento.RateioPorItem,
            Total = totalCobrado,
            TotalEstimado = totalCobrado,
            TotalPago = recebido,
            ValorAReceber = saldo,
            TotalDevolvido = devolvido,
            Custos = custos,
            Participantes = participantes,
            Despesas = despesas,
            Indicadores = new EventoIndicadoresDto(custos.Sum(c => c.Custo), totalCobrado, recebido, saldo, devolvido, aguardando,
                compromissado, despesasPagas, saldoAPagar),
        };
    }

    internal static EventoParticipanteComposicaoDto Composicao(EstadoEvento estado, EventoMembro p)
    {
        var cobranca = estado.CobrancaDe(p);
        var recebido = cobranca is null ? 0m : estado.Recebido(cobranca);
        var valor = cobranca?.Valor ?? 0m;
        var itens = estado.Itens.ToDictionary(i => i.Id);
        var parcelas = estado.Parcelas.Where(x => x.ParticipanteId == p.Id && x.Ativo && itens.ContainsKey(x.ItemId))
            .OrderBy(x => itens[x.ItemId].Ordem)
            .Select(x =>
            {
                var item = itens[x.ItemId];
                var distribuido = estado.Distribuido(x.Id, null);
                return new EventoParcelaDto(item.Id, item.Titulo, item.Modalidade, x.Elegivel, x.ValorFixado, x.Valor, distribuido,
                    RateioRegras.Saldo(x.Valor, distribuido));
            }).ToList();
        var extras = estado.Extras.Where(e => e.ParticipanteId == p.Id && e.Ativo).Select(e =>
        {
            var distribuido = estado.Distribuido(null, e.Id);
            return new EventoExtraDto(e.Id, e.Titulo, e.Valor, distribuido, RateioRegras.Saldo(e.Valor, distribuido));
        }).ToList();
        return new EventoParticipanteComposicaoDto
        {
            ParticipanteId = EstadoEvento.Pessoa(p),
            Tipo = p.MembroId is null ? TipoParticipanteEvento.Visitante : TipoParticipanteEvento.Membro,
            MembroId = p.MembroId,
            VisitanteId = p.VisitanteId,
            Nome = estado.NomeDe(p),
            CobrancaId = cobranca?.Id,
            Status = cobranca?.Status,
            Valor = valor,
            Recebido = recebido,
            Saldo = RateioRegras.Saldo(valor, recebido),
            Credito = cobranca is null ? 0m : RateioRegras.Credito(valor, recebido, estado.EmDevolucao(cobranca.Id)),
            Parcelas = parcelas,
            Extras = extras,
        };
    }

    // ---------- Cálculo ----------

    internal sealed record ResultadoRecalculo(Dictionary<Guid, (decimal Antes, decimal Depois)> Valores, int CobrancasDesativadas,
        List<Lancamento> CobrancasCriadas);

    // Recalcula as parcelas de todos os itens (só as que mudaram são gravadas) e sincroniza a cobrança de cada participante ativo.
    private ResultadoRecalculo Recalcular(EstadoEvento estado, Guid usuarioId, DateTime agora, DateOnly hoje)
    {
        var participantesAtivos = estado.Ativos.Select(p => p.Id).ToHashSet();
        foreach (var item in estado.Itens.Where(i => i.Ativo))
        {
            var parcelas = estado.Parcelas.Where(p => p.ItemId == item.Id && p.Ativo && participantesAtivos.Contains(p.ParticipanteId)).ToList();
            var valores = RateioRegras.Calcular(item.Titulo, item.Modalidade, item.Valor,
                parcelas.Select(p => new ParcelaRateio(p.ParticipanteId, estado.PessoaDoParticipante(p.ParticipanteId), p.Elegivel, p.ValorFixado))
                    .ToList());
            foreach (var parcela in parcelas.Where(p => p.Valor != valores[p.ParticipanteId]))
            {
                parcela.Valor = valores[parcela.ParticipanteId];
                parcela.AtualizadoEmUtc = agora;
            }
        }

        var resultado = new ResultadoRecalculo([], 0, []);
        var desativadas = 0;
        foreach (var participante in estado.Ativos.ToList())
        {
            var novo = estado.Parcelas.Where(p => p.ParticipanteId == participante.Id && p.Ativo).Sum(p => p.Valor)
                + estado.Extras.Where(e => e.ParticipanteId == participante.Id && e.Ativo).Sum(e => e.Valor);
            var cobranca = estado.CobrancaDe(participante);
            var antes = cobranca?.Valor ?? 0m;
            if (cobranca is null)
            {
                if (novo > 0)
                {
                    var nova = NovaCobrancaRateio(estado.Evento, participante, novo, agora);
                    db.Lancamentos.Add(nova);
                    estado.Cobrancas.Add(nova);
                    participante.LancamentoId = nova.Id;
                    resultado.CobrancasCriadas.Add(nova);
                }
            }
            else
            {
                var movimentos = estado.MovimentosAtivos(cobranca.Id);
                if (novo == 0 && movimentos.Count == 0)
                {
                    cobranca.Ativo = false;
                    cobranca.DataAtualizacao = agora;
                    cobranca.AtualizadoPorUsuarioId = usuarioId;
                    participante.LancamentoId = null;
                    desativadas++;
                }
                else
                {
                    if (cobranca.Valor != novo)
                    {
                        cobranca.Valor = novo;
                        cobranca.DataAtualizacao = agora;
                        cobranca.AtualizadoPorUsuarioId = usuarioId;
                    }

                    RateioRegras.AplicarSituacao(cobranca, movimentos, usuarioId, agora, hoje);
                }
            }

            resultado.Valores[EstadoEvento.Pessoa(participante)] = (antes, novo);
        }

        return resultado with { CobrancasDesativadas = desativadas };
    }

    private static Lancamento NovaCobrancaRateio(Evento evento, EventoMembro participante, decimal valor, DateTime agora) => new()
    {
        Id = Guid.NewGuid(),
        MembroId = participante.MembroId,
        VisitanteId = participante.VisitanteId,
        Finalidade = null,
        Descricao = EventoRegras.DescricaoLancamento(evento.Titulo, evento.DataEvento),
        Categoria = CategoriaLancamento.Evento,
        Valor = valor,
        Vencimento = evento.DataEvento,
        Status = StatusLancamento.Pendente,
        TipoFluxo = TipoFluxoLancamento.Entrada,
        DataCriacao = agora,
        Ativo = true,
        EventoId = evento.Id,
    };

    private void NovasParcelas(EstadoEvento estado, IEnumerable<EventoMembro> participantes, IEnumerable<EventoItemCusto> itens, DateTime agora)
    {
        var lista = itens.ToList();
        foreach (var participante in participantes)
        {
            foreach (var item in lista)
            {
                var parcela = new EventoParcela
                {
                    Id = Guid.NewGuid(),
                    EventoId = estado.Evento.Id,
                    ParticipanteId = participante.Id,
                    ItemId = item.Id,
                    Elegivel = true,
                    Valor = 0m,
                    Ativo = true,
                    AtualizadoEmUtc = agora,
                };
                db.EventosParcelas.Add(parcela);
                estado.Parcelas.Add(parcela);
            }
        }
    }

    private static IReadOnlyList<ImpactoParcelaDto> Impactos(EstadoEvento estado, ResultadoRecalculo recalculo, Guid? ignorar) => recalculo.Valores
        .Where(v => v.Key != ignorar && v.Value.Antes != v.Value.Depois)
        .OrderBy(v => v.Key)
        .Select(v => new ImpactoParcelaDto(v.Key, estado.Nomes.GetValueOrDefault(v.Key), v.Value.Antes, v.Value.Depois))
        .ToList();

    // ---------- Visitantes ----------

    // Resolve os visitantes informados: por id (cadastro existente), por CPF (reaproveita o visitante ou, se o CPF for de um membro
    // ativo, inclui o membro) ou cria um cadastro novo. Devolve os ids de visitante e os membros encontrados pelo CPF.
    private async Task<(List<Guid> Visitantes, List<Guid> MembrosPorCpf)> ResolverVisitantesAsync(IReadOnlyList<VisitanteNormalizado> visitantes,
        Guid usuarioId, DateTime agora, CancellationToken ct)
    {
        var ids = new List<Guid>();
        var membros = new List<Guid>();
        foreach (var v in visitantes)
        {
            if (v.Id is { } id)
            {
                if (!await db.Visitantes.AnyAsync(x => x.Id == id, ct))
                {
                    throw ApiProblemException.Invalid("visitantes", $"visitante {id} não encontrado.");
                }

                ids.Add(id);
                continue;
            }

            if (v.Cpf is { } cpf)
            {
                var membro = await db.Usuarios.AsNoTracking().Where(u => u.Ativo && u.Cpf == cpf).Select(u => (Guid?)u.Id).FirstOrDefaultAsync(ct);
                if (membro is { } membroId)
                {
                    membros.Add(membroId);
                    continue;
                }

                var existente = await db.Visitantes.Where(x => x.Cpf == cpf).Select(x => (Guid?)x.Id).FirstOrDefaultAsync(ct);
                if (existente is { } existenteId)
                {
                    ids.Add(existenteId);
                    continue;
                }
            }

            var novo = new Visitante
            {
                Id = Guid.NewGuid(),
                Nome = v.Nome!,
                Cpf = v.Cpf,
                Telefone = v.Telefone,
                Email = v.Email,
                CriadoPorUsuarioId = usuarioId,
                CriadoEmUtc = agora,
            };
            db.Visitantes.Add(novo);
            ids.Add(novo.Id);
        }

        return (ids.Distinct().ToList(), membros.Distinct().ToList());
    }

    private async Task ExigirVisitantesSemConflitoNoGrupoAsync(Guid grupoId, IReadOnlyCollection<Guid> visitantes, Guid? ignorarEventoId,
        CancellationToken ct)
    {
        if (visitantes.Count == 0)
        {
            return;
        }

        var conflitos = await db.EventosMembros.AsNoTracking()
            .Where(m => m.Ativo && m.EventoGrupoId == grupoId && m.VisitanteId != null && visitantes.Contains(m.VisitanteId.Value)
                && (ignorarEventoId == null || m.EventoId != ignorarEventoId))
            .Select(m => m.VisitanteId!.Value).Distinct().ToListAsync(ct);
        if (conflitos.Count > 0)
        {
            conflitos.Sort();
            throw ApiProblemException.Conflict("Visitante já participa de outro cadastro ativo deste passeio.",
                "Cada visitante só pode pertencer a um grupo ativo por passeio: " + string.Join(", ", conflitos) + ".",
                new Dictionary<string, object?> { ["visitantesConflitantes"] = conflitos });
        }
    }

    public async Task<IReadOnlyList<VisitanteDto>> ListarVisitantesAsync(string? busca, CancellationToken ct)
    {
        var termo = busca?.Trim();
        var query = db.Visitantes.AsNoTracking();
        if (!string.IsNullOrEmpty(termo))
        {
            var cpf = UsuariosService.NormalizarCpf(termo);
            query = query.Where(v => v.Nome.Contains(termo) || (cpf != null && v.Cpf == cpf));
        }

        var lista = await query.OrderBy(v => v.Nome).ThenBy(v => v.Id).Take(50)
            .Select(v => new { v.Id, v.Nome, v.Cpf, v.Telefone, v.Email }).ToListAsync(ct);
        return lista.Select(v => new VisitanteDto(v.Id, v.Nome, MascararCpf(v.Cpf), v.Telefone, v.Email)).ToList();
    }

    public static string? MascararCpf(string? cpf) => cpf is { Length: Cpf.Digitos } ? $"***.{cpf[3..6]}.{cpf[6..9]}-**" : null;

    // ---------- Cadastro ----------

    private async Task<RegistrarEventoResult> RegistrarRateioAsync(RegistrarEventoRequest request, CancellationToken ct)
    {
        var conteudo = EventoRegras.NormalizarRateio(request);
        var chave = EventoRegras.NormalizarIdempotencyKey(request.IdempotencyKey)!;
        var hash = EventoRegras.HashRateio(conteudo, request.EventoReferenciaId);
        var usuarioId = request.UsuarioSolicitanteId;

        var jaRegistrada = await LerOperacaoAsync(usuarioId, chave, ct);
        if (jaRegistrada is not null)
        {
            return await ReplayAsync(jaRegistrada, hash, ct);
        }

        ValidarDataDeCadastro(conteudo.DataEvento);
        try
        {
            var criado = await ExecutarAsync(async _ =>
            {
                var agora = clock.GetUtcNow().UtcDateTime;
                var grupoId = Guid.NewGuid();
                var eventoId = grupoId;
                (SituacaoOperacionalEvento Situacao, Guid? Por, DateTime? Em) situacao = (SituacaoOperacionalEvento.Planejado, null, null);
                if (request.EventoReferenciaId is { } referenciaId)
                {
                    var grupoDaReferencia = await db.Eventos.AsNoTracking().Where(e => e.Id == referenciaId)
                        .Select(e => (Guid?)e.EventoGrupoId).SingleOrDefaultAsync(ct)
                        ?? throw ApiProblemException.NotFound("Evento de referência não encontrado.", "eventoReferenciaId não existe ou está inativo.");
                    await TravarGrupoAsync(grupoDaReferencia, ct);
                    var referencia = await db.Eventos.AsNoTracking().SingleOrDefaultAsync(e => e.Id == referenciaId && e.Ativo, ct)
                        ?? throw ApiProblemException.NotFound("Evento de referência não encontrado.", "eventoReferenciaId não existe ou está inativo.");
                    ValidarReferencia(referencia, conteudo.DataEvento, conteudo.Local);
                    grupoId = referencia.EventoGrupoId;
                    eventoId = Guid.NewGuid();
                    situacao = (referencia.SituacaoOperacional, referencia.SituacaoRegistradaPorUsuarioId, referencia.SituacaoRegistradaEmUtc);
                }

                var (visitantes, membrosPorCpf) = await ResolverVisitantesAsync(conteudo.Visitantes, usuarioId, agora, ct);
                var membros = conteudo.Membros.Concat(membrosPorCpf).Distinct().OrderBy(m => m).ToList();
                await ExigirMembrosExistentesAsync(membros, ct);
                if (request.EventoReferenciaId is not null)
                {
                    await ExigirSemConflitoNoGrupoAsync(grupoId, membros, null, ct);
                    await ExigirVisitantesSemConflitoNoGrupoAsync(grupoId, visitantes, null, ct);
                }

                var evento = new Evento
                {
                    Id = eventoId,
                    EventoGrupoId = grupoId,
                    EventoReferenciaId = request.EventoReferenciaId,
                    Titulo = conteudo.Titulo,
                    Descricao = conteudo.Descricao,
                    DataEvento = conteudo.DataEvento,
                    Local = conteudo.Local,
                    ModalidadeCobranca = ModalidadeCobrancaEvento.RateioPorItem,
                    CriadoPorUsuarioId = usuarioId,
                    CriadoEmUtc = agora,
                    SituacaoOperacional = situacao.Situacao,
                    SituacaoRegistradaPorUsuarioId = situacao.Por,
                    SituacaoRegistradaEmUtc = situacao.Em,
                };
                db.Eventos.Add(evento);
                var estado = new EstadoEvento { Evento = evento };
                foreach (var (custo, ordem) in conteudo.Custos.Select((c, i) => (c, i)))
                {
                    var item = new EventoItemCusto
                    {
                        Id = Guid.NewGuid(), EventoId = evento.Id, Ordem = ordem, Titulo = custo.Titulo, Modalidade = custo.Modalidade,
                        Valor = custo.Valor, Ativo = true, CriadoEmUtc = agora,
                    };
                    db.EventosItensCusto.Add(item);
                    estado.Itens.Add(item);
                }

                var participantes = membros.Select(m => NovoParticipanteRateio(evento, m, null, agora))
                    .Concat(visitantes.Select(v => NovoParticipanteRateio(evento, null, v, agora))).ToList();
                db.EventosMembros.AddRange(participantes);
                estado.Participantes.AddRange(participantes);
                NovasParcelas(estado, participantes, estado.Itens, agora);
                var recalculo = Recalcular(estado, usuarioId, agora, dataCivil.Hoje());

                db.Notificacoes.AddRange(NotificacoesFabrica.ParaEvento(evento, participantes, recalculo.CobrancasCriadas, agora));
                var operacao = new EventoOperacao
                {
                    Id = Guid.NewGuid(), UsuarioId = usuarioId, IdempotencyKey = chave, RequestHash = hash, EventoId = eventoId, CriadoEmUtc = agora,
                };
                db.EventosOperacoes.Add(operacao);
                await SalvarAsync(ct);

                var dto = (await MontarDtosAsync([await db.Eventos.AsNoTracking().SingleAsync(e => e.Id == eventoId, ct)], ct))[0];
                operacao.RespostaJson = JsonSerializer.Serialize(dto, RespostaJsonOptions);
                await SalvarAsync(ct);

                logger.LogInformation("Evento rateado {EventoId} (grupo {EventoGrupoId}) criado por {UsuarioId} com {Itens} itens, {Participantes} participantes " +
                    "e {Cobrancas} cobranças.", eventoId, grupoId, usuarioId, estado.Itens.Count, participantes.Count, recalculo.CobrancasCriadas.Count);
                return new RegistrarEventoResult(dto, true);
            }, ct);
            sinal.Sinalizar();
            return criado;
        }
        catch (ViolacaoUnicidadeException)
        {
            db.ChangeTracker.Clear();
            var existente = await LerOperacaoAsync(usuarioId, chave, ct);
            if (existente is not null)
            {
                return await ReplayAsync(existente, hash, ct);
            }

            throw ConflitoInesperado();
        }
    }

    private static void ValidarReferencia(Evento referencia, DateOnly dataEvento, string local)
    {
        var erros = new Dictionary<string, string[]>();
        if (referencia.DataEvento != dataEvento)
        {
            erros[nameof(RegistrarEventoRequest.DataEvento)] = ["dataEvento deve ser igual à do evento de referência."];
        }

        if (!string.Equals(EventoRegras.NormalizarLocal(referencia.Local), local, StringComparison.OrdinalIgnoreCase))
        {
            erros[nameof(RegistrarEventoRequest.Local)] = ["local deve corresponder ao do evento de referência."];
        }

        if (erros.Count > 0)
        {
            throw new ApiProblemException(StatusCodes.Status400BadRequest, "Dados inválidos.", errors: erros);
        }
    }

    private static EventoMembro NovoParticipanteRateio(Evento evento, Guid? membroId, Guid? visitanteId, DateTime agora) => new()
    {
        Id = Guid.NewGuid(),
        EventoId = evento.Id,
        EventoGrupoId = evento.EventoGrupoId,
        MembroId = membroId,
        VisitanteId = visitanteId,
        Ativo = true,
        CriadoEmUtc = agora,
    };

    // ---------- Alteração geral ----------

    private async Task<EventoDto> AtualizarRateioAsync(SessaoAuditoria sessao, Evento evento, UpdateEventoRequest request, CancellationToken ct)
    {
        var conteudo = EventoRegras.NormalizarRateio(request);
        var motivo = string.IsNullOrWhiteSpace(request.Motivo) ? null : request.Motivo.Trim();
        var usuarioId = request.UsuarioResponsavelId;
        var agora = clock.GetUtcNow().UtcDateTime;
        var hoje = dataCivil.Hoje();
        var estado = (await CarregarEstadosAsync([evento], rastrear: true, ct))[evento.Id];

        var dataMudou = conteudo.DataEvento != evento.DataEvento;
        var localMudou = !string.Equals(conteudo.Local, evento.Local, StringComparison.Ordinal);
        if (dataMudou && conteudo.DataEvento < EventoRegras.PrimeiroDiaDoMes(clock.GetUtcNow()))
        {
            throw ApiProblemException.Invalid(nameof(UpdateEventoRequest.DataEvento),
                $"dataEvento alterada deve ser a partir de {EventoRegras.PrimeiroDiaDoMes(clock.GetUtcNow()):yyyy-MM-dd} (primeiro dia do mês atual, UTC).");
        }

        if ((dataMudou || localMudou) &&
            await db.Eventos.AnyAsync(e => e.EventoGrupoId == evento.EventoGrupoId && e.Id != evento.Id && e.Ativo, ct))
        {
            throw ApiProblemException.Conflict("Data e local são compartilhados com outros cadastros do passeio.",
                "Existe mais de um cadastro ativo neste passeio; data e local não podem ser alterados por um PUT isolado.");
        }

        // Itens: id mantém a identidade; sem id é item novo; item atual não informado é removido.
        var atuais = estado.Itens.ToDictionary(i => i.Id);
        var desconhecidos = conteudo.Custos.Where(c => c.Id is { } id && !atuais.ContainsKey(id)).Select(c => c.Id!.Value).ToList();
        if (desconhecidos.Count > 0)
        {
            throw ApiProblemException.Invalid("custos", "itens que não pertencem ao evento: " + string.Join(", ", desconhecidos) + ".");
        }

        var informados = conteudo.Custos.Where(c => c.Id is not null).Select(c => c.Id!.Value).ToHashSet();
        var itensRemovidos = estado.Itens.Where(i => !informados.Contains(i.Id)).ToList();
        var comDespesa = itensRemovidos.Where(i => estado.Despesas.Any(d => d.DespesaItemId == i.Id)).Select(i => i.Id).ToList();
        if (comDespesa.Count > 0)
        {
            throw ApiProblemException.Conflict("Item com despesa vinculada.",
                "Itens com despesa de fornecedor ativa não podem ser removidos; exclua ou desvincule a despesa antes: " + string.Join(", ", comDespesa) + ".",
                new Dictionary<string, object?> { ["itens"] = comDespesa });
        }

        foreach (var item in itensRemovidos)
        {
            item.Ativo = false;
            item.DesativadoEmUtc = agora;
            foreach (var parcela in estado.Parcelas.Where(p => p.ItemId == item.Id && p.Ativo))
            {
                parcela.Ativo = false;
                parcela.AtualizadoEmUtc = agora;
            }
        }

        estado.Itens.RemoveAll(i => !i.Ativo);
        var itensNovos = new List<EventoItemCusto>();
        foreach (var (custo, ordem) in conteudo.Custos.Select((c, i) => (c, i)))
        {
            if (custo.Id is { } id)
            {
                var item = atuais[id];
                item.Titulo = custo.Titulo;
                item.Modalidade = custo.Modalidade;
                item.Valor = custo.Valor;
                item.Ordem = ordem;
                continue;
            }

            var novo = new EventoItemCusto
            {
                Id = Guid.NewGuid(), EventoId = evento.Id, Ordem = ordem, Titulo = custo.Titulo, Modalidade = custo.Modalidade, Valor = custo.Valor,
                Ativo = true, CriadoEmUtc = agora,
            };
            db.EventosItensCusto.Add(novo);
            estado.Itens.Add(novo);
            itensNovos.Add(novo);
        }

        // Participantes.
        var (visitantes, membrosPorCpf) = await ResolverVisitantesAsync(conteudo.Visitantes, usuarioId, agora, ct);
        var membros = conteudo.Membros.Concat(membrosPorCpf).Distinct().ToHashSet();
        var visitantesSet = visitantes.ToHashSet();
        var removidos = estado.Ativos.Where(p => p.MembroId is { } m ? !membros.Contains(m) : !visitantesSet.Contains(p.VisitanteId!.Value)).ToList();
        var membrosAtuais = estado.Ativos.Where(p => p.MembroId != null).Select(p => p.MembroId!.Value).ToHashSet();
        var visitantesAtuais = estado.Ativos.Where(p => p.VisitanteId != null).Select(p => p.VisitanteId!.Value).ToHashSet();
        var membrosAdicionados = membros.Where(m => !membrosAtuais.Contains(m)).OrderBy(m => m).ToList();
        var visitantesAdicionados = visitantes.Where(v => !visitantesAtuais.Contains(v)).OrderBy(v => v).ToList();
        if (estado.Ativos.Count() - removidos.Count + membrosAdicionados.Count + visitantesAdicionados.Count == 0)
        {
            throw ApiProblemException.Invalid("membros", "o evento precisa de pelo menos um participante (membro ou visitante).");
        }

        ExigirRemocaoRateioPermitida(estado, removidos, hoje);
        if (membrosAdicionados.Count > 0)
        {
            await ExigirMembrosExistentesAsync(membrosAdicionados, ct);
            await ExigirSemConflitoNoGrupoAsync(evento.EventoGrupoId, membrosAdicionados, evento.Id, ct);
        }

        await ExigirVisitantesSemConflitoNoGrupoAsync(evento.EventoGrupoId, visitantesAdicionados, evento.Id, ct);

        foreach (var participante in removidos)
        {
            participante.Ativo = false;
            participante.DesativadoEmUtc = agora;
            foreach (var parcela in estado.Parcelas.Where(p => p.ParticipanteId == participante.Id && p.Ativo))
            {
                parcela.Ativo = false;
                parcela.AtualizadoEmUtc = agora;
            }

            foreach (var extra in estado.Extras.Where(e => e.ParticipanteId == participante.Id && e.Ativo))
            {
                extra.Ativo = false;
                extra.DesativadoEmUtc = agora;
            }

            if (estado.CobrancaDe(participante) is { } cobranca)
            {
                // O que entrou fica no histórico do caixa: a cobrança passa a valer exatamente o recebido (quitada); sem recebimento, sai.
                var movimentos = estado.MovimentosAtivos(cobranca.Id);
                if (movimentos.Count == 0)
                {
                    cobranca.Ativo = false;
                }
                else
                {
                    cobranca.Valor = movimentos.Sum(m => m.Valor);
                    RateioRegras.AplicarSituacao(cobranca, movimentos, usuarioId, agora, hoje);
                }

                cobranca.DataAtualizacao = agora;
                cobranca.AtualizadoPorUsuarioId = usuarioId;
            }
        }

        var adicionados = membrosAdicionados.Select(m => NovoParticipanteRateio(evento, m, null, agora))
            .Concat(visitantesAdicionados.Select(v => NovoParticipanteRateio(evento, null, v, agora))).ToList();
        db.EventosMembros.AddRange(adicionados);
        estado.Participantes.AddRange(adicionados);
        NovasParcelas(estado, adicionados, estado.Itens, agora);
        NovasParcelas(estado, estado.Ativos.Except(adicionados), itensNovos, agora);

        evento.Titulo = conteudo.Titulo;
        evento.Descricao = conteudo.Descricao;
        evento.DataEvento = conteudo.DataEvento;
        evento.Local = conteudo.Local;
        evento.AtualizadoPorUsuarioId = usuarioId;
        evento.AtualizadoEmUtc = agora;
        SincronizarDescricaoEVencimento(estado, usuarioId, agora, hoje);

        var recalculo = Recalcular(estado, usuarioId, agora, hoje);
        if (removidos.Count > 0 || recalculo.CobrancasDesativadas > 0)
        {
            if (motivo is null)
            {
                throw ApiProblemException.Invalid(nameof(UpdateEventoRequest.Motivo),
                    "motivo é obrigatório (1–255 caracteres) quando a alteração remove participantes ou cancela cobranças.");
            }

            await sessao.DefinirContextoAuditoriaAsync(usuarioId, request.IpResponsavel, motivo, ct);
        }

        await SalvarAsync(ct);
        logger.LogInformation("Evento rateado {EventoId} atualizado por {UsuarioId}: {Itens} itens, {Adicionados} adicionados, {Removidos} removidos, " +
            "{Alteradas} cobranças alteradas.", evento.Id, usuarioId, estado.Itens.Count, adicionados.Count, removidos.Count,
            recalculo.Valores.Count(v => v.Value.Antes != v.Value.Depois));
        return (await MontarDtosAsync([await db.Eventos.AsNoTracking().SingleAsync(e => e.Id == evento.Id, ct)], ct))[0];
    }

    private void SincronizarDescricaoEVencimento(EstadoEvento estado, Guid usuarioId, DateTime agora, DateOnly hoje)
    {
        var evento = estado.Evento;
        var descricao = EventoRegras.DescricaoLancamento(evento.Titulo, evento.DataEvento);
        foreach (var cobranca in estado.Cobrancas.Where(c => c.Ativo))
        {
            var emAberto = cobranca.Status != StatusLancamento.Pago;
            if (cobranca.Descricao == descricao && (!emAberto || cobranca.Vencimento == evento.DataEvento))
            {
                continue;
            }

            cobranca.Descricao = descricao;
            if (emAberto)
            {
                cobranca.Vencimento = evento.DataEvento;
                if (cobranca.Status == StatusLancamento.Atrasado && cobranca.Vencimento >= hoje)
                {
                    cobranca.Status = StatusLancamento.Pendente;
                }
            }

            cobranca.DataAtualizacao = agora;
            cobranca.AtualizadoPorUsuarioId = usuarioId;
        }

        var descricaoDevolucao = DevolucaoRegras.Descricao(evento.Titulo, evento.DataEvento);
        foreach (var devolucao in estado.Devolucoes.Where(d => d.Descricao != descricaoDevolucao))
        {
            devolucao.Descricao = descricaoDevolucao;
            devolucao.DataAtualizacao = agora;
            devolucao.AtualizadoPorUsuarioId = usuarioId;
        }
    }

    // Antes da data do evento, quem tem valor recebido e não devolvido (ou devolução ainda não baixada) só sai depois do estorno.
    private static void ExigirRemocaoRateioPermitida(EstadoEvento estado, IReadOnlyCollection<EventoMembro> removidos, DateOnly hoje)
    {
        if (removidos.Count == 0 || estado.Evento.DataEvento <= hoje)
        {
            return;
        }

        var bloqueados = removidos.Where(p => estado.CobrancaDe(p) is { } c
                && (estado.Recebido(c) - estado.EmDevolucao(c.Id) > 0
                    || estado.Devolucoes.Any(d => d.LancamentoOrigemId == c.Id && d.Status != StatusLancamento.Pago)))
            .Select(EstadoEvento.Pessoa).Order().ToList();
        if (bloqueados.Count > 0)
        {
            throw ApiProblemException.Conflict("Participante com recebimento.",
                "Antes da data do evento, quem já pagou só pode ser removido depois do estorno concluído: gere a devolução em " +
                "POST /api/Eventos/{id}/Participantes/{participanteId}/Estorno e dê baixa nela em POST /api/Lancamentos/{id}/Devolucao. " +
                "Participantes: " + string.Join(", ", bloqueados) + ".",
                new Dictionary<string, object?> { ["codigo"] = MotivoRemocaoComRecebimento, ["participantesComRecebimento"] = bloqueados });
        }
    }

    // ---------- Prévia oficial ----------

    public async Task<PreviaEventoDto> PreviaAsync(PreviaEventoRequest request, CancellationToken ct)
    {
        var antes = await GetByIdAsync(request.Id, ct) ?? throw ApiProblemException.NotFound("Evento não encontrado.");
        var versao = string.IsNullOrWhiteSpace(request.Versao) ? antes.Versao : request.Versao.Trim();
        var update = new UpdateEventoRequest
        {
            Id = request.Id, Titulo = request.Titulo, Descricao = request.Descricao, DataEvento = request.DataEvento, Local = request.Local,
            Transporte = request.Transporte, Alimentacao = request.Alimentacao, SeguroObrigatorio = request.SeguroObrigatorio,
            ItensAdicionais = request.ItensAdicionais, Membros = request.Membros, Custos = request.Custos, Visitantes = request.Visitantes,
            Versao = versao, Motivo = request.Motivo, UsuarioResponsavelId = request.UsuarioResponsavelId, IpResponsavel = request.IpResponsavel,
        };
        var depois = await UpdateCoreAsync(update, simular: true, ct);
        depois = depois with { Versao = versao };
        return new PreviaEventoDto(versao, antes.Indicadores, depois, ImpactosEntre(antes, depois));
    }

    private static IReadOnlyList<ImpactoParcelaDto> ImpactosEntre(EventoDto antes, EventoDto depois)
    {
        static Dictionary<Guid, decimal> Valores(EventoDto e) => e.Lancamentos
            .Where(l => (l.MembroId ?? l.VisitanteId) is not null)
            .GroupBy(l => (l.MembroId ?? l.VisitanteId)!.Value)
            .ToDictionary(g => g.Key, g => g.Sum(l => l.Valor));

        var nomes = antes.Participantes.Concat(depois.Participantes).Where(p => p.Nome is not null)
            .GroupBy(p => p.ParticipanteId).ToDictionary(g => g.Key, g => g.First().Nome);
        var a = Valores(antes);
        var d = Valores(depois);
        return a.Keys.Union(d.Keys).Order()
            .Select(k => new ImpactoParcelaDto(k, nomes.GetValueOrDefault(k), a.GetValueOrDefault(k), d.GetValueOrDefault(k)))
            .Where(i => i.ValorAntes != i.ValorDepois)
            .ToList();
    }

    // ---------- Ajuste individual ----------

    public async Task<AjusteParticipanteDto> AjustarParticipanteAsync(AjusteParticipanteRequest request, CancellationToken ct)
    {
        var motivo = request.Motivo!.Trim();
        var usuarioId = request.UsuarioResponsavelId;
        var resultado = await ExecutarAsync(async sessao =>
        {
            var agora = clock.GetUtcNow().UtcDateTime;
            var hoje = dataCivil.Hoje();
            await TravarGrupoDoEventoAsync(request.Id, ct);
            var versaoAtual = await db.Eventos.AsNoTracking().Where(e => e.Id == request.Id && e.Ativo).Select(e => e.Versao).SingleOrDefaultAsync(ct)
                ?? throw ApiProblemException.NotFound("Evento não encontrado.");
            byte[] versao;
            if (!EventoRegras.TentarLerVersao(request.Versao, out versao))
            {
                versao = versaoAtual;
            }

            await TravarCadastroAsync(request.Id, versao, usuarioId, agora, ct);
            var evento = await db.Eventos.SingleAsync(e => e.Id == request.Id, ct);
            ExigirRateio(evento);
            var estado = (await CarregarEstadosAsync([evento], rastrear: true, ct))[evento.Id];
            var participante = estado.Ativos.FirstOrDefault(p => EstadoEvento.Pessoa(p) == request.ParticipanteId)
                ?? throw ApiProblemException.NotFound("Participante não encontrado.", "O membro ou visitante não participa deste evento.");

            var itens = estado.Itens.ToDictionary(i => i.Id);
            var erros = (request.Itens ?? []).Where(i => !itens.ContainsKey(i.ItemId!.Value)).Select(i => i.ItemId!.Value).ToList();
            if (erros.Count > 0)
            {
                throw ApiProblemException.Invalid("itens", "itens que não pertencem ao evento: " + string.Join(", ", erros) + ".");
            }

            foreach (var ajuste in request.Itens ?? [])
            {
                var parcela = estado.Parcelas.Single(p => p.ParticipanteId == participante.Id && p.ItemId == ajuste.ItemId && p.Ativo);
                parcela.Elegivel = ajuste.Elegivel ?? true;
                parcela.ValorFixado = parcela.Elegivel ? ajuste.ValorFixado : null;
                parcela.AtualizadoEmUtc = agora;
            }

            if (request.Extras is { } extras)
            {
                var doParticipante = estado.Extras.Where(e => e.ParticipanteId == participante.Id && e.Ativo).ToDictionary(e => e.Id);
                var invalidos = extras.Where(e => e.Id is { } id && !doParticipante.ContainsKey(id)).Select(e => e.Id!.Value).ToList();
                if (invalidos.Count > 0)
                {
                    throw ApiProblemException.Invalid("extras", "adicionais que não pertencem ao participante: " + string.Join(", ", invalidos) + ".");
                }

                var mantidos = extras.Where(e => e.Id is not null).Select(e => e.Id!.Value).ToHashSet();
                foreach (var extra in doParticipante.Values.Where(e => !mantidos.Contains(e.Id)))
                {
                    extra.Ativo = false;
                    extra.DesativadoEmUtc = agora;
                }

                foreach (var e in extras)
                {
                    if (e.Id is { } id)
                    {
                        doParticipante[id].Titulo = EventoRegras.NormalizarTitulo(e.Titulo);
                        doParticipante[id].Valor = e.Valor!.Value;
                        continue;
                    }

                    var novo = new EventoExtra
                    {
                        Id = Guid.NewGuid(), EventoId = evento.Id, ParticipanteId = participante.Id, Titulo = EventoRegras.NormalizarTitulo(e.Titulo),
                        Valor = e.Valor!.Value, Ativo = true, CriadoPorUsuarioId = usuarioId, CriadoEmUtc = agora,
                    };
                    db.EventosExtras.Add(novo);
                    estado.Extras.Add(novo);
                }
            }

            var recalculo = Recalcular(estado, usuarioId, agora, hoje);
            await sessao.DefinirContextoAuditoriaAsync(usuarioId, request.IpResponsavel, motivo, ct);
            await SalvarAsync(ct);

            var atualizado = await db.Eventos.AsNoTracking().SingleAsync(e => e.Id == evento.Id, ct);
            var novoEstado = (await CarregarEstadosAsync([atualizado], rastrear: false, ct))[evento.Id];
            var dto = (await MontarDtosAsync([atualizado], ct))[0];
            var composicao = Composicao(novoEstado, novoEstado.Participantes.Single(p => p.Id == participante.Id));
            var versaoResposta = request.Confirmar ? EventoRegras.VersaoParaTexto(atualizado.Versao) : EventoRegras.VersaoParaTexto(versao);
            if (request.Confirmar)
            {
                logger.LogInformation("Ajuste individual de {ParticipanteId} no evento {EventoId} por {UsuarioId}: {Antes} → {Depois}.",
                    request.ParticipanteId, evento.Id, usuarioId, recalculo.Valores[request.ParticipanteId].Antes,
                    recalculo.Valores[request.ParticipanteId].Depois);
            }

            return new AjusteParticipanteDto(request.Confirmar, versaoResposta, composicao, Impactos(estado, recalculo, request.ParticipanteId),
                dto.Indicadores);
        }, ct, simular: !request.Confirmar);
        return resultado;
    }

    private static void ExigirRateio(Evento evento)
    {
        if (evento.ModalidadeCobranca != ModalidadeCobrancaEvento.RateioPorItem)
        {
            throw ApiProblemException.Conflict("Evento sem rateio por item.",
                "Este evento usa o valor por membro (modelo anterior). Ajustes por item, adicionais exclusivos, visitantes e recebimentos por item " +
                "valem só para eventos cadastrados com custos.");
        }
    }

    // ---------- Crédito e estorno ----------

    public async Task<EventoDto> DevolverCreditoAsync(DevolverCreditoRequest request, CancellationToken ct)
    {
        EventoRegras.TentarLerVersao(request.Versao, out var versao);
        var motivo = request.Motivo!.Trim();
        var dto = await ExecutarAsync(async _ =>
        {
            var agora = clock.GetUtcNow().UtcDateTime;
            await TravarGrupoDoEventoAsync(request.Id, ct);
            await TravarCadastroAsync(request.Id, versao, request.UsuarioResponsavelId, agora, ct);
            var evento = await db.Eventos.AsNoTracking().SingleAsync(e => e.Id == request.Id, ct);
            ExigirRateio(evento);
            var estado = (await CarregarEstadosAsync([evento], rastrear: true, ct))[evento.Id];
            var cobranca = CobrancaDaPessoa(estado, request.ParticipanteId)
                ?? throw ApiProblemException.NotFound("Participante não encontrado.", "O membro ou visitante não tem cobrança ativa neste evento.");
            var credito = RateioRegras.Credito(cobranca.Valor, estado.Recebido(cobranca), estado.EmDevolucao(cobranca.Id));
            if (credito <= 0)
            {
                throw ApiProblemException.Conflict("Sem crédito a devolver.",
                    "O recebido não ultrapassa o valor atual da cobrança, ou o excedente já está em devolução.");
            }

            var devolucao = NovaDevolucaoRateio(cobranca, credito, evento, motivo, agora);
            AdicionarDevolucoes([devolucao], evento.Titulo, agora);
            await SalvarAsync(ct);
            logger.LogInformation("Crédito de {Valor} do participante {ParticipanteId} no evento {EventoId} enviado para devolução por {UsuarioId}.",
                credito, request.ParticipanteId, evento.Id, request.UsuarioResponsavelId);
            return (await MontarDtosAsync([evento], ct))[0];
        }, ct);
        sinal.Sinalizar();
        return dto;
    }

    private Lancamento NovaDevolucaoRateio(Lancamento cobranca, decimal valor, Evento evento, string motivo, DateTime agora)
    {
        var devolucao = DevolucaoRegras.Nova(cobranca, valor, evento.Titulo, evento.DataEvento, dataCivil.Hoje(), motivo, agora);
        devolucao.VisitanteId = cobranca.VisitanteId;
        return devolucao;
    }

    private static Lancamento? CobrancaDaPessoa(EstadoEvento estado, Guid pessoa) =>
        estado.Cobrancas.Where(c => c.Ativo && (c.MembroId ?? c.VisitanteId) == pessoa).OrderByDescending(c => c.DataCriacao).FirstOrDefault();

    private async Task<EventoDto> EstornarRateioAsync(Evento evento, EstornarParticipanteRequest request, string motivo, DateTime agora,
        CancellationToken ct)
    {
        var estado = (await CarregarEstadosAsync([evento], rastrear: true, ct))[evento.Id];
        var cobranca = CobrancaDaPessoa(estado, request.MembroId)
            ?? throw ApiProblemException.NotFound("Participante não encontrado.", "O membro ou visitante não tem cobrança ativa neste evento.");
        var retido = estado.Recebido(cobranca) - estado.EmDevolucao(cobranca.Id);
        if (retido <= 0)
        {
            throw ApiProblemException.Conflict("Nada a devolver.",
                "O participante não tem recebimento neste evento, ou todo o valor recebido já foi devolvido ou está em devolução.");
        }

        AdicionarDevolucoes([NovaDevolucaoRateio(cobranca, retido, evento, motivo, agora)], evento.Titulo, agora);
        await SalvarAsync(ct);
        logger.LogInformation("Estorno de {ParticipanteId} no evento rateado {EventoId} por {UsuarioId}: {Valor}.",
            request.MembroId, evento.Id, request.UsuarioResponsavelId, retido);
        return (await MontarDtosAsync([evento], ct))[0];
    }

    // ---------- Simulação ----------

    private async Task<T> SimularEmTransacaoAsync<T>(Func<SessaoAuditoria, Task<T>> trabalho, CancellationToken ct)
    {
        var strategy = db.Database.CreateExecutionStrategy();
        return await strategy.ExecuteAsync(async () =>
        {
            db.ChangeTracker.Clear();
            var sessao = new SessaoAuditoria(db);
            await db.Database.OpenConnectionAsync(ct);
            try
            {
                await using var tx = await db.Database.BeginTransactionAsync(ct);
                try
                {
                    return await trabalho(sessao);
                }
                finally
                {
                    await tx.RollbackAsync(CancellationToken.None);
                    db.ChangeTracker.Clear();
                }
            }
            finally
            {
                if (!await sessao.LimparAsync(logger))
                {
                    SqlConnection.ClearPool((SqlConnection)db.Database.GetDbConnection());
                }

                await db.Database.CloseConnectionAsync();
            }
        });
    }
}
