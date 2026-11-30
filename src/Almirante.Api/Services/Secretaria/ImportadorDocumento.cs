using System.IO.Compression;
using Almirante.Api.Infrastructure;
using Almirante.Api.Validation.Usuarios;

namespace Almirante.Api.Services.Secretaria;

public sealed record ResultadoImportacao(string Modo, string Markdown, IReadOnlyList<string> Avisos);

// Importação de documentos prontos (issues #229 e #246–#248): o arquivo é lido em memória, convertido em Markdown editável e descartado.
// Nada é gravado aqui: o documento só entra no acervo pelo POST /api/Secretaria/Documentos. Nome e conteúdo do arquivo não vão para os logs.
public static class ImportadorDocumento
{
    public const string ModoDocumento = "documento";
    public const string ModoTemplate = "template";
    public const long TamanhoMaximo = 10 * 1024 * 1024;
    public const long DescompactadoMaximo = 100 * 1024 * 1024;
    public const int EntradasMaximas = 2_000;
    public const int TempoLimiteSegundos = 90;

    private static readonly byte[] Zip = [0x50, 0x4B, 0x03, 0x04];
    private static readonly byte[] Cfb = [0xD0, 0xCF, 0x11, 0xE0, 0xA1, 0xB1, 0x1A, 0xE1];
    private static readonly byte[] PdfAssinatura = "%PDF-"u8.ToArray();

    public static string? NormalizarModo(string? modo) =>
        modo?.Trim().ToLowerInvariant() is ModoDocumento or ModoTemplate ? modo.Trim().ToLowerInvariant() : null;

    public static ResultadoImportacao Importar(byte[] conteudo, string? nomeArquivo, string modo, Func<byte[], List<string>, string>? leitorPdf,
        CancellationToken ct)
    {
        var extensao = Path.GetExtension(nomeArquivo ?? string.Empty).ToLowerInvariant();
        var avisos = new List<string>();
        string markdown;
        switch (extensao)
        {
            case ".docx" or ".xlsx":
                ConferirPacoteOpenXml(conteudo);
                markdown = Abrir(() => extensao == ".docx"
                    ? ConversorDocx.Converter(conteudo, avisos, ct)
                    : ConversorXlsx.Converter(conteudo, avisos, ct, nomesDeAba: modo == ModoDocumento));
                break;
            case ".pdf" when leitorPdf is not null:
                if (!conteudo.AsSpan().StartsWith(PdfAssinatura))
                {
                    throw FormatoIncorreto("O conteúdo não é um PDF, apesar da extensão.");
                }

                markdown = leitorPdf(conteudo, avisos);
                break;
            default:
                throw FormatoIncorreto($"Envie um arquivo .docx, .xlsx{(leitorPdf is null ? string.Empty : " ou .pdf")}.");
        }

        markdown = markdown.ReplaceLineEndings("\n").Trim('\n') + "\n";
        if (markdown.Trim().Length == 0)
        {
            throw Ilegivel("O arquivo não tem texto aproveitável.");
        }

        if (modo == ModoTemplate)
        {
            markdown = ExtratorTemplate.Extrair(markdown, avisos);
        }

        if (!RegrasSecretaria.ConteudoNaPagina1252(markdown))
        {
            markdown = TextoVarchar.ParaPagina1252(markdown.Replace("\t", "    "));
            avisos.Add("Alguns caracteres fora do alfabeto latino (como emojis) foram trocados para caber no documento. Revise o texto.");
        }

        if (markdown.Length > RegrasSecretaria.ConteudoMaximo)
        {
            throw new ApiProblemException(StatusCodes.Status413PayloadTooLarge, "Conteúdo grande demais.",
                $"O texto convertido passa de {RegrasSecretaria.ConteudoMaximo} caracteres, o limite de um documento.",
                extensions: new Dictionary<string, object?> { ["motivo"] = "limite" });
        }

        return new ResultadoImportacao(modo, markdown, avisos.Distinct().ToList());
    }

    // Pacote OOXML: ZIP com poucas entradas e tamanho descompactado limitado (sem bomba de compressão). OOXML protegido por senha é um
    // contêiner CFB, não ZIP.
    private static void ConferirPacoteOpenXml(byte[] conteudo)
    {
        if (conteudo.AsSpan().StartsWith(Cfb))
        {
            throw Protegido();
        }

        if (!conteudo.AsSpan().StartsWith(Zip))
        {
            throw FormatoIncorreto("O conteúdo não é um documento do Office (DOCX/XLSX), apesar da extensão.");
        }

        try
        {
            using var zip = new ZipArchive(new MemoryStream(conteudo), ZipArchiveMode.Read);
            if (zip.Entries.Count > EntradasMaximas || zip.Entries.Sum(e => e.Length) > DescompactadoMaximo)
            {
                throw new ApiProblemException(StatusCodes.Status413PayloadTooLarge, "Arquivo grande demais.",
                    "O conteúdo descompactado passa do limite de importação.", extensions: new Dictionary<string, object?> { ["motivo"] = "limite" });
            }
        }
        catch (InvalidDataException)
        {
            throw Corrompido();
        }
    }

    private static string Abrir(Func<string> converter)
    {
        try
        {
            return converter();
        }
        catch (Exception ex) when (ex is DocumentFormat.OpenXml.Packaging.OpenXmlPackageException or InvalidDataException
            or System.Xml.XmlException or FileFormatException or InvalidOperationException)
        {
            throw Corrompido();
        }
    }

    public static ApiProblemException FormatoIncorreto(string detalhe) =>
        new(StatusCodes.Status415UnsupportedMediaType, "Formato de arquivo não suportado.", detalhe,
            extensions: new Dictionary<string, object?> { ["motivo"] = "formato" });

    public static ApiProblemException Protegido() =>
        new(StatusCodes.Status422UnprocessableEntity, "Arquivo protegido por senha.", "Remova a proteção do arquivo e envie de novo.",
            extensions: new Dictionary<string, object?> { ["motivo"] = "protegido" });

    public static ApiProblemException Corrompido() =>
        new(StatusCodes.Status422UnprocessableEntity, "Arquivo danificado.", "Não foi possível ler o arquivo; ele pode estar corrompido.",
            extensions: new Dictionary<string, object?> { ["motivo"] = "corrompido" });

    public static ApiProblemException Ilegivel(string detalhe) =>
        new(StatusCodes.Status422UnprocessableEntity, "Conteúdo ilegível.", detalhe, extensions: new Dictionary<string, object?> { ["motivo"] = "ilegivel" });
}
