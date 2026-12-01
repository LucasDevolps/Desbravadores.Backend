using System.Text.Json.Serialization;
using Almirante.Api.Security;
using MediatR;
using Microsoft.AspNetCore.Mvc.ModelBinding.Validation;

namespace Almirante.Api.Dtos;

// Troca verificada do e-mail de login pelo titular (issue #196). Os nomes dos campos contêm "senha" ou "email", então a auditoria HTTP os
// omite; as rotas também são [ConteudoSensivel]. ToString nunca mostra senha, código nem endereço.
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed class SolicitarTrocaEmailRequest : IRequest<TrocaEmailPendenteDto>
{
    public string? NovoEmail { get; set; }
    public string? SenhaAtualSolicitante { get; set; }
    [JsonIgnore, ValidateNever] public ContextoSolicitanteSenha Contexto { get; set; } = null!;

    public override string ToString() => $"{nameof(SolicitarTrocaEmailRequest)} {ConteudoSensivelAttribute.MarcadorOmitido}";
}

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed class ConfirmarTrocaEmailRequest : IRequest<Unit>
{
    public string? CodigoEmailAtual { get; set; }
    public string? CodigoEmailNovo { get; set; }
    [JsonIgnore, ValidateNever] public ContextoSolicitanteSenha Contexto { get; set; } = null!;

    public override string ToString() => $"{nameof(ConfirmarTrocaEmailRequest)} {ConteudoSensivelAttribute.MarcadorOmitido}";
}

public sealed record CancelarTrocaEmailRequest(Guid UsuarioId) : IRequest<bool>;

public sealed record ObterTrocaEmailQuery(Guid UsuarioId) : IRequest<TrocaEmailPendenteDto?>;

// Troca pendente do próprio usuário. emailNovo vem mascarado; os códigos nunca saem pela API.
public sealed record TrocaEmailPendenteDto(string EmailNovo, DateTime SolicitadaEmUtc, DateTime ExpiraEmUtc, int TentativasRestantes);
