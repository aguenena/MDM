using AmSpec.Web.Shared;
using AmSpec.Web.Shared.Auth;
using AmSpec.Web.Shared.Components;
using AmSpec.Web.Shared.Hosting;
using AmSpec.Web.Shared.Operations;
using Md.Web.Components;
using Md.Web.Data;
using Md.Web.Security;
using Md.Web.Services;
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);

// ---- AmSpec.Web.Shared (1 Jan 2027, first consumer): culture en-US (#18), no Server header (#5 a), optional Key Vault (#7),
// managed-identity credential, AppInfo, Data Protection keys in Blob (#19), Application Insights (#20). Same config keys as before.
builder.AddAmSpecShared("md-web", "MDM", o =>
{
    o.UiCulture = "en-US";                                                        // US formats everywhere (dates yyyy-MM-dd)
    o.ContentSecurityPolicy = "frame-ancestors 'none'; base-uri 'self'; object-src 'none'";   // MD is never framed
    o.PermissionsPolicy = "camera=(), microphone=(), geolocation=(), payment=()";
});

// ---------------------------------------------------------------- data: AmspecMDM, schema md
var cs = builder.Configuration.GetConnectionString("Md")
         ?? throw new InvalidOperationException("Connection string 'Md' is missing (appsettings / user secrets / container app).");
builder.Services.AddDbContextFactory<MdDbContext>(o =>
    o.UseSqlServer(cs, sql => sql.EnableRetryOnFailure(3).CommandTimeout(60)));

// ---- sign-in (#1 guard, #3 cookie, #17 API 401/403): Entra when AzureAd:ClientId is set; dev sign-in only in Development
// with Md:AllowDevLogin = true (the picker on /dev/users lists md.app_user, as the old /dev/login did).
builder.AddAmSpecAuth(o =>
{
    o.ConfigSection = "Md";                    // reads Md:AllowDevLogin / Md:UserEmail (the default would be "Mdm")
    o.DevUsers = async (sp, ct) =>
    {
        var dbf = sp.GetRequiredService<IDbContextFactory<MdDbContext>>();
        await using var db = await dbf.CreateDbContextAsync(ct);
        return await db.Users.Where(x => x.IsActive).OrderBy(x => x.DisplayName)
            .Select(x => new DevUser(x.Email, x.DisplayName, string.Join(", ", x.Roles.Select(r => r.RoleCode + (r.Scope == "*" ? "" : ":" + r.Scope)))))
            .ToListAsync(ct);
    };
});

// ---- sign-in log (#9) + release log (#8): md.log_sign_in, md.app_release (sql\002_md_shared_contracts.sql)
builder.AddAmSpecOperations(o => { o.ConnectionString = cs; o.Schema = "md"; });

// ---------------------------------------------------------------- app services (one set per circuit)
builder.Services.AddHttpContextAccessor();
builder.Services.AddScoped<CurrentUser>();
builder.Services.AddAmSpecToasts();
builder.Services.AddScoped<AppEvents>();
builder.Services.AddScoped<LocationService>();
builder.Services.AddScoped<CrosswalkService>();
builder.Services.AddScoped<ReferenceService>();
builder.Services.AddScoped<AdminService>();
builder.Services.AddScoped<LocationReport>();
builder.Services.AddScoped<SourceCatalog>();

builder.Services.AddRazorComponents()
                .AddInteractiveServerComponents(o => o.DetailedErrors = builder.Environment.IsDevelopment());

var app = builder.Build();
await SchemaCheck.RunAsync(app.Services, app.Logger);   // fails fast if sql\001_md_app_foundation.sql was not run
await AmSpec.Web.Shared.Data.SchemaCheck.RunAsync(cs, "md", app.Logger, "AmspecMDM",   // the shared contract tables
    ("log_sign_in.kind", "002_md_shared_contracts.sql"), ("app_release.status", "002_md_shared_contracts.sql"));

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/error", createScopeForErrors: true);
    app.UseHsts();
}
app.UseHttpsRedirection();
app.UseAmSpecSecurityHeaders();          // #5 (a); the strict CSP with nonce is Phase 6
app.UseAuthentication();
app.UseAuthorization();
app.UseAmSpecSignInTouch();              // SESSION rows in md.log_sign_in
app.UseAntiforgery();
app.MapStaticAssets();
app.MapAmSpecHealth();                   // GET /healthz -> "MDM 1.00 OK" (#4)
app.MapAmSpecAuth();                     // /auth/signin, /auth/signout, /auth/signed-out, /auth/denied; /dev/switch, /dev/users in Development

app.MapMdEndpoints();

app.MapRazorComponents<App>()
   .AddInteractiveServerRenderMode();

app.Run();
