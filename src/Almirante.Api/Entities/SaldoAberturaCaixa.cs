namespace Almirante.Api.Entities;

// Saldo de abertura do caixa (issue #239): registro único, corrigido no lugar. A coluna Unico (sempre true, com índice único) impede um
// segundo registro mesmo sob concorrência.
public sealed class SaldoAberturaCaixa
{
    public Guid Id { get; set; }
    public bool Unico { get; set; } = true;
    public decimal Valor { get; set; }
    public DateOnly DataReferencia { get; set; }
    public Guid RegistradoPorUsuarioId { get; set; }
    public DateTime RegistradoEmUtc { get; set; }
    public Guid AtualizadoPorUsuarioId { get; set; }
    public DateTime AtualizadoEmUtc { get; set; }
    public byte[] Versao { get; set; } = [];
}

// Gravado só pelo trigger TR_tesouraria_saldo_abertura_Historico: cada registro e cada correção, com o valor e a data anteriores.
public sealed class HistoricoSaldoAbertura
{
    public Guid Id { get; set; }
    public Guid SaldoAberturaId { get; set; }
    public string? Acao { get; set; }
    public string? Motivo { get; set; }
    public decimal? ValorAnterior { get; set; }
    public decimal Valor { get; set; }
    public DateOnly? DataReferenciaAnterior { get; set; }
    public DateOnly DataReferencia { get; set; }
    public Guid UsuarioResponsavelId { get; set; }
    public string IpResponsavel { get; set; } = string.Empty;
    public DateTime OcorridoEmUtc { get; set; }
}
