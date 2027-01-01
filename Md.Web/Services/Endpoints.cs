using ClosedXML.Excel;
using Md.Web.Data;
using Md.Web.Security;
using Microsoft.EntityFrameworkCore;

namespace Md.Web.Services;

/// <summary>Excel downloads (any signed-in user with a role).</summary>
public static class Endpoints
{
    public static void MapMdEndpoints(this WebApplication app)
    {
        app.MapGet("/export/locations.xlsx", async (HttpContext http, CurrentUser me, IDbContextFactory<MdDbContext> dbf) =>
        {
            await me.EnsureAsync(http.User);
            if (!me.HasAccess) return Results.Forbid();
            await using var db = await dbf.CreateDbContextAsync();
            var rows = await db.Locations.AsNoTracking().OrderBy(l => l.LocationCode).ToListAsync();
            return Xlsx("md_inf_location", rows, "locations");
        }).RequireAuthorization();

        app.MapGet("/export/location-report.xlsx", async (HttpContext http, CurrentUser me, LocationReport report, string? set, string? status) =>
        {
            await me.EnsureAsync(http.User);
            if (!me.HasAccess) return Results.Forbid();
            set = set is "ops" or "other" or "closed" or "all" ? set : "ops";
            status = status is "approved" or "mapped" or "all" ? status : "mapped";
            var bytes = await report.ExcelAsync(set, status);
            return Results.File(bytes, "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
                                $"location_mapping_report_{set}_{DateTime.UtcNow:yyyy-MM-dd}.xlsx");
        }).RequireAuthorization();

        app.MapGet("/export/crosswalk.xlsx", async (HttpContext http, CurrentUser me, IDbContextFactory<MdDbContext> dbf) =>
        {
            await me.EnsureAsync(http.User);
            if (!me.HasAccess) return Results.Forbid();
            await using var db = await dbf.CreateDbContextAsync();
            var rows = await db.Sources.AsNoTracking().OrderBy(s => s.SourceSystem).ThenBy(s => s.SourceValue).ToListAsync();
            return Xlsx("md_map_location_source", rows, "crosswalk");
        }).RequireAuthorization();
    }

    private static IResult Xlsx<T>(string sheet, List<T> rows, string file)
    {
        using var wb = new XLWorkbook();
        var ws = wb.AddWorksheet(sheet.Length > 31 ? sheet[..31] : sheet);
        var props = typeof(T).GetProperties().Where(p => p.PropertyType.IsValueType || p.PropertyType == typeof(string)).ToArray();
        for (var c = 0; c < props.Length; c++) ws.Cell(1, c + 1).Value = props[c].Name;
        for (var r = 0; r < rows.Count; r++)
            for (var c = 0; c < props.Length; c++)
                ws.Cell(r + 2, c + 1).Value = Audit.Fmt(props[c].GetValue(rows[r])) ?? "";
        ws.Row(1).Style.Font.Bold = true;
        ws.SheetView.FreezeRows(1);
        ws.RangeUsed()?.SetAutoFilter();
        ws.Columns().AdjustToContents(1, 200);
        var ms = new MemoryStream();
        wb.SaveAs(ms);
        ms.Position = 0;
        return Results.File(ms, "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", $"{file}_{DateTime.UtcNow:yyyy-MM-dd}.xlsx");
    }
}
