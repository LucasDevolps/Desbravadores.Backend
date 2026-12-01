using System.Text.Json.Serialization;
using Almirante.Api.Entities;
using MediatR;

namespace Almirante.Api.Dtos;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed class AtualizarMeusDadosRequest : DadosPessoaisRequest, IRequest<MeusDadosDto>
{
    [JsonIgnore] public Guid UsuarioId { get; set; }
    [JsonIgnore] public string IpResponsavel { get; set; } = string.Empty;
}

public sealed record ObterMeusDadosQuery(Guid UsuarioId) : IRequest<MeusDadosDto>;

public sealed class MeusDadosDto
{
    public Guid Id { get; set; }
    public required string Nome { get; set; }
    public required string Email { get; set; }
    public string? Cpf { get; set; }
    public DateOnly? DataNascimento { get; set; }
    public string? Telefone { get; set; }
    public string? ResponsavelNome { get; set; }
    public string? ResponsavelEmail { get; set; }
    public string? ResponsavelCpf { get; set; }
    public string? ResponsavelTelefone { get; set; }
    public string? Rg { get; set; }
    public string? TipoSanguineo { get; set; }
    public string? DoencasAlergias { get; set; }
    public bool EhCin { get; set; }
    public DateOnly? DataExpiracao { get; set; }
    public EnderecoDto? Endereco { get; set; }

    public string? FotoUrl => PossuiFoto ? "/api/Me/foto" : null;

    public required MeCargoDto Cargo { get; set; }

    [JsonIgnore] public bool PossuiFoto { get; set; }
}

public sealed record ListarMeusEventosQuery(Guid UsuarioId) : IRequest<MeusEventosResponse>;

public sealed record ObterMeuEventoQuery(Guid UsuarioId, Guid EventoId) : IRequest<EventoParticipanteDto?>;

public sealed record MeusEventosResponse
{
    public required IReadOnlyList<EventoParticipanteDto> Items { get; init; }
}

public sealed record EventoParticipanteDto
{
    public Guid Id { get; init; }
    public required string Titulo { get; init; }
    public string? Descricao { get; init; }
    public DateOnly DataEvento { get; init; }
    public required string Local { get; init; }
    public required TransporteDto Transporte { get; init; }
    public required AlimentacaoDto Alimentacao { get; init; }
    public decimal SeguroObrigatorio { get; init; }
    public IReadOnlyList<EventoItemAdicionalDto> ItensAdicionais { get; init; } = [];
    public decimal ValorPorMembro { get; init; }

    public ModalidadeCobrancaEvento ModalidadeCobranca { get; init; } = ModalidadeCobrancaEvento.PorMembro;

    public MinhaCobrancaDto? MinhaCobranca { get; init; }

    public IReadOnlyList<MinhaDevolucaoDto> MinhasDevolucoes { get; init; } = [];
}

public sealed record MinhaCobrancaDto(decimal Valor, DateOnly Vencimento, StatusLancamento Status)
{
    // Issue #254: só os dados do próprio participante: recebido, saldo, crédito, composição por item e recebimentos.
    public decimal Recebido { get; init; }
    public decimal Saldo { get; init; }
    public decimal Credito { get; init; }
    public IReadOnlyList<EventoParcelaDto> Itens { get; init; } = [];
    public IReadOnlyList<EventoExtraDto> Extras { get; init; } = [];
    public IReadOnlyList<MeuRecebimentoDto> Recebimentos { get; init; } = [];
}

public sealed record MeuRecebimentoDto(DateOnly Data, decimal Valor);

public sealed record MinhaDevolucaoDto(decimal Valor, DateOnly Vencimento, StatusLancamento Status, decimal? ValorDevolvido,
    DateOnly? DataDevolucao, string? Justificativa);

public sealed record ListarMembrosQuery : IRequest<IReadOnlyList<MembroResumoDto>>;

public sealed record MembroResumoDto(Guid Id, string Nome, string Cargo, string Role);
