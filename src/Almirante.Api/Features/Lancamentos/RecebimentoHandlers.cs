using Almirante.Api.Dtos;
using Almirante.Api.Services;
using MediatR;

namespace Almirante.Api.Features.Lancamentos;

public sealed class RegistrarRecebimentoHandler(RecebimentosService service) : IRequestHandler<RegistrarRecebimentoRequest, RegistrarRecebimentoResultado?>
{
    public Task<RegistrarRecebimentoResultado?> Handle(RegistrarRecebimentoRequest request, CancellationToken ct) => service.RegistrarAsync(request, ct);
}

public sealed class ListarRecebimentosHandler(RecebimentosService service) : IRequestHandler<ListarRecebimentosQuery, RecebimentosDto?>
{
    public Task<RecebimentosDto?> Handle(ListarRecebimentosQuery request, CancellationToken ct) => service.ListarAsync(request.LancamentoId, ct);
}

public sealed class EstornarRecebimentoHandler(RecebimentosService service) : IRequestHandler<EstornarRecebimentoRequest, RecebimentosDto?>
{
    public Task<RecebimentosDto?> Handle(EstornarRecebimentoRequest request, CancellationToken ct) => service.EstornarAsync(request, ct);
}
