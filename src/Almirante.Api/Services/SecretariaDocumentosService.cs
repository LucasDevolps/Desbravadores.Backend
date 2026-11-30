using Almirante.Api.Data;
using Almirante.Api.Dtos;
using Almirante.Api.Entities;
using Almirante.Api.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace Almirante.Api.Services;

// Acervo de documentos da Secretaria (issue #228). As escritas rodam numa transação auditada: o SESSION_CONTEXT (responsável, IP, ação e
// justificativa) é lido pelo trigger que grava secretaria_documentos_historico, sem o texto do documento. O texto também não vai para os logs.
public sealed class SecretariaDocumentosService(AlmiranteDbContext db, TimeProvider clock, ILogger<SecretariaDocumentosService> logger)
{
    private sealed record Operacao(Guid Id, string RequestHash, bool Excluido);

    public async Task<PaginaDto<DocumentoResumoDto>> ListarAsync(ListarDocumentosQuery f, CancellationToken ct)
    {
        var consulta = db.DocumentosSecretaria.AsNoTracking().Where(d => !d.Excluido);
        if (FormacaoBanco.Opcional(f.Busca) is { } busca)
        {
            consulta = consulta.Where(d => d.Titulo.Contains(busca));
        }

        if (FormacaoBanco.Opcional(f.Tipo) is { } tipo)
        {
            consulta = consulta.Where(d => d.Tipo == tipo);
        }

        var total = await consulta.CountAsync(ct);
        var pagina = await consulta
            .OrderByDescending(d => d.AtualizadoEmUtc).ThenBy(d => d.Id)
            .Skip((f.Page - 1) * f.PageSize).Take(f.PageSize)
            .Select(d => new DocumentoSecretaria
            {
                Id = d.Id, Titulo = d.Titulo, Tipo = d.Tipo, CriadoPorUsuarioId = d.CriadoPorUsuarioId, CriadoEmUtc = d.CriadoEmUtc,
                AtualizadoEmUtc = d.AtualizadoEmUtc, Versao = d.Versao, EstruturaConteudo = d.EstruturaConteudo,
            })
            .ToListAsync(ct);
        var pessoas = await AlmoxarifadoBanco.PessoasAsync(db, pagina.Select(d => (Guid?)d.CriadoPorUsuarioId), ct);

        // Documentos gravados antes da #231 não têm a estrutura: só para eles o conteúdo é lido e avaliado.
        var semEstrutura = pagina.Where(d => d.EstruturaConteudo is null).Select(d => d.Id).ToList();
        var calculadas = semEstrutura.Count == 0
            ? []
            : (await db.DocumentosSecretaria.AsNoTracking().Where(d => semEstrutura.Contains(d.Id)).Select(d => new { d.Id, d.Conteudo }).ToListAsync(ct))
                .ToDictionary(d => d.Id, d => Secretaria.DocumentoMarkdown.Estrutura(d.Conteudo));
        var itens = pagina.Select(d => RegrasSecretaria.Resumo(d, AlmoxarifadoBanco.Pessoa(pessoas, d.CriadoPorUsuarioId),
            d.EstruturaConteudo is { } e ? (Secretaria.EstruturaDocumento)e : calculadas[d.Id])).ToList();
        return FormacaoMapping.Pagina(itens, total, f.Page, f.PageSize);
    }

    // Issue #231: baixa a última versão salva no formato pedido. null = documento inexistente ou excluído (404).
    public async Task<Secretaria.ArquivoExportado?> ExportarAsync(Guid id, string? formato, CancellationToken ct)
    {
        var pedido = Secretaria.ExportadorDocumento.Normalizar(formato);
        if (pedido is null)
        {
            throw new ApiProblemException(StatusCodes.Status400BadRequest, "Formato de exportação desconhecido.",
                "Use pdf, md, docx ou xlsx, conforme os formatosExportacao do documento.",
                new Dictionary<string, string[]> { ["formato"] = ["formato deve ser pdf, md, docx ou xlsx."] },
                new Dictionary<string, object?> { ["formatosValidos"] = Secretaria.ExportadorDocumento.Todos });
        }

        var documento = await db.DocumentosSecretaria.AsNoTracking().SingleOrDefaultAsync(d => d.Id == id && !d.Excluido, ct);
        if (documento is null)
        {
            return null;
        }

        var permitidos = Secretaria.ExportadorDocumento.Formatos(RegrasSecretaria.Estrutura(documento));
        if (!permitidos.Contains(pedido))
        {
            throw new ApiProblemException(StatusCodes.Status400BadRequest, "Formato incompatível com o documento.",
                pedido == Secretaria.ExportadorDocumento.Xlsx
                    ? "XLSX só para documentos formados por tabelas; este documento tem texto."
                    : "DOCX só para documentos com texto; este documento é formado por tabelas.",
                new Dictionary<string, string[]> { ["formato"] = [$"formato deve ser um destes: {string.Join(", ", permitidos)}."] },
                new Dictionary<string, object?> { ["formatosExportacao"] = permitidos });
        }

        logger.LogInformation("Documento {DocumentoId} exportado em {Formato}.", id, pedido);
        return Secretaria.ExportadorDocumento.Exportar(documento.Titulo, documento.Conteudo, pedido);
    }

    public async Task<DocumentoDto?> ObterAsync(Guid id, CancellationToken ct)
    {
        var documento = await db.DocumentosSecretaria.AsNoTracking().SingleOrDefaultAsync(d => d.Id == id && !d.Excluido, ct);
        if (documento is null)
        {
            return null;
        }

        var pessoas = await AlmoxarifadoBanco.PessoasAsync(db, [documento.CriadoPorUsuarioId], ct);
        return RegrasSecretaria.Detalhe(documento, AlmoxarifadoBanco.Pessoa(pessoas, documento.CriadoPorUsuarioId));
    }

    // Criação idempotente (usuário + Idempotency-Key): repetir a mesma requisição devolve o documento original (Criado = false) sem duplicar;
    // a mesma chave com outro conteúdo recebe 409.
    public async Task<CriacaoDocumentoResultado> CriarAsync(CriarDocumentoRequest r, CancellationToken ct)
    {
        var chave = EventoRegras.NormalizarIdempotencyKey(r.IdempotencyKey)!;
        var (titulo, tipo, conteudo) = RegrasSecretaria.Normalizar(r);
        var hash = RegrasSecretaria.Hash(titulo, tipo, conteudo);
        if (await LerOperacaoAsync(r.UsuarioId, chave, ct) is { } existente)
        {
            return await ReplayAsync(existente, hash, ct);
        }

        var id = Guid.NewGuid();
        var simultaneo = ApiProblemException.Conflict("Conflito de operação simultânea.",
            "Outra requisição usou a mesma Idempotency-Key ao mesmo tempo; consulte o acervo novamente.");
        try
        {
            await ExecutarAsync(r, RegrasSecretaria.AcaoCriacao, null, async agora =>
            {
                db.DocumentosSecretaria.Add(new DocumentoSecretaria
                {
                    Id = id, Titulo = titulo, Tipo = tipo, Conteudo = conteudo, CriadoPorUsuarioId = r.UsuarioId, CriadoEmUtc = agora,
                    EstruturaConteudo = (int)Secretaria.DocumentoMarkdown.Estrutura(conteudo),
                    AtualizadoPorUsuarioId = r.UsuarioId, AtualizadoEmUtc = agora, IdempotencyKey = chave, RequestHash = hash,
                });
                await db.SaveChangesAsync(ct);
            }, ct, simultaneo);
        }
        catch (ApiProblemException ex) when (ReferenceEquals(ex, simultaneo))
        {
            db.ChangeTracker.Clear();
            if (await LerOperacaoAsync(r.UsuarioId, chave, ct) is { } concorrente)
            {
                return await ReplayAsync(concorrente, hash, ct);
            }

            throw;
        }

        logger.LogInformation("Documento {DocumentoId} criado na Secretaria por {UsuarioId}.", id, r.UsuarioId);
        return new CriacaoDocumentoResultado(await ObterOuNaoEncontradoAsync(id, ct), true);
    }

    // Substitui título, tipo e conteúdo, preservando o ID, a autoria e a data de criação. Exige a versão consultada (409 se mudou).
    public async Task<DocumentoDto> AtualizarAsync(AtualizarDocumentoRequest r, CancellationToken ct)
    {
        var (titulo, tipo, conteudo) = RegrasSecretaria.Normalizar(r);
        await ExecutarAsync(r, RegrasSecretaria.AcaoAlteracao, null, async agora =>
        {
            var documento = await TravadoAsync(r.Id, ct);
            FormacaoBanco.ConferirVersao(documento.Versao, r.Versao);
            documento.Titulo = titulo;
            documento.Tipo = tipo;
            documento.Conteudo = conteudo;
            documento.EstruturaConteudo = (int)Secretaria.DocumentoMarkdown.Estrutura(conteudo);
            Tocar(documento, r.UsuarioId, agora);
            await db.SaveChangesAsync(ct);
        }, ct);

        logger.LogInformation("Documento {DocumentoId} alterado na Secretaria por {UsuarioId}.", r.Id, r.UsuarioId);
        return await ObterOuNaoEncontradoAsync(r.Id, ct);
    }

    // Exclusão lógica com justificativa: o registro e o histórico ficam, mas lista, detalhe e exportação deixam de oferecê-lo.
    public async Task ExcluirAsync(ExcluirDocumentoRequest r, CancellationToken ct)
    {
        var justificativa = r.Justificativa!.Trim();
        await ExecutarAsync(r, RegrasSecretaria.AcaoExclusao, justificativa, async agora =>
        {
            var documento = await TravadoAsync(r.Id, ct);
            FormacaoBanco.ConferirVersao(documento.Versao, r.Versao);
            documento.Excluido = true;
            documento.MotivoExclusao = justificativa;
            documento.ExcluidoPorUsuarioId = r.UsuarioId;
            documento.ExcluidoEmUtc = agora;
            Tocar(documento, r.UsuarioId, agora);
            await db.SaveChangesAsync(ct);
        }, ct);

        logger.LogInformation("Documento {DocumentoId} excluído na Secretaria por {UsuarioId}.", r.Id, r.UsuarioId);
    }

    private async Task<CriacaoDocumentoResultado> ReplayAsync(Operacao operacao, string hash, CancellationToken ct)
    {
        if (!string.Equals(operacao.RequestHash, hash, StringComparison.Ordinal))
        {
            throw ApiProblemException.Conflict("Chave de idempotência já usada com dados diferentes.",
                "O header Idempotency-Key informado já criou outro documento; use uma nova chave para um novo documento.");
        }

        if (operacao.Excluido)
        {
            throw ApiProblemException.Conflict("Documento excluído.",
                "O documento criado com esta Idempotency-Key foi excluído; use uma nova chave para criar outro.");
        }

        return new CriacaoDocumentoResultado(await ObterOuNaoEncontradoAsync(operacao.Id, ct), false);
    }

    private Task<Operacao?> LerOperacaoAsync(Guid usuarioId, string chave, CancellationToken ct) =>
        db.DocumentosSecretaria.AsNoTracking()
            .Where(d => d.CriadoPorUsuarioId == usuarioId && d.IdempotencyKey == chave)
            .Select(d => new Operacao(d.Id, d.RequestHash, d.Excluido))
            .SingleOrDefaultAsync(ct);

    private async Task<DocumentoDto> ObterOuNaoEncontradoAsync(Guid id, CancellationToken ct) =>
        await ObterAsync(id, ct) ?? throw ApiProblemException.NotFound("Documento não encontrado.");

    // Serializa as escritas no mesmo documento até o fim da transação; a versão é conferida com o estado travado.
    private async Task<DocumentoSecretaria> TravadoAsync(Guid id, CancellationToken ct)
    {
        await db.Database.ExecuteSqlAsync($"SELECT 1 FROM [dbo].[secretaria_documentos] WITH (UPDLOCK, ROWLOCK) WHERE [Id] = {id}", ct);
        return await db.DocumentosSecretaria.SingleOrDefaultAsync(d => d.Id == id && !d.Excluido, ct)
            ?? throw ApiProblemException.NotFound("Documento não encontrado.");
    }

    private static void Tocar(DocumentoSecretaria documento, Guid usuarioId, DateTime agora)
    {
        documento.AtualizadoPorUsuarioId = usuarioId;
        documento.AtualizadoEmUtc = agora;
    }

    private Task<bool> ExecutarAsync(ComandoSecretaria r, string acao, string? justificativa, Func<DateTime, Task> trabalho, CancellationToken ct,
        ApiProblemException? conflito = null) =>
        FormacaoBanco.ExecutarAsync(db, logger, r.UsuarioId, r.IpResponsavel, acao, justificativa, async _ =>
            {
                await trabalho(clock.GetUtcNow().UtcDateTime);
                return true;
            },
            conflito ?? ApiProblemException.Conflict("Conflito de operação simultânea.", "Outra operação alterou o mesmo documento. Consulte novamente."),
            ct);
}
