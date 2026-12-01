using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Almirante.Api.Data;
using Almirante.Api.Entities;
using Almirante.Api.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using static Almirante.Api.Tests.SenhasTestKit;

namespace Almirante.Api.Tests;

// Troca verificada do e-mail pelo titular (issue #196) contra SQL Server real, com uma entrega de e-mail falsa que guarda os códigos.
[Trait("Category", "RequiresSqlServer")]
public sealed class TrocaEmailSqlServerTests : IAsyncLifetime
{
    private const string Rota = "/api/Me/Email/Solicitacao";
    private const string RotaConfirmacao = "/api/Me/Email/Confirmacao";

    private readonly EntregaFalsa _entrega = new();
    private SqlServerApiFactory _factory = null!;

    public Task InitializeAsync()
    {
        _factory = new SqlServerApiFactory(SemLimites(), configureServices: s =>
        {
            s.RemoveAll<IEntregaConfirmacaoEmail>();
            s.AddSingleton<IEntregaConfirmacaoEmail>(_entrega);
        });
        _ = _factory.Server;
        return Task.CompletedTask;
    }

    public Task DisposeAsync()
    {
        _factory.Dispose();
        return Task.CompletedTask;
    }

    private Task<T> Db<T>(Func<AlmiranteDbContext, Task<T>> acao) => TestHelpers.WithDbAsync(_factory, acao);

    private static string NovoEmail() => $"troca-{Guid.NewGuid():N}@clube.org";

    private static Task<HttpResponseMessage> SolicitarAsync(Sessao sessao, string novoEmail, string? senha = null) =>
        sessao.Client.PostAsJsonAsync(Rota, new { novoEmail, senhaAtualSolicitante = senha ?? sessao.Conta.Senha });

    private static Task<HttpResponseMessage> ConfirmarAsync(Sessao sessao, string atual, string novo) =>
        sessao.Client.PostAsJsonAsync(RotaConfirmacao, new { codigoEmailAtual = atual, codigoEmailNovo = novo });

    private (string Atual, string Novo) Codigos(Conta conta, string novoEmail) =>
        (_entrega.Ultimo(conta.Email, EnderecoConfirmacao.Atual).Codigo, _entrega.Ultimo(novoEmail, EnderecoConfirmacao.Novo).Codigo);

    private Task<List<TrocaEmail>> TrocasAsync(Guid usuarioId) =>
        Db(db => db.TrocasEmail.AsNoTracking().Where(t => t.UsuarioId == usuarioId).OrderBy(t => t.SolicitadaEmUtc).ToListAsync());

    [Fact]
    public async Task FluxoCompleto_TrocaOEmail_AuditaRevogaSessoes_EProximoLoginUsaONovo()
    {
        var conta = await ContaAsync(_factory, "DS");
        using var sessao = await LoginAsync(_factory, conta, ip: "203.0.113.20");
        using var outra = await LoginAsync(_factory, conta);
        var antes = await EstadoAsync(_factory, conta.Id);
        var novo = NovoEmail();

        using var solicitada = await SolicitarAsync(sessao, $"  {novo.ToUpperInvariant()}  ");
        Assert.Equal(HttpStatusCode.Accepted, solicitada.StatusCode);
        AssertNoStore(solicitada);
        var dto = JsonDocument.Parse(await solicitada.Content.ReadAsStringAsync()).RootElement;
        Assert.Equal(CodigosTrocaEmail.TentativasMaximas, dto.GetProperty("tentativasRestantes").GetInt32());
        Assert.DoesNotContain(novo.ToUpperInvariant(), dto.GetRawText());

        Assert.Equal([EnderecoConfirmacao.Atual, EnderecoConfirmacao.Novo], _entrega.Para(conta.Email, novo.ToUpperInvariant()).Select(c => c.Endereco));
        var (codigoAtual, codigoNovo) = Codigos(conta, novo.ToUpperInvariant());
        Assert.NotEqual(codigoAtual, codigoNovo);
        var pendente = Assert.Single(await TrocasAsync(conta.Id));
        Assert.DoesNotContain(codigoAtual, pendente.CodigoAtualHash + pendente.CodigoNovoHash);
        Assert.Equal(HttpStatusCode.OK, (await sessao.Client.GetAsync(Rota)).StatusCode);

        using var confirmada = await ConfirmarAsync(sessao, codigoAtual, codigoNovo);

        Assert.Equal(HttpStatusCode.NoContent, confirmada.StatusCode);
        Assert.Contains(confirmada.Headers.GetValues("Set-Cookie"), c => c.StartsWith(RefreshCookie + "=;", StringComparison.Ordinal));
        Assert.Equal(HttpStatusCode.Unauthorized, await MeAsync(_factory, sessao.AccessToken));
        Assert.Equal(HttpStatusCode.Unauthorized, await MeAsync(_factory, outra.AccessToken));
        Assert.Equal(HttpStatusCode.Unauthorized, await RefreshComCookieAsync(_factory, outra.Refresh));
        Assert.Equal(HttpStatusCode.Unauthorized, await LoginStatusAsync(_factory, conta.Email, conta.Senha));
        Assert.Equal(HttpStatusCode.OK, await LoginStatusAsync(_factory, novo, conta.Senha));

        var usuario = await Db(db => db.Usuarios.AsNoTracking().SingleAsync(u => u.Id == conta.Id));
        Assert.Equal((novo.ToUpperInvariant(), novo.ToUpperInvariant(), antes.SecurityVersion + 1), (usuario.Email, usuario.EmailNormalizado, usuario.SecurityVersion));
        var historico = Assert.Single(await Db(db => db.UsuariosHistorico.AsNoTracking().Where(h => h.UsuarioId == conta.Id).ToListAsync()));
        Assert.Equal((UsuarioHistorico.OperacaoUpdate, conta.Email, "203.0.113.20"), (historico.TipoOperacao, historico.Email, historico.IpResponsavel));
        var concluida = Assert.Single(await TrocasAsync(conta.Id));
        Assert.Equal((StatusTrocaEmail.Concluida, "confirmada"), (concluida.Status, concluida.MotivoEncerramento));
        Assert.Contains(await Db(db => db.AuthSessions.AsNoTracking().Where(s => s.UsuarioId == conta.Id).Select(s => s.RevocationReason).ToListAsync()),
            m => m == TrocaEmailService.MotivoRevogacao);
    }

    [Fact]
    public async Task CodigosErrados_ContamTentativas_ENaQuintaBloqueiam_SemTrocarOEmail()
    {
        var conta = await ContaAsync(_factory, "DS");
        using var sessao = await LoginAsync(_factory, conta);
        var novo = NovoEmail();
        Assert.Equal(HttpStatusCode.Accepted, (await SolicitarAsync(sessao, novo)).StatusCode);
        var (atual, codigoNovo) = Codigos(conta, novo);
        var errado = atual == "000000" ? "000001" : "000000";

        using var soUmCerto = await ConfirmarAsync(sessao, atual, errado);
        Assert.Equal(HttpStatusCode.BadRequest, soUmCerto.StatusCode);
        Assert.Equal(CodigosTrocaEmail.TentativasMaximas - 1, JsonDocument.Parse(await soUmCerto.Content.ReadAsStringAsync()).RootElement.GetProperty("tentativasRestantes").GetInt32());
        Assert.Equal(HttpStatusCode.BadRequest, (await ConfirmarAsync(sessao, errado, codigoNovo)).StatusCode);
        for (var i = 0; i < CodigosTrocaEmail.TentativasMaximas - 3; i++)
        {
            Assert.Equal(HttpStatusCode.BadRequest, (await ConfirmarAsync(sessao, errado, errado)).StatusCode);
        }

        using var ultima = await ConfirmarAsync(sessao, errado, errado);
        Assert.Equal("Tentativas esgotadas.", await TituloAsync(ultima));
        Assert.Equal(HttpStatusCode.NotFound, (await ConfirmarAsync(sessao, atual, codigoNovo)).StatusCode);
        var bloqueada = Assert.Single(await TrocasAsync(conta.Id));
        Assert.Equal((StatusTrocaEmail.Bloqueada, CodigosTrocaEmail.TentativasMaximas), (bloqueada.Status, bloqueada.Tentativas));
        Assert.Equal(conta.Email, await Db(db => db.Usuarios.Where(u => u.Id == conta.Id).Select(u => u.Email).SingleAsync()));
        Assert.Equal(HttpStatusCode.OK, await MeAsync(_factory, sessao.AccessToken));
    }

    [Fact]
    public async Task Solicitar_Recusas_SenhaErrada_MesmoEmail_EmailDeOutro_ENadaEhEnviado()
    {
        var conta = await ContaAsync(_factory, "DS");
        var outra = await ContaAsync(_factory, "DS");
        using var sessao = await LoginAsync(_factory, conta);

        using var senhaErrada = await SolicitarAsync(sessao, NovoEmail(), "Senha-Errada-123");
        using var mesmo = await SolicitarAsync(sessao, conta.Email.ToUpperInvariant());
        using var deOutro = await SolicitarAsync(sessao, outra.Email);

        Assert.Equal((HttpStatusCode.BadRequest, HttpStatusCode.BadRequest, HttpStatusCode.Conflict), (senhaErrada.StatusCode, mesmo.StatusCode, deOutro.StatusCode));
        Assert.Empty(await TrocasAsync(conta.Id));
        Assert.Empty(_entrega.Para(conta.Email));
    }

    [Fact]
    public async Task NovaSolicitacao_SubstituiAPendente_ENaQuartaDaHora429()
    {
        var conta = await ContaAsync(_factory, "DS");
        using var sessao = await LoginAsync(_factory, conta);
        var primeiro = NovoEmail();
        Assert.Equal(HttpStatusCode.Accepted, (await SolicitarAsync(sessao, primeiro)).StatusCode);
        var codigosAntigos = Codigos(conta, primeiro);
        Assert.Equal(HttpStatusCode.Accepted, (await SolicitarAsync(sessao, NovoEmail())).StatusCode);
        Assert.Equal(HttpStatusCode.Accepted, (await SolicitarAsync(sessao, NovoEmail())).StatusCode);

        using var excesso = await SolicitarAsync(sessao, NovoEmail());

        Assert.Equal(HttpStatusCode.TooManyRequests, excesso.StatusCode);
        var trocas = await TrocasAsync(conta.Id);
        Assert.Equal([StatusTrocaEmail.Cancelada, StatusTrocaEmail.Cancelada, StatusTrocaEmail.Pendente], trocas.Select(t => t.Status));
        Assert.All(trocas.Take(2), t => Assert.Equal("substituida", t.MotivoEncerramento));
        Assert.Equal(HttpStatusCode.BadRequest, (await ConfirmarAsync(sessao, codigosAntigos.Atual, codigosAntigos.Novo)).StatusCode);
    }

    [Fact]
    public async Task FalhaNaEntrega_503_ECancelaASolicitacao()
    {
        var conta = await ContaAsync(_factory, "DS");
        using var sessao = await LoginAsync(_factory, conta);
        var novo = NovoEmail();
        _entrega.FalharPara(novo);

        using var resposta = await SolicitarAsync(sessao, novo);

        Assert.Equal(HttpStatusCode.ServiceUnavailable, resposta.StatusCode);
        var troca = Assert.Single(await TrocasAsync(conta.Id));
        Assert.Equal((StatusTrocaEmail.Cancelada, "entrega-falhou"), (troca.Status, troca.MotivoEncerramento));
        Assert.Equal(HttpStatusCode.NotFound, (await sessao.Client.GetAsync(Rota)).StatusCode);
    }

    [Fact]
    public async Task Cancelar_204_DepoisNaoHaPendente_EConfirmar404()
    {
        var conta = await ContaAsync(_factory, "DS");
        using var sessao = await LoginAsync(_factory, conta);
        var novo = NovoEmail();
        Assert.Equal(HttpStatusCode.Accepted, (await SolicitarAsync(sessao, novo)).StatusCode);
        var (atual, codigoNovo) = Codigos(conta, novo);

        Assert.Equal(HttpStatusCode.NoContent, (await sessao.Client.DeleteAsync(Rota)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await sessao.Client.DeleteAsync(Rota)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await ConfirmarAsync(sessao, atual, codigoNovo)).StatusCode);
        var cancelada = Assert.Single(await TrocasAsync(conta.Id));
        Assert.Equal((StatusTrocaEmail.Cancelada, "cancelada-pelo-titular"), (cancelada.Status, cancelada.MotivoEncerramento));
    }

    [Fact]
    public async Task Confirmar_Vencida_ContaAlterada_OuEnderecoTomado_NaoTroca()
    {
        var conta = await ContaAsync(_factory, "DS");
        var outra = await ContaAsync(_factory, "CONS");
        using var sessao = await LoginAsync(_factory, conta);

        var vencida = NovoEmail();
        Assert.Equal(HttpStatusCode.Accepted, (await SolicitarAsync(sessao, vencida)).StatusCode);
        var codigos = Codigos(conta, vencida);
        await Db(db => db.TrocasEmail.Where(t => t.UsuarioId == conta.Id && t.Status == StatusTrocaEmail.Pendente)
            .ExecuteUpdateAsync(s => s.SetProperty(t => t.ExpiraEmUtc, DateTime.UtcNow.AddSeconds(-1))));
        using var expirada = await ConfirmarAsync(sessao, codigos.Atual, codigos.Novo);
        Assert.Equal((HttpStatusCode.BadRequest, "Troca de e-mail expirada."), (expirada.StatusCode, await TituloAsync(expirada)));

        var alterada = NovoEmail();
        Assert.Equal(HttpStatusCode.Accepted, (await SolicitarAsync(sessao, alterada)).StatusCode);
        codigos = Codigos(conta, alterada);
        await Db(db => db.TrocasEmail.Where(t => t.UsuarioId == conta.Id && t.Status == StatusTrocaEmail.Pendente)
            .ExecuteUpdateAsync(s => s.SetProperty(t => t.SecurityVersion, t => t.SecurityVersion - 1)));
        using var contaAlterada = await ConfirmarAsync(sessao, codigos.Atual, codigos.Novo);
        Assert.Equal((HttpStatusCode.BadRequest, "Troca de e-mail invalidada."), (contaAlterada.StatusCode, await TituloAsync(contaAlterada)));

        var tomado = NovoEmail();
        Assert.Equal(HttpStatusCode.Accepted, (await SolicitarAsync(sessao, tomado)).StatusCode);
        codigos = Codigos(conta, tomado);
        await Db(async db =>
        {
            var u = await db.Usuarios.SingleAsync(x => x.Id == outra.Id);
            u.Email = tomado;
            u.EmailNormalizado = tomado.ToUpperInvariant();
            return await db.SaveChangesAsync();
        });
        using var emUso = await ConfirmarAsync(sessao, codigos.Atual, codigos.Novo);
        Assert.Equal(HttpStatusCode.Conflict, emUso.StatusCode);

        Assert.Equal(conta.Email, await Db(db => db.Usuarios.Where(u => u.Id == conta.Id).Select(u => u.Email).SingleAsync()));
        Assert.Equal(["expirada", "conta-alterada", "endereco-em-uso"], (await TrocasAsync(conta.Id)).Select(t => t.MotivoEncerramento));
    }

    private sealed class EntregaFalsa : IEntregaConfirmacaoEmail
    {
        private readonly ConcurrentQueue<ConfirmacaoTrocaEmail> _enviados = new();
        private readonly ConcurrentDictionary<string, bool> _falhas = new(StringComparer.OrdinalIgnoreCase);

        public bool Disponivel => true;

        public void FalharPara(string email) => _falhas[email] = true;

        public IEnumerable<ConfirmacaoTrocaEmail> Para(params string[] emails) =>
            _enviados.Where(c => emails.Contains(c.Destinatario, StringComparer.OrdinalIgnoreCase));

        public ConfirmacaoTrocaEmail Ultimo(string email, EnderecoConfirmacao endereco) =>
            Para(email).Last(c => c.Endereco == endereco);

        public Task EnviarAsync(ConfirmacaoTrocaEmail confirmacao, CancellationToken ct)
        {
            if (_falhas.ContainsKey(confirmacao.Destinatario))
            {
                throw new InvalidOperationException("Provedor recusou o envio.");
            }

            _enviados.Enqueue(confirmacao);
            return Task.CompletedTask;
        }
    }
}
