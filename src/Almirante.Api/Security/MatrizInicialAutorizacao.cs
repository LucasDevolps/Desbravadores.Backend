namespace Almirante.Api.Security;

public static class MatrizInicialAutorizacao
{
    public static readonly string[] CargosConhecidos =
        [Roles.Admin, Roles.Diretor, Roles.DiretorAssociado, Roles.Secretario, Roles.Tesoureiro, "CAP", "CONS", "CONSA", "INST", "CPT", "SECU",
         "TESU", Roles.Almoxarife, "PAD", "COREC", "CAPU", Roles.Desbravador];

    private static readonly string[] Diretoria = [Roles.Admin, Roles.Diretor, Roles.DiretorAssociado];

    private static readonly string[] Cadastro =
        [Permissoes.UsuariosConsultar, Permissoes.UsuariosCriar, Permissoes.UsuariosEditar, Permissoes.UsuariosExcluir,
         Permissoes.UsuariosFotoAlterar, Permissoes.CargosConsultar];

    private static readonly string[] Senhas = [Permissoes.UsuariosSenhaAlterarTerceiros, Permissoes.UsuariosSenhaRecuperacaoAtender];

    private static readonly string[] Financeiro =
        [Permissoes.LancamentosConsultar, Permissoes.LancamentosCriar, Permissoes.LancamentosEditar, Permissoes.LancamentosExcluir,
         Permissoes.PagamentosRegistrar, Permissoes.TesourariaConsultar, Permissoes.DashboardFinanceiroConsultar];

    private static readonly string[] Gestao =
        [Permissoes.EventosConsultar, Permissoes.EventosCriar, Permissoes.EventosEditar, Permissoes.EventosExcluir, Permissoes.MembrosConsultar,
         Permissoes.DashboardConsultar];

    private static readonly string[] Formacao =
        [Permissoes.FormacaoGestaoConsultar, Permissoes.FormacaoGerenciar, Permissoes.FormacaoRevisoesAdministrar];

    private static readonly string[] AlmoxarifadoGestao =
        [Permissoes.AlmoxarifadoConsultar, Permissoes.AlmoxarifadoGerenciar];

    // Issue #228: tela e acervo da Secretaria. Semeadas no banco existente pela migration AddSecretariaDocumentos, e não pela AddRbacDinamico.
    private static readonly string[] Secretaria =
        [Permissoes.SecretariaConsultar, Permissoes.SecretariaDocumentosConsultar, Permissoes.SecretariaDocumentosCriar,
         Permissoes.SecretariaDocumentosEditar, Permissoes.SecretariaDocumentosExcluir];

    private static readonly string[] Autorizacao =
        [Permissoes.AutorizacaoConsultar, Permissoes.AutorizacaoCargosGerenciar, Permissoes.AutorizacaoConcessoesGerenciar,
         Permissoes.AutorizacaoRegrasAlvoGerenciar];

    public static readonly IReadOnlyDictionary<string, string[]> Concessoes = new Dictionary<string, string[]>(StringComparer.Ordinal)
    {
        [Roles.Admin] = [.. Cadastro, .. Senhas, .. Financeiro, .. Gestao, .. Formacao, .. AlmoxarifadoGestao,
            Permissoes.AlmoxarifadoResponsaveisDesignar, .. Autorizacao, .. Secretaria],
        [Roles.Diretor] = [.. Cadastro, .. Senhas, .. Financeiro, .. Gestao, .. Formacao, .. AlmoxarifadoGestao,
            Permissoes.AlmoxarifadoResponsaveisDesignar, .. Secretaria],
        [Roles.DiretorAssociado] = [.. Cadastro, .. Financeiro, .. Gestao, .. Formacao, .. AlmoxarifadoGestao,
            Permissoes.AlmoxarifadoResponsaveisDesignar, .. Secretaria],
        [Roles.Secretario] = [.. Cadastro, .. Senhas, .. Gestao, .. Formacao, .. AlmoxarifadoGestao, Permissoes.AlmoxarifadoResponsaveisDesignar,
            .. Secretaria],
        [Roles.Tesoureiro] = [.. Financeiro, .. Gestao, Permissoes.AlmoxarifadoConsultar],
        [Roles.Almoxarife] = [.. AlmoxarifadoGestao],
        ["CAP"] = [Permissoes.AlmoxarifadoConsultar],
        ["CONS"] = [Permissoes.AlmoxarifadoConsultar],
        ["CONSA"] = [Permissoes.AlmoxarifadoConsultar],
        ["INST"] = [Permissoes.AlmoxarifadoConsultar],
        ["CPT"] = [Permissoes.AlmoxarifadoConsultar],
        ["SECU"] = [Permissoes.AlmoxarifadoConsultar],
        ["TESU"] = [Permissoes.AlmoxarifadoConsultar],
        ["PAD"] = [Permissoes.AlmoxarifadoConsultar],
        ["COREC"] = [Permissoes.AlmoxarifadoConsultar],
        ["CAPU"] = [Permissoes.AlmoxarifadoConsultar],
    };

    private static readonly string[] OperacoesDeCadastro =
        [Permissoes.UsuariosCriar, Permissoes.UsuariosEditar, Permissoes.UsuariosExcluir, Permissoes.UsuariosFotoAlterar];

    private static readonly string[] CargosDeGestao = [Roles.Diretor, Roles.DiretorAssociado, Roles.Secretario, Roles.Tesoureiro];

    private static bool GerenciavaAntes(string solicitante, string alvo) =>
        alvo == Roles.Admin ? solicitante == Roles.Admin
        : !CargosDeGestao.Contains(alvo) || Diretoria.Contains(solicitante);

    private static readonly IReadOnlyDictionary<string, string[]> AlvosDeSenha = new Dictionary<string, string[]>(StringComparer.Ordinal)
    {
        [Roles.Admin] = [Roles.Secretario, Roles.Tesoureiro, Roles.Desbravador],
        [Roles.Diretor] = [Roles.Secretario, Roles.Tesoureiro, Roles.Desbravador],
        [Roles.Secretario] = [Roles.Desbravador],
    };

    public static IReadOnlyList<(string Solicitante, string Permissao, string Alvo)> RegrasAlvo { get; } = MontarRegras();

    private static List<(string, string, string)> MontarRegras()
    {
        var regras = new List<(string, string, string)>();
        foreach (var (solicitante, chaves) in Concessoes)
        {
            foreach (var operacao in OperacoesDeCadastro.Where(chaves.Contains))
            {
                regras.AddRange(CargosConhecidos.Where(alvo => GerenciavaAntes(solicitante, alvo)).Select(alvo => (solicitante, operacao, alvo)));
            }

            if (AlvosDeSenha.TryGetValue(solicitante, out var alvosSenha))
            {
                foreach (var operacao in Senhas.Where(chaves.Contains))
                {
                    regras.AddRange(alvosSenha.Select(alvo => (solicitante, operacao, alvo)));
                }
            }
        }

        return regras;
    }

    public static readonly string[] Protegidos = [Roles.Admin];
}
