using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using Almirante.Api.Data;
using Almirante.Api.Security;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace Almirante.Api.Tests;

public sealed class SecretariaSqlFixture : IAsyncLifetime
{
    public const string Ip = "203.0.113.228";

    public SqlServerApiFactory Factory { get; private set; } = null!;
    public HttpClient Secretario { get; private set; } = null!;

    public async Task InitializeAsync()
    {
        Factory = new SqlServerApiFactory();
        (Secretario, _) = await TestHelpers.CreateAuthenticatedClientForRoleAsync(Factory, "SEC");
        Secretario.DefaultRequestHeaders.Add(AlmiranteApiFactory.TestRemoteIpHeader, Ip);
    }

    public Task DisposeAsync()
    {
        Secretario.Dispose();
        Factory.Dispose();
        return Task.CompletedTask;
    }
}

// Issue #228 contra SQL Server real (transação, UPDLOCK, rowversion, índice único de idempotência, trigger de histórico e SESSION_CONTEXT):
// criação idempotente, edição e exclusão com versão, permissões por cargo e auditoria sem o texto do documento.
[Trait("Category", "RequiresSqlServer")]
public sealed class SecretariaSqlServerTests(SecretariaSqlFixture fx) : IClassFixture<SecretariaSqlFixture>
{
    private const string Rota = "/api/Secretaria/Documentos";

    private HttpClient Sec => fx.Secretario;

    private Task<T> Db<T>(Func<AlmiranteDbContext, Task<T>> consulta) => TestHelpers.WithDbAsync(fx.Factory, consulta);

    private static async Task<JsonObject> Esperar(HttpResponseMessage resposta, HttpStatusCode esperado)
    {
        var corpo = await resposta.Content.ReadAsStringAsync();
        Assert.True(resposta.StatusCode == esperado, $"esperado {(int)esperado}, obtido {(int)resposta.StatusCode}: {corpo}");
        return corpo.Length == 0 ? [] : (JsonObject)JsonNode.Parse(corpo)!;
    }

    private static object Corpo(string titulo, string tipo = "Ata", string conteudo = "# Ata\n\nPauta: acampamento.\n\n| Nome | Presença |\n| --- | --- |\n| João | Sim |") =>
        new { titulo, tipo, conteudo };

    private static Task<HttpResponseMessage> Criar(HttpClient client, object corpo, string chave)
    {
        var requisicao = new HttpRequestMessage(HttpMethod.Post, Rota) { Content = JsonContent.Create(corpo) };
        requisicao.Headers.Add("Idempotency-Key", chave);
        return client.SendAsync(requisicao);
    }

    // Perfil customizado (RBAC dinâmico, issue #182) criado pela API de cargos só com as permissões pedidas.
    private async Task<HttpClient> ClienteComPermissoesAsync(params string[] permissoes)
    {
        using var adm = await TestHelpers.CreateAuthenticatedClientAsync(fx.Factory);
        var role = "LS" + string.Concat(Guid.NewGuid().ToString("N").Where(char.IsAsciiLetter).Take(6)).ToUpperInvariant();
        var confirmacao = new { motivo = "Teste da issue #228", senhaAtualSolicitante = AlmiranteApiFactory.AdminSenha };
        var cargo = await Esperar(await adm.PostAsJsonAsync("/api/Cargos",
            new { role, nome = $"Cargo {role}", descricao = "Perfil de teste.", confirmacao.motivo, confirmacao.senhaAtualSolicitante }), HttpStatusCode.Created);
        await Esperar(await adm.PutAsJsonAsync($"/api/Cargos/{(Guid)cargo["id"]!}/Permissoes",
            new { versao = (long)cargo["versao"]!, permissoes, confirmacao.motivo, confirmacao.senhaAtualSolicitante }), HttpStatusCode.OK);
        var (client, _) = await TestHelpers.CreateAuthenticatedClientForRoleAsync(fx.Factory, role);
        return client;
    }

    private static Task<HttpResponseMessage> Excluir(HttpClient client, Guid id, string versao, string justificativa = "Documento duplicado") =>
        client.SendAsync(new HttpRequestMessage(HttpMethod.Delete, $"{Rota}/{id}") { Content = JsonContent.Create(new { justificativa, versao }) });

    [Fact]
    public async Task Secretario_CriaAtaComTipoLivre_ReabreNoDetalheENaListagem()
    {
        var titulo = $"Ata da reunião da diretoria 23/11/2026 {Guid.NewGuid():N}"[..60];
        var tipo = $"Ata {Guid.NewGuid():N}"[..20];
        var criado = await Esperar(await Criar(Sec, Corpo(titulo, tipo), Guid.NewGuid().ToString()), HttpStatusCode.Created);
        var id = (Guid)criado["id"]!;

        var detalhe = await Esperar(await Sec.GetAsync($"{Rota}/{id}"), HttpStatusCode.OK);
        Assert.Equal(titulo, (string)detalhe["titulo"]!);
        Assert.Contains("| João | Sim |", (string)detalhe["conteudo"]!);
        Assert.Equal((string)criado["versao"]!, (string)detalhe["versao"]!);

        var lista = await Esperar(await Sec.GetAsync($"{Rota}?tipo={Uri.EscapeDataString(tipo)}"), HttpStatusCode.OK);
        var item = Assert.Single(lista["items"]!.AsArray())!.AsObject();
        Assert.Equal(id, (Guid)item["id"]!);
        Assert.False(item.ContainsKey("conteudo"));
    }

    [Fact]
    public async Task MesmaChave_NaoDuplica_ChaveComOutrosDados_Da409()
    {
        var chave = Guid.NewGuid().ToString();
        var titulo = $"Ata idempotente {Guid.NewGuid():N}"[..40];
        var primeiro = await Esperar(await Criar(Sec, Corpo(titulo), chave), HttpStatusCode.Created);
        var repetido = await Esperar(await Criar(Sec, Corpo($"  {titulo} "), chave), HttpStatusCode.OK);

        Assert.Equal((Guid)primeiro["id"]!, (Guid)repetido["id"]!);
        Assert.Equal(1, await Db(db => db.DocumentosSecretaria.CountAsync(d => d.Titulo == titulo)));
        await Esperar(await Criar(Sec, Corpo(titulo, conteudo: "outro texto"), chave), HttpStatusCode.Conflict);

        var corrida = Guid.NewGuid().ToString();
        var simultaneas = await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => Criar(Sec, Corpo($"Corrida {corrida}"[..30]), corrida)));
        Assert.All(simultaneas, r => Assert.True(r.StatusCode is HttpStatusCode.Created or HttpStatusCode.OK, r.StatusCode.ToString()));
        Assert.Equal(1, await Db(db => db.DocumentosSecretaria.CountAsync(d => d.IdempotencyKey == corrida)));
    }

    [Fact]
    public async Task Edicao_PreservaIdAutoriaECriacao_VersaoVencidaDa409()
    {
        var criado = await Esperar(await Criar(Sec, Corpo($"Ata a editar {Guid.NewGuid():N}"[..40]), Guid.NewGuid().ToString()), HttpStatusCode.Created);
        var id = (Guid)criado["id"]!;
        var versaoAntiga = (string)criado["versao"]!;
        var (diretor, diretorId) = await TestHelpers.CreateAuthenticatedClientForRoleAsync(fx.Factory, "DIR");

        var editado = await Esperar(await diretor.PutAsJsonAsync($"{Rota}/{id}",
            new { titulo = "Ata revisada", tipo = "Ata", conteudo = "# Ata revisada", versao = versaoAntiga }), HttpStatusCode.OK);
        Assert.Equal(id, (Guid)editado["id"]!);
        Assert.Equal((Guid)criado["autor"]!["id"]!, (Guid)editado["autor"]!["id"]!);
        Assert.Equal((DateTime)criado["criadoEmUtc"]!, (DateTime)editado["criadoEmUtc"]!);
        Assert.NotEqual(versaoAntiga, (string)editado["versao"]!);
        Assert.Equal(diretorId, await Db(db => db.DocumentosSecretaria.Where(d => d.Id == id).Select(d => d.AtualizadoPorUsuarioId).SingleAsync()));

        await Esperar(await Sec.PutAsJsonAsync($"{Rota}/{id}", new { titulo = "Atrasada", tipo = "Ata", conteudo = "x", versao = versaoAntiga }),
            HttpStatusCode.Conflict);
        await Esperar(await Excluir(Sec, id, versaoAntiga), HttpStatusCode.Conflict);
    }

    [Fact]
    public async Task Exclusao_TiraDaListaEDoDetalhe_RepetirACriacaoNaoRessuscita()
    {
        var chave = Guid.NewGuid().ToString();
        var tipo = $"Ficha {Guid.NewGuid():N}"[..20];
        var corpo = Corpo("Ficha de cadastro", tipo);
        var criado = await Esperar(await Criar(Sec, corpo, chave), HttpStatusCode.Created);
        var id = (Guid)criado["id"]!;

        await Esperar(await Excluir(Sec, id, (string)criado["versao"]!), HttpStatusCode.NoContent);

        await Esperar(await Sec.GetAsync($"{Rota}/{id}"), HttpStatusCode.NotFound);
        Assert.Empty((await Esperar(await Sec.GetAsync($"{Rota}?tipo={Uri.EscapeDataString(tipo)}"), HttpStatusCode.OK))["items"]!.AsArray());
        await Esperar(await Excluir(Sec, id, (string)criado["versao"]!), HttpStatusCode.NotFound);
        await Esperar(await Criar(Sec, corpo, chave), HttpStatusCode.Conflict);
        Assert.True(await Db(db => db.DocumentosSecretaria.AnyAsync(d => d.Id == id && d.Excluido && d.MotivoExclusao == "Documento duplicado")));
    }

    [Fact]
    public async Task Historico_RegistraOperacaoEIdentidade_SemOTextoDoDocumento()
    {
        var segredo = $"Texto confidencial {Guid.NewGuid():N}";
        var (sec, secId) = await TestHelpers.CreateAuthenticatedClientForRoleAsync(fx.Factory, "SEC");
        sec.DefaultRequestHeaders.Add(AlmiranteApiFactory.TestRemoteIpHeader, SecretariaSqlFixture.Ip);
        var criado = await Esperar(await Criar(sec, Corpo("Autorização de saída", "Autorização", segredo), Guid.NewGuid().ToString()), HttpStatusCode.Created);
        var id = (Guid)criado["id"]!;
        await Esperar(await Excluir(sec, id, (string)criado["versao"]!, "Lançado em duplicidade"), HttpStatusCode.NoContent);

        var historico = await Db(db => db.HistoricoSecretaria.AsNoTracking().Where(h => h.DocumentoId == id).OrderBy(h => h.OcorridoEmUtc).ToListAsync());
        Assert.Equal(["CriacaoDocumento", "ExclusaoDocumento"], historico.Select(h => h.Acao));
        Assert.All(historico, h =>
        {
            Assert.Equal(secId, h.UsuarioResponsavelId);
            Assert.Equal(SecretariaSqlFixture.Ip, h.IpResponsavel);
            Assert.Equal(segredo.Length, h.TamanhoConteudo);
        });
        Assert.Equal("Lançado em duplicidade", historico[1].Motivo);
        Assert.True(historico[1].Excluido);

        var linhas = await Db(db => db.Database.SqlQuery<string>(
            $"SELECT CAST((SELECT h.* FOR JSON PATH, WITHOUT_ARRAY_WRAPPER) AS varchar(max)) AS [Value] FROM [dbo].[secretaria_documentos_historico] h WHERE h.[DocumentoId] = {id}")
            .ToListAsync());
        Assert.All(linhas, l => Assert.DoesNotContain(segredo, l));
    }

    [Fact]
    public async Task EscritaDiretaSemContextoDeAuditoria_EhRecusadaPeloTrigger()
    {
        var criado = await Esperar(await Criar(Sec, Corpo("Ata protegida"), Guid.NewGuid().ToString()), HttpStatusCode.Created);
        var id = (Guid)criado["id"]!;

        var erro = await Assert.ThrowsAsync<SqlException>(() => Db(db =>
            db.Database.ExecuteSqlAsync($"UPDATE [dbo].[secretaria_documentos] SET [Titulo] = 'Alterada' WHERE [Id] = {id}")));
        Assert.Equal(50228, erro.Number);
    }

    [Fact]
    public async Task PerfilSoDeConsulta_LeMasNaoGrava_EConsultaDaTelaSozinhaNaoLeConteudo()
    {
        var criado = await Esperar(await Criar(Sec, Corpo("Ata para consulta"), Guid.NewGuid().ToString()), HttpStatusCode.Created);
        var id = (Guid)criado["id"]!;
        var leitor = await ClienteComPermissoesAsync(Permissoes.SecretariaConsultar, Permissoes.SecretariaDocumentosConsultar);
        var soTela = await ClienteComPermissoesAsync(Permissoes.SecretariaConsultar);

        await Esperar(await leitor.GetAsync($"{Rota}/{id}"), HttpStatusCode.OK);
        await Esperar(await Criar(leitor, Corpo("Tentativa"), Guid.NewGuid().ToString()), HttpStatusCode.Forbidden);
        await Esperar(await leitor.PutAsJsonAsync($"{Rota}/{id}", new { titulo = "x", tipo = "x", conteudo = "x", versao = (string)criado["versao"]! }),
            HttpStatusCode.Forbidden);
        await Esperar(await Excluir(leitor, id, (string)criado["versao"]!), HttpStatusCode.Forbidden);
        await Esperar(await soTela.GetAsync($"{Rota}/{id}"), HttpStatusCode.Forbidden);
        await Esperar(await soTela.GetAsync(Rota), HttpStatusCode.Forbidden);
    }
}
