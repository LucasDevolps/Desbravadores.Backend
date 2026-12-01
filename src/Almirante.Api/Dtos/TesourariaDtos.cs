using MediatR;

namespace Almirante.Api.Dtos;

public sealed record GetTesourariaResumoQuery : IRequest<TesourariaResumoResponse>;

public sealed record TesourariaResumoResponse
{
    public required decimal SaldoEmCaixa { get; init; }

    public required decimal ReceitaMes { get; init; }

    public required decimal DespesasMes { get; init; }

    public required int MensalidadesPendentes { get; init; }

    // Issue #254: o que ainda falta entrar (cobranças em aberto, descontado o já recebido) e o que falta pagar (despesas e devoluções).
    public decimal SaldoAReceber { get; init; }
    public decimal SaldoAPagar { get; init; }

    public required IReadOnlyList<TesourariaCompetenciaDto> ReceitasDespesas { get; init; }
}

public sealed record TesourariaCompetenciaDto(int Ano, int Mes, decimal Entradas, decimal Saidas);

public sealed record SaldoAberturaDto
{
    public required decimal Valor { get; init; }
    public required DateOnly DataReferencia { get; init; }
    public required RegistroUsuarioDto Registro { get; init; }
    public required RegistroUsuarioDto UltimaAlteracao { get; init; }
    public required string Versao { get; init; }
}

public sealed record SaldoAberturaHistoricoDto(Guid Id, string? Acao, string? Motivo, decimal? ValorAnterior, decimal Valor,
    DateOnly? DataReferenciaAnterior, DateOnly DataReferencia, PessoaResumoDto Por, DateTime EmUtc);

public sealed record DefinicaoSaldoAberturaResultado(SaldoAberturaDto SaldoAbertura, bool Criado);

public sealed record ObterSaldoAberturaQuery : IRequest<SaldoAberturaDto?>;

public sealed record HistoricoSaldoAberturaQuery : IRequest<IReadOnlyList<SaldoAberturaHistoricoDto>>;

// Registro (sem versao) ou correção (com versao e justificativa) do saldo de abertura.
[System.Text.Json.Serialization.JsonUnmappedMemberHandling(System.Text.Json.Serialization.JsonUnmappedMemberHandling.Disallow)]
public sealed class DefinirSaldoAberturaRequest : IRequest<DefinicaoSaldoAberturaResultado>
{
    public decimal? Valor { get; set; }
    public DateOnly? DataReferencia { get; set; }
    public string? Justificativa { get; set; }
    public string? Versao { get; set; }
    [System.Text.Json.Serialization.JsonIgnore] public Guid UsuarioId { get; set; }
    [System.Text.Json.Serialization.JsonIgnore] public string IpResponsavel { get; set; } = string.Empty;
}
