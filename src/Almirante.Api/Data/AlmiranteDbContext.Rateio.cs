using Almirante.Api.Entities;
using Almirante.Api.Services;
using Microsoft.EntityFrameworkCore;

namespace Almirante.Api.Data;

// Rateio por item, visitantes, adicionais exclusivos e movimentações de caixa (issues #250 a #254).
public partial class AlmiranteDbContext
{
    public const int FavorecidoMaximo = 200;
    public const int VisitanteNomeMaximo = 200;
    public const int MovimentacaoMotivoMaximo = 255;

    public const string CheckParticipante =
        "([MembroId] IS NOT NULL AND [VisitanteId] IS NULL) OR ([MembroId] IS NULL AND [VisitanteId] IS NOT NULL)";

    public const string CheckDevolucaoComVisitante =
        "([LancamentoOrigemId] IS NULL AND [DevolucaoMotivo] IS NULL AND [DevolucaoJustificativa] IS NULL)" +
        " OR ([LancamentoOrigemId] IS NOT NULL AND [TipoFluxo] = 1 AND [EventoId] IS NOT NULL AND ([MembroId] IS NOT NULL OR [VisitanteId] IS NOT NULL)" +
        " AND [DevolucaoMotivo] IS NOT NULL AND ([DevolucaoJustificativa] IS NULL OR [DataPagamento] IS NOT NULL))";

    public const string CheckDespesa =
        "([DespesaEventoId] IS NULL AND [DespesaItemId] IS NULL AND [Favorecido] IS NULL)" +
        " OR ([TipoFluxo] = 1 AND [EventoId] IS NULL AND [LancamentoOrigemId] IS NULL AND ([DespesaItemId] IS NULL OR [DespesaEventoId] IS NOT NULL))";

    public DbSet<EventoItemCusto> EventosItensCusto => Set<EventoItemCusto>();
    public DbSet<EventoParcela> EventosParcelas => Set<EventoParcela>();
    public DbSet<EventoExtra> EventosExtras => Set<EventoExtra>();
    public DbSet<Visitante> Visitantes => Set<Visitante>();
    public DbSet<MovimentacaoCaixa> MovimentacoesCaixa => Set<MovimentacaoCaixa>();
    public DbSet<MovimentacaoItem> MovimentacoesItens => Set<MovimentacaoItem>();

    private static void ConfigurarRateio(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<EventoItemCusto>(entity =>
        {
            entity.ToTable("evento_itens_custo", table =>
            {
                table.HasCheckConstraint("CK_evento_itens_custo_Valor", "[Valor] >= 0");
                table.HasCheckConstraint("CK_evento_itens_custo_Modalidade", "[Modalidade] IN (1, 2)");
            });
            entity.HasKey(i => i.Id);
            Varchar(entity.Property(i => i.Titulo), EventoRegras.ItemTituloMaximo).IsRequired();
            entity.Property(i => i.Modalidade).HasConversion<int>();
            entity.Property(i => i.Valor).HasColumnType("decimal(18,2)");
            entity.HasIndex(i => new { i.EventoId, i.Ativo });
            entity.HasOne<Evento>().WithMany().HasForeignKey(i => i.EventoId).OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<EventoParcela>(entity =>
        {
            entity.ToTable("evento_parcelas", table =>
            {
                table.HasCheckConstraint("CK_evento_parcelas_Valor", "[Valor] >= 0 AND ([ValorFixado] IS NULL OR [ValorFixado] >= 0)");
            });
            entity.HasKey(p => p.Id);
            entity.Property(p => p.ValorFixado).HasColumnType("decimal(18,2)");
            entity.Property(p => p.Valor).HasColumnType("decimal(18,2)");
            entity.HasIndex(p => new { p.ParticipanteId, p.ItemId }).IsUnique().HasDatabaseName("UX_evento_parcelas_participante_item_ativo")
                .HasFilter("[Ativo] = 1");
            entity.HasIndex(p => new { p.EventoId, p.Ativo });
            entity.HasIndex(p => p.ItemId);
            entity.HasOne<Evento>().WithMany().HasForeignKey(p => p.EventoId).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<EventoMembro>().WithMany().HasForeignKey(p => p.ParticipanteId).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<EventoItemCusto>().WithMany().HasForeignKey(p => p.ItemId).OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<EventoExtra>(entity =>
        {
            entity.ToTable("evento_extras", table => table.HasCheckConstraint("CK_evento_extras_Valor", "[Valor] > 0"));
            entity.HasKey(e => e.Id);
            Varchar(entity.Property(e => e.Titulo), EventoRegras.ItemTituloMaximo).IsRequired();
            entity.Property(e => e.Valor).HasColumnType("decimal(18,2)");
            entity.HasIndex(e => new { e.EventoId, e.Ativo });
            entity.HasIndex(e => e.ParticipanteId);
            entity.HasOne<Evento>().WithMany().HasForeignKey(e => e.EventoId).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<EventoMembro>().WithMany().HasForeignKey(e => e.ParticipanteId).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<Usuario>().WithMany().HasForeignKey(e => e.CriadoPorUsuarioId).OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<Visitante>(entity =>
        {
            entity.ToTable("visitantes", table =>
                table.HasCheckConstraint("CK_visitantes_Cpf", "[Cpf] IS NULL OR (DATALENGTH([Cpf]) = 11 AND [Cpf] COLLATE Latin1_General_BIN2 NOT LIKE '%[^0-9]%')"));
            entity.HasKey(v => v.Id);
            Varchar(entity.Property(v => v.Nome), VisitanteNomeMaximo).IsRequired();
            Varchar(entity.Property(v => v.Cpf), 11);
            Varchar(entity.Property(v => v.Telefone), 20);
            Varchar(entity.Property(v => v.Email), 100);
            entity.HasIndex(v => v.Cpf).IsUnique().HasDatabaseName("UX_visitantes_Cpf").HasFilter("[Cpf] IS NOT NULL");
            entity.HasIndex(v => v.Nome);
            entity.HasOne<Usuario>().WithMany().HasForeignKey(v => v.CriadoPorUsuarioId).OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<MovimentacaoCaixa>(entity =>
        {
            entity.ToTable("movimentacoes_caixa", table =>
            {
                table.HasCheckConstraint("CK_movimentacoes_caixa_Valor", "[Valor] > 0");
                table.HasCheckConstraint("CK_movimentacoes_caixa_TipoFluxo", "[TipoFluxo] IN (0, 1)");
                table.HasCheckConstraint("CK_movimentacoes_caixa_Origem", "[Origem] IN (1, 2, 3, 4)");
                table.HasCheckConstraint("CK_movimentacoes_caixa_Desativacao",
                    "([Ativo] = 1 AND [DesativacaoMotivo] IS NULL AND [DesativadoPorUsuarioId] IS NULL AND [DesativadoEmUtc] IS NULL)" +
                    " OR ([Ativo] = 0 AND [DesativacaoMotivo] IS NOT NULL AND [DesativadoPorUsuarioId] IS NOT NULL AND [DesativadoEmUtc] IS NOT NULL)");
            });
            entity.HasKey(m => m.Id);
            entity.Property(m => m.TipoFluxo).HasConversion<int>();
            entity.Property(m => m.Origem).HasConversion<int>();
            entity.Property(m => m.Data).HasColumnType("date");
            entity.Property(m => m.Valor).HasColumnType("decimal(18,2)");
            Varchar(entity.Property(m => m.IdempotencyKey), 100);
            Varchar(entity.Property(m => m.RequestHash), 64);
            Varchar(entity.Property(m => m.DesativacaoMotivo), MovimentacaoMotivoMaximo);
            entity.HasIndex(m => m.IdempotencyKey).IsUnique().HasDatabaseName("UX_movimentacoes_caixa_IdempotencyKey")
                .HasFilter("[IdempotencyKey] IS NOT NULL");
            entity.HasIndex(m => m.Data).IncludeProperties(m => new { m.TipoFluxo, m.Valor, m.Ativo, m.LancamentoId });
            entity.HasIndex(m => m.LancamentoId);
            entity.HasOne(m => m.Lancamento).WithMany(l => l.Movimentacoes).HasForeignKey(m => m.LancamentoId).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<Usuario>().WithMany().HasForeignKey(m => m.RegistradoPorUsuarioId).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<Usuario>().WithMany().HasForeignKey(m => m.DesativadoPorUsuarioId).OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<MovimentacaoItem>(entity =>
        {
            entity.ToTable("movimentacao_itens", table =>
            {
                table.HasCheckConstraint("CK_movimentacao_itens_Valor", "[Valor] > 0");
                table.HasCheckConstraint("CK_movimentacao_itens_Alvo", "([ParcelaId] IS NULL OR [ExtraId] IS NULL)");
            });
            entity.HasKey(i => i.Id);
            entity.Property(i => i.Valor).HasColumnType("decimal(18,2)");
            entity.HasIndex(i => i.MovimentacaoId);
            entity.HasIndex(i => i.ParcelaId);
            entity.HasIndex(i => i.ExtraId);
            entity.HasOne<MovimentacaoCaixa>().WithMany(m => m.Itens).HasForeignKey(i => i.MovimentacaoId).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<EventoParcela>().WithMany().HasForeignKey(i => i.ParcelaId).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<EventoExtra>().WithMany().HasForeignKey(i => i.ExtraId).OnDelete(DeleteBehavior.Restrict);
        });
    }
}
