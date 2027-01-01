using Md.Web.Data;
using Microsoft.EntityFrameworkCore;

namespace Md.Web.Services;

/// <summary>
/// The values a source system has today, read live from its own table in AmspecMDM (where the source lives there).
/// Sources outside AmspecMDM (AIMS, NetSuite branch list, Branch Listing, QHSE audit, Financial Review) have no entry:
/// for those the crosswalk rows are the only list of values.
/// </summary>
public class SourceCatalog
{
    private readonly IDbContextFactory<MdDbContext> _dbf;
    public SourceCatalog(IDbContextFactory<MdDbContext> dbf) => _dbf = dbf;

    /// <summary>One value of a source table. Key = what the crosswalk stores in source_key; Id = source_id when the source has one.</summary>
    public sealed class Row
    {
        public string Key { get; set; } = "";
        public string Value { get; set; } = "";
        public int? Id { get; set; }
        public string? Detail { get; set; }
        /// <summary>source_object for a new crosswalk row; null = the source's default object.</summary>
        public string? Obj { get; set; }
    }

    /// <summary>How a source is read and how its values match existing crosswalk rows.</summary>
    public sealed record Def(string Source, string Object, string TargetLevel, bool MatchOnKey, string Sql, string Label);

    // Each query returns Key, Value, Id, Detail. Matching to crosswalk rows: on source_key when MatchOnKey, else on source_value.
    private static readonly Def[] Defs =
    {
        new("CONCUR", "dbo.inf_location_mapping.location_Concur", "LOCATION", false,
            @"SELECT DISTINCT LTRIM(RTRIM(location_Concur)) AS [Key], LTRIM(RTRIM(location_Concur)) AS [Value], CAST(NULL AS int) AS [Id], CAST(NULL AS nvarchar(400)) AS [Detail], CAST(NULL AS nvarchar(200)) AS [Obj]
              FROM dbo.inf_location_mapping WHERE NULLIF(LTRIM(RTRIM(location_Concur)), '') IS NOT NULL",
            "dbo.inf_location_mapping (Concur column)"),
        new("EXEC_SUMMARY", "fin.dat_exec_summary [Location]", "LOCATION", false,
            @"SELECT e.Location AS [Key], e.Location AS [Value], CAST(NULL AS int) AS [Id],
                     MAX(CONCAT(e.Segment, ' · ', e.Region, ' · report ', e.ReportMonth)) AS [Detail], CAST(NULL AS nvarchar(200)) AS [Obj]
              FROM fin.dat_exec_summary e
              WHERE e.ReportMonth = (SELECT MAX(ReportMonth) FROM fin.dat_exec_summary) AND NULLIF(LTRIM(e.Location), '') IS NOT NULL
              GROUP BY e.Location",
            "fin.dat_exec_summary (latest report month)"),
        new("FIN_BUDGET", "fin.dat_budget", "BUDGET_UNIT", false,
            @"SELECT DISTINCT location_budget AS [Key], location_budget AS [Value], CAST(NULL AS int) AS [Id], CAST(NULL AS nvarchar(400)) AS [Detail], CAST(NULL AS nvarchar(200)) AS [Obj]
              FROM fin.dat_budget WHERE NULLIF(LTRIM(location_budget), '') IS NOT NULL",
            "fin.dat_budget (budget units)"),
        new("HR_CENSUS", "hr.dat_employees.Location", "LOCATION", true,
            @"SELECT CAST(slocationId AS nvarchar(20)) AS [Key], location AS [Value], slocationId AS [Id],
                     CONCAT('AIMS: ', ISNULL(location_AIMS, '-'), CASE WHEN active_YN = 0 THEN ' · inactive' ELSE '' END) AS [Detail], CAST(NULL AS nvarchar(200)) AS [Obj]
              FROM hr.census_locations",
            "hr.census_locations"),
        new("HR_WORKDAY", "hr.wd_employee [LOCATION_NAME]", "LOCATION", false,
            @"SELECT LOCATION_NAME AS [Key], LOCATION_NAME AS [Value], CAST(NULL AS int) AS [Id],
                     CONCAT('Workday location · ', MAX(WORKSITE_COUNTRY_NAME), ' · ', SUM(CASE WHEN IS_ACTIVE = 1 THEN 1 ELSE 0 END), ' active') AS [Detail], CAST(N'hr.wd_employee [LOCATION_NAME]' AS nvarchar(200)) AS [Obj]
              FROM hr.wd_employee WHERE NULLIF(LTRIM(LOCATION_NAME), '') IS NOT NULL GROUP BY LOCATION_NAME
              UNION ALL
              SELECT COST_CENTER_ID, MAX(COST_CENTER_NAME), TRY_CAST(COST_CENTER_ID AS int),
                     CONCAT('Workday cost center ', COST_CENTER_ID, ' · ', SUM(CASE WHEN IS_ACTIVE = 1 THEN 1 ELSE 0 END), ' active'), N'hr.wd_employee [COST_CENTER_ID]'
              FROM hr.wd_employee WHERE NULLIF(LTRIM(COST_CENTER_ID), '') IS NOT NULL GROUP BY COST_CENTER_ID",
            "hr.wd_employee (location names and cost centers)"),
        new("HSSE_KPI_BRANCH", "AmspecMDM.hsse.map_branch [Branch]", "LOCATION", false,
            @"SELECT Branch AS [Key], Branch AS [Value], CAST(NULL AS int) AS [Id], MAX(CONCAT(RegionScope, ' · ', Team)) AS [Detail], CAST(NULL AS nvarchar(200)) AS [Obj]
              FROM hsse.map_branch WHERE RowType = 'Detail' AND NULLIF(LTRIM(Branch), '') IS NOT NULL GROUP BY Branch",
            "hsse.map_branch"),
    };

    public static Def? For(string source) => Defs.FirstOrDefault(d => d.Source == source);

    public async Task<List<Row>> ValuesAsync(string source)
    {
        var def = For(source);
        if (def == null) return new();
        await using var db = await _dbf.CreateDbContextAsync();
        var rows = await db.Database.SqlQueryRaw<Row>(def.Sql).ToListAsync();
        foreach (var r in rows) { r.Key = r.Key.Trim(); r.Value = r.Value.Trim(); }
        return rows.Where(r => r.Key.Length > 0).OrderBy(r => r.Value, StringComparer.OrdinalIgnoreCase).ToList();
    }

    /// <summary>Budget units from fin.dat_budget (for the Budget unit field on the location page).</summary>
    public async Task<List<string>> BudgetUnitsAsync() => (await ValuesAsync("FIN_BUDGET")).Select(r => r.Value).Distinct().ToList();
}
