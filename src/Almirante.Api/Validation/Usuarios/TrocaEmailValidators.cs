using Almirante.Api.Dtos;
using Almirante.Api.Services;
using FluentValidation;

namespace Almirante.Api.Validation.Usuarios;

public sealed class SolicitarTrocaEmailRequestValidator : AbstractValidator<SolicitarTrocaEmailRequest>
{
    public SolicitarTrocaEmailRequestValidator()
    {
        RuleLevelCascadeMode = CascadeMode.Stop;
        RuleFor(x => x.NovoEmail).NotEmpty().WithMessage("novoEmail é obrigatório.")
            .Must(UsuariosService.EmailValido).WithMessage("novoEmail em formato inválido.")
            .Must(e => e!.Trim().Length <= UsuariosService.EmailMaximo).WithMessage($"novoEmail deve ter no máximo {UsuariosService.EmailMaximo} caracteres.");
        RuleFor(x => x.SenhaAtualSolicitante).NotEmpty().WithMessage("senhaAtualSolicitante é obrigatória.");
    }
}

public sealed class ConfirmarTrocaEmailRequestValidator : AbstractValidator<ConfirmarTrocaEmailRequest>
{
    public ConfirmarTrocaEmailRequestValidator()
    {
        RuleFor(x => x.CodigoEmailAtual).Must(Codigo).WithMessage($"codigoEmailAtual deve ter {CodigosTrocaEmail.Digitos} dígitos.");
        RuleFor(x => x.CodigoEmailNovo).Must(Codigo).WithMessage($"codigoEmailNovo deve ter {CodigosTrocaEmail.Digitos} dígitos.");
    }

    private static bool Codigo(string? codigo) =>
        codigo?.Trim() is { Length: CodigosTrocaEmail.Digitos } c && c.All(char.IsAsciiDigit);
}
