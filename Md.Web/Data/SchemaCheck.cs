using Microsoft.EntityFrameworkCore;

namespace Md.Web.Data;

/// <summary>
/// Startup check: stops the app with a clear message when a script in C:\Amr\SW\MDM\sql has not been run
/// (instead of an SQL error on the first page that needs the object).
/// </summary>
public static class SchemaCheck
{
    private static readonly (string Sql, string What)[] Checks =
    {
        ("SELECT COUNT(*) AS [Value] FROM sys.tables WHERE object_id = OBJECT_ID('md.inf_location') AND temporal_type = 2", "md.inf_location system versioning"),
        ("SELECT COUNT(*) AS [Value] FROM sys.sequences WHERE object_id = OBJECT_ID('md.seq_location_code')", "md.seq_location_code"),
        ("SELECT CASE WHEN COL_LENGTH('md.map_location_source','assigned_to') IS NULL THEN 0 ELSE 1 END AS [Value]", "md.map_location_source review columns"),
        ("SELECT CASE WHEN OBJECT_ID('md.map_location_alias') IS NULL THEN 0 ELSE 1 END AS [Value]", "md.map_location_alias"),
        ("SELECT CASE WHEN OBJECT_ID('md.app_user_role') IS NULL THEN 0 ELSE 1 END AS [Value]", "md.app_user / md.app_user_role"),
        ("SELECT CASE WHEN OBJECT_ID('md.app_change_log') IS NULL THEN 0 ELSE 1 END AS [Value]", "md.app_change_log"),
        ("SELECT CASE WHEN OBJECT_ID('md.usp_recompute_location_flags') IS NULL THEN 0 ELSE 1 END AS [Value]", "md.usp_recompute_location_flags"),
    };

    public static async Task RunAsync(IServiceProvider services, ILogger log)
    {
        using var scope = services.CreateScope();
        var dbf = scope.ServiceProvider.GetRequiredService<IDbContextFactory<MdDbContext>>();
        await using var db = await dbf.CreateDbContextAsync();
        var missing = new List<string>();
        foreach (var (sql, what) in Checks)
        {
            var n = (await db.Database.SqlQueryRaw<int>(sql).ToListAsync()).FirstOrDefault();
            if (n == 0) missing.Add(what);
        }
        if (missing.Count > 0)
            throw new InvalidOperationException(
                "AmspecMDM is missing: " + string.Join(", ", missing) +
                ". Run C:\\Amr\\SW\\MDM\\sql\\001_md_app_foundation.sql first.");
        log.LogInformation("MD schema check passed.");
    }
}
