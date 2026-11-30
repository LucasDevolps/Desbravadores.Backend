using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Almirante.Api.Dtos;
using Almirante.Api.Entities;
using Almirante.Api.Validation.Usuarios;

namespace Almirante.Api.Services;

// Regras puras do acervo da Secretaria (issue #228): limites, normalização, hash da criação idempotente e mapeamento para os DTOs.
public static class RegrasSecretaria
{
    public const int TituloMaximo = 200;
    public const int TipoMaximo = 100;
    public const int ConteudoMaximo = 500_000;
    public const int JustificativaMaximo = 255;
    public const int BuscaMaximo = 100;
    public const int IdempotencyKeyTamanho = 36;
    public const int PageSizePadrao = 20;
    public const int PageSizeMaximo = 100;

    public const string AcaoCriacao = "CriacaoDocumento";
    public const string AcaoAlteracao = "AlteracaoDocumento";
    public const string AcaoExclusao = "ExclusaoDocumento";

    // Markdown aceita tabulação e quebras de linha; o resto precisa caber em varchar (code page 1252), sem emojis nem controles.
    public static bool ConteudoNaPagina1252(string? conteudo) =>
        conteudo is not null && TextoVarchar.CabeNaPagina1252(conteudo.Replace('\t', ' '), permitirQuebraDeLinha: true);

    public static (string Titulo, string Tipo, string Conteudo) Normalizar(DocumentoConteudoRequest r) =>
        (r.Titulo!.Trim(), r.Tipo!.Trim(), r.Conteudo!.ReplaceLineEndings("\n"));

    // Mesma requisição lógica = mesmo hash, independentemente de espaços nas bordas do título e do tipo ou do fim de linha do conteúdo.
    public static string Hash(string titulo, string tipo, string conteudo)
    {
        var canonico = JsonSerializer.Serialize(new { v = "documento.v1", titulo, tipo, conteudo }, JsonSerializerOptions.Web);
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(canonico)));
    }

    public static DocumentoResumoDto Resumo(DocumentoSecretaria d, PessoaResumoDto autor, Secretaria.EstruturaDocumento estrutura) => new()
    {
        Id = d.Id, Titulo = d.Titulo, Tipo = d.Tipo, Autor = autor,
        CriadoEmUtc = DateTime.SpecifyKind(d.CriadoEmUtc, DateTimeKind.Utc),
        AtualizadoEmUtc = DateTime.SpecifyKind(d.AtualizadoEmUtc, DateTimeKind.Utc),
        Versao = EventoRegras.VersaoParaTexto(d.Versao),
        FormatosExportacao = Secretaria.ExportadorDocumento.Formatos(estrutura),
    };

    public static DocumentoDto Detalhe(DocumentoSecretaria d, PessoaResumoDto autor) => new()
    {
        Id = d.Id, Titulo = d.Titulo, Tipo = d.Tipo, Conteudo = d.Conteudo, Autor = autor,
        CriadoEmUtc = DateTime.SpecifyKind(d.CriadoEmUtc, DateTimeKind.Utc),
        AtualizadoEmUtc = DateTime.SpecifyKind(d.AtualizadoEmUtc, DateTimeKind.Utc),
        Versao = EventoRegras.VersaoParaTexto(d.Versao),
        FormatosExportacao = Secretaria.ExportadorDocumento.Formatos(Estrutura(d)),
    };

    // Issue #231: a estrutura gravada; documento anterior à #231 (sem estrutura gravada) é avaliado pelo conteúdo.
    public static Secretaria.EstruturaDocumento Estrutura(DocumentoSecretaria d) =>
        d.EstruturaConteudo is { } e ? (Secretaria.EstruturaDocumento)e : Secretaria.DocumentoMarkdown.Estrutura(d.Conteudo);
}
