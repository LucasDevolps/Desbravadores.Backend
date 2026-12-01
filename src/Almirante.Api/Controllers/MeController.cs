using Almirante.Api.Dtos;
using Almirante.Api.Infrastructure;
using Almirante.Api.Options;
using Almirante.Api.Security;
using Almirante.Api.Services;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.HttpLogging;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;

namespace Almirante.Api.Controllers;

[ApiController]
[Route("api/Me")]
[Authorize(Policy = Policies.Autoatendimento)]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
[ProducesResponseType(StatusCodes.Status401Unauthorized)]
public sealed class MeController(ISender mediator, LimitadorEnvioFotos limitador, IOptions<MediaOptions> media, ILogger<MeController> logger,
    AutorizacaoAdminService autorizacao, LimitadorTentativasSenha limitadorSenha)
    : FotoUsuarioControllerBase(mediator, limitador, media, logger)
{
    private const string RefreshCookie = "__Host-almirante-refresh";

    [HttpGet("Email/Solicitacao")]
    [EndpointSummary("Consulta a própria troca de e-mail pendente (issue #196).")]
    [EndpointDescription("emailNovo mascarado, solicitadaEmUtc, expiraEmUtc e tentativasRestantes. 404 sem troca pendente (ou vencida). Os " +
        "códigos nunca saem pela API.")]
    [ProducesResponseType<TrocaEmailPendenteDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<TrocaEmailPendenteDto>> ObterTrocaEmail(CancellationToken cancellationToken) =>
        await Mediator.Send(new ObterTrocaEmailQuery(User.UsuarioId()), cancellationToken) is { } dto
            ? Ok(dto)
            : NotFound(new ProblemDetails { Title = "Nenhuma troca de e-mail pendente.", Status = StatusCodes.Status404NotFound });

    [HttpPost("Email/Solicitacao"), ValidateAntiForgeryToken]
    [ConteudoSensivel, HttpLogging(ConteudoSensivelAttribute.CamposRegistraveis)]
    [EndpointSummary("Solicita a troca do próprio e-mail de login, confirmando a senha atual (issue #196).")]
    [EndpointDescription("Corpo: novoEmail e senhaAtualSolicitante. Exige sessão ativa e X-CSRF-TOKEN. Envia um código de 6 dígitos ao e-mail " +
        "atual e outro ao novo; a troca só vale depois de confirmar os dois em POST /api/Me/Email/Confirmacao, em até 15 minutos e com até 5 " +
        "tentativas. Uma nova solicitação substitui a pendente; no máximo 3 por hora. 202 com a troca pendente (emailNovo mascarado). 400 " +
        "dados inválidos, senha atual incorreta ou e-mail igual ao atual; 409 e-mail de outro usuário; 429 excesso de tentativas; 503 entrega " +
        "de e-mail indisponível (nada é criado e o e-mail atual continua valendo).")]
    [ProducesResponseType<TrocaEmailPendenteDto>(StatusCodes.Status202Accepted)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status429TooManyRequests)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status503ServiceUnavailable)]
    public async Task<IActionResult> SolicitarTrocaEmail([FromBody] SolicitarTrocaEmailRequest request, CancellationToken cancellationToken)
    {
        if (LimiteDeTentativas() is { } recusa)
        {
            return recusa;
        }

        request.Contexto = Contexto();
        return Accepted(await Mediator.Send(request, cancellationToken));
    }

    [HttpPost("Email/Confirmacao"), ValidateAntiForgeryToken]
    [ConteudoSensivel, HttpLogging(ConteudoSensivelAttribute.CamposRegistraveis)]
    [EndpointSummary("Confirma a troca do próprio e-mail com os códigos enviados aos dois endereços (issue #196).")]
    [EndpointDescription("Corpo: codigoEmailAtual e codigoEmailNovo (6 dígitos cada). Exige sessão ativa e X-CSRF-TOKEN. Sucesso: 204; o e-mail " +
        "de login passa a ser o novo (troca auditada em _usuarios_hist), todas as sessões são revogadas, o cookie de refresh é removido e o " +
        "próximo login usa o novo endereço. 400 códigos inválidos (com tentativasRestantes), troca vencida, tentativas esgotadas ou conta " +
        "alterada depois da solicitação; 404 sem troca pendente; 409 o novo e-mail passou a ser de outro usuário; 429 excesso de tentativas.")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status429TooManyRequests)]
    public async Task<IActionResult> ConfirmarTrocaEmail([FromBody] ConfirmarTrocaEmailRequest request, CancellationToken cancellationToken)
    {
        if (LimiteDeTentativas() is { } recusa)
        {
            return recusa;
        }

        request.Contexto = Contexto();
        await Mediator.Send(request, cancellationToken);
        Response.Cookies.Delete(RefreshCookie, new CookieOptions { HttpOnly = true, Secure = true, SameSite = SameSiteMode.Strict, Path = "/" });
        return NoContent();
    }

    [HttpDelete("Email/Solicitacao")]
    [EndpointSummary("Cancela a própria troca de e-mail pendente (issue #196).")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> CancelarTrocaEmail(CancellationToken cancellationToken) =>
        await Mediator.Send(new CancelarTrocaEmailRequest(User.UsuarioId()), cancellationToken)
            ? NoContent()
            : NotFound(new ProblemDetails { Title = "Nenhuma troca de e-mail pendente.", Status = StatusCodes.Status404NotFound });

    private ContextoSolicitanteSenha Contexto() =>
        new(User.UsuarioId(), User.SessaoId(), HttpContext.IpDeOrigem(), HttpContext.TraceIdSeguro());

    private IActionResult? LimiteDeTentativas()
    {
        using var tentativa = limitadorSenha.RegistrarTentativa(User.UsuarioId(), HttpContext.IpDeOrigem());
        return tentativa.IsAcquired
            ? null
            : RespostaMuitasTentativas.Criar(Response, tentativa, "Muitas tentativas na troca de e-mail.", "Aguarde antes de tentar novamente.");
    }
    [HttpGet("Permissoes")]
    [EndpointSummary("Consulta as próprias permissões efetivas (para menus, rotas e botões do frontend).")]
    [EndpointDescription("Cargo do usuário do token (id, role, nome), permissoes (do cargo e da designação de responsável pelo almoxarifado, " +
        "em ordem), permissoesPorDesignacao e versaoAutorizacao (revisão global: muda a cada alteração de cargo, concessão ou regra; recarregue " +
        "quando mudar ou ao receber 403 inesperado). Nunca de terceiros. Regras por alvo dependem do usuário alvo e não aparecem aqui. É " +
        "conveniência: a API decide e recusa (403) em toda requisição.")]
    [ProducesResponseType<MinhasPermissoesDto>(StatusCodes.Status200OK)]
    public async Task<ActionResult<MinhasPermissoesDto>> Permissoes(CancellationToken cancellationToken) =>
        Ok(await autorizacao.MinhasPermissoesAsync(User.UsuarioId(), cancellationToken));

    [HttpGet]
    [EndpointSummary("Consulta os próprios dados cadastrais.")]
    [EndpointDescription("Usuário identificado só pelo token. Mesmos campos pessoais de GET /api/Usuarios (cpf, documento, contato, saúde, " +
        "responsável e endereço), com cargo resumido (id, nome, role) e fotoUrl apontando para /api/Me/foto. Sem situação, auditoria ou senha.")]
    [ProducesResponseType<MeusDadosDto>(StatusCodes.Status200OK)]
    public async Task<ActionResult<MeusDadosDto>> Obter(CancellationToken cancellationToken) =>
        Ok(await Mediator.Send(new ObterMeusDadosQuery(User.UsuarioId()), cancellationToken));

    [HttpPut]
    [EndpointSummary("Atualiza os próprios dados pessoais (estado anterior auditado em _usuarios_hist).")]
    [EndpointDescription("Aceita somente cpf, dataNascimento, telefone, rg, ehCin, dataExpiracao, tipoSanguineo, doencasAlergias, endereco " +
        "e responsavelNome/responsavelEmail/responsavelCpf/responsavelTelefone, com as mesmas regras e a mesma semântica de omissão do " +
        "PUT /api/Usuarios/{id} (omitido mantém; null ou \"\" remove; cpf gravado não pode ser removido; rg exigido sem CIN; documento " +
        "completo, CPF com RG ou com CIN, não altera cpf, rg nem ehCin; responsável " +
        "obrigatório para menor de 18 anos; CPF único; CEP consultado no ViaCEP). Qualquer outra propriedade (nome, email, cargoId, senha, " +
        "ativo, id...) é recusada com 400 e nada é gravado: nome, e-mail e cargo são da secretaria/diretoria; senha não muda por aqui. " +
        "409 CPF de outro usuário; 503 ViaCEP indisponível.")]
    [ProducesResponseType<MeusDadosDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status503ServiceUnavailable)]
    public async Task<ActionResult<MeusDadosDto>> Atualizar([FromBody] AtualizarMeusDadosRequest request, CancellationToken cancellationToken)
    {
        request.UsuarioId = User.UsuarioId();
        request.IpResponsavel = HttpContext.IpDeOrigem();
        return Ok(await Mediator.Send(request, cancellationToken));
    }

    [HttpGet("foto")]
    [EndpointSummary("Baixa a própria foto de perfil (WebP).")]
    [EndpointDescription("Mesmo comportamento de GET /api/Usuarios/{id}/foto (Bearer, ETag/304, Cache-Control private, no-cache). 404 sem foto.")]
    [ProducesResponseType<FileStreamResult>(StatusCodes.Status200OK, "image/webp")]
    [ProducesResponseType(StatusCodes.Status304NotModified)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public Task<IActionResult> ObterFoto(CancellationToken cancellationToken) => ObterFotoAsync(User.UsuarioId(), cancellationToken);

    [HttpPut("foto")]
    [DisableFormValueModelBinding]
    [Consumes("multipart/form-data")]
    [EndpointSummary("Envia ou substitui a própria foto de perfil (troca auditada em _usuarios_hist).")]
    [EndpointDescription("Mesmas regras, limites e respostas de PUT /api/Usuarios/{id}/foto: multipart com um único campo 'arquivo' (JPEG, PNG " +
        "ou WebP), regravado em WebP sem metadados. 400 multipart inválido, 413 acima do limite, 415 formato não suportado, 422 imagem " +
        "inválida, 429 excesso de envios, 503 armazenamento indisponível.")]
    [ProducesResponseType<MeusDadosDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status413PayloadTooLarge)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status415UnsupportedMediaType)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status429TooManyRequests)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status503ServiceUnavailable)]
    public async Task<IActionResult> EnviarFoto(CancellationToken cancellationToken)
    {
        var eu = User.UsuarioId();
        var resultado = await EnviarFotoAsync(eu, eu, cancellationToken);
        // Responde como GET /api/Me (fotoUrl em /api/Me/foto), não com o item administrativo de /api/Usuarios.
        return resultado is OkObjectResult ? Ok(await Mediator.Send(new ObterMeusDadosQuery(eu), cancellationToken)) : resultado;
    }

    [HttpDelete("foto")]
    [EndpointSummary("Remove a própria foto de perfil (remoção auditada em _usuarios_hist; o arquivo é apagado).")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public Task<IActionResult> ExcluirFoto(CancellationToken cancellationToken)
    {
        var eu = User.UsuarioId();
        return ExcluirFotoAsync(eu, eu, cancellationToken);
    }

    [HttpGet("Eventos")]
    [EndpointSummary("Lista os eventos dos quais o usuário autenticado participa.")]
    [EndpointDescription("Somente cadastros ativos em que o usuário é participante ativo, passados e futuros, em ordem de data. Cada item traz titulo, descricao, data, " +
        "local, composição do valor por membro (inclusive itensAdicionais), a própria cobrança (minhaCobranca, nula sem valor ou isenta) e as próprias devoluções " +
        "(minhasDevolucoes, [] sem nenhuma); nunca os demais participantes, o total ou os lançamentos de outros. Sem eventos: items: [].")]
    [ProducesResponseType<MeusEventosResponse>(StatusCodes.Status200OK)]
    public async Task<ActionResult<MeusEventosResponse>> ListarEventos(CancellationToken cancellationToken) =>
        Ok(await Mediator.Send(new ListarMeusEventosQuery(User.UsuarioId()), cancellationToken));

    [HttpGet("Eventos/{id:guid}")]
    [EndpointSummary("Consulta um evento do qual o usuário autenticado participa (o eventoId das notificações).")]
    [EndpointDescription("Mesma representação de GET /api/Me/Eventos. 404, com a mesma resposta, para evento inexistente, excluído, de que o " +
        "usuário não participa ou do qual foi removido. Eventos passados continuam consultáveis.")]
    [ProducesResponseType<EventoParticipanteDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<EventoParticipanteDto>> ObterEvento(Guid id, CancellationToken cancellationToken)
    {
        var evento = await Mediator.Send(new ObterMeuEventoQuery(User.UsuarioId(), id), cancellationToken);
        return evento is null
            ? NotFound(new ProblemDetails { Title = "Evento não encontrado.", Status = StatusCodes.Status404NotFound })
            : Ok(evento);
    }
}
