using Md.Web.Data;
using Md.Web.Security;
using Microsoft.EntityFrameworkCore;

namespace Md.Web.Services;

/// <summary>Users and roles (System Administrator only).</summary>
public class AdminService
{
    private readonly IDbContextFactory<MdDbContext> _dbf;
    private readonly CurrentUser _me;

    public AdminService(IDbContextFactory<MdDbContext> dbf, CurrentUser me)
    {
        _dbf = dbf;
        _me = me;
    }

    private void Require()
    {
        if (!_me.CanManageUsers) throw new MdRuleException("Only the System Administrator manages users.");
    }

    public async Task<int> AddUserAsync(string email, string name)
    {
        Require();
        email = (Audit.Clean(email) ?? throw new MdRuleException("E-mail is required.")).ToLowerInvariant();
        if (!email.Contains('@')) throw new MdRuleException("Enter a full e-mail address.");
        await using var db = await _dbf.CreateDbContextAsync();
        if (await db.Users.AnyAsync(u => u.Email == email)) throw new MdRuleException($"{email} is already a user.");
        var u = new AppUser { Email = email, DisplayName = Audit.Clean(name) ?? email.Split('@')[0], CreatedBy = _me.Name };
        db.Users.Add(u);
        Audit.Change(db, "app_user", email, null, null, "added", null, _me.Name);
        await db.SaveChangesAsync();
        return u.UserId;
    }

    public async Task GrantAsync(int userId, string role, string? scope)
    {
        Require();
        if (!Codes.Roles.All.Contains(role)) throw new MdRuleException("Pick a role.");
        scope = role == Codes.Roles.Steward ? Audit.Clean(scope) ?? "*" : "*";
        await using var db = await _dbf.CreateDbContextAsync();
        var u = await db.Users.FirstAsync(x => x.UserId == userId);
        if (await db.UserRoles.AnyAsync(r => r.UserId == userId && r.RoleCode == role && r.Scope == scope)) return;
        db.UserRoles.Add(new AppUserRole { UserId = userId, RoleCode = role, Scope = scope, GrantedBy = _me.Name });
        Audit.Change(db, "app_user_role", u.Email, role, null, scope, null, _me.Name);
        await db.SaveChangesAsync();
    }

    public async Task RevokeAsync(int userId, string role, string scope)
    {
        Require();
        await using var db = await _dbf.CreateDbContextAsync();
        if (userId == _me.UserId && role == Codes.Roles.SysAdmin) throw new MdRuleException("You cannot remove your own System Administrator role.");
        var r = await db.UserRoles.FirstOrDefaultAsync(x => x.UserId == userId && x.RoleCode == role && x.Scope == scope);
        if (r == null) return;
        var email = await db.Users.Where(u => u.UserId == userId).Select(u => u.Email).FirstAsync();
        db.UserRoles.Remove(r);
        Audit.Change(db, "app_user_role", email, role, scope, null, "revoked", _me.Name);
        await db.SaveChangesAsync();
    }

    public async Task SetActiveAsync(int userId, bool active)
    {
        Require();
        if (userId == _me.UserId && !active) throw new MdRuleException("You cannot disable yourself.");
        await using var db = await _dbf.CreateDbContextAsync();
        var u = await db.Users.FirstAsync(x => x.UserId == userId);
        Audit.Change(db, "app_user", u.Email, "IsActive", u.IsActive, active, null, _me.Name);
        u.IsActive = active;
        await db.SaveChangesAsync();
    }
}
