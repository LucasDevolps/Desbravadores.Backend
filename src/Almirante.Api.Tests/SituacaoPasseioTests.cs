using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Almirante.Api.Dtos;
using Almirante.Api.Entities;
using Almirante.Api.Infrastructure;
using Almirante.Api.Services;
using Almirante.Api.Validation.Eventos;

namespace Almirante.Api.Tests;

// Issue #238 sem SQL Server: regra de situação, validação, taxa de conclusão e situação dos passeios no Dashboard. Cada teste usa uma fábrica
// própria, porque os totais do Dashboard são globais. A gravação da situação (lock do passeio, trigger e SESSION_CONTEXT) fica em
// SituacaoPasseioSqlServerTests.
public sealed class SituacaoPasseioTests : IAsyncLifetime
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private readonly AlmiranteApiFactory _factory = new();
    private HttpClient _client = null!;
    private Guid _autor;

    public async Task InitializeAsync()
    {
        (_client, _autor) = await TestHelpers.CreateAuthenticatedClientForRoleAsync(_factory, "DIR");
        await TestHelpers.WithDbAsync(_factory, async db =>
        {
            foreach (var evento in db.Eventos)
                evento.Ativo = false;
            return await db.SaveChangesAsync();
        });
    }

    public Task DisposeAsync()
    {
        _client.Dispose();
        _factory.Dispose();
        return Task.CompletedTask;
    }

    private Task<Guid> PasseioAsync(DateOnly data, SituacaoOperacionalEvento situacao, int cadastros = 1, bool ativo = true) =>
        TestHelpers.WithDbAsync(_factory, async db =>
        {
            var grupo = Guid.NewGuid();
            for (var i = 0; i < cadastros; i++)
            {
                var id = i == 0 ? grupo : Guid.NewGuid();
                db.Eventos.Add(new Evento
                {
                    Id = id, EventoGrupoId = grupo, EventoReferenciaId = i == 0 ? null : grupo, Titulo = $"Passeio {situacao}", Local = "Parque",
                    DataEvento = data, Ativo = ativo, SituacaoOperacional = situacao, CriadoPorUsuarioId = _autor, CriadoEmUtc = DateTime.UtcNow,
                    Versao = [0, 0, 0, 0, 0, 0, 7, 209],
                });
            }

            await db.SaveChangesAsync();
            return grupo;
        });

    private async Task<DashboardResponse> DashboardAsync(string? periodo = null)
    {
        var resposta = await _client.GetAsync("/api/Dashboard" + periodo);
        Assert.True(resposta.StatusCode == HttpStatusCode.OK, await resposta.Content.ReadAsStringAsync());
        return (await resposta.Content.ReadFromJsonAsync<DashboardResponse>(Json))!;
    }

    [Fact]
    public async Task TaxaConclusao_RealizadosSobreRealizadosMaisCancelados_CadaPasseioUmaVez_NoPeriodoDoFiltro()
    {
        var mes = new DateOnly(2025, 3, 1);
        await PasseioAsync(mes.AddDays(2), SituacaoOperacionalEvento.Realizado, cadastros: 3);
        await PasseioAsync(mes.AddDays(5), SituacaoOperacionalEvento.Realizado);
        await PasseioAsync(mes.AddDays(9), SituacaoOperacionalEvento.Cancelado);
        await PasseioAsync(mes.AddDays(12), SituacaoOperacionalEvento.Planejado);
        await PasseioAsync(mes.AddDays(15), SituacaoOperacionalEvento.Cancelado, ativo: false);
        await PasseioAsync(mes.AddMonths(1), SituacaoOperacionalEvento.Cancelado);

        var taxa = (await DashboardAsync("?dataInicial=2025-03-01&dataFinal=2025-03-31")).TaxaConclusao;

        Assert.Equal(new DashboardTaxaConclusaoDto(0.6667m, 2, 1, 1), taxa);
    }

    [Fact]
    public async Task TaxaConclusao_SemPasseioRealizadoNemCancelado_EhNula()
    {
        await PasseioAsync(new DateOnly(2025, 6, 10), SituacaoOperacionalEvento.Planejado);

        Assert.Equal(new DashboardTaxaConclusaoDto(null, 0, 0, 1),
            (await DashboardAsync("?dataInicial=2025-06-01&dataFinal=2025-06-30")).TaxaConclusao);
        Assert.Equal(new DashboardTaxaConclusaoDto(null, 0, 0, 0),
            (await DashboardAsync("?dataInicial=2024-06-01&dataFinal=2024-06-30")).TaxaConclusao);
    }

    [Fact]
    public async Task AtividadesRecentesEProximos_MostramASituacaoDoPasseio()
    {
        var hoje = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(DateTimeOffset.UtcNow, TimeZoneInfo.FindSystemTimeZoneById("America/Sao_Paulo")).DateTime);
        var realizado = await PasseioAsync(hoje.AddDays(-3), SituacaoOperacionalEvento.Realizado, cadastros: 2);
        var cancelado = await PasseioAsync(hoje.AddDays(-5), SituacaoOperacionalEvento.Cancelado);
        var proximo = await PasseioAsync(hoje.AddDays(4), SituacaoOperacionalEvento.Planejado);

        var dashboard = await DashboardAsync();

        Assert.Equal(SituacaoOperacionalEvento.Realizado, dashboard.AtividadesRecentes.Single(a => a.EventoGrupoId == realizado).Situacao);
        Assert.Equal(SituacaoOperacionalEvento.Cancelado, dashboard.AtividadesRecentes.Single(a => a.EventoGrupoId == cancelado).Situacao);
        Assert.Equal(SituacaoOperacionalEvento.Planejado, dashboard.ProximosEventos.Single(a => a.EventoGrupoId == proximo).Situacao);
        Assert.Contains("\"situacao\":\"Realizado\"", await (await _client.GetAsync("/api/Dashboard")).Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task DetalheDoEvento_TrazASituacaoOperacional()
    {
        var grupo = await PasseioAsync(new DateOnly(2025, 1, 10), SituacaoOperacionalEvento.Cancelado);

        var corpo = await (await _client.GetAsync($"/api/Eventos/{grupo}")).Content.ReadAsStringAsync();

        Assert.Contains("\"situacaoOperacional\":\"Cancelado\"", corpo);
    }

    [Theory]
    [InlineData(SituacaoOperacionalEvento.Realizado, 0, false)]
    [InlineData(SituacaoOperacionalEvento.Realizado, -1, false)]
    [InlineData(SituacaoOperacionalEvento.Realizado, 1, true)]
    [InlineData(SituacaoOperacionalEvento.Cancelado, 10, false)]
    [InlineData(SituacaoOperacionalEvento.Planejado, -10, false)]
    public void Situacao_RealizadoSoDepoisDaData(SituacaoOperacionalEvento situacao, int diasAteOPasseio, bool recusa)
    {
        var hoje = new DateOnly(2026, 11, 30);
        var acao = () => EventoRegras.ConferirSituacao(situacao, hoje.AddDays(diasAteOPasseio), hoje);
        if (recusa)
        {
            Assert.Equal(409, Assert.Throws<ApiProblemException>(acao).Status);
        }
        else
        {
            acao();
        }
    }

    [Theory]
    [InlineData(0, 0, null)]
    [InlineData(1, 0, "1")]
    [InlineData(0, 4, "0")]
    [InlineData(2, 1, "0.6667")]
    [InlineData(1, 2, "0.3333")]
    public void TaxaConclusao_QuatroCasasENulaSemConcluidos(int realizados, int cancelados, string? esperado) =>
        Assert.Equal(esperado is null ? null : decimal.Parse(esperado, System.Globalization.CultureInfo.InvariantCulture),
            EventoRegras.TaxaConclusao(realizados, cancelados));

    [Fact]
    public void Validacao_ExigeSituacaoConhecidaEVersao_MotivoOpcional()
    {
        var validador = new RegistrarSituacaoEventoRequestValidator();
        string[] Campos(RegistrarSituacaoEventoRequest r) => [.. validador.Validate(r).Errors.Select(e => e.PropertyName).Distinct()];

        Assert.Empty(Campos(new() { Situacao = SituacaoOperacionalEvento.Realizado, Versao = "AAAAAAAAB9E=" }));
        Assert.Empty(Campos(new() { Situacao = SituacaoOperacionalEvento.Cancelado, Versao = "AAAAAAAAB9E=", Motivo = "Chuva forte" }));
        Assert.Equal(["Situacao"], Campos(new() { Versao = "AAAAAAAAB9E=" }));
        Assert.Equal(["Situacao"], Campos(new() { Situacao = (SituacaoOperacionalEvento)9, Versao = "AAAAAAAAB9E=" }));
        Assert.Equal(["Versao"], Campos(new() { Situacao = SituacaoOperacionalEvento.Planejado }));
        Assert.Equal(["Motivo"], Campos(new() { Situacao = SituacaoOperacionalEvento.Cancelado, Versao = "AAAAAAAAB9E=", Motivo = new string('m', 256) }));
        Assert.Equal(["Motivo"], Campos(new() { Situacao = SituacaoOperacionalEvento.Cancelado, Versao = "AAAAAAAAB9E=", Motivo = "Chuva 🌧" }));
    }

    [Fact]
    public async Task Registro_ValidaOCorpoAntesDoBanco()
    {
        var grupo = await PasseioAsync(new DateOnly(2025, 1, 10), SituacaoOperacionalEvento.Planejado);

        var resposta = await _client.PutAsJsonAsync($"/api/Eventos/{grupo}/Situacao", new { situacao = "Encerrado", versao = "AAAAAAAAB9E=" });

        Assert.Equal(HttpStatusCode.BadRequest, resposta.StatusCode);
    }
}
