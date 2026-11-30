using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using Almirante.Api.Data;
using Almirante.Api.Data.Migrations;
using Almirante.Api.Dtos;
using Almirante.Api.Entities;
using Almirante.Api.Infrastructure;
using Almirante.Api.Security;
using Almirante.Api.Services;
using Almirante.Api.Validation.Secretaria;
using FluentValidation;

namespace Almirante.Api.Tests;

// Issue #228 sem SQL Server: validação dos contratos, regras puras (hash, normalização, mapeamento), trigger e concessões da migration, política
// do diário HTTP e as leituras da API (listagem, detalhe e permissões) sobre o banco em memória. As escritas exigem SQL Server (transação,
// trigger e SESSION_CONTEXT) e ficam em SecretariaSqlServerTests.
public sealed class SecretariaTests(AlmiranteApiFactory factory) : IClassFixture<AlmiranteApiFactory>
{
    private const string Rota = "/api/Secretaria/Documentos";
    private const string VersaoValida = "AAAAAAAAB9E=";

    private static CriarDocumentoRequest Novo(string? titulo = "Ata da reunião da diretoria 23/11/2026", string? tipo = "Ata",
        string? conteudo = "# Ata\n\n| Nome | Presença |\n| --- | --- |\n| João | Sim |", string? chave = "") =>
        new() { Titulo = titulo, Tipo = tipo, Conteudo = conteudo, IdempotencyKey = chave == "" ? Guid.NewGuid().ToString() : chave };

    private static List<string> Campos<T>(IValidator<T> validador, T request) => [.. validador.Validate(request).Errors.Select(e => e.PropertyName)];

    [Fact]
    public void Criacao_DocumentoValido_AceitaAcentosTabulacaoQuebrasDeLinhaEConteudoEmBranco()
    {
        var validador = new CriarDocumentoRequestValidator();
        Assert.Empty(Campos(validador, Novo()));
        Assert.Empty(Campos(validador, Novo(conteudo: "Linha 1\r\n\tcódigo indentado\nação, coração, pé")));
        Assert.Empty(Campos(validador, Novo(conteudo: "")));
        Assert.Empty(Campos(validador, Novo(titulo: new string('a', RegrasSecretaria.TituloMaximo), tipo: new string('b', RegrasSecretaria.TipoMaximo),
            conteudo: new string('c', RegrasSecretaria.ConteudoMaximo))));
    }

    [Theory]
    [InlineData(null, "Ata", "x", "Titulo")]
    [InlineData("   ", "Ata", "x", "Titulo")]
    [InlineData("Ata 🙂", "Ata", "x", "Titulo")]
    [InlineData("Ata", null, "x", "Tipo")]
    [InlineData("Ata", "", "x", "Tipo")]
    [InlineData("Ata", "Ata", null, "Conteudo")]
    [InlineData("Ata", "Ata", "texto com emoji 🙂", "Conteudo")]
    [InlineData("Ata", "Ata", "controle \u0007 no meio", "Conteudo")]
    public void Criacao_CampoInvalido_EhRecusado(string? titulo, string? tipo, string? conteudo, string campo) =>
        Assert.Contains(campo, Campos(new CriarDocumentoRequestValidator(), Novo(titulo, tipo, conteudo)));

    [Fact]
    public void Criacao_AcimaDosLimites_EhRecusada()
    {
        var validador = new CriarDocumentoRequestValidator();
        Assert.Contains("Titulo", Campos(validador, Novo(titulo: new string('a', RegrasSecretaria.TituloMaximo + 1))));
        Assert.Contains("Tipo", Campos(validador, Novo(tipo: new string('b', RegrasSecretaria.TipoMaximo + 1))));
        Assert.Contains("Conteudo", Campos(validador, Novo(conteudo: new string('c', RegrasSecretaria.ConteudoMaximo + 1))));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("   ")]
    [InlineData("nao-e-uuid")]
    public void Criacao_SemIdempotencyKeyValida_EhRecusada(string? chave) =>
        Assert.Equal(["Idempotency-Key"], Campos(new CriarDocumentoRequestValidator(), Novo(chave: chave)));

    [Fact]
    public void AtualizacaoEExclusao_ExigemVersaoEJustificativa()
    {
        var atualizar = new AtualizarDocumentoRequestValidator();
        Assert.Empty(Campos(atualizar, new AtualizarDocumentoRequest { Titulo = "Ata", Tipo = "Ata", Conteudo = "x", Versao = VersaoValida }));
        Assert.Equal(["Versao"], Campos(atualizar, new AtualizarDocumentoRequest { Titulo = "Ata", Tipo = "Ata", Conteudo = "x", Versao = "abc" }));
        Assert.Equal(["Versao"], Campos(atualizar, new AtualizarDocumentoRequest { Titulo = "Ata", Tipo = "Ata", Conteudo = "x" }));

        var excluir = new ExcluirDocumentoRequestValidator();
        Assert.Empty(Campos(excluir, new ExcluirDocumentoRequest { Justificativa = "Duplicado", Versao = VersaoValida }));
        Assert.Equal(["Justificativa"], Campos(excluir, new ExcluirDocumentoRequest { Justificativa = " ", Versao = VersaoValida }));
        Assert.Equal(["Versao"], Campos(excluir, new ExcluirDocumentoRequest { Justificativa = "Duplicado" }));
        Assert.Contains("Justificativa", Campos(excluir, new ExcluirDocumentoRequest { Justificativa = new string('j', 256), Versao = VersaoValida }));
    }

    [Fact]
    public void Listagem_ValidaPaginaTamanhoEFiltros()
    {
        var validador = new ListarDocumentosQueryValidator();
        Assert.Empty(Campos(validador, new ListarDocumentosQuery()));
        Assert.Empty(Campos(validador, new ListarDocumentosQuery { Busca = "ata", Tipo = "Ata", Page = 3, PageSize = RegrasSecretaria.PageSizeMaximo }));
        Assert.Equal(["page"], Campos(validador, new ListarDocumentosQuery { Page = 0 }));
        Assert.Equal(["pageSize"], Campos(validador, new ListarDocumentosQuery { PageSize = 0 }));
        Assert.Equal(["pageSize"], Campos(validador, new ListarDocumentosQuery { PageSize = RegrasSecretaria.PageSizeMaximo + 1 }));
        Assert.Equal(["Busca"], Campos(validador, new ListarDocumentosQuery { Busca = new string('b', RegrasSecretaria.BuscaMaximo + 1) }));
        Assert.Equal(["Tipo"], Campos(validador, new ListarDocumentosQuery { Tipo = "Ata 🙂" }));
    }

    [Fact]
    public void Hash_IgnoraBordasEFimDeLinha_MasDistingueTituloTipoEConteudo()
    {
        var (titulo, tipo, conteudo) = RegrasSecretaria.Normalizar(new CriarDocumentoRequest { Titulo = "  Ata ", Tipo = " Ata", Conteudo = "a\r\nb\rc" });
        Assert.Equal(("Ata", "Ata", "a\nb\nc"), (titulo, tipo, conteudo));

        var hash = RegrasSecretaria.Hash(titulo, tipo, conteudo);
        Assert.Matches("^[0-9A-F]{64}$", hash);
        Assert.Equal(hash, RegrasSecretaria.Hash("Ata", "Ata", "a\nb\nc"));
        Assert.NotEqual(hash, RegrasSecretaria.Hash("Ata", "Ata", "a\nb\nd"));
        Assert.NotEqual(hash, RegrasSecretaria.Hash("Ata", "Ficha", "a\nb\nc"));
        Assert.NotEqual(hash, RegrasSecretaria.Hash("Ata 2", "Ata", "a\nb\nc"));
    }

    [Fact]
    public void Mapeamento_DevolveDatasEmUtcEVersaoEmBase64_ESoODetalheTemConteudo()
    {
        var documento = new DocumentoSecretaria
        {
            Id = Guid.NewGuid(), Titulo = "Ata", Tipo = "Ata", Conteudo = "# Ata", CriadoEmUtc = new DateTime(2026, 11, 23, 10, 0, 0),
            AtualizadoEmUtc = new DateTime(2026, 11, 23, 11, 0, 0), Versao = [0, 0, 0, 0, 0, 0, 7, 209],
        };
        var autor = new PessoaResumoDto(Guid.NewGuid(), "Secretária");

        var resumo = RegrasSecretaria.Resumo(documento, autor, Services.Secretaria.EstruturaDocumento.Tabular);
        var detalhe = RegrasSecretaria.Detalhe(documento, autor);

        Assert.Equal(["pdf", "md", "xlsx"], resumo.FormatosExportacao);
        Assert.Equal(["pdf", "md", "docx"], detalhe.FormatosExportacao);

        Assert.Equal(VersaoValida, resumo.Versao);
        Assert.Equal(DateTimeKind.Utc, resumo.CriadoEmUtc.Kind);
        Assert.Equal(DateTimeKind.Utc, detalhe.AtualizadoEmUtc.Kind);
        Assert.Equal("# Ata", detalhe.Conteudo);
        Assert.Same(autor, resumo.Autor);
        Assert.DoesNotContain(typeof(DocumentoResumoDto).GetProperties(), p => p.Name == nameof(DocumentoDto.Conteudo));
    }

    [Fact]
    public void DiarioHttp_NuncaGravaOTextoDoDocumento()
    {
        Assert.Equal(CategoriaCampoAuditoria.NaoRevisado, SanitizadorAuditoriaHttp.Classificar("conteudo"));
        Assert.Equal(CategoriaCampoAuditoria.NaoRevisado, SanitizadorAuditoriaHttp.Classificar("markdown"));
        Assert.Equal(CategoriaCampoAuditoria.TextoLivre, SanitizadorAuditoriaHttp.Classificar("titulo"));
        Assert.Equal(CategoriaCampoAuditoria.TextoLivre, SanitizadorAuditoriaHttp.Classificar("justificativa"));
    }

    [Fact]
    public void Migration_TriggerNaoCopiaOTexto_ConcessoesSoParaADiretoriaESecretaria_HistoricoEhTabelaDeAuditoria()
    {
        Assert.Single(System.Text.RegularExpressions.Regex.Matches(AddSecretariaDocumentos.TriggerHistorico, @"\[Conteudo\]"));
        Assert.Contains("CAST(DATALENGTH(i.[Conteudo]) AS int)", AddSecretariaDocumentos.TriggerHistorico);
        Assert.Contains("THROW 50228", AddSecretariaDocumentos.TriggerHistorico);
        Assert.DoesNotContain("FOR JSON", AddSecretariaDocumentos.TriggerHistorico);

        Assert.Equal(20, AddSecretariaDocumentos.Concessoes.Length);
        Assert.Equal(["ADM", "DIR", "DIRA", "SEC"], AddSecretariaDocumentos.Concessoes.Select(c => c.Role).Distinct().Order());
        Assert.All(AddSecretariaDocumentos.Concessoes, c => Assert.Equal("Secretaria", CatalogoPermissoes.PorChave[c.Permissao].Modulo));
        Assert.Contains("('SEC', 'secretaria.documentos.excluir')", AddSecretariaDocumentos.SqlConcessoes);
        Assert.Contains("WHERE NOT EXISTS", AddSecretariaDocumentos.SqlConcessoes);
        Assert.Contains("COLLATE Latin1_General_BIN2", AddSecretariaDocumentos.SqlConcessoes);

        Assert.Contains(AlmiranteDbContext.TabelaHistoricoSecretaria, DbPrivilegeAuditor.AuditTables);
        Assert.DoesNotContain(AlmiranteDbContext.TabelaHistoricoSecretaria, DbPrivilegeAuditor.InsertOnlyTables);
    }

    private async Task<(DocumentoSecretaria Documento, Usuario Autor)> SemearAsync(string tipo, string titulo, DateTime atualizadoEmUtc,
        bool excluido = false, Guid? id = null)
    {
        var autor = await TestHelpers.AddUsuarioAsync(factory, $"Autora {Guid.NewGuid():N}"[..20], "SEC");
        var documento = new DocumentoSecretaria
        {
            Id = id ?? Guid.NewGuid(), Titulo = titulo, Tipo = tipo, Conteudo = $"# {titulo}\n\nTexto.", CriadoPorUsuarioId = autor.Id,
            CriadoEmUtc = atualizadoEmUtc.AddHours(-1), AtualizadoPorUsuarioId = autor.Id, AtualizadoEmUtc = atualizadoEmUtc,
            IdempotencyKey = Guid.NewGuid().ToString(), RequestHash = new string('0', 64), Versao = [0, 0, 0, 0, 0, 0, 7, 209],
        };
        if (excluido)
        {
            documento.Excluido = true;
            documento.MotivoExclusao = "Duplicado";
            documento.ExcluidoPorUsuarioId = autor.Id;
            documento.ExcluidoEmUtc = atualizadoEmUtc;
        }

        await TestHelpers.WithDbAsync(factory, db =>
        {
            db.DocumentosSecretaria.Add(documento);
            return db.SaveChangesAsync();
        });
        return (documento, autor);
    }

    [Fact]
    public async Task Listagem_SoMetadados_DoMaisRecenteAtualizado_DesempatePorId_SemExcluidos_Paginada()
    {
        var tipo = $"T{Guid.NewGuid():N}"[..20];
        var t0 = new DateTime(2026, 11, 20, 12, 0, 0, DateTimeKind.Utc);
        var (recente, autor) = await SemearAsync(tipo, "Ata recente", t0.AddHours(2));
        var empate1 = (await SemearAsync(tipo, "Relação de participantes", t0)).Documento;
        var empate2 = (await SemearAsync(tipo, "Autorização de saída", t0)).Documento;
        await SemearAsync(tipo, "Ata excluída", t0.AddHours(5), excluido: true);
        var (client, _) = await TestHelpers.CreateAuthenticatedClientForRoleAsync(factory, "SEC");

        var pagina1 = (await client.GetFromJsonAsync<JsonObject>($"{Rota}?tipo={tipo}&pageSize=2"))!;
        var pagina2 = (await client.GetFromJsonAsync<JsonObject>($"{Rota}?tipo={tipo}&pageSize=2&page=2"))!;

        Assert.Equal(3, (int)pagina1["total"]!);
        Assert.Equal(2, (int)pagina1["totalPages"]!);
        var esperado = new[] { recente.Id }.Concat(new[] { empate1.Id, empate2.Id }.Order()).ToList();
        var obtido = pagina1["items"]!.AsArray().Concat(pagina2["items"]!.AsArray()).Select(i => (Guid)i!["id"]!).ToList();
        Assert.Equal(esperado, obtido);

        var item = pagina1["items"]![0]!.AsObject();
        Assert.Equal(["atualizadoEmUtc", "autor", "criadoEmUtc", "formatosExportacao", "id", "tipo", "titulo", "versao"], item.Select(p => p.Key).Order());
        Assert.Equal("Ata recente", (string)item["titulo"]!);
        Assert.Equal(autor.Id, (Guid)item["autor"]!["id"]!);
        Assert.Equal(VersaoValida, (string)item["versao"]!);

        var busca = (await client.GetFromJsonAsync<PaginaDto<DocumentoResumoDto>>($"{Rota}?tipo={tipo}&busca=participantes"))!;
        Assert.Equal(empate1.Id, Assert.Single(busca.Items).Id);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.GetAsync($"{Rota}?pageSize=101")).StatusCode);
    }

    [Fact]
    public async Task Detalhe_DevolveOMarkdownEAVersao_ExcluidoOuInexistenteDa404()
    {
        var tipo = $"T{Guid.NewGuid():N}"[..20];
        var (documento, autor) = await SemearAsync(tipo, "Ata da reunião da diretoria 23/11/2026", DateTime.UtcNow);
        var excluido = (await SemearAsync(tipo, "Ata apagada", DateTime.UtcNow, excluido: true)).Documento;
        var (client, _) = await TestHelpers.CreateAuthenticatedClientForRoleAsync(factory, "DIRA");

        var dto = (await client.GetFromJsonAsync<DocumentoDto>($"{Rota}/{documento.Id}"))!;
        Assert.Equal(documento.Conteudo, dto.Conteudo);
        Assert.Equal("Ata da reunião da diretoria 23/11/2026", dto.Titulo);
        Assert.Equal(autor.Nome, dto.Autor.Nome);
        Assert.Equal(VersaoValida, dto.Versao);

        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"{Rota}/{excluido.Id}")).StatusCode);
        var inexistente = await client.GetAsync($"{Rota}/{Guid.NewGuid()}");
        Assert.Equal(HttpStatusCode.NotFound, inexistente.StatusCode);
        Assert.Equal("Documento não encontrado.", (await inexistente.Content.ReadFromJsonAsync<JsonObject>())!["title"]!.ToString());
    }

    [Theory]
    [InlineData("TES")]
    [InlineData("DS")]
    [InlineData("SECU")]
    public async Task PerfilSemAcessoAoAcervo_NaoObtemConteudoPorId(string role)
    {
        var (documento, _) = await SemearAsync($"T{Guid.NewGuid():N}"[..20], "Ficha de cadastro", DateTime.UtcNow);
        var (client, _) = await TestHelpers.CreateAuthenticatedClientForRoleAsync(factory, role);

        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync($"{Rota}/{documento.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync(Rota)).StatusCode);
        var permissoes = (await client.GetFromJsonAsync<MinhasPermissoesDto>("/api/Me/Permissoes"))!.Permissoes;
        Assert.DoesNotContain(permissoes, p => p.StartsWith("secretaria.", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Secretario_RecebeAsPermissoesDaSecretariaEmMePermissoes()
    {
        var (client, _) = await TestHelpers.CreateAuthenticatedClientForRoleAsync(factory, "SEC");
        var permissoes = (await client.GetFromJsonAsync<MinhasPermissoesDto>("/api/Me/Permissoes"))!.Permissoes;
        Assert.Equal(
            [Permissoes.SecretariaConsultar, Permissoes.SecretariaDocumentosConsultar, Permissoes.SecretariaDocumentosCriar,
             Permissoes.SecretariaDocumentosEditar, Permissoes.SecretariaDocumentosExcluir],
            permissoes.Where(p => p.StartsWith("secretaria.", StringComparison.Ordinal)).Order(StringComparer.Ordinal));
    }

    private sealed class SenderFalso(Func<object, object?> responder) : MediatR.ISender
    {
        public List<object> Recebidos { get; } = [];

        public Task<TResponse> Send<TResponse>(MediatR.IRequest<TResponse> request, CancellationToken cancellationToken = default)
        {
            Recebidos.Add(request);
            return Task.FromResult((TResponse)responder(request)!);
        }

        public Task Send<TRequest>(TRequest request, CancellationToken cancellationToken = default) where TRequest : MediatR.IRequest
        {
            Recebidos.Add(request!);
            return Task.CompletedTask;
        }

        public Task<object?> Send(object request, CancellationToken cancellationToken = default)
        {
            Recebidos.Add(request);
            return Task.FromResult(responder(request));
        }

        public IAsyncEnumerable<TResponse> CreateStream<TResponse>(MediatR.IStreamRequest<TResponse> request, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public IAsyncEnumerable<object?> CreateStream(object request, CancellationToken cancellationToken = default) => throw new NotSupportedException();
    }

    private static readonly DocumentoDto DtoFalso = new()
    {
        Id = Guid.NewGuid(), Titulo = "Ata", Tipo = "Ata", Conteudo = "# Ata", Autor = new PessoaResumoDto(Guid.NewGuid(), "Secretária"),
        Versao = VersaoValida, FormatosExportacao = ["pdf", "md", "docx"],
    };

    private static Controllers.SecretariaDocumentosController Controller(SenderFalso sender, Guid usuarioId)
    {
        var http = new Microsoft.AspNetCore.Http.DefaultHttpContext
        {
            User = new System.Security.Claims.ClaimsPrincipal(new System.Security.Claims.ClaimsIdentity(
                [new System.Security.Claims.Claim(System.Security.Claims.ClaimTypes.NameIdentifier, usuarioId.ToString())], "teste")),
        };
        http.Connection.RemoteIpAddress = IPAddress.Parse("::ffff:203.0.113.5");
        return new(sender) { ControllerContext = new Microsoft.AspNetCore.Mvc.ControllerContext { HttpContext = http } };
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Controller_Criacao_PreencheAutorIpEChave_E201NaPrimeiraVez200NaRepeticao(bool criado)
    {
        var usuario = Guid.NewGuid();
        var sender = new SenderFalso(_ => new CriacaoDocumentoResultado(DtoFalso, criado));
        var chave = Guid.NewGuid().ToString();

        var resultado = await Controller(sender, usuario).Criar(chave, new CriarDocumentoRequest { Titulo = "Ata", Tipo = "Ata", Conteudo = "x" }, default);

        var enviado = Assert.IsType<CriarDocumentoRequest>(Assert.Single(sender.Recebidos));
        Assert.Equal((usuario, "203.0.113.5", chave), (enviado.UsuarioId, enviado.IpResponsavel, enviado.IdempotencyKey));
        if (criado)
        {
            var created = Assert.IsType<Microsoft.AspNetCore.Mvc.CreatedAtRouteResult>(resultado);
            Assert.Equal(nameof(Controllers.SecretariaDocumentosController.ObterDocumento), created.RouteName);
            Assert.Equal(DtoFalso.Id, created.RouteValues!["id"]);
            Assert.Same(DtoFalso, created.Value);
        }
        else
        {
            Assert.Same(DtoFalso, Assert.IsType<Microsoft.AspNetCore.Mvc.OkObjectResult>(resultado).Value);
        }
    }

    [Fact]
    public async Task Controller_EdicaoEExclusao_UsamOIdDaRota_EExclusaoDevolve204()
    {
        var usuario = Guid.NewGuid();
        var id = Guid.NewGuid();
        var sender = new SenderFalso(r => r is AtualizarDocumentoRequest ? DtoFalso : MediatR.Unit.Value);
        var controller = Controller(sender, usuario);

        var edicao = await controller.Atualizar(id, new AtualizarDocumentoRequest { Titulo = "Ata", Tipo = "Ata", Conteudo = "x", Versao = VersaoValida }, default);
        var exclusao = await controller.Excluir(id, new ExcluirDocumentoRequest { Justificativa = "Duplicado", Versao = VersaoValida }, default);

        Assert.Same(DtoFalso, Assert.IsType<Microsoft.AspNetCore.Mvc.OkObjectResult>(edicao.Result).Value);
        Assert.IsType<Microsoft.AspNetCore.Mvc.NoContentResult>(exclusao);
        Assert.All(sender.Recebidos.Cast<ComandoSecretaria>(), r => Assert.Equal((id, usuario, "203.0.113.5"), (r.Id, r.UsuarioId, r.IpResponsavel)));
        Assert.Equal(2, sender.Recebidos.Count);
    }

    [Fact]
    public async Task Escritas_ValidamOCorpoAntesDeChegarAoBanco()
    {
        var (client, _) = await TestHelpers.CreateAuthenticatedClientForRoleAsync(factory, "SEC");

        var semChave = await client.PostAsJsonAsync(Rota, new { titulo = "Ata", tipo = "Ata", conteudo = "# Ata" });
        Assert.Equal(HttpStatusCode.BadRequest, semChave.StatusCode);
        Assert.Contains("Idempotency-Key", await semChave.Content.ReadAsStringAsync());

        var campoDesconhecido = new HttpRequestMessage(HttpMethod.Post, Rota)
        {
            Content = JsonContent.Create(new { titulo = "Ata", tipo = "Ata", conteudo = "# Ata", autorId = Guid.NewGuid() }),
        };
        campoDesconhecido.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString());
        Assert.Equal(HttpStatusCode.BadRequest, (await client.SendAsync(campoDesconhecido)).StatusCode);

        var semVersao = await client.PutAsJsonAsync($"{Rota}/{Guid.NewGuid()}", new { titulo = "Ata", tipo = "Ata", conteudo = "# Ata" });
        Assert.Equal(HttpStatusCode.BadRequest, semVersao.StatusCode);
        Assert.Contains("versao", await semVersao.Content.ReadAsStringAsync());

        var exclusao = new HttpRequestMessage(HttpMethod.Delete, $"{Rota}/{Guid.NewGuid()}") { Content = JsonContent.Create(new { versao = VersaoValida }) };
        var semJustificativa = await client.SendAsync(exclusao);
        Assert.Equal(HttpStatusCode.BadRequest, semJustificativa.StatusCode);
        Assert.Contains("justificativa", await semJustificativa.Content.ReadAsStringAsync());
    }
}
