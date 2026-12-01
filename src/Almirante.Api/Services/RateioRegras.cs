using System.Globalization;
using Almirante.Api.Entities;
using Almirante.Api.Infrastructure;

namespace Almirante.Api.Services;

// Parcela de entrada do cálculo: Pessoa é o MembroId ou o VisitanteId, a chave estável que ordena a distribuição dos centavos.
public sealed record ParcelaRateio(Guid ParticipanteId, Guid Pessoa, bool Elegivel, decimal? ValorFixado);

public sealed record MovimentoQuitacao(DateOnly Data, DateTime RegistradoEmUtc, decimal Valor);

// Regras puras do rateio por item (issues #250 e #251) e da situação de uma cobrança paga por recebimentos sucessivos (issue #252).
public static class RateioRegras
{
    public const int CustosMaximo = 30;
    public const int ExtrasMaximo = 10;
    public const int VisitantesMaximo = 200;

    public const string CodigoSemElegiveis = "EVENTO_ITEM_SEM_ELEGIVEIS";
    public const string CodigoFixadosExcedem = "EVENTO_ITEM_FIXADOS_EXCEDEM_TOTAL";

    // Calcula a parcela de cada participante em um item. PorParticipante: cada elegível paga o valor do item (ou o valor fixado para ele).
    // TotalFixo: os valores fixados são preservados e o restante é dividido igualmente entre os demais elegíveis; os centavos que sobram
    // vão, um a um, para os primeiros participantes em ordem crescente de Pessoa (critério determinístico). Não elegível paga zero.
    public static IReadOnlyDictionary<Guid, decimal> Calcular(string tituloItem, ModalidadeItemCusto modalidade, decimal valor,
        IReadOnlyCollection<ParcelaRateio> parcelas)
    {
        var resultado = parcelas.ToDictionary(p => p.ParticipanteId, _ => 0m);
        var elegiveis = parcelas.Where(p => p.Elegivel).ToList();
        if (modalidade == ModalidadeItemCusto.PorParticipante)
        {
            foreach (var p in elegiveis)
            {
                resultado[p.ParticipanteId] = p.ValorFixado ?? valor;
            }

            return resultado;
        }

        var fixados = elegiveis.Where(p => p.ValorFixado is not null).ToList();
        foreach (var p in fixados)
        {
            resultado[p.ParticipanteId] = p.ValorFixado!.Value;
        }

        var restante = valor - fixados.Sum(p => p.ValorFixado!.Value);
        if (restante < 0)
        {
            throw ApiProblemException.Conflict("Valores fixados excedem o total do item.",
                $"Os valores fixados individualmente no item \"{tituloItem}\" somam mais que o total do item ({Moeda(valor)}).",
                new Dictionary<string, object?> { ["codigo"] = CodigoFixadosExcedem, ["item"] = tituloItem });
        }

        var livres = elegiveis.Where(p => p.ValorFixado is null).OrderBy(p => p.Pessoa).ThenBy(p => p.ParticipanteId).ToList();
        if (livres.Count == 0)
        {
            if (restante > 0)
            {
                throw ApiProblemException.Conflict("Item sem participante elegível.",
                    $"O item \"{tituloItem}\" ainda tem {Moeda(restante)} a ratear, mas nenhum participante elegível sem valor fixado para absorvê-lo.",
                    new Dictionary<string, object?> { ["codigo"] = CodigoSemElegiveis, ["item"] = tituloItem, ["valorNaoRateado"] = restante });
            }

            return resultado;
        }

        var centavos = (long)(restante * 100m);
        var baseCentavos = centavos / livres.Count;
        var sobra = centavos % livres.Count;
        for (var i = 0; i < livres.Count; i++)
        {
            resultado[livres[i].ParticipanteId] = (baseCentavos + (i < sobra ? 1 : 0)) / 100m;
        }

        return resultado;
    }

    // Custo do item no evento: o total fixo, ou a soma das parcelas quando o valor é por participante.
    public static decimal CustoDoItem(ModalidadeItemCusto modalidade, decimal valor, IEnumerable<decimal> parcelas) =>
        modalidade == ModalidadeItemCusto.TotalFixo ? valor : parcelas.Sum();

    public static decimal Saldo(decimal valor, decimal recebido) => Math.Max(0m, valor - recebido);

    // Crédito do participante: o que entrou acima do valor atual da cobrança, descontado o que já está em devolução.
    public static decimal Credito(decimal valor, decimal recebido, decimal emDevolucao) => Math.Max(0m, recebido - valor - emDevolucao);

    // Data em que os recebimentos, em ordem de data e registro, alcançaram o valor da cobrança; nula enquanto não quitou.
    public static DateOnly? DataQuitacao(decimal valor, IEnumerable<MovimentoQuitacao> movimentos)
    {
        if (valor <= 0)
        {
            return null;
        }

        var acumulado = 0m;
        foreach (var m in movimentos.OrderBy(m => m.Data).ThenBy(m => m.RegistradoEmUtc))
        {
            acumulado += m.Valor;
            if (acumulado >= valor)
            {
                return m.Data;
            }
        }

        return null;
    }

    // Atualiza status e dados de liquidação de uma cobrança paga por recebimentos: Pago quando o recebido alcança o valor; senão Pendente,
    // ou Atrasado com o vencimento passado. valorPago guarda o valor quitado (nunca acima do valor; o excedente é crédito).
    public static void AplicarSituacao(Lancamento cobranca, IReadOnlyCollection<MovimentoQuitacao> movimentos, Guid usuarioId, DateTime agoraUtc,
        DateOnly hoje)
    {
        var recebido = movimentos.Sum(m => m.Valor);
        var quitada = recebido > 0 && recebido >= cobranca.Valor;
        if (quitada && cobranca.Valor > 0)
        {
            var data = DataQuitacao(cobranca.Valor, movimentos)!.Value;
            if (cobranca.Status != StatusLancamento.Pago || cobranca.DataPagamento != data || cobranca.ValorPago != cobranca.Valor)
            {
                cobranca.Status = StatusLancamento.Pago;
                cobranca.DataPagamento = data;
                cobranca.ValorPago = cobranca.Valor;
                cobranca.PagamentoRegistradoPorUsuarioId = usuarioId;
                cobranca.PagamentoRegistradoEmUtc = agoraUtc;
            }

            return;
        }

        cobranca.DataPagamento = null;
        cobranca.ValorPago = null;
        cobranca.PagamentoRegistradoPorUsuarioId = null;
        cobranca.PagamentoRegistradoEmUtc = null;
        if (quitada)
        {
            cobranca.Status = StatusLancamento.Pago;
        }
        else if (cobranca.Status == StatusLancamento.Pago)
        {
            cobranca.Status = cobranca.Vencimento < hoje ? StatusLancamento.Atrasado : StatusLancamento.Pendente;
        }
        else if (cobranca.Status == StatusLancamento.Atrasado && cobranca.Vencimento >= hoje)
        {
            // Mesma regra do PUT de evento: vencimento que ainda não passou tira do atraso; marcar atraso fica com a rotina (que notifica).
            cobranca.Status = StatusLancamento.Pendente;
        }
    }

    // Distribuição automática de um recebimento: preenche o saldo de cada item na ordem informada até esgotar o valor.
    public static IReadOnlyList<(Guid Alvo, decimal Valor)> DistribuirAutomaticamente(decimal valor, IEnumerable<(Guid Alvo, decimal Saldo)> itens)
    {
        var resultado = new List<(Guid, decimal)>();
        var restante = valor;
        foreach (var (alvo, saldo) in itens)
        {
            if (restante <= 0)
            {
                break;
            }

            var parte = Math.Min(saldo, restante);
            if (parte > 0)
            {
                resultado.Add((alvo, parte));
                restante -= parte;
            }
        }

        return resultado;
    }

    public static string Moeda(decimal valor) => valor.ToString("F2", CultureInfo.InvariantCulture);
}
