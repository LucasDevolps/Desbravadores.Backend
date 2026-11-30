using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Almirante.Api.Dtos;
using Almirante.Api.Entities;
using Almirante.Api.Options;
using Almirante.Api.Services;

namespace Almirante.Api.Tests;

// Issues #190, #197, #198, #199 e #200 sem SQL Server. Cada teste usa uma fábrica própria: os totais da Tesouraria são globais.
public sealed class TesourariaTests : IAsyncLifetime
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private readonly AlmiranteApiFactory _factory = new();
    private HttpClient _client = null!;
    private Guid _membroId;

    // Hoje no fuso do clube (Clube:FusoHorario padrão), a mesma referência da API.
    private static DateOnly Hoje => DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(DateTimeOffset.UtcNow,
        TimeZoneInfo.FindSystemTimeZoneById("America/Sao_Paulo")).DateTime);

    private static DateOnly MesAtual => new(Hoje.Year, Hoje.Month, 1);

    public async Task InitializeAsync()
    {
        _client = await TestHelpers.CreateAuthenticatedClientAsync(_factory);
        _membroId = (await TestHelpers.AddUsuarioAsync(_factory, "Membro da tesouraria", "CONS")).Id;
        await DesativarLancamentoDemonstrativoDoSeedAsync();
    }

    private Task DesativarLancamentoDemonstrativoDoSeedAsync() =>
        TestHelpers.WithDbAsync(_factory, async db =>
        {
            foreach (var lancamento in db.Lancamentos)
                lancamento.Ativo = false;
            return await db.SaveChangesAsync();
        });

    public Task DisposeAsync()
    {
        _client.Dispose();
        _factory.Dispose();
        return Task.CompletedTask;
    }

    private async Task<TesourariaResumoResponse> ObterAsync()
    {
        var resposta = await _client.GetAsync("/api/Tesouraria/Resumo");
        Assert.True(resposta.StatusCode == HttpStatusCode.OK, await resposta.Content.ReadAsStringAsync());
        return (await resposta.Content.ReadFromJsonAsync<TesourariaResumoResponse>(Json))!;
    }

    private Task<TesourariaResumoResponse> ObterNoInstanteAsync(DateTimeOffset agora)
    {
        var dataCivil = new DataCivil(new RelogioManualDeTeste(agora), Microsoft.Extensions.Options.Options.Create(new ClubeOptions()));
        return TestHelpers.WithDbAsync(_factory, db => new TesourariaService(db, dataCivil).ObterResumoAsync(CancellationToken.None));
    }

    private Task<Guid> LancamentoAsync(TipoFluxoLancamento fluxo, decimal valor, StatusLancamento status = StatusLancamento.Pendente,
        DateOnly? dataPagamento = null, decimal? valorPago = null, bool ativo = true, string finalidade = LancamentoFinalidades.Outros,
        DateOnly? vencimento = null, Guid? membroId = null) =>
        TestHelpers.WithDbAsync(_factory, async db =>
        {
            var lancamento = new Lancamento
            {
                Id = Guid.NewGuid(), MembroId = membroId ?? _membroId, Finalidade = finalidade, Categoria = CategoriaLancamento.Clube,
                TipoFluxo = fluxo, Valor = valor, Vencimento = vencimento ?? dataPagamento ?? MesAtual, Status = status, Ativo = ativo,
                DataPagamento = dataPagamento, ValorPago = valorPago,
                PagamentoRegistradoPorUsuarioId = dataPagamento is null ? null : _membroId,
                PagamentoRegistradoEmUtc = dataPagamento is null ? null : DateTime.UtcNow,
            };
            db.Lancamentos.Add(lancamento);
            await db.SaveChangesAsync();
            return lancamento.Id;
        });

    private Task<Guid> MensalidadeAsync(StatusLancamento status, DateOnly vencimento, Guid? membroId = null) =>
        LancamentoAsync(TipoFluxoLancamento.Entrada, 25m, status, vencimento: vencimento, finalidade: LancamentoFinalidades.Mensalidade,
            membroId: membroId);

    private Task<Guid> PagoAsync(TipoFluxoLancamento fluxo, decimal valorPago, DateOnly data, decimal? valor = null) =>
        LancamentoAsync(fluxo, valor ?? valorPago, StatusLancamento.Pago, data, valorPago);

    [Fact(DisplayName = "Resumo sem movimentação devolve as seis competências até o mês atual, em ordem cronológica e zeradas")]
    public async Task TesourariaResumo_ObterResumo_SemMovimentoRetornaSeisCompetenciasZeradasAsync()
    {
        //Arrange
        var esperado = Enumerable.Range(-5, 6).Select(MesAtual.AddMonths)
            .Select(m => new TesourariaCompetenciaDto(m.Year, m.Month, 0m, 0m));

        //Act
        var resumo = await ObterAsync();

        //Assert
        Assert.Equal(esperado, resumo.ReceitasDespesas);
        Assert.Equal(0m, resumo.SaldoEmCaixa);
        Assert.Equal(0, resumo.MensalidadesPendentes);
        Assert.Equal(0m, resumo.ReceitaMes);
        Assert.Equal(0m, resumo.DespesasMes);
    }

    [Fact(DisplayName = "Resumo soma o valorPago por mês de dataPagamento e tipoFluxo, com zero nos meses sem movimento")]
    public async Task TesourariaResumo_ObterResumo_SomaValorPagoPorMesETipoFluxoAsync()
    {
        //Arrange
        var mesRetrasado = MesAtual.AddMonths(-2);
        await PagoAsync(TipoFluxoLancamento.Entrada, 100m, MesAtual.AddMonths(-5));
        await PagoAsync(TipoFluxoLancamento.Entrada, 33.33m, mesRetrasado);
        await PagoAsync(TipoFluxoLancamento.Entrada, 66.67m, mesRetrasado.AddMonths(1).AddDays(-1));
        await PagoAsync(TipoFluxoLancamento.Saida, 18.9m, mesRetrasado, valor: 20m);
        await PagoAsync(TipoFluxoLancamento.Saida, 40m, MesAtual);

        //Act
        var resumo = await ObterAsync();

        //Assert
        Assert.Equal(new[] { 100m, 0m, 0m, 100m, 0m, 0m }, resumo.ReceitasDespesas.Select(c => c.Entradas));
        Assert.Equal(new[] { 0m, 0m, 0m, 18.9m, 0m, 40m }, resumo.ReceitasDespesas.Select(c => c.Saidas));
    }

    [Fact(DisplayName = "Resumo ignora pendentes, atrasados, excluídos, \"Pago\" legados sem data ou valor e pagamentos fora das seis competências")]
    public async Task TesourariaResumo_ObterResumo_IgnoraLancamentosSemPagamentoRegistradoOuForaDaSerieAsync()
    {
        //Arrange
        await LancamentoAsync(TipoFluxoLancamento.Entrada, 300m);
        await LancamentoAsync(TipoFluxoLancamento.Saida, 200m, StatusLancamento.Atrasado);
        await LancamentoAsync(TipoFluxoLancamento.Entrada, 900m, StatusLancamento.Pago);
        await LancamentoAsync(TipoFluxoLancamento.Entrada, 800m, StatusLancamento.Pago, dataPagamento: MesAtual);
        await LancamentoAsync(TipoFluxoLancamento.Entrada, 700m, StatusLancamento.Pago, valorPago: 700m);
        await LancamentoAsync(TipoFluxoLancamento.Entrada, 80m, StatusLancamento.Pago, MesAtual, 80m, ativo: false);
        await PagoAsync(TipoFluxoLancamento.Entrada, 500m, MesAtual.AddMonths(-5).AddDays(-1));
        await PagoAsync(TipoFluxoLancamento.Saida, 600m, MesAtual.AddMonths(1));
        await PagoAsync(TipoFluxoLancamento.Entrada, 5m, MesAtual);

        //Act
        var resumo = await ObterAsync();

        //Assert
        Assert.Equal(new[] { 0m, 0m, 0m, 0m, 0m, 5m }, resumo.ReceitasDespesas.Select(c => c.Entradas));
        Assert.All(resumo.ReceitasDespesas, c => Assert.Equal(0m, c.Saidas));
    }

    [Fact(DisplayName = "Lançamento excluído pela API sai do resumo da Tesouraria")]
    public async Task TesourariaResumo_ObterResumo_LancamentoExcluidoPelaApiNaoEntraAsync()
    {
        //Arrange
        var excluido = await PagoAsync(TipoFluxoLancamento.Saida, 30m, MesAtual);
        var delete = new HttpRequestMessage(HttpMethod.Delete, $"/api/Lancamentos/{excluido}") { Content = JsonContent.Create(new { motivo = "lançado em duplicidade" }) };
        Assert.Equal(HttpStatusCode.NoContent, (await _client.SendAsync(delete)).StatusCode);

        //Act
        var resumo = await ObterAsync();

        //Assert
        Assert.All(resumo.ReceitasDespesas, c => Assert.Equal(0m, c.Saidas));
    }

    [Fact(DisplayName = "Mês atual do resumo coincide com entradas e saídas do Dashboard sem parâmetros")]
    public async Task TesourariaResumo_ObterResumo_MesAtualCoincideComODashboardAsync()
    {
        //Arrange
        await PagoAsync(TipoFluxoLancamento.Entrada, 45m, MesAtual, valor: 50m);
        await PagoAsync(TipoFluxoLancamento.Entrada, 0.1m, Hoje);
        await PagoAsync(TipoFluxoLancamento.Saida, 18.9m, MesAtual.AddMonths(1).AddDays(-1));
        await PagoAsync(TipoFluxoLancamento.Entrada, 1000m, MesAtual.AddDays(-1));
        await LancamentoAsync(TipoFluxoLancamento.Entrada, 900m, StatusLancamento.Pago);

        //Act
        var mesAtual = (await ObterAsync()).ReceitasDespesas[^1];
        var dashboard = await _client.GetFromJsonAsync<DashboardResponse>("/api/Dashboard", Json);

        //Assert
        Assert.Equal((MesAtual.Year, MesAtual.Month), (mesAtual.Ano, mesAtual.Mes));
        Assert.Equal((45.1m, 18.9m), (mesAtual.Entradas, mesAtual.Saidas));
        Assert.Equal((dashboard!.Financeiro!.Entradas, dashboard.Financeiro.Saidas), (mesAtual.Entradas, mesAtual.Saidas));
    }

    [Fact(DisplayName = "Na virada do ano a série atravessa dezembro e janeiro, mantendo a ordem cronológica e os anos corretos")]
    public async Task TesourariaResumo_ObterResumo_ViradaDoAnoMantemOrdemCronologicaAsync()
    {
        //Arrange
        await PagoAsync(TipoFluxoLancamento.Entrada, 500m, new DateOnly(2026, 8, 31));
        await PagoAsync(TipoFluxoLancamento.Entrada, 100m, new DateOnly(2026, 9, 1));
        await PagoAsync(TipoFluxoLancamento.Entrada, 250m, new DateOnly(2026, 12, 31));
        await PagoAsync(TipoFluxoLancamento.Saida, 40m, new DateOnly(2027, 1, 1));
        await PagoAsync(TipoFluxoLancamento.Saida, 7.5m, new DateOnly(2027, 2, 28));

        //Act
        var resumo = await ObterNoInstanteAsync(new DateTimeOffset(2027, 2, 10, 12, 0, 0, TimeSpan.Zero));

        //Assert
        Assert.Equal(new TesourariaCompetenciaDto[]
        {
            new(2026, 9, 100m, 0m), new(2026, 10, 0m, 0m), new(2026, 11, 0m, 0m),
            new(2026, 12, 250m, 0m), new(2027, 1, 0m, 40m), new(2027, 2, 0m, 7.5m),
        }, resumo.ReceitasDespesas);
    }

    [Fact(DisplayName = "O mês atual da série segue o fuso do clube, não o UTC")]
    public async Task TesourariaResumo_ObterResumo_MesAtualSegueOFusoDoClubeAsync()
    {
        //Arrange
        // 02:30 UTC de 01/01/2027 ainda é 23:30 de 31/12/2026 em São Paulo.
        var aindaDezembroNoClube = new DateTimeOffset(2027, 1, 1, 2, 30, 0, TimeSpan.Zero);
        var janeiroNoClube = new DateTimeOffset(2027, 1, 1, 3, 0, 0, TimeSpan.Zero);

        //Act
        var emDezembro = await ObterNoInstanteAsync(aindaDezembroNoClube);
        var emJaneiro = await ObterNoInstanteAsync(janeiroNoClube);

        //Assert
        Assert.Equal(((2026, 7), (2026, 12)), ((emDezembro.ReceitasDespesas[0].Ano, emDezembro.ReceitasDespesas[0].Mes),
            (emDezembro.ReceitasDespesas[^1].Ano, emDezembro.ReceitasDespesas[^1].Mes)));
        Assert.Equal(((2026, 8), (2027, 1)), ((emJaneiro.ReceitasDespesas[0].Ano, emJaneiro.ReceitasDespesas[0].Mes),
            (emJaneiro.ReceitasDespesas[^1].Ano, emJaneiro.ReceitasDespesas[^1].Mes)));
    }

    [Fact(DisplayName = "receitaMes soma o valorPago das entradas pagas no mês atual, não o valor previsto, e coincide com as entradas do Dashboard")]
    public async Task TesourariaResumo_ReceitaMes_SomaValorPagoDasEntradasDoMesAtualAsync()
    {
        //Arrange
        await PagoAsync(TipoFluxoLancamento.Entrada, 45m, MesAtual, valor: 50m);
        await PagoAsync(TipoFluxoLancamento.Entrada, 0.1m, Hoje);
        await PagoAsync(TipoFluxoLancamento.Entrada, 54.9m, MesAtual.AddMonths(1).AddDays(-1));
        await PagoAsync(TipoFluxoLancamento.Saida, 500m, MesAtual);

        //Act
        var resumo = await ObterAsync();
        var dashboard = await _client.GetFromJsonAsync<DashboardResponse>("/api/Dashboard", Json);

        //Assert
        Assert.Equal(100m, resumo.ReceitaMes);
        Assert.Equal(resumo.ReceitasDespesas[^1].Entradas, resumo.ReceitaMes);
        Assert.Equal(dashboard!.Financeiro!.Entradas, resumo.ReceitaMes);
    }

    [Fact(DisplayName = "receitaMes ignora saídas, outros meses, excluídos, pendências e \"Pago\" legados sem data ou valor")]
    public async Task TesourariaResumo_ReceitaMes_IgnoraLancamentosForaDaRegraAsync()
    {
        //Arrange
        await PagoAsync(TipoFluxoLancamento.Saida, 70m, MesAtual);
        await PagoAsync(TipoFluxoLancamento.Entrada, 60m, MesAtual.AddDays(-1));
        await PagoAsync(TipoFluxoLancamento.Entrada, 55m, MesAtual.AddMonths(1));
        await LancamentoAsync(TipoFluxoLancamento.Entrada, 50m, StatusLancamento.Pago, MesAtual, 50m, ativo: false);
        await LancamentoAsync(TipoFluxoLancamento.Entrada, 40m);
        await LancamentoAsync(TipoFluxoLancamento.Entrada, 30m, StatusLancamento.Atrasado);
        await LancamentoAsync(TipoFluxoLancamento.Entrada, 20m, StatusLancamento.Pago);
        await LancamentoAsync(TipoFluxoLancamento.Entrada, 15m, StatusLancamento.Pago, dataPagamento: MesAtual);
        await LancamentoAsync(TipoFluxoLancamento.Entrada, 10m, StatusLancamento.Pago, valorPago: 10m);

        //Act
        var resumo = await ObterAsync();

        //Assert
        Assert.Equal(0m, resumo.ReceitaMes);
    }

    [Fact(DisplayName = "Na virada do mês, receitaMes passa a contar só o mês novo, segundo o fuso do clube")]
    public async Task TesourariaResumo_ReceitaMes_ViradaDoMesSegueOFusoDoClubeAsync()
    {
        //Arrange
        await PagoAsync(TipoFluxoLancamento.Entrada, 12.5m, new DateOnly(2026, 12, 1));
        await PagoAsync(TipoFluxoLancamento.Entrada, 7.5m, new DateOnly(2026, 12, 31));
        await PagoAsync(TipoFluxoLancamento.Entrada, 3m, new DateOnly(2027, 1, 1));
        var aindaDezembroNoClube = new DateTimeOffset(2027, 1, 1, 2, 30, 0, TimeSpan.Zero);
        var janeiroNoClube = new DateTimeOffset(2027, 1, 1, 3, 0, 0, TimeSpan.Zero);

        //Act
        var emDezembro = await ObterNoInstanteAsync(aindaDezembroNoClube);
        var emJaneiro = await ObterNoInstanteAsync(janeiroNoClube);

        //Assert
        Assert.Equal(20m, emDezembro.ReceitaMes);
        Assert.Equal(3m, emJaneiro.ReceitaMes);
    }

    [Fact(DisplayName = "despesasMes soma o valorPago das saídas pagas no mês atual, não o valor previsto, e coincide com as saídas do Dashboard")]
    public async Task TesourariaResumo_DespesasMes_SomaValorPagoDasSaidasDoMesAtualAsync()
    {
        //Arrange
        await PagoAsync(TipoFluxoLancamento.Saida, 18.9m, MesAtual, valor: 20m);
        await PagoAsync(TipoFluxoLancamento.Saida, 0.1m, Hoje);
        await PagoAsync(TipoFluxoLancamento.Saida, 31m, MesAtual.AddMonths(1).AddDays(-1));
        await PagoAsync(TipoFluxoLancamento.Entrada, 500m, MesAtual);

        //Act
        var resumo = await ObterAsync();
        var dashboard = await _client.GetFromJsonAsync<DashboardResponse>("/api/Dashboard", Json);

        //Assert
        Assert.Equal(50m, resumo.DespesasMes);
        Assert.Equal(resumo.ReceitasDespesas[^1].Saidas, resumo.DespesasMes);
        Assert.Equal(dashboard!.Financeiro!.Saidas, resumo.DespesasMes);
    }

    [Fact(DisplayName = "despesasMes ignora entradas, outros meses, excluídos, despesas em aberto e \"Pago\" legados sem data ou valor")]
    public async Task TesourariaResumo_DespesasMes_IgnoraLancamentosForaDaRegraAsync()
    {
        //Arrange
        await PagoAsync(TipoFluxoLancamento.Entrada, 70m, MesAtual);
        await PagoAsync(TipoFluxoLancamento.Saida, 60m, MesAtual.AddDays(-1));
        await PagoAsync(TipoFluxoLancamento.Saida, 55m, MesAtual.AddMonths(1));
        await LancamentoAsync(TipoFluxoLancamento.Saida, 50m, StatusLancamento.Pago, MesAtual, 50m, ativo: false);
        await LancamentoAsync(TipoFluxoLancamento.Saida, 40m);
        await LancamentoAsync(TipoFluxoLancamento.Saida, 30m, StatusLancamento.Atrasado);
        await LancamentoAsync(TipoFluxoLancamento.Saida, 20m, StatusLancamento.Pago);
        await LancamentoAsync(TipoFluxoLancamento.Saida, 15m, StatusLancamento.Pago, dataPagamento: MesAtual);
        await LancamentoAsync(TipoFluxoLancamento.Saida, 10m, StatusLancamento.Pago, valorPago: 10m);

        //Act
        var resumo = await ObterAsync();

        //Assert
        Assert.Equal(0m, resumo.DespesasMes);
    }

    [Fact(DisplayName = "Na virada do mês, despesasMes passa a contar só o mês novo, segundo o fuso do clube")]
    public async Task TesourariaResumo_DespesasMes_ViradaDoMesSegueOFusoDoClubeAsync()
    {
        //Arrange
        await PagoAsync(TipoFluxoLancamento.Saida, 12.5m, new DateOnly(2026, 12, 1));
        await PagoAsync(TipoFluxoLancamento.Saida, 7.5m, new DateOnly(2026, 12, 31));
        await PagoAsync(TipoFluxoLancamento.Saida, 3m, new DateOnly(2027, 1, 1));
        // 02:30 UTC de 01/01/2027 ainda é 23:30 de 31/12/2026 em São Paulo.
        var aindaDezembroNoClube = new DateTimeOffset(2027, 1, 1, 2, 30, 0, TimeSpan.Zero);
        var janeiroNoClube = new DateTimeOffset(2027, 1, 1, 3, 0, 0, TimeSpan.Zero);

        //Act
        var emDezembro = await ObterNoInstanteAsync(aindaDezembroNoClube);
        var emJaneiro = await ObterNoInstanteAsync(janeiroNoClube);

        //Assert
        Assert.Equal(20m, emDezembro.DespesasMes);
        Assert.Equal(3m, emJaneiro.DespesasMes);
    }

    [Fact(DisplayName = "saldoEmCaixa acumula o valorPago das entradas menos o das saídas de todo o histórico, inclusive fora das seis competências")]
    public async Task TesourariaResumo_SaldoEmCaixa_AcumulaEntradasMenosSaidasDeTodoOHistoricoAsync()
    {
        //Arrange
        await PagoAsync(TipoFluxoLancamento.Entrada, 1000m, MesAtual.AddYears(-2));
        await PagoAsync(TipoFluxoLancamento.Entrada, 45m, MesAtual.AddMonths(-7), valor: 50m);
        await PagoAsync(TipoFluxoLancamento.Saida, 300m, MesAtual.AddMonths(-3));
        await PagoAsync(TipoFluxoLancamento.Entrada, 0.1m, Hoje);
        await PagoAsync(TipoFluxoLancamento.Saida, 18.9m, MesAtual, valor: 20m);

        //Act
        var resumo = await ObterAsync();

        //Assert
        Assert.Equal(726.2m, resumo.SaldoEmCaixa);
    }

    [Fact(DisplayName = "saldoEmCaixa fica negativo quando as saídas pagas superam as entradas recebidas")]
    public async Task TesourariaResumo_SaldoEmCaixa_SaidasMaioresQueEntradasDaoSaldoNegativoAsync()
    {
        //Arrange
        await PagoAsync(TipoFluxoLancamento.Entrada, 80m, MesAtual.AddMonths(-1));
        await PagoAsync(TipoFluxoLancamento.Saida, 120.5m, MesAtual);

        //Act
        var resumo = await ObterAsync();

        //Assert
        Assert.Equal(-40.5m, resumo.SaldoEmCaixa);
    }

    [Fact(DisplayName = "saldoEmCaixa ignora pendentes, atrasados, excluídos e \"Pago\" legados sem data ou valor")]
    public async Task TesourariaResumo_SaldoEmCaixa_IgnoraLancamentosSemPagamentoRegistradoAsync()
    {
        //Arrange
        await PagoAsync(TipoFluxoLancamento.Entrada, 10m, MesAtual.AddYears(-1));
        await LancamentoAsync(TipoFluxoLancamento.Entrada, 300m);
        await LancamentoAsync(TipoFluxoLancamento.Saida, 200m, StatusLancamento.Atrasado);
        await LancamentoAsync(TipoFluxoLancamento.Entrada, 90m, StatusLancamento.Pago, MesAtual, 90m, ativo: false);
        await LancamentoAsync(TipoFluxoLancamento.Saida, 70m, StatusLancamento.Pago, MesAtual.AddYears(-1), 70m, ativo: false);
        await LancamentoAsync(TipoFluxoLancamento.Entrada, 60m, StatusLancamento.Pago);
        await LancamentoAsync(TipoFluxoLancamento.Saida, 50m, StatusLancamento.Pago, dataPagamento: MesAtual);
        await LancamentoAsync(TipoFluxoLancamento.Entrada, 40m, StatusLancamento.Pago, valorPago: 40m);

        //Act
        var resumo = await ObterAsync();

        //Assert
        Assert.Equal(10m, resumo.SaldoEmCaixa);
    }

    [Fact(DisplayName = "saldoEmCaixa conta só pagamentos até hoje no fuso do clube")]
    public async Task TesourariaResumo_SaldoEmCaixa_ContaAteHojeNoFusoDoClubeAsync()
    {
        //Arrange
        await PagoAsync(TipoFluxoLancamento.Entrada, 100m, new DateOnly(2026, 6, 15));
        await PagoAsync(TipoFluxoLancamento.Saida, 7.5m, new DateOnly(2026, 12, 31));
        await PagoAsync(TipoFluxoLancamento.Entrada, 3m, new DateOnly(2027, 1, 1));
        var aindaDezembroNoClube = new DateTimeOffset(2027, 1, 1, 2, 30, 0, TimeSpan.Zero);
        var janeiroNoClube = new DateTimeOffset(2027, 1, 1, 3, 0, 0, TimeSpan.Zero);

        //Act
        var emDezembro = await ObterNoInstanteAsync(aindaDezembroNoClube);
        var emJaneiro = await ObterNoInstanteAsync(janeiroNoClube);

        //Assert
        Assert.Equal(92.5m, emDezembro.SaldoEmCaixa);
        Assert.Equal(95.5m, emJaneiro.SaldoEmCaixa);
    }

    [Fact(DisplayName = "Lançamento pago excluído pela API sai do saldoEmCaixa")]
    public async Task TesourariaResumo_SaldoEmCaixa_LancamentoExcluidoPelaApiNaoEntraAsync()
    {
        //Arrange
        await PagoAsync(TipoFluxoLancamento.Entrada, 200m, MesAtual.AddMonths(-8));
        var excluido = await PagoAsync(TipoFluxoLancamento.Saida, 150m, MesAtual.AddMonths(-8));
        var delete = new HttpRequestMessage(HttpMethod.Delete, $"/api/Lancamentos/{excluido}") { Content = JsonContent.Create(new { motivo = "lançado em duplicidade" }) };
        Assert.Equal(HttpStatusCode.NoContent, (await _client.SendAsync(delete)).StatusCode);

        //Act
        var resumo = await ObterAsync();

        //Assert
        Assert.Equal(200m, resumo.SaldoEmCaixa);
    }

    [Fact(DisplayName = "mensalidadesPendentes conta pendentes e atrasadas de qualquer vencimento, e duas do mesmo membro contam duas")]
    public async Task TesourariaResumo_MensalidadesPendentes_ContaPendentesEAtrasadasPorLancamentoAsync()
    {
        //Arrange
        var outroMembro = (await TestHelpers.AddUsuarioAsync(_factory, "Outro membro", "DS")).Id;
        await MensalidadeAsync(StatusLancamento.Atrasado, MesAtual.AddYears(-1));
        await MensalidadeAsync(StatusLancamento.Atrasado, MesAtual.AddMonths(-2));
        await MensalidadeAsync(StatusLancamento.Pendente, MesAtual);
        await MensalidadeAsync(StatusLancamento.Pendente, MesAtual.AddMonths(1));
        await MensalidadeAsync(StatusLancamento.Pendente, MesAtual, outroMembro);

        //Act
        var resumo = await ObterAsync();

        //Assert
        Assert.Equal(5, resumo.MensalidadesPendentes);
    }

    [Fact(DisplayName = "mensalidadesPendentes ignora pagas (inclusive parcial e legado), excluídas, saídas e outras finalidades")]
    public async Task TesourariaResumo_MensalidadesPendentes_IgnoraLancamentosForaDaRegraAsync()
    {
        //Arrange
        const string mensalidade = LancamentoFinalidades.Mensalidade;
        await MensalidadeAsync(StatusLancamento.Pendente, MesAtual);
        await LancamentoAsync(TipoFluxoLancamento.Entrada, 25m, StatusLancamento.Pago, MesAtual, 25m, finalidade: mensalidade);
        await LancamentoAsync(TipoFluxoLancamento.Entrada, 25m, StatusLancamento.Pago, MesAtual, 10m, finalidade: mensalidade);
        await LancamentoAsync(TipoFluxoLancamento.Entrada, 25m, StatusLancamento.Pago, finalidade: mensalidade);
        await LancamentoAsync(TipoFluxoLancamento.Entrada, 25m, StatusLancamento.Pendente, ativo: false, finalidade: mensalidade);
        await LancamentoAsync(TipoFluxoLancamento.Entrada, 25m, StatusLancamento.Atrasado, ativo: false, finalidade: mensalidade);
        await LancamentoAsync(TipoFluxoLancamento.Saida, 25m, StatusLancamento.Pendente, finalidade: mensalidade);
        await LancamentoAsync(TipoFluxoLancamento.Entrada, 25m, StatusLancamento.Pendente, finalidade: LancamentoFinalidades.Campori);
        await LancamentoAsync(TipoFluxoLancamento.Entrada, 25m, StatusLancamento.Atrasado);

        //Act
        var resumo = await ObterAsync();

        //Assert
        Assert.Equal(1, resumo.MensalidadesPendentes);
    }

    [Fact(DisplayName = "Mensalidade continua contada ao virar Atrasado e sai da contagem ao ser paga ou excluída pela API")]
    public async Task TesourariaResumo_MensalidadesPendentes_AtrasoMantemEPagamentoOuExclusaoTiramAsync()
    {
        //Arrange
        var paga = await MensalidadeAsync(StatusLancamento.Pendente, MesAtual);
        var excluida = await MensalidadeAsync(StatusLancamento.Pendente, MesAtual);
        var inicial = (await ObterAsync()).MensalidadesPendentes;

        //Act
        await TestHelpers.WithDbAsync(_factory, async db =>
        {
            var lancamento = await db.Lancamentos.FindAsync(paga);
            lancamento!.Status = StatusLancamento.Atrasado;
            return await db.SaveChangesAsync();
        });
        var aposAtraso = (await ObterAsync()).MensalidadesPendentes;
        Assert.Equal(HttpStatusCode.OK, (await TestHelpers.RegistrarPagamentoAsync(_client, paga, 25m, Hoje)).StatusCode);
        var aposPagamento = (await ObterAsync()).MensalidadesPendentes;
        var delete = new HttpRequestMessage(HttpMethod.Delete, $"/api/Lancamentos/{excluida}") { Content = JsonContent.Create(new { motivo = "cobrada em duplicidade" }) };
        Assert.Equal(HttpStatusCode.NoContent, (await _client.SendAsync(delete)).StatusCode);
        var aposExclusao = (await ObterAsync()).MensalidadesPendentes;

        //Assert
        Assert.Equal((2, 2, 1, 0), (inicial, aposAtraso, aposPagamento, aposExclusao));
    }

    [Fact(DisplayName = "Resumo exige financeiro.tesouraria.consultar: sem token 401, Secretário e cargos sem financeiro 403, ADM, DIR, DIRA e TES 200")]
    public async Task TesourariaResumo_ObterResumo_SoParaQuemTemGestaoFinanceiraAsync()
    {
        //Arrange
        await PagoAsync(TipoFluxoLancamento.Entrada, 80m, MesAtual);
        await PagoAsync(TipoFluxoLancamento.Saida, 25m, MesAtual);
        await MensalidadeAsync(StatusLancamento.Atrasado, MesAtual.AddMonths(-1));
        using var anonimo = _factory.CreateClient();
        var negados = new Dictionary<string, HttpResponseMessage>();
        var permitidos = new Dictionary<string, HttpStatusCode>();
        var kpisPorRole = new Dictionary<string, (decimal SaldoEmCaixa, decimal ReceitaMes, decimal DespesasMes, int MensalidadesPendentes)?>();

        //Act
        var semToken = await anonimo.GetAsync("/api/Tesouraria/Resumo");
        foreach (var role in new[] { "SEC", "DS", "CONS", "TESU", "SECU", "CAP", "ALM" })
        {
            var (cliente, _) = await TestHelpers.CreateAuthenticatedClientForRoleAsync(_factory, role);
            negados[role] = await cliente.GetAsync("/api/Tesouraria/Resumo");
        }

        foreach (var role in new[] { "ADM", "DIR", "DIRA", "TES" })
        {
            var (cliente, _) = await TestHelpers.CreateAuthenticatedClientForRoleAsync(_factory, role);
            var resposta = await cliente.GetAsync("/api/Tesouraria/Resumo");
            permitidos[role] = resposta.StatusCode;
            var resumo = resposta.IsSuccessStatusCode
                ? await resposta.Content.ReadFromJsonAsync<TesourariaResumoResponse>(Json)
                : null;
            kpisPorRole[role] = resumo is null ? null : (resumo.SaldoEmCaixa, resumo.ReceitaMes, resumo.DespesasMes, resumo.MensalidadesPendentes);
        }

        //Assert
        Assert.Equal(HttpStatusCode.Unauthorized, semToken.StatusCode);
        foreach (var (role, resposta) in negados)
        {
            Assert.True(resposta.StatusCode == HttpStatusCode.Forbidden, $"{role}: {(int)resposta.StatusCode}");
            var corpo = await resposta.Content.ReadAsStringAsync();
            Assert.DoesNotContain("receitasDespesas", corpo);
            Assert.DoesNotContain("saldoEmCaixa", corpo);
            Assert.DoesNotContain("mensalidadesPendentes", corpo);
            Assert.DoesNotContain("receitaMes", corpo);
            Assert.DoesNotContain("despesasMes", corpo);
        }

        Assert.All(permitidos, p => Assert.Equal(HttpStatusCode.OK, p.Value));
        Assert.All(kpisPorRole, k => Assert.Equal((55m, 80m, 25m, 1), k.Value));
    }

    private Task SaldoAberturaAsync(decimal valor, DateOnly dataReferencia) =>
        TestHelpers.WithDbAsync(_factory, async db =>
        {
            var admin = await Microsoft.EntityFrameworkCore.EntityFrameworkQueryableExtensions.FirstAsync(db.Usuarios);
            db.SaldosAberturaCaixa.Add(new SaldoAberturaCaixa
            {
                Id = Guid.NewGuid(), Valor = valor, DataReferencia = dataReferencia, RegistradoPorUsuarioId = admin.Id, RegistradoEmUtc = DateTime.UtcNow,
                AtualizadoPorUsuarioId = admin.Id, AtualizadoEmUtc = DateTime.UtcNow, Versao = [0, 0, 0, 0, 0, 0, 7, 209],
            });
            return await db.SaveChangesAsync();
        });

    [Fact(DisplayName = "Issue #239: com saldo de abertura, o caixa parte dele e soma só os pagamentos a partir da data de referência")]
    public async Task SaldoAbertura_SaldoEmCaixa_ParteDoSaldoESomaPagamentosDesdeAReferencia_SemMudarOsDemaisKpisAsync()
    {
        var referencia = MesAtual.AddMonths(-2);
        await PagoAsync(TipoFluxoLancamento.Entrada, 1000m, referencia.AddDays(-1));
        await PagoAsync(TipoFluxoLancamento.Entrada, 200m, referencia);
        await PagoAsync(TipoFluxoLancamento.Saida, 50m, MesAtual);
        var antes = await ObterAsync();
        Assert.Equal(1150m, antes.SaldoEmCaixa);

        await SaldoAberturaAsync(-300.25m, referencia);
        var depois = await ObterAsync();

        Assert.Equal(-300.25m + 200m - 50m, depois.SaldoEmCaixa);
        Assert.Equal((antes.ReceitaMes, antes.DespesasMes, antes.MensalidadesPendentes), (depois.ReceitaMes, depois.DespesasMes, depois.MensalidadesPendentes));
        Assert.Equal(antes.ReceitasDespesas, depois.ReceitasDespesas);
    }

    [Fact(DisplayName = "Issue #239: consulta do saldo de abertura devolve 404 sem registro e o saldo com versao depois")]
    public async Task SaldoAbertura_Consulta_404SemRegistro_DepoisValorDataEVersaoAsync()
    {
        Assert.Equal(HttpStatusCode.NotFound, (await _client.GetAsync("/api/Tesouraria/SaldoAbertura")).StatusCode);
        Assert.Empty((await _client.GetFromJsonAsync<List<SaldoAberturaHistoricoDto>>("/api/Tesouraria/SaldoAbertura/Historico", Json))!);

        await SaldoAberturaAsync(1234.56m, MesAtual);
        var dto = (await _client.GetFromJsonAsync<SaldoAberturaDto>("/api/Tesouraria/SaldoAbertura", Json))!;

        Assert.Equal((1234.56m, MesAtual, "AAAAAAAAB9E="), (dto.Valor, dto.DataReferencia, dto.Versao));
        Assert.Equal(DateTimeKind.Utc, dto.Registro.EmUtc.Kind);
        Assert.False(string.IsNullOrEmpty(dto.UltimaAlteracao.Por.Nome));
    }

    [Fact(DisplayName = "Issue #239: registro do saldo de abertura valida o corpo e a data antes de gravar")]
    public async Task SaldoAbertura_Definicao_ValidaCorpoEDataFuturaAsync()
    {
        Assert.Equal(HttpStatusCode.BadRequest, (await _client.PutAsJsonAsync("/api/Tesouraria/SaldoAbertura", new { })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest,
            (await _client.PutAsJsonAsync("/api/Tesouraria/SaldoAbertura", new { valor = 10.123m, dataReferencia = MesAtual })).StatusCode);
        var futura = await _client.PutAsJsonAsync("/api/Tesouraria/SaldoAbertura", new { valor = 10m, dataReferencia = Hoje.AddDays(2) });
        Assert.Equal(HttpStatusCode.BadRequest, futura.StatusCode);
        Assert.Contains("dataReferencia", await futura.Content.ReadAsStringAsync());
    }

    [Theory]
    [InlineData(false, null, null, null)]
    [InlineData(false, "AAAAAAAAB9E=", null, "Saldo de abertura não registrado.")]
    [InlineData(true, null, "corrige", "Saldo de abertura já registrado.")]
    [InlineData(true, "AAAAAAAAB9E=", null, "justificativa")]
    [InlineData(true, "AAAAAAAAB9E=", "Recontagem do caixa", null)]
    public void SaldoAbertura_RegraDeRegistroECorrecao(bool existe, string? versao, string? justificativa, string? erro)
    {
        if (erro is null)
        {
            Assert.Equal(existe ? SaldoAberturaService.AcaoCorrecao : SaldoAberturaService.AcaoRegistro,
                RegrasSaldoAbertura.Acao(existe, versao, justificativa));
            return;
        }

        var ex = Assert.ThrowsAny<Infrastructure.ApiProblemException>(() => RegrasSaldoAbertura.Acao(existe, versao, justificativa));
        Assert.Contains(erro, ex.Title + " " + string.Join(" ", ex.Errors?.Keys ?? []));
    }

    [Theory]
    [InlineData("-9999999999999999.99", true)]
    [InlineData("0", true)]
    [InlineData("123.45", true)]
    [InlineData("1.005", false)]
    [InlineData("10000000000000000", false)]
    public void SaldoAbertura_ValorAceitaNegativoEAteDuasCasas(string valor, bool valido)
    {
        var numero = decimal.Parse(valor, System.Globalization.CultureInfo.InvariantCulture);
        Assert.Equal(valido, RegrasSaldoAbertura.ValorValido(numero));
        var erros = new Validation.Tesouraria.DefinirSaldoAberturaRequestValidator()
            .Validate(new DefinirSaldoAberturaRequest { Valor = numero, DataReferencia = MesAtual, Versao = "x", Justificativa = new string('j', 256) })
            .Errors.Select(e => e.PropertyName).ToList();
        Assert.Equal(!valido, erros.Contains("Valor"));
        Assert.Contains("Versao", erros);
        Assert.Contains("Justificativa", erros);
    }
}
