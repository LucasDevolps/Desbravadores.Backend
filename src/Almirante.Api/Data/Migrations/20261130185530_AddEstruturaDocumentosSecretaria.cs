using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Almirante.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddEstruturaDocumentosSecretaria : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "EstruturaConteudo",
                table: "secretaria_documentos",
                type: "int",
                nullable: true);

            migrationBuilder.AddCheckConstraint(
                name: "CK_secretaria_documentos_Estrutura",
                table: "secretaria_documentos",
                sql: "[EstruturaConteudo] IS NULL OR [EstruturaConteudo] IN (1, 2)");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_secretaria_documentos_Estrutura",
                table: "secretaria_documentos");

            migrationBuilder.DropColumn(
                name: "EstruturaConteudo",
                table: "secretaria_documentos");
        }
    }
}
