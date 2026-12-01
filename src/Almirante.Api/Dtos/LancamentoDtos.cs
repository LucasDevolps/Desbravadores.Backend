using System.Text.Json.Serialization;
using Almirante.Api.Entities;
using MediatR;

namespace Almirante.Api.Dtos;

public sealed record LancamentoDto
{
    public Guid Id { get; init; }
    public Guid? MembroId { get; init; }
    public required string MembroNome { get; init; }
    public Guid? VisitanteId { get; init; }
    public string? Favorecido { get; init; }
    public Guid? DespesaEventoId { get; init; }
    public Guid? DespesaItemId { get; init; }
    public string? Finalidade { get; init; }
    public string? Descricao { get; init; }
    public required CategoriaLancamento Categoria { get; init; }
    public TipoFluxoLancamento TipoFluxo { get; init; }
    public decimal Valor { get; init; }
    public DateOnly Vencimento { get; init; }
    public required StatusLancamento Status { get; init; }
    public Guid? EventoId { get; init; }

    public bool ValorAjustado { get; init; }

    public DateOnly? DataPagamento { get; init; }

    public decimal? ValorPago { get; init; }

    public decimal? ValorRestante { get; init; }

    // Issue #252: soma das movimentações ativas (recebimentos ou pagamentos registrados); zero em "Pago" histórico sem dados.
    public decimal ValorRecebido { get; init; }

    // Pago sem data nem valor (registro antigo): a incerteza é preservada, nada foi inventado na migração.
    public bool PagamentoSemDados { get; init; }

    public Guid? PagamentoRegistradoPorUsuarioId { get; init; }
    public DateTime? PagamentoRegistradoEmUtc { get; init; }

    public Guid? LancamentoOrigemId { get; init; }

    public string? DevolucaoMotivo { get; init; }

    public string? DevolucaoJustificativa { get; init; }
}

public abstract class PagamentoLancamentoRequest : IRequest<LancamentoDto?>
{
    public DateOnly? DataPagamento { get; set; }

    public decimal? ValorPago { get; set; }

    [JsonIgnore] public Guid Id { get; set; }
    [JsonIgnore] public Guid UsuarioResponsavelId { get; set; }
    [JsonIgnore] public string? IdempotencyKey { get; set; }
}

public sealed class RegistrarPagamentoRequest : PagamentoLancamentoRequest;

public sealed class AtualizarPagamentoRequest : PagamentoLancamentoRequest;

public abstract class DevolucaoLancamentoRequest : IRequest<LancamentoDto?>
{
    public DateOnly? DataPagamento { get; set; }

    public decimal? ValorPago { get; set; }

    public string? Justificativa { get; set; }

    [JsonIgnore] public Guid Id { get; set; }
    [JsonIgnore] public Guid UsuarioResponsavelId { get; set; }
}

public sealed class RegistrarDevolucaoRequest : DevolucaoLancamentoRequest;

public sealed class AtualizarDevolucaoRequest : DevolucaoLancamentoRequest;

public sealed record LancamentosResponse
{
    public required IReadOnlyList<LancamentoDto> Items { get; init; }
    public int Total { get; init; }
    public int Page { get; init; }
    public int PageSize { get; init; }
    public int TotalPages { get; init; }
}

public sealed record GetLancamentoQuery(Guid Id) : IRequest<LancamentoDto?>;

public sealed record ListLancamentosQuery(int Page, int PageSize, string? Search, string? Status,
    string? Finalidade, DateOnly? Vencimento) : IRequest<LancamentosResponse>;

public enum RegistrarLancamentoOutcome
{
    LancamentoUnicoCriado, GeralCriado, GeralReutilizado, GeralConflitoIdempotencia, MembroNaoEncontrado, LancamentoUnicoReutilizado,
}

public sealed record RegistrarLancamentoResult(RegistrarLancamentoOutcome Outcome, LancamentoDto? Lancamento,
    LancamentoGeralResponse? Geral);

public sealed class RegistrarLancamentoRequest : IRequest<RegistrarLancamentoResult>
{
    [JsonIgnore] public string? IdempotencyKey { get; set; }
    [JsonIgnore] public Guid UsuarioSolicitanteId { get; set; }
    public Guid? MembroId { get; set; }
    public required string Finalidade { get; set; }
    public string? Descricao { get; set; }
    public required CategoriaLancamento Categoria { get; set; }
    public TipoFluxoLancamento TipoFluxo { get; set; }
    public decimal Valor { get; set; }
    public DateOnly Vencimento { get; set; }
    public bool AplicarATodosOsMembros { get; set; }

    // Issue #253: despesa (Saída) a fornecedor sem cadastro de membro, ligada ou não a um evento e a um item de custo dele.
    public string? Favorecido { get; set; }
    public Guid? EventoId { get; set; }
    public Guid? EventoItemId { get; set; }

    // Issue #253: conta já paga no cadastro; a baixa entra no caixa na data efetiva, uma única vez.
    public PagamentoInicialRequest? Pagamento { get; set; }
}

public sealed record PagamentoInicialRequest
{
    public DateOnly? DataPagamento { get; init; }
    public decimal? ValorPago { get; init; }
}

public sealed record LancamentoGeralResponse
{
    public Guid OperacaoId { get; init; }
    public int UsuariosProcessados { get; init; }
    public int LancamentosCriados { get; init; }
    public DateTime DataHoraUtc { get; init; }
}

public sealed class UpdateLancamentoRequest : IRequest<LancamentoDto?>
{
    [JsonIgnore] public Guid Id { get; set; }
    [JsonIgnore] public Guid UsuarioResponsavelId { get; set; }
    public string? Finalidade { get; set; }
    public string? Descricao { get; set; }
    public CategoriaLancamento? Categoria { get; set; }
    public TipoFluxoLancamento? TipoFluxo { get; set; }
    public decimal? Valor { get; set; }
    public DateOnly? Vencimento { get; set; }
    public StatusLancamento? Status { get; set; }
}

public sealed class DeleteLancamentoRequest : IRequest<bool>
{
    [JsonIgnore] public Guid Id { get; set; }
    [JsonIgnore] public Guid UsuarioResponsavelId { get; set; }
    [JsonIgnore] public string IpResponsavel { get; set; } = string.Empty;
    public required string Motivo { get; set; }
}
