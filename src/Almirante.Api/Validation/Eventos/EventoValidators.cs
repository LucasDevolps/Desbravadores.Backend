using Almirante.Api.Dtos;
using Almirante.Api.Services;
using Almirante.Api.Validation.Usuarios;
using Almirante.Api.Data;
using FluentValidation;

namespace Almirante.Api.Validation.Eventos;

public abstract class EventoConteudoValidator<T> : AbstractValidator<T> where T : EventoConteudoRequest
{
    protected EventoConteudoValidator()
    {
        RuleLevelCascadeMode = CascadeMode.Stop;
        Func<decimal, bool> valorValido = EventoRegras.ValorValido;

        RuleFor(x => x.Titulo)
            .Must(titulo => EventoRegras.NormalizarTitulo(titulo).Length > 0).WithMessage("titulo é obrigatório.")
            .Must(titulo => EventoRegras.NormalizarTitulo(titulo).Length <= EventoRegras.TituloMaximo)
            .WithMessage($"titulo deve ter no máximo {EventoRegras.TituloMaximo} caracteres.")
            .Must(titulo => TextoVarchar.CabeNaPagina1252(EventoRegras.NormalizarTitulo(titulo)))
            .WithMessage(TextoVarchar.ForaDaPagina1252("titulo"));

        RuleFor(x => x.Descricao)
            .Must(descricao => EventoRegras.NormalizarDescricao(descricao)!.Length <= EventoRegras.DescricaoMaximo)
            .WithMessage($"descricao deve ter no máximo {EventoRegras.DescricaoMaximo} caracteres.")
            .Must(descricao => TextoVarchar.CabeNaPagina1252(EventoRegras.NormalizarDescricao(descricao)!, permitirQuebraDeLinha: true))
            .WithMessage(TextoVarchar.ForaDaPagina1252("descricao"))
            .When(x => EventoRegras.NormalizarDescricao(x.Descricao) is not null);

        RuleFor(x => x.DataEvento).NotNull().WithMessage("dataEvento é obrigatório (yyyy-MM-dd).");

        RuleFor(x => x.Local)
            .Must(local => EventoRegras.NormalizarLocal(local).Length > 0).WithMessage("local é obrigatório.")
            .Must(local => EventoRegras.NormalizarLocal(local).Length <= EventoRegras.LocalMaximo)
            .WithMessage($"local deve ter no máximo {EventoRegras.LocalMaximo} caracteres.")
            .Must(local => TextoVarchar.CabeNaPagina1252(EventoRegras.NormalizarLocal(local)))
            .WithMessage(TextoVarchar.ForaDaPagina1252("local"));

        When(x => x.Custos is null, () =>
        {
            RuleFor(x => x.Transporte).NotNull().WithMessage("transporte é obrigatório (objeto com ehGratis e valor).");
            RuleFor(x => x.Transporte!.EhGratis).NotNull().WithMessage("transporte.ehGratis é obrigatório.").When(x => x.Transporte is not null);
            RuleFor(x => x.Transporte!.Valor).NotNull().WithMessage("transporte.valor é obrigatório (pode ser zero).").When(x => x.Transporte is not null);
            RuleFor(x => x.Transporte!.Valor!.Value).Must(valorValido).WithMessage(MensagemValor("transporte.valor")).OverridePropertyName("Transporte.Valor")
                .When(x => x.Transporte is { EhGratis: false, Valor: not null });

            RuleFor(x => x.Alimentacao).NotNull().WithMessage("alimentacao é obrigatório (objeto com individual e valor).");
            RuleFor(x => x.Alimentacao!.Individual).NotNull().WithMessage("alimentacao.individual é obrigatório.").When(x => x.Alimentacao is not null);
            RuleFor(x => x.Alimentacao!.Valor).NotNull().WithMessage("alimentacao.valor é obrigatório (pode ser zero).").When(x => x.Alimentacao is not null);
            RuleFor(x => x.Alimentacao!.Valor!.Value).Must(valorValido).WithMessage(MensagemValor("alimentacao.valor")).OverridePropertyName("Alimentacao.Valor")
                .When(x => x.Alimentacao is { Individual: false, Valor: not null });

            RuleFor(x => x.SeguroObrigatorio).NotNull().WithMessage("seguroObrigatorio é obrigatório (pode ser zero).");
            RuleFor(x => x.SeguroObrigatorio!.Value).Must(valorValido).WithMessage(MensagemValor("seguroObrigatorio")).OverridePropertyName("SeguroObrigatorio")
                .When(x => x.SeguroObrigatorio.HasValue);

            RuleFor(x => x.ItensAdicionais!).Must(itens => itens.Count <= EventoRegras.ItensMaximo)
                .WithMessage($"itensAdicionais aceita no máximo {EventoRegras.ItensMaximo} itens.")
                .When(x => x.ItensAdicionais is not null);
            RuleForEach(x => x.ItensAdicionais).NotNull().WithMessage("item adicional não pode ser nulo.").ChildRules(item =>
            {
                item.RuleLevelCascadeMode = CascadeMode.Stop;
                item.RuleFor(i => i.Titulo)
                    .Must(titulo => EventoRegras.NormalizarTitulo(titulo).Length > 0).WithMessage("titulo do item é obrigatório.")
                    .Must(titulo => EventoRegras.NormalizarTitulo(titulo).Length <= EventoRegras.ItemTituloMaximo)
                    .WithMessage($"titulo do item deve ter no máximo {EventoRegras.ItemTituloMaximo} caracteres.")
                    .Must(titulo => TextoVarchar.CabeNaPagina1252(EventoRegras.NormalizarTitulo(titulo)))
                    .WithMessage(TextoVarchar.ForaDaPagina1252("titulo"));
                item.RuleFor(i => i.Valor).NotNull().WithMessage("valor do item é obrigatório.")
                    .Must(valor => valor > 0 && EventoRegras.ValorValido(valor!.Value))
                    .WithMessage($"valor do item deve ser maior que zero, ter no máximo duas casas decimais e não exceder {EventoRegras.ValorMaximo:0.00}.");
            }).When(x => x.ItensAdicionais is not null);

            RuleFor(x => x.Membros).NotNull().WithMessage("membros é obrigatório (um GUID ou um array de GUIDs).")
                .Must(m => m!.Count > 0).WithMessage("membros não pode ser vazio.")
                .Must(m => m!.Count <= MembrosJsonConverter.MaximoMembros).WithMessage($"membros aceita no máximo {MembrosJsonConverter.MaximoMembros} itens.")
                .Must(m => m!.All(id => id != Guid.Empty)).WithMessage("membros não pode conter GUID vazio.")
                .Must(m => m!.Distinct().Count() == m!.Count)
                .WithMessage(m => "membros não pode conter GUIDs repetidos: " +
                    string.Join(", ", m.Membros!.GroupBy(id => id).Where(g => g.Count() > 1).Select(g => g.Key)) + ".");

            RuleFor(x => x).Must(TotalCabeNoBanco).WithName("total").WithMessage("O total do evento excede o limite monetário suportado.")
                .When(ConteudoNumericoValido);
        });

        When(x => x.Custos is not null, RegrasDoRateio);
    }

    private void RegrasDoRateio()
    {
        RuleFor(x => x.Transporte).Null().WithMessage("transporte não é usado em evento com custos: informe o transporte como um item de custos.");
        RuleFor(x => x.Alimentacao).Null().WithMessage("alimentacao não é usado em evento com custos: informe a alimentação como um item de custos.");
        RuleFor(x => x.SeguroObrigatorio).Null().WithMessage("seguroObrigatorio não é usado em evento com custos: informe o seguro como um item de custos.");
        RuleFor(x => x.ItensAdicionais).Null().WithMessage("itensAdicionais não é usado em evento com custos: informe cada adicional como um item de custos.");

        RuleFor(x => x.Custos!).Must(c => c.Count > 0).WithMessage("custos não pode ser vazio.")
            .Must(c => c.Count <= RateioRegras.CustosMaximo).WithMessage($"custos aceita no máximo {RateioRegras.CustosMaximo} itens.")
            .Must(c => c.Where(i => i?.Id is not null).Select(i => i!.Id).Distinct().Count() == c.Count(i => i?.Id is not null))
            .WithMessage("custos não pode repetir o mesmo id.");
        RuleForEach(x => x.Custos).NotNull().WithMessage("item de custo não pode ser nulo.").ChildRules(item =>
        {
            item.RuleLevelCascadeMode = CascadeMode.Stop;
            item.RuleFor(i => i.Id).NotEqual(Guid.Empty).WithMessage("id do item não pode ser um GUID vazio.").When(i => i.Id.HasValue);
            item.RuleFor(i => i.Titulo)
                .Must(titulo => EventoRegras.NormalizarTitulo(titulo).Length > 0).WithMessage("titulo do item é obrigatório.")
                .Must(titulo => EventoRegras.NormalizarTitulo(titulo).Length <= EventoRegras.ItemTituloMaximo)
                .WithMessage($"titulo do item deve ter no máximo {EventoRegras.ItemTituloMaximo} caracteres.")
                .Must(titulo => TextoVarchar.CabeNaPagina1252(EventoRegras.NormalizarTitulo(titulo)))
                .WithMessage(TextoVarchar.ForaDaPagina1252("titulo"));
            item.RuleFor(i => i.Modalidade).NotNull().WithMessage("modalidade do item é obrigatória (PorParticipante ou TotalFixo).")
                .IsInEnum().WithMessage("modalidade do item deve ser PorParticipante ou TotalFixo.");
            item.RuleFor(i => i.Valor).NotNull().WithMessage("valor do item é obrigatório (pode ser zero).")
                .Must(valor => EventoRegras.ValorValido(valor!.Value)).WithMessage(MensagemValor("valor do item"));
        });

        RuleFor(x => x.Membros!)
            .Must(m => m.Count <= MembrosJsonConverter.MaximoMembros).WithMessage($"membros aceita no máximo {MembrosJsonConverter.MaximoMembros} itens.")
            .Must(m => m.All(id => id != Guid.Empty)).WithMessage("membros não pode conter GUID vazio.")
            .Must(m => m.Distinct().Count() == m.Count).WithMessage("membros não pode conter GUIDs repetidos.")
            .When(x => x.Membros is not null);
        RuleFor(x => x).Must(x => (x.Membros?.Count ?? 0) + (x.Visitantes?.Count ?? 0) > 0).WithName("membros")
            .WithMessage("informe pelo menos um participante em membros ou visitantes.");
        RuleFor(x => x.Visitantes!).Must(v => v.Count <= RateioRegras.VisitantesMaximo)
            .WithMessage($"visitantes aceita no máximo {RateioRegras.VisitantesMaximo} itens.").When(x => x.Visitantes is not null);
        RuleForEach(x => x.Visitantes).NotNull().WithMessage("visitante não pode ser nulo.").ChildRules(v =>
        {
            v.RuleLevelCascadeMode = CascadeMode.Stop;
            v.RuleFor(i => i.Nome)
                .Must(nome => EventoRegras.NormalizarTitulo(nome).Length > 0).WithMessage("nome do visitante é obrigatório (sem id).")
                .Must(nome => EventoRegras.NormalizarTitulo(nome).Length <= AlmiranteDbContext.VisitanteNomeMaximo)
                .WithMessage($"nome do visitante deve ter no máximo {AlmiranteDbContext.VisitanteNomeMaximo} caracteres.")
                .Must(nome => TextoVarchar.CabeNaPagina1252(EventoRegras.NormalizarTitulo(nome))).WithMessage(TextoVarchar.ForaDaPagina1252("nome"))
                .When(i => i.Id is null);
            v.RuleFor(i => i.Cpf).Must(cpf => Cpf.EhValido(UsuariosService.NormalizarCpf(cpf))).WithMessage("cpf do visitante inválido.")
                .When(i => !string.IsNullOrWhiteSpace(i.Cpf));
            v.RuleFor(i => i.Telefone).Must(t => TelefoneBrasileiro.EhValido(UsuariosService.NormalizarTelefone(t))).WithMessage("telefone do visitante inválido.")
                .When(i => !string.IsNullOrWhiteSpace(i.Telefone));
            v.RuleFor(i => i.Email).Must(e => e!.Trim().Length <= 100 && e.Contains('@') && UsuariosService.SomenteAsciiImprimivel(e.Trim()))
                .WithMessage("email do visitante inválido.").When(i => !string.IsNullOrWhiteSpace(i.Email));
        });
    }

    protected static string MensagemValor(string campo) =>
        $"{campo} deve ser maior ou igual a zero, ter no máximo duas casas decimais e não exceder {EventoRegras.ValorMaximo:0.00}.";

    private static bool ConteudoNumericoValido(T x) =>
        x.Transporte is { EhGratis: not null, Valor: not null } && x.Alimentacao is { Individual: not null, Valor: not null }
        && x.SeguroObrigatorio.HasValue && x.Membros is { Count: > 0 } && x.DataEvento.HasValue
        && (x.Transporte.EhGratis.Value || EventoRegras.ValorValido(x.Transporte.Valor.Value))
        && (x.Alimentacao.Individual.Value || EventoRegras.ValorValido(x.Alimentacao.Valor.Value))
        && EventoRegras.ValorValido(x.SeguroObrigatorio.Value)
        && (x.ItensAdicionais is null || (x.ItensAdicionais.Count <= EventoRegras.ItensMaximo
            && x.ItensAdicionais.All(i => i is { Valor: > 0 } && EventoRegras.ValorValido(i.Valor!.Value))));

    private static bool TotalCabeNoBanco(T x)
    {
        var por = (x.Transporte!.EhGratis!.Value ? 0m : x.Transporte.Valor!.Value)
            + (x.Alimentacao!.Individual!.Value ? 0m : x.Alimentacao.Valor!.Value) + x.SeguroObrigatorio!.Value
            + (x.ItensAdicionais ?? []).Sum(i => i.Valor!.Value);
        return por <= EventoRegras.ValorMaximo && por * x.Membros!.Count <= EventoRegras.ValorMaximo;
    }
}

public sealed class RegistrarEventoRequestValidator : EventoConteudoValidator<RegistrarEventoRequest>
{
    public RegistrarEventoRequestValidator()
    {
        RuleFor(x => x.EventoReferenciaId).NotEqual(Guid.Empty).WithMessage("eventoReferenciaId não pode ser um GUID vazio.")
            .When(x => x.EventoReferenciaId.HasValue);

        RuleFor(x => x.IdempotencyKey)
            .Must(key => !string.IsNullOrWhiteSpace(key)).WithMessage("Informe o header Idempotency-Key (UUID).")
            .Must(key => EventoRegras.NormalizarIdempotencyKey(key) is not null).WithMessage("Idempotency-Key deve ser um UUID válido.")
            .OverridePropertyName("Idempotency-Key");
    }
}

public sealed class UpdateEventoRequestValidator : EventoConteudoValidator<UpdateEventoRequest>
{
    public UpdateEventoRequestValidator()
    {
        RuleFor(x => x.Versao)
            .Must(v => EventoRegras.TentarLerVersao(v, out _)).WithMessage("versao é obrigatória e deve ser a versão devolvida pela API.");
        RuleFor(x => x.Motivo)
            .Must(m => m!.Trim().Length is >= 1 and <= EventoRegras.MotivoMaximo)
            .WithMessage($"motivo deve ter de 1 a {EventoRegras.MotivoMaximo} caracteres.")
            .Must(m => TextoVarchar.CabeNaPagina1252(m!.Trim())).WithMessage(TextoVarchar.ForaDaPagina1252("motivo"))
            .When(x => x.Motivo is not null);
    }
}

public sealed class RegistrarSituacaoEventoRequestValidator : AbstractValidator<RegistrarSituacaoEventoRequest>
{
    public RegistrarSituacaoEventoRequestValidator()
    {
        RuleFor(x => x.Situacao).NotNull().WithMessage("situacao é obrigatória (Planejado, Realizado ou Cancelado).")
            .IsInEnum().WithMessage("situacao deve ser Planejado, Realizado ou Cancelado.");
        RuleFor(x => x.Motivo)
            .Must(m => m is null || m.Trim().Length <= EventoRegras.MotivoMaximo).WithMessage($"motivo deve ter no máximo {EventoRegras.MotivoMaximo} caracteres.")
            .Must(m => m is null || TextoVarchar.CabeNaPagina1252(m.Trim())).WithMessage(TextoVarchar.ForaDaPagina1252("motivo"));
        RuleFor(x => x.Versao)
            .Must(v => EventoRegras.TentarLerVersao(v, out _)).WithMessage("versao é obrigatória e deve ser a versão devolvida pela API.");
    }
}

public sealed class EstornarParticipanteRequestValidator : AbstractValidator<EstornarParticipanteRequest>
{
    public EstornarParticipanteRequestValidator()
    {
        RuleLevelCascadeMode = CascadeMode.Stop;
        RuleFor(x => x.Motivo)
            .Must(m => !string.IsNullOrWhiteSpace(m)).WithMessage("motivo é obrigatório.")
            .Must(m => m!.Trim().Length <= EventoRegras.MotivoMaximo).WithMessage($"motivo deve ter no máximo {EventoRegras.MotivoMaximo} caracteres.")
            .Must(m => TextoVarchar.CabeNaPagina1252(m!.Trim())).WithMessage(TextoVarchar.ForaDaPagina1252("motivo"));
        RuleFor(x => x.Versao)
            .Must(v => EventoRegras.TentarLerVersao(v, out _)).WithMessage("versao é obrigatória e deve ser a versão devolvida pela API.");
    }
}

public sealed class DeleteEventoRequestValidator : AbstractValidator<DeleteEventoRequest>
{
    public DeleteEventoRequestValidator()
    {
        RuleLevelCascadeMode = CascadeMode.Stop;
        RuleFor(x => x.Motivo)
            .Must(m => !string.IsNullOrWhiteSpace(m)).WithMessage("motivo é obrigatório.")
            .Must(m => m!.Trim().Length <= EventoRegras.MotivoMaximo).WithMessage($"motivo deve ter no máximo {EventoRegras.MotivoMaximo} caracteres.")
            .Must(m => TextoVarchar.CabeNaPagina1252(m!.Trim())).WithMessage(TextoVarchar.ForaDaPagina1252("motivo"));
        RuleFor(x => x.Versao)
            .Must(v => EventoRegras.TentarLerVersao(v, out _)).WithMessage("versao é obrigatória e deve ser a versão devolvida pela API.");
    }
}

public sealed class ListEventosQueryValidator : AbstractValidator<ListEventosQuery>
{
    public ListEventosQueryValidator()
    {
        RuleFor(x => x.DataFinal).NotNull().WithMessage("Informe dataFinal junto com dataInicial (yyyy-MM-dd).").When(x => x.DataInicial.HasValue);
        RuleFor(x => x.DataInicial).NotNull().WithMessage("Informe dataInicial junto com dataFinal (yyyy-MM-dd).").When(x => x.DataFinal.HasValue);
        RuleFor(x => x).Must(x => x.DataInicial!.Value <= x.DataFinal!.Value)
            .WithName("dataInicial").WithMessage("dataInicial não pode ser posterior a dataFinal.")
            .When(x => x.DataInicial.HasValue && x.DataFinal.HasValue);

        RuleFor(x => x).Must(x => x.DataFinal!.Value.DayNumber - x.DataInicial!.Value.DayNumber < PeriodoMaximoDias)
            .WithName("dataFinal").WithMessage($"O período consultado não pode ultrapassar {PeriodoMaximoDias} dias.")
            .When(x => x.DataInicial.HasValue && x.DataFinal.HasValue && x.DataInicial.Value <= x.DataFinal.Value);
    }

    public const int PeriodoMaximoDias = 366;
}

public sealed class PreviaEventoRequestValidator : EventoConteudoValidator<PreviaEventoRequest>
{
    public PreviaEventoRequestValidator()
    {
        RuleFor(x => x.Versao)
            .Must(v => EventoRegras.TentarLerVersao(v, out _)).WithMessage("versao, quando informada, deve ser a versão devolvida pela API.")
            .When(x => !string.IsNullOrWhiteSpace(x.Versao));
        RuleFor(x => x.Motivo)
            .Must(m => m!.Trim().Length is >= 1 and <= EventoRegras.MotivoMaximo)
            .WithMessage($"motivo deve ter de 1 a {EventoRegras.MotivoMaximo} caracteres.")
            .Must(m => TextoVarchar.CabeNaPagina1252(m!.Trim())).WithMessage(TextoVarchar.ForaDaPagina1252("motivo"))
            .When(x => x.Motivo is not null);
    }
}

public sealed class AjusteParticipanteRequestValidator : AbstractValidator<AjusteParticipanteRequest>
{
    public AjusteParticipanteRequestValidator()
    {
        RuleLevelCascadeMode = CascadeMode.Stop;
        RuleFor(x => x.Motivo)
            .Must(m => !string.IsNullOrWhiteSpace(m)).WithMessage("motivo é obrigatório.")
            .Must(m => m!.Trim().Length <= EventoRegras.MotivoMaximo).WithMessage($"motivo deve ter no máximo {EventoRegras.MotivoMaximo} caracteres.")
            .Must(m => TextoVarchar.CabeNaPagina1252(m!.Trim())).WithMessage(TextoVarchar.ForaDaPagina1252("motivo"));
        RuleFor(x => x.Versao)
            .Must(v => EventoRegras.TentarLerVersao(v, out _)).WithMessage("versao é obrigatória e deve ser a versão devolvida pela API.")
            .When(x => x.Confirmar || !string.IsNullOrWhiteSpace(x.Versao));
        RuleFor(x => x).Must(x => x.Itens is not null || x.Extras is not null).WithName("itens")
            .WithMessage("informe itens e/ou extras a ajustar.");
        RuleFor(x => x.Itens!)
            .Must(i => i.Count <= RateioRegras.CustosMaximo).WithMessage($"itens aceita no máximo {RateioRegras.CustosMaximo} entradas.")
            .Must(i => i.All(a => a?.ItemId is { } id && id != Guid.Empty)).WithMessage("itemId é obrigatório em cada ajuste.")
            .Must(i => i.Select(a => a!.ItemId).Distinct().Count() == i.Count).WithMessage("itens não pode repetir o mesmo itemId.")
            .When(x => x.Itens is not null);
        RuleForEach(x => x.Itens).ChildRules(item =>
        {
            item.RuleFor(i => i.ValorFixado).Must(v => EventoRegras.ValorValido(v!.Value))
                .WithMessage("valorFixado deve ser maior ou igual a zero e ter no máximo duas casas decimais.").When(i => i.ValorFixado.HasValue);
            item.RuleFor(i => i.ValorFixado).Null().WithMessage("valorFixado só vale para item elegível (elegivel = false já zera a parcela).")
                .When(i => i.Elegivel == false);
        }).When(x => x.Itens is not null && x.Itens.All(i => i is not null));
        RuleFor(x => x.Extras!).Must(e => e.Count <= RateioRegras.ExtrasMaximo)
            .WithMessage($"extras aceita no máximo {RateioRegras.ExtrasMaximo} itens.").When(x => x.Extras is not null);
        RuleForEach(x => x.Extras).NotNull().WithMessage("adicional não pode ser nulo.").ChildRules(extra =>
        {
            extra.RuleLevelCascadeMode = CascadeMode.Stop;
            extra.RuleFor(e => e.Titulo)
                .Must(t => EventoRegras.NormalizarTitulo(t).Length > 0).WithMessage("titulo do adicional é obrigatório.")
                .Must(t => EventoRegras.NormalizarTitulo(t).Length <= EventoRegras.ItemTituloMaximo)
                .WithMessage($"titulo do adicional deve ter no máximo {EventoRegras.ItemTituloMaximo} caracteres.")
                .Must(t => TextoVarchar.CabeNaPagina1252(EventoRegras.NormalizarTitulo(t))).WithMessage(TextoVarchar.ForaDaPagina1252("titulo"));
            extra.RuleFor(e => e.Valor).NotNull().WithMessage("valor do adicional é obrigatório.")
                .Must(v => v > 0 && EventoRegras.ValorValido(v!.Value)).WithMessage("valor do adicional deve ser maior que zero e ter no máximo duas casas decimais.");
        });
    }
}

public sealed class DevolverCreditoRequestValidator : AbstractValidator<DevolverCreditoRequest>
{
    public DevolverCreditoRequestValidator()
    {
        RuleLevelCascadeMode = CascadeMode.Stop;
        RuleFor(x => x.Motivo)
            .Must(m => !string.IsNullOrWhiteSpace(m)).WithMessage("motivo é obrigatório.")
            .Must(m => m!.Trim().Length <= EventoRegras.MotivoMaximo).WithMessage($"motivo deve ter no máximo {EventoRegras.MotivoMaximo} caracteres.")
            .Must(m => TextoVarchar.CabeNaPagina1252(m!.Trim())).WithMessage(TextoVarchar.ForaDaPagina1252("motivo"));
        RuleFor(x => x.Versao)
            .Must(v => EventoRegras.TentarLerVersao(v, out _)).WithMessage("versao é obrigatória e deve ser a versão devolvida pela API.");
    }
}
