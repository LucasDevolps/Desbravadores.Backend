using System.Data;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Almirante.Api.Data;
using Almirante.Api.Dtos;
using Almirante.Api.Entities;
using Almirante.Api.Infrastructure;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace Almirante.Api.Services;

// Issue #252: recebimentos sucessivos de uma cobrança (Entrada), com data, valor e distribuição entre os itens dela, numa única operação
// idempotente. Vale para cobranças avulsas (mensalidade, doação) e para as de evento rateado; as de evento por membro seguem no /Pagamento.
public sealed class RecebimentosService(AlmiranteDbContext db, TimeProvider clock, DataCivil dataCivil, EventosLockOptions lockOptions,
    ILogger<RecebimentosService> logger)
{
    private const int SqlUnicidadeIndice = 2601;
    private const int SqlUnicidadeConstraint = 2627;

    private sealed record ItemCobranca(Guid? ParcelaId, Guid? ExtraId, Guid AlvoPublico, string Titulo, decimal Valor);

    public async Task<RegistrarRecebimentoResultado?> RegistrarAsync(RegistrarRecebimentoRequest request, CancellationToken ct)
    {
        var chave = EventoRegras.NormalizarIdempotencyKey(request.IdempotencyKey)!;
        var hash = Hash(request);
        if (await LerPorChaveAsync(chave, ct) is { } anterior)
        {
            return await ReplayAsync(anterior, request.LancamentoId, hash, ct);
        }

        try
        {
            return await ExecutarAsync(async () =>
            {
                var lancamento = await CarregarCobrancaAsync(request.LancamentoId, request.UsuarioResponsavelId, ct);
                if (lancamento is null)
                {
                    return null;
                }

                var agora = clock.GetUtcNow().UtcDateTime;
                var hoje = dataCivil.Hoje();
                var movimentos = await db.MovimentacoesCaixa.Where(m => m.LancamentoId == lancamento.Id).ToListAsync(ct);
                await ExigirRecebivelAsync(lancamento, movimentos, ct);
                var ativos = movimentos.Where(m => m.Ativo).ToList();
                var recebido = ativos.Sum(m => m.Valor);
                var saldo = lancamento.Valor - recebido;
                var valor = request.Valor!.Value;
                if (saldo <= 0)
                {
                    throw ApiProblemException.Conflict("Nada a receber.", "A cobrança já foi quitada pelos recebimentos registrados.");
                }

                if (valor > saldo)
                {
                    throw ApiProblemException.Invalid("valor", $"valor não pode ser maior que o saldo da cobrança ({RateioRegras.Moeda(saldo)}).");
                }

                var itens = await ItensDaCobrancaAsync(lancamento, ct);
                var distribuidoPorItem = await DistribuidoPorItemAsync(ativos.Select(m => m.Id).ToList(), ct);
                var distribuicao = Distribuir(request, itens, distribuidoPorItem, valor);

                var movimento = LancamentosService.NovoMovimento(lancamento, OrigemMovimentacao.Recebimento, request.Data!.Value, valor,
                    request.UsuarioResponsavelId, agora, chave, hash);
                db.MovimentacoesCaixa.Add(movimento);
                foreach (var (item, parte) in distribuicao)
                {
                    db.MovimentacoesItens.Add(new MovimentacaoItem
                    {
                        Id = Guid.NewGuid(), MovimentacaoId = movimento.Id, ParcelaId = item.ParcelaId, ExtraId = item.ExtraId, Valor = parte,
                    });
                }

                RateioRegras.AplicarSituacao(lancamento,
                    ativos.Append(movimento).Select(m => new MovimentoQuitacao(m.Data, m.RegistradoEmUtc, m.Valor)).ToList(),
                    request.UsuarioResponsavelId, agora, hoje);
                lancamento.DataAtualizacao = agora;
                lancamento.AtualizadoPorUsuarioId = request.UsuarioResponsavelId;
                await db.SaveChangesAsync(ct);

                logger.LogInformation("Recebimento {RecebimentoId} de {Valor} na cobrança {LancamentoId} por {UsuarioId} ({Itens} itens).",
                    movimento.Id, valor, lancamento.Id, request.UsuarioResponsavelId, distribuicao.Count);
                return new RegistrarRecebimentoResultado(true, movimento.Id, (await SituacaoAsync(lancamento.Id, ct))!);
            }, ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            throw ConflitoDeConcorrencia();
        }
        catch (DbUpdateException ex) when (ex.InnerException is SqlException { Number: SqlUnicidadeIndice or SqlUnicidadeConstraint })
        {
            db.ChangeTracker.Clear();
            var concorrente = await LerPorChaveAsync(chave, ct);
            if (concorrente is null)
            {
                throw;
            }

            return await ReplayAsync(concorrente, request.LancamentoId, hash, ct);
        }
    }

    public Task<RecebimentosDto?> ListarAsync(Guid lancamentoId, CancellationToken ct) => SituacaoAsync(lancamentoId, ct);

    internal static ApiProblemException ConflitoDeConcorrencia() => ApiProblemException.Conflict("Lançamento alterado por outra operação.",
        "Status, valor ou pagamento desta cobrança mudaram durante a requisição. Nada foi gravado; consulte e tente novamente.");

    public async Task<RecebimentosDto?> EstornarAsync(EstornarRecebimentoRequest request, CancellationToken ct)
    {
        try
        {
            return await EstornarCoreAsync(request, ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            throw ConflitoDeConcorrencia();
        }
    }

    private async Task<RecebimentosDto?> EstornarCoreAsync(EstornarRecebimentoRequest request, CancellationToken ct) =>
        await ExecutarAsync(async () =>
        {
            var lancamento = await CarregarCobrancaAsync(request.LancamentoId, request.UsuarioResponsavelId, ct);
            if (lancamento is null)
            {
                return null;
            }

            var movimentos = await db.MovimentacoesCaixa.Where(m => m.LancamentoId == lancamento.Id).ToListAsync(ct);
            var alvo = movimentos.SingleOrDefault(m => m.Id == request.RecebimentoId && m.Origem == OrigemMovimentacao.Recebimento)
                ?? throw ApiProblemException.NotFound("Recebimento não encontrado.", "O recebimento não pertence a esta cobrança.");
            if (!alvo.Ativo)
            {
                throw ApiProblemException.Conflict("Recebimento já estornado.", "Este recebimento já foi estornado; ele continua no histórico.");
            }

            var agora = clock.GetUtcNow().UtcDateTime;
            var restante = movimentos.Where(m => m.Ativo && m.Id != alvo.Id).ToList();
            var emDevolucao = await db.Lancamentos.Where(l => l.LancamentoOrigemId == lancamento.Id && l.Ativo).SumAsync(l => (decimal?)l.Valor, ct) ?? 0m;
            if (restante.Sum(m => m.Valor) < emDevolucao)
            {
                throw ApiProblemException.Conflict("Recebimento com devolução.",
                    "O estorno deixaria a cobrança com menos recebido do que o valor já enviado para devolução.");
            }

            alvo.Ativo = false;
            alvo.DesativacaoMotivo = request.Motivo!.Trim();
            alvo.DesativadoPorUsuarioId = request.UsuarioResponsavelId;
            alvo.DesativadoEmUtc = agora;
            RateioRegras.AplicarSituacao(lancamento, restante.Select(m => new MovimentoQuitacao(m.Data, m.RegistradoEmUtc, m.Valor)).ToList(),
                request.UsuarioResponsavelId, agora, dataCivil.Hoje());
            lancamento.DataAtualizacao = agora;
            lancamento.AtualizadoPorUsuarioId = request.UsuarioResponsavelId;
            await db.SaveChangesAsync(ct);
            logger.LogInformation("Recebimento {RecebimentoId} da cobrança {LancamentoId} estornado por {UsuarioId}.", alvo.Id, lancamento.Id,
                request.UsuarioResponsavelId);
            return await SituacaoAsync(lancamento.Id, ct);
        }, ct);

    private Task<MovimentacaoCaixa?> LerPorChaveAsync(string chave, CancellationToken ct) =>
        db.MovimentacoesCaixa.AsNoTracking().SingleOrDefaultAsync(m => m.IdempotencyKey == chave, ct);

    private async Task<RegistrarRecebimentoResultado?> ReplayAsync(MovimentacaoCaixa anterior, Guid lancamentoId, string hash, CancellationToken ct)
    {
        if (anterior.LancamentoId != lancamentoId || !string.Equals(anterior.RequestHash, hash, StringComparison.Ordinal))
        {
            throw ApiProblemException.Conflict("Chave de idempotência já usada com dados diferentes.",
                "O header Idempotency-Key informado já foi usado em outro recebimento ou com outros dados.");
        }

        var situacao = await SituacaoAsync(lancamentoId, ct);
        return situacao is null ? null : new RegistrarRecebimentoResultado(false, anterior.Id, situacao);
    }

    // Trava a cobrança: a do evento rateado usa o lock do passeio e toca a versão do evento (como os pagamentos de evento); a avulsa usa
    // um lock próprio. Sem SQL Server (testes), não há lock.
    private async Task<Lancamento?> CarregarCobrancaAsync(Guid lancamentoId, Guid usuarioId, CancellationToken ct)
    {
        var vinculo = await db.Lancamentos.AsNoTracking().Where(l => l.Id == lancamentoId && l.Ativo)
            .Select(l => new { l.EventoId, Grupo = db.Eventos.Where(e => e.Id == l.EventoId).Select(e => (Guid?)e.EventoGrupoId).FirstOrDefault() })
            .SingleOrDefaultAsync(ct);
        if (vinculo is null)
        {
            return null;
        }

        if (db.Database.IsRelational())
        {
            var recurso = vinculo.Grupo is { } grupo ? EventosService.RecursoDoGrupo(grupo) : $"lancamento:{lancamentoId:D}";
            var codigo = new SqlParameter("@codigo", SqlDbType.Int) { Direction = ParameterDirection.Output };
            await db.Database.ExecuteSqlRawAsync(
                "EXEC @codigo = sys.sp_getapplock @Resource = @recurso, @LockMode = N'Exclusive', @LockOwner = N'Transaction', @LockTimeout = @espera;",
                [codigo, new SqlParameter("@recurso", recurso), new SqlParameter("@espera", lockOptions.TimeoutMs)], ct);
            EventosService.ConferirLockDoGrupo((int)codigo.Value, vinculo.Grupo ?? lancamentoId, logger);
            if (vinculo.EventoId is { } eventoId)
            {
                var agora = clock.GetUtcNow().UtcDateTime;
                await db.Database.ExecuteSqlInterpolatedAsync(
                    $"UPDATE dbo.eventos SET AtualizadoEmUtc = {agora}, AtualizadoPorUsuarioId = {usuarioId} WHERE Id = {eventoId} AND Ativo = 1", ct);
            }
        }

        return await db.Lancamentos.SingleOrDefaultAsync(l => l.Id == lancamentoId && l.Ativo, ct);
    }

    private async Task ExigirRecebivelAsync(Lancamento lancamento, IReadOnlyCollection<MovimentacaoCaixa> movimentos, CancellationToken ct)
    {
        if (lancamento.TipoFluxo != TipoFluxoLancamento.Entrada || lancamento.LancamentoOrigemId is not null)
        {
            throw ApiProblemException.Conflict("Lançamento não é uma cobrança.",
                "Recebimentos valem só para lançamentos de Entrada. Despesas são baixadas em POST /api/Lancamentos/{id}/Pagamento e devoluções em " +
                "POST /api/Lancamentos/{id}/Devolucao.");
        }

        if (lancamento.EventoId is { } eventoId &&
            !await db.Eventos.AsNoTracking().AnyAsync(e => e.Id == eventoId && e.ModalidadeCobranca == ModalidadeCobrancaEvento.RateioPorItem, ct))
        {
            throw ApiProblemException.Conflict("Cobrança de evento por membro.",
                "Cobranças de evento por valor por membro (modelo anterior) registram o pagamento em POST /api/Lancamentos/{id}/Pagamento.");
        }

        if (movimentos.Any(m => m.Ativo && m.Origem != OrigemMovimentacao.Recebimento)
            || (movimentos.Count == 0 && (lancamento.DataPagamento is not null || lancamento.Status == StatusLancamento.Pago)))
        {
            throw ApiProblemException.Conflict("Pagamento já registrado.",
                "Este lançamento já tem pagamento registrado pelo fluxo de pagamento único (ou é um \"Pago\" histórico). Corrija-o em " +
                "PUT /api/Lancamentos/{id}/Pagamento.");
        }
    }

    // Itens da cobrança: as parcelas do participante (na ordem dos itens do evento) e os adicionais exclusivos dele. Cobrança avulsa não tem itens.
    private async Task<IReadOnlyList<ItemCobranca>> ItensDaCobrancaAsync(Lancamento lancamento, CancellationToken ct)
    {
        if (lancamento.EventoId is null)
        {
            return [];
        }

        var participante = await db.EventosMembros.AsNoTracking().Where(m => m.LancamentoId == lancamento.Id && m.Ativo).Select(m => (Guid?)m.Id)
            .FirstOrDefaultAsync(ct);
        if (participante is null)
        {
            return [];
        }

        var parcelas = await (from p in db.EventosParcelas.AsNoTracking()
                join i in db.EventosItensCusto.AsNoTracking() on p.ItemId equals i.Id
                where p.ParticipanteId == participante && p.Ativo && i.Ativo
                orderby i.Ordem
                select new ItemCobranca(p.Id, null, i.Id, i.Titulo, p.Valor))
            .ToListAsync(ct);
        var extras = await db.EventosExtras.AsNoTracking().Where(e => e.ParticipanteId == participante && e.Ativo)
            .OrderBy(e => e.CriadoEmUtc).ThenBy(e => e.Id)
            .Select(e => new ItemCobranca(null, e.Id, e.Id, e.Titulo, e.Valor)).ToListAsync(ct);
        return parcelas.Concat(extras).ToList();
    }

    private async Task<Dictionary<(Guid?, Guid?), decimal>> DistribuidoPorItemAsync(IReadOnlyCollection<Guid> movimentosAtivos, CancellationToken ct)
    {
        if (movimentosAtivos.Count == 0)
        {
            return [];
        }

        var linhas = await db.MovimentacoesItens.AsNoTracking().Where(d => movimentosAtivos.Contains(d.MovimentacaoId))
            .Select(d => new { d.ParcelaId, d.ExtraId, d.Valor }).ToListAsync(ct);
        return linhas.GroupBy(d => (d.ParcelaId, d.ExtraId)).ToDictionary(g => g.Key, g => g.Sum(d => d.Valor));
    }

    private static List<(ItemCobranca Item, decimal Valor)> Distribuir(RegistrarRecebimentoRequest request, IReadOnlyList<ItemCobranca> itens,
        Dictionary<(Guid?, Guid?), decimal> distribuido, decimal valor)
    {
        decimal Saldo(ItemCobranca i) => RateioRegras.Saldo(i.Valor, distribuido.GetValueOrDefault((i.ParcelaId, i.ExtraId)));
        if (request.Itens is not { Count: > 0 } informados)
        {
            var automatica = RateioRegras.DistribuirAutomaticamente(valor, itens.Select(i => (i.AlvoPublico, Saldo(i))));
            return automatica.Select(a => (itens.First(i => i.AlvoPublico == a.Alvo), a.Valor)).ToList();
        }

        if (itens.Count == 0)
        {
            throw ApiProblemException.Invalid("itens", "esta cobrança não tem itens: registre o recebimento sem distribuição.");
        }

        var resultado = new List<(ItemCobranca, decimal)>();
        foreach (var (d, indice) in informados.Select((d, i) => (d, i)))
        {
            var alvo = itens.FirstOrDefault(i => d.ItemId is { } itemId ? i.ParcelaId is not null && i.AlvoPublico == itemId
                : i.ExtraId is not null && i.AlvoPublico == d.ExtraId)
                ?? throw ApiProblemException.Invalid($"itens[{indice}]", "item ou adicional não pertence a esta cobrança.");
            if (d.Valor!.Value > Saldo(alvo))
            {
                throw ApiProblemException.Invalid($"itens[{indice}].valor",
                    $"valor maior que o saldo do item \"{alvo.Titulo}\" ({RateioRegras.Moeda(Saldo(alvo))}).");
            }

            resultado.Add((alvo, d.Valor.Value));
        }

        if (resultado.Sum(r => r.Item2) != valor)
        {
            throw ApiProblemException.Invalid("itens", "a soma da distribuição deve ser igual ao valor do recebimento.");
        }

        return resultado;
    }

    private async Task<RecebimentosDto?> SituacaoAsync(Guid lancamentoId, CancellationToken ct)
    {
        var lancamento = await db.Lancamentos.AsNoTracking().SingleOrDefaultAsync(l => l.Id == lancamentoId && l.Ativo, ct);
        if (lancamento is null)
        {
            return null;
        }

        var movimentos = await db.MovimentacoesCaixa.AsNoTracking().Where(m => m.LancamentoId == lancamentoId)
            .OrderBy(m => m.Data).ThenBy(m => m.RegistradoEmUtc).ToListAsync(ct);
        var ids = movimentos.Select(m => m.Id).ToList();
        var distribuicoes = ids.Count == 0 ? [] : await db.MovimentacoesItens.AsNoTracking().Where(d => ids.Contains(d.MovimentacaoId)).ToListAsync(ct);
        var itens = await ItensDaCobrancaAsync(lancamento, ct);
        var ativos = movimentos.Where(m => m.Ativo).Select(m => m.Id).ToHashSet();
        var recebido = movimentos.Count > 0 ? movimentos.Where(m => m.Ativo).Sum(m => m.Valor) : lancamento.ValorPago ?? 0m;
        var emDevolucao = await db.Lancamentos.AsNoTracking().Where(l => l.LancamentoOrigemId == lancamentoId && l.Ativo)
            .SumAsync(l => (decimal?)l.Valor, ct) ?? 0m;
        string? Titulo(MovimentacaoItem d) => itens.FirstOrDefault(i => i.ParcelaId == d.ParcelaId && i.ExtraId == d.ExtraId)?.Titulo;
        Guid? ItemPublico(MovimentacaoItem d) => d.ParcelaId is null ? null : itens.FirstOrDefault(i => i.ParcelaId == d.ParcelaId)?.AlvoPublico;

        return new RecebimentosDto
        {
            LancamentoId = lancamento.Id,
            Valor = lancamento.Valor,
            Recebido = recebido,
            Saldo = lancamento.Status == StatusLancamento.Pago && movimentos.Count == 0 ? 0m : RateioRegras.Saldo(lancamento.Valor, recebido),
            Credito = RateioRegras.Credito(lancamento.Valor, recebido, emDevolucao),
            Status = lancamento.Status,
            PagamentoSemDados = lancamento.Status == StatusLancamento.Pago && lancamento.DataPagamento is null && movimentos.Count == 0,
            Recebimentos = movimentos.Select(m => new RecebimentoDto(m.Id, m.Data, m.Valor, m.Origem, m.Ativo, m.RegistradoPorUsuarioId,
                m.RegistradoEmUtc, m.DesativacaoMotivo, m.DesativadoPorUsuarioId, m.DesativadoEmUtc,
                distribuicoes.Where(d => d.MovimentacaoId == m.Id).Select(d => new DistribuicaoRecebimentoDto(ItemPublico(d), d.ExtraId, Titulo(d), d.Valor))
                    .ToList())).ToList(),
            Itens = itens.Select(i =>
            {
                var pago = distribuicoes.Where(d => ativos.Contains(d.MovimentacaoId) && d.ParcelaId == i.ParcelaId && d.ExtraId == i.ExtraId).Sum(d => d.Valor);
                var saldo = RateioRegras.Saldo(i.Valor, pago);
                return new SituacaoItemCobrancaDto(i.ParcelaId is null ? null : i.AlvoPublico, i.ExtraId, i.Titulo, i.Valor, pago, saldo,
                    saldo == 0 ? SituacaoItemCobranca.Quitado : pago > 0 ? SituacaoItemCobranca.Parcial : SituacaoItemCobranca.EmAberto);
            }).ToList(),
        };
    }

    private Task<T> ExecutarAsync<T>(Func<Task<T>> trabalho, CancellationToken ct) => db.Database.IsRelational()
        ? SessaoAuditoria.ExecutarEmTransacaoAsync(db, logger, _ => trabalho(), ct)
        : trabalho();

    public static string Hash(RegistrarRecebimentoRequest r)
    {
        var canonical = string.Join('|', "recebimento.v1", r.LancamentoId.ToString("D"),
            r.Data!.Value.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), r.Valor!.Value.ToString("F2", CultureInfo.InvariantCulture),
            string.Join(',', (r.Itens ?? []).Select(i => $"{i.ItemId:D}/{i.ExtraId:D}={i.Valor?.ToString("F2", CultureInfo.InvariantCulture)}")));
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(canonical)));
    }
}
