using System.Globalization;
using Almirante.Api.Entities;
using Almirante.Api.Resources;
using Almirante.Api.Validation.Usuarios;
using Microsoft.Extensions.Localization;

namespace Almirante.Api.Services;

public static class NotificacoesFabrica
{
    public const int TituloMaximo = 200;
    public const int MensagemMaximo = 1000;
    public const int ChaveOrigemMaximo = 100;

    public static bool EhDebito(Lancamento lancamento) =>
        lancamento.MembroId is not null && lancamento.TipoFluxo == TipoFluxoLancamento.Entrada;

    public static List<Notificacao> ParaDebitos(IEnumerable<Lancamento> lancamentos, DateTime agoraUtc) =>
        lancamentos.Where(EhDebito).Select(l => DebitoCadastrado(l, agoraUtc)).ToList();

    public static List<Notificacao> ParaEvento(Evento evento, IEnumerable<EventoMembro> participantes,
        IEnumerable<Lancamento> lancamentosDoCadastro, DateTime agoraUtc)
    {
        var lancamentos = lancamentosDoCadastro.Where(l => l.MembroId is not null && l.EventoId == evento.Id)
            .GroupBy(l => l.MembroId!.Value)
            .ToDictionary(g => g.Key, g => g.First());
        return participantes.Where(p => p.EventoId == evento.Id && p.MembroId is not null)
            .Select(p => p.MembroId!.Value)
            .Distinct()
            .Select(membroId => EventoCadastrado(evento, membroId, lancamentos.GetValueOrDefault(membroId), agoraUtc))
            .ToList();
    }

    public static string ChaveDebito(Guid lancamentoId) => $"lancamento:{lancamentoId:N}";

    public static string ChaveEvento(Guid eventoId) => $"evento:{eventoId:N}";

    public static Notificacao DebitoCadastrado(Lancamento lancamento, DateTime agoraUtc)
    {
        var descricao = string.IsNullOrWhiteSpace(lancamento.Descricao) ? "" : $" ({lancamento.Descricao.Trim()})";
        return Nova(lancamento.MembroId!.Value, TipoNotificacao.DebitoCadastrado, ChaveDebito(lancamento.Id), agoraUtc,
            $"Novo débito: {lancamento.Finalidade}",
            $"Foi registrado um débito de {Moeda(lancamento.Valor)} referente a {lancamento.Finalidade}{descricao}, " +
            $"com vencimento em {Data(lancamento.Vencimento)}.",
            eventoId: null, lancamento.Id);
    }

    public static Notificacao EventoCadastrado(Evento evento, Guid membroId, Lancamento? lancamento, DateTime agoraUtc)
    {
        var valor = lancamento is { Valor: > 0 }
            ? $" Valor a pagar: {Moeda(lancamento.Valor)}, com vencimento em {Data(lancamento.Vencimento)}."
            : " Não há valor a pagar por este evento.";
        return Nova(membroId, TipoNotificacao.EventoCadastrado, ChaveEvento(evento.Id), agoraUtc,
            $"Novo evento: {evento.Titulo}",
            $"Você está na lista de participantes do evento {evento.Titulo}, em {evento.Local}, no dia {Data(evento.DataEvento)}.{valor}",
            evento.Id, lancamento?.Id);
    }

    public static string ChaveDebitoAtrasado(Guid lancamentoId, DateOnly vencimento) =>
        $"atraso:{lancamentoId:N}:{vencimento.ToString("yyyyMMdd", CultureInfo.InvariantCulture)}";

    public static Notificacao DebitoAtrasado(Lancamento lancamento, DateTime agoraUtc)
    {
        var finalidade = string.IsNullOrWhiteSpace(lancamento.Finalidade) ? null : lancamento.Finalidade.Trim();
        var descricao = string.IsNullOrWhiteSpace(lancamento.Descricao) ? null : lancamento.Descricao.Trim();
        var referente = (finalidade, descricao) switch
        {
            ({ } f, { } d) => $" referente a {f} ({d})",
            ({ } f, null) => $" referente a {f}",
            (null, { } d) => $" referente a {d}",
            _ => "",
        };
        return Nova(lancamento.MembroId!.Value, TipoNotificacao.DebitoAtrasado, ChaveDebitoAtrasado(lancamento.Id, lancamento.Vencimento), agoraUtc,
            finalidade is null ? "Débito em atraso" : $"Débito em atraso: {finalidade}",
            $"O débito de {Moeda(lancamento.Valor)}{referente} venceu em {Data(lancamento.Vencimento)} e ainda não tem pagamento registrado.",
            lancamento.EventoId, lancamento.Id);
    }

    public static string ChaveDevolucao(Guid devolucaoId) => $"devolucao:{devolucaoId:N}";

    public static Notificacao DevolucaoEvento(IStringLocalizer<NotificacoesTextos> textos, Lancamento devolucao, string tituloEvento,
        DateTime agoraUtc) =>
        Nova(devolucao.MembroId!.Value, TipoNotificacao.DevolucaoEvento, ChaveDevolucao(devolucao.Id), agoraUtc,
            textos[NotificacoesTextos.DevolucaoEventoTitulo, tituloEvento],
            textos[NotificacoesTextos.DevolucaoEventoMensagem, Moeda(devolucao.Valor), tituloEvento],
            devolucao.EventoId, devolucao.Id);

    public static string ChaveSenhaAlterada(Guid alteracaoSenhaId) => $"senha:{alteracaoSenhaId:N}";

    public static Notificacao SenhaAlterada(Guid destinatarioId, Guid alteracaoSenhaId, TipoAlteracaoSenha tipo, DateTime agoraUtc) =>
        Nova(destinatarioId, TipoNotificacao.SenhaAlterada, ChaveSenhaAlterada(alteracaoSenhaId), agoraUtc,
            "Senha de acesso alterada",
            tipo == TipoAlteracaoSenha.RecuperacaoAssistida
                ? "Sua senha de acesso foi redefinida com uma autorização de recuperação emitida por um usuário autorizado da administração. " +
                  "Se você não reconhece esta ação, entre em contato com a administração."
                : "Sua senha de acesso foi alterada por um usuário autorizado da administração. " +
                  "Se você não reconhece esta ação, entre em contato com a administração.",
            eventoId: null, lancamentoId: null);

    public static string Moeda(decimal valor)
    {
        var texto = Math.Abs(valor).ToString("#,##0.00", CultureInfo.InvariantCulture);
        var brasileiro = string.Concat(texto.Select(c => c switch { ',' => '.', '.' => ',', _ => c }));
        return (valor < 0 ? "-R$ " : "R$ ") + brasileiro;
    }

    private static string Data(DateOnly data) => data.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture);

    private static Notificacao Nova(Guid destinatarioId, TipoNotificacao tipo, string chaveOrigem, DateTime agoraUtc,
        string titulo, string mensagem, Guid? eventoId, Guid? lancamentoId) => new()
    {
        Id = Guid.NewGuid(),
        DestinatarioId = destinatarioId,
        Tipo = tipo,
        Titulo = Ajustar(titulo, TituloMaximo),
        Mensagem = Ajustar(mensagem, MensagemMaximo),
        CriadaEmUtc = agoraUtc,
        EventoId = eventoId,
        LancamentoId = lancamentoId,
        ChaveOrigem = chaveOrigem,
        AvisoPendente = AvisoNotificacao.Criada,
        AvisoTentativas = 0,
        AvisoProximaTentativaEmUtc = agoraUtc,
    };

    private static string Ajustar(string texto, int maximo)
    {
        var compativel = TextoVarchar.ParaPagina1252(texto);
        return compativel.Length <= maximo ? compativel : compativel[..(maximo - 1)].TrimEnd() + "…";
    }
}
