using System.Linq.Expressions;
using Almirante.Api.Dtos;
using Almirante.Api.Entities;

namespace Almirante.Api.Services;

internal static class LancamentoMapping
{
    public static readonly Expression<Func<Lancamento, LancamentoDto>> Projection = lancamento => new LancamentoDto
    {
        Id = lancamento.Id,
        MembroId = lancamento.MembroId,
        MembroNome = lancamento.Membro != null ? lancamento.Membro.Nome
            : lancamento.Visitante != null ? lancamento.Visitante.Nome
            : lancamento.Favorecido ?? string.Empty,
        VisitanteId = lancamento.VisitanteId,
        Favorecido = lancamento.Favorecido,
        DespesaEventoId = lancamento.DespesaEventoId,
        DespesaItemId = lancamento.DespesaItemId,
        Finalidade = lancamento.Finalidade,
        Descricao = lancamento.Descricao,
        Categoria = lancamento.Categoria,
        TipoFluxo = lancamento.TipoFluxo,
        Valor = lancamento.Valor,
        Vencimento = lancamento.Vencimento,
        Status = lancamento.Status,
        EventoId = lancamento.EventoId,
        ValorAjustado = lancamento.ValorAjustado,
        DataPagamento = lancamento.DataPagamento,
        ValorPago = lancamento.ValorPago,
        ValorRestante = lancamento.ValorPago != null
            ? lancamento.Valor - lancamento.ValorPago
            : lancamento.Status == StatusLancamento.Pago ? (decimal?)null
            : lancamento.Valor - lancamento.Movimentacoes.Where(m => m.Ativo).Sum(m => m.Valor),
        ValorRecebido = lancamento.Movimentacoes.Any()
            ? lancamento.Movimentacoes.Where(m => m.Ativo).Sum(m => m.Valor)
            : lancamento.ValorPago ?? 0m,
        PagamentoSemDados = lancamento.Status == StatusLancamento.Pago && lancamento.DataPagamento == null && !lancamento.Movimentacoes.Any(),
        PagamentoRegistradoPorUsuarioId = lancamento.PagamentoRegistradoPorUsuarioId,
        PagamentoRegistradoEmUtc = lancamento.PagamentoRegistradoEmUtc,
        LancamentoOrigemId = lancamento.LancamentoOrigemId,
        DevolucaoMotivo = lancamento.DevolucaoMotivo,
        DevolucaoJustificativa = lancamento.DevolucaoJustificativa,
    };

    public static readonly Func<Lancamento, LancamentoDto> ToDto = Projection.Compile();

    public static Lancamento Criar(RegistrarLancamentoRequest request, Guid? membroId, Guid? operacaoId, DateTime criadoEmUtc) => new()
    {
        Id = Guid.NewGuid(),
        MembroId = membroId,
        Favorecido = string.IsNullOrWhiteSpace(request.Favorecido) ? null : EventoRegras.NormalizarTitulo(request.Favorecido),
        DespesaEventoId = request.EventoId,
        DespesaItemId = request.EventoItemId,
        Finalidade = request.Finalidade,
        Descricao = request.Descricao,
        Categoria = request.Categoria,
        TipoFluxo = request.TipoFluxo,
        Valor = request.Valor,
        Vencimento = request.Vencimento,
        Status = StatusLancamento.Pendente,
        DataCriacao = criadoEmUtc,
        Ativo = true,
        OperacaoId = operacaoId,
    };
}
