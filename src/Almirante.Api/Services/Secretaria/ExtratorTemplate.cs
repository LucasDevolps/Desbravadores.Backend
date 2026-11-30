using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace Almirante.Api.Services.Secretaria;

// Modo template (issue #230): do documento preenchido sobra só a estrutura reutilizável. A saída é montada a partir de elementos reconhecidos
// (títulos com cara de rótulo, campos "Rótulo: valor", cabeçalhos de tabela), nunca copiando valores: parágrafos livres, itens de lista,
// células, citações, código e imagens são descartados. Rótulo ambíguo (com dígitos, longo demais ou com '@') vira um nome neutro e gera
// aviso de revisão. Os avisos nunca citam o texto de origem.
public static partial class ExtratorTemplate
{
    private const int RotuloMaximo = 40;

    public static string Extrair(string markdown, List<string> avisos)
    {
        var sb = new StringBuilder();
        var secao = 0;
        var tabela = 0;
        var descartou = false;
        var neutralizou = false;
        var usados = new HashSet<string>(StringComparer.Ordinal);
        foreach (var bloco in DocumentoMarkdown.Ler(markdown))
        {
            switch (bloco)
            {
                case TituloBloco t:
                    secao++;
                    var titulo = TituloNeutro().IsMatch(t.Texto) ? t.Texto : Rotulo(t.Texto);
                    neutralizou |= titulo is null;
                    sb.Append(new string('#', t.Nivel)).Append(' ').Append(titulo ?? $"Seção {secao}").Append("\n\n");
                    break;
                case ParagrafoBloco p when Campo(DocumentoMarkdown.Texto(p.Trechos)) is { } campo:
                    sb.Append("**").Append(campo).Append(":** ").Append(Marcador(campo, usados)).Append("\n\n");
                    break;
                case ItemListaBloco i when Campo(DocumentoMarkdown.Texto(i.Trechos)) is { } campoLista:
                    sb.Append("- **").Append(campoLista).Append(":** ").Append(Marcador(campoLista, usados)).Append('\n');
                    break;
                case TabelaBloco tb when tb.Colunas > 0:
                    tabela++;
                    var cabecalho = tb.Linhas[0].Select((c, k) =>
                    {
                        var rotulo = Rotulo(c);
                        neutralizou |= rotulo is null && c.Trim().Length > 0;
                        return rotulo ?? $"Coluna {k + 1}";
                    }).ToList();
                    sb.Append(EscritaMarkdown.Tabela([cabecalho, cabecalho.Select(_ => string.Empty).ToList()])).Append('\n');
                    descartou |= tb.Linhas.Count > 1;
                    break;
                default:
                    descartou = true;
                    break;
            }
        }

        if (descartou)
        {
            avisos.Add("Textos preenchidos, linhas de tabela e itens sem rótulo foram removidos; complete o modelo no editor.");
        }

        if (neutralizou)
        {
            avisos.Add("Alguns títulos ou colunas pareciam conter dados preenchidos e receberam nomes neutros; revise-os.");
        }

        var resultado = sb.ToString();
        if (resultado.Trim().Length == 0)
        {
            throw ImportadorDocumento.Ilegivel("Não foi possível reconhecer uma estrutura reutilizável (títulos, campos ou tabelas) no arquivo.");
        }

        return resultado;
    }

    // "Rótulo: valor" com rótulo curto e genérico vira campo; o valor nunca é usado.
    private static string? Campo(string texto)
    {
        var partes = texto.Replace("*", string.Empty).Split(':', 2);
        return partes.Length == 2 ? Rotulo(partes[0]) : null;
    }

    // Rótulo aproveitável: curto, sem dígitos nem '@' (datas, valores, documentos, e-mails). Caso contrário, null.
    public static string? Rotulo(string texto)
    {
        var limpo = Espacos().Replace(texto.Replace("*", string.Empty).Replace("_", " "), " ").Trim().TrimEnd(':').Trim();
        return limpo.Length is > 0 and <= RotuloMaximo && !limpo.Any(char.IsDigit) && !limpo.Contains('@') && limpo.Split(' ').Length <= 6
            ? limpo
            : null;
    }

    public static string Marcador(string rotulo, ISet<string> usados)
    {
        var semAcento = new string(rotulo.Normalize(NormalizationForm.FormD)
            .Where(c => CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark).ToArray()).ToLowerInvariant();
        var nome = NaoAlfanumerico().Replace(semAcento, "_").Trim('_');
        nome = nome.Length == 0 ? "campo" : nome;
        var unico = nome;
        for (var n = 2; !usados.Add(unico); n++)
        {
            unico = $"{nome}_{n}";
        }

        return "{{" + unico + "}}";
    }

    // Os nomes neutros que o próprio conversor gera ("Tabela 3") são estrutura, não dado preenchido.
    [GeneratedRegex(@"^Tabela \d{1,3}$")]
    private static partial Regex TituloNeutro();

    [GeneratedRegex(@"\s+")]
    private static partial Regex Espacos();

    [GeneratedRegex("[^a-z0-9]+")]
    private static partial Regex NaoAlfanumerico();
}
