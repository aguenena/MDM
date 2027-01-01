namespace Md.Web.Data;

/// <summary>Code lists that the database CHECK constraints enforce (kept in step with md.* constraints).</summary>
public static class Codes
{
    /// <summary>Master-data domains. Locations first; add a line here and a nav group when the next domain is built.</summary>
    public static readonly (string Key, string Label, string Route, bool Live)[] Domains =
    {
        ("locations", "Locations", "locations", true),
        // ("grades", "Grades", "grades", false),
    };

    public static class Roles
    {
        public const string SysAdmin = "SYSADMIN", Owner = "OWNER", Steward = "STEWARD", Viewer = "VIEWER";
        public static readonly string[] All = { SysAdmin, Owner, Steward, Viewer };
        public static string Label(string r) => r switch
        {
            SysAdmin => "System Administrator",
            Owner => "Master-data Owner",
            Steward => "Data Steward",
            Viewer => "Viewer",
            _ => r
        };
        public static string Hint(string r) => r switch
        {
            SysAdmin => "Everything, including users",
            Owner => "Golden record, geography, reference data; approves any source",
            Steward => "Approves / rejects crosswalk rows of the sources in scope",
            Viewer => "Read only",
            _ => ""
        };
    }

    public static class LocationClass
    {
        public static readonly string[] All =
            { "MAIN", "SATELLITE", "NON_AIMS_OPERATING", "DIVISION", "COST_CENTER", "CORPORATE", "OVERHEAD", "VIRTUAL", "HISTORIC", "PLACEHOLDER" };
        /// <summary>The 348 operating sites - the default view of the Locations grid.</summary>
        public static readonly HashSet<string> Operating = new() { "MAIN", "SATELLITE", "NON_AIMS_OPERATING" };
        /// <summary>CK_md_loc_overhead_level: these classes need an overhead level, all others must have none.</summary>
        public static readonly HashSet<string> NeedsOverheadLevel = new() { "OVERHEAD", "VIRTUAL" };
        public static string Hint(string c) => c switch
        {
            "MAIN" => "AIMS office number, physical site, books revenue",
            "SATELLITE" => "Physical site without its own finance / AIMS number; rolls up to a main",
            "NON_AIMS_OPERATING" => "Operating unit outside AIMS (MTS, A&B, VSOL, finance-only branches)",
            "DIVISION" => "Legacy business-line slice sharing an AIMS office",
            "COST_CENTER" => "Own finance number, cost but no revenue",
            "CORPORATE" => "Group head office",
            "OVERHEAD" => "Finance cost pool",
            "VIRTUAL" => "Workday remote work location",
            "HISTORIC" => "Inactive, moved or renumbered",
            "PLACEHOLDER" => "AIMS technical / nomination office",
            _ => ""
        };
    }

    public static readonly string[] Lifecycle = { "Planned", "New", "Active", "Dormant", "Closed" };
    public static readonly string[] OverheadLevels = { "COUNTRY", "REGION", "GEO_NODE" };
    public static readonly string[] HasLab = { "Y", "N" };

    public static class Xref
    {
        public static readonly string[] Status = { "TO_REVIEW", "UNMAPPED", "APPROVED", "REJECTED", "OUT_OF_SCOPE", "UNIT_NO_LOCATION" };
        /// <summary>Statuses that need a reason from the steward.</summary>
        public static readonly HashSet<string> NeedsReason = new() { "REJECTED", "OUT_OF_SCOPE" };
        public static readonly string[] Confidence = { "HIGH", "MEDIUM", "LOW", "UNKNOWN" };
        public static readonly string[] Method =
            { "EXACT_ID", "NAME_EXACT", "NAME_FUZZY", "ALIAS", "BUDGET_UNIT", "EXEC_UNIT", "MANUAL", "INHERITED", "NEW_ROW", "ACTIVITY", "NO_MATCH", "AMBIGUOUS", "UNKNOWN" };
        public static readonly string[] BusinessLine = { "ALL", "OGC", "AGRI", "BAS" };
        public static readonly string[] TargetLevel = { "LOCATION", "BUDGET_UNIT", "LEGAL_ENTITY", "EXEC_UNIT", "ROLLUP" };
    }

    public static readonly string[] CostSplitBasis = { "NONE", "ALLOCATION", "TEAM" };
    public static readonly string[] GeoLevels = { "GLOBAL", "HEMISPHERE", "GEO_REGION", "SUB_GEO_REGION" };
    public static readonly string[] AliasTypes = { "FORMER_NAME", "SHORT_NAME", "TOWN", "SOURCE_LABEL", "OTHER" };

    public static string Chip(string? v) => v switch
    {
        "Active" or "APPROVED" or "HIGH" => "ok",
        "Dormant" or "TO_REVIEW" or "MEDIUM" or "New" or "Planned" => "warn",
        "Closed" or "REJECTED" or "UNMAPPED" or "LOW" => "bad",
        "UNKNOWN" or "OUT_OF_SCOPE" or "UNIT_NO_LOCATION" => "neutral",
        _ => "info"
    };

    public static string HasLabText(string? v) => v switch { "Y" => "Yes", "N" => "No", _ => "Not checked" };
}
