using AmSpec.Web.Shared.Components;
using Md.Web.Data;
using Md.Web.Security;
using Md.Web.Services;
using Microsoft.AspNetCore.Components;
using Microsoft.EntityFrameworkCore;

namespace Md.Web.Components;

/// <summary>
/// Base for every MD page (same shape as LemsPage): loads the user, sends users without a role to "access pending",
/// and turns rule violations into a toast instead of an error page.
/// </summary>
public abstract class MdPage : ComponentBase, IDisposable
{
    [Inject] protected CurrentUser Me { get; set; } = null!;
    [Inject] protected IDbContextFactory<MdDbContext> DbFactory { get; set; } = null!;
    [Inject] protected ToastService Toast { get; set; } = null!;
    [Inject] protected NavigationManager Nav { get; set; } = null!;
    [Inject] protected AppEvents Events { get; set; } = null!;

    protected bool Loading { get; private set; } = true;
    protected bool Ready { get; private set; }

    /// <summary>Route / query values that identify what the page shows; a change reloads the page.</summary>
    protected virtual string? RouteKey => null;
    private string? _lastKey;

    protected override async Task OnInitializedAsync()
    {
        await Me.EnsureAsync();
        if (!Me.HasAccess)
        {
            Nav.NavigateTo("/access-pending");
            return;
        }
        _lastKey = RouteKey;
        await SafeLoadAsync();
        Ready = true;
    }

    protected override async Task OnParametersSetAsync()
    {
        if (Ready && RouteKey != _lastKey)
        {
            _lastKey = RouteKey;
            await SafeLoadAsync();
        }
    }

    private async Task SafeLoadAsync()
    {
        Loading = true;
        try { await LoadAsync(); }
        catch (Exception ex) { Toast.Error("Could not load: " + ex.GetBaseException().Message); }
        finally { Loading = false; }
    }

    protected virtual Task LoadAsync() => Task.CompletedTask;

    protected Task ReloadAsync() => SafeLoadAsync();

    /// <summary>Runs an action, shows <paramref name="ok"/> on success or the rule / error message.</summary>
    protected async Task<bool> RunAsync(Func<Task> action, string? ok = null, bool reload = true)
    {
        try
        {
            await action();
            Events.Notify();
            if (!string.IsNullOrEmpty(ok)) Toast.Show(ok);
            if (reload) await SafeLoadAsync();
            return true;
        }
        catch (MdRuleException rule) { Toast.Error(rule.Message); if (reload && rule.Message.StartsWith("Saved")) await SafeLoadAsync(); }
        catch (DbUpdateConcurrencyException) { Toast.Error("Someone else changed this record just now - reload and try again."); }
        catch (DbUpdateException db) { Toast.Error("Not saved: " + db.GetBaseException().Message); }
        return false;
    }

    /// <summary>Location options for LocPicker (code + "legacy · name").</summary>
    protected async Task<List<Shared.LocPicker.Opt>> LocationOptionsAsync(bool openOnly = false)
    {
        await using var db = await DbFactory.CreateDbContextAsync();
        var q = db.Locations.AsNoTracking();
        if (openOnly) q = q.Where(l => l.LifecycleStatus != "Closed");
        return (await q.OrderBy(l => l.LocationName).Select(l => new { l.LocationCode, l.LegacyLocationCode, l.LocationName, l.LifecycleStatus }).ToListAsync())
            .Select(l => new Shared.LocPicker.Opt(l.LocationCode, $"{l.LegacyLocationCode ?? "-"} · {l.LocationName}{(l.LifecycleStatus == "Closed" ? " (closed)" : "")}"))
            .ToList();
    }

    public virtual void Dispose() => GC.SuppressFinalize(this);
}
