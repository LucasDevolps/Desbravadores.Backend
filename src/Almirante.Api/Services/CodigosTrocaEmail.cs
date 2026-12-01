using System.Security.Cryptography;
using System.Text;

namespace Almirante.Api.Services;

// Códigos de uso único da troca de e-mail (issue #196): seis dígitos aleatórios, guardados só como HMAC-SHA256 com sal por solicitação e
// comparados em tempo constante. Força bruta é contida pelo limite de tentativas e pela expiração.
public static class CodigosTrocaEmail
{
    public const int Digitos = 6;
    public const int TentativasMaximas = 5;
    public const int ValidadeMinutos = 15;
    public const int SolicitacoesPorHora = 3;

    public static string NovoCodigo() => RandomNumberGenerator.GetInt32(0, 1_000_000).ToString("D6");

    public static string NovoSal() => Convert.ToHexString(RandomNumberGenerator.GetBytes(16));

    public static string Hash(string sal, string codigo) =>
        Convert.ToHexString(HMACSHA256.HashData(Convert.FromHexString(sal), Encoding.UTF8.GetBytes(codigo)));

    public static bool Confere(string sal, string? codigo, string hashEsperado)
    {
        var informado = codigo?.Trim() ?? string.Empty;
        if (informado.Length != Digitos || !informado.All(char.IsAsciiDigit))
        {
            return false;
        }

        return CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(Hash(sal, informado)), Encoding.ASCII.GetBytes(hashEsperado));
    }

    // Endereço mostrado na consulta da troca pendente: só o começo do usuário e o domínio.
    public static string Mascarar(string email)
    {
        var arroba = email.IndexOf('@');
        if (arroba <= 0)
        {
            return "***";
        }

        var usuario = email[..arroba];
        return (usuario.Length <= 2 ? usuario[..1] : usuario[..2]) + "***" + email[arroba..];
    }
}
