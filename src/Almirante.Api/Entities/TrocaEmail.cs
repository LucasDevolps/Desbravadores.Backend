namespace Almirante.Api.Entities;

public enum StatusTrocaEmail
{
    Pendente = 1,
    Concluida = 2,
    Cancelada = 3,
    Expirada = 4,
    Bloqueada = 5,
}

// Troca verificada do e-mail de login pelo titular (issue #196). Só os hashes dos códigos são guardados; a troca só vale depois de confirmar
// os dois endereços, dentro do prazo e do limite de tentativas. No máximo uma pendente por usuário (índice único filtrado).
public sealed class TrocaEmail
{
    public Guid Id { get; set; }
    public Guid UsuarioId { get; set; }
    public string EmailNovo { get; set; } = string.Empty;
    public string EmailNovoNormalizado { get; set; } = string.Empty;
    public string Sal { get; set; } = string.Empty;
    public string CodigoAtualHash { get; set; } = string.Empty;
    public string CodigoNovoHash { get; set; } = string.Empty;
    public int Tentativas { get; set; }
    public StatusTrocaEmail Status { get; set; } = StatusTrocaEmail.Pendente;

    // SecurityVersion do titular na solicitação: troca de senha ou de e-mail depois disso invalida a confirmação.
    public long SecurityVersion { get; set; }
    public string IpSolicitacao { get; set; } = string.Empty;
    public DateTime SolicitadaEmUtc { get; set; }
    public DateTime ExpiraEmUtc { get; set; }
    public DateTime? EncerradaEmUtc { get; set; }
    public string? MotivoEncerramento { get; set; }
    public byte[] Versao { get; set; } = [];
}
