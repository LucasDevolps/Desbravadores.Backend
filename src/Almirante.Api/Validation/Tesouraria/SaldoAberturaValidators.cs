using Almirante.Api.Dtos;
using Almirante.Api.Services;
using Almirante.Api.Validation.Formacao;
using FluentValidation;

namespace Almirante.Api.Validation.Tesouraria;

public sealed class DefinirSaldoAberturaRequestValidator : AbstractValidator<DefinirSaldoAberturaRequest>
{
    public DefinirSaldoAberturaRequestValidator()
    {
        RuleFor(x => x.Valor).NotNull().WithMessage("valor é obrigatório (pode ser negativo ou zero).")
            .Must(v => RegrasSaldoAbertura.ValorValido(v!.Value)).When(x => x.Valor is not null)
            .WithMessage("valor deve ter no máximo duas casas decimais e caber em decimal(18,2).");
        RuleFor(x => x.DataReferencia).NotNull().WithMessage("dataReferencia é obrigatória (yyyy-MM-dd).");
        RuleFor(x => x.Justificativa).TextoOpcional("justificativa", 255);
        RuleFor(x => x.Versao).VersaoValida().When(x => x.Versao is not null);
    }
}
