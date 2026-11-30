using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json.Nodes;
using Almirante.Api.Infrastructure;
using Almirante.Api.Services.Secretaria;
using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using S = DocumentFormat.OpenXml.Spreadsheet;
using W = DocumentFormat.OpenXml.Wordprocessing;

namespace Almirante.Api.Tests;

// Issues #229, #230 e #246–#248 sem SQL Server e sem Tesseract: conversores com arquivos sintéticos, modo template com marcadores sentinela,
// OCR por um dublê e o endpoint multipart sobre a API em memória.
public sealed class SecretariaImportacaoTests(AlmiranteApiFactory factory) : IClassFixture<AlmiranteApiFactory>
{
    private const string Sentinela = "SENTINELA-7731";

    private sealed class OcrFalso(IReadOnlyList<(string, int, int)>? palavras) : IOcr
    {
        public int Chamadas { get; private set; }

        public Task<IReadOnlyList<(string Palavra, int Confianca, int Linha)>?> ReconhecerAsync(byte[] png, CancellationToken ct)
        {
            Chamadas++;
            Assert.Equal([0x89, 0x50, 0x4E, 0x47], png[..4]);
            return Task.FromResult(palavras);
        }
    }

    public static byte[] Docx(bool comSentinela = false)
    {
        using var memoria = new MemoryStream();
        using (var doc = WordprocessingDocument.Create(memoria, WordprocessingDocumentType.Document))
        {
            var principal = doc.AddMainDocumentPart();
            principal.AddNewPart<StyleDefinitionsPart>().Styles = new W.Styles(
                new W.Style(new W.StyleName { Val = "heading 1" }) { StyleId = "Ttulo1", Type = W.StyleValues.Paragraph },
                new W.Style(new W.StyleName { Val = "heading 2" }) { StyleId = "Ttulo2", Type = W.StyleValues.Paragraph });
            principal.AddNewPart<NumberingDefinitionsPart>().Numbering = new W.Numbering(
                new W.AbstractNum(new W.Level(new W.NumberingFormat { Val = W.NumberFormatValues.Bullet }) { LevelIndex = 0 }) { AbstractNumberId = 1 },
                new W.NumberingInstance(new W.AbstractNumId { Val = 1 }) { NumberID = 7 });
            W.Paragraph P(string texto, string? estilo = null, bool negrito = false, int? lista = null)
            {
                var props = new W.ParagraphProperties();
                if (estilo is not null) props.Append(new W.ParagraphStyleId { Val = estilo });
                if (lista is not null) props.Append(new W.NumberingProperties(new W.NumberingLevelReference { Val = 0 }, new W.NumberingId { Val = lista }));
                var run = new W.Run(new W.Text(texto) { Space = SpaceProcessingModeValues.Preserve });
                if (negrito) run.PrependChild(new W.RunProperties(new W.Bold()));
                return new W.Paragraph(props, run);
            }

            W.TableRow Linha(params string[] celulas) => new(celulas.Select(c => new W.TableCell(P(c))));
            var valor = comSentinela ? Sentinela : "João da Silva";
            principal.Document = new W.Document(new W.Body(
                P("Ata da reunião da diretoria", "Ttulo1"),
                P("Data: 23/11/2026"),
                P($"Participantes: {valor}, Maria"),
                P("Pauta", "Ttulo2"),
                P($"Discutimos o acampamento com {valor}."),
                new W.Paragraph(new W.Run(new W.Text("Decisão ") { Space = SpaceProcessingModeValues.Preserve }),
                    new W.Run(new W.RunProperties(new W.Bold()), new W.Text("aprovada"))),
                P("Comprar barracas", lista: 7),
                P("Reservar ônibus", lista: 7),
                new W.Table(Linha("Nome", "Assinatura"), Linha(valor, "ok|sim"))));
            var cabecalho = principal.AddNewPart<HeaderPart>();
            cabecalho.Header = new W.Header(P($"Cabeçalho {valor}"));
        }

        return memoria.ToArray();
    }

    public static byte[] Xlsx(string nomeAba = "Presença")
    {
        using var memoria = new MemoryStream();
        using (var planilha = SpreadsheetDocument.Create(memoria, SpreadsheetDocumentType.Workbook))
        {
            var livro = planilha.AddWorkbookPart();
            livro.Workbook = new S.Workbook();
            livro.AddNewPart<SharedStringTablePart>().SharedStringTable = new S.SharedStringTable(
                new S.SharedStringItem(new S.Text("Nome")), new S.SharedStringItem(new S.Text("Data")), new S.SharedStringItem(new S.Text("Ônibus")));
            livro.AddNewPart<WorkbookStylesPart>().Stylesheet = new S.Stylesheet(new S.CellFormats(new S.CellFormat(), new S.CellFormat { NumberFormatId = 14 }));
            var abas = livro.Workbook.AppendChild(new S.Sheets());
            void Aba(string nome, uint id, S.SheetStateValues? estado, params S.Row[] linhas)
            {
                var parte = livro.AddNewPart<WorksheetPart>();
                parte.Worksheet = new S.Worksheet(new S.SheetData(linhas));
                var aba = new S.Sheet { Name = nome, SheetId = id, Id = livro.GetIdOfPart(parte) };
                if (estado is not null) aba.State = estado;
                abas.Append(aba);
            }

            S.Cell Compartilhada(string referencia, int indice) => new(new S.CellValue(indice.ToString())) { CellReference = referencia, DataType = S.CellValues.SharedString };
            S.Cell Texto(string referencia, string texto) => new(new S.InlineString(new S.Text(texto))) { CellReference = referencia, DataType = S.CellValues.InlineString };
            Aba(nomeAba, 1, null,
                new S.Row(Compartilhada("A1", 0), Compartilhada("B1", 1), Texto("C1", "Valor")) { RowIndex = 1 },
                new S.Row(Texto("A2", "Ana"), new S.Cell(new S.CellValue("45984")) { CellReference = "B2", StyleIndex = 1 },
                    new S.Cell(new S.CellFormula("C3*2"), new S.CellValue("12.5")) { CellReference = "C2" }) { RowIndex = 2 },
                new S.Row(Texto("A4", "=CMD|' /C calc'!A0"), new S.Cell(new S.CellFormula("A1")) { CellReference = "C4" }) { RowIndex = 4 });
            Aba("Custos", 2, null, new S.Row(Compartilhada("B2", 2), new S.Cell(new S.CellValue("350")) { CellReference = "C2" }) { RowIndex = 2 });
            Aba("Oculta", 3, S.SheetStateValues.Hidden, new S.Row(Texto("A1", Sentinela)) { RowIndex = 1 });
        }

        return memoria.ToArray();
    }

    [Fact]
    public void Docx_TitulosParagrafosNegritoListaETabela_SemCabecalho()
    {
        var r = ImportadorDocumento.Importar(Docx(), "ata.docx", ImportadorDocumento.ModoDocumento, null, default);

        Assert.Equal("documento", r.Modo);
        Assert.Contains("# Ata da reunião da diretoria\n", r.Markdown);
        Assert.Contains("## Pauta\n", r.Markdown);
        Assert.Contains("Data: 23/11/2026", r.Markdown);
        Assert.Contains("Decisão **aprovada**", r.Markdown);
        Assert.Contains("- Comprar barracas\n", r.Markdown);
        Assert.Contains("| Nome | Assinatura |\n| --- | --- |\n| João da Silva | ok\\|sim |", r.Markdown);
        Assert.DoesNotContain("Cabeçalho", r.Markdown);
        Assert.Equal(EstruturaDocumento.Textual, DocumentoMarkdown.Estrutura(r.Markdown));
    }

    [Fact]
    public void Xlsx_AbasVisiveisEmSecoes_ValoresEmCache_DatasEAvisos()
    {
        var r = ImportadorDocumento.Importar(Xlsx(), "presenca.xlsx", ImportadorDocumento.ModoDocumento, null, default);

        Assert.Contains("## Presença\n\n| Nome | Data | Valor |\n| --- | --- | --- |\n| Ana | 23/11/2025 | 12,5 |\n| =CMD\\|' /C calc'!A0 |  |  |", r.Markdown);
        Assert.Contains("## Custos\n\n| Ônibus | 350 |", r.Markdown);
        Assert.DoesNotContain(Sentinela, r.Markdown);
        Assert.Contains(r.Avisos, a => a.Contains("ocultas"));
        Assert.Contains(r.Avisos, a => a.Contains("fórmulas"));
        Assert.Equal(EstruturaDocumento.Tabular, DocumentoMarkdown.Estrutura(r.Markdown));
    }

    [Fact]
    public void Template_SoEstruturaEMarcadores_NenhumValorPreenchido()
    {
        var docx = ImportadorDocumento.Importar(Docx(comSentinela: true), "ata.docx", ImportadorDocumento.ModoTemplate, null, default);
        var xlsx = ImportadorDocumento.Importar(Xlsx(nomeAba: "Lista da " + "Sentinela"), "lista.xlsx", ImportadorDocumento.ModoTemplate, null, default);
        var documento = ImportadorDocumento.Importar(Docx(comSentinela: true), "ata.docx", ImportadorDocumento.ModoDocumento, null, default);

        Assert.Equal("template", docx.Modo);
        Assert.Contains("# Ata da reunião da diretoria\n", docx.Markdown);
        Assert.Contains("**Data:** {{data}}", docx.Markdown);
        Assert.Contains("**Participantes:** {{participantes}}", docx.Markdown);
        Assert.Contains("## Pauta\n", docx.Markdown);
        Assert.Contains("| Nome | Assinatura |\n| --- | --- |\n|  |  |", docx.Markdown);
        Assert.DoesNotContain(Sentinela, docx.Markdown);
        Assert.DoesNotContain("23/11/2026", docx.Markdown);
        Assert.DoesNotContain("acampamento", docx.Markdown);
        Assert.Contains(Sentinela, documento.Markdown);
        Assert.NotEqual(documento.Markdown, docx.Markdown);

        Assert.Contains("## Tabela 1\n\n| Nome | Data | Valor |\n| --- | --- | --- |\n|  |  |  |", xlsx.Markdown);
        Assert.DoesNotContain("Sentinela", xlsx.Markdown);
        Assert.DoesNotContain("Ana", xlsx.Markdown);
        Assert.All(docx.Avisos.Concat(xlsx.Avisos), a => Assert.DoesNotContain(Sentinela, a));
    }

    [Theory]
    [InlineData("Data da reunião", "Data da reunião")]
    [InlineData("23/11/2026", null)]
    [InlineData("contato@clube.org", null)]
    [InlineData("um rótulo comprido demais para ser um rótulo de verdade", null)]
    public void Template_RotuloSoQuandoGenerico(string texto, string? esperado) => Assert.Equal(esperado, ExtratorTemplate.Rotulo(texto));

    [Fact]
    public void Template_MarcadoresUnicosSemAcento()
    {
        var usados = new HashSet<string>();
        Assert.Equal("{{deliberacoes}}", ExtratorTemplate.Marcador("Deliberações", usados));
        Assert.Equal("{{deliberacoes_2}}", ExtratorTemplate.Marcador("deliberações", usados));
        Assert.Equal("{{campo}}", ExtratorTemplate.Marcador("!!!", usados));
    }

    [Fact]
    public void Pdf_ComTexto_UsaACamadaDeTexto_SemOcr()
    {
        var pdf = ExportadorDocumento.Exportar("Relatório do acampamento", "Primeiro parágrafo da página.\n\nSegundo parágrafo.", ExportadorDocumento.Pdf).Conteudo;
        var ocr = new OcrFalso([]);

        var r = ImportadorDocumento.Importar(pdf, "rel.pdf", ImportadorDocumento.ModoDocumento,
            (bytes, avisos) => ConversorPdf.Converter(bytes, avisos, ocr, 60, default), default);

        Assert.Contains("Relatório do acampamento", r.Markdown);
        Assert.Contains("Segundo parágrafo.", r.Markdown);
        Assert.Equal(0, ocr.Chamadas);
    }

    [Fact]
    public void Pdf_Escaneado_ReconheceComOcr_MarcaTrechosIncertos()
    {
        var pdf = ExportadorDocumento.Exportar("", string.Empty, ExportadorDocumento.Pdf).Conteudo;
        var ocr = new OcrFalso([("Ata", 95, 1_001_001), ("da", 93, 1_001_001), ("reunião", 41, 1_001_001), ("Pauta", 90, 1_002_001)]);

        var r = ImportadorDocumento.Importar(pdf, "escaneado.pdf", ImportadorDocumento.ModoDocumento,
            (bytes, avisos) => ConversorPdf.Converter(bytes, avisos, ocr, 60, default), default);

        Assert.Equal(1, ocr.Chamadas);
        Assert.Contains("Ata da reunião (?)", r.Markdown);
        Assert.Contains("Pauta", r.Markdown);
        Assert.Contains(r.Avisos, a => a.Contains("(?)"));
    }

    [Fact]
    public void Pdf_Ilegivel_SemOcrOuSemTexto_DaErroClaro()
    {
        var pdf = ExportadorDocumento.Exportar("", string.Empty, ExportadorDocumento.Pdf).Conteudo;

        var semOcr = Assert.Throws<ApiProblemException>(() => ImportadorDocumento.Importar(pdf, "x.pdf", ImportadorDocumento.ModoDocumento,
            (bytes, avisos) => ConversorPdf.Converter(bytes, avisos, null, 60, default), default));
        var ocrVazio = Assert.Throws<ApiProblemException>(() => ImportadorDocumento.Importar(pdf, "x.pdf", ImportadorDocumento.ModoDocumento,
            (bytes, avisos) => ConversorPdf.Converter(bytes, avisos, new OcrFalso([]), 60, default), default));

        Assert.All(new[] { semOcr, ocrVazio }, e => Assert.Equal((422, "ilegivel"), (e.Status, (string?)e.Extensions!["motivo"])));
    }

    [Fact]
    public void Tsv_DoTesseract_ViraPalavrasComConfiancaELinha()
    {
        const string tsv = "level\tpage_num\tblock_num\tpar_num\tline_num\tword_num\tleft\ttop\twidth\theight\tconf\ttext\n" +
            "4\t1\t1\t1\t1\t0\t0\t0\t0\t0\t-1\t\n5\t1\t1\t1\t1\t1\t0\t0\t0\t0\t96.5\tAta\n5\t1\t1\t1\t2\t1\t0\t0\t0\t0\t40\tPauta\n";
        Assert.Equal([("Ata", 97, 1_001_001), ("Pauta", 40, 1_001_002)], OcrTesseract.LerTsv(tsv));
    }

    [Theory]
    [InlineData("x.txt", new byte[] { 1, 2, 3 }, 415, "formato")]
    [InlineData("x.docx", new byte[] { 0x25, 0x50, 0x44, 0x46, 0x2D }, 415, "formato")]
    [InlineData("x.pdf", new byte[] { 0x50, 0x4B, 0x03, 0x04 }, 415, "formato")]
    [InlineData("x.xlsx", new byte[] { 0xD0, 0xCF, 0x11, 0xE0, 0xA1, 0xB1, 0x1A, 0xE1, 0 }, 422, "protegido")]
    [InlineData("x.docx", new byte[] { 0x50, 0x4B, 0x03, 0x04, 9, 9, 9, 9 }, 422, "corrompido")]
    [InlineData("x.pdf", new byte[] { 0x25, 0x50, 0x44, 0x46, 0x2D, 0x31, 9, 9 }, 422, "corrompido")]
    public void ArquivoInvalido_TemRespostaDistinta(string nome, byte[] conteudo, int status, string motivo)
    {
        var erro = Assert.Throws<ApiProblemException>(() => ImportadorDocumento.Importar(conteudo, nome, ImportadorDocumento.ModoDocumento,
            (bytes, avisos) => ConversorPdf.Converter(bytes, avisos, null, 60, default), default));
        Assert.Equal((status, motivo), (erro.Status, (string?)erro.Extensions!["motivo"]));
    }

    [Fact]
    public void BombaZip_EhRecusadaAntesDeAbrir()
    {
        using var memoria = new MemoryStream();
        using (var zip = new System.IO.Compression.ZipArchive(memoria, System.IO.Compression.ZipArchiveMode.Create, true))
        {
            using var entrada = zip.CreateEntry("word/document.xml", System.IO.Compression.CompressionLevel.SmallestSize).Open();
            var zeros = new byte[1024 * 1024];
            for (var i = 0; i < 101; i++) entrada.Write(zeros);
        }

        var erro = Assert.Throws<ApiProblemException>(() => ImportadorDocumento.Importar(memoria.ToArray(), "x.docx", ImportadorDocumento.ModoDocumento, null, default));
        Assert.Equal(413, erro.Status);
    }

    private static MultipartFormDataContent Formulario(byte[]? arquivo, string? nome, string? modo)
    {
        var form = new MultipartFormDataContent();
        if (arquivo is not null)
        {
            var conteudo = new ByteArrayContent(arquivo);
            conteudo.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");
            form.Add(conteudo, "arquivo", nome!);
        }

        if (modo is not null) form.Add(new StringContent(modo), "modo");
        return form;
    }

    [Fact]
    public async Task Endpoint_ConverteSemGravar_ValidaArquivoModoEPermissao()
    {
        var (sec, _) = await TestHelpers.CreateAuthenticatedClientForRoleAsync(factory, "SEC");
        var (tes, _) = await TestHelpers.CreateAuthenticatedClientForRoleAsync(factory, "TES");
        var antes = await TestHelpers.WithDbAsync(factory, db => Microsoft.EntityFrameworkCore.EntityFrameworkQueryableExtensions.CountAsync(db.DocumentosSecretaria));

        var ok = await sec.PostAsync("/api/Secretaria/Documentos/Importacao", Formulario(Docx(), "ata.docx", "documento"));
        Assert.Equal(HttpStatusCode.OK, ok.StatusCode);
        var corpo = (await ok.Content.ReadFromJsonAsync<JsonObject>())!;
        Assert.Equal("documento", (string)corpo["modo"]!);
        Assert.Contains("# Ata da reunião da diretoria", (string)corpo["markdown"]!);
        Assert.NotNull(corpo["avisos"]!.AsArray());

        var template = (await (await sec.PostAsync("/api/Secretaria/Documentos/Importacao", Formulario(Docx(true), "ata.docx", "Template")))
            .Content.ReadFromJsonAsync<JsonObject>())!;
        Assert.DoesNotContain(Sentinela, (string)template["markdown"]!);

        Assert.Equal(HttpStatusCode.BadRequest, (await sec.PostAsync("/api/Secretaria/Documentos/Importacao", Formulario(null, null, "documento"))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await sec.PostAsync("/api/Secretaria/Documentos/Importacao", Formulario(Docx(), "a.docx", "outro"))).StatusCode);
        Assert.Equal(HttpStatusCode.UnsupportedMediaType,
            (await sec.PostAsync("/api/Secretaria/Documentos/Importacao", Formulario(Encoding.UTF8.GetBytes("oi"), "a.txt", "documento"))).StatusCode);
        Assert.Equal(HttpStatusCode.RequestEntityTooLarge, (await sec.PostAsync("/api/Secretaria/Documentos/Importacao",
            Formulario(new byte[ImportadorDocumento.TamanhoMaximo + 1], "grande.docx", "documento"))).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await tes.PostAsync("/api/Secretaria/Documentos/Importacao", Formulario(Docx(), "ata.docx", "documento"))).StatusCode);
        Assert.Equal(antes, await TestHelpers.WithDbAsync(factory, db => Microsoft.EntityFrameworkCore.EntityFrameworkQueryableExtensions.CountAsync(db.DocumentosSecretaria)));
    }
}
