using Almirante.Api.Dtos;
using Almirante.Api.Services;
using MediatR;

namespace Almirante.Api.Features.Autoatendimento;

public sealed class ObterTrocaEmailHandler(TrocaEmailService service) : IRequestHandler<ObterTrocaEmailQuery, TrocaEmailPendenteDto?>
{
    public Task<TrocaEmailPendenteDto?> Handle(ObterTrocaEmailQuery request, CancellationToken ct) => service.ObterAsync(request.UsuarioId, ct);
}

public sealed class SolicitarTrocaEmailHandler(TrocaEmailService service) : IRequestHandler<SolicitarTrocaEmailRequest, TrocaEmailPendenteDto>
{
    public Task<TrocaEmailPendenteDto> Handle(SolicitarTrocaEmailRequest request, CancellationToken ct) => service.SolicitarAsync(request, ct);
}

public sealed class ConfirmarTrocaEmailHandler(TrocaEmailService service) : IRequestHandler<ConfirmarTrocaEmailRequest, Unit>
{
    public async Task<Unit> Handle(ConfirmarTrocaEmailRequest request, CancellationToken ct)
    {
        await service.ConfirmarAsync(request, ct);
        return Unit.Value;
    }
}

public sealed class CancelarTrocaEmailHandler(TrocaEmailService service) : IRequestHandler<CancelarTrocaEmailRequest, bool>
{
    public Task<bool> Handle(CancelarTrocaEmailRequest request, CancellationToken ct) => service.CancelarAsync(request.UsuarioId, ct);
}
