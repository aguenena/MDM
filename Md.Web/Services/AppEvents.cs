namespace Md.Web.Services;

/// <summary>Raised after any change so the side-bar counters (review backlog ...) refresh.</summary>
public class AppEvents
{
    public event Action? DataChanged;
    public void Notify() => DataChanged?.Invoke();
}
