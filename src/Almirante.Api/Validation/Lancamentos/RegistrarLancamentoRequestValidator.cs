using Almirante.Api.Dtos;
using Almirante.Api.Services;
using Almirante.Api.Validation.Usuarios;
using Almirante.Api.Data;
using Almirante.Api.Entities;
using FluentValidation;
namespace Almirante.Api.Validation.Lancamentos;
public sealed class RegistrarLancamentoRequestValidator : AbstractValidator<RegistrarLancamentoRequest>
{
    public RegistrarLancamentoRequestValidator(TimeProvider clock)
    {
        RuleFor(x => x.Finalidade).LancamentoFinalidadeValida();
        RuleFor(x => x.Categoria).IsInEnum();
        RuleFor(x => x.TipoFluxo).IsInEnum();
        RuleFor(x => x.Valor).LancamentoValorValido();
        RuleFor(x => x.Vencimento).NotEmpty().WithMessage("Vencimento é obrigatório.");
        RuleFor(x => x.Vencimento)
            .GreaterThanOrEqualTo(_ => DateOnly.FromDateTime(clock.GetUtcNow().UtcDateTime))
            .WithMessage("Vencimento não pode ser uma data no passado.")
            .When(x => x.Pagamento is null);
        RuleFor(x => x.MembroId).Null().When(x => x.AplicarATodosOsMembros)
            .WithMessage("membroId não pode ser informado quando aplicarATodosOsMembros é true.");
        RuleFor(x => x.MembroId).NotNull().When(x => !x.AplicarATodosOsMembros && !EhDespesaComFavorecido(x))
            .WithMessage("membroId é obrigatório quando aplicarATodosOsMembros é false (despesa de Saída pode usar favorecido).");

        // Issue #253: favorecido, evento, item e pagamento inicial valem só para despesa (Saída) individual.
        RuleFor(x => x.Favorecido).Null().WithMessage("favorecido só vale para despesa (tipoFluxo Saída) individual.")
            .When(x => x.TipoFluxo != TipoFluxoLancamento.Saida || x.AplicarATodosOsMembros);
        RuleFor(x => x.EventoId).Null().WithMessage("eventoId só vale para despesa (tipoFluxo Saída) individual.")
            .When(x => x.TipoFluxo != TipoFluxoLancamento.Saida || x.AplicarATodosOsMembros);
        RuleFor(x => x.Pagamento).Null().WithMessage("pagamento só vale para despesa (tipoFluxo Saída) individual.")
            .When(x => x.TipoFluxo != TipoFluxoLancamento.Saida || x.AplicarATodosOsMembros);
        RuleFor(x => x.EventoItemId).Null().WithMessage("eventoItemId exige eventoId.").When(x => x.EventoId is null);
        RuleFor(x => x.Favorecido!)
            .Must(f => EventoRegras.NormalizarTitulo(f).Length > 0).WithMessage("favorecido não pode ser vazio.")
            .Must(f => EventoRegras.NormalizarTitulo(f).Length <= AlmiranteDbContext.FavorecidoMaximo)
            .WithMessage($"favorecido deve ter no máximo {AlmiranteDbContext.FavorecidoMaximo} caracteres.")
            .Must(f => TextoVarchar.CabeNaPagina1252(EventoRegras.NormalizarTitulo(f))).WithMessage(TextoVarchar.ForaDaPagina1252("favorecido"))
            .When(x => x.Favorecido is not null);
        RuleFor(x => x.Favorecido).Null().WithMessage("informe membroId ou favorecido, não os dois.").When(x => x.MembroId is not null);
        RuleFor(x => x.Pagamento!.DataPagamento).NotNull().WithMessage("pagamento.dataPagamento é obrigatória (yyyy-MM-dd).")
            .Must(d => d!.Value <= DateOnly.FromDateTime(clock.GetUtcNow().UtcDateTime)).WithMessage("pagamento.dataPagamento não pode ser futura.")
            .OverridePropertyName("Pagamento.DataPagamento").When(x => x.Pagamento is not null);
        RuleFor(x => x.Pagamento!.ValorPago).NotNull().WithMessage("pagamento.valorPago é obrigatório.")
            .Must((x, v) => v > 0 && v <= x.Valor && decimal.Round(v!.Value, 2) == v)
            .WithMessage("pagamento.valorPago deve ser maior que zero, ter no máximo 2 casas e não passar do valor.")
            .OverridePropertyName("Pagamento.ValorPago").When(x => x.Pagamento is not null);
        RuleFor(x => x.Descricao!).CabeEmVarchar("descricao", 500).When(x => x.Descricao is not null);
        RuleFor(x => x.IdempotencyKey).MaximumLength(100);
        RuleFor(x => x.IdempotencyKey).Must(x => UsuariosService.SomenteAsciiImprimivel(x!.Trim())).When(x => x.IdempotencyKey is not null)
            .WithMessage("Idempotency-Key deve conter apenas caracteres ASCII.");
        RuleFor(x => x.IdempotencyKey).Must(x => !string.IsNullOrWhiteSpace(x)).When(x => x.AplicarATodosOsMembros)
            .WithMessage("Informe o header Idempotency-Key ao aplicar a todos os membros.");
    }

    private static bool EhDespesaComFavorecido(RegistrarLancamentoRequest x) =>
        x.TipoFluxo == TipoFluxoLancamento.Saida && !string.IsNullOrWhiteSpace(x.Favorecido);
}
