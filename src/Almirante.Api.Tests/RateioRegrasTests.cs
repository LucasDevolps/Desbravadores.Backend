using Almirante.Api.Entities;
using Almirante.Api.Infrastructure;
using Almirante.Api.Services;

namespace Almirante.Api.Tests;

// Issues #250, #251 e #252: regras puras do rateio por item e da situação das cobranças pagas por recebimentos.
public sealed class RateioRegrasTests
{
    private static List<ParcelaRateio> Participantes(int quantidade) => Enumerable.Range(1, quantidade)
        .Select(i => new ParcelaRateio(Guid.NewGuid(), new Guid($"00000000-0000-0000-0000-{i:D12}"), true, null)).ToList();

    [Fact]
    public void TotalFixo_MilEntreDez_DuzentosComAlimentacao()
    {
        var p = Participantes(10);
        var transporte = RateioRegras.Calcular("Transporte", ModalidadeItemCusto.TotalFixo, 1000m, p);
        var alimentacao = RateioRegras.Calcular("Alimentação", ModalidadeItemCusto.TotalFixo, 1000m, p);

        Assert.All(p, x => Assert.Equal(200m, transporte[x.ParticipanteId] + alimentacao[x.ParticipanteId]));
    }

    [Fact]
    public void TotalFixo_ParticipanteNaoElegivel_RedistribuiEntreNoveComCentavoDeterministico()
    {
        var p = Participantes(10);
        p[0] = p[0] with { Elegivel = false };

        var valores = RateioRegras.Calcular("Transporte", ModalidadeItemCusto.TotalFixo, 1000m, p);

        Assert.Equal(0m, valores[p[0].ParticipanteId]);
        var nove = p.Skip(1).Select(x => valores[x.ParticipanteId]).ToList();
        Assert.Equal(8, nove.Count(v => v == 111.11m));
        Assert.Equal(1, nove.Count(v => v == 111.12m));
        Assert.Equal(111.12m, valores[p[1].ParticipanteId]);
        Assert.Equal(1000m, nove.Sum());
        Assert.Equal(valores, RateioRegras.Calcular("Transporte", ModalidadeItemCusto.TotalFixo, 1000m, p.AsEnumerable().Reverse().ToList()));
    }

    [Fact]
    public void TotalFixo_PreservaValorFixado_EDivideORestante()
    {
        var p = Participantes(3);
        p[2] = p[2] with { ValorFixado = 40m };

        var valores = RateioRegras.Calcular("Ônibus", ModalidadeItemCusto.TotalFixo, 100m, p);

        Assert.Equal((30m, 30m, 40m), (valores[p[0].ParticipanteId], valores[p[1].ParticipanteId], valores[p[2].ParticipanteId]));
    }

    [Fact]
    public void TotalFixo_SemElegivelComValorARatear_Conflito()
    {
        var p = Participantes(2).Select(x => x with { Elegivel = false }).ToList();

        var erro = Assert.Throws<ApiProblemException>(() => RateioRegras.Calcular("Ônibus", ModalidadeItemCusto.TotalFixo, 100m, p));

        Assert.Equal(409, erro.Status);
        Assert.Equal(RateioRegras.CodigoSemElegiveis, erro.Extensions!["codigo"]);
    }

    [Fact]
    public void TotalFixo_TodosFixadosSemSobra_EZeroSemElegiveis_Aceitos()
    {
        var p = Participantes(2).Select(x => x with { ValorFixado = 50m }).ToList();
        Assert.Equal(100m, RateioRegras.Calcular("Ônibus", ModalidadeItemCusto.TotalFixo, 100m, p).Values.Sum());

        var semElegiveis = Participantes(2).Select(x => x with { Elegivel = false }).ToList();
        Assert.All(RateioRegras.Calcular("Grátis", ModalidadeItemCusto.TotalFixo, 0m, semElegiveis).Values, v => Assert.Equal(0m, v));
    }

    [Fact]
    public void TotalFixo_FixadosAcimaDoTotal_Conflito()
    {
        var p = Participantes(2).Select(x => x with { ValorFixado = 60m }).ToList();

        var erro = Assert.Throws<ApiProblemException>(() => RateioRegras.Calcular("Ônibus", ModalidadeItemCusto.TotalFixo, 100m, p));

        Assert.Equal(RateioRegras.CodigoFixadosExcedem, erro.Extensions!["codigo"]);
    }

    [Fact]
    public void PorParticipante_CadaElegivelPagaOValorOuOFixado()
    {
        var p = Participantes(3);
        p[1] = p[1] with { Elegivel = false };
        p[2] = p[2] with { ValorFixado = 5m };

        var valores = RateioRegras.Calcular("Seguro", ModalidadeItemCusto.PorParticipante, 12m, p);

        Assert.Equal((12m, 0m, 5m), (valores[p[0].ParticipanteId], valores[p[1].ParticipanteId], valores[p[2].ParticipanteId]));
        Assert.Equal(17m, RateioRegras.CustoDoItem(ModalidadeItemCusto.PorParticipante, 12m, valores.Values));
        Assert.Equal(12m, RateioRegras.CustoDoItem(ModalidadeItemCusto.TotalFixo, 12m, valores.Values));
    }

    [Fact]
    public void SaldoECredito()
    {
        Assert.Equal(2000m, RateioRegras.Saldo(2050m, 50m));
        Assert.Equal(0m, RateioRegras.Saldo(100m, 150m));
        Assert.Equal(30m, RateioRegras.Credito(100m, 150m, 20m));
        Assert.Equal(0m, RateioRegras.Credito(100m, 50m, 0m));
    }

    [Fact]
    public void DataQuitacao_UsaAMovimentacaoQueAlcancaOValor()
    {
        var nov = new MovimentoQuitacao(new DateOnly(2026, 11, 10), DateTime.UtcNow, 50m);
        var dez = new MovimentoQuitacao(new DateOnly(2026, 12, 1), DateTime.UtcNow, 100m);

        Assert.Equal(new DateOnly(2026, 12, 1), RateioRegras.DataQuitacao(150m, [dez, nov]));
        Assert.Null(RateioRegras.DataQuitacao(200m, [nov, dez]));
        Assert.Null(RateioRegras.DataQuitacao(0m, [nov]));
    }

    [Fact]
    public void AplicarSituacao_PendenteParcialQuitadoEVoltaComEstorno()
    {
        var hoje = new DateOnly(2026, 12, 1);
        var usuario = Guid.NewGuid();
        var cobranca = new Lancamento
        {
            Id = Guid.NewGuid(), Categoria = CategoriaLancamento.Evento, Valor = 150m, Vencimento = hoje.AddDays(10), Status = StatusLancamento.Pendente,
        };
        var nov = new MovimentoQuitacao(new DateOnly(2026, 11, 10), DateTime.UtcNow, 50m);
        var dez = new MovimentoQuitacao(new DateOnly(2026, 12, 1), DateTime.UtcNow, 100m);

        RateioRegras.AplicarSituacao(cobranca, [nov], usuario, DateTime.UtcNow, hoje);
        Assert.Equal((StatusLancamento.Pendente, (DateOnly?)null, (decimal?)null), (cobranca.Status, cobranca.DataPagamento, cobranca.ValorPago));

        RateioRegras.AplicarSituacao(cobranca, [nov, dez], usuario, DateTime.UtcNow, hoje);
        Assert.Equal((StatusLancamento.Pago, (DateOnly?)dez.Data, (decimal?)150m, (Guid?)usuario),
            (cobranca.Status, cobranca.DataPagamento, cobranca.ValorPago, cobranca.PagamentoRegistradoPorUsuarioId));

        cobranca.Vencimento = hoje.AddDays(-1);
        RateioRegras.AplicarSituacao(cobranca, [nov], usuario, DateTime.UtcNow, hoje);
        Assert.Equal((StatusLancamento.Atrasado, (DateOnly?)null), (cobranca.Status, cobranca.DataPagamento));

        cobranca.Vencimento = hoje.AddDays(3);
        RateioRegras.AplicarSituacao(cobranca, [nov], usuario, DateTime.UtcNow, hoje);
        Assert.Equal(StatusLancamento.Pendente, cobranca.Status);
    }

    [Fact]
    public void AplicarSituacao_ValorZeroComRecebido_FicaPagoSemDadosDeLiquidacao()
    {
        var cobranca = new Lancamento { Id = Guid.NewGuid(), Categoria = CategoriaLancamento.Evento, Valor = 0m, Vencimento = new DateOnly(2026, 12, 20) };

        RateioRegras.AplicarSituacao(cobranca, [new MovimentoQuitacao(new DateOnly(2026, 11, 1), DateTime.UtcNow, 30m)], Guid.NewGuid(),
            DateTime.UtcNow, new DateOnly(2026, 12, 1));

        Assert.Equal((StatusLancamento.Pago, (decimal?)null), (cobranca.Status, cobranca.ValorPago));
    }

    [Fact]
    public void DistribuirAutomaticamente_PreencheItensNaOrdem()
    {
        var a = Guid.NewGuid();
        var b = Guid.NewGuid();
        var c = Guid.NewGuid();

        var distribuicao = RateioRegras.DistribuirAutomaticamente(100m, [(a, 0m), (b, 60m), (c, 90m)]);

        Assert.Equal([(b, 60m), (c, 40m)], distribuicao);
        Assert.Empty(RateioRegras.DistribuirAutomaticamente(0m, [(a, 10m)]));
    }

    [Fact]
    public void HashDoPagamento_CabeNaColunaRequestHash_MesmoComValorAlto()
    {
        var hash = LancamentosService.HashPagamento(Guid.NewGuid(), new DateOnly(2026, 12, 1), 9_999_999.99m);

        Assert.Equal(64, hash.Length);
        Assert.NotEqual(hash, LancamentosService.HashPagamento(Guid.NewGuid(), new DateOnly(2026, 12, 1), 9_999_999.99m));
    }

    [Fact]
    public void MascararCpf()
    {
        Assert.Equal("***.456.789-**", EventosService.MascararCpf("12345678901"));
        Assert.Null(EventosService.MascararCpf(null));
        Assert.Null(EventosService.MascararCpf("123"));
    }
}
