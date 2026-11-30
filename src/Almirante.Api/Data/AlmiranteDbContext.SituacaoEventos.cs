using Almirante.Api.Entities;
using Microsoft.EntityFrameworkCore;

namespace Almirante.Api.Data;

// Situação operacional dos passeios (issue #238): o histórico é gravado pelo trigger TR_eventos_SituacaoHistorico.
public partial class AlmiranteDbContext
{
    public const string TabelaHistoricoSituacaoEvento = "eventos_situacao_historico";

    public DbSet<HistoricoSituacaoEvento> HistoricoSituacaoEventos => Set<HistoricoSituacaoEvento>();
}
