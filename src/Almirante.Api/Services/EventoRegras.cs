using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Almirante.Api.Dtos;
using Almirante.Api.Entities;
using Almirante.Api.Infrastructure;

namespace Almirante.Api.Services;

public sealed record EventoItemNormalizado(string Titulo, decimal Valor);

public sealed record EventoNormalizado(
    string Titulo,
    string? Descricao,
    DateOnly DataEvento,
    string Local,
    bool TransporteEhGratis,
    decimal TransporteValor,
    bool AlimentacaoIndividual,
    decimal AlimentacaoValor,
    decimal SeguroObrigatorio,
    IReadOnlyList<Guid> Membros,
    IReadOnlyList<EventoItemNormalizado> Itens,
    bool ItensInformados)
{
    public decimal ItensAdicionaisValor => Itens.Sum(i => i.Valor);

    public decimal ValorPorMembro => TransporteValor + AlimentacaoValor + SeguroObrigatorio + ItensAdicionaisValor;

    public decimal Total => ValorPorMembro * Membros.Count;

    public bool GeraCobranca => EventoRegras.GeraCobranca(ValorPorMembro);
}

public sealed record EventoTotais(decimal Estimado, decimal Pago, decimal AReceber, decimal Devolvido);

public sealed record CustoNormalizado(Guid? Id, string Titulo, ModalidadeItemCusto Modalidade, decimal Valor);

public sealed record VisitanteNormalizado(Guid? Id, string? Nome, string? Cpf, string? Telefone, string? Email);

public sealed record RateioNormalizado(
    string Titulo,
    string? Descricao,
    DateOnly DataEvento,
    string Local,
    IReadOnlyList<CustoNormalizado> Custos,
    IReadOnlyList<Guid> Membros,
    IReadOnlyList<VisitanteNormalizado> Visitantes);

public static class EventoRegras
{
    public const decimal ValorMaximo = 9_999_999_999_999_999.99m;
    public const int TituloMaximo = 150;
    public const int DescricaoMaximo = 2000;
    public const int LocalMaximo = 200;
    public const int MotivoMaximo = 255;
    public const int ItemTituloMaximo = 100;
    public const int ItensMaximo = 20;

    public static DateOnly PrimeiroDiaDoMes(DateTimeOffset agoraUtc) => new(agoraUtc.UtcDateTime.Year, agoraUtc.UtcDateTime.Month, 1);

    public static bool DataDeCadastroValida(DateOnly dataEvento, DateTimeOffset agoraUtc) => dataEvento >= PrimeiroDiaDoMes(agoraUtc);

    public static string MensagemDataDeCadastro(DateTimeOffset agoraUtc) =>
        $"dataEvento deve ser a partir de {PrimeiroDiaDoMes(agoraUtc):yyyy-MM-dd} (primeiro dia do mês atual, UTC).";

    public static DateOnly UltimoDiaDoMes(DateTimeOffset agoraUtc) =>
        PrimeiroDiaDoMes(agoraUtc).AddMonths(1).AddDays(-1);

    public static (DateOnly Inicial, DateOnly Final) PeriodoPadrao(DateTimeOffset agoraUtc) =>
        (PrimeiroDiaDoMes(agoraUtc).AddDays(-30), UltimoDiaDoMes(agoraUtc).AddDays(30));

    public static string NormalizarLocal(string? local) =>
        string.Join(' ', (local ?? string.Empty).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

    public static string NormalizarTitulo(string? titulo) => NormalizarLocal(titulo);

    public static string? NormalizarDescricao(string? descricao)
    {
        var texto = (descricao ?? string.Empty).Replace("\r\n", "\n").Replace('\r', '\n').Trim();
        return texto.Length == 0 ? null : texto;
    }

    public static bool GeraCobranca(decimal valorPorMembro) => valorPorMembro > 0;

    public static bool ValorValido(decimal valor) => valor >= 0 && valor <= ValorMaximo && decimal.Round(valor, 2) == valor;

    public static string? NormalizarIdempotencyKey(string? key) =>
        Guid.TryParse(key?.Trim(), out var id) ? id.ToString("D") : null;

    public static EventoNormalizado Normalizar(EventoConteudoRequest request)
    {
        var gratis = request.Transporte!.EhGratis!.Value;
        var individual = request.Alimentacao!.Individual!.Value;
        return new EventoNormalizado(
            NormalizarTitulo(request.Titulo),
            NormalizarDescricao(request.Descricao),
            request.DataEvento!.Value,
            NormalizarLocal(request.Local),
            gratis,
            gratis ? 0m : request.Transporte.Valor!.Value,
            individual,
            individual ? 0m : request.Alimentacao.Valor!.Value,
            request.SeguroObrigatorio!.Value,
            request.Membros!.OrderBy(m => m).ToArray(),
            (request.ItensAdicionais ?? []).Select(i => new EventoItemNormalizado(NormalizarTitulo(i.Titulo), i.Valor!.Value)).ToArray(),
            request.ItensAdicionais is not null);
    }

    public static RateioNormalizado NormalizarRateio(EventoConteudoRequest request) => new(
        NormalizarTitulo(request.Titulo),
        NormalizarDescricao(request.Descricao),
        request.DataEvento!.Value,
        NormalizarLocal(request.Local),
        request.Custos!.Select(c => new CustoNormalizado(c.Id, NormalizarTitulo(c.Titulo), c.Modalidade!.Value, c.Valor!.Value)).ToArray(),
        (request.Membros ?? []).Distinct().OrderBy(m => m).ToArray(),
        (request.Visitantes ?? []).Select(NormalizarVisitante).ToArray());

    public static VisitanteNormalizado NormalizarVisitante(VisitanteRequest v) => new(
        v.Id,
        v.Nome is null ? null : NormalizarTitulo(v.Nome),
        UsuariosService.NormalizarCpf(v.Cpf),
        string.IsNullOrWhiteSpace(v.Telefone) ? null : UsuariosService.NormalizarTelefone(v.Telefone),
        string.IsNullOrWhiteSpace(v.Email) ? null : v.Email.Trim().ToLowerInvariant());

    public static string HashRateio(RateioNormalizado e, Guid? eventoReferenciaId)
    {
        var canonical = string.Join('|',
            "evento.rateio.v1",
            JsonSerializer.Serialize(e.Titulo),
            JsonSerializer.Serialize(e.Descricao),
            e.DataEvento.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            JsonSerializer.Serialize(e.Local),
            eventoReferenciaId?.ToString("D") ?? "-",
            string.Join(',', e.Membros.Select(m => m.ToString("D"))),
            string.Join(',', e.Custos.Select(c => JsonSerializer.Serialize(c.Titulo) + "=" + (int)c.Modalidade + ":" +
                c.Valor.ToString("F2", CultureInfo.InvariantCulture))),
            string.Join(',', e.Visitantes.Select(v => v.Id?.ToString("D") ?? JsonSerializer.Serialize(new[] { v.Nome, v.Cpf, v.Telefone, v.Email }))));
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(canonical)));
    }

    public static bool MesmaComposicaoDeValores(IEnumerable<EventoItemNormalizado> a, IEnumerable<EventoItemNormalizado> b) =>
        a.Select(i => i.Valor).Order().SequenceEqual(b.Select(i => i.Valor).Order());

    public static string DescricaoLancamento(string titulo, DateOnly data)
    {
        var texto = $"Evento - {titulo} - {data.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture)}";
        return texto.Length <= 500 ? texto : texto[..500];
    }

    public static string Hash(EventoNormalizado e, Guid? eventoReferenciaId)
    {
        var canonical = string.Join('|',
            "evento.v2",
            JsonSerializer.Serialize(e.Titulo),
            JsonSerializer.Serialize(e.Descricao),
            e.DataEvento.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            JsonSerializer.Serialize(e.Local),
            e.TransporteEhGratis ? "1" : "0",
            e.TransporteValor.ToString("F2", CultureInfo.InvariantCulture),
            e.AlimentacaoIndividual ? "1" : "0",
            e.AlimentacaoValor.ToString("F2", CultureInfo.InvariantCulture),
            e.SeguroObrigatorio.ToString("F2", CultureInfo.InvariantCulture),
            eventoReferenciaId?.ToString("D") ?? "-",
            string.Join(',', e.Membros.OrderBy(m => m).Select(m => m.ToString("D"))));
        if (e.Itens.Count > 0)
        {
            canonical += "|itens:" + string.Join(',', e.Itens.Select(i =>
                JsonSerializer.Serialize(i.Titulo) + "=" + i.Valor.ToString("F2", CultureInfo.InvariantCulture)));
        }

        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(canonical)));
    }

    public static decimal ValorDevido(decimal valorPorMembro, EventoLancamentoDto cobranca) =>
        cobranca.ValorAjustado ? cobranca.Valor : Math.Min(cobranca.Valor, valorPorMembro);

    public static decimal ValorAReceber(decimal valorPorMembro, EventoLancamentoDto cobranca) =>
        cobranca is { Status: Entities.StatusLancamento.Pago, ValorPago: null }
            ? 0m
            : Math.Max(0m, ValorDevido(valorPorMembro, cobranca) - (cobranca.ValorPago ?? 0m));

    public static EventoTotais Totais(decimal valorPorMembro, IReadOnlyCollection<EventoLancamentoDto> cobrancas,
        IReadOnlyCollection<EventoDevolucaoDto> devolucoes) => new(
        cobrancas.Sum(c => ValorDevido(valorPorMembro, c)),
        cobrancas.Sum(c => c.ValorPago ?? 0m),
        cobrancas.Sum(c => ValorAReceber(valorPorMembro, c)),
        devolucoes.Sum(d => d.ValorDevolvido ?? 0m));

    public static string VersaoParaTexto(byte[] versao) => Convert.ToBase64String(versao);

    public static bool TentarLerVersao(string? texto, out byte[] versao)
    {
        versao = new byte[8];
        return !string.IsNullOrWhiteSpace(texto) && Convert.TryFromBase64String(texto.Trim(), versao, out var escritos) && escritos == 8;
    }

    public const string AcaoSituacao = "SituacaoPasseio";

    // Issue #238: um passeio só é marcado como realizado depois de acontecer; cancelar ou voltar para planejado vale a qualquer momento.
    public static void ConferirSituacao(SituacaoOperacionalEvento situacao, DateOnly dataEvento, DateOnly hoje)
    {
        if (situacao == SituacaoOperacionalEvento.Realizado && dataEvento > hoje)
        {
            throw ApiProblemException.Conflict("Passeio ainda não aconteceu.",
                $"Um passeio só pode ser marcado como Realizado a partir da sua data ({dataEvento:yyyy-MM-dd}).");
        }
    }

    // Taxa de conclusão (issue #238): realizados ÷ (realizados + cancelados), quatro casas; null quando nenhum passeio foi concluído nem cancelado.
    public static decimal? TaxaConclusao(int realizados, int cancelados) =>
        realizados + cancelados == 0 ? null : decimal.Round((decimal)realizados / (realizados + cancelados), 4, MidpointRounding.AwayFromZero);
}
