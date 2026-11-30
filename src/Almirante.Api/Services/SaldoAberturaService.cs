using Almirante.Api.Data;
using Almirante.Api.Dtos;
using Almirante.Api.Entities;
using Almirante.Api.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace Almirante.Api.Services;

// Saldo de abertura do caixa (issue #239): registro único, que pode ser negativo e é corrigido no lugar, com justificativa. Registro e
// correções vão para tesouraria_saldo_abertura_historico pelo trigger, com o SESSION_CONTEXT (responsável, IP, ação e justificativa).
public sealed class SaldoAberturaService(AlmiranteDbContext db, TimeProvider clock, DataCivil dataCivil, ILogger<SaldoAberturaService> logger)
{
    public const string AcaoRegistro = "RegistroSaldoAbertura";
    public const string AcaoCorrecao = "CorrecaoSaldoAbertura";

    public async Task<SaldoAberturaDto?> ObterAsync(CancellationToken ct)
    {
        var saldo = await db.SaldosAberturaCaixa.AsNoTracking().SingleOrDefaultAsync(ct);
        if (saldo is null)
        {
            return null;
        }

        var pessoas = await AlmoxarifadoBanco.PessoasAsync(db, [saldo.RegistradoPorUsuarioId, saldo.AtualizadoPorUsuarioId], ct);
        return RegrasSaldoAbertura.Mapear(saldo, pessoas);
    }

    public async Task<IReadOnlyList<SaldoAberturaHistoricoDto>> HistoricoAsync(CancellationToken ct)
    {
        var linhas = await (
            from h in db.HistoricoSaldoAbertura.AsNoTracking()
            join u in db.Usuarios.AsNoTracking() on h.UsuarioResponsavelId equals u.Id
            orderby h.OcorridoEmUtc, h.Id
            select new { h, u.Nome }).ToListAsync(ct);
        return linhas.Select(l => new SaldoAberturaHistoricoDto(l.h.Id, l.h.Acao, l.h.Motivo, l.h.ValorAnterior, l.h.Valor,
            l.h.DataReferenciaAnterior, l.h.DataReferencia, new PessoaResumoDto(l.h.UsuarioResponsavelId, l.Nome),
            DateTime.SpecifyKind(l.h.OcorridoEmUtc, DateTimeKind.Utc))).ToList();
    }

    // Sem saldo registrado: cria (sem versao). Com saldo registrado: corrige (exige versao e justificativa). 409 quando a requisição não
    // corresponde ao estado atual (versao enviada sem saldo, saldo já registrado sem versao, ou versao desatualizada).
    public async Task<DefinicaoSaldoAberturaResultado> DefinirAsync(DefinirSaldoAberturaRequest r, CancellationToken ct)
    {
        var data = r.DataReferencia!.Value;
        if (data > dataCivil.Hoje())
        {
            throw ApiProblemException.Invalid("dataReferencia", "dataReferencia não pode ser futura.");
        }

        var justificativa = FormacaoBanco.Opcional(r.Justificativa);
        var existente = await db.SaldosAberturaCaixa.AsNoTracking().Select(s => (Guid?)s.Id).SingleOrDefaultAsync(ct);
        var acao = RegrasSaldoAbertura.Acao(existente is not null, r.Versao, justificativa);
        var criado = false;
        await FormacaoBanco.ExecutarAsync(db, logger, r.UsuarioId, r.IpResponsavel, acao, justificativa, async _ =>
        {
            // Trava a tabela inteira (registro único): duas definições simultâneas não criam dois saldos nem se sobrescrevem às cegas.
            await db.Database.ExecuteSqlAsync($"SELECT 1 FROM [dbo].[tesouraria_saldo_abertura] WITH (UPDLOCK, HOLDLOCK)", ct);
            var agora = clock.GetUtcNow().UtcDateTime;
            var saldo = await db.SaldosAberturaCaixa.SingleOrDefaultAsync(ct);
            RegrasSaldoAbertura.Acao(saldo is not null, r.Versao, justificativa);
            if (saldo is null)
            {
                db.SaldosAberturaCaixa.Add(new SaldoAberturaCaixa
                {
                    Id = Guid.NewGuid(), Valor = r.Valor!.Value, DataReferencia = data, RegistradoPorUsuarioId = r.UsuarioId, RegistradoEmUtc = agora,
                    AtualizadoPorUsuarioId = r.UsuarioId, AtualizadoEmUtc = agora,
                });
                criado = true;
            }
            else
            {
                FormacaoBanco.ConferirVersao(saldo.Versao, r.Versao);
                saldo.Valor = r.Valor!.Value;
                saldo.DataReferencia = data;
                saldo.AtualizadoPorUsuarioId = r.UsuarioId;
                saldo.AtualizadoEmUtc = agora;
            }

            await db.SaveChangesAsync(ct);
            return true;
        }, ApiProblemException.Conflict("Conflito de operação simultânea.", "Outra operação registrou o saldo de abertura. Consulte novamente."), ct);

        logger.LogInformation("Saldo de abertura {Acao} por {UsuarioId}.", criado ? "registrado" : "corrigido", r.UsuarioId);
        return new DefinicaoSaldoAberturaResultado((await ObterAsync(ct))!, criado);
    }
}

public static class RegrasSaldoAbertura
{
    // decimal(18,2): até 16 dígitos inteiros, positivo ou negativo.
    public const decimal ValorMaximo = 9_999_999_999_999_999.99m;

    public static bool ValorValido(decimal valor) => Math.Abs(valor) <= ValorMaximo && decimal.Round(valor, 2) == valor;

    public static string Acao(bool existe, string? versao, string? justificativa)
    {
        if (!existe && versao is not null)
        {
            throw ApiProblemException.Conflict("Saldo de abertura não registrado.",
                "Não há saldo de abertura para corrigir: envie o registro sem versao.");
        }

        if (existe && versao is null)
        {
            throw ApiProblemException.Conflict("Saldo de abertura já registrado.",
                "Para corrigir, consulte o saldo e envie versao e justificativa.");
        }

        if (existe && justificativa is null)
        {
            throw ApiProblemException.Invalid("justificativa", "justificativa é obrigatória para corrigir o saldo de abertura.");
        }

        return existe ? SaldoAberturaService.AcaoCorrecao : SaldoAberturaService.AcaoRegistro;
    }

    public static SaldoAberturaDto Mapear(SaldoAberturaCaixa saldo, IReadOnlyDictionary<Guid, PessoaResumoDto> pessoas) => new()
    {
        Valor = saldo.Valor, DataReferencia = saldo.DataReferencia,
        Registro = AlmoxarifadoBanco.Registro(pessoas, saldo.RegistradoPorUsuarioId, saldo.RegistradoEmUtc),
        UltimaAlteracao = AlmoxarifadoBanco.Registro(pessoas, saldo.AtualizadoPorUsuarioId, saldo.AtualizadoEmUtc),
        Versao = EventoRegras.VersaoParaTexto(saldo.Versao),
    };
}
