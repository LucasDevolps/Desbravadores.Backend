using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Almirante.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddTrocaEmailVerificada : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "Usuarios_trocas_email",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    UsuarioId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    EmailNovo = table.Column<string>(type: "varchar(100)", unicode: false, maxLength: 100, nullable: false),
                    EmailNovoNormalizado = table.Column<string>(type: "varchar(100)", unicode: false, maxLength: 100, nullable: false),
                    Sal = table.Column<string>(type: "varchar(32)", unicode: false, maxLength: 32, nullable: false),
                    CodigoAtualHash = table.Column<string>(type: "varchar(64)", unicode: false, maxLength: 64, nullable: false),
                    CodigoNovoHash = table.Column<string>(type: "varchar(64)", unicode: false, maxLength: 64, nullable: false),
                    Tentativas = table.Column<int>(type: "int", nullable: false),
                    Status = table.Column<int>(type: "int", nullable: false),
                    SecurityVersion = table.Column<long>(type: "bigint", nullable: false),
                    IpSolicitacao = table.Column<string>(type: "varchar(45)", unicode: false, maxLength: 45, nullable: false),
                    SolicitadaEmUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    ExpiraEmUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    EncerradaEmUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    MotivoEncerramento = table.Column<string>(type: "varchar(40)", unicode: false, maxLength: 40, nullable: true),
                    Versao = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Usuarios_trocas_email", x => x.Id);
                    table.CheckConstraint("CK_Usuarios_trocas_email_Encerramento", "([Status] = 1 AND [EncerradaEmUtc] IS NULL) OR ([Status] <> 1 AND [EncerradaEmUtc] IS NOT NULL AND [MotivoEncerramento] IS NOT NULL)");
                    table.CheckConstraint("CK_Usuarios_trocas_email_Status", "[Status] IN (1, 2, 3, 4, 5)");
                    table.CheckConstraint("CK_Usuarios_trocas_email_Tentativas", "[Tentativas] BETWEEN 0 AND 5");
                    table.ForeignKey(
                        name: "FK_Usuarios_trocas_email_Usuarios_UsuarioId",
                        column: x => x.UsuarioId,
                        principalTable: "Usuarios",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Usuarios_trocas_email_UsuarioId_SolicitadaEmUtc",
                table: "Usuarios_trocas_email",
                columns: new[] { "UsuarioId", "SolicitadaEmUtc" });

            migrationBuilder.CreateIndex(
                name: "UX_Usuarios_trocas_email_pendente",
                table: "Usuarios_trocas_email",
                column: "UsuarioId",
                unique: true,
                filter: "[Status] = 1");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "Usuarios_trocas_email");
        }
    }
}
