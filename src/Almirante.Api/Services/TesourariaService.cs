using Almirante.Api.Data;
using Almirante.Api.Dtos;
using Almirante.Api.Entities;
using Microsoft.EntityFrameworkCore;

namespace Almirante.Api.Services;

public sealed class TesourariaService(AlmiranteDbContext db, DataCivil dataCivil)
{
    // Competências de receitasDespesas: os cinco meses anteriores e o mês atual.
    public const int MESES_RECEITAS_DESPESAS = 6;

    public async Task<TesourariaResumoResponse> ObterResumoAsync(CancellationToken ct)
    {
        var hoje = dataCivil.Hoje();
        var mesAtual = new DateOnly(hoje.Year, hoje.Month, 1);
        var primeiroMes = mesAtual.AddMonths(1 - MESES_RECEITAS_DESPESAS);

        var totais = await PagamentosRegistrados.Entre(db.Lancamentos.AsNoTracking(), primeiroMes, mesAtual.AddMonths(1).AddDays(-1))
            .GroupBy(l => new { l.DataPagamento!.Value.Year, l.DataPagamento.Value.Month, l.TipoFluxo })
            .Select(g => new { g.Key.Year, g.Key.Month, g.Key.TipoFluxo, Total = g.Sum(l => l.ValorPago!.Value) })
            .ToListAsync(ct);

        decimal Total(DateOnly mes, TipoFluxoLancamento fluxo) =>
            totais.Where(t => t.Year == mes.Year && t.Month == mes.Month && t.TipoFluxo == fluxo).Sum(t => t.Total);

        var receitasDespesas = Enumerable.Range(0, MESES_RECEITAS_DESPESAS)
            .Select(primeiroMes.AddMonths)
            .Select(mes => new TesourariaCompetenciaDto(mes.Year, mes.Month,
                Total(mes, TipoFluxoLancamento.Entrada), Total(mes, TipoFluxoLancamento.Saida)))
            .ToList();

        // Issue #239: com saldo de abertura, o caixa parte dele e soma só os pagamentos a partir da data de referência (inclusive).
        var abertura = await db.SaldosAberturaCaixa.AsNoTracking().Select(s => new { s.Valor, s.DataReferencia }).SingleOrDefaultAsync(ct);
        var pagamentos = abertura is null
            ? PagamentosRegistrados.Ate(db.Lancamentos.AsNoTracking(), hoje)
            : PagamentosRegistrados.Entre(db.Lancamentos.AsNoTracking(), abertura.DataReferencia, hoje);
        var saldoEmCaixa = (abertura?.Valor ?? 0m)
            + await pagamentos.SumAsync(l => l.TipoFluxo == TipoFluxoLancamento.Entrada ? l.ValorPago!.Value : -l.ValorPago!.Value, ct);

        var mensalidadesPendentes = await db.Lancamentos.AsNoTracking()
            .CountAsync(l => l.Ativo && l.TipoFluxo == TipoFluxoLancamento.Entrada && l.Finalidade == LancamentoFinalidades.Mensalidade
                && (l.Status == StatusLancamento.Pendente || l.Status == StatusLancamento.Atrasado), ct);

        // A última competência é o mês atual: receitaMes e despesasMes reaproveitam a mesma soma, sem outra consulta.
        var mes = receitasDespesas[^1];
        return new TesourariaResumoResponse
        {
            SaldoEmCaixa = saldoEmCaixa, ReceitaMes = mes.Entradas, DespesasMes = mes.Saidas, MensalidadesPendentes = mensalidadesPendentes,
            ReceitasDespesas = receitasDespesas,
        };
    }
}
