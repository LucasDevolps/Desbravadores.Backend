using Almirante.Api.Dtos;
using Almirante.Api.Services;
using Almirante.Api.Validation.Usuarios;
using FluentValidation;

namespace Almirante.Api.Validation.Lancamentos;

public sealed class RegistrarRecebimentoRequestValidator : AbstractValidator<RegistrarRecebimentoRequest>
{
    public RegistrarRecebimentoRequestValidator(DataCivil dataCivil)
    {
        RuleLevelCascadeMode = CascadeMode.Stop;
        RuleFor(x => x.IdempotencyKey)
            .Must(key => !string.IsNullOrWhiteSpace(key)).WithMessage("Informe o header Idempotency-Key (UUID).")
            .Must(key => EventoRegras.NormalizarIdempotencyKey(key) is not null).WithMessage("Idempotency-Key deve ser um UUID válido.")
            .OverridePropertyName("Idempotency-Key");
        RuleFor(x => x.Data).NotNull().WithMessage("data é obrigatória (yyyy-MM-dd).")
            .Must(d => d!.Value <= dataCivil.Hoje()).WithMessage("data não pode ser futura (fuso do clube).");
        RuleFor(x => x.Valor).NotNull().WithMessage("valor é obrigatório.")
            .Must(v => v > 0 && EventoRegras.ValorValido(v!.Value)).WithMessage("valor deve ser maior que zero e ter no máximo duas casas decimais.");
        RuleFor(x => x.Itens!).Must(i => i.Count <= RateioRegras.CustosMaximo + RateioRegras.ExtrasMaximo)
            .WithMessage("itens tem entradas demais.").When(x => x.Itens is not null);
        RuleForEach(x => x.Itens).NotNull().WithMessage("item da distribuição não pode ser nulo.").ChildRules(item =>
        {
            item.RuleLevelCascadeMode = CascadeMode.Stop;
            item.RuleFor(i => i).Must(i => (i.ItemId is not null) ^ (i.ExtraId is not null)).WithName("itemId")
                .WithMessage("informe itemId ou extraId (um dos dois).");
            item.RuleFor(i => i.Valor).NotNull().WithMessage("valor do item é obrigatório.")
                .Must(v => v > 0 && EventoRegras.ValorValido(v!.Value)).WithMessage("valor do item deve ser maior que zero e ter no máximo duas casas decimais.");
        });
        RuleFor(x => x.Itens!).Must(i => i.Select(d => (d!.ItemId, d.ExtraId)).Distinct().Count() == i.Count)
            .WithMessage("itens não pode repetir o mesmo item.").When(x => x.Itens is not null && x.Itens.All(i => i is not null));
    }
}

public sealed class EstornarRecebimentoRequestValidator : AbstractValidator<EstornarRecebimentoRequest>
{
    public EstornarRecebimentoRequestValidator()
    {
        RuleLevelCascadeMode = CascadeMode.Stop;
        RuleFor(x => x.Motivo)
            .Must(m => !string.IsNullOrWhiteSpace(m)).WithMessage("motivo é obrigatório.")
            .Must(m => m!.Trim().Length <= Data.AlmiranteDbContext.MovimentacaoMotivoMaximo)
            .WithMessage($"motivo deve ter no máximo {Data.AlmiranteDbContext.MovimentacaoMotivoMaximo} caracteres.")
            .Must(m => TextoVarchar.CabeNaPagina1252(m!.Trim())).WithMessage(TextoVarchar.ForaDaPagina1252("motivo"));
    }
}
