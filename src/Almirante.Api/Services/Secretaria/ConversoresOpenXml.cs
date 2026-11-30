using System.Globalization;
using System.Text;
using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using S = DocumentFormat.OpenXml.Spreadsheet;
using W = DocumentFormat.OpenXml.Wordprocessing;

namespace Almirante.Api.Services.Secretaria;

// Escrita de Markdown compartilhada pelos conversores: tabelas com '|' escapado e células numa linha só.
public static class EscritaMarkdown
{
    public const int CelulasMaximas = 200_000;

    public static string Tabela(IReadOnlyList<IReadOnlyList<string>> linhas)
    {
        if (linhas.Count == 0)
        {
            return string.Empty;
        }

        var colunas = linhas.Max(l => l.Count);
        var sb = new StringBuilder();
        void Linha(IEnumerable<string> celulas) =>
            sb.Append("| ").Append(string.Join(" | ", celulas.Select(Celula))).Append(" |\n");

        Linha(Completar(linhas[0], colunas));
        sb.Append('|').Append(string.Concat(Enumerable.Repeat(" --- |", colunas))).Append('\n');
        foreach (var linha in linhas.Skip(1))
        {
            Linha(Completar(linha, colunas));
        }

        return sb.ToString();
    }

    private static IEnumerable<string> Completar(IReadOnlyList<string> linha, int colunas) =>
        linha.Concat(Enumerable.Repeat(string.Empty, colunas - linha.Count));

    public static string Celula(string texto) =>
        texto.Replace("\r", string.Empty).Replace("\n", " ").Replace("|", "\\|").Trim();
}

public static class ConversorDocx
{
    public static string Converter(byte[] conteudo, List<string> avisos, CancellationToken ct)
    {
        using var doc = WordprocessingDocument.Open(new MemoryStream(conteudo), false);
        var corpo = doc.MainDocumentPart?.Document?.Body ?? throw ImportadorDocumento.Corrompido();
        var estilos = doc.MainDocumentPart!.StyleDefinitionsPart?.Styles?.Elements<W.Style>()
            .Where(s => s.StyleId?.Value is not null)
            .ToDictionary(s => s.StyleId!.Value!, s => s.StyleName?.Val?.Value ?? string.Empty, StringComparer.OrdinalIgnoreCase)
            ?? new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var numeracao = doc.MainDocumentPart.NumberingDefinitionsPart?.Numbering;
        if (corpo.Descendants<W.Drawing>().Any() || corpo.Descendants<DocumentFormat.OpenXml.Vml.ImageData>().Any())
        {
            avisos.Add("Imagens do documento não foram importadas.");
        }

        var sb = new StringBuilder();
        foreach (var elemento in corpo.ChildElements)
        {
            ct.ThrowIfCancellationRequested();
            switch (elemento)
            {
                case W.Paragraph p:
                    var linha = Paragrafo(p, estilos, numeracao);
                    if (linha is not null)
                    {
                        sb.Append(linha).Append("\n\n");
                    }

                    break;
                case W.Table t:
                    var linhas = t.Elements<W.TableRow>()
                        .Select(r => (IReadOnlyList<string>)r.Elements<W.TableCell>()
                            .Select(c => string.Join(" ", c.Elements<W.Paragraph>().Select(x => Texto(x, markdown: false)).Where(x => x.Length > 0)))
                            .ToList())
                        .Where(r => r.Count > 0)
                        .ToList();
                    if (linhas.Sum(l => l.Count) > EscritaMarkdown.CelulasMaximas)
                    {
                        throw new Infrastructure.ApiProblemException(StatusCodes.Status413PayloadTooLarge, "Arquivo grande demais.",
                            "A tabela passa do limite de células da importação.", extensions: new Dictionary<string, object?> { ["motivo"] = "limite" });
                    }

                    sb.Append(EscritaMarkdown.Tabela(linhas)).Append('\n');
                    break;
            }
        }

        return sb.ToString();
    }

    private static string? Paragrafo(W.Paragraph p, IReadOnlyDictionary<string, string> estilos, W.Numbering? numeracao)
    {
        var texto = Texto(p, markdown: true).Trim();
        if (texto.Length == 0)
        {
            return null;
        }

        var props = p.ParagraphProperties;
        var nomeEstilo = props?.ParagraphStyleId?.Val?.Value is { } id && estilos.TryGetValue(id, out var nome) ? nome.ToLowerInvariant() : string.Empty;
        var nivelTitulo = nomeEstilo switch
        {
            "title" or "título" => 1,
            _ when nomeEstilo.StartsWith("heading ", StringComparison.Ordinal) && int.TryParse(nomeEstilo[8..], out var n) => Math.Clamp(n, 1, 6),
            _ => props?.OutlineLevel?.Val?.Value is { } o && o < 6 ? o + 1 : 0,
        };
        if (nivelTitulo > 0)
        {
            return new string('#', nivelTitulo) + " " + Texto(p, markdown: false).Trim();
        }

        if (props?.NumberingProperties is { } numero)
        {
            var nivel = numero.NumberingLevelReference?.Val?.Value ?? 0;
            var marcador = Ordenada(numeracao, numero.NumberingId?.Val?.Value, nivel) ? "1." : "-";
            return new string(' ', nivel * 2) + marcador + " " + texto;
        }

        // Lista digitada à mão ("• item"), sem numeração do Word.
        return texto.StartsWith('•') ? "- " + texto[1..].TrimStart() : texto;
    }

    private static bool Ordenada(W.Numbering? numeracao, int? numId, int nivel)
    {
        if (numeracao is null || numId is null)
        {
            return false;
        }

        var abstrato = numeracao.Elements<W.NumberingInstance>().FirstOrDefault(n => n.NumberID?.Value == numId)?.AbstractNumId?.Val?.Value;
        var formato = numeracao.Elements<W.AbstractNum>().FirstOrDefault(a => a.AbstractNumberId?.Value == abstrato)?
            .Elements<W.Level>().FirstOrDefault(l => l.LevelIndex?.Value == nivel)?.NumberingFormat?.Val?.Value;
        return formato is not null && formato != W.NumberFormatValues.Bullet && formato != W.NumberFormatValues.None;
    }

    // Texto de um parágrafo; com markdown, negrito e itálico viram ** e *.
    public static string Texto(OpenXmlElement paragrafo, bool markdown)
    {
        var sb = new StringBuilder();
        foreach (var run in paragrafo.Descendants<W.Run>())
        {
            var texto = new StringBuilder();
            foreach (var filho in run.ChildElements)
            {
                switch (filho)
                {
                    case W.Text t:
                        texto.Append(t.Text);
                        break;
                    case W.TabChar:
                        texto.Append('\t');
                        break;
                    case W.Break or W.CarriageReturn:
                        texto.Append(markdown ? "  \n" : " ");
                        break;
                }
            }

            var valor = texto.ToString();
            if (!markdown || valor.Trim().Length == 0)
            {
                sb.Append(valor);
                continue;
            }

            var negrito = run.RunProperties?.Bold is { } b && (b.Val?.Value ?? true);
            var italico = run.RunProperties?.Italic is { } i && (i.Val?.Value ?? true);
            var marca = negrito && italico ? "***" : negrito ? "**" : italico ? "*" : string.Empty;
            var inicio = valor.Length - valor.TrimStart().Length;
            var fim = valor.TrimEnd().Length;
            sb.Append(valor[..inicio]).Append(marca).Append(valor[inicio..fim]).Append(marca).Append(valor[fim..]);
        }

        return sb.ToString();
    }
}

public static class ConversorXlsx
{
    // Formatos de número nativos do Excel que são datas.
    private static readonly HashSet<uint> FormatosData = [14, 15, 16, 17, 22, 27, 30, 36, 50, 57];

    // nomesDeAba = false (modo template): as seções recebem nomes neutros, porque o nome da aba pode carregar dado preenchido.
    public static string Converter(byte[] conteudo, List<string> avisos, CancellationToken ct, bool nomesDeAba = true)
    {
        var tabelas = 0;
        using var planilha = SpreadsheetDocument.Open(new MemoryStream(conteudo), false);
        var livro = planilha.WorkbookPart ?? throw ImportadorDocumento.Corrompido();
        var compartilhadas = livro.SharedStringTablePart?.SharedStringTable?.Elements<S.SharedStringItem>().Select(s => s.InnerText).ToList() ?? [];
        var estilos = livro.WorkbookStylesPart?.Stylesheet;
        var formatosCelula = estilos?.CellFormats?.Elements<S.CellFormat>().Select(f => f.NumberFormatId?.Value ?? 0).ToList() ?? [];
        var formatosData = new HashSet<uint>(FormatosData.Concat(estilos?.NumberingFormats?.Elements<S.NumberingFormat>()
            .Where(f => f.FormatCode?.Value is { } c && EhFormatoData(c)).Select(f => f.NumberFormatId!.Value) ?? []));

        var sb = new StringBuilder();
        var celulas = 0;
        foreach (var aba in livro.Workbook.Sheets?.Elements<S.Sheet>() ?? [])
        {
            if (aba.State?.Value is { } estado && estado != S.SheetStateValues.Visible)
            {
                avisos.Add("Abas ocultas não foram importadas.");
                continue;
            }

            if (livro.GetPartById(aba.Id!) is not WorksheetPart parte)
            {
                continue;
            }

            var grade = new SortedDictionary<int, SortedDictionary<int, string>>();
            foreach (var celula in parte.Worksheet.Descendants<S.Cell>())
            {
                ct.ThrowIfCancellationRequested();
                if (++celulas > EscritaMarkdown.CelulasMaximas)
                {
                    throw new Infrastructure.ApiProblemException(StatusCodes.Status413PayloadTooLarge, "Arquivo grande demais.",
                        "A planilha passa do limite de células da importação.", extensions: new Dictionary<string, object?> { ["motivo"] = "limite" });
                }

                var valor = Valor(celula, compartilhadas, formatosCelula, formatosData, avisos);
                if (valor.Length == 0 || celula.CellReference?.Value is not { } referencia)
                {
                    continue;
                }

                var (linha, coluna) = Posicao(referencia);
                if (!grade.TryGetValue(linha, out var colunas))
                {
                    grade[linha] = colunas = [];
                }

                colunas[coluna] = valor;
            }

            if (grade.Count == 0)
            {
                continue;
            }

            var primeira = grade.Values.SelectMany(c => c.Keys).Min();
            var ultima = grade.Values.SelectMany(c => c.Keys).Max();
            var linhas = grade.Values
                .Select(c => (IReadOnlyList<string>)Enumerable.Range(primeira, ultima - primeira + 1).Select(k => c.GetValueOrDefault(k, string.Empty)).ToList())
                .ToList();
            tabelas++;
            var titulo = nomesDeAba ? EscritaMarkdown.Celula(aba.Name?.Value ?? "Planilha") : $"Tabela {tabelas}";
            sb.Append("## ").Append(titulo).Append("\n\n").Append(EscritaMarkdown.Tabela(linhas)).Append('\n');
        }

        return sb.ToString();
    }

    private static string Valor(S.Cell celula, IReadOnlyList<string> compartilhadas, IReadOnlyList<uint> formatosCelula, ISet<uint> formatosData,
        List<string> avisos)
    {
        var bruto = celula.CellValue?.Text;
        if (celula.DataType?.Value == S.CellValues.InlineString)
        {
            return celula.InlineString?.InnerText ?? string.Empty;
        }

        if (bruto is null)
        {
            if (celula.CellFormula is not null)
            {
                avisos.Add("Algumas fórmulas não tinham valor calculado salvo no arquivo e ficaram em branco.");
            }

            return string.Empty;
        }

        if (celula.DataType?.Value == S.CellValues.SharedString)
        {
            return int.TryParse(bruto, out var i) && i >= 0 && i < compartilhadas.Count ? compartilhadas[i] : string.Empty;
        }

        if (celula.DataType?.Value == S.CellValues.Boolean)
        {
            return bruto == "1" ? "VERDADEIRO" : "FALSO";
        }

        var numerico = celula.DataType?.Value is not { } tipo || tipo == S.CellValues.Number;
        if (numerico && celula.StyleIndex?.Value is { } estilo && estilo < formatosCelula.Count && formatosData.Contains(formatosCelula[(int)estilo])
            && double.TryParse(bruto, NumberStyles.Float, CultureInfo.InvariantCulture, out var serial) && serial is > 0 and < 2958466)
        {
            var data = DateTime.FromOADate(serial);
            return data.TimeOfDay == TimeSpan.Zero ? data.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture) : data.ToString("dd/MM/yyyy HH:mm", CultureInfo.InvariantCulture);
        }

        return decimal.TryParse(bruto, NumberStyles.Float, CultureInfo.InvariantCulture, out var numero)
            ? numero.ToString(CultureInfo.GetCultureInfo("pt-BR"))
            : bruto;
    }

    private static bool EhFormatoData(string codigo)
    {
        var semLiterais = System.Text.RegularExpressions.Regex.Replace(codigo, "\"[^\"]*\"|\\[[^\\]]*\\]", string.Empty).ToLowerInvariant();
        return semLiterais.Contains('d') || semLiterais.Contains("yy") || (semLiterais.Contains('m') && !semLiterais.Contains('0') && !semLiterais.Contains('#'));
    }

    public static (int Linha, int Coluna) Posicao(string referencia)
    {
        var coluna = 0;
        var i = 0;
        for (; i < referencia.Length && char.IsAsciiLetter(referencia[i]); i++)
        {
            coluna = coluna * 26 + (char.ToUpperInvariant(referencia[i]) - 'A' + 1);
        }

        return (int.Parse(referencia[i..], CultureInfo.InvariantCulture), coluna - 1);
    }
}
