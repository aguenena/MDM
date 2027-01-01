using System.Security.Claims;
using Md.Web.Data;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.EntityFrameworkCore;

namespace Md.Web.Security;

/// <summary>
/// The signed-in MD user for this circuit: md.app_user row and roles. Sign-in comes from Entra ID;
/// roles live in MD (Users page). Unknown users are added on first sign-in with no role ("access pending").
///
/// Permission model (app_context.md §8 - steward per source, global owner for the master record):
///   SYSADMIN  everything incl. users       OWNER   golden record, geography, reference data, approves any source
///   STEWARD   crosswalk of the source groups in scope ('*' = all)      VIEWER  read only
/// </summary>
public class CurrentUser
{
    private readonly IDbContextFactory<MdDbContext> _dbf;
    private readonly AuthenticationStateProvider? _auth;
    private readonly IHttpContextAccessor? _http;
    private Task? _loading;

    public CurrentUser(IDbContextFactory<MdDbContext> dbf, IServiceProvider sp)
    {
        _dbf = dbf;
        _auth = sp.GetService<AuthenticationStateProvider>();
        _http = sp.GetService<IHttpContextAccessor>();
    }

    public static readonly string AppVersion = (typeof(CurrentUser).Assembly
        .GetCustomAttributes(typeof(System.Reflection.AssemblyInformationalVersionAttribute), false)
        .OfType<System.Reflection.AssemblyInformationalVersionAttribute>().FirstOrDefault()?.InformationalVersion ?? "1.0.0").Split('+')[0];

    public bool IsAuthenticated { get; private set; }
    public int UserId { get; private set; }
    public string Email { get; private set; } = "";
    public string Name { get; private set; } = "";
    public List<AppUserRole> RoleRows { get; private set; } = new();
    public HashSet<string> Roles { get; private set; } = new();
    /// <summary>Source groups a steward covers; contains "*" for all.</summary>
    public HashSet<string> StewardScopes { get; private set; } = new(StringComparer.OrdinalIgnoreCase);

    public bool HasAccess => IsAuthenticated && Roles.Count > 0;
    public bool IsSystemAdmin => Roles.Contains(Codes.Roles.SysAdmin);
    public bool IsOwner => IsSystemAdmin || Roles.Contains(Codes.Roles.Owner);
    public bool IsSteward => Roles.Contains(Codes.Roles.Steward);

    public bool CanEditLocations => IsOwner;
    public bool CanEditReference => IsOwner;
    public bool CanManageUsers => IsSystemAdmin;
    /// <summary>Works the crosswalk at all (sees the bulk actions).</summary>
    public bool CanReviewAny => IsOwner || IsSteward;
    /// <summary>Approve / reject / assign rows of a source with this source_group.</summary>
    public bool CanReview(string? sourceGroup) =>
        IsOwner || (IsSteward && (StewardScopes.Contains("*") || (sourceGroup != null && StewardScopes.Contains(sourceGroup))));

    public string Initials => string.Concat(Name.Split(' ', StringSplitOptions.RemoveEmptyEntries).Take(2).Select(p => char.ToUpperInvariant(p[0])));
    public string RoleText => Roles.Count == 0 ? "No role yet"
        : string.Join(", ", Codes.Roles.All.Where(Roles.Contains).Select(r =>
            r == Codes.Roles.Steward && !StewardScopes.Contains("*") ? "Steward (" + string.Join(", ", StewardScopes) + ")" : Codes.Roles.Label(r)));

    public Task EnsureAsync() => _loading ??= LoadFromCircuitAsync();

    private async Task LoadFromCircuitAsync()
    {
        if (_auth == null) return;
        var state = await _auth.GetAuthenticationStateAsync();
        await LoadAsync(state.User);
    }

    /// <summary>For plain HTTP requests (export endpoints).</summary>
    public Task EnsureAsync(ClaimsPrincipal principal) => _loading ??= LoadAsync(principal);

    private async Task LoadAsync(ClaimsPrincipal principal)
    {
        if (principal.Identity?.IsAuthenticated != true) return;
        var email = EmailOf(principal);
        if (string.IsNullOrWhiteSpace(email)) return;
        IsAuthenticated = true;

        await using var db = await _dbf.CreateDbContextAsync();
        var user = await db.Users.Include(u => u.Roles).FirstOrDefaultAsync(u => u.Email == email);
        var oid = principal.FindFirst("http://schemas.microsoft.com/identity/claims/objectidentifier")?.Value
                  ?? principal.FindFirst("oid")?.Value;
        if (user == null)
        {
            user = new AppUser
            {
                Email = email,
                DisplayName = principal.FindFirst("name")?.Value ?? principal.Identity?.Name ?? email,
                EntraObjectId = Guid.TryParse(oid, out var g) ? g : null,
                IsActive = true,
                CreatedBy = "sign-in"
            };
            db.Users.Add(user);
        }
        else if (user.EntraObjectId == null && Guid.TryParse(oid, out var g2)) user.EntraObjectId = g2;

        // The sign-in log itself is written by AmSpec.Web.Shared (md.log_sign_in: SIGN_IN from Entra, SESSION from page loads);
        // here only the user's last-seen stamp is kept (1 Jan 2027, replaces the md.app_login_log write).
        user.LastSignInUtc = DateTime.UtcNow;
        await db.SaveChangesAsync();

        UserId = user.UserId;
        Email = user.Email;
        Name = user.DisplayName;
        if (!user.IsActive) return;
        RoleRows = user.Roles.ToList();
        Roles = RoleRows.Select(r => r.RoleCode).ToHashSet();
        foreach (var r in RoleRows.Where(r => r.RoleCode == Codes.Roles.Steward)) StewardScopes.Add(r.Scope);
    }

    private static string? EmailOf(ClaimsPrincipal p) =>
        (p.FindFirst("preferred_username")?.Value ?? p.FindFirst(ClaimTypes.Email)?.Value ?? p.FindFirst(ClaimTypes.Upn)?.Value ?? p.Identity?.Name)
        ?.Trim().ToLowerInvariant();

}
