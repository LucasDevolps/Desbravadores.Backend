using Almirante.Api.Data;
using Almirante.Api.Entities;
using Microsoft.EntityFrameworkCore;

namespace Almirante.Api.Services;

public sealed record TotalCaixa(int Ano, int Mes, TipoFluxoLancamento TipoFluxo, decimal Total);

// Issue #254: o caixa é apurado por movimentação, na data efetiva de cada entrada ou saída (o primeiro Pix entra no mês em que foi recebido).
// Conta as movimentações ativas de lançamentos ativos e, só para lançamentos sem nenhuma movimentação (pagamento gravado antes da migração,
// ou por um caminho antigo), o pagamento único gravado no próprio lançamento. Assim cada valor entra no caixa uma única vez.
public static class PagamentosRegistrados
{
    public static IQueryable<Lancamento> Ate(IQueryable<Lancamento> lancamentos, DateOnly final) =>
        lancamentos.Where(l => l.Ativo && l.Status == StatusLancamento.Pago && l.DataPagamento != null && l.ValorPago != null
            && l.DataPagamento <= final);

    public static IQueryable<Lancamento> Entre(IQueryable<Lancamento> lancamentos, DateOnly inicial, DateOnly final) =>
        Ate(lancamentos, final).Where(l => l.DataPagamento >= inicial);

    public static async Task<List<TotalCaixa>> TotaisPorMesAsync(AlmiranteDbContext db, DateOnly? inicial, DateOnly final, CancellationToken ct)
    {
        var movimentos = await db.MovimentacoesCaixa.AsNoTracking()
            .Where(m => m.Ativo && m.Lancamento!.Ativo && m.Data <= final && (inicial == null || m.Data >= inicial))
            .GroupBy(m => new { m.Data.Year, m.Data.Month, m.TipoFluxo })
            .Select(g => new TotalCaixa(g.Key.Year, g.Key.Month, g.Key.TipoFluxo, g.Sum(m => m.Valor)))
            .ToListAsync(ct);

        var legados = Ate(db.Lancamentos.AsNoTracking(), final)
            .Where(l => (inicial == null || l.DataPagamento >= inicial) && !l.Movimentacoes.Any());
        var semMovimento = await legados
            .GroupBy(l => new { l.DataPagamento!.Value.Year, l.DataPagamento.Value.Month, l.TipoFluxo })
            .Select(g => new TotalCaixa(g.Key.Year, g.Key.Month, g.Key.TipoFluxo, g.Sum(l => l.ValorPago!.Value)))
            .ToListAsync(ct);

        return movimentos.Concat(semMovimento)
            .GroupBy(t => (t.Ano, t.Mes, t.TipoFluxo))
            .Select(g => new TotalCaixa(g.Key.Ano, g.Key.Mes, g.Key.TipoFluxo, g.Sum(t => t.Total)))
            .ToList();
    }

    // Saldo ainda em aberto: o valor dos lançamentos não pagos menos o já recebido (ou pago) por movimentação, por tipo de fluxo.
    public static async Task<(decimal AReceber, decimal APagar)> SaldosEmAbertoAsync(AlmiranteDbContext db, CancellationToken ct)
    {
        var abertos = await db.Lancamentos.AsNoTracking()
            .Where(l => l.Ativo && l.Status != StatusLancamento.Pago)
            .Select(l => new { l.TipoFluxo, l.Valor, Movimentado = l.Movimentacoes.Where(m => m.Ativo).Sum(m => (decimal?)m.Valor) ?? 0m })
            .ToListAsync(ct);
        decimal Soma(TipoFluxoLancamento fluxo) => abertos.Where(a => a.TipoFluxo == fluxo).Sum(a => Math.Max(0m, a.Valor - a.Movimentado));
        return (Soma(TipoFluxoLancamento.Entrada), Soma(TipoFluxoLancamento.Saida));
    }
}
