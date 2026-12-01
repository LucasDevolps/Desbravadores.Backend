using System.Text.Json.Serialization;

namespace Almirante.Api.Entities;

// Issue #250: PorMembro é o modelo legado (valor por membro × participantes); RateioPorItem compõe a cobrança item a item.
[JsonConverter(typeof(JsonStringEnumConverter<ModalidadeCobrancaEvento>))]
public enum ModalidadeCobrancaEvento
{
    PorMembro = 1,
    RateioPorItem = 2,
}

// PorParticipante: cada participante elegível paga o valor do item. TotalFixo: o valor do item é dividido entre os elegíveis.
[JsonConverter(typeof(JsonStringEnumConverter<ModalidadeItemCusto>))]
public enum ModalidadeItemCusto
{
    PorParticipante = 1,
    TotalFixo = 2,
}

// Item de custo de um evento rateado. O Id é a identidade estável do item: renomear ou mudar o valor mantém o mesmo Id.
public sealed class EventoItemCusto
{
    public Guid Id { get; set; }
    public Guid EventoId { get; set; }
    public int Ordem { get; set; }
    public required string Titulo { get; set; }
    public ModalidadeItemCusto Modalidade { get; set; }
    public decimal Valor { get; set; }
    public bool Ativo { get; set; } = true;
    public DateTime CriadoEmUtc { get; set; }
    public DateTime? DesativadoEmUtc { get; set; }
}

// Parcela de um participante em um item: elegibilidade, valor fixado individualmente (opcional) e o valor vigente calculado.
public sealed class EventoParcela
{
    public Guid Id { get; set; }
    public Guid EventoId { get; set; }
    public Guid ParticipanteId { get; set; }
    public Guid ItemId { get; set; }
    public bool Elegivel { get; set; } = true;
    public decimal? ValorFixado { get; set; }
    public decimal Valor { get; set; }
    public bool Ativo { get; set; } = true;
    public DateTime AtualizadoEmUtc { get; set; }
}

// Adicional exclusivo de um participante (issue #251): soma só na cobrança dele e não entra no custo do evento.
public sealed class EventoExtra
{
    public Guid Id { get; set; }
    public Guid EventoId { get; set; }
    public Guid ParticipanteId { get; set; }
    public required string Titulo { get; set; }
    public decimal Valor { get; set; }
    public bool Ativo { get; set; } = true;
    public Guid CriadoPorUsuarioId { get; set; }
    public DateTime CriadoEmUtc { get; set; }
    public DateTime? DesativadoEmUtc { get; set; }
}

// Visitante identificado (issue #251): participa e é cobrado sem cargo nem login. O CPF, quando informado, reaproveita o cadastro.
public sealed class Visitante
{
    public Guid Id { get; set; }
    public required string Nome { get; set; }
    public string? Cpf { get; set; }
    public string? Telefone { get; set; }
    public string? Email { get; set; }
    public Guid CriadoPorUsuarioId { get; set; }
    public DateTime CriadoEmUtc { get; set; }
}
