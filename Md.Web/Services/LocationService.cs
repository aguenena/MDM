using Md.Web.Data;
using Md.Web.Security;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace Md.Web.Services;

/// <summary>
/// Golden record rules (app_context.md §4): LOC-nnnnn generated, legacy code / derived flags / mirrored ids read-only,
/// country required except GEO_NODE pools and Closed rows, has_lab three-valued, retire never delete,
/// exactly one default division.
/// </summary>
public class LocationService
{
    private readonly IDbContextFactory<MdDbContext> _dbf;
    private readonly CurrentUser _me;

    public LocationService(IDbContextFactory<MdDbContext> dbf, CurrentUser me)
    {
        _dbf = dbf;
        _me = me;
    }

    private void RequireOwner()
    {
        if (!_me.CanEditLocations) throw new MdRuleException("Only the master-data owner can change the golden record.");
    }

    // ---------------------------------------------------------------- golden record

    /// <summary>Creates (LocationSk = 0) or updates a location. Returns its location_code.</summary>
    public async Task<string> SaveAsync(Location input, string? reason)
    {
        RequireOwner();
        await using var db = await _dbf.CreateDbContextAsync();
        var isNew = input.LocationSk == 0;
        Location row;
        Location before;
        if (isNew)
        {
            row = new Location { LocationCode = await db.NextLocationCodeAsync(), HasLab = null };
            before = new Location { LocationCode = row.LocationCode };
            db.Locations.Add(row);
        }
        else
        {
            row = await db.Locations.FirstOrDefaultAsync(l => l.LocationSk == input.LocationSk)
                  ?? throw new MdRuleException("The location no longer exists - reload the page.");
            before = Copy(row);
        }

        // only the editable attributes are taken from the form; codes, flags and mirrored ids stay as they are
        row.LocationName = Audit.Clean(input.LocationName) ?? throw new MdRuleException("Name is required.");
        row.LocationClass = input.LocationClass;
        row.LifecycleStatus = input.LifecycleStatus;
        row.ParentLocationCode = Audit.Clean(input.ParentLocationCode);
        row.RollupMainCode = Audit.Clean(input.RollupMainCode);
        row.SuccessorLocationCode = Audit.Clean(input.SuccessorLocationCode);
        row.CountryIso3 = Audit.Clean(input.CountryIso3);
        row.RegionCode = Audit.Clean(input.RegionCode);
        row.AreaCode = Audit.Clean(input.AreaCode);
        row.OverheadLevel = Audit.Clean(input.OverheadLevel);
        row.OverheadNode = Audit.Clean(input.OverheadNode);
        row.OfficeSnumber = Audit.Clean(input.OfficeSnumber);
        row.HomeCurrency = Audit.Clean(input.HomeCurrency)?.ToUpperInvariant();
        row.TimeZone = Audit.Clean(input.TimeZone);
        row.BudgetUnit = Audit.Clean(input.BudgetUnit);
        // '0' from the legacy load stays until someone answers; otherwise Y / N / null
        row.HasLab = input.HasLab == "0" && before.HasLab == "0" ? "0" : input.HasLab is "Y" or "N" ? input.HasLab : null;
        row.Notes = Audit.Clean(input.Notes);

        await ValidateAsync(db, row);

        row.ModifiedBy = _me.Name;
        row.ChangeReason = Audit.Trunc(Audit.Clean(reason) ?? (isNew ? "created" : "edited"), 400);
        if (isNew)
            Audit.Change(db, "inf_location", row.LocationCode, null, null, row.LocationName, "created: " + reason, _me.Name);
        else if (Audit.Diff(db, "inf_location", row.LocationCode, before, row, reason, _me.Name,
                            nameof(Location.ModifiedBy), nameof(Location.ChangeReason), nameof(Location.LoadedUtc)) == 0)
            return row.LocationCode;   // nothing changed: no history row

        await SaveOrExplainAsync(db);
        return row.LocationCode;
    }

    private static async Task ValidateAsync(MdDbContext db, Location r)
    {
        if (!Codes.LocationClass.All.Contains(r.LocationClass)) throw new MdRuleException($"Unknown class {r.LocationClass}.");
        if (!Codes.Lifecycle.Contains(r.LifecycleStatus)) throw new MdRuleException($"Unknown lifecycle status {r.LifecycleStatus}.");
        var needsOh = Codes.LocationClass.NeedsOverheadLevel.Contains(r.LocationClass);
        if (needsOh && r.OverheadLevel == null) throw new MdRuleException($"A {r.LocationClass} location needs an overhead level (Country, Region or Geo node).");
        if (!needsOh) { r.OverheadLevel = null; }
        if (r.CountryIso3 == null && r.OverheadLevel != "GEO_NODE" && r.LifecycleStatus != "Closed")
            throw new MdRuleException("Country is required (except for a Geo-node overhead pool or a Closed location).");
        if (r.CountryIso3 != null && !await db.Countries.AnyAsync(c => c.Iso3 == r.CountryIso3))
            throw new MdRuleException($"Country {r.CountryIso3} is not in the country list.");
        if (r.RegionCode != null && !await db.Regions.AnyAsync(x => x.RegionCode == r.RegionCode))
            throw new MdRuleException($"Region {r.RegionCode} is not in the region list.");
        if (r.AreaCode != null && !await db.Areas.AnyAsync(x => x.AreaCode == r.AreaCode))
            throw new MdRuleException($"Area {r.AreaCode} is not in the area list.");
        foreach (var (code, what) in new[] { (r.ParentLocationCode, "Parent"), (r.RollupMainCode, "Roll-up main"), (r.SuccessorLocationCode, "Successor") })
        {
            if (code == null) continue;
            if (code == r.LocationCode && what != "Roll-up main") throw new MdRuleException($"{what} cannot be the location itself.");
            if (code != r.LocationCode && !await db.Locations.AnyAsync(l => l.LocationCode == code))
                throw new MdRuleException($"{what} {code} does not exist.");
        }
        if (r.SuccessorLocationCode != null && r.LifecycleStatus != "Closed" && r.LocationClass != "HISTORIC")
            throw new MdRuleException("Only a Closed or HISTORIC location has a successor.");
        // parent loop check (a -> b -> a)
        var seen = new HashSet<string> { r.LocationCode };
        var p = r.ParentLocationCode;
        while (p != null)
        {
            if (!seen.Add(p)) throw new MdRuleException("The parent chain loops back to this location.");
            p = await db.Locations.Where(l => l.LocationCode == p).Select(l => l.ParentLocationCode).FirstOrDefaultAsync();
        }
    }

    /// <summary>Retire, never delete: Closed + optional successor. Crosswalk rows keep pointing at it.</summary>
    public async Task RetireAsync(string code, string? successor, string reason)
    {
        RequireOwner();
        if (string.IsNullOrWhiteSpace(reason)) throw new MdRuleException("Give a reason for closing the location.");
        await using var db = await _dbf.CreateDbContextAsync();
        var row = await db.Locations.FirstAsync(l => l.LocationCode == code);
        if (row.LifecycleStatus == "Closed") throw new MdRuleException("The location is already closed.");
        successor = Audit.Clean(successor);
        if (successor == code) throw new MdRuleException("The successor cannot be the location itself.");
        if (successor != null && !await db.Locations.AnyAsync(l => l.LocationCode == successor && l.LifecycleStatus != "Closed"))
            throw new MdRuleException($"Successor {successor} does not exist or is closed.");
        var children = await db.Locations.CountAsync(l => l.ParentLocationCode == code && l.LifecycleStatus != "Closed");
        if (children > 0 && successor == null)
            throw new MdRuleException($"{children} open location(s) have this one as parent - give a successor or move them first.");
        Audit.Change(db, "inf_location", code, "LifecycleStatus", row.LifecycleStatus, "Closed", reason, _me.Name);
        Audit.Change(db, "inf_location", code, "SuccessorLocationCode", row.SuccessorLocationCode, successor, reason, _me.Name);
        row.LifecycleStatus = "Closed";
        row.SuccessorLocationCode = successor;
        row.ModifiedBy = _me.Name;
        row.ChangeReason = Audit.Trunc("closed: " + reason, 400);
        await SaveOrExplainAsync(db);
    }

    public async Task ReopenAsync(string code, string status, string reason)
    {
        RequireOwner();
        if (string.IsNullOrWhiteSpace(reason)) throw new MdRuleException("Give a reason for reopening the location.");
        await using var db = await _dbf.CreateDbContextAsync();
        var row = await db.Locations.FirstAsync(l => l.LocationCode == code);
        if (row.CountryIso3 == null && row.OverheadLevel != "GEO_NODE")
            throw new MdRuleException("Set a country first - an open location needs one.");
        Audit.Change(db, "inf_location", code, "LifecycleStatus", row.LifecycleStatus, status, reason, _me.Name);
        row.LifecycleStatus = status;
        row.SuccessorLocationCode = null;
        row.ModifiedBy = _me.Name;
        row.ChangeReason = Audit.Trunc("reopened: " + reason, 400);
        await SaveOrExplainAsync(db);
    }

    /// <summary>Full row history (FOR SYSTEM_TIME ALL), newest first.</summary>
    public async Task<List<LocationVersion>> HistoryAsync(string code)
    {
        await using var db = await _dbf.CreateDbContextAsync();
        var rows = await db.Locations.TemporalAll().AsNoTracking().Where(l => l.LocationCode == code)
            .Select(l => new { Row = l, From = EF.Property<DateTime>(l, "ValidFrom"), To = EF.Property<DateTime>(l, "ValidTo") })
            .OrderByDescending(x => x.From).ToListAsync();
        return rows.Select(x => new LocationVersion { Row = x.Row, ValidFrom = x.From, ValidTo = x.To }).ToList();
    }

    // ---------------------------------------------------------------- divisions

    public async Task SaveDivisionAsync(LocationDivision d, bool isNew, string? reason)
    {
        RequireOwner();
        await using var db = await _dbf.CreateDbContextAsync();
        d.DivisionCode = Audit.Clean(d.DivisionCode)?.ToUpperInvariant() ?? throw new MdRuleException("Division code is required.");
        d.ReportsUnderDivisionCode = Audit.Clean(d.ReportsUnderDivisionCode)?.ToUpperInvariant() ?? d.DivisionCode;
        if (!Codes.CostSplitBasis.Contains(d.CostSplitBasis)) throw new MdRuleException("Pick a cost split basis.");
        if (d.ValidTo != null && d.ValidTo < d.ValidFrom) throw new MdRuleException("Valid to is before valid from.");
        var key = $"{d.LocationCode}|{d.DivisionCode}|{d.ValidFrom:yyyy-MM-dd}";
        if (isNew)
        {
            if (await db.Divisions.AnyAsync(x => x.LocationCode == d.LocationCode && x.DivisionCode == d.DivisionCode && x.ValidTo == null))
                throw new MdRuleException($"Division {d.DivisionCode} is already open on this location - end it first.");
            db.Divisions.Add(d);
            Audit.Change(db, "map_location_division", key, null, null, "added", reason, _me.Name);
        }
        else
        {
            var row = await db.Divisions.FirstAsync(x => x.LocationCode == d.LocationCode && x.DivisionCode == d.DivisionCode && x.ValidFrom == d.ValidFrom);
            var before = new LocationDivision { IsDefault = row.IsDefault, ReportsUnderDivisionCode = row.ReportsUnderDivisionCode, CostSplitBasis = row.CostSplitBasis,
                RevenueSystem = row.RevenueSystem, LocalSystemKey = row.LocalSystemKey, ValidTo = row.ValidTo, LocationCode = row.LocationCode, DivisionCode = row.DivisionCode, ValidFrom = row.ValidFrom };
            row.IsDefault = d.IsDefault;
            row.ReportsUnderDivisionCode = d.ReportsUnderDivisionCode;
            row.CostSplitBasis = d.CostSplitBasis;
            row.RevenueSystem = Audit.Clean(d.RevenueSystem);
            row.LocalSystemKey = Audit.Clean(d.LocalSystemKey);
            row.ValidTo = d.ValidTo;
            Audit.Diff(db, "map_location_division", key, before, row, reason, _me.Name);
            d = row;
        }
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        if (d.IsDefault && d.ValidTo != null && d.ValidTo < today) throw new MdRuleException("An ended division cannot be the default.");
        if (d.IsDefault)
        {
            // exactly one default division per location: the others lose the flag
            foreach (var other in await db.Divisions.Where(x => x.LocationCode == d.LocationCode && x.IsDefault
                         && !(x.DivisionCode == d.DivisionCode && x.ValidFrom == d.ValidFrom)).ToListAsync())
            {
                other.IsDefault = false;
                Audit.Change(db, "map_location_division", $"{other.LocationCode}|{other.DivisionCode}|{other.ValidFrom:yyyy-MM-dd}", "IsDefault", true, false, "default moved to " + d.DivisionCode, _me.Name);
            }
            var loc = await db.Locations.FirstAsync(l => l.LocationCode == d.LocationCode);
            if (loc.DefaultDivisionCode != d.DivisionCode)
            {
                Audit.Change(db, "inf_location", loc.LocationCode, "DefaultDivisionCode", loc.DefaultDivisionCode, d.DivisionCode, reason, _me.Name);
                loc.DefaultDivisionCode = d.DivisionCode;
                loc.ModifiedBy = _me.Name;
                loc.ChangeReason = "default division " + d.DivisionCode;
            }
        }
        await SaveOrExplainAsync(db);
        await CheckOneDefaultAsync(db, d.LocationCode);
        await RecomputeFlagsAsync(db, d.LocationCode);
    }

    private static async Task CheckOneDefaultAsync(MdDbContext db, string code)
    {
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var open = await db.Divisions.Where(x => x.LocationCode == code && (x.ValidTo == null || x.ValidTo >= today)).ToListAsync();
        if (open.Count > 0 && open.Count(x => x.IsDefault) != 1)
            throw new MdRuleException("Saved - but the location now has " + open.Count(x => x.IsDefault) + " default divisions. Mark exactly one as default.");
    }

    // ---------------------------------------------------------------- teams

    public async Task SaveTeamAsync(LocationTeam t, bool isNew, string? reason)
    {
        RequireOwner();
        await using var db = await _dbf.CreateDbContextAsync();
        if (!await db.Teams.AnyAsync(x => x.TeamCode == t.TeamCode)) throw new MdRuleException("Pick a team from the list.");
        if (t.ValidTo != null && t.ValidTo < t.ValidFrom) throw new MdRuleException("Valid to is before valid from.");
        var key = $"{t.LocationCode}|{t.TeamCode}|{t.ValidFrom:yyyy-MM-dd}";
        if (isNew)
        {
            if (await db.LocationTeams.AnyAsync(x => x.LocationCode == t.LocationCode && x.TeamCode == t.TeamCode && x.ValidTo == null))
                throw new MdRuleException($"Team {t.TeamCode} is already open on this location - end it first.");
            t.LegacySnumber = Audit.Clean(t.LegacySnumber);
            db.LocationTeams.Add(t);
            Audit.Change(db, "map_location_team", key, null, null, "added", reason, _me.Name);
        }
        else
        {
            var row = await db.LocationTeams.FirstAsync(x => x.LocationCode == t.LocationCode && x.TeamCode == t.TeamCode && x.ValidFrom == t.ValidFrom);
            Audit.Change(db, "map_location_team", key, "ValidTo", row.ValidTo, t.ValidTo, reason, _me.Name);
            if (row.IsPrimary != t.IsPrimary) Audit.Change(db, "map_location_team", key, "IsPrimary", row.IsPrimary, t.IsPrimary, reason, _me.Name);
            row.ValidTo = t.ValidTo;
            row.IsPrimary = t.IsPrimary;
        }
        await SaveOrExplainAsync(db);
        await RecomputeFlagsAsync(db, t.LocationCode);
    }

    // ---------------------------------------------------------------- aliases

    public async Task AddAliasAsync(LocationAlias a)
    {
        RequireOwner();
        await using var db = await _dbf.CreateDbContextAsync();
        a.Alias = Audit.Clean(a.Alias) ?? throw new MdRuleException("Alias is required.");
        a.Scope = Audit.Clean(a.Scope) ?? "GLOBAL";
        var norm = a.Alias.ToUpperInvariant();
        var clash = await db.Aliases.Where(x => x.AliasNorm == norm && x.Scope == a.Scope).Select(x => x.LocationCode).FirstOrDefaultAsync();
        if (clash != null)
            throw new MdRuleException(clash == a.LocationCode
                ? "This location already has that alias."
                : $"\"{a.Alias}\" is already an alias of {clash} in scope {a.Scope} - an alias must point at one location. Use a source scope if the meaning differs by system.");
        a.CreatedBy = _me.Name;
        a.SourceSystem = Audit.Clean(a.SourceSystem);
        a.Notes = Audit.Clean(a.Notes);
        db.Aliases.Add(a);
        Audit.Change(db, "map_location_alias", a.LocationCode, "Alias", null, $"{a.Alias} ({a.AliasType}, {a.Scope})", null, _me.Name);
        await SaveOrExplainAsync(db);
    }

    public async Task RemoveAliasAsync(int aliasId)
    {
        RequireOwner();
        await using var db = await _dbf.CreateDbContextAsync();
        var a = await db.Aliases.FirstAsync(x => x.AliasId == aliasId);
        db.Aliases.Remove(a);
        Audit.Change(db, "map_location_alias", a.LocationCode, "Alias", $"{a.Alias} ({a.AliasType}, {a.Scope})", null, "removed", _me.Name);
        await SaveOrExplainAsync(db);
    }

    // ---------------------------------------------------------------- helpers

    private async Task RecomputeFlagsAsync(MdDbContext db, string code)
    {
        var by = _me.Name;
        await db.Database.ExecuteSqlInterpolatedAsync($"EXEC md.usp_recompute_location_flags @location_code = {code}, @by = {by}");
    }

    internal static async Task SaveOrExplainAsync(MdDbContext db)
    {
        try { await db.SaveChangesAsync(); }
        catch (DbUpdateException ex) when (ex.GetBaseException() is SqlException sql)
        {
            var m = sql.Message;
            throw new MdRuleException(
                m.Contains("CK_md_loc_country") ? "Country is required (except for a Geo-node overhead pool or a Closed location)." :
                m.Contains("CK_md_loc_overhead_level") ? "Overhead level: required for OVERHEAD / VIRTUAL, empty for every other class." :
                m.Contains("UQ_md_alias_norm") ? "That alias already points at another location in the same scope." :
                m.Contains("UX_md_mls_primary") ? "There is already a primary row for this source, location and business line." :
                m.Contains("CK_md_mls_resolved") ? "An approved location-level row needs a location." :
                m.Contains("FOREIGN KEY") ? "A code on the form is not in its reference list: " + m :
                "Not saved: " + m);
        }
    }

    private static Location Copy(Location l) => (Location)typeof(Location).GetMethod("MemberwiseClone",
        System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.Invoke(l, null)!;
}
