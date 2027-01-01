using Md.Web.Data;
using Md.Web.Security;
using Microsoft.EntityFrameworkCore;

namespace Md.Web.Services;

/// <summary>
/// The crosswalk review queue on md.map_location_source.
/// Approval is a person: every approval stamps approved_by / approved_utc. An APPROVED row with no approved_by was set by the
/// generator and still counts as "to confirm". Stewards work only the source groups in their scope; the owner works all.
/// </summary>
public class CrosswalkService
{
    private readonly IDbContextFactory<MdDbContext> _dbf;
    private readonly CurrentUser _me;
    private readonly SourceCatalog _catalog;

    public CrosswalkService(IDbContextFactory<MdDbContext> dbf, CurrentUser me, SourceCatalog catalog)
    {
        _dbf = dbf;
        _me = me;
        _catalog = catalog;
    }

    public sealed record BulkResult(int Done, List<string> Skipped)
    {
        public string Text(string verb) => Skipped.Count == 0 ? $"{Done} row(s) {verb}."
            : $"{Done} row(s) {verb}; {Skipped.Count} skipped: " + string.Join("; ", Skipped.Take(5)) + (Skipped.Count > 5 ? " …" : "");
    }

    private async Task<(MdDbContext Db, List<LocationSource> Rows, Dictionary<string, string?> Groups)> OpenAsync(IEnumerable<int> ids)
    {
        var list = ids.Distinct().ToList();
        if (list.Count == 0) throw new MdRuleException("Tick at least one row.");
        var db = await _dbf.CreateDbContextAsync();
        var rows = await db.Sources.Where(s => list.Contains(s.MapSk)).ToListAsync();
        var groups = await db.SourceSystems.ToDictionaryAsync(s => s.SourceCode, s => s.SourceGroup);
        return (db, rows, groups);
    }

    private bool Allowed(LocationSource r, Dictionary<string, string?> groups) => _me.CanReview(groups.GetValueOrDefault(r.SourceSystem));

    public async Task<BulkResult> ApproveAsync(IEnumerable<int> ids, string? note)
    {
        var (db, rows, groups) = await OpenAsync(ids);
        await using var _ = db;
        var skipped = new List<string>();
        var done = 0;
        var now = DateTime.UtcNow;
        foreach (var r in rows)
        {
            if (!Allowed(r, groups)) { skipped.Add($"#{r.MapSk} {r.SourceSystem} not in your scope"); continue; }
            if (r.TargetLevel == "LOCATION" && r.LocationCode == null) { skipped.Add($"#{r.MapSk} has no location"); continue; }
            if (r.IsPrimary && r.LocationCode != null && await db.Sources.AnyAsync(x => x.MapSk != r.MapSk && x.IsPrimary && x.SourceSystem == r.SourceSystem
                    && x.LocationCode == r.LocationCode && x.BusinessLine == r.BusinessLine))
            { skipped.Add($"#{r.MapSk} second primary row for {r.LocationCode}"); continue; }
            Audit.Change(db, "map_location_source", r.MapSk.ToString(), "Status", r.Status + (r.ApprovedBy == null ? "" : " by " + r.ApprovedBy), "APPROVED", note, _me.Name);
            r.Status = "APPROVED";
            r.ApprovedBy = _me.Name;
            r.ApprovedUtc = now;
            r.ReviewedBy = _me.Name;
            r.ReviewedUtc = now;
            r.ReviewReason = Audit.Trunc(Audit.Clean(note), 800);
            if (r.Confidence == "UNKNOWN") r.Confidence = "HIGH";   // a person looked at it
            done++;
        }
        await LocationService.SaveOrExplainAsync(db);
        return new BulkResult(done, skipped);
    }

    /// <summary>REJECTED, OUT_OF_SCOPE, UNIT_NO_LOCATION or back to TO_REVIEW / UNMAPPED. Reject and out-of-scope need a reason.</summary>
    public async Task<BulkResult> SetStatusAsync(IEnumerable<int> ids, string status, string? reason)
    {
        if (!Codes.Xref.Status.Contains(status) || status == "APPROVED") throw new MdRuleException("Use Approve for approvals.");
        if (Codes.Xref.NeedsReason.Contains(status) && string.IsNullOrWhiteSpace(reason))
            throw new MdRuleException("Give a reason - it is kept on the row and in the change log.");
        var (db, rows, groups) = await OpenAsync(ids);
        await using var _ = db;
        var skipped = new List<string>();
        var done = 0;
        var now = DateTime.UtcNow;
        foreach (var r in rows)
        {
            if (!Allowed(r, groups)) { skipped.Add($"#{r.MapSk} {r.SourceSystem} not in your scope"); continue; }
            Audit.Change(db, "map_location_source", r.MapSk.ToString(), "Status", r.Status, status, reason, _me.Name);
            r.Status = status;
            r.ApprovedBy = null;
            r.ApprovedUtc = null;
            r.ReviewedBy = _me.Name;
            r.ReviewedUtc = now;
            r.ReviewReason = Audit.Trunc(Audit.Clean(reason), 800);
            done++;
        }
        await LocationService.SaveOrExplainAsync(db);
        return new BulkResult(done, skipped);
    }

    public async Task<BulkResult> AssignAsync(IEnumerable<int> ids, string? assignee)
    {
        var (db, rows, groups) = await OpenAsync(ids);
        await using var _ = db;
        var skipped = new List<string>();
        var done = 0;
        assignee = Audit.Clean(assignee);
        foreach (var r in rows)
        {
            if (!Allowed(r, groups)) { skipped.Add($"#{r.MapSk} {r.SourceSystem} not in your scope"); continue; }
            if (r.AssignedTo == assignee) continue;
            Audit.Change(db, "map_location_source", r.MapSk.ToString(), "AssignedTo", r.AssignedTo, assignee, null, _me.Name);
            r.AssignedTo = assignee;
            r.AssignedUtc = assignee == null ? null : DateTime.UtcNow;
            done++;
        }
        await LocationService.SaveOrExplainAsync(db);
        return new BulkResult(done, skipped);
    }

    /// <summary>Steward picks the target of one row (match_method MANUAL). The row stays / goes to TO_REVIEW unless approved in the same step.</summary>
    public async Task SetTargetAsync(int mapSk, string? locationCode, string businessLine, bool isPrimary, string? note, bool approve)
    {
        await using var db = await _dbf.CreateDbContextAsync();
        var groups = await db.SourceSystems.ToDictionaryAsync(s => s.SourceCode, s => s.SourceGroup);
        var r = await db.Sources.FirstAsync(s => s.MapSk == mapSk);
        if (!Allowed(r, groups)) throw new MdRuleException($"{r.SourceSystem} is not in your steward scope.");
        locationCode = Audit.Clean(locationCode);
        if (locationCode != null && !await db.Locations.AnyAsync(l => l.LocationCode == locationCode))
            throw new MdRuleException($"{locationCode} is not a location.");
        if (!Codes.Xref.BusinessLine.Contains(businessLine)) throw new MdRuleException("Pick a business line.");
        var key = r.MapSk.ToString();
        if (r.LocationCode != locationCode)
        {
            Audit.Change(db, "map_location_source", key, "LocationCode", r.LocationCode, locationCode, note, _me.Name);
            r.LocationCode = locationCode;
            // keep the legacy code in step so downstream joins on it still work
            r.LegacyLocationCode = locationCode == null ? null
                : await db.Locations.Where(l => l.LocationCode == locationCode).Select(l => l.LegacyLocationCode).FirstOrDefaultAsync();
            r.MatchMethod = "MANUAL";
            r.MatchNote = Audit.Trunc("set by " + _me.Name, 800);
        }
        if (r.BusinessLine != businessLine) Audit.Change(db, "map_location_source", key, "BusinessLine", r.BusinessLine, businessLine, note, _me.Name);
        if (r.IsPrimary != isPrimary) Audit.Change(db, "map_location_source", key, "IsPrimary", r.IsPrimary, isPrimary, note, _me.Name);
        r.BusinessLine = businessLine;
        r.IsPrimary = isPrimary;
        r.ReviewedBy = _me.Name;
        r.ReviewedUtc = DateTime.UtcNow;
        if (Audit.Clean(note) != null) r.ReviewReason = Audit.Trunc(note, 800);
        if (approve)
        {
            if (r.TargetLevel == "LOCATION" && r.LocationCode == null) throw new MdRuleException("Pick a location before approving.");
            Audit.Change(db, "map_location_source", key, "Status", r.Status, "APPROVED", note, _me.Name);
            r.Status = "APPROVED";
            r.ApprovedBy = _me.Name;
            r.ApprovedUtc = DateTime.UtcNow;
            r.Confidence = "HIGH";
        }
        else if (r.Status is "APPROVED" or "UNMAPPED")
        {
            if (r.Status != (locationCode == null ? "UNMAPPED" : "TO_REVIEW"))
                Audit.Change(db, "map_location_source", key, "Status", r.Status, locationCode == null ? "UNMAPPED" : "TO_REVIEW", "target changed", _me.Name);
            r.Status = locationCode == null ? "UNMAPPED" : "TO_REVIEW";
            r.ApprovedBy = null;
            r.ApprovedUtc = null;
        }
        await LocationService.SaveOrExplainAsync(db);
    }

    // ---------------------------------------------------------------- location page: edit the mapping of one location

    /// <summary>
    /// One value of a source system for the value drop-down: from the source's own table in AmspecMDM (InSource) and/or
    /// an existing crosswalk row (MapSk). A value with no MapSk gets a new crosswalk row when it is picked.
    /// </summary>
    public sealed record SourceValue(int? MapSk, string Value, string? Key, int? SourceId, string? LocationCode, string? Status,
                                     string BusinessLine, bool InSource, string? Object, string? Detail);

    /// <summary>Values of a source: live from AmspecMDM where the source lives there, merged with its crosswalk rows.</summary>
    public async Task<(List<SourceValue> Values, string? LiveFrom)> SourceValuesAsync(string sourceSystem)
    {
        await using var db = await _dbf.CreateDbContextAsync();
        var rows = await db.Sources.AsNoTracking().Where(s => s.SourceSystem == sourceSystem && s.TargetLevel == "LOCATION").ToListAsync();
        var def = SourceCatalog.For(sourceSystem);
        var list = new List<SourceValue>();
        var used = new HashSet<int>();
        if (def != null && def.TargetLevel == "LOCATION")
        {
            var byKey = rows.Where(r => r.SourceKey != null).ToLookup(r => r.SourceKey!.Trim(), StringComparer.OrdinalIgnoreCase);
            var byVal = rows.Where(r => r.SourceValue != null).ToLookup(r => r.SourceValue!.Trim(), StringComparer.OrdinalIgnoreCase);
            foreach (var c in await _catalog.ValuesAsync(sourceSystem))
            {
                // existing crosswalk rows for this value: on source_key first, else on the value text (one value can be mapped per business line)
                var hits = byKey[c.Key].ToList();
                if (hits.Count == 0) hits = byVal[c.Value].Where(r => !used.Contains(r.MapSk)).ToList();
                if (hits.Count == 0)
                {
                    list.Add(new SourceValue(null, c.Value, c.Key, c.Id, null, null, "ALL", true, c.Obj ?? def.Object, c.Detail));
                    continue;
                }
                foreach (var r in hits)
                {
                    used.Add(r.MapSk);
                    list.Add(new SourceValue(r.MapSk, r.SourceValue ?? c.Value, r.SourceKey, r.SourceId, r.LocationCode, r.Status, r.BusinessLine, true, r.SourceObject, c.Detail));
                }
            }
        }
        // crosswalk rows whose value is not (or no longer) in the source table - or every row when the source is not in AmspecMDM
        foreach (var r in rows.Where(r => !used.Contains(r.MapSk)))
            list.Add(new SourceValue(r.MapSk, r.SourceValue ?? r.SourceKey ?? "(no value)", r.SourceKey, r.SourceId, r.LocationCode, r.Status, r.BusinessLine,
                                     false, r.SourceObject, null));
        return (list.OrderBy(v => v.Value, StringComparer.OrdinalIgnoreCase).ToList(),
                def != null && def.TargetLevel == "LOCATION" ? def.Label : null);
    }

    /// <summary>
    /// Maps the source value <paramref name="pick"/> (an existing crosswalk row, or a new one for a value of the live source) to <paramref name="locationCode"/>. When it replaces another row of the
    /// location (<paramref name="replaceMapSk"/>), that row is released: no location, status UNMAPPED, with the reason.
    /// A value that pointed at another location is moved here (the change log keeps where it came from).
    /// </summary>
    public async Task MapToLocationAsync(string locationCode, string sourceSystem, SourceValue pick, int? replaceMapSk, string businessLine, bool isPrimary,
                                         string status, string? reason)
    {
        await using var db = await _dbf.CreateDbContextAsync();
        var groups = await db.SourceSystems.ToDictionaryAsync(s => s.SourceCode, s => s.SourceGroup);
        if (!_me.CanReview(groups.GetValueOrDefault(sourceSystem))) throw new MdRuleException($"{sourceSystem} is not in your steward scope.");
        LocationSource row;
        var isNew = pick.MapSk == null;   // decided before Add: SQL Server gives a new row a temporary key at once
        if (pick.MapSk != null)
            row = await db.Sources.FirstOrDefaultAsync(s => s.MapSk == pick.MapSk) ?? throw new MdRuleException("That crosswalk row no longer exists - reopen the dialog.");
        else
        {
            // a value of the source table with no crosswalk row yet: create it (one row per value x business line)
            var dup = await db.Sources.AnyAsync(s => s.SourceSystem == sourceSystem && s.SourceKey == pick.Key && s.BusinessLine == businessLine);
            if (dup) throw new MdRuleException("A crosswalk row for that value was added meanwhile - reopen the dialog.");
            row = new LocationSource
            {
                SourceSystem = sourceSystem,
                SourceObject = Audit.Trunc(pick.Object ?? sourceSystem, 400)!,
                SourceKey = Audit.Trunc(pick.Key ?? pick.Value, 400),
                SourceValue = Audit.Trunc(pick.Value, 400),
                SourceId = pick.SourceId,
                BusinessLine = businessLine,
                TargetLevel = "LOCATION",
                MatchMethod = "MANUAL",
                Confidence = "HIGH",
                Status = "TO_REVIEW",
                ValidFrom = DateOnly.FromDateTime(DateTime.UtcNow),
                Evidence = Audit.Trunc(pick.Detail, 2000),
                Notes = "added from the live source on the location page"
            };
            db.Sources.Add(row);
        }
        if (row.SourceSystem != sourceSystem) throw new MdRuleException("The value must come from the chosen source system.");
        if (!Codes.Xref.BusinessLine.Contains(businessLine)) throw new MdRuleException("Pick a business line.");
        if (status is not ("APPROVED" or "TO_REVIEW")) throw new MdRuleException("Status must be Approved or To review.");
        var loc = await db.Locations.FirstOrDefaultAsync(l => l.LocationCode == locationCode) ?? throw new MdRuleException($"{locationCode} does not exist.");
        var now = DateTime.UtcNow;
        var why = Audit.Clean(reason);

        if (replaceMapSk != null && (isNew || replaceMapSk != row.MapSk))
        {
            var old = await db.Sources.FirstAsync(s => s.MapSk == replaceMapSk);
            if (old.SourceSystem != row.SourceSystem) throw new MdRuleException("The new value must come from the same source system.");
            if (old.IsPrimary) isPrimary = true;   // the replacement keeps the primary flag
            Release(db, old, $"replaced by {(isNew ? "a new row" : "#" + row.MapSk)} ({row.SourceValue ?? row.SourceKey})" + (why == null ? "" : ": " + why), now);
        }

        var key = isNew ? "new" : row.MapSk.ToString();   // a new row gets its map_sk on save; the log entries are re-keyed below
        if (row.LocationCode != locationCode)
        {
            Audit.Change(db, "map_location_source", key, "LocationCode", row.LocationCode, locationCode,
                         (row.LocationCode == null ? "mapped" : "moved from " + row.LocationCode) + (why == null ? "" : ": " + why), _me.Name);
            row.LocationCode = locationCode;
            row.LegacyLocationCode = loc.LegacyLocationCode;
            row.MatchMethod = "MANUAL";
            row.MatchNote = Audit.Trunc("set on the location page by " + _me.Name, 800);
        }
        if (row.BusinessLine != businessLine) Audit.Change(db, "map_location_source", key, "BusinessLine", row.BusinessLine, businessLine, why, _me.Name);
        row.BusinessLine = businessLine;

        if (isPrimary)
        {
            // one primary row per source x location x business line: the others lose the flag
            var rowSk = isNew ? -1 : row.MapSk;
            foreach (var p in await db.Sources.Where(s => s.MapSk != rowSk && s.MapSk != replaceMapSk && s.IsPrimary && s.SourceSystem == row.SourceSystem
                                                          && s.LocationCode == locationCode && s.BusinessLine == businessLine).ToListAsync())
            {
                p.IsPrimary = false;
                Audit.Change(db, "map_location_source", p.MapSk.ToString(), "IsPrimary", true, false, $"primary moved to {(isNew ? row.SourceValue : "#" + row.MapSk)}", _me.Name);
            }
        }
        if (row.IsPrimary != isPrimary) Audit.Change(db, "map_location_source", key, "IsPrimary", row.IsPrimary, isPrimary, why, _me.Name);
        row.IsPrimary = isPrimary;

        if (row.Status != status || (status == "APPROVED" && row.ApprovedBy == null))
            Audit.Change(db, "map_location_source", key, "Status", row.Status + (row.Status == "APPROVED" && row.ApprovedBy == null ? " (generator)" : ""), status, why, _me.Name);
        row.Status = status;
        if (status == "APPROVED")
        {
            row.ApprovedBy = _me.Name;
            row.ApprovedUtc = now;
            row.Confidence = "HIGH";
        }
        else
        {
            row.ApprovedBy = null;
            row.ApprovedUtc = null;
        }
        row.ReviewedBy = _me.Name;
        row.ReviewedUtc = now;
        if (why != null) row.ReviewReason = Audit.Trunc(why, 800);
        if (isNew) Audit.Change(db, "map_location_source", key, null, null, $"{row.SourceSystem}: {row.SourceValue}", "new crosswalk row from the live source", _me.Name);
        await LocationService.SaveOrExplainAsync(db);
        if (isNew)
        {
            foreach (var c in db.ChangeTracker.Entries<ChangeLog>().Select(e => e.Entity).Where(c => c.EntityKey == "new")) c.EntityKey = row.MapSk.ToString();
            await db.SaveChangesAsync();
        }
    }

    /// <summary>Takes a source value off the location (no delete: the row stays, UNMAPPED, with the reason).</summary>
    public async Task UnmapAsync(int mapSk, string? reason)
    {
        if (string.IsNullOrWhiteSpace(reason)) throw new MdRuleException("Give a reason - it is kept on the row and in the change log.");
        await using var db = await _dbf.CreateDbContextAsync();
        var groups = await db.SourceSystems.ToDictionaryAsync(s => s.SourceCode, s => s.SourceGroup);
        var row = await db.Sources.FirstAsync(s => s.MapSk == mapSk);
        if (!Allowed(row, groups)) throw new MdRuleException($"{row.SourceSystem} is not in your steward scope.");
        Release(db, row, reason!.Trim(), DateTime.UtcNow);
        await LocationService.SaveOrExplainAsync(db);
    }

    private void Release(MdDbContext db, LocationSource r, string reason, DateTime now)
    {
        var key = r.MapSk.ToString();
        Audit.Change(db, "map_location_source", key, "LocationCode", r.LocationCode, null, reason, _me.Name);
        if (r.Status != "UNMAPPED") Audit.Change(db, "map_location_source", key, "Status", r.Status, "UNMAPPED", reason, _me.Name);
        r.LocationCode = null;
        r.LegacyLocationCode = null;
        r.IsPrimary = false;
        r.Status = "UNMAPPED";
        r.ApprovedBy = null;
        r.ApprovedUtc = null;
        r.MatchMethod = "MANUAL";
        r.ReviewedBy = _me.Name;
        r.ReviewedUtc = now;
        r.ReviewReason = Audit.Trunc(reason, 800);
    }
}
