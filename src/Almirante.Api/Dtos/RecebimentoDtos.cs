using System.Text.Json.Serialization;
using Almirante.Api.Entities;
using MediatR;

namespace Almirante.Api.Dtos;

// Issue #252: recebimento parcial ou de quitação de uma cobrança, com distribuição opcional entre os itens dela.
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed class RegistrarRecebimentoRequest : IRequest<RegistrarRecebimentoResultado?>
{
    public DateOnly? Data { get; set; }
    public decimal? Valor { get; set; }
    public IReadOnlyList<DistribuicaoRecebimentoRequest>? Itens { get; set; }
    [JsonIgnore] public Guid LancamentoId { get; set; }
    [JsonIgnore] public string? IdempotencyKey { get; set; }
    [JsonIgnore] public Guid UsuarioResponsavelId { get; set; }
}

public sealed record DistribuicaoRecebimentoRequest
{
    public Guid? ItemId { get; init; }
    public Guid? ExtraId { get; init; }
    public decimal? Valor { get; init; }
}

public sealed record RegistrarRecebimentoResultado(bool Criado, Guid RecebimentoId, RecebimentosDto Situacao);

public sealed record ListarRecebimentosQuery(Guid LancamentoId) : IRequest<RecebimentosDto?>;

// Correção auditável: o recebimento fica no histórico como estornado (responsável, data e motivo) e sai do caixa.
public sealed class EstornarRecebimentoRequest : IRequest<RecebimentosDto?>
{
    public string? Motivo { get; set; }
    [JsonIgnore] public Guid LancamentoId { get; set; }
    [JsonIgnore] public Guid RecebimentoId { get; set; }
    [JsonIgnore] public Guid UsuarioResponsavelId { get; set; }
}

public sealed record RecebimentosDto
{
    public Guid LancamentoId { get; init; }
    public decimal Valor { get; init; }
    public decimal Recebido { get; init; }
    public decimal Saldo { get; init; }
    public decimal Credito { get; init; }
    public StatusLancamento Status { get; init; }
    public bool PagamentoSemDados { get; init; }
    public IReadOnlyList<RecebimentoDto> Recebimentos { get; init; } = [];
    public IReadOnlyList<SituacaoItemCobrancaDto> Itens { get; init; } = [];
}

public sealed record RecebimentoDto(Guid Id, DateOnly Data, decimal Valor, OrigemMovimentacao Origem, bool Ativo, Guid RegistradoPorUsuarioId,
    DateTime RegistradoEmUtc, string? EstornoMotivo, Guid? EstornadoPorUsuarioId, DateTime? EstornadoEmUtc,
    IReadOnlyList<DistribuicaoRecebimentoDto> Itens);

public sealed record DistribuicaoRecebimentoDto(Guid? ItemId, Guid? ExtraId, string? Titulo, decimal Valor);

[JsonConverter(typeof(JsonStringEnumConverter<SituacaoItemCobranca>))]
public enum SituacaoItemCobranca
{
    EmAberto = 1,
    Parcial = 2,
    Quitado = 3,
}

public sealed record SituacaoItemCobrancaDto(Guid? ItemId, Guid? ExtraId, string Titulo, decimal Valor, decimal Recebido, decimal Saldo,
    SituacaoItemCobranca Situacao);
