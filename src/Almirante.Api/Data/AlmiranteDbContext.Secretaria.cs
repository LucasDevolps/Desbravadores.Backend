using Almirante.Api.Entities;
using Almirante.Api.Services;
using Microsoft.EntityFrameworkCore;

namespace Almirante.Api.Data;

// Acervo de documentos da Secretaria (issue #228). A tabela tem trigger de histórico, então o EF não usa OUTPUT no SQL gerado.
public partial class AlmiranteDbContext
{
    public const string TabelaDocumentosSecretaria = "secretaria_documentos";
    public const string TabelaHistoricoSecretaria = "secretaria_documentos_historico";

    public DbSet<DocumentoSecretaria> DocumentosSecretaria => Set<DocumentoSecretaria>();
    public DbSet<HistoricoDocumentoSecretaria> HistoricoSecretaria => Set<HistoricoDocumentoSecretaria>();

    private static void ConfigurarSecretaria(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<DocumentoSecretaria>(entity =>
        {
            entity.ToTable(TabelaDocumentosSecretaria, table =>
            {
                table.UseSqlOutputClause(false);
                table.HasCheckConstraint("CK_secretaria_documentos_Exclusao",
                    "([Excluido] = 1 AND [MotivoExclusao] IS NOT NULL AND [ExcluidoPorUsuarioId] IS NOT NULL AND [ExcluidoEmUtc] IS NOT NULL)" +
                    " OR ([Excluido] = 0 AND [MotivoExclusao] IS NULL AND [ExcluidoPorUsuarioId] IS NULL AND [ExcluidoEmUtc] IS NULL)");
                table.HasCheckConstraint("CK_secretaria_documentos_Datas", "[AtualizadoEmUtc] >= [CriadoEmUtc]");
                table.HasCheckConstraint("CK_secretaria_documentos_Estrutura", "[EstruturaConteudo] IS NULL OR [EstruturaConteudo] IN (1, 2)");
            });
            entity.HasKey(d => d.Id);
            Varchar(entity.Property(d => d.Titulo), RegrasSecretaria.TituloMaximo).IsRequired();
            Varchar(entity.Property(d => d.Tipo), RegrasSecretaria.TipoMaximo).IsRequired();
            entity.Property(d => d.Conteudo).HasColumnType("varchar(max)").IsUnicode(false).IsRequired();
            Varchar(entity.Property(d => d.MotivoExclusao), RegrasSecretaria.JustificativaMaximo);
            Varchar(entity.Property(d => d.IdempotencyKey), RegrasSecretaria.IdempotencyKeyTamanho).IsRequired();
            Varchar(entity.Property(d => d.RequestHash), 64).IsRequired();
            entity.Property(d => d.Versao).IsRowVersion();

            entity.HasIndex(d => new { d.Excluido, d.AtualizadoEmUtc, d.Id }).HasDatabaseName("IX_secretaria_documentos_ordem_padrao");
            entity.HasIndex(d => new { d.CriadoPorUsuarioId, d.IdempotencyKey }).IsUnique().HasDatabaseName("UX_secretaria_documentos_idempotencia");

            entity.HasOne<Usuario>().WithMany().HasForeignKey(d => d.CriadoPorUsuarioId).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<Usuario>().WithMany().HasForeignKey(d => d.AtualizadoPorUsuarioId).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<Usuario>().WithMany().HasForeignKey(d => d.ExcluidoPorUsuarioId).OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<HistoricoDocumentoSecretaria>(entity =>
        {
            entity.ToTable(TabelaHistoricoSecretaria);
            entity.HasKey(h => h.Id);
            Varchar(entity.Property(h => h.Acao), 40);
            Varchar(entity.Property(h => h.Motivo), RegrasSecretaria.JustificativaMaximo);
            Varchar(entity.Property(h => h.Titulo), RegrasSecretaria.TituloMaximo).IsRequired();
            Varchar(entity.Property(h => h.Tipo), RegrasSecretaria.TipoMaximo).IsRequired();
            Varchar(entity.Property(h => h.IpResponsavel), 45).IsRequired();
            entity.HasIndex(h => new { h.DocumentoId, h.OcorridoEmUtc });
            entity.HasOne<DocumentoSecretaria>().WithMany().HasForeignKey(h => h.DocumentoId).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<Usuario>().WithMany().HasForeignKey(h => h.UsuarioResponsavelId).OnDelete(DeleteBehavior.Restrict);
        });
    }
}
