namespace Almirante.Api.Entities;

public sealed class EventoMembro
{
    public Guid Id { get; set; }
    public Guid EventoId { get; set; }
    public Evento? Evento { get; set; }
    public Guid EventoGrupoId { get; set; }
    // Exatamente um entre MembroId e VisitanteId (visitante só em evento rateado, issue #251).
    public Guid? MembroId { get; set; }
    public Guid? VisitanteId { get; set; }
    public Guid? LancamentoId { get; set; }
    public bool Isento { get; set; }
    public Guid? IsencaoLancamentoId { get; set; }
    public string? IsencaoMotivo { get; set; }
    public Guid? IsentoPorUsuarioId { get; set; }
    public DateTime? IsentoEmUtc { get; set; }
    public bool Ativo { get; set; } = true;
    public DateTime CriadoEmUtc { get; set; }
    public DateTime? DesativadoEmUtc { get; set; }
}
