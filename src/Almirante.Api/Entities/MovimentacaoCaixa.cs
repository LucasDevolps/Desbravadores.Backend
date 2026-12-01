using System.Text.Json.Serialization;

namespace Almirante.Api.Entities;

[JsonConverter(typeof(JsonStringEnumConverter<OrigemMovimentacao>))]
public enum OrigemMovimentacao
{
    Migracao = 1,
    Pagamento = 2,
    Recebimento = 3,
    Devolucao = 4,
}

// Entrada ou saída de dinheiro na data efetiva (issues #252 e #254). O caixa soma só as movimentações ativas de lançamentos ativos;
// uma correção desativa a movimentação (com responsável, data e motivo) e, quando for o caso, registra outra no lugar.
public sealed class MovimentacaoCaixa
{
    public Guid Id { get; set; }
    public Guid LancamentoId { get; set; }
    public Lancamento? Lancamento { get; set; }
    public TipoFluxoLancamento TipoFluxo { get; set; }
    public DateOnly Data { get; set; }
    public decimal Valor { get; set; }
    public OrigemMovimentacao Origem { get; set; }
    public string? IdempotencyKey { get; set; }
    public string? RequestHash { get; set; }
    public Guid RegistradoPorUsuarioId { get; set; }
    public DateTime RegistradoEmUtc { get; set; }
    public bool Ativo { get; set; } = true;
    public string? DesativacaoMotivo { get; set; }
    public Guid? DesativadoPorUsuarioId { get; set; }
    public DateTime? DesativadoEmUtc { get; set; }
    public ICollection<MovimentacaoItem> Itens { get; set; } = [];
}

// Quanto de uma movimentação foi para cada item da cobrança: parcela de um item do evento ou adicional exclusivo do participante.
public sealed class MovimentacaoItem
{
    public Guid Id { get; set; }
    public Guid MovimentacaoId { get; set; }
    public Guid? ParcelaId { get; set; }
    public Guid? ExtraId { get; set; }
    public decimal Valor { get; set; }
}
