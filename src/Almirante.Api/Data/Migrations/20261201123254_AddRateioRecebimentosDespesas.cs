using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Almirante.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddRateioRecebimentosDespesas : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_Lancamentos_Devolucao",
                table: "Lancamentos");

            migrationBuilder.DropIndex(
                name: "UX_evento_membros_grupo_membro_ativo",
                table: "evento_membros");

            migrationBuilder.AddColumn<Guid>(
                name: "DespesaEventoId",
                table: "Lancamentos",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "DespesaItemId",
                table: "Lancamentos",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Favorecido",
                table: "Lancamentos",
                type: "varchar(200)",
                unicode: false,
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "VisitanteId",
                table: "Lancamentos",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "ModalidadeCobranca",
                table: "eventos",
                type: "int",
                nullable: false,
                defaultValue: 1);

            migrationBuilder.AlterColumn<Guid>(
                name: "MembroId",
                table: "evento_membros",
                type: "uniqueidentifier",
                nullable: true,
                oldClrType: typeof(Guid),
                oldType: "uniqueidentifier");

            migrationBuilder.AddColumn<Guid>(
                name: "VisitanteId",
                table: "evento_membros",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "evento_extras",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    EventoId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ParticipanteId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Titulo = table.Column<string>(type: "varchar(100)", unicode: false, maxLength: 100, nullable: false),
                    Valor = table.Column<decimal>(type: "decimal(18,2)", nullable: false),
                    Ativo = table.Column<bool>(type: "bit", nullable: false),
                    CriadoPorUsuarioId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CriadoEmUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    DesativadoEmUtc = table.Column<DateTime>(type: "datetime2", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_evento_extras", x => x.Id);
                    table.CheckConstraint("CK_evento_extras_Valor", "[Valor] > 0");
                    table.ForeignKey(
                        name: "FK_evento_extras_Usuarios_CriadoPorUsuarioId",
                        column: x => x.CriadoPorUsuarioId,
                        principalTable: "Usuarios",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_evento_extras_evento_membros_ParticipanteId",
                        column: x => x.ParticipanteId,
                        principalTable: "evento_membros",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_evento_extras_eventos_EventoId",
                        column: x => x.EventoId,
                        principalTable: "eventos",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "evento_itens_custo",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    EventoId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Ordem = table.Column<int>(type: "int", nullable: false),
                    Titulo = table.Column<string>(type: "varchar(100)", unicode: false, maxLength: 100, nullable: false),
                    Modalidade = table.Column<int>(type: "int", nullable: false),
                    Valor = table.Column<decimal>(type: "decimal(18,2)", nullable: false),
                    Ativo = table.Column<bool>(type: "bit", nullable: false),
                    CriadoEmUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    DesativadoEmUtc = table.Column<DateTime>(type: "datetime2", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_evento_itens_custo", x => x.Id);
                    table.CheckConstraint("CK_evento_itens_custo_Modalidade", "[Modalidade] IN (1, 2)");
                    table.CheckConstraint("CK_evento_itens_custo_Valor", "[Valor] >= 0");
                    table.ForeignKey(
                        name: "FK_evento_itens_custo_eventos_EventoId",
                        column: x => x.EventoId,
                        principalTable: "eventos",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "movimentacoes_caixa",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    LancamentoId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    TipoFluxo = table.Column<int>(type: "int", nullable: false),
                    Data = table.Column<DateOnly>(type: "date", nullable: false),
                    Valor = table.Column<decimal>(type: "decimal(18,2)", nullable: false),
                    Origem = table.Column<int>(type: "int", nullable: false),
                    IdempotencyKey = table.Column<string>(type: "varchar(100)", unicode: false, maxLength: 100, nullable: true),
                    RequestHash = table.Column<string>(type: "varchar(64)", unicode: false, maxLength: 64, nullable: true),
                    RegistradoPorUsuarioId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    RegistradoEmUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    Ativo = table.Column<bool>(type: "bit", nullable: false),
                    DesativacaoMotivo = table.Column<string>(type: "varchar(255)", unicode: false, maxLength: 255, nullable: true),
                    DesativadoPorUsuarioId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    DesativadoEmUtc = table.Column<DateTime>(type: "datetime2", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_movimentacoes_caixa", x => x.Id);
                    table.CheckConstraint("CK_movimentacoes_caixa_Desativacao", "([Ativo] = 1 AND [DesativacaoMotivo] IS NULL AND [DesativadoPorUsuarioId] IS NULL AND [DesativadoEmUtc] IS NULL) OR ([Ativo] = 0 AND [DesativacaoMotivo] IS NOT NULL AND [DesativadoPorUsuarioId] IS NOT NULL AND [DesativadoEmUtc] IS NOT NULL)");
                    table.CheckConstraint("CK_movimentacoes_caixa_Origem", "[Origem] IN (1, 2, 3, 4)");
                    table.CheckConstraint("CK_movimentacoes_caixa_TipoFluxo", "[TipoFluxo] IN (0, 1)");
                    table.CheckConstraint("CK_movimentacoes_caixa_Valor", "[Valor] > 0");
                    table.ForeignKey(
                        name: "FK_movimentacoes_caixa_Lancamentos_LancamentoId",
                        column: x => x.LancamentoId,
                        principalTable: "Lancamentos",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_movimentacoes_caixa_Usuarios_DesativadoPorUsuarioId",
                        column: x => x.DesativadoPorUsuarioId,
                        principalTable: "Usuarios",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_movimentacoes_caixa_Usuarios_RegistradoPorUsuarioId",
                        column: x => x.RegistradoPorUsuarioId,
                        principalTable: "Usuarios",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "visitantes",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Nome = table.Column<string>(type: "varchar(200)", unicode: false, maxLength: 200, nullable: false),
                    Cpf = table.Column<string>(type: "varchar(11)", unicode: false, maxLength: 11, nullable: true),
                    Telefone = table.Column<string>(type: "varchar(20)", unicode: false, maxLength: 20, nullable: true),
                    Email = table.Column<string>(type: "varchar(100)", unicode: false, maxLength: 100, nullable: true),
                    CriadoPorUsuarioId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CriadoEmUtc = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_visitantes", x => x.Id);
                    table.CheckConstraint("CK_visitantes_Cpf", "[Cpf] IS NULL OR (DATALENGTH([Cpf]) = 11 AND [Cpf] COLLATE Latin1_General_BIN2 NOT LIKE '%[^0-9]%')");
                    table.ForeignKey(
                        name: "FK_visitantes_Usuarios_CriadoPorUsuarioId",
                        column: x => x.CriadoPorUsuarioId,
                        principalTable: "Usuarios",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "evento_parcelas",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    EventoId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ParticipanteId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ItemId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Elegivel = table.Column<bool>(type: "bit", nullable: false),
                    ValorFixado = table.Column<decimal>(type: "decimal(18,2)", nullable: true),
                    Valor = table.Column<decimal>(type: "decimal(18,2)", nullable: false),
                    Ativo = table.Column<bool>(type: "bit", nullable: false),
                    AtualizadoEmUtc = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_evento_parcelas", x => x.Id);
                    table.CheckConstraint("CK_evento_parcelas_Valor", "[Valor] >= 0 AND ([ValorFixado] IS NULL OR [ValorFixado] >= 0)");
                    table.ForeignKey(
                        name: "FK_evento_parcelas_evento_itens_custo_ItemId",
                        column: x => x.ItemId,
                        principalTable: "evento_itens_custo",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_evento_parcelas_evento_membros_ParticipanteId",
                        column: x => x.ParticipanteId,
                        principalTable: "evento_membros",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_evento_parcelas_eventos_EventoId",
                        column: x => x.EventoId,
                        principalTable: "eventos",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "movimentacao_itens",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    MovimentacaoId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ParcelaId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    ExtraId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Valor = table.Column<decimal>(type: "decimal(18,2)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_movimentacao_itens", x => x.Id);
                    table.CheckConstraint("CK_movimentacao_itens_Alvo", "([ParcelaId] IS NULL OR [ExtraId] IS NULL)");
                    table.CheckConstraint("CK_movimentacao_itens_Valor", "[Valor] > 0");
                    table.ForeignKey(
                        name: "FK_movimentacao_itens_evento_extras_ExtraId",
                        column: x => x.ExtraId,
                        principalTable: "evento_extras",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_movimentacao_itens_evento_parcelas_ParcelaId",
                        column: x => x.ParcelaId,
                        principalTable: "evento_parcelas",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_movimentacao_itens_movimentacoes_caixa_MovimentacaoId",
                        column: x => x.MovimentacaoId,
                        principalTable: "movimentacoes_caixa",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Lancamentos_DespesaEventoId",
                table: "Lancamentos",
                column: "DespesaEventoId",
                filter: "[DespesaEventoId] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_Lancamentos_DespesaItemId",
                table: "Lancamentos",
                column: "DespesaItemId",
                filter: "[DespesaItemId] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_Lancamentos_VisitanteId",
                table: "Lancamentos",
                column: "VisitanteId",
                filter: "[VisitanteId] IS NOT NULL");

            migrationBuilder.AddCheckConstraint(
                name: "CK_Lancamentos_Despesa",
                table: "Lancamentos",
                sql: "([DespesaEventoId] IS NULL AND [DespesaItemId] IS NULL AND [Favorecido] IS NULL) OR ([TipoFluxo] = 1 AND [EventoId] IS NULL AND [LancamentoOrigemId] IS NULL AND ([DespesaItemId] IS NULL OR [DespesaEventoId] IS NOT NULL))");

            migrationBuilder.AddCheckConstraint(
                name: "CK_Lancamentos_Devolucao",
                table: "Lancamentos",
                sql: "([LancamentoOrigemId] IS NULL AND [DevolucaoMotivo] IS NULL AND [DevolucaoJustificativa] IS NULL) OR ([LancamentoOrigemId] IS NOT NULL AND [TipoFluxo] = 1 AND [EventoId] IS NOT NULL AND ([MembroId] IS NOT NULL OR [VisitanteId] IS NOT NULL) AND [DevolucaoMotivo] IS NOT NULL AND ([DevolucaoJustificativa] IS NULL OR [DataPagamento] IS NOT NULL))");

            migrationBuilder.AddCheckConstraint(
                name: "CK_Lancamentos_Pessoa",
                table: "Lancamentos",
                sql: "[MembroId] IS NULL OR [VisitanteId] IS NULL");

            migrationBuilder.AddCheckConstraint(
                name: "CK_eventos_ModalidadeCobranca",
                table: "eventos",
                sql: "[ModalidadeCobranca] IN (1, 2)");

            migrationBuilder.CreateIndex(
                name: "IX_evento_membros_VisitanteId",
                table: "evento_membros",
                column: "VisitanteId");

            migrationBuilder.CreateIndex(
                name: "UX_evento_membros_grupo_membro_ativo",
                table: "evento_membros",
                columns: new[] { "EventoGrupoId", "MembroId" },
                unique: true,
                filter: "[Ativo] = 1 AND [MembroId] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "UX_evento_membros_grupo_visitante_ativo",
                table: "evento_membros",
                columns: new[] { "EventoGrupoId", "VisitanteId" },
                unique: true,
                filter: "[Ativo] = 1 AND [VisitanteId] IS NOT NULL");

            migrationBuilder.AddCheckConstraint(
                name: "CK_evento_membros_Participante",
                table: "evento_membros",
                sql: "([MembroId] IS NOT NULL AND [VisitanteId] IS NULL) OR ([MembroId] IS NULL AND [VisitanteId] IS NOT NULL)");

            migrationBuilder.CreateIndex(
                name: "IX_evento_extras_CriadoPorUsuarioId",
                table: "evento_extras",
                column: "CriadoPorUsuarioId");

            migrationBuilder.CreateIndex(
                name: "IX_evento_extras_EventoId_Ativo",
                table: "evento_extras",
                columns: new[] { "EventoId", "Ativo" });

            migrationBuilder.CreateIndex(
                name: "IX_evento_extras_ParticipanteId",
                table: "evento_extras",
                column: "ParticipanteId");

            migrationBuilder.CreateIndex(
                name: "IX_evento_itens_custo_EventoId_Ativo",
                table: "evento_itens_custo",
                columns: new[] { "EventoId", "Ativo" });

            migrationBuilder.CreateIndex(
                name: "IX_evento_parcelas_EventoId_Ativo",
                table: "evento_parcelas",
                columns: new[] { "EventoId", "Ativo" });

            migrationBuilder.CreateIndex(
                name: "IX_evento_parcelas_ItemId",
                table: "evento_parcelas",
                column: "ItemId");

            migrationBuilder.CreateIndex(
                name: "UX_evento_parcelas_participante_item_ativo",
                table: "evento_parcelas",
                columns: new[] { "ParticipanteId", "ItemId" },
                unique: true,
                filter: "[Ativo] = 1");

            migrationBuilder.CreateIndex(
                name: "IX_movimentacao_itens_ExtraId",
                table: "movimentacao_itens",
                column: "ExtraId");

            migrationBuilder.CreateIndex(
                name: "IX_movimentacao_itens_MovimentacaoId",
                table: "movimentacao_itens",
                column: "MovimentacaoId");

            migrationBuilder.CreateIndex(
                name: "IX_movimentacao_itens_ParcelaId",
                table: "movimentacao_itens",
                column: "ParcelaId");

            migrationBuilder.CreateIndex(
                name: "IX_movimentacoes_caixa_Data",
                table: "movimentacoes_caixa",
                column: "Data")
                .Annotation("SqlServer:Include", new[] { "TipoFluxo", "Valor", "Ativo", "LancamentoId" });

            migrationBuilder.CreateIndex(
                name: "IX_movimentacoes_caixa_DesativadoPorUsuarioId",
                table: "movimentacoes_caixa",
                column: "DesativadoPorUsuarioId");

            migrationBuilder.CreateIndex(
                name: "IX_movimentacoes_caixa_LancamentoId",
                table: "movimentacoes_caixa",
                column: "LancamentoId");

            migrationBuilder.CreateIndex(
                name: "IX_movimentacoes_caixa_RegistradoPorUsuarioId",
                table: "movimentacoes_caixa",
                column: "RegistradoPorUsuarioId");

            migrationBuilder.CreateIndex(
                name: "UX_movimentacoes_caixa_IdempotencyKey",
                table: "movimentacoes_caixa",
                column: "IdempotencyKey",
                unique: true,
                filter: "[IdempotencyKey] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_visitantes_CriadoPorUsuarioId",
                table: "visitantes",
                column: "CriadoPorUsuarioId");

            migrationBuilder.CreateIndex(
                name: "IX_visitantes_Nome",
                table: "visitantes",
                column: "Nome");

            migrationBuilder.CreateIndex(
                name: "UX_visitantes_Cpf",
                table: "visitantes",
                column: "Cpf",
                unique: true,
                filter: "[Cpf] IS NOT NULL");

            migrationBuilder.AddForeignKey(
                name: "FK_evento_membros_visitantes_VisitanteId",
                table: "evento_membros",
                column: "VisitanteId",
                principalTable: "visitantes",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_Lancamentos_evento_itens_custo_DespesaItemId",
                table: "Lancamentos",
                column: "DespesaItemId",
                principalTable: "evento_itens_custo",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_Lancamentos_eventos_DespesaEventoId",
                table: "Lancamentos",
                column: "DespesaEventoId",
                principalTable: "eventos",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_Lancamentos_visitantes_VisitanteId",
                table: "Lancamentos",
                column: "VisitanteId",
                principalTable: "visitantes",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.Sql(MigrarPagamentosConhecidos);
        }

        // Issue #252: cada pagamento com data e valor vira uma movimentação, uma única vez (NOT EXISTS torna a carga idempotente). "Pago"
        // histórico sem data nem valor não ganha movimentação: a incerteza fica preservada e o caixa continua a não contá-lo.
        public const string MigrarPagamentosConhecidos = """
            INSERT INTO [movimentacoes_caixa] ([Id], [LancamentoId], [TipoFluxo], [Data], [Valor], [Origem], [RegistradoPorUsuarioId], [RegistradoEmUtc], [Ativo])
            SELECT NEWID(), l.[Id], l.[TipoFluxo], l.[DataPagamento], l.[ValorPago], 1, l.[PagamentoRegistradoPorUsuarioId], l.[PagamentoRegistradoEmUtc], 1
            FROM [Lancamentos] l
            WHERE l.[DataPagamento] IS NOT NULL AND l.[ValorPago] IS NOT NULL AND l.[ValorPago] > 0
              AND l.[PagamentoRegistradoPorUsuarioId] IS NOT NULL AND l.[PagamentoRegistradoEmUtc] IS NOT NULL
              AND NOT EXISTS (SELECT 1 FROM [movimentacoes_caixa] m WHERE m.[LancamentoId] = l.[Id]);
            """;

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_evento_membros_visitantes_VisitanteId",
                table: "evento_membros");

            migrationBuilder.DropForeignKey(
                name: "FK_Lancamentos_evento_itens_custo_DespesaItemId",
                table: "Lancamentos");

            migrationBuilder.DropForeignKey(
                name: "FK_Lancamentos_eventos_DespesaEventoId",
                table: "Lancamentos");

            migrationBuilder.DropForeignKey(
                name: "FK_Lancamentos_visitantes_VisitanteId",
                table: "Lancamentos");

            migrationBuilder.DropTable(
                name: "movimentacao_itens");

            migrationBuilder.DropTable(
                name: "visitantes");

            migrationBuilder.DropTable(
                name: "evento_extras");

            migrationBuilder.DropTable(
                name: "evento_parcelas");

            migrationBuilder.DropTable(
                name: "movimentacoes_caixa");

            migrationBuilder.DropTable(
                name: "evento_itens_custo");

            migrationBuilder.DropIndex(
                name: "IX_Lancamentos_DespesaEventoId",
                table: "Lancamentos");

            migrationBuilder.DropIndex(
                name: "IX_Lancamentos_DespesaItemId",
                table: "Lancamentos");

            migrationBuilder.DropIndex(
                name: "IX_Lancamentos_VisitanteId",
                table: "Lancamentos");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Lancamentos_Despesa",
                table: "Lancamentos");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Lancamentos_Devolucao",
                table: "Lancamentos");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Lancamentos_Pessoa",
                table: "Lancamentos");

            migrationBuilder.DropCheckConstraint(
                name: "CK_eventos_ModalidadeCobranca",
                table: "eventos");

            migrationBuilder.DropIndex(
                name: "IX_evento_membros_VisitanteId",
                table: "evento_membros");

            migrationBuilder.DropIndex(
                name: "UX_evento_membros_grupo_membro_ativo",
                table: "evento_membros");

            migrationBuilder.DropIndex(
                name: "UX_evento_membros_grupo_visitante_ativo",
                table: "evento_membros");

            migrationBuilder.DropCheckConstraint(
                name: "CK_evento_membros_Participante",
                table: "evento_membros");

            migrationBuilder.DropColumn(
                name: "DespesaEventoId",
                table: "Lancamentos");

            migrationBuilder.DropColumn(
                name: "DespesaItemId",
                table: "Lancamentos");

            migrationBuilder.DropColumn(
                name: "Favorecido",
                table: "Lancamentos");

            migrationBuilder.DropColumn(
                name: "VisitanteId",
                table: "Lancamentos");

            migrationBuilder.DropColumn(
                name: "ModalidadeCobranca",
                table: "eventos");

            migrationBuilder.DropColumn(
                name: "VisitanteId",
                table: "evento_membros");

            migrationBuilder.AlterColumn<Guid>(
                name: "MembroId",
                table: "evento_membros",
                type: "uniqueidentifier",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000000"),
                oldClrType: typeof(Guid),
                oldType: "uniqueidentifier",
                oldNullable: true);

            migrationBuilder.AddCheckConstraint(
                name: "CK_Lancamentos_Devolucao",
                table: "Lancamentos",
                sql: "([LancamentoOrigemId] IS NULL AND [DevolucaoMotivo] IS NULL AND [DevolucaoJustificativa] IS NULL) OR ([LancamentoOrigemId] IS NOT NULL AND [TipoFluxo] = 1 AND [EventoId] IS NOT NULL AND [MembroId] IS NOT NULL AND [DevolucaoMotivo] IS NOT NULL AND ([DevolucaoJustificativa] IS NULL OR [DataPagamento] IS NOT NULL))");

            migrationBuilder.CreateIndex(
                name: "UX_evento_membros_grupo_membro_ativo",
                table: "evento_membros",
                columns: new[] { "EventoGrupoId", "MembroId" },
                unique: true,
                filter: "[Ativo] = 1");
        }
    }
}
