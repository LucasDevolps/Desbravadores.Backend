using Almirante.Api.Entities;
using Microsoft.EntityFrameworkCore;

namespace Almirante.Api.Data;

// Saldo de abertura do caixa (issue #239). A tabela tem trigger de histórico, então o EF não usa OUTPUT no SQL gerado.
public partial class AlmiranteDbContext
{
    public const string TabelaSaldoAbertura = "tesouraria_saldo_abertura";
    public const string TabelaHistoricoSaldoAbertura = "tesouraria_saldo_abertura_historico";

    public DbSet<SaldoAberturaCaixa> SaldosAberturaCaixa => Set<SaldoAberturaCaixa>();
    public DbSet<HistoricoSaldoAbertura> HistoricoSaldoAbertura => Set<HistoricoSaldoAbertura>();

    private static void ConfigurarTesouraria(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<SaldoAberturaCaixa>(entity =>
        {
            entity.ToTable(TabelaSaldoAbertura, table =>
            {
                table.UseSqlOutputClause(false);
                table.HasCheckConstraint("CK_tesouraria_saldo_abertura_Unico", "[Unico] = 1");
            });
            entity.HasKey(s => s.Id);
            entity.Property(s => s.Valor).HasColumnType("decimal(18,2)");
            entity.Property(s => s.DataReferencia).HasColumnType("date");
            entity.Property(s => s.Versao).IsRowVersion();
            entity.HasIndex(s => s.Unico).IsUnique().HasDatabaseName("UX_tesouraria_saldo_abertura_unico");
            entity.HasOne<Usuario>().WithMany().HasForeignKey(s => s.RegistradoPorUsuarioId).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<Usuario>().WithMany().HasForeignKey(s => s.AtualizadoPorUsuarioId).OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<HistoricoSaldoAbertura>(entity =>
        {
            entity.ToTable(TabelaHistoricoSaldoAbertura);
            entity.HasKey(h => h.Id);
            Varchar(entity.Property(h => h.Acao), 40);
            Varchar(entity.Property(h => h.Motivo), 255);
            entity.Property(h => h.ValorAnterior).HasColumnType("decimal(18,2)");
            entity.Property(h => h.Valor).HasColumnType("decimal(18,2)");
            entity.Property(h => h.DataReferenciaAnterior).HasColumnType("date");
            entity.Property(h => h.DataReferencia).HasColumnType("date");
            Varchar(entity.Property(h => h.IpResponsavel), 45).IsRequired();
            entity.HasIndex(h => h.OcorridoEmUtc);
            entity.HasOne<SaldoAberturaCaixa>().WithMany().HasForeignKey(h => h.SaldoAberturaId).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<Usuario>().WithMany().HasForeignKey(h => h.UsuarioResponsavelId).OnDelete(DeleteBehavior.Restrict);
        });
    }
}
