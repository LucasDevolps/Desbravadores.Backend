namespace Almirante.Api.Entities;

public sealed class DocumentoSecretaria
{
    public Guid Id { get; set; }
    public string Titulo { get; set; } = string.Empty;

    // Texto livre digitado pelo secretário (ata, autorização, ficha...): não há catálogo fechado de tipos.
    public string Tipo { get; set; } = string.Empty;

    // Markdown salvo: a fonte usada para reabrir, editar e exportar o documento.
    public string Conteudo { get; set; } = string.Empty;

    // Issue #231: estrutura do Markdown salvo (1 textual, 2 tabular), recalculada a cada gravação; decide DOCX ou XLSX. Null nos documentos
    // gravados antes da #231, calculada na leitura.
    public int? EstruturaConteudo { get; set; }

    public Guid CriadoPorUsuarioId { get; set; }
    public DateTime CriadoEmUtc { get; set; }
    public Guid AtualizadoPorUsuarioId { get; set; }
    public DateTime AtualizadoEmUtc { get; set; }

    public bool Excluido { get; set; }
    public string? MotivoExclusao { get; set; }
    public Guid? ExcluidoPorUsuarioId { get; set; }
    public DateTime? ExcluidoEmUtc { get; set; }

    // Criação idempotente: a mesma chave do mesmo usuário nunca cria um segundo documento.
    public string IdempotencyKey { get; set; } = string.Empty;
    public string RequestHash { get; set; } = string.Empty;

    public byte[] Versao { get; set; } = [];
}

// Gravado só pelo trigger TR_secretaria_documentos_Historico. Guarda a operação, a identidade e os metadados, nunca o texto do documento.
public sealed class HistoricoDocumentoSecretaria
{
    public Guid Id { get; set; }
    public Guid DocumentoId { get; set; }
    public string? Acao { get; set; }
    public string? Motivo { get; set; }
    public string Titulo { get; set; } = string.Empty;
    public string Tipo { get; set; } = string.Empty;
    public int TamanhoConteudo { get; set; }
    public bool Excluido { get; set; }
    public Guid UsuarioResponsavelId { get; set; }
    public string IpResponsavel { get; set; } = string.Empty;
    public DateTime OcorridoEmUtc { get; set; }
}
