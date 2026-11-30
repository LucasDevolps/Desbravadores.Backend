using Almirante.Api.Dtos;
using Almirante.Api.Services;
using Almirante.Api.Validation.Almoxarifado;
using Almirante.Api.Validation.Formacao;
using Almirante.Api.Validation.Usuarios;
using FluentValidation;

namespace Almirante.Api.Validation.Secretaria;

public abstract class DocumentoConteudoValidator<T> : AbstractValidator<T> where T : DocumentoConteudoRequest
{
    protected DocumentoConteudoValidator()
    {
        RuleLevelCascadeMode = CascadeMode.Stop;
        RuleFor(x => x.Titulo).TextoObrigatorio("titulo", RegrasSecretaria.TituloMaximo);
        RuleFor(x => x.Tipo).TextoObrigatorio("tipo", RegrasSecretaria.TipoMaximo);
        RuleFor(x => x.Conteudo)
            .NotNull().WithMessage("conteudo é obrigatório (use \"\" para um documento em branco).")
            .Must(c => c!.Length <= RegrasSecretaria.ConteudoMaximo)
            .WithMessage($"conteudo deve ter no máximo {RegrasSecretaria.ConteudoMaximo} caracteres.")
            .Must(RegrasSecretaria.ConteudoNaPagina1252).WithMessage(TextoVarchar.ForaDaPagina1252("conteudo"));
    }
}

public sealed class CriarDocumentoRequestValidator : DocumentoConteudoValidator<CriarDocumentoRequest>
{
    public CriarDocumentoRequestValidator() =>
        RuleFor(x => x.IdempotencyKey)
            .Must(k => EventoRegras.NormalizarIdempotencyKey(k) is not null)
            .WithMessage("O header Idempotency-Key é obrigatório e deve ser um UUID.")
            .OverridePropertyName("Idempotency-Key");
}

public sealed class AtualizarDocumentoRequestValidator : DocumentoConteudoValidator<AtualizarDocumentoRequest>
{
    public AtualizarDocumentoRequestValidator() => RuleFor(x => x.Versao).VersaoValida();
}

public sealed class ExcluirDocumentoRequestValidator : AbstractValidator<ExcluirDocumentoRequest>
{
    public ExcluirDocumentoRequestValidator()
    {
        RuleLevelCascadeMode = CascadeMode.Stop;
        RuleFor(x => x.Justificativa).Justificativa();
        RuleFor(x => x.Versao).VersaoValida();
    }
}

public sealed class ListarDocumentosQueryValidator : AbstractValidator<ListarDocumentosQuery>
{
    public ListarDocumentosQueryValidator()
    {
        RuleFor(x => x.Busca).TextoOpcional("busca", RegrasSecretaria.BuscaMaximo);
        RuleFor(x => x.Tipo).TextoOpcional("tipo", RegrasSecretaria.TipoMaximo);
        RuleFor(x => x.Page).GreaterThanOrEqualTo(1).OverridePropertyName("page").WithMessage("page deve ser maior ou igual a 1.");
        RuleFor(x => x.PageSize).InclusiveBetween(1, RegrasSecretaria.PageSizeMaximo).OverridePropertyName("pageSize")
            .WithMessage($"pageSize deve estar entre 1 e {RegrasSecretaria.PageSizeMaximo}.");
    }
}
