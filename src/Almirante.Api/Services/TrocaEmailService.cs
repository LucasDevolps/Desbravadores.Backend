using System.Data;
using Almirante.Api.Data;
using Almirante.Api.Dtos;
using Almirante.Api.Entities;
using Almirante.Api.Infrastructure;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace Almirante.Api.Services;

// Troca verificada do e-mail de login pelo titular (issue #196), conforme a recomendação da OWASP para quem só tem senha como fator:
// reautenticação na solicitação e confirmação dos dois endereços (o atual e o novo), com códigos de uso único, expiração e limite de
// tentativas. Sem entrega de e-mail disponível nada começa (503) e o endereço atual continua valendo. A troca efetiva é auditada em
// _usuarios_hist (trigger com SESSION_CONTEXT), sobe a SecurityVersion e revoga todas as sessões: o próximo login já usa o novo endereço.
public sealed class TrocaEmailService(AlmiranteDbContext db, ContasSenha contas, IEntregaConfirmacaoEmail entrega, TimeProvider clock,
    ILogger<TrocaEmailService> logger)
{
    public const string MotivoRevogacao = "troca-email";

    private enum Resultado { Concluida, Expirada, ContaAlterada, CodigoInvalido, Bloqueada, EnderecoEmUso }

    public async Task<TrocaEmailPendenteDto?> ObterAsync(Guid usuarioId, CancellationToken ct)
    {
        var agora = clock.GetUtcNow().UtcDateTime;
        var troca = await db.TrocasEmail.AsNoTracking()
            .SingleOrDefaultAsync(t => t.UsuarioId == usuarioId && t.Status == StatusTrocaEmail.Pendente && t.ExpiraEmUtc > agora, ct);
        return troca is null ? null : Dto(troca);
    }

    public async Task<TrocaEmailPendenteDto> SolicitarAsync(SolicitarTrocaEmailRequest r, CancellationToken ct)
    {
        if (!entrega.Disponivel)
        {
            throw EntregaIndisponivel();
        }

        contas.ExigirSqlServer();
        var agora = clock.GetUtcNow().UtcDateTime;
        var titular = await contas.CarregarSolicitanteAsync(r.Contexto, agora, ct);
        contas.ConfirmarSenhaSolicitante(titular, r.SenhaAtualSolicitante!);

        var novo = r.NovoEmail!.Trim();
        var normalizado = UsuariosService.NormalizarEmail(novo);
        if (!UsuariosService.EmailArmazenavel(normalizado))
        {
            throw ApiProblemException.Invalid("novoEmail", $"novoEmail deve ter até {UsuariosService.EmailMaximo} caracteres ASCII.");
        }

        if (normalizado == UsuariosService.NormalizarEmail(titular.Email))
        {
            throw ApiProblemException.Invalid("novoEmail", "novoEmail é igual ao e-mail atual.");
        }

        if (await db.Usuarios.AsNoTracking().AnyAsync(u => u.Id != titular.Id && u.EmailNormalizado == normalizado, ct))
        {
            throw EnderecoEmUso();
        }

        if (await db.TrocasEmail.AsNoTracking().CountAsync(t => t.UsuarioId == titular.Id && t.SolicitadaEmUtc > agora.AddHours(-1), ct)
            >= CodigosTrocaEmail.SolicitacoesPorHora)
        {
            throw new ApiProblemException(StatusCodes.Status429TooManyRequests, "Muitas solicitações de troca de e-mail.",
                $"Aguarde: são permitidas {CodigosTrocaEmail.SolicitacoesPorHora} solicitações por hora.");
        }

        var nome = await db.Usuarios.AsNoTracking().Where(u => u.Id == titular.Id).Select(u => u.Nome).SingleAsync(ct);
        var (codigoAtual, codigoNovo, sal) = (CodigosTrocaEmail.NovoCodigo(), CodigosTrocaEmail.NovoCodigo(), CodigosTrocaEmail.NovoSal());
        var troca = new TrocaEmail
        {
            Id = Guid.NewGuid(), UsuarioId = titular.Id, EmailNovo = novo, EmailNovoNormalizado = normalizado, Sal = sal,
            CodigoAtualHash = CodigosTrocaEmail.Hash(sal, codigoAtual), CodigoNovoHash = CodigosTrocaEmail.Hash(sal, codigoNovo),
            SecurityVersion = titular.SecurityVersion, IpSolicitacao = r.Contexto.Ip, SolicitadaEmUtc = agora,
            ExpiraEmUtc = agora.AddMinutes(CodigosTrocaEmail.ValidadeMinutos),
        };

        try
        {
            await SessaoAuditoria.ExecutarEmTransacaoAsync(db, logger, async _ =>
            {
                // Uma pendente por titular: a nova substitui a anterior.
                await db.TrocasEmail.Where(t => t.UsuarioId == titular.Id && t.Status == StatusTrocaEmail.Pendente)
                    .ExecuteUpdateAsync(s => s.SetProperty(t => t.Status, StatusTrocaEmail.Cancelada)
                        .SetProperty(t => t.EncerradaEmUtc, agora).SetProperty(t => t.MotivoEncerramento, "substituida"), ct);
                db.TrocasEmail.Add(troca);
                await db.SaveChangesAsync(ct);
                return true;
            }, ct);
        }
        catch (DbUpdateException ex) when (ex.InnerException is SqlException { Number: 2601 or 2627 })
        {
            throw ApiProblemException.Conflict("Outra solicitação em andamento.", "Outra solicitação de troca foi feita ao mesmo tempo; tente novamente.");
        }

        try
        {
            await entrega.EnviarAsync(new ConfirmacaoTrocaEmail(titular.Email, nome, EnderecoConfirmacao.Atual, codigoAtual, troca.ExpiraEmUtc), ct);
            await entrega.EnviarAsync(new ConfirmacaoTrocaEmail(novo, nome, EnderecoConfirmacao.Novo, codigoNovo, troca.ExpiraEmUtc), ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            await Encerrar(troca.Id, StatusTrocaEmail.Cancelada, "entrega-falhou", agora, CancellationToken.None);
            logger.LogWarning("Troca de e-mail {TrocaId} do usuário {UsuarioId} cancelada: falha na entrega dos códigos.", troca.Id, titular.Id);
            throw EntregaIndisponivel();
        }

        logger.LogInformation("Troca de e-mail {TrocaId} solicitada pelo usuário {UsuarioId}; códigos enviados aos dois endereços.", troca.Id, titular.Id);
        return Dto(troca);
    }

    public async Task ConfirmarAsync(ConfirmarTrocaEmailRequest r, CancellationToken ct)
    {
        contas.ExigirSqlServer();
        var agora = clock.GetUtcNow().UtcDateTime;
        var titular = await contas.CarregarSolicitanteAsync(r.Contexto, agora, ct);
        var restantes = 0;
        Resultado resultado;
        try
        {
            resultado = await SessaoAuditoria.ExecutarEmTransacaoAsync(db, logger, async sessao =>
            {
                var troca = await db.TrocasEmail
                    .FromSqlInterpolated($"SELECT * FROM [dbo].[Usuarios_trocas_email] WITH (UPDLOCK, ROWLOCK) WHERE [UsuarioId] = {titular.Id} AND [Status] = 1")
                    .SingleOrDefaultAsync(ct) ?? throw SemPendente();
                if (troca.ExpiraEmUtc <= agora)
                {
                    return await EncerrarAsync(troca, StatusTrocaEmail.Expirada, "expirada", Resultado.Expirada);
                }

                if (troca.SecurityVersion != titular.SecurityVersion)
                {
                    return await EncerrarAsync(troca, StatusTrocaEmail.Cancelada, "conta-alterada", Resultado.ContaAlterada);
                }

                // Os dois códigos são sempre conferidos, sem atalho: a resposta não revela qual deles errou.
                var atualConfere = CodigosTrocaEmail.Confere(troca.Sal, r.CodigoEmailAtual, troca.CodigoAtualHash);
                var novoConfere = CodigosTrocaEmail.Confere(troca.Sal, r.CodigoEmailNovo, troca.CodigoNovoHash);
                if (!(atualConfere & novoConfere))
                {
                    troca.Tentativas++;
                    restantes = CodigosTrocaEmail.TentativasMaximas - troca.Tentativas;
                    return restantes <= 0
                        ? await EncerrarAsync(troca, StatusTrocaEmail.Bloqueada, "tentativas-esgotadas", Resultado.Bloqueada)
                        : await SalvarAsync(Resultado.CodigoInvalido);
                }

                if (await db.Usuarios.AsNoTracking().AnyAsync(u => u.Id != titular.Id && u.EmailNormalizado == troca.EmailNovoNormalizado, ct))
                {
                    return await EncerrarAsync(troca, StatusTrocaEmail.Cancelada, "endereco-em-uso", Resultado.EnderecoEmUso);
                }

                await sessao.DefinirContextoAuditoriaAsync(titular.Id, r.Contexto.Ip, UsuarioHistorico.OperacaoUpdate, ct);
                var alterados = await db.Database.ExecuteSqlInterpolatedAsync(
                    $"""
                    UPDATE dbo.Usuarios SET Email = {Varchar("@email", troca.EmailNovo)}, EmailNormalizado = {Varchar("@emailNormalizado", troca.EmailNovoNormalizado)},
                        SecurityVersion = SecurityVersion + 1
                    WHERE Id = {titular.Id} AND Ativo = 1 AND SecurityVersion = {titular.SecurityVersion}
                    """, ct);
                if (alterados != 1)
                {
                    throw ContasSenha.Conflito();
                }

                await db.AuthSessions.Where(s => s.UsuarioId == titular.Id && s.RevokedAtUtc == null)
                    .ExecuteUpdateAsync(s => s.SetProperty(x => x.RevokedAtUtc, agora).SetProperty(x => x.RevocationReason, MotivoRevogacao), ct);
                return await EncerrarAsync(troca, StatusTrocaEmail.Concluida, "confirmada", Resultado.Concluida);
            }, ct);
        }
        catch (SqlException ex) when (ex.Number is 2601 or 2627)
        {
            throw EnderecoEmUso();
        }

        switch (resultado)
        {
            case Resultado.Concluida:
                logger.LogInformation("E-mail de login do usuário {UsuarioId} trocado pelo titular; sessões revogadas.", titular.Id);
                return;
            case Resultado.Expirada:
                throw new ApiProblemException(StatusCodes.Status400BadRequest, "Troca de e-mail expirada.",
                    "Os códigos venceram. Faça uma nova solicitação; o e-mail atual continua valendo.");
            case Resultado.ContaAlterada:
                throw new ApiProblemException(StatusCodes.Status400BadRequest, "Troca de e-mail invalidada.",
                    "A senha ou o e-mail da conta mudaram depois da solicitação. Faça uma nova solicitação.");
            case Resultado.Bloqueada:
                throw new ApiProblemException(StatusCodes.Status400BadRequest, "Tentativas esgotadas.",
                    "A solicitação foi cancelada depois de muitas tentativas erradas. Faça uma nova solicitação; o e-mail atual continua valendo.");
            case Resultado.EnderecoEmUso:
                throw EnderecoEmUso();
            default:
                throw new ApiProblemException(StatusCodes.Status400BadRequest, "Códigos inválidos.",
                    "Os códigos não conferem. Nenhum dado foi alterado.",
                    extensions: new Dictionary<string, object?> { ["tentativasRestantes"] = restantes });
        }

        async Task<Resultado> SalvarAsync(Resultado valor)
        {
            await db.SaveChangesAsync(ct);
            return valor;
        }

        async Task<Resultado> EncerrarAsync(TrocaEmail troca, StatusTrocaEmail status, string motivo, Resultado valor)
        {
            troca.Status = status;
            troca.EncerradaEmUtc = agora;
            troca.MotivoEncerramento = motivo;
            return await SalvarAsync(valor);
        }
    }

    public async Task<bool> CancelarAsync(Guid usuarioId, CancellationToken ct)
    {
        contas.ExigirSqlServer();
        var agora = clock.GetUtcNow().UtcDateTime;
        return await db.TrocasEmail.Where(t => t.UsuarioId == usuarioId && t.Status == StatusTrocaEmail.Pendente)
            .ExecuteUpdateAsync(s => s.SetProperty(t => t.Status, StatusTrocaEmail.Cancelada).SetProperty(t => t.EncerradaEmUtc, agora)
                .SetProperty(t => t.MotivoEncerramento, "cancelada-pelo-titular"), ct) > 0;
    }

    private Task Encerrar(Guid id, StatusTrocaEmail status, string motivo, DateTime agora, CancellationToken ct) =>
        db.TrocasEmail.Where(t => t.Id == id && t.Status == StatusTrocaEmail.Pendente)
            .ExecuteUpdateAsync(s => s.SetProperty(t => t.Status, status).SetProperty(t => t.EncerradaEmUtc, agora)
                .SetProperty(t => t.MotivoEncerramento, motivo), ct);

    public static TrocaEmailPendenteDto Dto(TrocaEmail troca) => new(CodigosTrocaEmail.Mascarar(troca.EmailNovo),
        DateTime.SpecifyKind(troca.SolicitadaEmUtc, DateTimeKind.Utc), DateTime.SpecifyKind(troca.ExpiraEmUtc, DateTimeKind.Utc),
        CodigosTrocaEmail.TentativasMaximas - troca.Tentativas);

    private static SqlParameter Varchar(string nome, string valor) =>
        new(nome, SqlDbType.VarChar, UsuariosService.EmailMaximo) { Value = valor };

    public static ApiProblemException EntregaIndisponivel() => new(StatusCodes.Status503ServiceUnavailable, "Entrega de e-mail indisponível.",
        "Não foi possível enviar os códigos de confirmação. O e-mail atual continua valendo; tente mais tarde ou peça a troca à Secretaria.");

    private static ApiProblemException EnderecoEmUso() => ApiProblemException.Conflict("E-mail já cadastrado.",
        "Existe outro usuário cadastrado com esse e-mail. O e-mail atual continua valendo.");

    private static ApiProblemException SemPendente() => ApiProblemException.NotFound("Nenhuma troca de e-mail pendente.",
        "Faça uma solicitação de troca antes de confirmar.");
}
