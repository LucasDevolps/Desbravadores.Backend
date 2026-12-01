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

    // Issue #250: com custos, o evento é rateado por item (transporte, alimentacao, seguroObrigatorio e itensAdicionais ficam de fora).
    public IReadOnlyList<EventoCustoRequest>? Custos { get; set; }

    // Issue #251: participantes sem cargo nem login (só em evento rateado).
    public IReadOnlyList<VisitanteRequest>? Visitantes { get; set; }
}

public sealed record EventoCustoRequest
{
    public Guid? Id { get; init; }
    public string? Titulo { get; init; }
    public ModalidadeItemCusto? Modalidade { get; init; }
    public decimal? Valor { get; init; }
}

public sealed record VisitanteRequest
{
    public Guid? Id { get; init; }
    public string? Nome { get; init; }
    public string? Cpf { get; init; }
    public string? Telefone { get; init; }
    public string? Email { get; init; }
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

public sealed record EventoLancamentoDto(Guid Id, Guid? MembroId, decimal Valor, StatusLancamento Status, decimal? ValorPago = null,
    bool ValorAjustado = false, Guid? VisitanteId = null);

public sealed record EventoIsencaoDto(Guid MembroId, Guid LancamentoId, string Motivo, Guid IsentoPorUsuarioId, DateTime IsentoEmUtc);

public sealed record EventoDevolucaoDto(Guid Id, Guid? MembroId, Guid LancamentoOrigemId, decimal Valor, DateOnly Vencimento,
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

    public ModalidadeCobrancaEvento ModalidadeCobranca { get; init; } = ModalidadeCobrancaEvento.PorMembro;

    // Issue #250: itens de custo do evento rateado, com o custo previsto, o compromisso em despesas e o que já foi pago (issue #253).
    public IReadOnlyList<EventoCustoDto> Custos { get; init; } = [];

    // Issues #250 e #251: composição da cobrança de cada participante (membro ou visitante) do evento rateado.
    public IReadOnlyList<EventoParticipanteComposicaoDto> Participantes { get; init; } = [];

    // Issue #253: despesas de fornecedores ligadas ao evento.
    public IReadOnlyList<EventoDespesaDto> Despesas { get; init; } = [];

    // Issue #254: custo, total cobrado, recebido, saldo a receber, despesas pagas e saldo a pagar.
    public EventoIndicadoresDto Indicadores { get; init; } = EventoIndicadoresDto.Vazio;
}

public sealed record EventoCustoDto(Guid Id, int Ordem, string Titulo, ModalidadeItemCusto Modalidade, decimal Valor, decimal Custo,
    int Elegiveis, decimal Compromissado, decimal Pago);

public sealed record EventoParcelaDto(Guid ItemId, string Titulo, ModalidadeItemCusto Modalidade, bool Elegivel, decimal? ValorFixado,
    decimal Valor, decimal Recebido, decimal Saldo);

public sealed record EventoExtraDto(Guid Id, string Titulo, decimal Valor, decimal Recebido, decimal Saldo);

public sealed record EventoParticipanteComposicaoDto
{
    public Guid ParticipanteId { get; init; }
    public TipoParticipanteEvento Tipo { get; init; }
    public Guid? MembroId { get; init; }
    public Guid? VisitanteId { get; init; }
    public string? Nome { get; init; }
    public Guid? CobrancaId { get; init; }
    public StatusLancamento? Status { get; init; }
    public decimal Valor { get; init; }
    public decimal Recebido { get; init; }
    public decimal Saldo { get; init; }
    public decimal Credito { get; init; }
    public IReadOnlyList<EventoParcelaDto> Parcelas { get; init; } = [];
    public IReadOnlyList<EventoExtraDto> Extras { get; init; } = [];
}

[JsonConverter(typeof(JsonStringEnumConverter<TipoParticipanteEvento>))]
public enum TipoParticipanteEvento
{
    Membro = 1,
    Visitante = 2,
}

public sealed record EventoDespesaDto(Guid Id, string? Favorecido, Guid? MembroId, string? Descricao, Guid? ItemId, decimal Valor,
    DateOnly Vencimento, StatusLancamento Status, decimal Pago, decimal Saldo);

public sealed record EventoIndicadoresDto(decimal Custo, decimal TotalCobrado, decimal Recebido, decimal SaldoAReceber, decimal Devolvido,
    decimal AguardandoDevolucao, decimal DespesasCompromissadas, decimal DespesasPagas, decimal SaldoAPagar)
{
    public static readonly EventoIndicadoresDto Vazio = new(0, 0, 0, 0, 0, 0, 0, 0, 0);
}

// Prévia oficial (issue #250): o que o PUT faria, calculado no banco e desfeito, com a versão que deve ser enviada na confirmação.
public sealed class PreviaEventoRequest : EventoConteudoRequest, IRequest<PreviaEventoDto>
{
    public string? Versao { get; set; }
    public string? Motivo { get; set; }
    [JsonIgnore] public Guid Id { get; set; }
    [JsonIgnore] public Guid UsuarioResponsavelId { get; set; }
    [JsonIgnore] public string IpResponsavel { get; set; } = string.Empty;
}

public sealed record PreviaEventoDto(string Versao, EventoIndicadoresDto Antes, EventoDto Depois, IReadOnlyList<ImpactoParcelaDto> Impactos);

public sealed record ImpactoParcelaDto(Guid ParticipanteId, string? Nome, decimal ValorAntes, decimal ValorDepois)
{
    public decimal Diferenca => ValorDepois - ValorAntes;
}

// Issue #251: ajuste individual de um participante do evento rateado (elegibilidade, valor fixado por item e adicionais exclusivos).
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed class AjusteParticipanteRequest : IRequest<AjusteParticipanteDto>
{
    public string? Versao { get; set; }
    public string? Motivo { get; set; }
    public IReadOnlyList<AjusteItemRequest>? Itens { get; set; }
    public IReadOnlyList<ExtraRequest>? Extras { get; set; }
    [JsonIgnore] public Guid Id { get; set; }
    [JsonIgnore] public Guid ParticipanteId { get; set; }
    [JsonIgnore] public bool Confirmar { get; set; }
    [JsonIgnore] public Guid UsuarioResponsavelId { get; set; }
    [JsonIgnore] public string IpResponsavel { get; set; } = string.Empty;
}

public sealed record AjusteItemRequest
{
    public Guid? ItemId { get; init; }
    public bool? Elegivel { get; init; }
    public decimal? ValorFixado { get; init; }
}

public sealed record ExtraRequest
{
    public Guid? Id { get; init; }
    public string? Titulo { get; init; }
    public decimal? Valor { get; init; }
}

public sealed record AjusteParticipanteDto(bool Confirmado, string Versao, EventoParticipanteComposicaoDto Participante,
    IReadOnlyList<ImpactoParcelaDto> Impactos, EventoIndicadoresDto Indicadores);

// Issue #251: devolve o crédito do participante (recebido acima do valor atual da cobrança) pelo fluxo de devoluções da issue #209.
public sealed class DevolverCreditoRequest : IRequest<EventoDto>
{
    public string? Motivo { get; set; }
    public string? Versao { get; set; }
    [JsonIgnore] public Guid Id { get; set; }
    [JsonIgnore] public Guid ParticipanteId { get; set; }
    [JsonIgnore] public Guid UsuarioResponsavelId { get; set; }
}

public sealed record ListarVisitantesQuery(string? Busca) : IRequest<IReadOnlyList<VisitanteDto>>;

public sealed record VisitanteDto(Guid Id, string Nome, string? CpfMascarado, string? Telefone, string? Email);

public sealed record EventosResponse
{
    public required IReadOnlyList<EventoDto> Items { get; init; }
    public DateOnly DataInicial { get; init; }
    public DateOnly DataFinal { get; init; }

    public DateOnly DataMinimaCadastro { get; init; }
}
