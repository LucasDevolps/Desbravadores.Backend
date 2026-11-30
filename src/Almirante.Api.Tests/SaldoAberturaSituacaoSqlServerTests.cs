using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using Almirante.Api.Data;
using Almirante.Api.Entities;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace Almirante.Api.Tests;

public sealed class SaldoAberturaSituacaoSqlFixture : IAsyncLifetime
{
    public const string Ip = "203.0.113.239";

    public SqlServerApiFactory Factory { get; private set; } = null!;
    public HttpClient Admin { get; private set; } = null!;

    public async Task InitializeAsync()
    {
        Factory = new SqlServerApiFactory();
        Admin = await TestHelpers.CreateAuthenticatedClientAsync(Factory);
        Admin.DefaultRequestHeaders.Add(AlmiranteApiFactory.TestRemoteIpHeader, Ip);
    }

    public Task DisposeAsync()
    {
        Admin.Dispose();
        Factory.Dispose();
        return Task.CompletedTask;
    }
}

// Issues #238 e #239 contra SQL Server real: saldo de abertura (registro único, correção com versão e justificativa, histórico por trigger) e
// situação operacional do passeio (lock do passeio, versão, todos os cadastros do grupo, histórico por trigger, recusa sem contexto).
[Trait("Category", "RequiresSqlServer")]
public sealed class SaldoAberturaSituacaoSqlServerTests(SaldoAberturaSituacaoSqlFixture fx) : IClassFixture<SaldoAberturaSituacaoSqlFixture>
{
    private HttpClient Admin => fx.Admin;

    private Task<T> Db<T>(Func<AlmiranteDbContext, Task<T>> consulta) => TestHelpers.WithDbAsync(fx.Factory, consulta);

    private static async Task<JsonObject> Esperar(HttpResponseMessage resposta, HttpStatusCode esperado)
    {
        var corpo = await resposta.Content.ReadAsStringAsync();
        Assert.True(resposta.StatusCode == esperado, $"esperado {(int)esperado}, obtido {(int)resposta.StatusCode}: {corpo}");
        return corpo.Length == 0 ? [] : (JsonObject)JsonNode.Parse(corpo)!;
    }

    [Fact]
    public async Task SaldoAbertura_RegistroUnico_CorrecaoComVersaoEJustificativa_HistoricoComValoresAnteriores()
    {
        var hoje = DateOnly.FromDateTime(DateTime.UtcNow).AddDays(-1);
        var criado = await Esperar(await Admin.PutAsJsonAsync("/api/Tesouraria/SaldoAbertura", new { valor = -150.75m, dataReferencia = hoje.AddDays(-30) }),
            HttpStatusCode.Created);
        await Esperar(await Admin.PutAsJsonAsync("/api/Tesouraria/SaldoAbertura", new { valor = 10m, dataReferencia = hoje }), HttpStatusCode.Conflict);
        await Esperar(await Admin.PutAsJsonAsync("/api/Tesouraria/SaldoAbertura",
            new { valor = 10m, dataReferencia = hoje, versao = (string)criado["versao"]! }), HttpStatusCode.BadRequest);

        var corrigido = await Esperar(await Admin.PutAsJsonAsync("/api/Tesouraria/SaldoAbertura",
            new { valor = 980.4m, dataReferencia = hoje, versao = (string)criado["versao"]!, justificativa = "Recontagem do caixa" }), HttpStatusCode.OK);
        await Esperar(await Admin.PutAsJsonAsync("/api/Tesouraria/SaldoAbertura",
            new { valor = 1m, dataReferencia = hoje, versao = (string)criado["versao"]!, justificativa = "Atrasada" }), HttpStatusCode.Conflict);

        Assert.Equal(980.4m, (decimal)corrigido["valor"]!);
        Assert.Equal(1, await Db(db => db.SaldosAberturaCaixa.CountAsync()));
        var historico = await Db(db => db.HistoricoSaldoAbertura.AsNoTracking().OrderBy(h => h.OcorridoEmUtc).ToListAsync());
        Assert.Equal(["RegistroSaldoAbertura", "CorrecaoSaldoAbertura"], historico.Select(h => h.Acao));
        Assert.Equal((null, -150.75m, (decimal?)-150.75m, 980.4m), (historico[0].ValorAnterior, historico[0].Valor, historico[1].ValorAnterior, historico[1].Valor));
        Assert.Equal("Recontagem do caixa", historico[1].Motivo);
        Assert.All(historico, h => Assert.Equal(SaldoAberturaSituacaoSqlFixture.Ip, h.IpResponsavel));
        Assert.Equal(2, (await Admin.GetFromJsonAsync<JsonArray>("/api/Tesouraria/SaldoAbertura/Historico"))!.Count);

        var erro = await Assert.ThrowsAsync<SqlException>(() => Db(db => db.Database.ExecuteSqlRawAsync("DELETE FROM [dbo].[tesouraria_saldo_abertura]")));
        Assert.Equal(50239, erro.Number);
    }

    [Fact]
    public async Task Situacao_ValeParaOPasseioInteiro_RealizadoSoDepoisDaData_HistoricoPorCadastro()
    {
        var membro = await TestHelpers.AddUsuarioAsync(fx.Factory, "Participante #238", "DS");
        var referencia = await EventosTestKit.LerAsync(await EventosTestKit.PostAsync(Admin, EventosTestKit.Corpo(new[] { membro.Id })));
        var outro = await TestHelpers.AddUsuarioAsync(fx.Factory, "Outro participante #238", "DS");
        var segundo = await EventosTestKit.LerAsync(await EventosTestKit.PostAsync(Admin,
            EventosTestKit.Corpo(new[] { outro.Id }, data: referencia.DataEvento, referencia: referencia.Id)));

        await Esperar(await Admin.PutAsJsonAsync($"/api/Eventos/{referencia.Id}/Situacao", new { situacao = "Realizado", versao = referencia.Versao }),
            HttpStatusCode.Conflict);
        var cancelado = await Esperar(await Admin.PutAsJsonAsync($"/api/Eventos/{referencia.Id}/Situacao",
            new { situacao = "Cancelado", versao = referencia.Versao, motivo = "Chuva forte" }), HttpStatusCode.OK);
        await Esperar(await Admin.PutAsJsonAsync($"/api/Eventos/{referencia.Id}/Situacao", new { situacao = "Planejado", versao = referencia.Versao }),
            HttpStatusCode.Conflict);

        Assert.Equal("Cancelado", (string)cancelado["situacaoOperacional"]!);
        var situacoes = await Db(db => db.Eventos.AsNoTracking().Where(e => e.EventoGrupoId == referencia.EventoGrupoId)
            .Select(e => e.SituacaoOperacional).ToListAsync());
        Assert.Equal([SituacaoOperacionalEvento.Cancelado, SituacaoOperacionalEvento.Cancelado], situacoes);
        var historico = await Db(db => db.HistoricoSituacaoEventos.AsNoTracking().Where(h => h.EventoGrupoId == referencia.EventoGrupoId).ToListAsync());
        Assert.Equal([referencia.Id, segundo.Id], historico.Select(h => h.EventoId).Order());
        Assert.All(historico, h => Assert.Equal((SituacaoOperacionalEvento.Planejado, SituacaoOperacionalEvento.Cancelado, "Chuva forte"),
            (h.SituacaoAnterior, h.SituacaoNova, h.Motivo)));

        var terceiro = await TestHelpers.AddUsuarioAsync(fx.Factory, "Terceiro participante #238", "DS");
        var herdado = await EventosTestKit.LerAsync(await EventosTestKit.PostAsync(Admin,
            EventosTestKit.Corpo(new[] { terceiro.Id }, data: referencia.DataEvento, referencia: referencia.Id)));
        Assert.Equal(SituacaoOperacionalEvento.Cancelado, herdado.SituacaoOperacional);

        var erro = await Assert.ThrowsAsync<SqlException>(() => Db(db => db.Database.ExecuteSqlAsync(
            $"UPDATE [dbo].[eventos] SET [SituacaoOperacional] = 1 WHERE [Id] = {referencia.Id}")));
        Assert.Equal(50238, erro.Number);
    }
}
