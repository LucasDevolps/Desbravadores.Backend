using Almirante.Api.Dtos;
using Almirante.Api.Entities;
using Almirante.Api.Options;
using Almirante.Api.Services;
using Almirante.Api.Validation.Eventos;
using Almirante.Api.Validation.Lancamentos;
using FluentValidation.TestHelper;

namespace Almirante.Api.Tests;

// Issues #250, #251 e #252: contratos de entrada do evento rateado, do ajuste individual, do crédito e dos recebimentos.
public sealed class EventoRateioValidatorTests
{
    private static RegistrarEventoRequest Rateio(Action<RegistrarEventoRequest>? ajustar = null)
    {
        var request = new RegistrarEventoRequest
        {
            Titulo = "Acampamento", DataEvento = new DateOnly(2030, 1, 10), Local = "Sítio", IdempotencyKey = Guid.NewGuid().ToString(),
            Membros = [Guid.NewGuid()],
            Custos = [new EventoCustoRequest { Titulo = "Transporte", Modalidade = ModalidadeItemCusto.TotalFixo, Valor = 1000m }],
        };
        ajustar?.Invoke(request);
        return request;
    }

    [Fact]
    public void Rateio_Valido_SemCamposDoModeloAnterior()
    {
        new RegistrarEventoRequestValidator().TestValidate(Rateio()).ShouldNotHaveAnyValidationErrors();
        new RegistrarEventoRequestValidator().TestValidate(Rateio(r =>
        {
            r.Membros = null;
            r.Visitantes = [new VisitanteRequest { Nome = "Ana Visitante", Cpf = TestHelpers.NovoCpf(), Telefone = "11987654321", Email = "ana@x.com" }];
        })).ShouldNotHaveAnyValidationErrors();
    }

    [Fact]
    public void Rateio_RecusaCamposDoModeloAnteriorEItensInvalidos()
    {
        var validator = new RegistrarEventoRequestValidator();
        validator.TestValidate(Rateio(r => r.Transporte = new TransporteRequest { EhGratis = true, Valor = 0 }))
            .ShouldHaveValidationErrorFor(r => r.Transporte);
        validator.TestValidate(Rateio(r => r.SeguroObrigatorio = 1m)).ShouldHaveValidationErrorFor(r => r.SeguroObrigatorio);
        validator.TestValidate(Rateio(r => r.Alimentacao = new AlimentacaoRequest())).ShouldHaveValidationErrorFor(r => r.Alimentacao);
        validator.TestValidate(Rateio(r => r.ItensAdicionais = [])).ShouldHaveValidationErrorFor(r => r.ItensAdicionais);
        validator.TestValidate(Rateio(r => r.Custos = [])).ShouldHaveAnyValidationError();
        validator.TestValidate(Rateio(r => r.Custos = [new EventoCustoRequest { Titulo = " ", Modalidade = ModalidadeItemCusto.TotalFixo, Valor = 1m }]))
            .ShouldHaveAnyValidationError();
        validator.TestValidate(Rateio(r => r.Custos = [new EventoCustoRequest { Titulo = "X", Valor = 1m }])).ShouldHaveAnyValidationError();
        validator.TestValidate(Rateio(r => r.Custos = [new EventoCustoRequest { Titulo = "X", Modalidade = ModalidadeItemCusto.TotalFixo, Valor = 1.001m }]))
            .ShouldHaveAnyValidationError();
        var id = Guid.NewGuid();
        validator.TestValidate(Rateio(r => r.Custos =
        [
            new EventoCustoRequest { Id = id, Titulo = "A", Modalidade = ModalidadeItemCusto.TotalFixo, Valor = 1m },
            new EventoCustoRequest { Id = id, Titulo = "B", Modalidade = ModalidadeItemCusto.TotalFixo, Valor = 1m },
        ])).ShouldHaveAnyValidationError();
        validator.TestValidate(Rateio(r => r.Membros = [])).ShouldHaveAnyValidationError();
        validator.TestValidate(Rateio(r => r.Visitantes = [new VisitanteRequest { Nome = "", Cpf = "123" }])).ShouldHaveAnyValidationError();
        validator.TestValidate(Rateio(r => r.Visitantes = [new VisitanteRequest { Nome = "Ana", Email = "sem-arroba" }])).ShouldHaveAnyValidationError();
        validator.TestValidate(Rateio(r => r.Visitantes = [new VisitanteRequest { Nome = "Ana", Telefone = "12" }])).ShouldHaveAnyValidationError();
        validator.TestValidate(Rateio(r => r.Visitantes = [new VisitanteRequest { Id = Guid.NewGuid() }])).ShouldNotHaveAnyValidationErrors();
    }

    [Fact]
    public void Previa_VersaoOpcionalMasValida()
    {
        var validator = new PreviaEventoRequestValidator();
        var request = new PreviaEventoRequest
        {
            Titulo = "Passeio", DataEvento = new DateOnly(2030, 1, 10), Local = "Parque", Membros = [Guid.NewGuid()],
            Custos = [new EventoCustoRequest { Titulo = "Ônibus", Modalidade = ModalidadeItemCusto.TotalFixo, Valor = 10m }],
        };
        validator.TestValidate(request).ShouldNotHaveAnyValidationErrors();
        request.Versao = "inválida";
        validator.TestValidate(request).ShouldHaveValidationErrorFor(r => r.Versao);
        request.Versao = Convert.ToBase64String(new byte[8]);
        request.Motivo = new string('a', 256);
        validator.TestValidate(request).ShouldHaveValidationErrorFor(r => r.Motivo);
    }

    [Fact]
    public void Ajuste_ExigeMotivo_VersaoNaConfirmacao_EItensCoerentes()
    {
        var validator = new AjusteParticipanteRequestValidator();
        var item = Guid.NewGuid();
        var valido = new AjusteParticipanteRequest
        {
            Motivo = "Ana vai de carro", Itens = [new AjusteItemRequest { ItemId = item, Elegivel = false }],
            Extras = [new ExtraRequest { Titulo = "Inscrição", Valor = 50m }],
        };
        validator.TestValidate(valido).ShouldNotHaveAnyValidationErrors();

        valido.Confirmar = true;
        validator.TestValidate(valido).ShouldHaveValidationErrorFor(r => r.Versao);
        valido.Versao = Convert.ToBase64String(new byte[8]);
        validator.TestValidate(valido).ShouldNotHaveAnyValidationErrors();

        validator.TestValidate(new AjusteParticipanteRequest { Motivo = "x" }).ShouldHaveAnyValidationError();
        validator.TestValidate(new AjusteParticipanteRequest { Itens = [] }).ShouldHaveValidationErrorFor(r => r.Motivo);
        validator.TestValidate(new AjusteParticipanteRequest
        {
            Motivo = "x", Itens = [new AjusteItemRequest { ItemId = item }, new AjusteItemRequest { ItemId = item }],
        }).ShouldHaveAnyValidationError();
        validator.TestValidate(new AjusteParticipanteRequest { Motivo = "x", Itens = [new AjusteItemRequest()] }).ShouldHaveAnyValidationError();
        validator.TestValidate(new AjusteParticipanteRequest
        {
            Motivo = "x", Itens = [new AjusteItemRequest { ItemId = item, Elegivel = false, ValorFixado = 1m }],
        }).ShouldHaveAnyValidationError();
        validator.TestValidate(new AjusteParticipanteRequest
        {
            Motivo = "x", Itens = [new AjusteItemRequest { ItemId = item, ValorFixado = -1m }],
        }).ShouldHaveAnyValidationError();
        validator.TestValidate(new AjusteParticipanteRequest { Motivo = "x", Extras = [new ExtraRequest { Titulo = "A", Valor = 0m }] })
            .ShouldHaveAnyValidationError();
        validator.TestValidate(new AjusteParticipanteRequest { Motivo = "x", Extras = [new ExtraRequest { Titulo = "", Valor = 1m }] })
            .ShouldHaveAnyValidationError();
    }

    [Fact]
    public void Credito_ExigeMotivoEVersao()
    {
        var validator = new DevolverCreditoRequestValidator();
        validator.TestValidate(new DevolverCreditoRequest()).ShouldHaveValidationErrorFor(r => r.Motivo);
        validator.TestValidate(new DevolverCreditoRequest { Motivo = "Excedente" }).ShouldHaveValidationErrorFor(r => r.Versao);
        validator.TestValidate(new DevolverCreditoRequest { Motivo = "Excedente", Versao = Convert.ToBase64String(new byte[8]) })
            .ShouldNotHaveAnyValidationErrors();
    }

    [Fact]
    public void Recebimento_DistribuicaoComUmAlvoPorItem_ESemRepeticao()
    {
        var dataCivil = new DataCivil(TimeProvider.System, Microsoft.Extensions.Options.Options.Create(new ClubeOptions()));
        var validator = new RegistrarRecebimentoRequestValidator(dataCivil);
        var item = Guid.NewGuid();
        RegistrarRecebimentoRequest Novo(params DistribuicaoRecebimentoRequest[] itens) => new()
        {
            IdempotencyKey = Guid.NewGuid().ToString(), Data = dataCivil.Hoje(), Valor = 10m, Itens = itens,
        };

        validator.TestValidate(Novo(new DistribuicaoRecebimentoRequest { ItemId = item, Valor = 10m })).ShouldNotHaveAnyValidationErrors();
        validator.TestValidate(Novo(new DistribuicaoRecebimentoRequest { ItemId = item, ExtraId = item, Valor = 10m })).ShouldHaveAnyValidationError();
        validator.TestValidate(Novo(new DistribuicaoRecebimentoRequest { Valor = 10m })).ShouldHaveAnyValidationError();
        validator.TestValidate(Novo(new DistribuicaoRecebimentoRequest { ItemId = item, Valor = 0m })).ShouldHaveAnyValidationError();
        validator.TestValidate(Novo(new DistribuicaoRecebimentoRequest { ItemId = item, Valor = 5m }, new DistribuicaoRecebimentoRequest { ItemId = item, Valor = 5m }))
            .ShouldHaveAnyValidationError();
        validator.TestValidate(new RegistrarRecebimentoRequest { IdempotencyKey = "abc", Data = dataCivil.Hoje(), Valor = 1m }).ShouldHaveAnyValidationError();
        validator.TestValidate(new RegistrarRecebimentoRequest { IdempotencyKey = Guid.NewGuid().ToString() }).ShouldHaveAnyValidationError();
    }
}

internal static class ValidacaoRateioExtensoes
{
    public static void ShouldHaveAnyValidationError<T>(this TestValidationResult<T> resultado) => Assert.False(resultado.IsValid);
}
