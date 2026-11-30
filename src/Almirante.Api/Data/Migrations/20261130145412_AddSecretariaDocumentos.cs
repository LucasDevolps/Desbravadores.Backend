using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

#pragma warning disable CA1814 // Prefer jagged arrays over multidimensional

namespace Almirante.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddSecretariaDocumentos : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "secretaria_documentos",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Titulo = table.Column<string>(type: "varchar(200)", unicode: false, maxLength: 200, nullable: false),
                    Tipo = table.Column<string>(type: "varchar(100)", unicode: false, maxLength: 100, nullable: false),
                    Conteudo = table.Column<string>(type: "varchar(max)", unicode: false, nullable: false),
                    CriadoPorUsuarioId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CriadoEmUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    AtualizadoPorUsuarioId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    AtualizadoEmUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    Excluido = table.Column<bool>(type: "bit", nullable: false),
                    MotivoExclusao = table.Column<string>(type: "varchar(255)", unicode: false, maxLength: 255, nullable: true),
                    ExcluidoPorUsuarioId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    ExcluidoEmUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    IdempotencyKey = table.Column<string>(type: "varchar(36)", unicode: false, maxLength: 36, nullable: false),
                    RequestHash = table.Column<string>(type: "varchar(64)", unicode: false, maxLength: 64, nullable: false),
                    Versao = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_secretaria_documentos", x => x.Id);
                    table.CheckConstraint("CK_secretaria_documentos_Datas", "[AtualizadoEmUtc] >= [CriadoEmUtc]");
                    table.CheckConstraint("CK_secretaria_documentos_Exclusao", "([Excluido] = 1 AND [MotivoExclusao] IS NOT NULL AND [ExcluidoPorUsuarioId] IS NOT NULL AND [ExcluidoEmUtc] IS NOT NULL) OR ([Excluido] = 0 AND [MotivoExclusao] IS NULL AND [ExcluidoPorUsuarioId] IS NULL AND [ExcluidoEmUtc] IS NULL)");
                    table.ForeignKey(
                        name: "FK_secretaria_documentos_Usuarios_AtualizadoPorUsuarioId",
                        column: x => x.AtualizadoPorUsuarioId,
                        principalTable: "Usuarios",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_secretaria_documentos_Usuarios_CriadoPorUsuarioId",
                        column: x => x.CriadoPorUsuarioId,
                        principalTable: "Usuarios",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_secretaria_documentos_Usuarios_ExcluidoPorUsuarioId",
                        column: x => x.ExcluidoPorUsuarioId,
                        principalTable: "Usuarios",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "secretaria_documentos_historico",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    DocumentoId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Acao = table.Column<string>(type: "varchar(40)", unicode: false, maxLength: 40, nullable: true),
                    Motivo = table.Column<string>(type: "varchar(255)", unicode: false, maxLength: 255, nullable: true),
                    Titulo = table.Column<string>(type: "varchar(200)", unicode: false, maxLength: 200, nullable: false),
                    Tipo = table.Column<string>(type: "varchar(100)", unicode: false, maxLength: 100, nullable: false),
                    TamanhoConteudo = table.Column<int>(type: "int", nullable: false),
                    Excluido = table.Column<bool>(type: "bit", nullable: false),
                    UsuarioResponsavelId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    IpResponsavel = table.Column<string>(type: "varchar(45)", unicode: false, maxLength: 45, nullable: false),
                    OcorridoEmUtc = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_secretaria_documentos_historico", x => x.Id);
                    table.ForeignKey(
                        name: "FK_secretaria_documentos_historico_Usuarios_UsuarioResponsavelId",
                        column: x => x.UsuarioResponsavelId,
                        principalTable: "Usuarios",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_secretaria_documentos_historico_secretaria_documentos_DocumentoId",
                        column: x => x.DocumentoId,
                        principalTable: "secretaria_documentos",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.InsertData(
                table: "Permissoes",
                columns: new[] { "Id", "Ativo", "Chave", "Descricao", "Escrita", "ExigeRegraAlvo", "Modulo", "ReservadaSistema" },
                values: new object[,]
                {
                    { new Guid("18200000-0000-4000-8000-000000000032"), true, "secretaria.consultar", "Abrir a tela da Secretaria (não dá acesso ao conteúdo dos documentos).", false, false, "Secretaria", false },
                    { new Guid("18200000-0000-4000-8000-000000000033"), true, "secretaria.documentos.consultar", "Consultar o acervo de documentos da Secretaria e o conteúdo de cada um.", false, false, "Secretaria", false },
                    { new Guid("18200000-0000-4000-8000-000000000034"), true, "secretaria.documentos.criar", "Criar documentos no acervo da Secretaria.", true, false, "Secretaria", false },
                    { new Guid("18200000-0000-4000-8000-000000000035"), true, "secretaria.documentos.editar", "Alterar documentos do acervo da Secretaria.", true, false, "Secretaria", false },
                    { new Guid("18200000-0000-4000-8000-000000000036"), true, "secretaria.documentos.excluir", "Excluir (logicamente) documentos do acervo da Secretaria.", true, false, "Secretaria", false }
                });

            migrationBuilder.CreateIndex(
                name: "IX_secretaria_documentos_AtualizadoPorUsuarioId",
                table: "secretaria_documentos",
                column: "AtualizadoPorUsuarioId");

            migrationBuilder.CreateIndex(
                name: "IX_secretaria_documentos_ExcluidoPorUsuarioId",
                table: "secretaria_documentos",
                column: "ExcluidoPorUsuarioId");

            migrationBuilder.CreateIndex(
                name: "IX_secretaria_documentos_ordem_padrao",
                table: "secretaria_documentos",
                columns: new[] { "Excluido", "AtualizadoEmUtc", "Id" });

            migrationBuilder.CreateIndex(
                name: "UX_secretaria_documentos_idempotencia",
                table: "secretaria_documentos",
                columns: new[] { "CriadoPorUsuarioId", "IdempotencyKey" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_secretaria_documentos_historico_DocumentoId_OcorridoEmUtc",
                table: "secretaria_documentos_historico",
                columns: new[] { "DocumentoId", "OcorridoEmUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_secretaria_documentos_historico_UsuarioResponsavelId",
                table: "secretaria_documentos_historico",
                column: "UsuarioResponsavelId");

            migrationBuilder.Sql(TriggerHistorico);
            migrationBuilder.Sql(SqlConcessoes);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql($"DROP TRIGGER IF EXISTS [dbo].[{NomeTrigger}];");
            migrationBuilder.Sql("""
                DELETE cp FROM [dbo].[CargoPermissoes] cp
                INNER JOIN [dbo].[Permissoes] p ON p.[Id] = cp.[PermissaoId]
                WHERE p.[Chave] COLLATE Latin1_General_BIN2 LIKE 'secretaria.%';
                """);

            migrationBuilder.DropTable(
                name: "secretaria_documentos_historico");

            migrationBuilder.DropTable(
                name: "secretaria_documentos");

            migrationBuilder.DeleteData(
                table: "Permissoes",
                keyColumn: "Id",
                keyValue: new Guid("18200000-0000-4000-8000-000000000032"));

            migrationBuilder.DeleteData(
                table: "Permissoes",
                keyColumn: "Id",
                keyValue: new Guid("18200000-0000-4000-8000-000000000033"));

            migrationBuilder.DeleteData(
                table: "Permissoes",
                keyColumn: "Id",
                keyValue: new Guid("18200000-0000-4000-8000-000000000034"));

            migrationBuilder.DeleteData(
                table: "Permissoes",
                keyColumn: "Id",
                keyValue: new Guid("18200000-0000-4000-8000-000000000035"));

            migrationBuilder.DeleteData(
                table: "Permissoes",
                keyColumn: "Id",
                keyValue: new Guid("18200000-0000-4000-8000-000000000036"));
        }

        internal const string NomeTrigger = "TR_secretaria_documentos_Historico";

        // Issue #228: concessões iniciais da Secretaria (role, chave), congeladas aqui para o banco existente. MatrizInicialAutorizacao tem a mesma
        // lista, que o DbSeeder usa no banco novo (onde os cargos ainda não existem neste ponto). Concessões já presentes não são duplicadas.
        internal static readonly (string Role, string Permissao)[] Concessoes =
        [
            .. new[] { "ADM", "DIR", "DIRA", "SEC" }.SelectMany(role => new[]
            {
                (role, "secretaria.consultar"), (role, "secretaria.documentos.consultar"), (role, "secretaria.documentos.criar"),
                (role, "secretaria.documentos.editar"), (role, "secretaria.documentos.excluir"),
            }),
        ];

        internal static string SqlConcessoes => $"""
            INSERT INTO [dbo].[CargoPermissoes] ([Id], [CargoId], [PermissaoId], [Ativo], [ConcedidaEmUtc])
            SELECT NEWID(), c.[Id], p.[Id], 1, SYSUTCDATETIME()
            FROM (VALUES
                {string.Join(",\n    ", Concessoes.Select(x => $"('{x.Role}', '{x.Permissao}')"))}
            ) AS v([Role], [Chave])
            INNER JOIN [dbo].[Cargos] c ON c.[Role] COLLATE Latin1_General_BIN2 = v.[Role] COLLATE Latin1_General_BIN2
            INNER JOIN [dbo].[Permissoes] p ON p.[Chave] COLLATE Latin1_General_BIN2 = v.[Chave] COLLATE Latin1_General_BIN2
            WHERE NOT EXISTS (SELECT 1 FROM [dbo].[CargoPermissoes] x WHERE x.[CargoId] = c.[Id] AND x.[PermissaoId] = p.[Id]);
            """;

        // Grava em secretaria_documentos_historico cada criação, alteração e exclusão lógica: responsável, IP, operação e justificativa do
        // SESSION_CONTEXT, título, tipo, tamanho do conteúdo e se ficou excluído. O texto do documento nunca é copiado. Sem contexto, a escrita é
        // recusada. O histórico é tabela de auditoria (runtime só com SELECT); o trigger grava por encadeamento de propriedade.
        internal const string TriggerHistorico = $"""
            CREATE TRIGGER [dbo].[{NomeTrigger}] ON [dbo].[secretaria_documentos] AFTER INSERT, UPDATE AS
            BEGIN
              SET NOCOUNT ON;
              IF NOT EXISTS (SELECT 1 FROM inserted) RETURN;
              DECLARE @Usuario uniqueidentifier = TRY_CAST(SESSION_CONTEXT(N'UsuarioResponsavelId') AS uniqueidentifier);
              DECLARE @Ip varchar(45) = TRY_CAST(SESSION_CONTEXT(N'IpResponsavelExclusao') AS varchar(45));
              DECLARE @Motivo varchar(255) = NULLIF(TRY_CAST(SESSION_CONTEXT(N'MotivoExclusao') AS varchar(255)), '');
              DECLARE @Acao varchar(40) = TRY_CAST(SESSION_CONTEXT(N'AcaoAuditoria') AS varchar(40));
              IF @Usuario IS NULL OR @Ip IS NULL THROW 50228, 'Contexto de auditoria obrigatório.', 1;
              INSERT INTO [dbo].[secretaria_documentos_historico]
                ([Id],[DocumentoId],[Acao],[Motivo],[Titulo],[Tipo],[TamanhoConteudo],[Excluido],[UsuarioResponsavelId],[IpResponsavel],[OcorridoEmUtc])
              SELECT NEWID(), i.[Id], @Acao, @Motivo, i.[Titulo], i.[Tipo], CAST(DATALENGTH(i.[Conteudo]) AS int), i.[Excluido], @Usuario, @Ip,
                     SYSUTCDATETIME()
              FROM inserted i;
            END
            """;
    }
}
