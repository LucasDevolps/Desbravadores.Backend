namespace Almirante.Api.Entities;

public sealed class Evento
{
    public Guid Id { get; set; }

    public Guid EventoGrupoId { get; set; }
    public Guid? EventoReferenciaId { get; set; }

    public required string Titulo { get; set; }
    public string? Descricao { get; set; }

    public DateOnly DataEvento { get; set; }
    public required string Local { get; set; }

    public bool TransporteEhGratis { get; set; }
    public decimal TransporteValor { get; set; }
    public bool AlimentacaoIndividual { get; set; }
    public decimal AlimentacaoValor { get; set; }
    public decimal SeguroObrigatorio { get; set; }
    public decimal ItensAdicionaisValor { get; set; }

    public decimal ValorPorMembro { get; set; }

    // Issue #250: eventos legados ficam em PorMembro; RateioPorItem usa evento_itens_custo e evento_parcelas (ValorPorMembro fica zero).
    public ModalidadeCobrancaEvento ModalidadeCobranca { get; set; } = ModalidadeCobrancaEvento.PorMembro;

    public bool Ativo { get; set; } = true;

    // Issue #238: situação operacional do passeio, igual em todos os cadastros do mesmo EventoGrupoId. Independe do financeiro.
    public SituacaoOperacionalEvento SituacaoOperacional { get; set; } = SituacaoOperacionalEvento.Planejado;
    public Guid? SituacaoRegistradaPorUsuarioId { get; set; }
    public DateTime? SituacaoRegistradaEmUtc { get; set; }

    public byte[] Versao { get; set; } = [];

    public Guid CriadoPorUsuarioId { get; set; }
    public DateTime CriadoEmUtc { get; set; }
    public Guid? AtualizadoPorUsuarioId { get; set; }
    public DateTime? AtualizadoEmUtc { get; set; }

    public ICollection<EventoMembro> Membros { get; set; } = [];
}

[System.Text.Json.Serialization.JsonConverter(typeof(System.Text.Json.Serialization.JsonStringEnumConverter<SituacaoOperacionalEvento>))]
public enum SituacaoOperacionalEvento
{
    Planejado = 1,
    Realizado = 2,
    Cancelado = 3,
}

// Gravado só pelo trigger TR_eventos_SituacaoHistorico: cada mudança de situação de cada cadastro do passeio.
public sealed class HistoricoSituacaoEvento
{
    public Guid Id { get; set; }
    public Guid EventoId { get; set; }
    public Guid EventoGrupoId { get; set; }
    public SituacaoOperacionalEvento SituacaoAnterior { get; set; }
    public SituacaoOperacionalEvento SituacaoNova { get; set; }
    public string? Motivo { get; set; }
    public Guid UsuarioResponsavelId { get; set; }
    public string IpResponsavel { get; set; } = string.Empty;
    public DateTime OcorridoEmUtc { get; set; }
}
