using Almirante.Api.Dtos;
using Almirante.Api.Infrastructure;
using Almirante.Api.Security;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Almirante.Api.Controllers;

[ApiController]
[Route("api/Tesouraria")]
[ProducesResponseType(StatusCodes.Status401Unauthorized)]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
public sealed class TesourariaController(ISender mediator) : ControllerBase
{
    [HttpGet("Resumo")]
    [RequerPermissao(Permissoes.TesourariaConsultar)]
    [EndpointSummary("Resumo da Tesouraria: saldo em caixa, receita e despesas do mês, mensalidades pendentes e série mensal de receitas e despesas realizadas.")]
    [EndpointDescription("saldoEmCaixa: o valorPago das entradas menos o das saídas pagas até hoje no fuso do clube, com a mesma regra de " +
        "pagamentos registrados; pode ser negativo e é zero sem movimentação. Sem saldo de abertura (GET /api/Tesouraria/SaldoAbertura), soma " +
        "todo o histórico; com ele, é o saldo de abertura mais os pagamentos com dataPagamento a partir da data de referência (inclusive). " +
        "receitaMes: total das entradas pagas no mês civil atual do clube (do dia 1 até o fim do mês), igual a entradas da " +
        "última competência de receitasDespesas e a financeiro.entradas de GET /api/Dashboard sem parâmetros; zero em mês sem receitas. " +
        "despesasMes: total das saídas pagas no mês civil atual do clube (do dia 1 até o fim do mês), igual a saidas da " +
        "última competência de receitasDespesas e a financeiro.saidas de GET /api/Dashboard sem parâmetros; zero em mês sem despesas. " +
        "mensalidadesPendentes: quantidade de lançamentos ativos de Entrada com finalidade Mensalidade e status Pendente ou Atrasado, " +
        "de qualquer vencimento; cada lançamento conta uma vez, então duas mensalidades em aberto do mesmo membro contam duas; zero sem " +
        "mensalidades em aberto. Pago (inclusive parcial), excluídos, saídas e outras finalidades não entram. " +
        "receitasDespesas: seis competências (ano, mes) em ordem cronológica, dos cinco meses anteriores ao mês atual " +
        "no fuso do clube (Clube:FusoHorario), inclusive na virada do ano; mês sem movimento vem com entradas e saidas zero. " +
        "Cada competência soma o valorPago dos lançamentos ativos com pagamento registrado e dataPagamento no mês, separado por tipoFluxo " +
        "(entradas = Entrada, saidas = Saida): a mesma regra do financeiro de GET /api/Dashboard, então o mês atual coincide com o " +
        "Dashboard sem parâmetros. Pendentes, atrasados, excluídos e \"Pago\" históricos sem dados de pagamento não entram. " +
        "Exige financeiro.tesouraria.consultar.")]
    [ProducesResponseType<TesourariaResumoResponse>(StatusCodes.Status200OK)]
    public async Task<ActionResult<TesourariaResumoResponse>> ObterResumoAsync(CancellationToken cancellationToken) =>
        Ok(await mediator.Send(new GetTesourariaResumoQuery(), cancellationToken));

    [HttpGet("SaldoAbertura")]
    [RequerPermissao(Permissoes.TesourariaConsultar)]
    [EndpointSummary("Consulta o saldo de abertura do caixa (valor, data de referência, quem registrou e quem alterou por último).")]
    [EndpointDescription("404 enquanto nenhum saldo de abertura foi registrado. versao é usada para corrigir.")]
    [ProducesResponseType<SaldoAberturaDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<SaldoAberturaDto>> ObterSaldoAbertura(CancellationToken cancellationToken) =>
        await mediator.Send(new ObterSaldoAberturaQuery(), cancellationToken) is { } dto
            ? Ok(dto)
            : NotFound(new ProblemDetails { Title = "Saldo de abertura não registrado.", Status = StatusCodes.Status404NotFound });

    [HttpPut("SaldoAbertura")]
    [RequerPermissao(Permissoes.PagamentosRegistrar)]
    [EndpointSummary("Registra ou corrige o saldo de abertura do caixa (registro único, auditado).")]
    [EndpointDescription("valor (pode ser negativo; até duas casas decimais) e dataReferencia (não futura) obrigatórios. Primeiro registro: sem " +
        "versao, justificativa opcional; responde 201. Correção: versao (da consulta) e justificativa (1–255) obrigatórias; responde 200. 409 se " +
        "enviar versao sem saldo registrado, se já houver saldo e a versao não vier, ou se a versao estiver desatualizada. Não cria lançamento: " +
        "receitaMes, despesasMes, receitasDespesas e o financeiro do Dashboard não mudam; só saldoEmCaixa passa a partir do saldo de abertura.")]
    [ProducesResponseType<SaldoAberturaDto>(StatusCodes.Status201Created)]
    [ProducesResponseType<SaldoAberturaDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> DefinirSaldoAbertura([FromBody] DefinirSaldoAberturaRequest request, CancellationToken cancellationToken)
    {
        request.UsuarioId = User.UsuarioId();
        request.IpResponsavel = HttpContext.IpDeOrigem();
        var resultado = await mediator.Send(request, cancellationToken);
        return resultado.Criado
            ? Created("/api/Tesouraria/SaldoAbertura", resultado.SaldoAbertura)
            : Ok(resultado.SaldoAbertura);
    }

    [HttpGet("SaldoAbertura/Historico")]
    [RequerPermissao(Permissoes.TesourariaConsultar)]
    [EndpointSummary("Histórico do saldo de abertura: registro e correções, com valor e data anteriores, justificativa, responsável e data.")]
    [ProducesResponseType<IReadOnlyList<SaldoAberturaHistoricoDto>>(StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyList<SaldoAberturaHistoricoDto>>> HistoricoSaldoAbertura(CancellationToken cancellationToken) =>
        Ok(await mediator.Send(new HistoricoSaldoAberturaQuery(), cancellationToken));
}
