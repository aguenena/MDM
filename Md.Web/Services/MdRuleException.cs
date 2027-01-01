namespace Md.Web.Services;

// ToastService / ToastHost come from AmSpec.Web.Shared since 1 Jan 2027 (AddAmSpecToasts in Program.cs).

/// <summary>A master-data rule was broken by the requested change; the message is shown to the user as-is.</summary>
public class MdRuleException : Exception
{
    public MdRuleException(string message) : base(message) { }
}
