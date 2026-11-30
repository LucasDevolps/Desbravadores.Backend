using System.Globalization;
using System.Text;

namespace Almirante.Api.Services.Secretaria;

// PDF 1.4 mínimo (issue #231), sem dependências: fontes-padrão Courier e Courier-Bold com WinAnsiEncoding (a mesma code page 1252 do
// banco, então todo acento salvo é impresso), A4 e quebra de página. Courier tem largura fixa (600/1000 em), o que permite quebrar linhas e
// alinhar tabelas com exatidão sem tabela de métricas.
public static class PdfSimples
{
    private const double Largura = 595.28;
    private const double Altura = 841.89;
    private const double Margem = 50;
    private const double Corpo = 10;
    private const double Entrelinha = 1.35;

    private sealed record Linha(string Texto, bool Negrito, double Tamanho, double Recuo = 0);

    public static byte[] Gerar(string titulo, IReadOnlyList<BlocoDocumento> blocos)
    {
        var linhas = new List<Linha?>();
        Adicionar(linhas, titulo, negrito: true, tamanho: 16);
        linhas.Add(null);
        foreach (var bloco in blocos)
        {
            switch (bloco)
            {
                case TituloBloco t:
                    linhas.Add(null);
                    Adicionar(linhas, t.Texto, negrito: true, tamanho: Math.Max(11, 15 - t.Nivel));
                    break;
                case ParagrafoBloco p:
                    Adicionar(linhas, DocumentoMarkdown.Texto(p.Trechos), negrito: false, Corpo, recuo: p.Citacao ? 20 : 0);
                    linhas.Add(null);
                    break;
                case ItemListaBloco i:
                    Adicionar(linhas, i.Marcador + " " + DocumentoMarkdown.Texto(i.Trechos), negrito: false, Corpo, recuo: 14 * (i.Nivel + 1));
                    break;
                case CodigoBloco c:
                    foreach (var l in c.Texto.Split('\n'))
                    {
                        Adicionar(linhas, l, negrito: false, Corpo, recuo: 14);
                    }

                    linhas.Add(null);
                    break;
                case SeparadorBloco:
                    linhas.Add(new Linha(new string('-', Colunas(Corpo, 0)), false, Corpo));
                    break;
                case TabelaBloco tabela:
                    foreach (var l in TabelaEmTexto(tabela, Colunas(Corpo, 0)))
                    {
                        linhas.Add(l);
                    }

                    linhas.Add(null);
                    break;
            }
        }

        return Montar(Paginar(linhas));
    }

    private static int Colunas(double tamanho, double recuo) => Math.Max(10, (int)((Largura - 2 * Margem - recuo) / (tamanho * 0.6)));

    private static void Adicionar(List<Linha?> linhas, string texto, bool negrito, double tamanho, double recuo = 0)
    {
        foreach (var paragrafo in texto.Replace("\r", string.Empty).Split('\n'))
        {
            foreach (var parte in Quebrar(paragrafo, Colunas(tamanho, recuo)))
            {
                linhas.Add(new Linha(parte, negrito, tamanho, recuo));
            }
        }
    }

    public static IEnumerable<string> Quebrar(string texto, int colunas)
    {
        var resto = texto.Replace('\t', ' ').TrimEnd();
        if (resto.Length == 0)
        {
            yield return string.Empty;
            yield break;
        }

        while (resto.Length > colunas)
        {
            var corte = resto.LastIndexOf(' ', colunas);
            if (corte <= 0)
            {
                corte = colunas;
            }

            yield return resto[..corte].TrimEnd();
            resto = resto[corte..].TrimStart();
        }

        yield return resto;
    }

    // Tabela em texto monoespaçado: colunas alinhadas, cabeçalho em negrito e células longas quebradas dentro da própria coluna.
    private static IEnumerable<Linha> TabelaEmTexto(TabelaBloco tabela, int maximo)
    {
        if (tabela.Colunas == 0)
        {
            yield break;
        }

        var larguras = Enumerable.Range(0, tabela.Colunas).Select(c => Math.Max(1, tabela.Linhas.Max(l => l[c].Length))).ToArray();
        while (larguras.Sum() + 3 * larguras.Length + 1 > maximo && larguras.Max() > 4)
        {
            larguras[Array.IndexOf(larguras, larguras.Max())]--;
        }

        var separador = "+" + string.Join("+", larguras.Select(l => new string('-', l + 2))) + "+";
        yield return new Linha(separador, false, Corpo);
        for (var r = 0; r < tabela.Linhas.Count; r++)
        {
            var celulas = tabela.Linhas[r].Select((t, c) => Quebrar(t, larguras[c]).ToList()).ToList();
            var altura = celulas.Max(c => c.Count);
            for (var i = 0; i < altura; i++)
            {
                var texto = "|" + string.Join("|", celulas.Select((c, k) => " " + (i < c.Count ? c[i] : string.Empty).PadRight(larguras[k]) + " ")) + "|";
                yield return new Linha(texto, r == 0, Corpo);
            }

            if (r == 0 || r == tabela.Linhas.Count - 1)
            {
                yield return new Linha(separador, false, Corpo);
            }
        }
    }

    private static List<List<Linha>> Paginar(List<Linha?> linhas)
    {
        var paginas = new List<List<Linha>> { new() };
        var y = Altura - Margem;
        foreach (var linha in linhas)
        {
            var altura = (linha?.Tamanho ?? Corpo) * Entrelinha;
            if (y - altura < Margem)
            {
                paginas.Add([]);
                y = Altura - Margem;
            }

            y -= altura;
            paginas[^1].Add(linha ?? new Linha(string.Empty, false, Corpo));
        }

        return paginas;
    }

    private static byte[] Montar(List<List<Linha>> paginas)
    {
        var cp1252 = Pagina1252();
        var objetos = new List<byte[]>();
        int Novo(byte[] conteudo)
        {
            objetos.Add(conteudo);
            return objetos.Count;
        }

        byte[] Texto(string s) => Encoding.ASCII.GetBytes(s);

        Novo([]); // 1: catálogo (preenchido no fim)
        Novo([]); // 2: árvore de páginas (preenchida no fim)
        var fonte = Novo(Texto("<< /Type /Font /Subtype /Type1 /BaseFont /Courier /Encoding /WinAnsiEncoding >>"));
        var negrito = Novo(Texto("<< /Type /Font /Subtype /Type1 /BaseFont /Courier-Bold /Encoding /WinAnsiEncoding >>"));
        var paginasIds = new List<int>();
        foreach (var pagina in paginas)
        {
            using var fluxo = new MemoryStream();
            var y = Altura - Margem;
            foreach (var linha in pagina)
            {
                y -= linha.Tamanho * Entrelinha;
                if (linha.Texto.Length == 0)
                {
                    continue;
                }

                var cabecalho = string.Format(CultureInfo.InvariantCulture, "BT /{0} {1:0.##} Tf {2:0.##} {3:0.##} Td (",
                    linha.Negrito ? "F2" : "F1", linha.Tamanho, Margem + linha.Recuo, y);
                fluxo.Write(Texto(cabecalho));
                fluxo.Write(Escapar(cp1252.GetBytes(linha.Texto)));
                fluxo.Write(Texto(") Tj ET\n"));
            }

            var dados = fluxo.ToArray();
            var conteudo = Novo([.. Texto($"<< /Length {dados.Length} >>\nstream\n"), .. dados, .. Texto("\nendstream")]);
            paginasIds.Add(Novo(Texto(string.Format(CultureInfo.InvariantCulture,
                "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 {0:0.##} {1:0.##}] /Resources << /Font << /F1 {2} 0 R /F2 {3} 0 R >> >> /Contents {4} 0 R >>",
                Largura, Altura, fonte, negrito, conteudo))));
        }

        objetos[0] = Texto("<< /Type /Catalog /Pages 2 0 R >>");
        objetos[1] = Texto($"<< /Type /Pages /Kids [{string.Join(" ", paginasIds.Select(i => $"{i} 0 R"))}] /Count {paginasIds.Count} >>");

        using var pdf = new MemoryStream();
        pdf.Write(Texto("%PDF-1.4\n%"));
        pdf.Write([0xE2, 0xE3, 0xCF, 0xD3, 0x0A]);
        var posicoes = new List<long>();
        for (var i = 0; i < objetos.Count; i++)
        {
            posicoes.Add(pdf.Position);
            pdf.Write(Texto($"{i + 1} 0 obj\n"));
            pdf.Write(objetos[i]);
            pdf.Write(Texto("\nendobj\n"));
        }

        var xref = pdf.Position;
        var tabela = new StringBuilder($"xref\n0 {objetos.Count + 1}\n0000000000 65535 f \n");
        foreach (var posicao in posicoes)
        {
            tabela.Append(posicao.ToString("D10", CultureInfo.InvariantCulture)).Append(" 00000 n \n");
        }

        tabela.Append($"trailer\n<< /Size {objetos.Count + 1} /Root 1 0 R >>\nstartxref\n{xref}\n%%EOF\n");
        pdf.Write(Texto(tabela.ToString()));
        return pdf.ToArray();
    }

    private static byte[] Escapar(byte[] texto)
    {
        var saida = new List<byte>(texto.Length + 8);
        foreach (var b in texto)
        {
            if (b is (byte)'(' or (byte)')' or (byte)'\\')
            {
                saida.Add((byte)'\\');
            }

            saida.Add(b < 0x20 ? (byte)' ' : b);
        }

        return [.. saida];
    }

    private static Encoding Pagina1252()
    {
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        return Encoding.GetEncoding(1252, new EncoderReplacementFallback("?"), DecoderFallback.ReplacementFallback);
    }
}
