using Almirante.Api.Data;
using Almirante.Api.Dtos;
using Almirante.Api.Entities;
using Almirante.Api.Infrastructure;
using Almirante.Api.Resources;
using System.Data;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Localization;

namespace Almirante.Api.Services;

public sealed record EventosLockOptions(int TimeoutMs = 10_000);

public sealed partial class EventosService(AlmiranteDbContext db, TimeProvider clock, ILogger<EventosService> logger, EventosLockOptions lockOptions,
    SinalAvisosNotificacoes sinal, DataCivil dataCivil, IStringLocalizer<NotificacoesTextos> textos)
{
    public static string RecursoDoGrupo(Guid grupoId) => $"evento-grupo:{grupoId:D}";

    private static readonly JsonSerializerOptions RespostaJsonOptions = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() },
    };

    public const string CodigoSemRespostaOriginal = "EVENTO_IDEMPOTENCIA_SEM_RESPOSTA_ORIGINAL";

    private const int SqlUnicidadeIndice = 2601;
    private const int SqlUnicidadeConstraint = 2627;

    public async Task<EventosResponse> ListAsync(DateOnly? dataInicial, DateOnly? dataFinal, CancellationToken ct)
    {
        var agora = clock.GetUtcNow();
        var (inicial, final) = dataInicial.HasValue && dataFinal.HasValue
            ? (dataInicial.Value, dataFinal.Value)
            : EventoRegras.PeriodoPadrao(agora);

        var eventos = await db.Eventos.AsNoTracking()
            .Where(e => e.Ativo && e.DataEvento >= inicial && e.DataEvento <= final)
            .OrderBy(e => e.DataEvento).ThenBy(e => e.Local).ThenBy(e => e.Id)
            .ToListAsync(ct);

        return new EventosResponse
        {
            Items = await MontarDtosAsync(eventos, ct),
            DataInicial = inicial,
            DataFinal = final,
            DataMinimaCadastro = EventoRegras.PrimeiroDiaDoMes(agora),
        };
    }

    public async Task<EventoDto?> GetByIdAsync(Guid id, CancellationToken ct)
    {
        var evento = await db.Eventos.AsNoTracking().SingleOrDefaultAsync(e => e.Id == id && e.Ativo, ct);
        return evento is null ? null : (await MontarDtosAsync([evento], ct))[0];
    }

    public async Task<IReadOnlyList<EventoParticipanteDto>> ListarDoParticipanteAsync(Guid membroId, Guid? eventoId, CancellationToken ct)
    {
        var linhas = await (
                from m in db.EventosMembros.AsNoTracking()
                join e in db.Eventos.AsNoTracking() on m.EventoId equals e.Id
                from l in db.Lancamentos.AsNoTracking().Where(l => l.Id == m.LancamentoId && l.Ativo).DefaultIfEmpty()
                where m.MembroId == membroId && m.Ativo && e.Ativo && (eventoId == null || e.Id == eventoId)
                orderby e.DataEvento, e.Local, e.Id
                select new
                {
                    Evento = e,
                    Cobranca = l == null ? null : new MinhaCobrancaDto(l.Valor, l.Vencimento, l.Status),
                })
            .ToListAsync(ct);

        var ids = linhas.Select(x => x.Evento.Id).ToList();
        var itensPorEvento = await ItensPorEventoAsync(ids, ct);
        var devolucoes = ids.Count == 0 ? [] : await db.Lancamentos.AsNoTracking()
            .Where(l => l.Ativo && l.MembroId == membroId && l.LancamentoOrigemId != null && l.EventoId != null && ids.Contains(l.EventoId.Value))
            .OrderBy(l => l.Vencimento).ThenBy(l => l.Id)
            .Select(l => new
            {
                EventoId = l.EventoId!.Value,
                Devolucao = new MinhaDevolucaoDto(l.Valor, l.Vencimento, l.Status, l.ValorPago, l.DataPagamento, l.DevolucaoJustificativa),
            })
            .ToListAsync(ct);
        var devolucoesPorEvento = devolucoes.ToLookup(d => d.EventoId, d => d.Devolucao);
        var estados = await CarregarEstadosAsync(linhas.Select(x => x.Evento).ToList(), rastrear: false, ct);

        return linhas.Select(x => new EventoParticipanteDto
        {
            ModalidadeCobranca = x.Evento.ModalidadeCobranca,
            Id = x.Evento.Id,
            Titulo = x.Evento.Titulo,
            Descricao = x.Evento.Descricao,
            DataEvento = x.Evento.DataEvento,
            Local = x.Evento.Local,
            Transporte = new TransporteDto(x.Evento.TransporteValor, x.Evento.TransporteEhGratis),
            Alimentacao = new AlimentacaoDto(x.Evento.AlimentacaoIndividual, x.Evento.AlimentacaoValor),
            SeguroObrigatorio = x.Evento.SeguroObrigatorio,
            ItensAdicionais = itensPorEvento[x.Evento.Id].ToList(),
            ValorPorMembro = x.Evento.ValorPorMembro,
            MinhaCobranca = MinhaCobranca(estados[x.Evento.Id], membroId, x.Cobranca),
            MinhasDevolucoes = devolucoesPorEvento[x.Evento.Id].ToList(),
        }).ToList();
    }

    // Issue #254: o autoatendimento recebe só a própria cobrança: recebido, saldo, crédito, composição por item e recebimentos.
    private static MinhaCobrancaDto? MinhaCobranca(EstadoEvento estado, Guid membroId, MinhaCobrancaDto? basica)
    {
        var participante = estado.Participantes.FirstOrDefault(p => p.MembroId == membroId && p.Ativo);
        var cobranca = participante is null ? null : estado.CobrancaDe(participante);
        if (basica is null || cobranca is null)
        {
            return basica;
        }

        var recebido = estado.Recebido(cobranca);
        var recebimentos = estado.Movimentos.Where(m => m.LancamentoId == cobranca.Id && m.Ativo)
            .OrderBy(m => m.Data).ThenBy(m => m.RegistradoEmUtc).Select(m => new MeuRecebimentoDto(m.Data, m.Valor)).ToList();
        if (recebimentos.Count == 0 && cobranca is { DataPagamento: { } data, ValorPago: { } pago })
        {
            recebimentos.Add(new MeuRecebimentoDto(data, pago));
        }

        var composicao = estado.Evento.ModalidadeCobranca == ModalidadeCobrancaEvento.RateioPorItem ? Composicao(estado, participante!) : null;
        return basica with
        {
            Recebido = recebido,
            Saldo = cobranca.Status == StatusLancamento.Pago && composicao is null ? 0m : RateioRegras.Saldo(cobranca.Valor, recebido),
            Credito = composicao?.Credito ?? 0m,
            Itens = composicao?.Parcelas ?? [],
            Extras = composicao?.Extras ?? [],
            Recebimentos = recebimentos,
        };
    }

    private async Task<IReadOnlyList<EventoDto>> MontarDtosAsync(IReadOnlyList<Evento> eventos, CancellationToken ct)
    {
        if (eventos.Count == 0)
        {
            return [];
        }

        var ids = eventos.Select(e => e.Id).ToList();
        var participantes = await db.EventosMembros.AsNoTracking()
            .Where(m => m.Ativo && ids.Contains(m.EventoId))
            .ToListAsync(ct);
        var lancamentos = await db.Lancamentos.AsNoTracking()
            .Where(l => l.Ativo && l.EventoId != null && ids.Contains(l.EventoId.Value) && (l.MembroId != null || l.VisitanteId != null))
            .ToListAsync(ct);

        var itensPorEvento = await ItensPorEventoAsync(ids, ct);

        var participantesPorEvento = participantes.ToLookup(p => p.EventoId);
        var lancamentosPorEvento = lancamentos.ToLookup(l => l.EventoId!.Value);
        var estados = await CarregarEstadosAsync(eventos, rastrear: false, ct);
        return eventos.Select(e => ComporDto(EventoMapping.ToDto(e,
            participantesPorEvento[e.Id].Where(p => p.MembroId is not null).Select(p => p.MembroId!.Value),
            lancamentosPorEvento[e.Id].Where(l => l.LancamentoOrigemId == null).Select(EventoMapping.ToLancamentoDto),
            lancamentosPorEvento[e.Id].Where(l => l.LancamentoOrigemId != null).Select(EventoMapping.ToDevolucaoDto),
            EventoMapping.Isencoes(participantesPorEvento[e.Id]),
            itensPorEvento[e.Id]), estados[e.Id])).ToList();
    }

    private async Task<ILookup<Guid, EventoItemAdicionalDto>> ItensPorEventoAsync(IReadOnlyCollection<Guid> eventoIds, CancellationToken ct)
    {
        var itens = await db.EventosItensAdicionais.AsNoTracking()
            .Where(i => i.Ativo && eventoIds.Contains(i.EventoId))
            .OrderBy(i => i.EventoId).ThenBy(i => i.Ordem)
            .Select(i => new { i.EventoId, i.Titulo, i.Valor })
            .ToListAsync(ct);
        return itens.ToLookup(i => i.EventoId, i => new EventoItemAdicionalDto(i.Titulo, i.Valor));
    }

    public async Task<RegistrarEventoResult> RegistrarAsync(RegistrarEventoRequest request, CancellationToken ct)
    {
        if (request.Custos is not null)
        {
            return await RegistrarRateioAsync(request, ct);
        }

        var conteudo = EventoRegras.Normalizar(request);
        var chave = EventoRegras.NormalizarIdempotencyKey(request.IdempotencyKey)!;
        var hash = EventoRegras.Hash(conteudo, request.EventoReferenciaId);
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
                var grupoId = Guid.NewGuid();
                var eventoId = grupoId;
                // Issue #238: um cadastro novo num passeio existente herda a situação operacional do passeio.
                (SituacaoOperacionalEvento Situacao, Guid? Por, DateTime? Em) situacaoDoPasseio = (SituacaoOperacionalEvento.Planejado, null, null);
                if (request.EventoReferenciaId is { } referenciaId)
                {
                    var grupoDaReferencia = await db.Eventos.AsNoTracking().Where(e => e.Id == referenciaId)
                        .Select(e => (Guid?)e.EventoGrupoId).SingleOrDefaultAsync(ct)
                        ?? throw ApiProblemException.NotFound("Evento de referência não encontrado.",
                            "eventoReferenciaId não existe ou está inativo.");
                    await TravarGrupoAsync(grupoDaReferencia, ct);

                    var referencia = await db.Eventos.AsNoTracking()
                        .SingleOrDefaultAsync(e => e.Id == referenciaId && e.Ativo, ct)
                        ?? throw ApiProblemException.NotFound("Evento de referência não encontrado.",
                            "eventoReferenciaId não existe ou está inativo.");
                    ValidarReferencia(referencia, conteudo);
                    grupoId = referencia.EventoGrupoId;
                    eventoId = Guid.NewGuid();
                    situacaoDoPasseio = (referencia.SituacaoOperacional, referencia.SituacaoRegistradaPorUsuarioId, referencia.SituacaoRegistradaEmUtc);
                }

                await ExigirMembrosExistentesAsync(conteudo.Membros, ct);
                if (request.EventoReferenciaId is not null)
                {
                    await ExigirSemConflitoNoGrupoAsync(grupoId, conteudo.Membros, null, ct);
                }

                var agora = clock.GetUtcNow().UtcDateTime;
                var evento = new Evento
                {
                    Id = eventoId,
                    EventoGrupoId = grupoId,
                    EventoReferenciaId = request.EventoReferenciaId,
                    Titulo = conteudo.Titulo,
                    Local = conteudo.Local,
                    CriadoPorUsuarioId = usuarioId,
                    CriadoEmUtc = agora,
                    SituacaoOperacional = situacaoDoPasseio.Situacao,
                    SituacaoRegistradaPorUsuarioId = situacaoDoPasseio.Por,
                    SituacaoRegistradaEmUtc = situacaoDoPasseio.Em,
                };
                AplicarConteudo(evento, conteudo);
                db.Eventos.Add(evento);
                var itens = NovosItens(evento.Id, conteudo.Itens, agora);
                db.EventosItensAdicionais.AddRange(itens);

                // Valor por membro zero (ex.: reunião de clube): os membros participam, mas nenhum lançamento é gerado.
                var participantes = new List<EventoMembro>(conteudo.Membros.Count);
                var lancamentos = new List<Lancamento>(conteudo.GeraCobranca ? conteudo.Membros.Count : 0);
                foreach (var membroId in conteudo.Membros)
                {
                    var lancamento = conteudo.GeraCobranca ? NovoLancamento(evento, membroId, agora) : null;
                    if (lancamento is not null)
                    {
                        lancamentos.Add(lancamento);
                    }

                    participantes.Add(NovoParticipante(evento, membroId, lancamento?.Id, agora));
                }

                db.Lancamentos.AddRange(lancamentos);
                db.EventosMembros.AddRange(participantes);
                // Uma notificação por participante deste cadastro, na mesma transação; o lançamento interno não gera outra de débito.
                db.Notificacoes.AddRange(NotificacoesFabrica.ParaEvento(evento, participantes, lancamentos, agora));
                var operacao = new EventoOperacao
                {
                    Id = Guid.NewGuid(),
                    UsuarioId = usuarioId,
                    IdempotencyKey = chave,
                    RequestHash = hash,
                    EventoId = eventoId,
                    CriadoEmUtc = agora,
                };
                db.EventosOperacoes.Add(operacao);

                await SalvarAsync(ct);

                var dto = EventoMapping.ToDto(evento,
                    participantes.Select(p => p.MembroId!.Value),
                    lancamentos.Select(EventoMapping.ToLancamentoDto),
                    itens: itens.Select(EventoMapping.ToItemDto));

                operacao.RespostaJson = JsonSerializer.Serialize(dto, RespostaJsonOptions);
                await SalvarAsync(ct);

                logger.LogInformation("Evento {EventoId} (grupo {EventoGrupoId}) criado por {UsuarioId} com {Participantes} participantes e {Quantidade} lançamentos de {ValorPorMembro}.",
                    eventoId, grupoId, usuarioId, participantes.Count, lancamentos.Count, evento.ValorPorMembro);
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

            var grupoId = request.EventoReferenciaId is { } refId
                ? await db.Eventos.AsNoTracking().Where(e => e.Id == refId).Select(e => e.EventoGrupoId).SingleOrDefaultAsync(ct)
                : Guid.Empty;
            await ExigirSemConflitoNoGrupoAsync(grupoId, conteudo.Membros, null, ct);
            throw ConflitoInesperado();
        }
    }

    private Task<EventoOperacao?> LerOperacaoAsync(Guid usuarioId, string chave, CancellationToken ct) =>
        db.EventosOperacoes.AsNoTracking().SingleOrDefaultAsync(o => o.UsuarioId == usuarioId && o.IdempotencyKey == chave, ct);

    private async Task<RegistrarEventoResult> ReplayAsync(EventoOperacao operacao, string hash, CancellationToken ct)
    {
        if (!string.Equals(operacao.RequestHash, hash, StringComparison.Ordinal))
        {
            throw ApiProblemException.Conflict("Chave de idempotência já usada com dados diferentes.",
                "O header Idempotency-Key informado já foi usado em uma operação de evento com dados diferentes.");
        }

        if (!await db.Eventos.AsNoTracking().AnyAsync(e => e.Id == operacao.EventoId && e.Ativo, ct))
        {
            throw ApiProblemException.Conflict("Evento da operação já foi excluído.",
                "Esta operação idempotente já criou um evento que depois foi excluído; use uma nova Idempotency-Key para cadastrar novamente.");
        }

        if (operacao.RespostaJson is null)
        {
            throw ApiProblemException.Conflict("Resposta original da operação indisponível.",
                "Esta operação foi registrada antes de a resposta original passar a ser guardada e o evento já foi criado. " +
                "Consulte o evento existente (GET /api/Eventos/{id}) em vez de reenviar a operação.",
                new Dictionary<string, object?> { ["codigo"] = CodigoSemRespostaOriginal, ["eventoId"] = operacao.EventoId });
        }

        var dto = JsonSerializer.Deserialize<EventoDto>(operacao.RespostaJson, RespostaJsonOptions)
            ?? throw new InvalidOperationException("Resposta original da operação idempotente ilegível.");
        return new RegistrarEventoResult(dto, false);
    }

    private void ValidarDataDeCadastro(DateOnly dataEvento)
    {
        var agora = clock.GetUtcNow();
        if (!EventoRegras.DataDeCadastroValida(dataEvento, agora))
        {
            throw ApiProblemException.Invalid(nameof(RegistrarEventoRequest.DataEvento), EventoRegras.MensagemDataDeCadastro(agora));
        }
    }

    private static void ValidarReferencia(Evento referencia, EventoNormalizado conteudo)
    {
        var erros = new Dictionary<string, string[]>();
        if (referencia.DataEvento != conteudo.DataEvento)
        {
            erros[nameof(RegistrarEventoRequest.DataEvento)] = ["dataEvento deve ser igual à do evento de referência."];
        }

        if (!string.Equals(EventoRegras.NormalizarLocal(referencia.Local), conteudo.Local, StringComparison.OrdinalIgnoreCase))
        {
            erros[nameof(RegistrarEventoRequest.Local)] = ["local deve corresponder ao do evento de referência."];
        }

        if (erros.Count > 0)
        {
            throw new ApiProblemException(StatusCodes.Status400BadRequest, "Dados inválidos.", errors: erros);
        }
    }

    public Task<EventoDto> UpdateAsync(UpdateEventoRequest request, CancellationToken ct) => UpdateCoreAsync(request, simular: false, ct);

    private async Task<EventoDto> UpdateCoreAsync(UpdateEventoRequest request, bool simular, CancellationToken ct)
    {
        var rateio = request.Custos is not null;
        var conteudo = rateio ? null! : EventoRegras.Normalizar(request);
        EventoRegras.TentarLerVersao(request.Versao, out var versao);
        var id = request.Id;
        var motivo = string.IsNullOrWhiteSpace(request.Motivo) ? null : request.Motivo.Trim();
        var notificou = false;

        try
        {
            var atualizado = await ExecutarAsync(async sessao =>
            {
                notificou = false;
                var agora = clock.GetUtcNow().UtcDateTime;

                await TravarGrupoDoEventoAsync(id, ct);
                await TravarCadastroAsync(id, versao, request.UsuarioResponsavelId, agora, ct);
                var modalidade = await db.Eventos.AsNoTracking().Where(e => e.Id == id).Select(e => e.ModalidadeCobranca).SingleAsync(ct);
                if (rateio != (modalidade == ModalidadeCobrancaEvento.RateioPorItem))
                {
                    throw ApiProblemException.Conflict("Modalidade de cobrança diferente.", rateio
                        ? "Este evento usa o valor por membro (modelo anterior) e não é convertido para rateio por item: envie transporte, alimentacao e seguroObrigatorio sem custos."
                        : "Este evento é rateado por item: envie custos (com o id de cada item) em vez de transporte, alimentacao, seguroObrigatorio e itensAdicionais.");
                }

                if (rateio)
                {
                    return await AtualizarRateioAsync(sessao, await db.Eventos.SingleAsync(e => e.Id == id, ct), request, ct);
                }

                var evento = await db.Eventos.Include(e => e.Membros.Where(m => m.Ativo)).SingleAsync(e => e.Id == id, ct);
                var participantes = evento.Membros.ToList();
                var itensAtuais = await db.EventosItensAdicionais.Where(i => i.EventoId == id && i.Ativo).OrderBy(i => i.Ordem).ToListAsync(ct);
                var itensAtuaisNormalizados = itensAtuais.Select(i => new EventoItemNormalizado(i.Titulo, i.Valor)).ToList();
                if (!conteudo.ItensInformados)
                {
                    conteudo = conteudo with { Itens = itensAtuaisNormalizados };
                }

                var itensMudaram = !conteudo.Itens.SequenceEqual(itensAtuaisNormalizados);
                var lancamentos = await db.Lancamentos.Where(l => l.EventoId == id && l.Ativo).ToListAsync(ct);
                var cobrancas = lancamentos.Where(l => l.LancamentoOrigemId == null).ToList();
                var devolucoes = lancamentos.Where(l => l.LancamentoOrigemId != null).ToList();
                var pagos = cobrancas.Where(l => l.Status == StatusLancamento.Pago).ToList();

                var atuais = participantes.Select(p => p.MembroId!.Value).ToHashSet();
                var novos = conteudo.Membros.ToHashSet();
                var removidos = participantes.Where(p => !novos.Contains(p.MembroId!.Value)).ToList();
                var adicionados = conteudo.Membros.Where(m => !atuais.Contains(m)).ToList();

                var dataMudou = conteudo.DataEvento != evento.DataEvento;
                var localMudou = !string.Equals(conteudo.Local, evento.Local, StringComparison.Ordinal);
                var custoMudou = conteudo.TransporteEhGratis != evento.TransporteEhGratis
                    || conteudo.TransporteValor != evento.TransporteValor
                    || conteudo.AlimentacaoIndividual != evento.AlimentacaoIndividual
                    || conteudo.AlimentacaoValor != evento.AlimentacaoValor
                    || conteudo.SeguroObrigatorio != evento.SeguroObrigatorio
                    || !EventoRegras.MesmaComposicaoDeValores(conteudo.Itens, itensAtuaisNormalizados)
                    || conteudo.ValorPorMembro != evento.ValorPorMembro;
                var reducao = conteudo.ValorPorMembro < evento.ValorPorMembro;
                var hoje = dataCivil.Hoje();

                // Issue #184: Atrasado é só um Pendente vencido (a rotina de vencimento o marca sozinha); apenas Pago trava o cadastro.
                // Issue #209: com Pago, o valor por membro ainda pode diminuir (quem pagou a mais recebe devolução) e participantes podem
                // sair conforme ExigirRemocaoDePagantesPermitida; aumento, outra composição com o mesmo total, inclusão e data seguem travados.
                if (pagos.Count > 0)
                {
                    if ((custoMudou && !reducao) || dataMudou || adicionados.Count > 0)
                    {
                        throw ApiProblemException.Conflict("Evento com lançamento Pago.",
                            "Com lançamento Pago, o valor por membro só pode diminuir (aumento ou outra composição com o mesmo total retorna 409), " +
                            "participantes não podem ser incluídos e a data não muda. Local, título e descrição podem ser corrigidos.");
                    }

                    ExigirRemocaoDePagantesPermitida(evento, removidos, pagos, devolucoes, hoje);
                }

                if (dataMudou && conteudo.DataEvento < EventoRegras.PrimeiroDiaDoMes(clock.GetUtcNow()))
                {
                    throw ApiProblemException.Invalid(nameof(UpdateEventoRequest.DataEvento),
                        $"dataEvento alterada deve ser a partir de {EventoRegras.PrimeiroDiaDoMes(clock.GetUtcNow()):yyyy-MM-dd} (primeiro dia do mês atual, UTC).");
                }

                if ((dataMudou || localMudou) &&
                    await db.Eventos.AnyAsync(e => e.EventoGrupoId == evento.EventoGrupoId && e.Id != id && e.Ativo, ct))
                {
                    throw ApiProblemException.Conflict("Data e local são compartilhados com outros cadastros do passeio.",
                        "Existe mais de um cadastro ativo neste passeio; data e local não podem ser alterados por um PUT isolado.");
                }

                var aDevolver = reducao ? DevolucoesPorReducao(pagos, devolucoes, conteudo.ValorPorMembro) : [];

                // Valor por membro que passa a zero cancela as cobranças em aberto; as Pagas ficam (histórico do caixa) e geram devolução.
                var cancelaCobrancas = EventoRegras.GeraCobranca(evento.ValorPorMembro) && !conteudo.GeraCobranca
                    && cobrancas.Any(l => l.Status != StatusLancamento.Pago);

                if ((removidos.Count > 0 || cancelaCobrancas || aDevolver.Count > 0) && motivo is null)
                {
                    throw ApiProblemException.Invalid(nameof(UpdateEventoRequest.Motivo),
                        "motivo é obrigatório (1–255 caracteres) quando a alteração remove participantes, zera o valor de um evento com cobranças ou gera devoluções.");
                }

                if (adicionados.Count > 0)
                {
                    await ExigirMembrosExistentesAsync(adicionados, ct);
                    await ExigirSemConflitoNoGrupoAsync(evento.EventoGrupoId, adicionados, id, ct);
                }

                AplicarConteudo(evento, conteudo);
                evento.AtualizadoPorUsuarioId = request.UsuarioResponsavelId;
                evento.AtualizadoEmUtc = agora;

                var itensVigentes = itensAtuais;
                if (itensMudaram)
                {
                    foreach (var item in itensAtuais)
                    {
                        item.Ativo = false;
                        item.DesativadoEmUtc = agora;
                    }

                    itensVigentes = NovosItens(id, conteudo.Itens, agora);
                    db.EventosItensAdicionais.AddRange(itensVigentes);
                }

                var removidosIds = removidos.Select(r => r.MembroId!.Value).ToHashSet();
                var descricao = EventoRegras.DescricaoLancamento(conteudo.Titulo, conteudo.DataEvento);
                foreach (var lancamento in cobrancas)
                {
                    var emAberto = lancamento.Status != StatusLancamento.Pago;
                    if (emAberto && (cancelaCobrancas || (lancamento.MembroId is { } m && removidosIds.Contains(m))))
                    {
                        lancamento.Ativo = false;
                        lancamento.DataAtualizacao = agora;
                        lancamento.AtualizadoPorUsuarioId = request.UsuarioResponsavelId;
                        continue;
                    }

                    var valorDoEvento = lancamento.ValorAjustado ? lancamento.Valor : conteudo.ValorPorMembro;
                    if (lancamento.Descricao != descricao ||
                        (emAberto && (lancamento.Valor != valorDoEvento || lancamento.Vencimento != conteudo.DataEvento)))
                    {
                        if (emAberto)
                        {
                            lancamento.Valor = valorDoEvento;
                            lancamento.Vencimento = conteudo.DataEvento;
                            // Vencimento que ainda não passou tira do atraso; um vencido fica para a rotina, que marca e notifica.
                            if (lancamento.Status == StatusLancamento.Atrasado && lancamento.Vencimento >= hoje)
                            {
                                lancamento.Status = StatusLancamento.Pendente;
                            }
                        }

                        lancamento.Descricao = descricao;
                        lancamento.DataAtualizacao = agora;
                        lancamento.AtualizadoPorUsuarioId = request.UsuarioResponsavelId;
                    }
                }

                var descricaoDevolucao = DevolucaoRegras.Descricao(conteudo.Titulo, conteudo.DataEvento);
                foreach (var devolucao in devolucoes.Where(d => d.Descricao != descricaoDevolucao))
                {
                    devolucao.Descricao = descricaoDevolucao;
                    devolucao.DataAtualizacao = agora;
                    devolucao.AtualizadoPorUsuarioId = request.UsuarioResponsavelId;
                }

                foreach (var participante in removidos)
                {
                    participante.Ativo = false;
                    participante.DesativadoEmUtc = agora;
                }

                var mantidos = participantes.Where(p => p.Ativo).ToList();
                var novosLancamentos = new List<Lancamento>();
                if (cancelaCobrancas)
                {
                    var desativadas = cobrancas.Where(l => !l.Ativo).Select(l => l.Id).ToHashSet();
                    foreach (var participante in mantidos.Where(p => p.LancamentoId is { } l && desativadas.Contains(l)))
                    {
                        participante.LancamentoId = null;
                    }
                }
                else if (conteudo.GeraCobranca)
                {
                    // Evento que passa a ter valor: quem participava sem cobrança ganha o lançamento pendente agora.
                    var comCobranca = cobrancas.Where(l => l.Ativo && l.MembroId is not null).Select(l => l.MembroId!.Value).ToHashSet();
                    foreach (var participante in mantidos.Where(p => !p.Isento && !comCobranca.Contains(p.MembroId!.Value)))
                    {
                        var lancamento = NovoLancamento(evento, participante.MembroId!.Value, agora);
                        novosLancamentos.Add(lancamento);
                        db.Lancamentos.Add(lancamento);
                        participante.LancamentoId = lancamento.Id;
                    }
                }

                foreach (var membroId in adicionados)
                {
                    var lancamento = conteudo.GeraCobranca ? NovoLancamento(evento, membroId, agora) : null;
                    if (lancamento is not null)
                    {
                        novosLancamentos.Add(lancamento);
                        db.Lancamentos.Add(lancamento);
                    }

                    db.EventosMembros.Add(NovoParticipante(evento, membroId, lancamento?.Id, agora));
                }

                var novasDevolucoes = aDevolver
                    .Select(d => DevolucaoRegras.Nova(d.Origem, d.Valor, evento.Titulo, evento.DataEvento, hoje, motivo!, agora))
                    .ToList();
                AdicionarDevolucoes(novasDevolucoes, evento.Titulo, agora);

                if (removidos.Count > 0 || cancelaCobrancas)
                {
                    await sessao.DefinirContextoAuditoriaAsync(request.UsuarioResponsavelId, request.IpResponsavel, motivo!, ct);
                }

                await SalvarAsync(ct);
                notificou = novasDevolucoes.Count > 0;

                logger.LogInformation("Evento {EventoId} atualizado por {UsuarioId}: {Adicionados} adicionados, {Removidos} removidos, " +
                    "{LancamentosCriados} lançamentos criados, cobranças canceladas: {Canceladas}, {Devolucoes} devoluções geradas.",
                    id, request.UsuarioResponsavelId, adicionados.Count, removidos.Count, novosLancamentos.Count, cancelaCobrancas, novasDevolucoes.Count);

                var ativos = cobrancas.Where(l => l.Ativo).Concat(novosLancamentos).ToList();
                return EventoMapping.ToDto(evento,
                    mantidos.Select(p => p.MembroId!.Value).Concat(adicionados),
                    ativos.Select(EventoMapping.ToLancamentoDto),
                    devolucoes.Concat(novasDevolucoes).Select(EventoMapping.ToDevolucaoDto),
                    EventoMapping.Isencoes(mantidos),
                    itensVigentes.Select(EventoMapping.ToItemDto));
            }, ct, simular);

            if (notificou && !simular)
            {
                sinal.Sinalizar();
            }

            return atualizado;
        }
        catch (ViolacaoUnicidadeException)
        {
            db.ChangeTracker.Clear();
            var grupoId = await db.Eventos.AsNoTracking().Where(e => e.Id == id).Select(e => e.EventoGrupoId).SingleOrDefaultAsync(ct);
            await ExigirSemConflitoNoGrupoAsync(grupoId, rateio ? request.Membros ?? [] : conteudo.Membros, id, ct);
            throw ConflitoInesperado();
        }
    }

    private static void ExigirRemocaoDePagantesPermitida(Evento evento, IReadOnlyCollection<EventoMembro> removidos,
        IReadOnlyCollection<Lancamento> pagos, IReadOnlyCollection<Lancamento> devolucoes, DateOnly hoje)
    {
        if (removidos.Count == 0 || evento.DataEvento <= hoje)
        {
            return;
        }

        var removidosIds = removidos.Select(r => r.MembroId!.Value).ToHashSet();
        var bloqueados = pagos
            .Where(p => p.MembroId is { } m && removidosIds.Contains(m)
                && !DevolucaoRegras.EstornoConcluido(p, devolucoes.Where(d => d.LancamentoOrigemId == p.Id).ToList()))
            .Select(p => p.MembroId!.Value)
            .Distinct()
            .Order()
            .ToList();
        if (bloqueados.Count > 0)
        {
            throw ApiProblemException.Conflict("Participante com pagamento.",
                "Antes da data do evento, quem já pagou só pode ser removido depois do estorno concluído: gere a devolução em " +
                "POST /api/Eventos/{id}/Participantes/{membroId}/Estorno e dê baixa nela em POST /api/Lancamentos/{id}/Devolucao. " +
                "Membros: " + string.Join(", ", bloqueados) + ".",
                new Dictionary<string, object?> { ["membrosComPagamento"] = bloqueados });
        }
    }

    private static List<(Lancamento Origem, decimal Valor)> DevolucoesPorReducao(IEnumerable<Lancamento> pagos,
        IReadOnlyCollection<Lancamento> devolucoes, decimal novoValorPorMembro)
    {
        var resultado = new List<(Lancamento Origem, decimal Valor)>();
        foreach (var pago in pagos.Where(p => !p.ValorAjustado).OrderBy(p => p.MembroId).ThenBy(p => p.Id))
        {
            var valor = DevolucaoRegras.PorReducao(ValorPagoConhecido(pago), novoValorPorMembro,
                devolucoes.Where(d => d.LancamentoOrigemId == pago.Id).Sum(d => d.Valor));
            if (valor > 0)
            {
                resultado.Add((pago, valor));
            }
        }

        return resultado;
    }

    private static decimal ValorPagoConhecido(Lancamento pago) => pago.ValorPago ?? throw ApiProblemException.Conflict(
        "Pagamento sem dados de liquidação.",
        "Há lançamento Pago sem data e valor de pagamento registrados (\"Pago\" histórico). Registre o pagamento em " +
        "POST /api/Lancamentos/{id}/Pagamento antes de gerar devoluções.",
        new Dictionary<string, object?> { ["lancamentoId"] = pago.Id });

    private void AdicionarDevolucoes(IReadOnlyCollection<Lancamento> devolucoes, string tituloEvento, DateTime agora)
    {
        db.Lancamentos.AddRange(devolucoes);
        db.Notificacoes.AddRange(devolucoes.Where(d => d.MembroId is not null).Select(d => NotificacoesFabrica.DevolucaoEvento(textos, d, tituloEvento, agora)));
    }

    public async Task<EventoDto> EstornarParticipanteAsync(EstornarParticipanteRequest request, CancellationToken ct)
    {
        EventoRegras.TentarLerVersao(request.Versao, out var versao);
        var id = request.Id;
        var membroId = request.MembroId;
        var motivo = request.Motivo!.Trim();

        var dto = await ExecutarAsync(async _ =>
        {
            var agora = clock.GetUtcNow().UtcDateTime;
            await TravarGrupoDoEventoAsync(id, ct);
            await TravarCadastroAsync(id, versao, request.UsuarioResponsavelId, agora, ct);

            var evento = await db.Eventos.AsNoTracking().SingleAsync(e => e.Id == id, ct);
            if (evento.ModalidadeCobranca == ModalidadeCobrancaEvento.RateioPorItem)
            {
                return await EstornarRateioAsync(evento, request, motivo, agora, ct);
            }

            var lancamentos = await db.Lancamentos.Where(l => l.EventoId == id && l.Ativo && l.MembroId == membroId).ToListAsync(ct);
            if (lancamentos.Count == 0 &&
                !await db.EventosMembros.AsNoTracking().AnyAsync(m => m.EventoId == id && m.MembroId == membroId && m.Ativo, ct))
            {
                throw ApiProblemException.NotFound("Participante não encontrado.",
                    "O membro não participa deste evento e não tem lançamento ativo nele.");
            }

            var devolucoes = lancamentos.Where(l => l.LancamentoOrigemId != null).ToList();
            var hoje = dataCivil.Hoje();
            var novas = new List<Lancamento>();
            foreach (var pago in lancamentos.Where(l => l.LancamentoOrigemId == null && l.Status == StatusLancamento.Pago).OrderBy(l => l.Id))
            {
                var retido = DevolucaoRegras.Retido(ValorPagoConhecido(pago),
                    devolucoes.Where(d => d.LancamentoOrigemId == pago.Id).Sum(d => d.Valor));
                if (retido > 0)
                {
                    novas.Add(DevolucaoRegras.Nova(pago, retido, evento.Titulo, evento.DataEvento, hoje, motivo, agora));
                }
            }

            if (novas.Count == 0)
            {
                throw ApiProblemException.Conflict("Nada a devolver.",
                    "O membro não tem pagamento registrado neste evento, ou todo o valor pago já foi devolvido ou está em devolução.");
            }

            AdicionarDevolucoes(novas, evento.Titulo, agora);
            await SalvarAsync(ct);

            logger.LogInformation("Estorno de {MembroId} no evento {EventoId} por {UsuarioId}: {Devolucoes} devoluções, total {Total}.",
                membroId, id, request.UsuarioResponsavelId, novas.Count, novas.Sum(d => d.Valor));
            return (await MontarDtosAsync([evento], ct))[0];
        }, ct);

        sinal.Sinalizar();
        return dto;
    }

    // Issue #238: registra a situação operacional do passeio inteiro, sob o lock do passeio e com a versão do cadastro informado. O trigger
    // TR_eventos_SituacaoHistorico grava cada mudança com o responsável, o IP e o motivo do SESSION_CONTEXT.
    public async Task<EventoDto> RegistrarSituacaoAsync(RegistrarSituacaoEventoRequest request, CancellationToken ct)
    {
        EventoRegras.TentarLerVersao(request.Versao, out var versao);
        var id = request.Id;
        var situacao = request.Situacao!.Value;
        var motivo = FormacaoBanco.Opcional(request.Motivo);

        return await ExecutarAsync(async sessao =>
        {
            var agora = clock.GetUtcNow().UtcDateTime;
            await TravarGrupoDoEventoAsync(id, ct);
            await TravarCadastroAsync(id, versao, request.UsuarioResponsavelId, agora, ct);

            var evento = await db.Eventos.AsNoTracking().SingleAsync(e => e.Id == id, ct);
            EventoRegras.ConferirSituacao(situacao, evento.DataEvento, dataCivil.Hoje());
            await sessao.DefinirContextoFormacaoAsync(request.UsuarioResponsavelId, request.IpResponsavel, EventoRegras.AcaoSituacao, motivo, ct);
            var usuario = request.UsuarioResponsavelId;
            await db.Database.ExecuteSqlInterpolatedAsync(
                $"UPDATE dbo.eventos SET SituacaoOperacional = {(int)situacao}, SituacaoRegistradaPorUsuarioId = {usuario}, SituacaoRegistradaEmUtc = {agora}, AtualizadoEmUtc = {agora}, AtualizadoPorUsuarioId = {usuario} WHERE EventoGrupoId = {evento.EventoGrupoId} AND Ativo = 1",
                ct);

            logger.LogInformation("Passeio {EventoGrupoId} marcado como {Situacao} por {UsuarioId}.", evento.EventoGrupoId, situacao, usuario);
            var atualizado = await db.Eventos.AsNoTracking().SingleAsync(e => e.Id == id, ct);
            return (await MontarDtosAsync([atualizado], ct))[0];
        }, ct);
    }

    public async Task DeleteAsync(DeleteEventoRequest request, CancellationToken ct)
    {
        EventoRegras.TentarLerVersao(request.Versao, out var versao);
        var id = request.Id;
        var motivo = request.Motivo!.Trim();

        await ExecutarAsync<bool>(async sessao =>
        {
            var agora = clock.GetUtcNow().UtcDateTime;
            await TravarGrupoDoEventoAsync(id, ct);
            await TravarCadastroAsync(id, versao, request.UsuarioResponsavelId, agora, ct);

            // Issue #209: a exclusão só passa quando nenhum pagamento ficou retido (todo valor pago devolvido e baixado).
            var pagos = await db.Lancamentos.AsNoTracking()
                .Where(l => l.EventoId == id && l.Ativo && l.LancamentoOrigemId == null && l.Status == StatusLancamento.Pago).ToListAsync(ct);
            var devolucoes = await db.Lancamentos.AsNoTracking()
                .Where(l => l.EventoId == id && l.Ativo && l.LancamentoOrigemId != null).ToListAsync(ct);
            // Evento rateado (issue #252): o recebido de cada cobrança, pago ou parcial, precisa ter sido devolvido por inteiro.
            var recebidoRateio = await db.MovimentacoesCaixa.AsNoTracking()
                .Where(m => m.Ativo && m.Lancamento!.Ativo && m.Lancamento.EventoId == id && m.Lancamento.LancamentoOrigemId == null
                    && m.Lancamento.TipoFluxo == TipoFluxoLancamento.Entrada && m.Origem == OrigemMovimentacao.Recebimento)
                .SumAsync(m => (decimal?)m.Valor, ct) ?? 0m;
            var rateado = await db.Eventos.AsNoTracking().AnyAsync(e => e.Id == id && e.ModalidadeCobranca == ModalidadeCobrancaEvento.RateioPorItem, ct);
            if (devolucoes.Any(d => d.Status != StatusLancamento.Pago) || (rateado && recebidoRateio > devolucoes.Sum(d => d.Valor)) ||
                (!rateado && pagos.Any(p => DevolucaoRegras.TemValorRetido(p, devolucoes.Where(d => d.LancamentoOrigemId == p.Id)))))
            {
                throw ApiProblemException.Conflict("Evento com valor retido.",
                    "O cadastro não pode ser excluído enquanto algum pagamento não tiver sido totalmente estornado (devoluções geradas e baixadas). " +
                    "Nenhum registro foi alterado.");
            }

            await sessao.DefinirContextoAuditoriaAsync(request.UsuarioResponsavelId, request.IpResponsavel, motivo, ct);

            var eventos = await db.Database.ExecuteSqlInterpolatedAsync(
                $"UPDATE dbo.eventos SET Ativo = 0 WHERE Id = {id} AND Ativo = 1", ct);
            if (eventos != 1)
            {
                throw new InvalidOperationException("Evento travado não pôde ser desativado.");
            }

            await db.Database.ExecuteSqlInterpolatedAsync(
                $"UPDATE dbo.evento_membros SET Ativo = 0, DesativadoEmUtc = {agora} WHERE EventoId = {id} AND Ativo = 1", ct);
            // Pagamentos e devoluções baixadas ficam ativos: são o histórico do caixa (entrada e saída que de fato aconteceram).
            await db.Database.ExecuteSqlInterpolatedAsync(
                $"UPDATE dbo.Lancamentos SET Ativo = 0, DataAtualizacao = {agora}, AtualizadoPorUsuarioId = {request.UsuarioResponsavelId} WHERE EventoId = {id} AND Ativo = 1 AND Status <> {(int)StatusLancamento.Pago} AND NOT EXISTS (SELECT 1 FROM dbo.movimentacoes_caixa m WHERE m.LancamentoId = dbo.Lancamentos.Id AND m.Ativo = 1)", ct);

            logger.LogInformation("Evento {EventoId} excluído logicamente por {UsuarioId}.", id, request.UsuarioResponsavelId);
            return true;
        }, ct);
    }

    private async Task TravarGrupoAsync(Guid grupoId, CancellationToken ct)
    {
        var codigo = new SqlParameter("@codigo", SqlDbType.Int) { Direction = ParameterDirection.Output };
        await db.Database.ExecuteSqlRawAsync(
            "EXEC @codigo = sys.sp_getapplock @Resource = @recurso, @LockMode = N'Exclusive', @LockOwner = N'Transaction', @LockTimeout = @espera;",
            [codigo, new SqlParameter("@recurso", RecursoDoGrupo(grupoId)), new SqlParameter("@espera", lockOptions.TimeoutMs)], ct);

        ConferirLockDoGrupo((int)codigo.Value, grupoId, logger);
    }

    internal static void ConferirLockDoGrupo(int resultado, Guid grupoId, ILogger logger)
    {
        if (resultado >= 0)
        {
            return;
        }

        if (resultado == -999)
        {
            throw new InvalidOperationException("sp_getapplock recusou os parâmetros do lock do passeio.");
        }

        logger.LogWarning("Lock do passeio {EventoGrupoId} não adquirido (sp_getapplock {Resultado}).", grupoId, resultado);
        throw ApiProblemException.Conflict("Passeio em uso por outra operação.",
            "Outra operação está alterando este passeio agora. Nada foi alterado; tente novamente em instantes.");
    }

    private async Task TravarGrupoDoEventoAsync(Guid eventoId, CancellationToken ct)
    {
        var grupoId = await db.Eventos.AsNoTracking().Where(e => e.Id == eventoId).Select(e => (Guid?)e.EventoGrupoId).SingleOrDefaultAsync(ct)
            ?? throw ApiProblemException.NotFound("Evento não encontrado.");
        await TravarGrupoAsync(grupoId, ct);
    }

    private async Task TravarCadastroAsync(Guid id, byte[] versao, Guid usuarioId, DateTime agora, CancellationToken ct)
    {
        var linhas = await db.Database.ExecuteSqlInterpolatedAsync(
            $"UPDATE dbo.eventos SET AtualizadoEmUtc = {agora}, AtualizadoPorUsuarioId = {usuarioId} WHERE Id = {id} AND Ativo = 1 AND Versao = {versao}", ct);
        if (linhas == 1)
        {
            return;
        }

        var ativo = await db.Eventos.AsNoTracking().Where(e => e.Id == id).Select(e => (bool?)e.Ativo).SingleOrDefaultAsync(ct);
        if (ativo != true)
        {
            throw ApiProblemException.NotFound("Evento não encontrado.");
        }

        throw ApiProblemException.Conflict("Versão do evento desatualizada.",
            "O cadastro foi alterado por outra operação (inclusive mudança de status de um lançamento). Consulte novamente e reenvie com a nova versao.");
    }

    private async Task ExigirMembrosExistentesAsync(IReadOnlyCollection<Guid> membros, CancellationToken ct)
    {
        var existentes = await db.Usuarios.FromSqlRaw("SELECT * FROM dbo.Usuarios WITH (REPEATABLEREAD)").AsNoTracking()
            .Where(u => u.Ativo && membros.Contains(u.Id)).Select(u => u.Id).ToListAsync(ct);
        var faltantes = membros.Except(existentes).OrderBy(m => m).ToList();
        if (faltantes.Count > 0)
        {
            throw new ApiProblemException(StatusCodes.Status400BadRequest, "Dados inválidos.",
                errors: new Dictionary<string, string[]> { ["Membros"] = ["membros inexistentes: " + string.Join(", ", faltantes) + "."] },
                extensions: new Dictionary<string, object?> { ["membrosInexistentes"] = faltantes });
        }
    }

    private async Task ExigirSemConflitoNoGrupoAsync(Guid grupoId, IReadOnlyCollection<Guid> membros, Guid? ignorarEventoId, CancellationToken ct)
    {
        if (grupoId == Guid.Empty)
        {
            return;
        }

        var conflitos = await db.EventosMembros.AsNoTracking()
            .Where(m => m.Ativo && m.EventoGrupoId == grupoId && m.MembroId != null && membros.Contains(m.MembroId.Value)
                && (ignorarEventoId == null || m.EventoId != ignorarEventoId))
            .Select(m => m.MembroId!.Value).Distinct().ToListAsync(ct);
        if (conflitos.Count > 0)
        {
            conflitos.Sort();
            throw ApiProblemException.Conflict("Membro já participa de outro cadastro ativo deste passeio.",
                "Cada membro só pode pertencer a um grupo ativo por passeio: " + string.Join(", ", conflitos) + ".",
                new Dictionary<string, object?> { ["membrosConflitantes"] = conflitos });
        }
    }

    private static void AplicarConteudo(Evento evento, EventoNormalizado conteudo)
    {
        evento.Titulo = conteudo.Titulo;
        evento.Descricao = conteudo.Descricao;
        evento.DataEvento = conteudo.DataEvento;
        evento.Local = conteudo.Local;
        evento.TransporteEhGratis = conteudo.TransporteEhGratis;
        evento.TransporteValor = conteudo.TransporteValor;
        evento.AlimentacaoIndividual = conteudo.AlimentacaoIndividual;
        evento.AlimentacaoValor = conteudo.AlimentacaoValor;
        evento.SeguroObrigatorio = conteudo.SeguroObrigatorio;
        evento.ItensAdicionaisValor = conteudo.ItensAdicionaisValor;
        evento.ValorPorMembro = conteudo.ValorPorMembro;
    }

    private static List<EventoItemAdicional> NovosItens(Guid eventoId, IEnumerable<EventoItemNormalizado> itens, DateTime agora) =>
        itens.Select((item, ordem) => new EventoItemAdicional
        {
            Id = Guid.NewGuid(),
            EventoId = eventoId,
            Ordem = ordem,
            Titulo = item.Titulo,
            Valor = item.Valor,
            Ativo = true,
            CriadoEmUtc = agora,
        }).ToList();

    private static Lancamento NovoLancamento(Evento evento, Guid membroId, DateTime agora) => new()
    {
        Id = Guid.NewGuid(),
        MembroId = membroId,
        Finalidade = null,
        Descricao = EventoRegras.DescricaoLancamento(evento.Titulo, evento.DataEvento),
        Categoria = CategoriaLancamento.Evento,
        Valor = evento.ValorPorMembro,
        Vencimento = evento.DataEvento,
        Status = StatusLancamento.Pendente,
        TipoFluxo = TipoFluxoLancamento.Entrada,
        DataCriacao = agora,
        Ativo = true,
        EventoId = evento.Id,
    };

    private static EventoMembro NovoParticipante(Evento evento, Guid membroId, Guid? lancamentoId, DateTime agora) => new()
    {
        Id = Guid.NewGuid(),
        EventoId = evento.Id,
        EventoGrupoId = evento.EventoGrupoId,
        MembroId = membroId,
        LancamentoId = lancamentoId,
        Ativo = true,
        CriadoEmUtc = agora,
    };

    private async Task SalvarAsync(CancellationToken ct)
    {
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            throw ApiProblemException.Conflict("Versão do evento desatualizada.",
                "O cadastro foi alterado por outra operação. Consulte novamente e reenvie com a nova versao.");
        }
        catch (DbUpdateException ex) when (ex.InnerException is SqlException { Number: SqlUnicidadeIndice or SqlUnicidadeConstraint })
        {
            throw new ViolacaoUnicidadeException();
        }
    }

    private Task<T> ExecutarAsync<T>(Func<SessaoAuditoria, Task<T>> trabalho, CancellationToken ct, bool simular = false)
    {
        if (!db.Database.IsRelational())
        {
            throw new NotSupportedException("Eventos exigem SQL Server (transação, rowversion, trigger e SESSION_CONTEXT).");
        }

        return simular ? SimularEmTransacaoAsync(trabalho, ct) : SessaoAuditoria.ExecutarEmTransacaoAsync(db, logger, trabalho, ct);
    }

    private static ApiProblemException ConflitoInesperado() => ApiProblemException.Conflict("Conflito de concorrência.",
        "Outra operação alterou os mesmos dados simultaneamente. Consulte novamente e tente de novo.");

    private sealed class ViolacaoUnicidadeException : Exception;

}

internal static class EventoMapping
{
    public static EventoItemAdicionalDto ToItemDto(EventoItemAdicional i) => new(i.Titulo, i.Valor);

    public static EventoLancamentoDto ToLancamentoDto(Lancamento l) =>
        new(l.Id, l.MembroId, l.Valor, l.Status, l.ValorPago, l.ValorAjustado, l.VisitanteId);

    public static IEnumerable<EventoIsencaoDto> Isencoes(IEnumerable<EventoMembro> participantes) => participantes
        .Where(p => p.Isento)
        .Select(p => new EventoIsencaoDto(p.MembroId!.Value, p.IsencaoLancamentoId!.Value, p.IsencaoMotivo!, p.IsentoPorUsuarioId!.Value,
            p.IsentoEmUtc!.Value));

    public static EventoDevolucaoDto ToDevolucaoDto(Lancamento d) => new(d.Id, d.MembroId ?? d.VisitanteId, d.LancamentoOrigemId!.Value, d.Valor,
        d.Vencimento, d.Status, d.ValorPago, d.DataPagamento, d.DevolucaoMotivo, d.DevolucaoJustificativa);

    public static EventoDto ToDto(Evento e, IEnumerable<Guid> membros, IEnumerable<EventoLancamentoDto> lancamentos,
        IEnumerable<EventoDevolucaoDto>? devolucoes = null, IEnumerable<EventoIsencaoDto>? isencoes = null,
        IEnumerable<EventoItemAdicionalDto>? itens = null)
    {
        var listaMembros = membros.OrderBy(m => m).ToList();
        var listaLancamentos = lancamentos.OrderBy(l => l.MembroId).ThenBy(l => l.Id).ToList();
        var listaDevolucoes = (devolucoes ?? []).OrderBy(d => d.MembroId).ThenBy(d => d.Vencimento).ThenBy(d => d.Id).ToList();
        var totais = EventoRegras.Totais(e.ValorPorMembro, listaLancamentos, listaDevolucoes);
        return new EventoDto
        {
            Id = e.Id,
            EventoGrupoId = e.EventoGrupoId,
            EventoReferenciaId = e.EventoReferenciaId,
            Titulo = e.Titulo,
            Descricao = e.Descricao,
            DataEvento = e.DataEvento,
            Local = e.Local,
            Transporte = new TransporteDto(e.TransporteValor, e.TransporteEhGratis),
            Alimentacao = new AlimentacaoDto(e.AlimentacaoIndividual, e.AlimentacaoValor),
            SeguroObrigatorio = e.SeguroObrigatorio,
            ItensAdicionais = (itens ?? []).ToList(),
            Membros = listaMembros,
            QuantidadeMembros = listaMembros.Count,
            ValorPorMembro = e.ValorPorMembro,
            Total = totais.Estimado,
            TotalEstimado = totais.Estimado,
            TotalPago = totais.Pago,
            ValorAReceber = totais.AReceber,
            TotalDevolvido = totais.Devolvido,
            Ativo = e.Ativo,
            SituacaoOperacional = e.SituacaoOperacional,
            Versao = EventoRegras.VersaoParaTexto(e.Versao),
            Lancamentos = listaLancamentos,
            Devolucoes = listaDevolucoes,
            Isencoes = (isencoes ?? []).OrderBy(i => i.MembroId).ToList(),
            ModalidadeCobranca = e.ModalidadeCobranca,
        };
    }
}
