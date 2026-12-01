using System.Globalization;
using Almirante.Api.Security;

namespace Almirante.Api.Services;

public enum EnderecoConfirmacao
{
    Atual = 1,
    Novo = 2,
}

// Código de confirmação da troca de e-mail a entregar num endereço (issue #196). ToString nunca mostra o código nem o endereço.
public sealed record ConfirmacaoTrocaEmail(string Destinatario, string NomeTitular, EnderecoConfirmacao Endereco, string Codigo, DateTime ExpiraEmUtc)
{
    public override string ToString() => $"{nameof(ConfirmacaoTrocaEmail)} {Endereco} {ConteudoSensivelAttribute.MarcadorOmitido}";
}

public sealed class EntregaEmailIndisponivelException() : Exception("Entrega de e-mail indisponível.");

// Contrato de envio dos códigos (issue #196). A troca só começa quando Disponivel é true, e qualquer falha do envio desfaz a solicitação:
// o endereço atual continua valendo. Implementações nunca registram o código em log, console ou auditoria.
public interface IEntregaConfirmacaoEmail
{
    bool Disponivel { get; }

    Task EnviarAsync(ConfirmacaoTrocaEmail confirmacao, CancellationToken ct);
}

// Implementação registrada enquanto o projeto não tem provedor de e-mail (docs/senhas.md, "E-mail: preparado e desabilitado"): a troca pelo
// titular responde 503 e a troca administrativa (PUT /api/Usuarios/{id}) continua sendo o caminho. Ao configurar um provedor, registre outra
// implementação de IEntregaConfirmacaoEmail no lugar desta.
public sealed class EntregaEmailIndisponivel : IEntregaConfirmacaoEmail
{
    public bool Disponivel => false;

    public Task EnviarAsync(ConfirmacaoTrocaEmail confirmacao, CancellationToken ct) => throw new EntregaEmailIndisponivelException();
}

// Texto dos e-mails de confirmação, pronto para o provedor. O código só vai no e-mail; nunca na resposta da API.
public static class ModeloConfirmacaoTrocaEmail
{
    public static MensagemEmail Montar(ConfirmacaoTrocaEmail c)
    {
        var validade = c.ExpiraEmUtc.ToString("dd/MM/yyyy 'às' HH:mm 'UTC'", CultureInfo.InvariantCulture);
        var contexto = c.Endereco == EnderecoConfirmacao.Atual
            ? "Recebemos um pedido para trocar o e-mail de acesso da sua conta no sistema do clube. Este é o endereço atual."
            : "Este endereço foi informado como o novo e-mail de acesso de uma conta no sistema do clube.";
        return new MensagemEmail(
            "Código para confirmar a troca do e-mail de acesso",
            $"Olá, {c.NomeTitular}.\n\n{contexto}\n\nCódigo de confirmação: {c.Codigo}\n\nO código vale até {validade} e só funciona junto com o " +
            "código enviado ao outro endereço. Se você não pediu esta troca, ignore este e-mail e avise a administração do clube: nada muda sem " +
            "as duas confirmações.");
    }
}
