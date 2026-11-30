using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json.Nodes;
using Almirante.Api.Entities;
using Almirante.Api.Services.Secretaria;
using DocumentFormat.OpenXml.Packaging;
using S = DocumentFormat.OpenXml.Spreadsheet;
using W = DocumentFormat.OpenXml.Wordprocessing;

namespace Almirante.Api.Tests;

// Issue #231 sem SQL Server: estrutura do Markdown, formatos permitidos, os quatro geradores (lidos de volta com OpenXML e conferidos no PDF)
// e o endpoint de exportação sobre o banco em memória.
public sealed class SecretariaExportacaoTests(AlmiranteApiFactory factory) : IClassFixture<AlmiranteApiFactory>
{
    private const string Ata = "# Ata da reunião\n\nPauta: **acampamento** de verão e *orçamento*.\n\n- Item um\n- Item dois\n\n| Nome | Presença |\n| --- | --- |\n| João | Sim |\n";
    private const string Lista = "## Presença\n\n| Nome | Cargo | Observação |\n| --- | --- | --- |\n| Ana | DS | |\n| =SOMA(A1) | CONS | ok |\n\n## Custos\n\n| Item | Valor |\n| --- | --- |\n| Ônibus | 350,00 |\n";

    [Theory]
    [InlineData(Ata, EstruturaDocumento.Textual)]
    [InlineData(Lista, EstruturaDocumento.Tabular)]
    [InlineData("| a | b |\n| - | - |\n| 1 | 2 |", EstruturaDocumento.Tabular)]
    [InlineData("Só texto.", EstruturaDocumento.Textual)]
    [InlineData("", EstruturaDocumento.Textual)]
    [InlineData("# Título sem tabela", EstruturaDocumento.Textual)]
    public void Estrutura_TabularSoComTabelasETitulos(string markdown, EstruturaDocumento esperada)
    {
        Assert.Equal(esperada, DocumentoMarkdown.Estrutura(markdown));
        Assert.Equal(esperada == EstruturaDocumento.Tabular ? ["pdf", "md", "xlsx"] : ["pdf", "md", "docx"], ExportadorDocumento.Formatos(esperada));
    }

    [Fact]
    public void Leitura_ConverteTitulosParagrafosListasCodigoCitacaoETabelas()
    {
        var blocos = DocumentoMarkdown.Ler("# T\n\n> citação\n\n1. um\n2. dois\n   - sub\n\n```\nx = 1\n```\n\n---\n\n| A |\n| - |\n| 1 |\n\n![logo](http://x/y.png)");

        Assert.Equal(1, Assert.IsType<TituloBloco>(blocos[0]).Nivel);
        Assert.True(Assert.IsType<ParagrafoBloco>(blocos[1]).Citacao);
        Assert.Equal(["1.", "2.", "•"], blocos.OfType<ItemListaBloco>().Select(i => i.Marcador));
        Assert.Equal(1, blocos.OfType<ItemListaBloco>().Last().Nivel);
        Assert.Equal("x = 1", Assert.Single(blocos.OfType<CodigoBloco>()).Texto);
        Assert.Single(blocos.OfType<SeparadorBloco>());
        Assert.Equal("T", Assert.Single(blocos.OfType<TabelaBloco>()).Titulo);
        Assert.Contains("[imagem: logo]", DocumentoMarkdown.Texto(blocos.OfType<ParagrafoBloco>().Last().Trechos));
    }

    [Theory]
    [InlineData("Ata 23/11/2026", "pdf", "Ata 23_11_2026.pdf")]
    [InlineData("  ...  ", "md", "documento.md")]
    [InlineData("Relação: \"final\"?", "docx", "Relação_ _final__.docx")]
    public void NomeDoArquivo_UsaOTituloSemCaracteresInvalidos(string titulo, string formato, string esperado) =>
        Assert.Equal(esperado, ExportadorDocumento.NomeArquivo(titulo, formato));

    [Fact]
    public void NomesDeColunaEDeAba_SeguemAsRegrasDoExcel()
    {
        Assert.Equal(["A", "Z", "AA", "AZ", "BA"], new[] { 0, 25, 26, 51, 52 }.Select(ExportadorDocumento.Coluna));
        var usados = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        Assert.Equal("Tabela 1", ExportadorDocumento.NomeAba(null, 0, usados));
        Assert.Equal("Custos", ExportadorDocumento.NomeAba("Cus/tos", 1, usados));
        Assert.Equal("custos (2)", ExportadorDocumento.NomeAba("custos", 2, usados));
        Assert.Equal(31, ExportadorDocumento.NomeAba(new string('x', 40), 3, usados).Length);
        Assert.Equal("Tabela 6", ExportadorDocumento.NomeAba("[]", 5, usados));
    }

    [Fact]
    public void Md_DevolveOMarkdownSalvoEmUtf8()
    {
        var arquivo = ExportadorDocumento.Exportar("Ata", Lista, ExportadorDocumento.Md);
        Assert.Equal(Lista, Encoding.UTF8.GetString(arquivo.Conteudo));
        Assert.StartsWith("text/markdown", arquivo.ContentType);
    }

    [Fact]
    public void Docx_TemTitulosParagrafosListaETabelaNativaEditaveis()
    {
        var arquivo = ExportadorDocumento.Exportar("Ata da reunião", Ata, ExportadorDocumento.Docx);

        using var doc = WordprocessingDocument.Open(new MemoryStream(arquivo.Conteudo), false);
        var corpo = doc.MainDocumentPart!.Document.Body!;
        var textos = corpo.Elements<W.Paragraph>().Select(p => p.InnerText).ToList();
        Assert.Contains("Ata da reunião", textos);
        Assert.Contains("Pauta: acampamento de verão e orçamento.", textos);
        Assert.Contains(corpo.Elements<W.Paragraph>(), p => p.InnerText == "Item dois" && p.ParagraphProperties?.NumberingProperties is not null);
        Assert.Contains(corpo.Elements<W.Paragraph>(), p => p.InnerText == "Ata da reunião" && p.ParagraphProperties?.ParagraphStyleId?.Val == "Heading1");

        var reimportado = ImportadorDocumento.Importar(arquivo.Conteudo, "ata.docx", ImportadorDocumento.ModoDocumento, null, default).Markdown;
        Assert.Contains("# Ata da reunião\n", reimportado);
        Assert.Contains("- Item um\n- Item dois", reimportado.Replace("\n\n- ", "\n- "));
        Assert.Contains("| Nome | Presença |\n| --- | --- |\n| João | Sim |", reimportado);
        var tabela = Assert.Single(corpo.Elements<W.Table>());
        Assert.Equal(["Nome", "Presença", "João", "Sim"], tabela.Descendants<W.TableCell>().Select(c => c.InnerText));
        Assert.NotNull(tabela.Descendants<W.TableRow>().First().Descendants<W.Bold>().FirstOrDefault());
        Assert.Contains(corpo.Descendants<W.Run>(), r => r.InnerText == "acampamento" && r.RunProperties?.Bold is not null);
        Assert.Equal("Ata da reunião", doc.PackageProperties.Title);
    }

    [Fact]
    public void Xlsx_UmaAbaPorTabela_CelulasDeTexto_VaziasPreservadas()
    {
        var arquivo = ExportadorDocumento.Exportar("Lista", Lista, ExportadorDocumento.Xlsx);

        using var planilha = SpreadsheetDocument.Open(new MemoryStream(arquivo.Conteudo), false);
        var livro = planilha.WorkbookPart!;
        var abas = livro.Workbook.Sheets!.Elements<S.Sheet>().ToList();
        Assert.Equal(["Presença", "Custos"], abas.Select(a => a.Name!.Value));
        var celulas = ((WorksheetPart)livro.GetPartById(abas[0].Id!)).Worksheet.Descendants<S.Cell>()
            .ToDictionary(c => c.CellReference!.Value!, c => c.InnerText);
        Assert.Equal("Observação", celulas["C1"]);
        Assert.Equal("Ana", celulas["A2"]);
        Assert.False(celulas.ContainsKey("C2"));
        Assert.Equal("=SOMA(A1)", celulas["A3"]);
        Assert.Empty(((WorksheetPart)livro.GetPartById(abas[0].Id!)).Worksheet.Descendants<S.CellFormula>());
        Assert.Equal("350,00", ((WorksheetPart)livro.GetPartById(abas[1].Id!)).Worksheet.Descendants<S.Cell>().Last().InnerText);
    }

    [Fact]
    public void Pdf_ValidoComAcentosNaCodePage1252_EQuebraDePagina()
    {
        var curto = ExportadorDocumento.Exportar("Ata da reunião", Ata, ExportadorDocumento.Pdf);
        var texto = Encoding.Latin1.GetString(curto.Conteudo);
        Assert.StartsWith("%PDF-1.4", texto);
        Assert.EndsWith("%%EOF\n", texto);
        Assert.Contains("(Ata da reunião)", texto);
        Assert.Contains("| João | Sim      |", texto);
        Assert.Contains("/Count 1", texto);
        Assert.Equal("application/pdf", curto.ContentType);

        var longo = string.Join("\n\n", Enumerable.Range(1, 120).Select(i => $"Parágrafo {i} com (parênteses) e \\barra."));
        var paginas = Encoding.Latin1.GetString(ExportadorDocumento.Exportar("Longo", longo, ExportadorDocumento.Pdf).Conteudo);
        Assert.Matches(@"/Count [3-9]", paginas);
        Assert.Contains(@"\(parênteses\) e \\barra", paginas);
    }

    [Fact]
    public void Quebra_RespeitaPalavrasEPartePalavraLonga()
    {
        Assert.Equal(["um dois", "tres"], PdfSimples.Quebrar("um dois tres", 8));
        Assert.Equal(["abcde", "fgh"], PdfSimples.Quebrar("abcdefgh", 5));
        Assert.Equal([""], PdfSimples.Quebrar("   ", 5));
    }

    private Task<DocumentoSecretaria> SemearAsync(string titulo, string conteudo, int? estrutura, bool excluido = false) =>
        TestHelpers.WithDbAsync(factory, async db =>
        {
            var autor = await TestHelpers.AddUsuarioAsync(factory, $"Autora {Guid.NewGuid():N}"[..20], "SEC");
            var documento = new DocumentoSecretaria
            {
                Id = Guid.NewGuid(), Titulo = titulo, Tipo = $"T{Guid.NewGuid():N}"[..20], Conteudo = conteudo, EstruturaConteudo = estrutura,
                CriadoPorUsuarioId = autor.Id, CriadoEmUtc = DateTime.UtcNow, AtualizadoPorUsuarioId = autor.Id, AtualizadoEmUtc = DateTime.UtcNow,
                IdempotencyKey = Guid.NewGuid().ToString(), RequestHash = new string('0', 64), Versao = [0, 0, 0, 0, 0, 0, 7, 209],
                Excluido = excluido, MotivoExclusao = excluido ? "x" : null, ExcluidoPorUsuarioId = excluido ? autor.Id : null,
                ExcluidoEmUtc = excluido ? DateTime.UtcNow : null,
            };
            db.DocumentosSecretaria.Add(documento);
            await db.SaveChangesAsync();
            return documento;
        });

    [Fact]
    public async Task Endpoint_BaixaOsFormatosPermitidos_ComMimeENome_ERecusaOsDemais()
    {
        var ata = await SemearAsync("Ata da reunião", Ata, estrutura: null);
        var lista = await SemearAsync("Lista de presença", Lista, (int)EstruturaDocumento.Tabular);
        var (client, _) = await TestHelpers.CreateAuthenticatedClientForRoleAsync(factory, "SEC");

        foreach (var (doc, formato, mime) in new[] { (ata, "pdf", "application/pdf"), (ata, "md", "text/markdown"),
                     (ata, "DOCX", "application/vnd.openxmlformats-officedocument.wordprocessingml.document"),
                     (lista, "xlsx", "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet") })
        {
            var resposta = await client.GetAsync($"/api/Secretaria/Documentos/{doc.Id}/exportar?formato={formato}");
            Assert.Equal(HttpStatusCode.OK, resposta.StatusCode);
            Assert.StartsWith(mime, resposta.Content.Headers.ContentType!.ToString());
            Assert.Equal("attachment", resposta.Content.Headers.ContentDisposition!.DispositionType);
            Assert.Equal($"{doc.Titulo}.{formato.ToLowerInvariant()}", resposta.Content.Headers.ContentDisposition.FileNameStar);
            Assert.NotEmpty(await resposta.Content.ReadAsByteArrayAsync());
        }

        var incompativel = await client.GetAsync($"/api/Secretaria/Documentos/{ata.Id}/exportar?formato=xlsx");
        Assert.Equal(HttpStatusCode.BadRequest, incompativel.StatusCode);
        Assert.Equal(["pdf", "md", "docx"], (await incompativel.Content.ReadFromJsonAsync<JsonObject>())!["formatosExportacao"]!.AsArray().Select(f => (string)f!));
        Assert.StartsWith("application/problem+json", incompativel.Content.Headers.ContentType!.ToString());
        Assert.Equal(HttpStatusCode.BadRequest, (await client.GetAsync($"/api/Secretaria/Documentos/{lista.Id}/exportar?formato=docx")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.GetAsync($"/api/Secretaria/Documentos/{lista.Id}/exportar?formato=odt")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.GetAsync($"/api/Secretaria/Documentos/{lista.Id}/exportar")).StatusCode);
    }

    [Fact]
    public async Task Endpoint_404ParaExcluidoOuInexistente_403SemPermissao_EFormatosNaListagemENoDetalhe()
    {
        var excluido = await SemearAsync("Excluído", Ata, (int)EstruturaDocumento.Textual, excluido: true);
        var lista = await SemearAsync("Lista", Lista, estrutura: null);
        var (sec, _) = await TestHelpers.CreateAuthenticatedClientForRoleAsync(factory, "SEC");
        var (ds, _) = await TestHelpers.CreateAuthenticatedClientForRoleAsync(factory, "DS");

        Assert.Equal(HttpStatusCode.NotFound, (await sec.GetAsync($"/api/Secretaria/Documentos/{excluido.Id}/exportar?formato=pdf")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await sec.GetAsync($"/api/Secretaria/Documentos/{Guid.NewGuid()}/exportar?formato=pdf")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await ds.GetAsync($"/api/Secretaria/Documentos/{lista.Id}/exportar?formato=pdf")).StatusCode);

        var detalhe = (await sec.GetFromJsonAsync<JsonObject>($"/api/Secretaria/Documentos/{lista.Id}"))!;
        Assert.Equal(["pdf", "md", "xlsx"], detalhe["formatosExportacao"]!.AsArray().Select(f => (string)f!));
        var pagina = (await sec.GetFromJsonAsync<JsonObject>($"/api/Secretaria/Documentos?tipo={lista.Tipo}"))!;
        Assert.Equal(["pdf", "md", "xlsx"], pagina["items"]![0]!["formatosExportacao"]!.AsArray().Select(f => (string)f!));
    }
}
