using System.Diagnostics;
using System.Globalization;
using System.Text;
using Docnet.Core;
using Docnet.Core.Models;
using SkiaSharp;
using UglyToad.PdfPig;
using UglyToad.PdfPig.Core;
using UglyToad.PdfPig.DocumentLayoutAnalysis.TextExtractor;
using UglyToad.PdfPig.Exceptions;

namespace Almirante.Api.Services.Secretaria;

public sealed class OcrOptions
{
    public const string Secao = "Secretaria:Ocr";

    // Executável do Tesseract (na imagem da API: apt tesseract-ocr + tesseract-ocr-por). Vazio desliga o OCR.
    public string Executavel { get; set; } = "tesseract";
    public string Idioma { get; set; } = "por";
    public int TempoLimitePorPaginaSegundos { get; set; } = 60;
    public int ConfiancaMinima { get; set; } = 60;
}

public interface IOcr
{
    // null quando o OCR não está disponível neste ambiente.
    Task<IReadOnlyList<(string Palavra, int Confianca, int Linha)>?> ReconhecerAsync(byte[] png, CancellationToken ct);
}

// Tesseract como processo local (issue #248): a imagem vai pelo stdin e o TSV volta pelo stdout, sem arquivo temporário nem serviço externo.
public sealed class OcrTesseract(Microsoft.Extensions.Options.IOptions<OcrOptions> options, ILogger<OcrTesseract> logger) : IOcr
{
    public async Task<IReadOnlyList<(string Palavra, int Confianca, int Linha)>?> ReconhecerAsync(byte[] png, CancellationToken ct)
    {
        var o = options.Value;
        if (string.IsNullOrWhiteSpace(o.Executavel))
        {
            return null;
        }

        var inicio = new ProcessStartInfo(o.Executavel)
        {
            RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false,
            StandardOutputEncoding = Encoding.UTF8,
        };
        foreach (var argumento in new[] { "stdin", "stdout", "-l", o.Idioma, "--psm", "3", "tsv" })
        {
            inicio.ArgumentList.Add(argumento);
        }

        Process processo;
        try
        {
            processo = Process.Start(inicio) ?? throw new InvalidOperationException();
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            logger.LogWarning("OCR indisponível: o executável do Tesseract não foi encontrado.");
            return null;
        }

        using (processo)
        using (var limite = CancellationTokenSource.CreateLinkedTokenSource(ct))
        {
            limite.CancelAfter(TimeSpan.FromSeconds(o.TempoLimitePorPaginaSegundos));
            try
            {
                var saida = processo.StandardOutput.ReadToEndAsync(limite.Token);
                _ = processo.StandardError.ReadToEndAsync(limite.Token);
                await processo.StandardInput.BaseStream.WriteAsync(png, limite.Token);
                processo.StandardInput.Close();
                var tsv = await saida;
                await processo.WaitForExitAsync(limite.Token);
                return processo.ExitCode == 0 ? LerTsv(tsv) : null;
            }
            catch (OperationCanceledException)
            {
                try { processo.Kill(entireProcessTree: true); } catch (InvalidOperationException) { }
                throw;
            }
        }
    }

    // TSV do Tesseract: level page_num block_num par_num line_num word_num left top width height conf text.
    public static IReadOnlyList<(string Palavra, int Confianca, int Linha)> LerTsv(string tsv)
    {
        var palavras = new List<(string, int, int)>();
        foreach (var linha in tsv.Split('\n').Skip(1))
        {
            var c = linha.TrimEnd('\r').Split('\t');
            if (c.Length < 12 || c[0] != "5" || c[11].Trim().Length == 0)
            {
                continue;
            }

            var chave = int.Parse(c[2], CultureInfo.InvariantCulture) * 1_000_000 + int.Parse(c[3], CultureInfo.InvariantCulture) * 1_000
                + int.Parse(c[4], CultureInfo.InvariantCulture);
            var confianca = (int)Math.Round(double.Parse(c[10], CultureInfo.InvariantCulture), MidpointRounding.AwayFromZero);
            palavras.Add((c[11].Trim(), confianca, chave));
        }

        return palavras;
    }
}

// PDF (issues #247 e #248): camada de texto nas páginas digitais; OCR nas páginas sem texto (escaneadas). PDF protegido ou danificado é
// recusado com erro identificável; sem texto aproveitável em nenhuma página, erro claro e nenhum documento criado.
public static class ConversorPdf
{
    public const int PaginasMaximas = 200;
    private const int Escala = 2;

    public static string Converter(byte[] conteudo, List<string> avisos, IOcr? ocr, int confiancaMinima, CancellationToken ct)
    {
        var paginas = new List<string>();
        var semTexto = new List<int>();
        try
        {
            using var pdf = PdfDocument.Open(conteudo);
            if (pdf.NumberOfPages > PaginasMaximas)
            {
                throw new Infrastructure.ApiProblemException(StatusCodes.Status413PayloadTooLarge, "Arquivo grande demais.",
                    $"O PDF passa de {PaginasMaximas} páginas.", extensions: new Dictionary<string, object?> { ["motivo"] = "limite" });
            }

            foreach (var pagina in pdf.GetPages())
            {
                ct.ThrowIfCancellationRequested();
                var texto = ContentOrderTextExtractor.GetText(pagina, true);
                if (texto.Count(char.IsLetter) < 3)
                {
                    semTexto.Add(pagina.Number);
                    paginas.Add(string.Empty);
                }
                else
                {
                    paginas.Add(Paragrafos(texto));
                }
            }
        }
        catch (PdfDocumentEncryptedException)
        {
            throw ImportadorDocumento.Protegido();
        }
        catch (Exception ex) when (ex is PdfDocumentFormatException or InvalidOperationException or ArgumentException or IndexOutOfRangeException)
        {
            throw ImportadorDocumento.Corrompido();
        }

        if (semTexto.Count > 0)
        {
            Reconhecer(conteudo, semTexto, paginas, avisos, ocr, confiancaMinima, ct);
        }

        var markdown = string.Join("\n\n---\n\n", paginas.Where(p => p.Trim().Length > 0));
        if (markdown.Trim().Length == 0)
        {
            throw ImportadorDocumento.Ilegivel("O PDF não tem texto aproveitável, nem pelo reconhecimento das páginas escaneadas.");
        }

        return markdown;
    }

    private static void Reconhecer(byte[] conteudo, List<int> numeros, List<string> paginas, List<string> avisos, IOcr? ocr, int confiancaMinima,
        CancellationToken ct)
    {
        if (ocr is null)
        {
            avisos.Add("Há páginas escaneadas, mas o reconhecimento de texto não está disponível; elas ficaram de fora.");
            return;
        }

        using var leitor = DocLib.Instance.GetDocReader(conteudo, new PageDimensions(Escala));
        var incertos = false;
        foreach (var numero in numeros)
        {
            ct.ThrowIfCancellationRequested();
            using var pagina = leitor.GetPageReader(numero - 1);
            var png = Png(pagina.GetImage(), pagina.GetPageWidth(), pagina.GetPageHeight());
            var palavras = ocr.ReconhecerAsync(png, ct).GetAwaiter().GetResult();
            if (palavras is null)
            {
                avisos.Add("Há páginas escaneadas, mas o reconhecimento de texto não está disponível; elas ficaram de fora.");
                return;
            }

            incertos |= palavras.Any(p => p.Confianca < confiancaMinima);
            paginas[numero - 1] = string.Join("\n\n", palavras.GroupBy(p => p.Linha / 1_000)
                .Select(par => string.Join(" ", par.Select(p => p.Confianca < confiancaMinima ? p.Palavra + " (?)" : p.Palavra))));
            if (paginas[numero - 1].Count(char.IsLetter) < 3)
            {
                avisos.Add("Uma ou mais páginas escaneadas não tinham texto legível.");
            }
        }

        avisos.Add("O texto das páginas escaneadas foi reconhecido automaticamente; revise-o.");
        if (incertos)
        {
            avisos.Add("Trechos marcados com (?) foram reconhecidos com baixa confiança e precisam de revisão.");
        }
    }

    // BGRA do PDFium (fundo transparente) sobre branco, em PNG para o OCR.
    private static byte[] Png(byte[] bgra, int largura, int altura)
    {
        using var bitmap = new SKBitmap(new SKImageInfo(largura, altura, SKColorType.Bgra8888, SKAlphaType.Unpremul));
        System.Runtime.InteropServices.Marshal.Copy(bgra, 0, bitmap.GetPixels(), bgra.Length);
        using var branco = new SKBitmap(largura, altura);
        using (var tela = new SKCanvas(branco))
        using (var pagina = SKImage.FromBitmap(bitmap))
        {
            tela.Clear(SKColors.White);
            tela.DrawImage(pagina, 0, 0, new SKSamplingOptions(SKFilterMode.Nearest));
        }

        using var imagem = SKImage.FromBitmap(branco);
        using var dados = imagem.Encode(SKEncodedImageFormat.Png, 100);
        return dados.ToArray();
    }

    // Linhas do PDF agrupadas em parágrafos: linha em branco separa parágrafo; quebras dentro do parágrafo viram espaço.
    public static string Paragrafos(string texto) =>
        string.Join("\n\n", System.Text.RegularExpressions.Regex.Split(texto.Replace("\r", string.Empty), @"\n\s*\n")
            .Select(p => string.Join(" ", p.Split('\n').Select(l => l.Trim()).Where(l => l.Length > 0)))
            .Where(p => p.Length > 0));
}
