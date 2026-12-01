using Almirante.Api.Entities;
using Microsoft.EntityFrameworkCore;

namespace Almirante.Api.Data;

// Troca verificada do e-mail de login (issue #196).
public partial class AlmiranteDbContext
{
    public const string TabelaTrocasEmail = "Usuarios_trocas_email";

    public DbSet<TrocaEmail> TrocasEmail => Set<TrocaEmail>();

    private static void ConfigurarTrocaEmail(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<TrocaEmail>(entity =>
        {
            entity.ToTable(TabelaTrocasEmail, table =>
            {
                table.HasCheckConstraint("CK_Usuarios_trocas_email_Status", "[Status] IN (1, 2, 3, 4, 5)");
                table.HasCheckConstraint("CK_Usuarios_trocas_email_Encerramento",
                    "([Status] = 1 AND [EncerradaEmUtc] IS NULL) OR ([Status] <> 1 AND [EncerradaEmUtc] IS NOT NULL AND [MotivoEncerramento] IS NOT NULL)");
                table.HasCheckConstraint("CK_Usuarios_trocas_email_Tentativas", "[Tentativas] BETWEEN 0 AND 5");
            });
            entity.HasKey(t => t.Id);
            Varchar(entity.Property(t => t.EmailNovo), Services.UsuariosService.EmailMaximo).IsRequired();
            Varchar(entity.Property(t => t.EmailNovoNormalizado), Services.UsuariosService.EmailMaximo).IsRequired();
            Varchar(entity.Property(t => t.Sal), 32).IsRequired();
            Varchar(entity.Property(t => t.CodigoAtualHash), 64).IsRequired();
            Varchar(entity.Property(t => t.CodigoNovoHash), 64).IsRequired();
            entity.Property(t => t.Status).HasConversion<int>();
            Varchar(entity.Property(t => t.IpSolicitacao), 45).IsRequired();
            Varchar(entity.Property(t => t.MotivoEncerramento), 40);
            entity.Property(t => t.Versao).IsRowVersion();
            entity.HasIndex(t => t.UsuarioId).IsUnique().HasDatabaseName("UX_Usuarios_trocas_email_pendente").HasFilter("[Status] = 1");
            entity.HasIndex(t => new { t.UsuarioId, t.SolicitadaEmUtc });
            entity.HasOne<Usuario>().WithMany().HasForeignKey(t => t.UsuarioId).OnDelete(DeleteBehavior.Restrict);
        });
    }
}
