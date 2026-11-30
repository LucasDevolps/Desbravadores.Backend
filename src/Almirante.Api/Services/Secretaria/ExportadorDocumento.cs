using System.Globalization;
using System.Text;
using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Spreadsheet;
using W = DocumentFormat.OpenXml.Wordprocessing;

namespace Almirante.Api.Services.Secretaria;

public sealed record ArquivoExportado(byte[] Conteudo, string ContentType, string Nome);

// Exportação do Markdown salvo (issue #231): PDF e MD para qualquer documento; DOCX para textual; XLSX para tabular. Nada é buscado fora
// (sem imagens remotas) e nenhum conteúdo é executado: o texto vira texto, inclusive nas células da planilha.
public static class ExportadorDocumento
{
    public const string Pdf = "pdf";
    public const string Md = "md";
    public const string Docx = "docx";
    public const string Xlsx = "xlsx";

    public static readonly IReadOnlyList<string> Todos = [Pdf, Md, Docx, Xlsx];

    public static IReadOnlyList<string> Formatos(EstruturaDocumento estrutura) =>
        estrutura == EstruturaDocumento.Tabular ? [Pdf, Md, Xlsx] : [Pdf, Md, Docx];

    public static string? Normalizar(string? formato) =>
        formato?.Trim().ToLowerInvariant() is { } f && Todos.Contains(f) ? f : null;

    public static ArquivoExportado Exportar(string titulo, string markdown, string formato)
    {
        var nome = NomeArquivo(titulo, formato);
        return formato switch
        {
            Md => new(new UTF8Encoding(false).GetBytes(markdown), "text/markdown; charset=utf-8", nome),
            Docx => new(GerarDocx(titulo, DocumentoMarkdown.Ler(markdown)),
                "application/vnd.openxmlformats-officedocument.wordprocessingml.document", nome),
            Xlsx => new(GerarXlsx(DocumentoMarkdown.Ler(markdown)), "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", nome),
            Pdf => new(PdfSimples.Gerar(titulo, DocumentoMarkdown.Ler(markdown)), "application/pdf", nome),
            _ => throw new ArgumentOutOfRangeException(nameof(formato), formato, "Formato de exportação desconhecido."),
        };
    }

    // Nome do arquivo = título salvo + extensão, sem caracteres que os sistemas de arquivos recusam.
    public static string NomeArquivo(string titulo, string formato)
    {
        var invalidos = new HashSet<char>(Path.GetInvalidFileNameChars().Concat(['/', '\\', ':', '*', '?', '"', '<', '>', '|']));
        var limpo = new string(titulo.Select(c => char.IsControl(c) || invalidos.Contains(c) ? '_' : c).ToArray()).Trim(' ', '.');
        if (limpo.Length > 100)
        {
            limpo = limpo[..100].TrimEnd(' ', '.');
        }

        return (limpo.Length == 0 ? "documento" : limpo) + "." + formato;
    }

    private static byte[] GerarDocx(string titulo, IReadOnlyList<BlocoDocumento> blocos)
    {
        using var memoria = new MemoryStream();
        using (var doc = WordprocessingDocument.Create(memoria, WordprocessingDocumentType.Document))
        {
            var principal = doc.AddMainDocumentPart();
            principal.Document = new W.Document(new W.Body());
            var corpo = principal.Document.Body!;
            doc.PackageProperties.Title = titulo;
            principal.AddNewPart<StyleDefinitionsPart>().Styles = new W.Styles(Enumerable.Range(1, 6).Select(n => new W.Style(
                new W.StyleName { Val = $"heading {n}" }, new W.BasedOn { Val = "Normal" }, new W.NextParagraphStyle { Val = "Normal" },
                new W.PrimaryStyle(), new W.StyleParagraphProperties(new W.KeepNext(), new W.OutlineLevel { Val = n - 1 }),
                new W.StyleRunProperties(new W.Bold(), new W.FontSize { Val = Math.Max(24, 36 - (n - 1) * 4).ToString(CultureInfo.InvariantCulture) }))
            {
                Type = W.StyleValues.Paragraph, StyleId = $"Heading{n}",
            }));
            principal.AddNewPart<NumberingDefinitionsPart>().Numbering = new W.Numbering(
                Lista(1, W.NumberFormatValues.Bullet), Lista(2, W.NumberFormatValues.Decimal),
                new W.NumberingInstance(new W.AbstractNumId { Val = 1 }) { NumberID = 1 },
                new W.NumberingInstance(new W.AbstractNumId { Val = 2 }) { NumberID = 2 });
            foreach (var bloco in blocos)
            {
                switch (bloco)
                {
                    case TituloBloco t:
                        var paragrafoTitulo = Paragrafo(t.Trechos);
                        paragrafoTitulo.PrependChild(new W.ParagraphProperties(new W.ParagraphStyleId { Val = $"Heading{Math.Clamp(t.Nivel, 1, 6)}" }));
                        corpo.Append(paragrafoTitulo);
                        break;
                    case ParagrafoBloco p:
                        corpo.Append(Paragrafo(p.Trechos, recuo: p.Citacao ? 720 : 0, italico: p.Citacao));
                        break;
                    case ItemListaBloco i:
                        var item = Paragrafo(i.Trechos);
                        item.PrependChild(new W.ParagraphProperties(new W.NumberingProperties(
                            new W.NumberingLevelReference { Val = Math.Min(i.Nivel, 3) }, new W.NumberingId { Val = i.Marcador == "•" ? 1 : 2 })));
                        corpo.Append(item);
                        break;
                    case CodigoBloco c:
                        foreach (var linha in c.Texto.Split('\n'))
                        {
                            corpo.Append(Paragrafo([new Trecho(linha, Codigo: true)]));
                        }

                        break;
                    case SeparadorBloco:
                        corpo.Append(Paragrafo([new Trecho(new string('_', 40))]));
                        break;
                    case TabelaBloco tabela:
                        corpo.Append(TabelaDocx(tabela));
                        corpo.Append(new W.Paragraph());
                        break;
                }
            }
        }

        return memoria.ToArray();
    }

    // Lista nativa do Word (marcador ou numeração decimal), quatro níveis de recuo.
    private static W.AbstractNum Lista(int id, W.NumberFormatValues formato) =>
        new(Enumerable.Range(0, 4).Select(nivel => new W.Level(
            new W.StartNumberingValue { Val = 1 }, new W.NumberingFormat { Val = formato },
            new W.LevelText { Val = formato == W.NumberFormatValues.Bullet ? "•" : $"%{nivel + 1}." },
            new W.PreviousParagraphProperties(new W.Indentation { Left = (360 * (nivel + 1)).ToString(CultureInfo.InvariantCulture), Hanging = "360" }))
        {
            LevelIndex = nivel,
        }))
        {
            AbstractNumberId = id,
        };

    private static W.Paragraph Paragrafo(IEnumerable<Trecho> trechos, int recuo = 0, int? tamanho = null, bool italico = false)
    {
        var paragrafo = new W.Paragraph();
        if (recuo > 0)
        {
            paragrafo.Append(new W.ParagraphProperties(new W.Indentation { Left = recuo.ToString(CultureInfo.InvariantCulture) }));
        }

        foreach (var trecho in trechos)
        {
            var partes = trecho.Texto.Split('\n');
            for (var i = 0; i < partes.Length; i++)
            {
                if (i > 0)
                {
                    paragrafo.Append(new W.Run(new W.Break()));
                }

                var props = new W.RunProperties();
                if (trecho.Negrito) props.Append(new W.Bold());
                if (trecho.Italico || italico) props.Append(new W.Italic());
                if (trecho.Codigo) props.Append(new W.RunFonts { Ascii = "Courier New", HighAnsi = "Courier New" });
                if (tamanho is { } t) props.Append(new W.FontSize { Val = t.ToString(CultureInfo.InvariantCulture) });
                paragrafo.Append(new W.Run(props, new W.Text(partes[i]) { Space = SpaceProcessingModeValues.Preserve }));
            }
        }

        return paragrafo;
    }

    private static W.Table TabelaDocx(TabelaBloco tabela)
    {
        var borda = () => new W.TableBorders(
            new W.TopBorder { Val = W.BorderValues.Single, Size = 4 }, new W.BottomBorder { Val = W.BorderValues.Single, Size = 4 },
            new W.LeftBorder { Val = W.BorderValues.Single, Size = 4 }, new W.RightBorder { Val = W.BorderValues.Single, Size = 4 },
            new W.InsideHorizontalBorder { Val = W.BorderValues.Single, Size = 4 }, new W.InsideVerticalBorder { Val = W.BorderValues.Single, Size = 4 });
        var resultado = new W.Table(new W.TableProperties(borda(), new W.TableWidth { Type = W.TableWidthUnitValues.Pct, Width = "5000" }));
        for (var r = 0; r < tabela.Linhas.Count; r++)
        {
            var linha = new W.TableRow();
            foreach (var celula in tabela.Linhas[r])
            {
                linha.Append(new W.TableCell(Paragrafo([new Trecho(celula, Negrito: r == 0)])));
            }

            resultado.Append(linha);
        }

        return resultado;
    }

    private static byte[] GerarXlsx(IReadOnlyList<BlocoDocumento> blocos)
    {
        var tabelas = blocos.OfType<TabelaBloco>().ToList();
        using var memoria = new MemoryStream();
        using (var planilha = SpreadsheetDocument.Create(memoria, SpreadsheetDocumentType.Workbook))
        {
            var livro = planilha.AddWorkbookPart();
            livro.Workbook = new Workbook();
            var abas = livro.Workbook.AppendChild(new Sheets());
            var nomes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (var i = 0; i < tabelas.Count; i++)
            {
                var parte = livro.AddNewPart<WorksheetPart>();
                var dados = new SheetData();
                for (var r = 0; r < tabelas[i].Linhas.Count; r++)
                {
                    var linha = new Row { RowIndex = (uint)(r + 1) };
                    for (var c = 0; c < tabelas[i].Linhas[r].Count; c++)
                    {
                        var valor = tabelas[i].Linhas[r][c];
                        if (valor.Length == 0)
                        {
                            continue;
                        }

                        // Sempre texto (InlineString): nada vira fórmula, nem valor que começa com = + - @.
                        linha.Append(new Cell(new InlineString(new Text(valor) { Space = SpaceProcessingModeValues.Preserve }))
                        {
                            CellReference = Coluna(c) + (r + 1).ToString(CultureInfo.InvariantCulture), DataType = CellValues.InlineString,
                        });
                    }

                    dados.Append(linha);
                }

                parte.Worksheet = new Worksheet(dados);
                abas.Append(new Sheet { Id = livro.GetIdOfPart(parte), SheetId = (uint)(i + 1), Name = NomeAba(tabelas[i].Titulo, i, nomes) });
            }
        }

        return memoria.ToArray();
    }

    public static string Coluna(int indice)
    {
        var nome = string.Empty;
        for (var n = indice + 1; n > 0; n = (n - 1) / 26)
        {
            nome = (char)('A' + (n - 1) % 26) + nome;
        }

        return nome;
    }

    public static string NomeAba(string? titulo, int indice, ISet<string> usados)
    {
        var baseNome = new string((titulo ?? string.Empty).Where(c => !"[]:*?/\\".Contains(c) && !char.IsControl(c)).ToArray()).Trim().Trim('\'');
        if (baseNome.Length == 0)
        {
            baseNome = $"Tabela {indice + 1}";
        }

        baseNome = baseNome.Length > 31 ? baseNome[..31] : baseNome;
        var nome = baseNome;
        for (var n = 2; !usados.Add(nome); n++)
        {
            var sufixo = $" ({n})";
            nome = (baseNome.Length + sufixo.Length > 31 ? baseNome[..(31 - sufixo.Length)] : baseNome) + sufixo;
        }

        return nome;
    }
}
