using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Almirante.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddSaldoAberturaCaixa : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "tesouraria_saldo_abertura",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Unico = table.Column<bool>(type: "bit", nullable: false),
                    Valor = table.Column<decimal>(type: "decimal(18,2)", nullable: false),
                    DataReferencia = table.Column<DateOnly>(type: "date", nullable: false),
                    RegistradoPorUsuarioId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    RegistradoEmUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    AtualizadoPorUsuarioId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    AtualizadoEmUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    Versao = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_tesouraria_saldo_abertura", x => x.Id);
                    table.CheckConstraint("CK_tesouraria_saldo_abertura_Unico", "[Unico] = 1");
                    table.ForeignKey(
                        name: "FK_tesouraria_saldo_abertura_Usuarios_AtualizadoPorUsuarioId",
                        column: x => x.AtualizadoPorUsuarioId,
                        principalTable: "Usuarios",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_tesouraria_saldo_abertura_Usuarios_RegistradoPorUsuarioId",
                        column: x => x.RegistradoPorUsuarioId,
                        principalTable: "Usuarios",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "tesouraria_saldo_abertura_historico",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    SaldoAberturaId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Acao = table.Column<string>(type: "varchar(40)", unicode: false, maxLength: 40, nullable: true),
                    Motivo = table.Column<string>(type: "varchar(255)", unicode: false, maxLength: 255, nullable: true),
                    ValorAnterior = table.Column<decimal>(type: "decimal(18,2)", nullable: true),
                    Valor = table.Column<decimal>(type: "decimal(18,2)", nullable: false),
                    DataReferenciaAnterior = table.Column<DateOnly>(type: "date", nullable: true),
                    DataReferencia = table.Column<DateOnly>(type: "date", nullable: false),
                    UsuarioResponsavelId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    IpResponsavel = table.Column<string>(type: "varchar(45)", unicode: false, maxLength: 45, nullable: false),
                    OcorridoEmUtc = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_tesouraria_saldo_abertura_historico", x => x.Id);
                    table.ForeignKey(
                        name: "FK_tesouraria_saldo_abertura_historico_Usuarios_UsuarioResponsavelId",
                        column: x => x.UsuarioResponsavelId,
                        principalTable: "Usuarios",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_tesouraria_saldo_abertura_historico_tesouraria_saldo_abertura_SaldoAberturaId",
                        column: x => x.SaldoAberturaId,
                        principalTable: "tesouraria_saldo_abertura",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_tesouraria_saldo_abertura_AtualizadoPorUsuarioId",
                table: "tesouraria_saldo_abertura",
                column: "AtualizadoPorUsuarioId");

            migrationBuilder.CreateIndex(
                name: "IX_tesouraria_saldo_abertura_RegistradoPorUsuarioId",
                table: "tesouraria_saldo_abertura",
                column: "RegistradoPorUsuarioId");

            migrationBuilder.CreateIndex(
                name: "UX_tesouraria_saldo_abertura_unico",
                table: "tesouraria_saldo_abertura",
                column: "Unico",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_tesouraria_saldo_abertura_historico_OcorridoEmUtc",
                table: "tesouraria_saldo_abertura_historico",
                column: "OcorridoEmUtc");

            migrationBuilder.CreateIndex(
                name: "IX_tesouraria_saldo_abertura_historico_SaldoAberturaId",
                table: "tesouraria_saldo_abertura_historico",
                column: "SaldoAberturaId");

            migrationBuilder.CreateIndex(
                name: "IX_tesouraria_saldo_abertura_historico_UsuarioResponsavelId",
                table: "tesouraria_saldo_abertura_historico",
                column: "UsuarioResponsavelId");

            migrationBuilder.Sql(TriggerHistorico);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql($"DROP TRIGGER IF EXISTS [dbo].[{NomeTrigger}];");

            migrationBuilder.DropTable(
                name: "tesouraria_saldo_abertura_historico");

            migrationBuilder.DropTable(
                name: "tesouraria_saldo_abertura");
        }

        internal const string NomeTrigger = "TR_tesouraria_saldo_abertura_Historico";

        // Issue #239: grava em tesouraria_saldo_abertura_historico o registro e cada correção do saldo de abertura, com o valor e a data
        // anteriores e o responsável, o IP, a ação e a justificativa do SESSION_CONTEXT. Sem contexto, a escrita é recusada. O histórico é
        // tabela de auditoria (runtime só com SELECT); o trigger grava por encadeamento de propriedade. O saldo não é excluído.
        internal const string TriggerHistorico = $"""
            CREATE TRIGGER [dbo].[{NomeTrigger}] ON [dbo].[tesouraria_saldo_abertura] AFTER INSERT, UPDATE, DELETE AS
            BEGIN
              SET NOCOUNT ON;
              IF NOT EXISTS (SELECT 1 FROM inserted)
              BEGIN
                IF EXISTS (SELECT 1 FROM deleted) THROW 50239, 'O saldo de abertura não é excluído: corrija-o.', 1;
                RETURN;
              END
              DECLARE @Usuario uniqueidentifier = TRY_CAST(SESSION_CONTEXT(N'UsuarioResponsavelId') AS uniqueidentifier);
              DECLARE @Ip varchar(45) = TRY_CAST(SESSION_CONTEXT(N'IpResponsavelExclusao') AS varchar(45));
              DECLARE @Motivo varchar(255) = NULLIF(TRY_CAST(SESSION_CONTEXT(N'MotivoExclusao') AS varchar(255)), '');
              DECLARE @Acao varchar(40) = TRY_CAST(SESSION_CONTEXT(N'AcaoAuditoria') AS varchar(40));
              IF @Usuario IS NULL OR @Ip IS NULL THROW 50239, 'Contexto de auditoria obrigatório.', 1;
              INSERT INTO [dbo].[tesouraria_saldo_abertura_historico]
                ([Id],[SaldoAberturaId],[Acao],[Motivo],[ValorAnterior],[Valor],[DataReferenciaAnterior],[DataReferencia],[UsuarioResponsavelId],[IpResponsavel],[OcorridoEmUtc])
              SELECT NEWID(), i.[Id], @Acao, @Motivo, d.[Valor], i.[Valor], d.[DataReferencia], i.[DataReferencia], @Usuario, @Ip, SYSUTCDATETIME()
              FROM inserted i LEFT JOIN deleted d ON d.[Id] = i.[Id];
            END
            """;
    }
}
