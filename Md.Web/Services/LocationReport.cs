using ClosedXML.Excel;
using Md.Web.Data;
using Microsoft.EntityFrameworkCore;

namespace Md.Web.Services;

/// <summary>
/// Location mapping report: one row per location with its geography, hierarchy, divisions, teams, aliases and
/// what every source system calls it (md.map_location_source). Budget-unit sources (FIN_BUDGET, FIN_REVIEW)
/// are linked through the location's budget unit; legal-entity rows are not location mappings and are left out.
/// </summary>
public class LocationReport
{
    private readonly IDbContextFactory<MdDbContext> _dbf;
    public LocationReport(IDbContextFactory<MdDbContext> dbf) => _dbf = dbf;

    public sealed record Cell(string Value, string Status, bool IsPrimary, string? ApprovedBy, bool ViaBudgetUnit, string? BusinessLine)
    {
        public bool Approved => Status == "APPROVED";
        public string Text => Value + (BusinessLine is null or "ALL" ? "" : $" [{BusinessLine}]") + (Approved ? "" : $" ({Status.ToLowerInvariant().Replace('_', ' ')})");
    }

    public sealed class Row
    {
        public Location L { get; init; } = null!;
        public string? CountryName { get; init; }
        public string? RegionName { get; init; }
        public string? GeoNode { get; init; }
        public string? GeoPath { get; init; }
        public string? ParentName { get; init; }
        public string? RollupName { get; init; }
        public string? SuccessorName { get; init; }
        public string Divisions { get; init; } = "";
        public string Teams { get; init; } = "";
        public string Aliases { get; init; } = "";
        public Dictionary<string, List<Cell>> Sources { get; } = new();
        public int SourceCount => Sources.Count(s => s.Value.Count > 0);
    }

    public sealed record SourceCol(string Code, string Name, string? Group, bool ViaBudgetUnit);

    public sealed class Result
    {
        public List<Row> Rows { get; init; } = new();
        public List<SourceCol> Sources { get; init; } = new();
    }

    /// <param name="status">approved = APPROVED only; mapped = everything except REJECTED / OUT_OF_SCOPE; all = every status.</param>
    public async Task<Result> BuildAsync(string status = "mapped")
    {
        await using var db = await _dbf.CreateDbContextAsync();
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var locs = await db.Locations.AsNoTracking().OrderBy(l => l.LocationName).ToListAsync();
        var names = locs.ToDictionary(l => l.LocationCode, l => l.LocationName);
        var countries = await db.Countries.AsNoTracking().ToDictionaryAsync(c => c.Iso3, c => c.CountryName);
        var regions = await db.Regions.AsNoTracking().ToDictionaryAsync(r => r.RegionCode, r => r.RegionName);
        var nodes = await db.GeoNodes.AsNoTracking().ToDictionaryAsync(n => n.GeoNodeCode);
        var geo = (await db.CountryGeos.AsNoTracking().Where(m => m.ValidFrom <= today && (m.ValidTo == null || m.ValidTo >= today)).ToListAsync())
                  .GroupBy(m => m.Iso3).ToDictionary(g => g.Key, g => g.OrderByDescending(m => m.ValidFrom).First().GeoNodeCode);
        var divs = (await db.Divisions.AsNoTracking().Where(d => d.ValidTo == null || d.ValidTo >= today).ToListAsync())
                   .GroupBy(d => d.LocationCode).ToDictionary(g => g.Key,
                       g => string.Join(", ", g.OrderByDescending(d => d.IsDefault).ThenBy(d => d.DivisionCode).Select(d => d.DivisionCode + (d.IsDefault ? "*" : ""))));
        var teamNames = await db.Teams.AsNoTracking().ToDictionaryAsync(t => t.TeamCode, t => t.TeamName);
        var teams = (await db.LocationTeams.AsNoTracking().Where(t => t.ValidTo == null || t.ValidTo >= today).ToListAsync())
                    .GroupBy(t => t.LocationCode).ToDictionary(g => g.Key,
                        g => string.Join(", ", g.OrderByDescending(t => t.IsPrimary).Select(t => t.TeamCode + (t.IsPrimary ? "*" : ""))));
        var aliases = (await db.Aliases.AsNoTracking().ToListAsync())
                      .GroupBy(a => a.LocationCode).ToDictionary(g => g.Key, g => string.Join("; ", g.OrderBy(a => a.Alias).Select(a => a.Alias)));
        var systems = await db.SourceSystems.AsNoTracking().OrderBy(s => s.SourceCode).ToListAsync();

        var q = db.Sources.AsNoTracking().Where(s => s.TargetLevel == "LOCATION" || s.TargetLevel == "BUDGET_UNIT");
        q = status switch
        {
            "approved" => q.Where(s => s.Status == "APPROVED"),
            "all" => q,
            _ => q.Where(s => s.Status != "REJECTED" && s.Status != "OUT_OF_SCOPE")
        };
        var src = await q.ToListAsync();
        var byLoc = src.Where(s => s.LocationCode != null).ToLookup(s => s.LocationCode!);
        var byBu = src.Where(s => s.LocationCode == null && s.BudgetUnit != null).ToLookup(s => s.BudgetUnit!, StringComparer.OrdinalIgnoreCase);

        var used = src.Select(s => s.SourceSystem).ToHashSet();
        var buSources = src.Where(s => s.LocationCode == null && s.BudgetUnit != null).Select(s => s.SourceSystem).ToHashSet();
        var cols = systems.Where(s => used.Contains(s.SourceCode))
                          .OrderBy(s => GroupOrder(s.SourceGroup)).ThenBy(s => s.SourceCode)
                          .Select(s => new SourceCol(s.SourceCode, s.SourceName, s.SourceGroup, buSources.Contains(s.SourceCode))).ToList();

        string? GeoPath(string? node)
        {
            var parts = new List<string>();
            while (node != null && nodes.TryGetValue(node, out var n) && n.LevelCode != "GLOBAL") { parts.Insert(0, n.GeoNodeName); node = n.ParentNodeCode; }
            return parts.Count == 0 ? null : string.Join(" › ", parts);
        }

        var rows = new List<Row>();
        foreach (var l in locs)
        {
            var iso = l.CountryIso3?.Trim();
            var node = iso != null ? geo.GetValueOrDefault(iso) : null;
            var r = new Row
            {
                L = l,
                CountryName = iso != null ? countries.GetValueOrDefault(iso) : null,
                RegionName = l.RegionCode != null ? regions.GetValueOrDefault(l.RegionCode) : null,
                GeoNode = node,
                GeoPath = GeoPath(node),
                ParentName = l.ParentLocationCode != null ? names.GetValueOrDefault(l.ParentLocationCode) : null,
                RollupName = l.RollupMainCode != null && l.RollupMainCode != l.LocationCode ? names.GetValueOrDefault(l.RollupMainCode) : null,
                SuccessorName = l.SuccessorLocationCode != null ? names.GetValueOrDefault(l.SuccessorLocationCode) : null,
                Divisions = divs.GetValueOrDefault(l.LocationCode) ?? "",
                Teams = teams.GetValueOrDefault(l.LocationCode) ?? "",
                Aliases = aliases.GetValueOrDefault(l.LocationCode) ?? ""
            };
            var cells = byLoc[l.LocationCode].Select(s => ToCell(s, false));
            if (l.BudgetUnit != null) cells = cells.Concat(byBu[l.BudgetUnit].Select(s => ToCell(s, true)));
            foreach (var g in cells.GroupBy(c => c.src))
                r.Sources[g.Key] = g.Select(x => x.cell)
                                    .DistinctBy(c => (c.Value, c.Status, c.BusinessLine))
                                    .OrderByDescending(c => c.Approved).ThenByDescending(c => c.IsPrimary).ThenBy(c => c.Value).ToList();
            rows.Add(r);
        }
        return new Result { Rows = rows, Sources = cols };

        static (string src, Cell cell) ToCell(LocationSource s, bool viaBu)
        {
            var v = s.SourceValue ?? s.SourceKey ?? s.BudgetUnit ?? "(no value)";
            if (s.SourceId != null && !v.Contains(s.SourceId.Value.ToString())) v += $" #{s.SourceId}";
            return (s.SourceSystem, new Cell(v, s.Status, s.IsPrimary, s.ApprovedBy, viaBu, s.BusinessLine));
        }
    }

    private static int GroupOrder(string? g) => g switch { "ERP" => 0, "Finance" => 1, "HR" => 2, "HSSE" => 3, _ => 4 };

    public static bool InSet(Location l, string set) => set switch
    {
        "ops" => Codes.LocationClass.Operating.Contains(l.LocationClass) && l.LifecycleStatus != "Closed",
        "other" => !Codes.LocationClass.Operating.Contains(l.LocationClass) && l.LifecycleStatus != "Closed",
        "closed" => l.LifecycleStatus == "Closed",
        _ => true
    };

    // ---------------------------------------------------------------- Excel

    public async Task<byte[]> ExcelAsync(string set, string status)
    {
        var res = await BuildAsync(status);
        var rows = res.Rows.Where(r => InSet(r.L, set)).ToList();
        using var wb = new XLWorkbook();

        // 1. wide: one row per location
        var ws = wb.AddWorksheet("Report");
        var fixedCols = new (string H, Func<Row, object?> V)[]
        {
            ("location_code", r => r.L.LocationCode), ("legacy_code", r => r.L.LegacyLocationCode), ("location_name", r => r.L.LocationName),
            ("class", r => r.L.LocationClass), ("lifecycle", r => r.L.LifecycleStatus),
            ("country", r => r.L.CountryIso3), ("country_name", r => r.CountryName), ("region", r => r.L.RegionCode), ("geo_node", r => r.GeoNode), ("geo_path", r => r.GeoPath),
            ("parent_code", r => r.L.ParentLocationCode), ("parent_name", r => r.ParentName), ("rollup_main", r => r.L.RollupMainCode == r.L.LocationCode ? "self" : r.L.RollupMainCode),
            ("successor", r => r.L.SuccessorLocationCode), ("budget_unit", r => r.L.BudgetUnit),
            ("aims_office_id", r => r.L.AimsOfficeId), ("netsuite_code", r => r.L.NetsuiteCode), ("x3_office", r => r.L.X3OfficeNumber), ("office_snumber", r => r.L.OfficeSnumber),
            ("divisions (*=default)", r => r.Divisions), ("teams (*=primary)", r => r.Teams), ("aliases", r => r.Aliases),
            ("currency", r => r.L.HomeCurrency), ("time_zone", r => r.L.TimeZone), ("has_lab", r => Codes.HasLabText(r.L.HasLab)),
            ("sources_mapped", r => r.SourceCount)
        };
        var c = 1;
        foreach (var f in fixedCols) ws.Cell(1, c++).Value = f.H;
        foreach (var s in res.Sources) ws.Cell(1, c++).Value = s.Code + (s.ViaBudgetUnit ? " (via budget unit)" : "");
        var r0 = 2;
        foreach (var r in rows)
        {
            c = 1;
            foreach (var f in fixedCols) ws.Cell(r0, c++).Value = XLCellValue.FromObject(f.V(r));
            foreach (var s in res.Sources)
            {
                var cell = ws.Cell(r0, c++);
                if (r.Sources.TryGetValue(s.Code, out var list) && list.Count > 0)
                {
                    cell.Value = string.Join("; ", list.Select(x => x.Text));
                    if (!list.Any(x => x.Approved)) cell.Style.Fill.BackgroundColor = XLColor.FromHtml("#FFF4D6");
                }
            }
            r0++;
        }
        Finish(ws);
        ws.SheetView.FreezeColumns(3);

        // 2. long: one row per location × source value (for pivots)
        var lg = wb.AddWorksheet("Long");
        string[] lh = { "location_code", "legacy_code", "location_name", "class", "lifecycle", "country", "source_system", "source_group", "source_value", "business_line", "status", "is_primary", "approved_by", "via_budget_unit" };
        for (var i = 0; i < lh.Length; i++) lg.Cell(1, i + 1).Value = lh[i];
        var groups = res.Sources.ToDictionary(s => s.Code, s => s.Group);
        r0 = 2;
        foreach (var r in rows)
            foreach (var (src, list) in r.Sources.OrderBy(k => k.Key))
                foreach (var x in list)
                {
                    object?[] v = { r.L.LocationCode, r.L.LegacyLocationCode, r.L.LocationName, r.L.LocationClass, r.L.LifecycleStatus, r.L.CountryIso3,
                                    src, groups.GetValueOrDefault(src), x.Value, x.BusinessLine, x.Status, x.IsPrimary ? "Y" : "N", x.ApprovedBy ?? (x.Approved ? "generator" : null), x.ViaBudgetUnit ? "Y" : "N" };
                    for (var i = 0; i < v.Length; i++) lg.Cell(r0, i + 1).Value = XLCellValue.FromObject(v[i]);
                    r0++;
                }
        Finish(lg);

        // 3. coverage per source
        var cv = wb.AddWorksheet("Coverage");
        string[] ch = { "source_system", "source_name", "group", "locations_with_value", "locations_approved", "locations_without", "of_locations", "linked_via" };
        for (var i = 0; i < ch.Length; i++) cv.Cell(1, i + 1).Value = ch[i];
        r0 = 2;
        foreach (var s in res.Sources)
        {
            var with = rows.Count(r => r.Sources.ContainsKey(s.Code));
            var appr = rows.Count(r => r.Sources.TryGetValue(s.Code, out var l) && l.Any(x => x.Approved));
            object?[] v = { s.Code, s.Name, s.Group, with, appr, rows.Count - with, rows.Count, s.ViaBudgetUnit ? "budget unit" : "location_code" };
            for (var i = 0; i < v.Length; i++) cv.Cell(r0, i + 1).Value = XLCellValue.FromObject(v[i]);
            r0++;
        }
        cv.Cell(r0 + 1, 1).Value = $"Locations: {SetText(set)} · values: {StatusText(status)} · built {DateTime.UtcNow:yyyy-MM-dd HH:mm} UTC from AmspecMDM.md";
        cv.Cell(r0 + 2, 1).Value = "Report sheet: amber cell = the source has values for the location but none approved yet. * after a division = default, after a team = primary.";
        Finish(cv);

        using var ms = new MemoryStream();
        wb.SaveAs(ms);
        return ms.ToArray();
    }

    private static void Finish(IXLWorksheet ws)
    {
        ws.Row(1).Style.Font.Bold = true;
        ws.Row(1).Style.Fill.BackgroundColor = XLColor.FromHtml("#F6E9E9");
        ws.SheetView.FreezeRows(1);
        ws.RangeUsed()?.SetAutoFilter();
        ws.Columns().AdjustToContents(1, 300, 8, 60);
    }

    public static string SetText(string set) => set switch
    {
        "ops" => "operating sites", "other" => "overhead & other", "closed" => "closed", _ => "all locations"
    };

    public static string StatusText(string status) => status switch
    {
        "approved" => "approved only", "all" => "every status", _ => "approved + to review / unmapped (no rejected / out of scope)"
    };
}
