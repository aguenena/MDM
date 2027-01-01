using Md.Web.Data;
using Md.Web.Security;
using Microsoft.EntityFrameworkCore;

namespace Md.Web.Services;

/// <summary>Thin CRUD for the reference lists, the geography spine and the dated country → geo-node map.</summary>
public class ReferenceService
{
    private readonly IDbContextFactory<MdDbContext> _dbf;
    private readonly CurrentUser _me;

    public ReferenceService(IDbContextFactory<MdDbContext> dbf, CurrentUser me)
    {
        _dbf = dbf;
        _me = me;
    }

    private void RequireOwner()
    {
        if (!_me.CanEditReference) throw new MdRuleException("Only the master-data owner can change reference data.");
    }

    /// <summary>Insert or update one reference row; the key is <paramref name="key"/>(row). Every changed field goes to the change log.</summary>
    public async Task SaveAsync<T>(T row, bool isNew, Func<T, object> key, string table) where T : class, new()
    {
        RequireOwner();
        await using var db = await _dbf.CreateDbContextAsync();
        foreach (var p in typeof(T).GetProperties().Where(p => p.PropertyType == typeof(string) && p.CanWrite))
            p.SetValue(row, Audit.Clean((string?)p.GetValue(row)));
        var k = key(row)?.ToString() ?? throw new MdRuleException("The code is required.");
        var set = db.Set<T>();
        if (isNew)
        {
            if (await set.FindAsync(key(row)) != null) throw new MdRuleException($"{k} already exists.");
            set.Add(row);
            Audit.Change(db, table, k, null, null, "added", null, _me.Name);
        }
        else
        {
            var cur = await set.FindAsync(key(row)) ?? throw new MdRuleException($"{k} no longer exists - reload.");
            var before = new T();
            foreach (var p in typeof(T).GetProperties().Where(p => p.CanWrite)) p.SetValue(before, p.GetValue(cur));
            db.Entry(cur).CurrentValues.SetValues(row);
            if (Audit.Diff(db, table, k, before, cur, null, _me.Name) == 0) return;
        }
        await LocationService.SaveOrExplainAsync(db);
    }

    /// <summary>Deletes a reference row when nothing points at it (the FKs refuse otherwise).</summary>
    public async Task DeleteAsync<T>(object key, string table) where T : class
    {
        RequireOwner();
        await using var db = await _dbf.CreateDbContextAsync();
        var row = await db.Set<T>().FindAsync(key) ?? throw new MdRuleException("Already gone - reload.");
        db.Remove(row);
        Audit.Change(db, table, key.ToString()!, null, "row", null, "deleted", _me.Name);
        try { await LocationService.SaveOrExplainAsync(db); }
        catch (MdRuleException ex) when (ex.Message.Contains("REFERENCE") || ex.Message.Contains("FOREIGN KEY") || ex.Message.Contains("reference list"))
        { throw new MdRuleException($"{key} is still used elsewhere and cannot be deleted."); }
    }

    // ---------------------------------------------------------------- geography

    /// <summary>Changing a country's geo node: the open row ends the day before, a new dated row starts. Never updates the old row's node.</summary>
    public async Task MoveCountryAsync(string iso3, string geoNode, DateOnly from, string? reason)
    {
        RequireOwner();
        if (string.IsNullOrWhiteSpace(reason)) throw new MdRuleException("Give a reason for the move.");
        await using var db = await _dbf.CreateDbContextAsync();
        if (!await db.GeoNodes.AnyAsync(n => n.GeoNodeCode == geoNode)) throw new MdRuleException("Pick a geo node.");
        var rows = await db.CountryGeos.Where(c => c.Iso3 == iso3).OrderBy(c => c.ValidFrom).ToListAsync();
        if (rows.Any(r => r.ValidFrom >= from))
            throw new MdRuleException($"{iso3} already has a row starting on or after {from:yyyy-MM-dd}. Pick a later date (dated rows are never rewritten).");
        var open = rows.LastOrDefault(r => r.ValidTo == null || r.ValidTo >= from);
        if (open != null)
        {
            if (open.GeoNodeCode == geoNode) throw new MdRuleException($"{iso3} is already in {geoNode} on that date.");
            Audit.Change(db, "map_country_geo", $"{iso3}|{open.ValidFrom:yyyy-MM-dd}", "ValidTo", open.ValidTo, from.AddDays(-1), reason, _me.Name);
            open.ValidTo = from.AddDays(-1);
        }
        db.CountryGeos.Add(new CountryGeo { Iso3 = iso3, GeoNodeCode = geoNode, ValidFrom = from });
        Audit.Change(db, "map_country_geo", $"{iso3}|{from:yyyy-MM-dd}", "GeoNodeCode", open?.GeoNodeCode, geoNode, reason, _me.Name);
        await LocationService.SaveOrExplainAsync(db);
    }

    public async Task SaveGeoNodeAsync(GeoNode n, bool isNew)
    {
        if (!Codes.GeoLevels.Contains(n.LevelCode)) throw new MdRuleException("Pick a level.");
        if (n.ParentNodeCode == n.GeoNodeCode) throw new MdRuleException("A node cannot be its own parent.");
        n.GeoNodeCode = n.GeoNodeCode?.Trim().ToUpperInvariant() ?? "";
        if (n.LevelCode != "GLOBAL" && string.IsNullOrWhiteSpace(n.ParentNodeCode)) throw new MdRuleException("Only the GLOBAL node has no parent.");
        await using (var db = await _dbf.CreateDbContextAsync())
        {
            var p = n.ParentNodeCode;
            var seen = new HashSet<string> { n.GeoNodeCode };
            while (p != null)
            {
                if (!seen.Add(p)) throw new MdRuleException("The parent chain loops back to this node.");
                p = await db.GeoNodes.Where(x => x.GeoNodeCode == p).Select(x => x.ParentNodeCode).FirstOrDefaultAsync();
            }
        }
        await SaveAsync(n, isNew, x => x.GeoNodeCode, "inf_geo_node");
    }
}
