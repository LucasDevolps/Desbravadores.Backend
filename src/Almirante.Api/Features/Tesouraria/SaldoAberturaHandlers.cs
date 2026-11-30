using Almirante.Api.Dtos;
using Almirante.Api.Services;
using MediatR;

namespace Almirante.Api.Features.Tesouraria;

public sealed class ObterSaldoAberturaHandler(SaldoAberturaService service) : IRequestHandler<ObterSaldoAberturaQuery, SaldoAberturaDto?>
{
    public Task<SaldoAberturaDto?> Handle(ObterSaldoAberturaQuery request, CancellationToken ct) => service.ObterAsync(ct);
}

public sealed class HistoricoSaldoAberturaHandler(SaldoAberturaService service)
    : IRequestHandler<HistoricoSaldoAberturaQuery, IReadOnlyList<SaldoAberturaHistoricoDto>>
{
    public Task<IReadOnlyList<SaldoAberturaHistoricoDto>> Handle(HistoricoSaldoAberturaQuery request, CancellationToken ct) => service.HistoricoAsync(ct);
}

public sealed class DefinirSaldoAberturaHandler(SaldoAberturaService service)
    : IRequestHandler<DefinirSaldoAberturaRequest, DefinicaoSaldoAberturaResultado>
{
    public Task<DefinicaoSaldoAberturaResultado> Handle(DefinirSaldoAberturaRequest request, CancellationToken ct) => service.DefinirAsync(request, ct);
}
