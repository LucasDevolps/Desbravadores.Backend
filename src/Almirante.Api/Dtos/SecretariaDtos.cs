using System.Text.Json.Serialization;
using MediatR;

namespace Almirante.Api.Dtos;

// Item da listagem do acervo: metadados para as ações da grade, sem o corpo do documento.
public sealed record DocumentoResumoDto
{
    public Guid Id { get; init; }
    public required string Titulo { get; init; }
    public required string Tipo { get; init; }
    public required PessoaResumoDto Autor { get; init; }
    public DateTime CriadoEmUtc { get; init; }
    public DateTime AtualizadoEmUtc { get; init; }
    public required string Versao { get; init; }

    // Issue #231: formatos de download para o documento (pdf e md sempre; docx se textual, xlsx se tabular).
    public required IReadOnlyList<string> FormatosExportacao { get; init; }
}

public sealed record DocumentoDto
{
    public Guid Id { get; init; }
    public required string Titulo { get; init; }
    public required string Tipo { get; init; }
    public required string Conteudo { get; init; }
    public required PessoaResumoDto Autor { get; init; }
    public DateTime CriadoEmUtc { get; init; }
    public DateTime AtualizadoEmUtc { get; init; }
    public required string Versao { get; init; }
    public required IReadOnlyList<string> FormatosExportacao { get; init; }
}

// Issues #229/#230: arquivo já lido do multipart (nunca gravado em disco) e o modo pedido.
public sealed record ImportarDocumentoRequest(byte[] Conteudo, string? NomeArquivo, string Modo) : IRequest<Services.Secretaria.ResultadoImportacao>;

public sealed record ExportarDocumentoQuery(Guid Id, string? Formato) : IRequest<Services.Secretaria.ArquivoExportado?>;

public sealed record CriacaoDocumentoResultado(DocumentoDto Documento, bool Criado);

public abstract class ComandoSecretaria
{
    [JsonIgnore] public Guid Id { get; set; }
    [JsonIgnore] public Guid UsuarioId { get; set; }
    [JsonIgnore] public string IpResponsavel { get; set; } = string.Empty;
}

public abstract class DocumentoConteudoRequest : ComandoSecretaria
{
    public string? Titulo { get; set; }
    public string? Tipo { get; set; }
    public string? Conteudo { get; set; }
}

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed class CriarDocumentoRequest : DocumentoConteudoRequest, IRequest<CriacaoDocumentoResultado>
{
    [JsonIgnore] public string? IdempotencyKey { get; set; }
}

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed class AtualizarDocumentoRequest : DocumentoConteudoRequest, IRequest<DocumentoDto>
{
    public string? Versao { get; set; }
}

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed class ExcluirDocumentoRequest : ComandoSecretaria, IRequest<Unit>
{
    public string? Justificativa { get; set; }
    public string? Versao { get; set; }
}

public sealed class ListarDocumentosQuery : IRequest<PaginaDto<DocumentoResumoDto>>
{
    public string? Busca { get; init; }
    public string? Tipo { get; init; }
    public int Page { get; init; } = 1;
    public int PageSize { get; init; } = Services.RegrasSecretaria.PageSizePadrao;
}

public sealed record ObterDocumentoQuery(Guid Id) : IRequest<DocumentoDto?>;
