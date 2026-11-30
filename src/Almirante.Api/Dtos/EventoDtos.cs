using System.Text.Json.Serialization;
using Almirante.Api.Entities;
using MediatR;

namespace Almirante.Api.Dtos;

public sealed record TransporteRequest
{
    public decimal? Valor { get; init; }

    public bool? EhGratis { get; init; }
}

public sealed record AlimentacaoRequest
{
    public bool? Individual { get; init; }

    public decimal? Valor { get; init; }
}

public sealed record EventoItemAdicionalRequest
{
    public string? Titulo { get; init; }
    public decimal? Valor { get; init; }
}

public abstract class EventoConteudoRequest
{
    public string? Titulo { get; set; }

    public string? Descricao { get; set; }

    public DateOnly? DataEvento { get; set; }

    public string? Local { get; set; }

    public TransporteRequest? Transporte { get; set; }
    public AlimentacaoRequest? Alimentacao { get; set; }

    public decimal? SeguroObrigatorio { get; set; }

    public IReadOnlyList<EventoItemAdicionalRequest>? ItensAdicionais { get; set; }

    [JsonConverter(typeof(MembrosJsonConverter))]
    public IReadOnlyList<Guid>? Membros { get; set; }
}

public sealed class RegistrarEventoRequest : EventoConteudoRequest, IRequest<RegistrarEventoResult>
{
    public Guid? EventoReferenciaId { get; set; }

    [JsonIgnore] public string? IdempotencyKey { get; set; }
    [JsonIgnore] public Guid UsuarioSolicitanteId { get; set; }
}

public sealed class UpdateEventoRequest : EventoConteudoRequest, IRequest<EventoDto>
{
    public string? Versao { get; set; }

    public string? Motivo { get; set; }

    [JsonIgnore] public Guid Id { get; set; }
    [JsonIgnore] public Guid UsuarioResponsavelId { get; set; }
    [JsonIgnore] public string IpResponsavel { get; set; } = string.Empty;
}

// Issue #238: registra a situação operacional do passeio inteiro (todos os cadastros ativos do mesmo eventoGrupoId).
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed class RegistrarSituacaoEventoRequest : IRequest<EventoDto>
{
    public Entities.SituacaoOperacionalEvento? Situacao { get; set; }
    public string? Motivo { get; set; }
    public string? Versao { get; set; }
    [JsonIgnore] public Guid Id { get; set; }
    [JsonIgnore] public Guid UsuarioResponsavelId { get; set; }
    [JsonIgnore] public string IpResponsavel { get; set; } = string.Empty;
}

public sealed class EstornarParticipanteRequest : IRequest<EventoDto>
{
    public string? Motivo { get; set; }

    public string? Versao { get; set; }

    [JsonIgnore] public Guid Id { get; set; }
    [JsonIgnore] public Guid MembroId { get; set; }
    [JsonIgnore] public Guid UsuarioResponsavelId { get; set; }
}

public sealed class DeleteEventoRequest : IRequest<Unit>
{
    public string? Motivo { get; set; }

    public string? Versao { get; set; }

    [JsonIgnore] public Guid Id { get; set; }
    [JsonIgnore] public Guid UsuarioResponsavelId { get; set; }
    [JsonIgnore] public string IpResponsavel { get; set; } = string.Empty;
}

public sealed record ListEventosQuery(DateOnly? DataInicial, DateOnly? DataFinal) : IRequest<EventosResponse>;

public sealed record GetEventoQuery(Guid Id) : IRequest<EventoDto?>;

public sealed record RegistrarEventoResult(EventoDto Evento, bool Criado);

public sealed record TransporteDto(decimal Valor, bool EhGratis);

public sealed record AlimentacaoDto(bool Individual, decimal Valor);

public sealed record EventoItemAdicionalDto(string Titulo, decimal Valor);

public sealed record EventoLancamentoDto(Guid Id, Guid MembroId, decimal Valor, StatusLancamento Status, decimal? ValorPago = null,
    bool ValorAjustado = false);

public sealed record EventoIsencaoDto(Guid MembroId, Guid LancamentoId, string Motivo, Guid IsentoPorUsuarioId, DateTime IsentoEmUtc);

public sealed record EventoDevolucaoDto(Guid Id, Guid MembroId, Guid LancamentoOrigemId, decimal Valor, DateOnly Vencimento,
    StatusLancamento Status, decimal? ValorDevolvido, DateOnly? DataDevolucao, string? Motivo, string? Justificativa);

public sealed record EventoDto
{
    public Guid Id { get; init; }
    public Guid EventoGrupoId { get; init; }
    public Guid? EventoReferenciaId { get; init; }
    public string Titulo { get; init; } = string.Empty;
    public string? Descricao { get; init; }
    public DateOnly DataEvento { get; init; }
    public required string Local { get; init; }
    public required TransporteDto Transporte { get; init; }
    public required AlimentacaoDto Alimentacao { get; init; }
    public decimal SeguroObrigatorio { get; init; }
    public IReadOnlyList<EventoItemAdicionalDto> ItensAdicionais { get; init; } = [];

    public required IReadOnlyList<Guid> Membros { get; init; }
    public int QuantidadeMembros { get; init; }
    public decimal ValorPorMembro { get; init; }
    public decimal Total { get; init; }
    public decimal TotalEstimado { get; init; }
    public decimal TotalPago { get; init; }
    public decimal ValorAReceber { get; init; }
    public decimal TotalDevolvido { get; init; }
    public bool Ativo { get; init; }

    // Issue #238: Planejado, Realizado ou Cancelado, igual em todos os cadastros do passeio. Independe do financeiro.
    public Entities.SituacaoOperacionalEvento SituacaoOperacional { get; init; } = Entities.SituacaoOperacionalEvento.Planejado;

    public required string Versao { get; init; }

    public required IReadOnlyList<EventoLancamentoDto> Lancamentos { get; init; }

    public IReadOnlyList<EventoDevolucaoDto> Devolucoes { get; init; } = [];

    public IReadOnlyList<EventoIsencaoDto> Isencoes { get; init; } = [];
}

public sealed record EventosResponse
{
    public required IReadOnlyList<EventoDto> Items { get; init; }
    public DateOnly DataInicial { get; init; }
    public DateOnly DataFinal { get; init; }

    public DateOnly DataMinimaCadastro { get; init; }
}
