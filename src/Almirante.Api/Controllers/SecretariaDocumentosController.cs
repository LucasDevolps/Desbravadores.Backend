using Almirante.Api.Dtos;
using Almirante.Api.Infrastructure;
using Almirante.Api.Security;
using Almirante.Api.Services;
using MediatR;
using Microsoft.AspNetCore.Mvc;

namespace Almirante.Api.Controllers;

// Acervo de documentos da Secretaria (issue #228): atas, autorizações, fichas e outros documentos em Markdown. Cada action exige a própria
// permissão secretaria.documentos.*; secretaria.consultar (só a tela) não dá acesso ao conteúdo. Sem autenticação: 401; sem permissão: 403.
[ApiController]
[Route("api/Secretaria/Documentos")]
[ProducesResponseType(StatusCodes.Status401Unauthorized)]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
public sealed class SecretariaDocumentosController(ISender mediator) : ControllerBase
{
    [HttpGet]
    [RequerPermissao(Permissoes.SecretariaDocumentosConsultar)]
    [EndpointSummary("Lista os documentos do acervo, paginados, do mais recentemente atualizado para o mais antigo.")]
    [EndpointDescription("Devolve só metadados (id, titulo, tipo, autor, criadoEmUtc, atualizadoEmUtc e versao), sem o conteúdo: consulte o detalhe. " +
        "Filtros: busca (parte do título, até 100) e tipo (exato, sem diferenciar maiúsculas). Desempate estável por id. Documentos excluídos não " +
        "aparecem. page a partir de 1; pageSize de 1 a 100 (padrão 20). total traz a quantidade de documentos do filtro.")]
    [ProducesResponseType<PaginaDto<DocumentoResumoDto>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<PaginaDto<DocumentoResumoDto>>> Listar(
        [FromQuery] string? busca = null,
        [FromQuery] string? tipo = null,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = RegrasSecretaria.PageSizePadrao,
        CancellationToken cancellationToken = default) =>
        Ok(await mediator.Send(new ListarDocumentosQuery { Busca = busca, Tipo = tipo, Page = page, PageSize = pageSize }, cancellationToken));

    [HttpGet("{id:guid}", Name = nameof(ObterDocumento))]
    [RequerPermissao(Permissoes.SecretariaDocumentosConsultar)]
    [EndpointSummary("Consulta um documento com o Markdown salvo e a versão para editar ou excluir.")]
    [EndpointDescription("404 se o documento não existe ou foi excluído.")]
    [ProducesResponseType<DocumentoDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<DocumentoDto>> ObterDocumento(Guid id, CancellationToken cancellationToken) =>
        await mediator.Send(new ObterDocumentoQuery(id), cancellationToken) is { } dto
            ? Ok(dto)
            : NotFound(new ProblemDetails { Title = "Documento não encontrado.", Status = StatusCodes.Status404NotFound });

    [HttpGet("{id:guid}/exportar")]
    [RequerPermissao(Permissoes.SecretariaDocumentosConsultar)]
    [EndpointSummary("Baixa a última versão salva do documento em PDF, MD, DOCX ou XLSX (issue #231).")]
    [EndpointDescription("formato (query): pdf e md para qualquer documento; docx para documentos com texto; xlsx para documentos formados só por " +
        "tabelas (com títulos de seção opcionais), uma aba por tabela na ordem em que aparecem, com cada valor numa célula de texto. Os " +
        "formatos permitidos vêm em formatosExportacao na listagem e no detalhe. Resposta: o arquivo, com o MIME do formato e " +
        "Content-Disposition attachment no nome do título salvo. 400 (ProblemDetails, sem arquivo) para formato desconhecido (formatosValidos) " +
        "ou incompatível com o documento (formatosExportacao); 404 para documento inexistente ou excluído.")]
    [ProducesResponseType<FileContentResult>(StatusCodes.Status200OK, "application/pdf", "text/markdown",
        "application/vnd.openxmlformats-officedocument.wordprocessingml.document", "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet")]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Exportar(Guid id, [FromQuery] string? formato, CancellationToken cancellationToken) =>
        await mediator.Send(new ExportarDocumentoQuery(id, formato), cancellationToken) is { } arquivo
            ? File(arquivo.Conteudo, arquivo.ContentType, arquivo.Nome)
            : NotFound(new ProblemDetails { Title = "Documento não encontrado.", Status = StatusCodes.Status404NotFound });

    [HttpPost]
    [RequerPermissao(Permissoes.SecretariaDocumentosCriar)]
    [EndpointSummary("Cria um documento no acervo (autor = usuário autenticado), uma única vez por Idempotency-Key.")]
    [EndpointDescription("Exige o header Idempotency-Key (UUID). titulo (1–200) e tipo (1–100, texto livre: ata, autorização, ficha...) obrigatórios. " +
        "conteudo (Markdown, até 500.000 caracteres; \"\" cria um documento em branco) obrigatório. Os textos aceitam letras do alfabeto latino " +
        "com ou sem acento, tabulação e quebras de linha; emojis e caracteres de controle são recusados com 400. 201: criado, com Location. 200: " +
        "repetição da mesma requisição (mesma chave e dados) devolve o documento original sem duplicar. 409: a chave já criou outro documento, ou o " +
        "documento criado com ela foi excluído.")]
    [ProducesResponseType<DocumentoDto>(StatusCodes.Status201Created)]
    [ProducesResponseType<DocumentoDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Criar([FromHeader(Name = "Idempotency-Key")] string? idempotencyKey, [FromBody] CriarDocumentoRequest request,
        CancellationToken cancellationToken)
    {
        request.IdempotencyKey = idempotencyKey;
        var resultado = await mediator.Send(Preencher(request), cancellationToken);
        return resultado.Criado
            ? CreatedAtRoute(nameof(ObterDocumento), new { id = resultado.Documento.Id }, resultado.Documento)
            : Ok(resultado.Documento);
    }

    [HttpPut("{id:guid}")]
    [RequerPermissao(Permissoes.SecretariaDocumentosEditar)]
    [EndpointSummary("Substitui título, tipo e conteúdo de um documento, mantendo o id, o autor e a data de criação.")]
    [EndpointDescription("Mesmas regras da criação, com versao (a devolvida pela consulta). 409 se o documento foi alterado ou excluído depois da " +
        "consulta (versão desatualizada); 404 se não existe ou já foi excluído.")]
    [ProducesResponseType<DocumentoDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<DocumentoDto>> Atualizar(Guid id, [FromBody] AtualizarDocumentoRequest request, CancellationToken cancellationToken) =>
        Ok(await mediator.Send(Preencher(request, id), cancellationToken));

    [HttpDelete("{id:guid}")]
    [RequerPermissao(Permissoes.SecretariaDocumentosExcluir)]
    [EndpointSummary("Exclui logicamente um documento (justificativa obrigatória); o registro e o histórico de auditoria ficam.")]
    [EndpointDescription("Corpo: justificativa (1–255) e versao. Depois da exclusão, a listagem e o detalhe deixam de oferecer o documento. 409: versão " +
        "desatualizada; 404: não existe ou já foi excluído.")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Excluir(Guid id, [FromBody] ExcluirDocumentoRequest request, CancellationToken cancellationToken)
    {
        await mediator.Send(Preencher(request, id), cancellationToken);
        return NoContent();
    }

    private T Preencher<T>(T request, Guid id = default) where T : ComandoSecretaria
    {
        request.Id = id;
        request.UsuarioId = User.UsuarioId();
        request.IpResponsavel = HttpContext.IpDeOrigem();
        return request;
    }
}
