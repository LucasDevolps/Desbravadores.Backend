using Almirante.Api.Dtos;
using Almirante.Api.Infrastructure;
using Almirante.Api.Security;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Almirante.Api.Controllers;

[ApiController]
[Route("api/Eventos")]
[ProducesResponseType(StatusCodes.Status401Unauthorized)]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
public sealed class EventosController(ISender mediator) : ControllerBase
{
    [HttpGet]
    [RequerPermissao(Permissoes.EventosConsultar)]
    [EndpointSummary("Lista os cadastros de eventos ativos no período.")]
    [EndpointDescription("Sem parâmetros: do primeiro dia do mês atual menos 30 dias até o último dia do mês atual mais 30 dias (UTC). " +
        "Com filtro, dataInicial e dataFinal (yyyy-MM-dd, inclusivas) são obrigatórias juntas e podem cobrir períodos históricos, com no máximo 366 dias. " +
        "Lista vazia devolve items: [] (nunca 404). dataMinimaCadastro é o primeiro dia do mês corrente (UTC).")]
    [ProducesResponseType<EventosResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<EventosResponse>> List(
        [FromQuery] DateOnly? dataInicial = null,
        [FromQuery] DateOnly? dataFinal = null,
        CancellationToken cancellationToken = default) =>
        Ok(await mediator.Send(new ListEventosQuery(dataInicial, dataFinal), cancellationToken));

    [HttpGet("{id:guid}", Name = nameof(GetById))]
    [RequerPermissao(Permissoes.EventosConsultar)]
    [EndpointSummary("Consulta um cadastro de evento ativo.")]
    [ProducesResponseType<EventoDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<EventoDto>> GetById(Guid id, CancellationToken cancellationToken)
    {
        var evento = await mediator.Send(new GetEventoQuery(id), cancellationToken);
        return evento is null
            ? NotFound(new ProblemDetails { Title = "Evento não encontrado.", Status = StatusCodes.Status404NotFound })
            : Ok(evento);
    }

    [HttpPost]
    [RequerPermissao(Permissoes.EventosCriar)]
    [EndpointSummary("Cadastra um grupo de cobrança de evento e, quando há valor a pagar, gera um lançamento pendente por membro.")]
    [EndpointDescription("Exige o header Idempotency-Key (UUID). O campo membros aceita um GUID OU um array de GUIDs (mesma operação). " +
        "A data mínima é o primeiro dia do mês atual (referência UTC do servidor, não a data de hoje). " +
        "titulo é obrigatório (1–150) e descricao é opcional (até 2000, aceita quebras de linha). " +
        "Cada membro recebe um lançamento com valorPorMembro = transporte efetivo + alimentação efetiva + seguro + itens adicionais; " +
        "total = soma das cobranças ativas (valorPorMembro × membros sem ajuste ou isenção). itensAdicionais (opcional, até 20): " +
        "[{ titulo (1–100), valor (> 0, 2 casas) }], componentes da cobrança de cada participante, sem lançamento próprio; erro de item vem como itensAdicionais[i].campo. " +
        "Com valorPorMembro zero (ex.: reunião de clube), os membros participam e são notificados, mas nenhum lançamento é gerado (lancamentos: []). " +
        "201: criado. 200: reenvio idempotente (mesma chave e mesma operação normalizada) — devolve o RESULTADO ORIGINAL do POST, com a versao original, " +
        "não o estado atual (consulte o GET antes de editar; um PUT com a versao original recebe 409 se o cadastro mudou). O reenvio vale mesmo depois da virada do mês; " +
        "a data mínima só se aplica a operações novas. 409: chave com dados diferentes, evento já excluído, membro já em outro grupo ativo do mesmo passeio, " +
        "passeio em uso por outra operação, ou operação registrada antes de a resposta original ser guardada (codigo EVENTO_IDEMPOTENCIA_SEM_RESPOSTA_ORIGINAL: consulte o evento existente). " +
        "404: eventoReferenciaId inexistente/inativo.")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status415UnsupportedMediaType)]
    [ProducesResponseType<EventoDto>(StatusCodes.Status201Created)]
    [ProducesResponseType<EventoDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Registrar(
        [FromHeader(Name = "Idempotency-Key")] string? idempotencyKey,
        [FromBody] RegistrarEventoRequest request,
        CancellationToken cancellationToken)
    {
        if (!User.TentarObterUsuarioId(out var usuarioId))
        {
            return IdentidadeInvalida();
        }

        request.IdempotencyKey = idempotencyKey;
        request.UsuarioSolicitanteId = usuarioId;
        var resultado = await mediator.Send(request, cancellationToken);
        return resultado.Criado
            ? CreatedAtRoute(nameof(GetById), new { id = resultado.Evento.Id }, resultado.Evento)
            : Ok(resultado.Evento);
    }

    [HttpPut("{id:guid}")]
    [RequerPermissao(Permissoes.EventosEditar)]
    [EndpointSummary("Atualiza um cadastro de evento e sincroniza participantes e lançamentos.")]
    [EndpointDescription("Exige versao (rowversion). Sem lançamento Pago, atualiza mantidos, cria novos e desativa removidos " +
        "(motivo obrigatório na remoção); um lançamento Atrasado acompanha o novo valor e a nova data e volta a Pendente se a data ainda não passou. " +
        "Valor por membro que passa de zero a positivo cria o lançamento pendente de cada participante; de positivo a zero desativa as cobranças " +
        "em aberto (motivo obrigatório) e mantém os participantes. " +
        "Com lançamento Pago: o valor por membro pode DIMINUIR (inclusive a zero), com motivo; as cobranças em aberto acompanham o novo valor " +
        "(ou são canceladas no zero), os lançamentos Pagos não mudam, e cada pagamento acima do novo valor gera uma devolução pendente " +
        "(Saída para o membro, valor = valorPago − novo valor − devoluções já geradas, listada em devolucoes) e notifica o membro. " +
        "Aumento, ou outra composição de custos com o mesmo total, inclusão de participantes e mudança de data retornam 409. " +
        "Quem já pagou só é removido antes da data do evento depois do estorno concluído (devolução gerada e baixada); no dia do evento ou depois, " +
        "sai sem devolução e o pagamento continua no histórico. Quem não pagou sai normalmente (motivo obrigatório). " +
        "Pago histórico sem dados de pagamento não gera devolução: registre o pagamento antes (409). " +
        "Local, título e descrição ainda podem ser corrigidos (a descrição dos lançamentos e devoluções acompanha o título). " +
        "membros aceita GUID ou GUID[] como no POST. Data e local não mudam quando o passeio tem mais de um cadastro ativo (409). " +
        "itensAdicionais: omitido preserva os itens atuais; [] remove todos; uma lista substitui todos (renomear não muda o valor; mudar valor ou " +
        "remover recalcula o valor por membro). Com lançamento Pago, mudar valores de itens segue a regra de custo: só pode diminuir. " +
        "Cobranças com valor ajustado e isenções individuais (issue #223) são preservadas.")]
    [ProducesResponseType<EventoDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Update(Guid id, [FromBody] UpdateEventoRequest request, CancellationToken cancellationToken)
    {
        if (!User.TentarObterUsuarioId(out var usuarioId))
        {
            return IdentidadeInvalida();
        }

        request.Id = id;
        request.UsuarioResponsavelId = usuarioId;
        request.IpResponsavel = IpDeOrigem();
        return Ok(await mediator.Send(request, cancellationToken));
    }

    [HttpDelete("{id:guid}")]
    [RequerPermissao(Permissoes.EventosExcluir)]
    [EndpointSummary("Exclui logicamente um cadastro de evento (auditado por trigger).")]
    [EndpointDescription("Corpo: motivo (1–255) e versao. Desativa o cadastro, seus participantes e lançamentos em aberto (Pendente ou Atrasado) na mesma " +
        "transação; pagamentos e devoluções baixadas continuam ativos (histórico do caixa). Outros grupos do passeio permanecem. " +
        "409 enquanto houver valor retido (pagamento não devolvido por inteiro, ou devolução ainda não baixada) ou versão desatualizada; " +
        "404 se inexistente ou já excluído.")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Delete(Guid id, [FromBody] DeleteEventoRequest request, CancellationToken cancellationToken)
    {
        if (!User.TentarObterUsuarioId(out var usuarioId))
        {
            return IdentidadeInvalida();
        }

        request.Id = id;
        request.UsuarioResponsavelId = usuarioId;
        request.IpResponsavel = IpDeOrigem();
        await mediator.Send(request, cancellationToken);
        return NoContent();
    }

    [HttpPost("{id:guid}/Participantes/{membroId:guid}/Estorno")]
    [RequerPermissao(Permissoes.EventosEditar)]
    [EndpointSummary("Gera a devolução de tudo o que o membro ainda tem retido nos pagamentos do evento (estorno do participante).")]
    [EndpointDescription("Corpo: motivo (1–255) e versao. Para cada pagamento do membro no cadastro, cria uma devolução pendente (Saída) de " +
        "valorPago − devoluções já geradas e notifica o membro; o pagamento original não muda e o participante continua no evento. " +
        "Depois de dar baixa na devolução (POST /api/Lancamentos/{id}/Devolucao), o membro pode ser removido mesmo antes da data do evento. " +
        "Vale também para quem já foi removido e ainda tem pagamento ativo. 200 com o evento atualizado (devolucoes). " +
        "404: evento inexistente/excluído, ou membro sem participação nem lançamento no cadastro. " +
        "409: nada a devolver (sem pagamento, ou tudo já devolvido/em devolução), Pago histórico sem dados de pagamento, versão desatualizada " +
        "ou passeio em uso.")]
    [ProducesResponseType<EventoDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> EstornarParticipante(Guid id, Guid membroId, [FromBody] EstornarParticipanteRequest request,
        CancellationToken cancellationToken)
    {
        if (!User.TentarObterUsuarioId(out var usuarioId))
        {
            return IdentidadeInvalida();
        }

        request.Id = id;
        request.MembroId = membroId;
        request.UsuarioResponsavelId = usuarioId;
        return Ok(await mediator.Send(request, cancellationToken));
    }

    [HttpPut("{id:guid}/Situacao")]
    [RequerPermissao(Permissoes.EventosEditar)]
    [EndpointSummary("Registra a situação operacional do passeio (Planejado, Realizado ou Cancelado), auditada.")]
    [EndpointDescription("Corpo: situacao (Planejado, Realizado ou Cancelado), versao do cadastro e motivo opcional (até 255). Vale para o " +
        "passeio inteiro: todos os cadastros ativos do mesmo eventoGrupoId recebem a mesma situação, e cada mudança vai para o histórico com " +
        "responsável, IP e motivo. Realizado só a partir da data do passeio (409 antes dela); Cancelado e Planejado a qualquer momento. Não " +
        "mexe em participantes nem em lançamentos. 200 com o cadastro atualizado (situacaoOperacional e nova versao). 404: evento inexistente " +
        "ou excluído. 409: versão desatualizada ou passeio em uso.")]
    [ProducesResponseType<EventoDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> RegistrarSituacao(Guid id, [FromBody] RegistrarSituacaoEventoRequest request, CancellationToken cancellationToken)
    {
        if (!User.TentarObterUsuarioId(out var usuarioId))
        {
            return IdentidadeInvalida();
        }

        request.Id = id;
        request.UsuarioResponsavelId = usuarioId;
        request.IpResponsavel = IpDeOrigem();
        return Ok(await mediator.Send(request, cancellationToken));
    }

    [HttpPost("{id:guid}/Previa")]
    [ValidateAntiForgeryToken]
    [RequerPermissao(Permissoes.EventosEditar)]
    [EndpointSummary("Prévia oficial de uma alteração do evento: o que o PUT faria, sem gravar, com a versão para a confirmação.")]
    [EndpointDescription("Mesmo corpo do PUT /api/Eventos/{id}. A alteração é calculada no banco, dentro de uma transação desfeita, com as mesmas " +
        "regras e erros do PUT. Devolve versao (a enviar no PUT de confirmação; sem versao no corpo, vale a atual), os indicadores antes, o evento " +
        "como ficaria e o impacto na cobrança de cada participante (valorAntes, valorDepois, diferenca). Se o evento mudar entre a prévia e a " +
        "confirmação, o PUT devolve 409 (versão desatualizada).")]
    [ProducesResponseType<PreviaEventoDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Previa(Guid id, [FromBody] PreviaEventoRequest request, CancellationToken cancellationToken)
    {
        if (!User.TentarObterUsuarioId(out var usuarioId))
        {
            return IdentidadeInvalida();
        }

        request.Id = id;
        request.UsuarioResponsavelId = usuarioId;
        request.IpResponsavel = IpDeOrigem();
        return Ok(await mediator.Send(request, cancellationToken));
    }

    [HttpPost("{id:guid}/Participantes/{participanteId:guid}/Ajuste/Previa")]
    [ValidateAntiForgeryToken]
    [RequerPermissao(Permissoes.EventosEditar)]
    [EndpointSummary("Prévia do ajuste individual de um participante do evento rateado (nada é gravado).")]
    [EndpointDescription("participanteId é o membroId ou o visitanteId. Corpo: motivo (1–255), versao (opcional na prévia), itens " +
        "[{ itemId, elegivel (padrão true), valorFixado (opcional; nulo segue o rateio) }] e extras [{ id?, titulo, valor }] (adicionais " +
        "exclusivos; quando informado, substitui a lista do participante). Devolve a composição do participante, o impacto nas cobranças dos " +
        "demais (só os itens de total fixo redistribuem) e os indicadores do evento. 409: evento sem rateio, versão desatualizada, valores " +
        "fixados acima do total do item ou item sem elegível para absorver o valor.")]
    [ProducesResponseType<AjusteParticipanteDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public Task<IActionResult> PreviaAjuste(Guid id, Guid participanteId, [FromBody] AjusteParticipanteRequest request, CancellationToken cancellationToken) =>
        Ajustar(id, participanteId, request, confirmar: false, cancellationToken);

    [HttpPut("{id:guid}/Participantes/{participanteId:guid}/Ajuste")]
    [RequerPermissao(Permissoes.EventosEditar)]
    [EndpointSummary("Confirma o ajuste individual de um participante do evento rateado (auditado).")]
    [EndpointDescription("Mesmo corpo da prévia, com versao obrigatória (a devolvida pela prévia ou pelo GET). Recalcula só o necessário, " +
        "grava as parcelas e a cobrança do participante e as dos demais afetados pela redistribuição de itens de total fixo. Um adicional " +
        "exclusivo soma só na cobrança do participante e não entra no custo do evento. Se a cobrança ficar abaixo do já recebido, o excedente " +
        "aparece como credito do participante (devolva em POST .../Credito/Devolucao).")]
    [ProducesResponseType<AjusteParticipanteDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public Task<IActionResult> ConfirmarAjuste(Guid id, Guid participanteId, [FromBody] AjusteParticipanteRequest request, CancellationToken cancellationToken) =>
        Ajustar(id, participanteId, request, confirmar: true, cancellationToken);

    private async Task<IActionResult> Ajustar(Guid id, Guid participanteId, AjusteParticipanteRequest request, bool confirmar, CancellationToken ct)
    {
        if (!User.TentarObterUsuarioId(out var usuarioId))
        {
            return IdentidadeInvalida();
        }

        request.Id = id;
        request.ParticipanteId = participanteId;
        request.Confirmar = confirmar;
        request.UsuarioResponsavelId = usuarioId;
        request.IpResponsavel = IpDeOrigem();
        return Ok(await mediator.Send(request, ct));
    }

    [HttpPost("{id:guid}/Participantes/{participanteId:guid}/Credito/Devolucao")]
    [ValidateAntiForgeryToken]
    [RequerPermissao(Permissoes.EventosEditar)]
    [EndpointSummary("Gera a devolução do crédito do participante (recebido acima do valor atual da cobrança).")]
    [EndpointDescription("Corpo: motivo (1–255) e versao. Cria uma devolução pendente (Saída) do crédito, ligada à cobrança, como na issue #209; " +
        "a baixa é feita em POST /api/Lancamentos/{id}/Devolucao e entra no caixa uma única vez. 409: sem crédito, evento sem rateio ou " +
        "versão desatualizada.")]
    [ProducesResponseType<EventoDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> DevolverCredito(Guid id, Guid participanteId, [FromBody] DevolverCreditoRequest request,
        CancellationToken cancellationToken)
    {
        if (!User.TentarObterUsuarioId(out var usuarioId))
        {
            return IdentidadeInvalida();
        }

        request.Id = id;
        request.ParticipanteId = participanteId;
        request.UsuarioResponsavelId = usuarioId;
        return Ok(await mediator.Send(request, cancellationToken));
    }

    [HttpGet("Visitantes")]
    [RequerPermissao(Permissoes.EventosConsultar)]
    [EndpointSummary("Busca visitantes já cadastrados (nome ou CPF) para reaproveitar o cadastro em outro evento.")]
    [EndpointDescription("Até 50 resultados, ordenados pelo nome. O CPF volta mascarado. Visitante não tem cargo nem login.")]
    [ProducesResponseType<IReadOnlyList<VisitanteDto>>(StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyList<VisitanteDto>>> Visitantes([FromQuery] string? busca, CancellationToken cancellationToken) =>
        Ok(await mediator.Send(new ListarVisitantesQuery(busca), cancellationToken));

    private string IpDeOrigem() => HttpContext.IpDeOrigem();

    private UnauthorizedObjectResult IdentidadeInvalida() => Unauthorized(new ProblemDetails
    {
        Title = "Identidade autenticada inválida.",
        Status = StatusCodes.Status401Unauthorized,
    });
}
