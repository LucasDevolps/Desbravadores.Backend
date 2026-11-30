using Almirante.Api.Dtos;
using Almirante.Api.Services;
using MediatR;

namespace Almirante.Api.Features.Secretaria;

public sealed class ListarDocumentosHandler(SecretariaDocumentosService service)
    : IRequestHandler<ListarDocumentosQuery, PaginaDto<DocumentoResumoDto>>
{
    public Task<PaginaDto<DocumentoResumoDto>> Handle(ListarDocumentosQuery request, CancellationToken ct) => service.ListarAsync(request, ct);
}

public sealed class ObterDocumentoHandler(SecretariaDocumentosService service) : IRequestHandler<ObterDocumentoQuery, DocumentoDto?>
{
    public Task<DocumentoDto?> Handle(ObterDocumentoQuery request, CancellationToken ct) => service.ObterAsync(request.Id, ct);
}

public sealed class ExportarDocumentoHandler(SecretariaDocumentosService service)
    : IRequestHandler<ExportarDocumentoQuery, Services.Secretaria.ArquivoExportado?>
{
    public Task<Services.Secretaria.ArquivoExportado?> Handle(ExportarDocumentoQuery request, CancellationToken ct) =>
        service.ExportarAsync(request.Id, request.Formato, ct);
}

public sealed class CriarDocumentoHandler(SecretariaDocumentosService service) : IRequestHandler<CriarDocumentoRequest, CriacaoDocumentoResultado>
{
    public Task<CriacaoDocumentoResultado> Handle(CriarDocumentoRequest request, CancellationToken ct) => service.CriarAsync(request, ct);
}

public sealed class AtualizarDocumentoHandler(SecretariaDocumentosService service) : IRequestHandler<AtualizarDocumentoRequest, DocumentoDto>
{
    public Task<DocumentoDto> Handle(AtualizarDocumentoRequest request, CancellationToken ct) => service.AtualizarAsync(request, ct);
}

public sealed class ExcluirDocumentoHandler(SecretariaDocumentosService service) : IRequestHandler<ExcluirDocumentoRequest, Unit>
{
    public async Task<Unit> Handle(ExcluirDocumentoRequest request, CancellationToken ct)
    {
        await service.ExcluirAsync(request, ct);
        return Unit.Value;
    }
}
