using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Almirante.Api.Data.Migrations;
using Almirante.Api.Dtos;
using Almirante.Api.Entities;
using Microsoft.EntityFrameworkCore;

namespace Almirante.Api.Tests;

// Issues #252, #253 e #254 sem SQL Server: recebimentos sucessivos de cobrança avulsa, despesa de fornecedor com baixa idempotente e caixa
// apurado por movimentação. Fábrica própria por teste: os totais da Tesouraria são globais.
public sealed class RecebimentosDespesasTests : IAsyncLifetime
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private readonly AlmiranteApiFactory _factory = new();
    private HttpClient _client = null!;
    private Guid _membroId;

    private static DateOnly Hoje => DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(DateTimeOffset.UtcNow,
        TimeZoneInfo.FindSystemTimeZoneById("America/Sao_Paulo")).DateTime);

    private static DateOnly MesAtual => new(Hoje.Year, Hoje.Month, 1);

    private static DateOnly MesPassado => MesAtual.AddMonths(-1).AddDays(9);

    public async Task InitializeAsync()
    {
        (_client, _) = await TestHelpers.CreateAuthenticatedClientForRoleAsync(_factory, "TES");
        _membroId = (await TestHelpers.AddUsuarioAsync(_factory, $"Membro recebimentos {Guid.NewGuid():N}", "DS")).Id;
        await TestHelpers.WithDbAsync(_factory, async db =>
        {
            foreach (var lancamento in db.Lancamentos)
            {
                lancamento.Ativo = false;
            }

            return await db.SaveChangesAsync();
        });
    }

    public Task DisposeAsync()
    {
        _client.Dispose();
        _factory.Dispose();
        return Task.CompletedTask;
    }

    private async Task<LancamentoDto> CobrancaAsync(decimal valor, string tipoFluxo = "Entrada")
    {
        var criado = await _client.PostAsJsonAsync("/api/Lancamentos/Registrar", new
        {
            membroId = _membroId, finalidade = "Mensalidade", descricao = "Parcelas", categoria = "Clube", tipoFluxo, valor,
            vencimento = Hoje.AddDays(20).ToString("yyyy-MM-dd"), aplicarATodosOsMembros = false,
        });
        Assert.Equal(HttpStatusCode.Created, criado.StatusCode);
        return (await criado.Content.ReadFromJsonAsync<LancamentoDto>(Json))!;
    }

    private async Task<HttpResponseMessage> ReceberAsync(Guid lancamentoId, decimal valor, DateOnly data, string? chave = null, object? itens = null)
    {
        using var mensagem = new HttpRequestMessage(HttpMethod.Post, $"/api/Lancamentos/{lancamentoId}/Recebimentos")
        {
            Content = JsonContent.Create(new { data = data.ToString("yyyy-MM-dd"), valor, itens }),
        };
        mensagem.Headers.Add("Idempotency-Key", chave ?? Guid.NewGuid().ToString());
        return await _client.SendAsync(mensagem);
    }

    private async Task<TesourariaResumoResponse> ResumoAsync()
    {
        var resposta = await _client.GetAsync("/api/Tesouraria/Resumo");
        Assert.Equal(HttpStatusCode.OK, resposta.StatusCode);
        return (await resposta.Content.ReadFromJsonAsync<TesourariaResumoResponse>(Json))!;
    }

    private Task<List<MovimentacaoCaixa>> MovimentosAsync(Guid lancamentoId) =>
        TestHelpers.WithDbAsync(_factory, db => db.MovimentacoesCaixa.AsNoTracking().Where(m => m.LancamentoId == lancamentoId).ToListAsync());

    [Fact]
    public async Task Recebimentos_DoisPixEmMesesDiferentes_QuitamACobranca_ECadaUmEntraNaSuaCompetencia()
    {
        var cobranca = await CobrancaAsync(150m);

        var primeiro = await ReceberAsync(cobranca.Id, 50m, MesPassado);
        Assert.Equal(HttpStatusCode.Created, primeiro.StatusCode);
        var parcial = (await primeiro.Content.ReadFromJsonAsync<RegistrarRecebimentoResultado>(Json))!;
        Assert.Equal((50m, 100m, StatusLancamento.Pendente), (parcial.Situacao.Recebido, parcial.Situacao.Saldo, parcial.Situacao.Status));
        Assert.Equal(100m, (await ResumoAsync()).SaldoAReceber);

        var segundo = await ReceberAsync(cobranca.Id, 100m, Hoje);
        Assert.Equal(HttpStatusCode.Created, segundo.StatusCode);
        var quitado = (await segundo.Content.ReadFromJsonAsync<RegistrarRecebimentoResultado>(Json))!;
        Assert.Equal((150m, 0m, StatusLancamento.Pago, 2), (quitado.Situacao.Recebido, quitado.Situacao.Saldo, quitado.Situacao.Status,
            quitado.Situacao.Recebimentos.Count));

        var lancamento = (await _client.GetFromJsonAsync<LancamentoDto>($"/api/Lancamentos/{cobranca.Id}", Json))!;
        Assert.Equal((StatusLancamento.Pago, (DateOnly?)Hoje, (decimal?)150m, 150m, (decimal?)0m),
            (lancamento.Status, lancamento.DataPagamento, lancamento.ValorPago, lancamento.ValorRecebido, lancamento.ValorRestante));

        var resumo = await ResumoAsync();
        Assert.Equal(50m, resumo.ReceitasDespesas[^2].Entradas);
        Assert.Equal(100m, resumo.ReceitasDespesas[^1].Entradas);
        Assert.Equal((150m, 0m), (resumo.SaldoEmCaixa, resumo.SaldoAReceber));
    }

    [Fact]
    public async Task Recebimentos_ReenvioComAMesmaChave_NaoDuplicaOCaixa_EChaveComOutrosDadosEConflito()
    {
        var cobranca = await CobrancaAsync(80m);
        var chave = Guid.NewGuid().ToString();

        Assert.Equal(HttpStatusCode.Created, (await ReceberAsync(cobranca.Id, 30m, Hoje, chave)).StatusCode);
        var reenvio = await ReceberAsync(cobranca.Id, 30m, Hoje, chave);
        var conflito = await ReceberAsync(cobranca.Id, 31m, Hoje, chave);

        Assert.Equal(HttpStatusCode.OK, reenvio.StatusCode);
        Assert.False((await reenvio.Content.ReadFromJsonAsync<RegistrarRecebimentoResultado>(Json))!.Criado);
        Assert.Equal(HttpStatusCode.Conflict, conflito.StatusCode);
        Assert.Single(await MovimentosAsync(cobranca.Id));
        Assert.Equal(30m, (await ResumoAsync()).SaldoEmCaixa);
    }

    [Fact]
    public async Task Recebimentos_ValidaLimites_EnquantoExiste()
    {
        var cobranca = await CobrancaAsync(80m);

        Assert.Equal(HttpStatusCode.BadRequest, (await ReceberAsync(cobranca.Id, 81m, Hoje)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await ReceberAsync(cobranca.Id, 10m, Hoje.AddDays(1))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await ReceberAsync(cobranca.Id, 10.001m, Hoje)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest,
            (await ReceberAsync(cobranca.Id, 10m, Hoje, itens: new[] { new { itemId = Guid.NewGuid(), valor = 10m } })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await ReceberAsync(Guid.NewGuid(), 10m, Hoje)).StatusCode);

        using var semChave = new HttpRequestMessage(HttpMethod.Post, $"/api/Lancamentos/{cobranca.Id}/Recebimentos")
        {
            Content = JsonContent.Create(new { data = Hoje.ToString("yyyy-MM-dd"), valor = 10m }),
        };
        Assert.Equal(HttpStatusCode.BadRequest, (await _client.SendAsync(semChave)).StatusCode);

        Assert.Equal(HttpStatusCode.Created, (await ReceberAsync(cobranca.Id, 80m, Hoje)).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await ReceberAsync(cobranca.Id, 1m, Hoje)).StatusCode);
    }

    [Fact]
    public async Task Recebimentos_EmLancamentoComPagamentoUnico_OuDeSaida_Conflito()
    {
        var paga = await CobrancaAsync(40m);
        Assert.Equal(HttpStatusCode.OK, (await TestHelpers.RegistrarPagamentoAsync(_client, paga.Id, 40m, Hoje)).StatusCode);
        var saida = await CobrancaAsync(40m, "Saída");

        Assert.Equal(HttpStatusCode.Conflict, (await ReceberAsync(paga.Id, 1m, Hoje)).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await ReceberAsync(saida.Id, 1m, Hoje)).StatusCode);
    }

    [Fact]
    public async Task Recebimentos_Estorno_PreservaHistorico_ERecalculaSituacao()
    {
        var cobranca = await CobrancaAsync(60m);
        var recebido = (await (await ReceberAsync(cobranca.Id, 60m, Hoje)).Content.ReadFromJsonAsync<RegistrarRecebimentoResultado>(Json))!;
        Assert.Equal(StatusLancamento.Pago, recebido.Situacao.Status);

        var semMotivo = await _client.PostAsJsonAsync($"/api/Lancamentos/{cobranca.Id}/Recebimentos/{recebido.RecebimentoId}/Estorno", new { motivo = "" });
        var estorno = await _client.PostAsJsonAsync($"/api/Lancamentos/{cobranca.Id}/Recebimentos/{recebido.RecebimentoId}/Estorno",
            new { motivo = "Pix lançado em duplicidade" });
        var repetido = await _client.PostAsJsonAsync($"/api/Lancamentos/{cobranca.Id}/Recebimentos/{recebido.RecebimentoId}/Estorno",
            new { motivo = "de novo" });
        var inexistente = await _client.PostAsJsonAsync($"/api/Lancamentos/{cobranca.Id}/Recebimentos/{Guid.NewGuid()}/Estorno", new { motivo = "x" });

        Assert.Equal(HttpStatusCode.BadRequest, semMotivo.StatusCode);
        Assert.Equal(HttpStatusCode.OK, estorno.StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, repetido.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, inexistente.StatusCode);
        var historico = (await _client.GetFromJsonAsync<RecebimentosDto>($"/api/Lancamentos/{cobranca.Id}/Recebimentos", Json))!;
        var item = Assert.Single(historico.Recebimentos);
        Assert.Equal((false, "Pix lançado em duplicidade"), (item.Ativo, item.EstornoMotivo));
        Assert.Equal((StatusLancamento.Pendente, 0m, 60m), (historico.Status, historico.Recebido, historico.Saldo));
        Assert.Equal(0m, (await ResumoAsync()).SaldoEmCaixa);
        Assert.Equal(HttpStatusCode.NotFound, (await _client.GetAsync($"/api/Lancamentos/{Guid.NewGuid()}/Recebimentos")).StatusCode);
    }

    [Fact]
    public async Task Pagamento_GeraUmaMovimentacao_ECorrecaoSubstituiSemContarDuasVezes()
    {
        var cobranca = await CobrancaAsync(50m);

        Assert.Equal(HttpStatusCode.OK, (await TestHelpers.RegistrarPagamentoAsync(_client, cobranca.Id, 50m, MesPassado)).StatusCode);
        var correcao = await _client.PutAsJsonAsync($"/api/Lancamentos/{cobranca.Id}/Pagamento",
            new { dataPagamento = Hoje.ToString("yyyy-MM-dd"), valorPago = 45m });

        Assert.Equal(HttpStatusCode.OK, correcao.StatusCode);
        var movimentos = await MovimentosAsync(cobranca.Id);
        Assert.Equal(2, movimentos.Count);
        Assert.Equal((false, "Correção do pagamento"), (movimentos.Single(m => m.Data == MesPassado).Ativo,
            movimentos.Single(m => m.Data == MesPassado).DesativacaoMotivo));
        var resumo = await ResumoAsync();
        Assert.Equal((0m, 45m, 45m), (resumo.ReceitasDespesas[^2].Entradas, resumo.ReceitasDespesas[^1].Entradas, resumo.SaldoEmCaixa));
        var historico = (await _client.GetFromJsonAsync<RecebimentosDto>($"/api/Lancamentos/{cobranca.Id}/Recebimentos", Json))!;
        Assert.Equal((45m, 2), (historico.Recebido, historico.Recebimentos.Count));
    }

    [Fact]
    public async Task Caixa_PagamentoSemMovimentacao_ContaPeloLancamento_EPagoSemDadosFicaDeFora()
    {
        await TestHelpers.WithDbAsync(_factory, async db =>
        {
            db.Lancamentos.Add(new Lancamento
            {
                Id = Guid.NewGuid(), MembroId = _membroId, Finalidade = "Outros", Categoria = CategoriaLancamento.Clube, Valor = 70m, Vencimento = Hoje,
                TipoFluxo = TipoFluxoLancamento.Entrada, Status = StatusLancamento.Pago, DataPagamento = Hoje, ValorPago = 70m,
                PagamentoRegistradoPorUsuarioId = _membroId, PagamentoRegistradoEmUtc = DateTime.UtcNow,
            });
            db.Lancamentos.Add(new Lancamento
            {
                Id = Guid.NewGuid(), MembroId = _membroId, Finalidade = "Outros", Categoria = CategoriaLancamento.Clube, Valor = 999m, Vencimento = Hoje,
                TipoFluxo = TipoFluxoLancamento.Entrada, Status = StatusLancamento.Pago,
            });
            return await db.SaveChangesAsync();
        });

        var resumo = await ResumoAsync();
        var semDados = (await _client.GetFromJsonAsync<LancamentosResponse>("/api/Lancamentos?pageSize=100", Json))!.Items.Single(l => l.Valor == 999m);

        Assert.Equal((70m, 70m), (resumo.SaldoEmCaixa, resumo.ReceitaMes));
        Assert.True(semDados.PagamentoSemDados);
        Assert.Null(semDados.ValorRestante);
        Assert.Contains("NOT EXISTS", AddRateioRecebimentosDespesas.MigrarPagamentosConhecidos);
    }

    [Fact]
    public async Task Despesa_DeFornecedorJaPaga_GeraUmaSaida_EBaixaIdempotenteNaoRepete()
    {
        var paga = await _client.PostAsJsonAsync("/api/Lancamentos/Registrar", new
        {
            favorecido = "  Motorista   João ", finalidade = "Outros", descricao = "Ônibus", categoria = "Clube", tipoFluxo = "Saída", valor = 1000m,
            vencimento = MesPassado.ToString("yyyy-MM-dd"), aplicarATodosOsMembros = false,
            pagamento = new { dataPagamento = MesPassado.ToString("yyyy-MM-dd"), valorPago = 1000m },
        });
        Assert.Equal(HttpStatusCode.Created, paga.StatusCode);
        var despesa = (await paga.Content.ReadFromJsonAsync<LancamentoDto>(Json))!;
        Assert.Equal(("Motorista João", "Motorista João", StatusLancamento.Pago, 1000m, (Guid?)null),
            (despesa.Favorecido, despesa.MembroNome, despesa.Status, despesa.ValorRecebido, despesa.MembroId));

        var aberta = (await (await _client.PostAsJsonAsync("/api/Lancamentos/Registrar", new
        {
            favorecido = "Restaurante", finalidade = "Outros", categoria = "Clube", tipoFluxo = "Saída", valor = 300m,
            vencimento = Hoje.AddDays(3).ToString("yyyy-MM-dd"), aplicarATodosOsMembros = false,
        })).Content.ReadFromJsonAsync<LancamentoDto>(Json))!;
        Assert.Equal(300m, (await ResumoAsync()).SaldoAPagar);

        var chave = Guid.NewGuid().ToString();
        HttpRequestMessage Baixa(decimal valor)
        {
            var m = new HttpRequestMessage(HttpMethod.Post, $"/api/Lancamentos/{aberta.Id}/Pagamento")
            {
                Content = JsonContent.Create(new { dataPagamento = Hoje.ToString("yyyy-MM-dd"), valorPago = valor }),
            };
            m.Headers.Add("Idempotency-Key", chave);
            return m;
        }

        Assert.Equal(HttpStatusCode.OK, (await _client.SendAsync(Baixa(300m))).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await _client.SendAsync(Baixa(300m))).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await _client.SendAsync(Baixa(299m))).StatusCode);
        Assert.Single(await MovimentosAsync(aberta.Id));

        var resumo = await ResumoAsync();
        Assert.Equal((-1300m, 0m, 1000m, 300m), (resumo.SaldoEmCaixa, resumo.SaldoAPagar, resumo.ReceitasDespesas[^2].Saidas,
            resumo.ReceitasDespesas[^1].Saidas));
    }

    [Theory]
    [InlineData("Entrada", "Fornecedor", null)]
    [InlineData("Saída", null, null)]
    [InlineData("Saída", "Fornecedor", "membro")]
    public async Task Despesa_RegrasDeFavorecido(string tipoFluxo, string? favorecido, string? membro)
    {
        var resposta = await _client.PostAsJsonAsync("/api/Lancamentos/Registrar", new
        {
            membroId = membro is null ? (Guid?)null : _membroId, favorecido, finalidade = "Outros", categoria = "Clube", tipoFluxo, valor = 10m,
            vencimento = Hoje.AddDays(1).ToString("yyyy-MM-dd"), aplicarATodosOsMembros = false,
        });

        Assert.Equal(HttpStatusCode.BadRequest, resposta.StatusCode);
    }

    [Fact]
    public async Task Despesa_EventoInexistente_404_EItemSemEvento_400()
    {
        var semEvento = await _client.PostAsJsonAsync("/api/Lancamentos/Registrar", new
        {
            favorecido = "Fornecedor", eventoId = Guid.NewGuid(), finalidade = "Evento", categoria = "Evento", tipoFluxo = "Saída", valor = 10m,
            vencimento = Hoje.AddDays(1).ToString("yyyy-MM-dd"), aplicarATodosOsMembros = false,
        });
        var itemSemEvento = await _client.PostAsJsonAsync("/api/Lancamentos/Registrar", new
        {
            favorecido = "Fornecedor", eventoItemId = Guid.NewGuid(), finalidade = "Evento", categoria = "Evento", tipoFluxo = "Saída", valor = 10m,
            vencimento = Hoje.AddDays(1).ToString("yyyy-MM-dd"), aplicarATodosOsMembros = false,
        });
        var pagamentoAcima = await _client.PostAsJsonAsync("/api/Lancamentos/Registrar", new
        {
            favorecido = "Fornecedor", finalidade = "Outros", categoria = "Clube", tipoFluxo = "Saída", valor = 10m,
            vencimento = Hoje.ToString("yyyy-MM-dd"), aplicarATodosOsMembros = false,
            pagamento = new { dataPagamento = Hoje.ToString("yyyy-MM-dd"), valorPago = 11m },
        });

        Assert.Equal(HttpStatusCode.NotFound, semEvento.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, itemSemEvento.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, pagamentoAcima.StatusCode);
    }

    [Fact]
    public async Task Dashboard_SomaPorMovimentacao()
    {
        var cobranca = await CobrancaAsync(100m);
        Assert.Equal(HttpStatusCode.Created, (await ReceberAsync(cobranca.Id, 40m, Hoje)).StatusCode);

        using var admin = await TestHelpers.CreateAuthenticatedClientAsync(_factory);
        var dashboard = await admin.GetFromJsonAsync<JsonElement>("/api/Dashboard", Json);

        Assert.Equal(40m, dashboard.GetProperty("financeiro").GetProperty("entradas").GetDecimal());
    }
}
