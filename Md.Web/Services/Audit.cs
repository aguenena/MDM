using Md.Web.Data;

namespace Md.Web.Services;

/// <summary>Field-level change log (md.app_change_log). md.inf_location also keeps full row history (system versioning).</summary>
public static class Audit
{
    public static void Change(MdDbContext db, string entity, string key, string? field, object? oldValue, object? newValue, string? reason, string by)
    {
        db.ChangeLogs.Add(new ChangeLog
        {
            Entity = entity,
            EntityKey = Trunc(key, 100)!,
            FieldName = Trunc(field, 60),
            OldValue = Trunc(Fmt(oldValue), 1000),
            NewValue = Trunc(Fmt(newValue), 1000),
            Reason = Trunc(reason, 400),
            ChangedBy = Trunc(by, 200)!,
            ChangedUtc = DateTime.UtcNow
        });
    }

    /// <summary>Logs every simple property that differs between two copies of an entity.</summary>
    public static int Diff<T>(MdDbContext db, string entity, string key, T before, T after, string? reason, string by, params string[] skip)
    {
        var n = 0;
        foreach (var p in typeof(T).GetProperties().Where(p => p.CanRead && p.CanWrite && !skip.Contains(p.Name) && IsSimple(p.PropertyType)))
        {
            var a = p.GetValue(before);
            var b = p.GetValue(after);
            if (Equals(Norm(a), Norm(b))) continue;
            Change(db, entity, key, p.Name, a, b, reason, by);
            n++;
        }
        return n;
    }

    private static object? Norm(object? v) => v is string s ? (string.IsNullOrWhiteSpace(s) ? null : s.Trim()) : v;

    private static bool IsSimple(Type t)
    {
        t = Nullable.GetUnderlyingType(t) ?? t;
        return t.IsPrimitive || t == typeof(string) || t == typeof(decimal) || t == typeof(DateTime) || t == typeof(DateOnly) || t == typeof(Guid);
    }

    public static string? Fmt(object? v) => v switch
    {
        null => null,
        DateOnly d => d.ToString("yyyy-MM-dd"),
        DateTime t => t.ToString("yyyy-MM-dd HH:mm"),
        bool b => b ? "Yes" : "No",
        _ => v.ToString()
    };

    public static string? Trunc(string? s, int max) => s == null ? null : s.Length <= max ? s : s[..max];

    /// <summary>Trimmed text, or null when empty.</summary>
    public static string? Clean(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();
}
