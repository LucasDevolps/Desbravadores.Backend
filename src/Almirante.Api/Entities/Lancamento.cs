namespace Almirante.Api.Entities;

public sealed class Lancamento
{
    public Guid Id { get; set; }
    public Guid? MembroId { get; set; }
    public Usuario? Membro { get; set; }
    public Guid? VisitanteId { get; set; }
    public Visitante? Visitante { get; set; }
    public string? Finalidade { get; set; }
    public string? Descricao { get; set; }
    public required CategoriaLancamento Categoria { get; set; }
    public decimal Valor { get; set; }
    public DateOnly Vencimento { get; set; }
    public StatusLancamento Status { get; set; } = StatusLancamento.Pendente;
    public TipoFluxoLancamento TipoFluxo { get; set; }
    public DateTime DataCriacao { get; set; } = DateTime.UtcNow;
    public DateTime? DataAtualizacao { get; set; }
    public Guid? AtualizadoPorUsuarioId { get; set; }

    public DateOnly? DataPagamento { get; set; }

    public decimal? ValorPago { get; set; }

    public Guid? PagamentoRegistradoPorUsuarioId { get; set; }
    public DateTime? PagamentoRegistradoEmUtc { get; set; }

    public bool Ativo { get; set; } = true;
    public Guid? OperacaoId { get; set; }

    public Guid? EventoId { get; set; }

    public bool ValorAjustado { get; set; }

    public Guid? LancamentoOrigemId { get; set; }

    public string? DevolucaoMotivo { get; set; }

    public string? DevolucaoJustificativa { get; set; }

    // Issue #253: despesa paga a quem não é membro (fornecedor, motorista), opcionalmente ligada a um evento e a um item de custo dele.
    public string? Favorecido { get; set; }
    public Guid? DespesaEventoId { get; set; }
    public Guid? DespesaItemId { get; set; }

    public ICollection<MovimentacaoCaixa> Movimentacoes { get; set; } = [];
}
