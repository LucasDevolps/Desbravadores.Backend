using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using Almirante.Api.Dtos;
using Almirante.Api.Entities;
using Almirante.Api.Security;
using Almirante.Api.Services;
using Almirante.Api.Validation.Usuarios;
using Microsoft.EntityFrameworkCore;
using static Almirante.Api.Tests.SenhasTestKit;

namespace Almirante.Api.Tests;

// Troca verificada do e-mail pelo titular (issue #196) sem SQL Server: códigos, validação, higiene e o 503 sem provedor de e-mail.
public sealed class TrocaEmailTests(AlmiranteApiFactory factory) : IClassFixture<AlmiranteApiFactory>
{
    private const string Rota = "/api/Me/Email/Solicitacao";
    private const string RotaConfirmacao = "/api/Me/Email/Confirmacao";

    [Fact]
    public void Codigo_TemSeisDigitos_EVariaEntreChamadas()
    {
        var codigos = Enumerable.Range(0, 50).Select(_ => CodigosTrocaEmail.NovoCodigo()).ToList();

        Assert.All(codigos, c => Assert.Matches("^[0-9]{6}$", c));
        Assert.True(codigos.Distinct().Count() > 40);
    }

    [Fact]
    public void Hash_ConfereSoOCodigoESalCertos()
    {
        var sal = CodigosTrocaEmail.NovoSal();
        var hash = CodigosTrocaEmail.Hash(sal, "012345");

        Assert.Equal((32, 64), (sal.Length, hash.Length));
        Assert.True(CodigosTrocaEmail.Confere(sal, "012345", hash));
        Assert.True(CodigosTrocaEmail.Confere(sal, " 012345 ", hash));
        Assert.False(CodigosTrocaEmail.Confere(sal, "012346", hash));
        Assert.False(CodigosTrocaEmail.Confere(CodigosTrocaEmail.NovoSal(), "012345", hash));
        Assert.NotEqual(hash, CodigosTrocaEmail.Hash(CodigosTrocaEmail.NovoSal(), "012345"));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("12345")]
    [InlineData("1234567")]
    [InlineData("12a456")]
    [InlineData("١٢٣٤٥٦")]
    public void Confere_RecusaCodigoForaDoFormato(string? codigo)
    {
        var sal = CodigosTrocaEmail.NovoSal();
        Assert.False(CodigosTrocaEmail.Confere(sal, codigo, CodigosTrocaEmail.Hash(sal, codigo ?? "")));
    }

    [Theory]
    [InlineData("fulano@clube.org", "fu***@clube.org")]
    [InlineData("ab@clube.org", "a***@clube.org")]
    [InlineData("a@clube.org", "a***@clube.org")]
    [InlineData("semarroba", "***")]
    [InlineData("@clube.org", "***")]
    public void Mascarar_MostraSoOComecoEODominio(string email, string esperado) => Assert.Equal(esperado, CodigosTrocaEmail.Mascarar(email));

    [Theory]
    [InlineData(null, "Senha", "novoEmail é obrigatório.")]
    [InlineData("sem-arroba", "Senha", "novoEmail em formato inválido.")]
    [InlineData("pessoa@clube.org", null, "senhaAtualSolicitante é obrigatória.")]
    [InlineData("pessoa@clube.org", "", "senhaAtualSolicitante é obrigatória.")]
    public void ValidadorSolicitacao_RecusaDadosInvalidos(string? email, string? senha, string mensagem)
    {
        var resultado = new SolicitarTrocaEmailRequestValidator().Validate(new SolicitarTrocaEmailRequest { NovoEmail = email, SenhaAtualSolicitante = senha });
        Assert.Contains(resultado.Errors, e => e.ErrorMessage == mensagem);
    }

    [Fact]
    public void ValidadorSolicitacao_RecusaEmailLongoDemais_EAceitaOValido()
    {
        var validador = new SolicitarTrocaEmailRequestValidator();
        var longo = new string('a', UsuariosService.EmailMaximo) + "@clube.org";

        Assert.False(validador.Validate(new SolicitarTrocaEmailRequest { NovoEmail = longo, SenhaAtualSolicitante = "x" }).IsValid);
        Assert.True(validador.Validate(new SolicitarTrocaEmailRequest { NovoEmail = " pessoa@clube.org ", SenhaAtualSolicitante = "x" }).IsValid);
    }

    [Theory]
    [InlineData("123456", "654321", true)]
    [InlineData(" 123456 ", "654321", true)]
    [InlineData("12345", "654321", false)]
    [InlineData("123456", "abcdef", false)]
    [InlineData(null, "654321", false)]
    [InlineData("123456", null, false)]
    public void ValidadorConfirmacao_ExigeSeisDigitosNosDoisCodigos(string? atual, string? novo, bool valido) =>
        Assert.Equal(valido, new ConfirmarTrocaEmailRequestValidator()
            .Validate(new ConfirmarTrocaEmailRequest { CodigoEmailAtual = atual, CodigoEmailNovo = novo }).IsValid);

    [Fact]
    public void ToString_NuncaMostraSenhaCodigoOuEndereco()
    {
        var textos = new[]
        {
            new SolicitarTrocaEmailRequest { NovoEmail = "segredo@clube.org", SenhaAtualSolicitante = "Senha-Secreta-1" }.ToString(),
            new ConfirmarTrocaEmailRequest { CodigoEmailAtual = "111111", CodigoEmailNovo = "222222" }.ToString(),
            new ConfirmacaoTrocaEmail("segredo@clube.org", "Fulano", EnderecoConfirmacao.Novo, "333333", DateTime.UtcNow).ToString(),
        };

        Assert.All(textos, t => Assert.Contains(ConteudoSensivelAttribute.MarcadorOmitido, t));
        Assert.All(textos, t => Assert.DoesNotContain("segredo", t));
        Assert.All(textos, t => Assert.DoesNotContain("Senha-Secreta", t));
        Assert.All(textos, t => Assert.DoesNotMatch("111111|222222|333333", t));
    }

    [Fact]
    public void Modelo_LevaCodigoEValidade_EExplicaOEnderecoAtual()
    {
        var expira = new DateTime(2026, 11, 30, 18, 5, 0, DateTimeKind.Utc);
        var atual = ModeloConfirmacaoTrocaEmail.Montar(new ConfirmacaoTrocaEmail("a@clube.org", "Ana", EnderecoConfirmacao.Atual, "123456", expira));
        var novo = ModeloConfirmacaoTrocaEmail.Montar(new ConfirmacaoTrocaEmail("b@clube.org", "Ana", EnderecoConfirmacao.Novo, "654321", expira));

        Assert.Contains("123456", atual.ToString());
        Assert.Contains("30/11/2026 às 18:05 UTC", atual.ToString());
        Assert.Contains("endereço atual", atual.ToString());
        Assert.Contains("novo e-mail", novo.ToString());
        Assert.Contains("654321", novo.ToString());
    }

    [Fact]
    public async Task EntregaPadrao_EstaIndisponivel_EFalhaAoEnviar()
    {
        var entrega = new EntregaEmailIndisponivel();

        Assert.False(entrega.Disponivel);
        await Assert.ThrowsAsync<EntregaEmailIndisponivelException>(() =>
            entrega.EnviarAsync(new ConfirmacaoTrocaEmail("a@clube.org", "Ana", EnderecoConfirmacao.Atual, "123456", DateTime.UtcNow), default));
    }

    [Fact]
    public void Auditoria_OmiteOsCamposDaTroca()
    {
        foreach (var campo in new[] { "novoEmail", "senhaAtualSolicitante", "codigoEmailAtual", "codigoEmailNovo", "emailNovo" })
        {
            Assert.Contains(SanitizadorAuditoriaHttp.Classificar(campo), new[] { CategoriaCampoAuditoria.Pessoal, CategoriaCampoAuditoria.Credencial });
        }
    }

    [Fact]
    public async Task Solicitar_SemProvedorDeEmail_503_ENadaEhCriado_EEmailAtualContinua()
    {
        var conta = await ContaAsync(factory, "DS");
        using var sessao = await LoginAsync(factory, conta);

        using var resposta = await sessao.Client.PostAsJsonAsync(Rota, new { novoEmail = $"novo-{Guid.NewGuid():N}@clube.org", senhaAtualSolicitante = conta.Senha });

        Assert.Equal(HttpStatusCode.ServiceUnavailable, resposta.StatusCode);
        AssertNoStore(resposta);
        Assert.Equal("Entrega de e-mail indisponível.", await TituloAsync(resposta));
        Assert.Equal(0, await TestHelpers.WithDbAsync(factory, db => db.TrocasEmail.CountAsync(t => t.UsuarioId == conta.Id)));
        Assert.Equal(conta.Email, await TestHelpers.WithDbAsync(factory, db => db.Usuarios.Where(u => u.Id == conta.Id).Select(u => u.Email).SingleAsync()));
        Assert.Equal(HttpStatusCode.OK, await LoginStatusAsync(factory, conta.Email, conta.Senha));
    }

    [Fact]
    public async Task Solicitar_SemCsrf_400_EComCorpoInvalido_400AntesDeQualquerEnvio()
    {
        var conta = await ContaAsync(factory, "DS");
        using var sessao = await LoginAsync(factory, conta);

        using var invalido = await sessao.Client.PostAsJsonAsync(Rota, new { novoEmail = "sem-arroba", senhaAtualSolicitante = conta.Senha });
        using var extra = await sessao.Client.PostAsJsonAsync(Rota, new { novoEmail = "a@clube.org", senhaAtualSolicitante = conta.Senha, usuarioId = Guid.NewGuid() });
        using var confirmacao = await sessao.Client.PostAsJsonAsync(RotaConfirmacao, new { codigoEmailAtual = "12", codigoEmailNovo = "x" });
        sessao.Client.DefaultRequestHeaders.Remove("X-CSRF-TOKEN");
        using var semCsrf = await sessao.Client.PostAsJsonAsync(Rota, new { novoEmail = "a@clube.org", senhaAtualSolicitante = conta.Senha });
        using var confirmacaoSemCsrf = await sessao.Client.PostAsJsonAsync(RotaConfirmacao, new { codigoEmailAtual = "123456", codigoEmailNovo = "654321" });

        Assert.Equal(
            [HttpStatusCode.BadRequest, HttpStatusCode.BadRequest, HttpStatusCode.BadRequest, HttpStatusCode.BadRequest, HttpStatusCode.BadRequest],
            new[] { invalido.StatusCode, extra.StatusCode, confirmacao.StatusCode, semCsrf.StatusCode, confirmacaoSemCsrf.StatusCode });
        Assert.DoesNotContain(conta.Senha, await invalido.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Obter_SemTroca_404_EComTrocaPendente_MostraEnderecoMascarado()
    {
        var conta = await ContaAsync(factory, "DS");
        using var sessao = await LoginAsync(factory, conta);
        Assert.Equal(HttpStatusCode.NotFound, (await sessao.Client.GetAsync(Rota)).StatusCode);

        var agora = DateTime.UtcNow;
        await TestHelpers.WithDbAsync(factory, async db =>
        {
            db.TrocasEmail.Add(Troca(conta.Id, "fulano.novo@clube.org", agora, agora.AddMinutes(10), tentativas: 2));
            db.TrocasEmail.Add(Troca(conta.Id, "vencida@clube.org", agora.AddHours(-1), agora.AddMinutes(-1), status: StatusTrocaEmail.Expirada));
            return await db.SaveChangesAsync();
        });

        using var resposta = await sessao.Client.GetAsync(Rota);
        var json = JsonNode.Parse(await resposta.Content.ReadAsStringAsync())!.AsObject();

        Assert.Equal(HttpStatusCode.OK, resposta.StatusCode);
        Assert.Equal(["emailNovo", "solicitadaEmUtc", "expiraEmUtc", "tentativasRestantes"], json.Select(p => p.Key));
        Assert.Equal(("fu***@clube.org", CodigosTrocaEmail.TentativasMaximas - 2), ((string)json["emailNovo"]!, (int)json["tentativasRestantes"]!));
        Assert.DoesNotContain("fulano.novo", json.ToJsonString());
    }

    [Fact]
    public async Task Obter_TrocaVencidaOuDeOutroUsuario_404()
    {
        var conta = await ContaAsync(factory, "DS");
        var outra = await ContaAsync(factory, "DS");
        using var sessao = await LoginAsync(factory, conta);
        var agora = DateTime.UtcNow;
        await TestHelpers.WithDbAsync(factory, async db =>
        {
            db.TrocasEmail.Add(Troca(conta.Id, "vencida@clube.org", agora.AddHours(-1), agora.AddSeconds(-1)));
            db.TrocasEmail.Add(Troca(outra.Id, "alheia@clube.org", agora, agora.AddMinutes(10)));
            return await db.SaveChangesAsync();
        });

        Assert.Equal(HttpStatusCode.NotFound, (await sessao.Client.GetAsync(Rota)).StatusCode);
    }

    internal static TrocaEmail Troca(Guid usuarioId, string email, DateTime solicitada, DateTime expira, int tentativas = 0,
        StatusTrocaEmail status = StatusTrocaEmail.Pendente)
    {
        var sal = CodigosTrocaEmail.NovoSal();
        return new TrocaEmail
        {
            Id = Guid.NewGuid(), UsuarioId = usuarioId, EmailNovo = email, EmailNovoNormalizado = UsuariosService.NormalizarEmail(email), Sal = sal,
            CodigoAtualHash = CodigosTrocaEmail.Hash(sal, "111111"), CodigoNovoHash = CodigosTrocaEmail.Hash(sal, "222222"), Tentativas = tentativas,
            Status = status, SecurityVersion = 0, IpSolicitacao = "127.0.0.1", SolicitadaEmUtc = solicitada, ExpiraEmUtc = expira,
            Versao = [],
        };
    }
}
