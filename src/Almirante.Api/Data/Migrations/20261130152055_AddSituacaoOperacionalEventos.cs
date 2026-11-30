using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Almirante.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddSituacaoOperacionalEventos : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "SituacaoOperacional",
                table: "eventos",
                type: "int",
                nullable: false,
                defaultValue: 1);

            migrationBuilder.AddColumn<DateTime>(
                name: "SituacaoRegistradaEmUtc",
                table: "eventos",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "SituacaoRegistradaPorUsuarioId",
                table: "eventos",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "eventos_situacao_historico",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    EventoId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    EventoGrupoId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    SituacaoAnterior = table.Column<int>(type: "int", nullable: false),
                    SituacaoNova = table.Column<int>(type: "int", nullable: false),
                    Motivo = table.Column<string>(type: "varchar(255)", unicode: false, maxLength: 255, nullable: true),
                    UsuarioResponsavelId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    IpResponsavel = table.Column<string>(type: "varchar(45)", unicode: false, maxLength: 45, nullable: false),
                    OcorridoEmUtc = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_eventos_situacao_historico", x => x.Id);
                    table.ForeignKey(
                        name: "FK_eventos_situacao_historico_Usuarios_UsuarioResponsavelId",
                        column: x => x.UsuarioResponsavelId,
                        principalTable: "Usuarios",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_eventos_situacao_historico_eventos_EventoId",
                        column: x => x.EventoId,
                        principalTable: "eventos",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_eventos_SituacaoRegistradaPorUsuarioId",
                table: "eventos",
                column: "SituacaoRegistradaPorUsuarioId");

            migrationBuilder.AddCheckConstraint(
                name: "CK_eventos_SituacaoOperacional",
                table: "eventos",
                sql: "[SituacaoOperacional] IN (1, 2, 3)");

            migrationBuilder.CreateIndex(
                name: "IX_eventos_situacao_historico_EventoGrupoId_OcorridoEmUtc",
                table: "eventos_situacao_historico",
                columns: new[] { "EventoGrupoId", "OcorridoEmUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_eventos_situacao_historico_EventoId",
                table: "eventos_situacao_historico",
                column: "EventoId");

            migrationBuilder.CreateIndex(
                name: "IX_eventos_situacao_historico_UsuarioResponsavelId",
                table: "eventos_situacao_historico",
                column: "UsuarioResponsavelId");

            migrationBuilder.AddForeignKey(
                name: "FK_eventos_Usuarios_SituacaoRegistradaPorUsuarioId",
                table: "eventos",
                column: "SituacaoRegistradaPorUsuarioId",
                principalTable: "Usuarios",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.Sql(TriggerHistorico);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql($"DROP TRIGGER IF EXISTS [dbo].[{NomeTrigger}];");

            migrationBuilder.DropForeignKey(
                name: "FK_eventos_Usuarios_SituacaoRegistradaPorUsuarioId",
                table: "eventos");

            migrationBuilder.DropTable(
                name: "eventos_situacao_historico");

            migrationBuilder.DropIndex(
                name: "IX_eventos_SituacaoRegistradaPorUsuarioId",
                table: "eventos");

            migrationBuilder.DropCheckConstraint(
                name: "CK_eventos_SituacaoOperacional",
                table: "eventos");

            migrationBuilder.DropColumn(
                name: "SituacaoOperacional",
                table: "eventos");

            migrationBuilder.DropColumn(
                name: "SituacaoRegistradaEmUtc",
                table: "eventos");

            migrationBuilder.DropColumn(
                name: "SituacaoRegistradaPorUsuarioId",
                table: "eventos");
        }

        internal const string NomeTrigger = "TR_eventos_SituacaoHistorico";

        // Issue #238: grava em eventos_situacao_historico cada mudança da situação operacional de um cadastro (situação anterior e nova), com
        // responsável, IP e motivo do SESSION_CONTEXT. Atualizações que não mudam a situação (PUT do evento, exclusão) não passam por aqui.
        // Mudar a situação sem contexto de auditoria é recusado. O histórico é tabela de auditoria (runtime só com SELECT).
        internal const string TriggerHistorico = $"""
            CREATE TRIGGER [dbo].[{NomeTrigger}] ON [dbo].[eventos] AFTER UPDATE AS
            BEGIN
              SET NOCOUNT ON;
              IF NOT EXISTS (SELECT 1 FROM inserted i JOIN deleted d ON d.[Id] = i.[Id] WHERE i.[SituacaoOperacional] <> d.[SituacaoOperacional]) RETURN;
              DECLARE @Usuario uniqueidentifier = TRY_CAST(SESSION_CONTEXT(N'UsuarioResponsavelId') AS uniqueidentifier);
              DECLARE @Ip varchar(45) = TRY_CAST(SESSION_CONTEXT(N'IpResponsavelExclusao') AS varchar(45));
              DECLARE @Motivo varchar(255) = NULLIF(TRY_CAST(SESSION_CONTEXT(N'MotivoExclusao') AS varchar(255)), '');
              IF @Usuario IS NULL OR @Ip IS NULL THROW 50238, 'Contexto de auditoria obrigatório para mudar a situação do passeio.', 1;
              INSERT INTO [dbo].[eventos_situacao_historico]
                ([Id],[EventoId],[EventoGrupoId],[SituacaoAnterior],[SituacaoNova],[Motivo],[UsuarioResponsavelId],[IpResponsavel],[OcorridoEmUtc])
              SELECT NEWID(), i.[Id], i.[EventoGrupoId], d.[SituacaoOperacional], i.[SituacaoOperacional], @Motivo, @Usuario, @Ip, SYSUTCDATETIME()
              FROM inserted i JOIN deleted d ON d.[Id] = i.[Id]
              WHERE i.[SituacaoOperacional] <> d.[SituacaoOperacional];
            END
            """;
    }
}
