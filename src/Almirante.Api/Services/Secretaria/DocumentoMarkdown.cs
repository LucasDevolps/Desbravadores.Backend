using System.Text;
using Markdig;
using Markdig.Extensions.Tables;
using Markdig.Syntax;
using Markdig.Syntax.Inlines;

namespace Almirante.Api.Services.Secretaria;

public enum EstruturaDocumento
{
    Textual = 1,
    Tabular = 2,
}

// Modelo mínimo do Markdown salvo (issue #231), o mesmo para os quatro formatos de exportação.
public abstract record BlocoDocumento;

public sealed record Trecho(string Texto, bool Negrito = false, bool Italico = false, bool Codigo = false);

public sealed record TituloBloco(int Nivel, IReadOnlyList<Trecho> Trechos) : BlocoDocumento
{
    public string Texto => string.Concat(Trechos.Select(t => t.Texto));
}

public sealed record ParagrafoBloco(IReadOnlyList<Trecho> Trechos, bool Citacao = false) : BlocoDocumento;

public sealed record ItemListaBloco(int Nivel, string Marcador, IReadOnlyList<Trecho> Trechos) : BlocoDocumento;

public sealed record CodigoBloco(string Texto) : BlocoDocumento;

public sealed record SeparadorBloco : BlocoDocumento;

// Primeira linha = cabeçalho. Todas as linhas têm o mesmo número de colunas (células ausentes viram vazias).
public sealed record TabelaBloco(IReadOnlyList<IReadOnlyList<string>> Linhas, string? Titulo) : BlocoDocumento
{
    public int Colunas => Linhas.Count == 0 ? 0 : Linhas[0].Count;
}

public static class DocumentoMarkdown
{
    private static readonly MarkdownPipeline Pipeline = new MarkdownPipelineBuilder().UsePipeTables().UseGridTables().Build();

    public static IReadOnlyList<BlocoDocumento> Ler(string markdown)
    {
        var blocos = new List<BlocoDocumento>();
        string? ultimoTitulo = null;
        foreach (var bloco in Markdown.Parse(markdown ?? string.Empty, Pipeline))
        {
            Converter(bloco, blocos, 0, ref ultimoTitulo, citacao: false);
        }

        return blocos;
    }

    // Tabular: ao menos uma tabela e, fora delas, só títulos de seção. Documento misto (parágrafos e tabela) é textual.
    public static EstruturaDocumento Estrutura(IReadOnlyList<BlocoDocumento> blocos) =>
        blocos.Any(b => b is TabelaBloco) && blocos.All(b => b is TabelaBloco or TituloBloco)
            ? EstruturaDocumento.Tabular
            : EstruturaDocumento.Textual;

    public static EstruturaDocumento Estrutura(string markdown) => Estrutura(Ler(markdown));

    private static void Converter(Block bloco, List<BlocoDocumento> saida, int nivelLista, ref string? ultimoTitulo, bool citacao)
    {
        switch (bloco)
        {
            case HeadingBlock h:
                var titulo = new TituloBloco(h.Level, Trechos(h.Inline));
                ultimoTitulo = titulo.Texto;
                saida.Add(titulo);
                break;
            case Table t:
                saida.Add(Tabela(t, ultimoTitulo));
                break;
            case ParagraphBlock p:
                saida.Add(new ParagrafoBloco(Trechos(p.Inline), citacao));
                break;
            case ListBlock lista:
                var numero = int.TryParse(lista.OrderedStart, out var inicio) ? inicio : 1;
                foreach (var item in lista.OfType<ListItemBlock>())
                {
                    var marcador = lista.IsOrdered ? $"{numero++}." : "•";
                    var primeiro = true;
                    foreach (var filho in item)
                    {
                        if (primeiro && filho is ParagraphBlock pi)
                        {
                            saida.Add(new ItemListaBloco(nivelLista, marcador, Trechos(pi.Inline)));
                            primeiro = false;
                            continue;
                        }

                        Converter(filho, saida, nivelLista + 1, ref ultimoTitulo, citacao);
                    }

                    if (primeiro)
                    {
                        saida.Add(new ItemListaBloco(nivelLista, marcador, []));
                    }
                }

                break;
            case QuoteBlock q:
                foreach (var filho in q)
                {
                    Converter(filho, saida, nivelLista, ref ultimoTitulo, citacao: true);
                }

                break;
            case CodeBlock c:
                saida.Add(new CodigoBloco(string.Join("\n", c.Lines.Lines.Take(c.Lines.Count).Select(l => l.ToString()))));
                break;
            case ThematicBreakBlock:
                saida.Add(new SeparadorBloco());
                break;
            case ContainerBlock container:
                foreach (var filho in container)
                {
                    Converter(filho, saida, nivelLista, ref ultimoTitulo, citacao);
                }

                break;
            case LeafBlock folha when folha.Lines.Count > 0:
                saida.Add(new ParagrafoBloco([new Trecho(string.Join("\n", folha.Lines.Lines.Take(folha.Lines.Count).Select(l => l.ToString())))], citacao));
                break;
        }
    }

    private static TabelaBloco Tabela(Table tabela, string? titulo)
    {
        var linhas = tabela.OfType<TableRow>()
            .Select(r => r.OfType<TableCell>().Select(c => string.Join(" ", c.OfType<ParagraphBlock>().Select(p => Texto(p.Inline)))).ToList())
            .ToList();
        var colunas = linhas.Count == 0 ? 0 : linhas.Max(l => l.Count);
        foreach (var linha in linhas)
        {
            while (linha.Count < colunas)
            {
                linha.Add(string.Empty);
            }
        }

        return new TabelaBloco(linhas, titulo);
    }

    public static string Texto(ContainerInline? inline) => string.Concat(Trechos(inline).Select(t => t.Texto));

    private static List<Trecho> Trechos(ContainerInline? raiz)
    {
        var trechos = new List<Trecho>();
        Percorrer(raiz, false, false, trechos);
        return trechos;
    }

    private static void Percorrer(Inline? inicio, bool negrito, bool italico, List<Trecho> saida)
    {
        if (inicio is ContainerInline container)
        {
            foreach (var filho in container)
            {
                Visitar(filho, negrito, italico, saida);
            }
        }
    }

    private static void Visitar(Inline inline, bool negrito, bool italico, List<Trecho> saida)
    {
        switch (inline)
        {
            case LiteralInline l:
                saida.Add(new Trecho(l.Content.ToString(), negrito, italico));
                break;
            case CodeInline c:
                saida.Add(new Trecho(c.Content, negrito, italico, Codigo: true));
                break;
            case LineBreakInline:
                saida.Add(new Trecho("\n", negrito, italico));
                break;
            case EmphasisInline e:
                Percorrer(e, negrito || e.DelimiterCount >= 2, italico || e.DelimiterCount == 1, saida);
                break;
            case LinkInline link when link.IsImage:
                saida.Add(new Trecho($"[imagem: {Texto(link)}]", negrito, italico));
                break;
            case ContainerInline outro:
                Percorrer(outro, negrito, italico, saida);
                break;
            case HtmlEntityInline entidade:
                saida.Add(new Trecho(entidade.Transcoded.ToString(), negrito, italico));
                break;
            case AutolinkInline auto:
                saida.Add(new Trecho(auto.Url, negrito, italico));
                break;
        }
    }

    // Texto corrido de um bloco: o que o PDF e o DOCX escrevem quando não há formatação a preservar.
    public static string Texto(IReadOnlyList<Trecho> trechos)
    {
        var sb = new StringBuilder();
        foreach (var t in trechos)
        {
            sb.Append(t.Texto);
        }

        return sb.ToString();
    }
}
