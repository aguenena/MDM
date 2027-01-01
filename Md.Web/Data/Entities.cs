using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace Md.Web.Data;

// Entities for schema md in AmspecMDM. Column names are mapped one by one (snake_case and the _YN flags).
// Locations domain first; later domains (grades, customers ...) get their own file next to this one.

[Table("inf_location", Schema = "md")]
public class Location
{
    [Key, Column("location_sk")] public int LocationSk { get; set; }
    [Column("location_code")] public string LocationCode { get; set; } = "";
    [Column("legacy_location_code")] public string? LegacyLocationCode { get; set; }
    [Column("location_name")] public string LocationName { get; set; } = "";
    [Column("location_class")] public string LocationClass { get; set; } = "MAIN";
    [Column("lifecycle_status")] public string LifecycleStatus { get; set; } = "Active";
    [Column("parent_location_code")] public string? ParentLocationCode { get; set; }
    [Column("rollup_main_code")] public string? RollupMainCode { get; set; }
    [Column("successor_location_code")] public string? SuccessorLocationCode { get; set; }
    [Column("country_iso3")] public string? CountryIso3 { get; set; }
    [Column("region_code")] public string? RegionCode { get; set; }
    [Column("area_code")] public string? AreaCode { get; set; }
    [Column("overhead_level")] public string? OverheadLevel { get; set; }
    [Column("overhead_node")] public string? OverheadNode { get; set; }
    [Column("aims_office_id")] public int? AimsOfficeId { get; set; }
    [Column("netsuite_code")] public int? NetsuiteCode { get; set; }
    [Column("x3_office_number")] public int? X3OfficeNumber { get; set; }
    [Column("office_snumber")] public string? OfficeSnumber { get; set; }
    [Column("home_currency")] public string? HomeCurrency { get; set; }
    [Column("time_zone")] public string? TimeZone { get; set; }
    [Column("budget_unit")] public string? BudgetUnit { get; set; }
    /// <summary>Y / N / null (null = nobody has checked). Legacy load wrote '0' = not checked.</summary>
    [Column("has_lab")] public string? HasLab { get; set; }
    [Column("default_division_code")] public string? DefaultDivisionCode { get; set; }
    [Column("multi_division_YN")] public bool MultiDivision { get; set; }
    [Column("multi_team_YN")] public bool MultiTeam { get; set; }
    [Column("division_split_YN")] public bool DivisionSplit { get; set; }
    [Column("aims_operated_YN")] public bool AimsOperated { get; set; }
    [Column("revenue_centre_YN")] public bool RevenueCentre { get; set; }
    [Column("legacy_georegion")] public string? LegacyGeoregion { get; set; }
    [Column("notes")] public string? Notes { get; set; }
    [Column("loaded_utc")] public DateTime LoadedUtc { get; set; }
    [Column("modified_by")] public string? ModifiedBy { get; set; }
    [Column("change_reason")] public string? ChangeReason { get; set; }
}

[Table("map_location_source", Schema = "md")]
public class LocationSource
{
    [Key, Column("map_sk")] public int MapSk { get; set; }
    [Column("legacy_map_id")] public int? LegacyMapId { get; set; }
    [Column("source_system")] public string SourceSystem { get; set; } = "";
    [Column("source_object")] public string SourceObject { get; set; } = "";
    [Column("source_id")] public int? SourceId { get; set; }
    [Column("source_key")] public string? SourceKey { get; set; }
    [Column("source_value")] public string? SourceValue { get; set; }
    [Column("business_line")] public string BusinessLine { get; set; } = "ALL";
    [Column("target_level")] public string TargetLevel { get; set; } = "LOCATION";
    [Column("location_code")] public string? LocationCode { get; set; }
    [Column("legacy_location_code")] public string? LegacyLocationCode { get; set; }
    [Column("legal_entity_code")] public string? LegalEntityCode { get; set; }
    [Column("budget_unit")] public string? BudgetUnit { get; set; }
    [Column("is_primary")] public bool IsPrimary { get; set; }
    [Column("match_method")] public string MatchMethod { get; set; } = "UNKNOWN";
    [Column("match_note")] public string? MatchNote { get; set; }
    [Column("confidence")] public string Confidence { get; set; } = "UNKNOWN";
    [Column("status")] public string Status { get; set; } = "TO_REVIEW";
    [Column("notes")] public string? Notes { get; set; }
    [Column("evidence")] public string? Evidence { get; set; }
    [Column("valid_from")] public DateOnly ValidFrom { get; set; }
    [Column("valid_to")] public DateOnly? ValidTo { get; set; }
    [Column("approved_by")] public string? ApprovedBy { get; set; }
    [Column("approved_utc")] public DateTime? ApprovedUtc { get; set; }
    [Column("loaded_utc")] public DateTime LoadedUtc { get; set; }
    [Column("assigned_to")] public string? AssignedTo { get; set; }
    [Column("assigned_utc")] public DateTime? AssignedUtc { get; set; }
    [Column("reviewed_by")] public string? ReviewedBy { get; set; }
    [Column("reviewed_utc")] public DateTime? ReviewedUtc { get; set; }
    [Column("review_reason")] public string? ReviewReason { get; set; }
}

[Table("map_location_division", Schema = "md")]
public class LocationDivision
{
    [Column("location_code")] public string LocationCode { get; set; } = "";
    [Column("division_code")] public string DivisionCode { get; set; } = "";
    [Column("is_default")] public bool IsDefault { get; set; }
    [Column("reports_under_division_code")] public string ReportsUnderDivisionCode { get; set; } = "";
    [Column("cost_split_basis")] public string CostSplitBasis { get; set; } = "NONE";
    [Column("revenue_system")] public string? RevenueSystem { get; set; }
    [Column("local_system_key")] public string? LocalSystemKey { get; set; }
    [Column("valid_from")] public DateOnly ValidFrom { get; set; }
    [Column("valid_to")] public DateOnly? ValidTo { get; set; }
}

[Table("map_location_team", Schema = "md")]
public class LocationTeam
{
    [Column("location_code")] public string LocationCode { get; set; } = "";
    [Column("team_code")] public string TeamCode { get; set; } = "";
    [Column("legacy_snumber")] public string? LegacySnumber { get; set; }
    [Column("valid_from")] public DateOnly ValidFrom { get; set; }
    [Column("valid_to")] public DateOnly? ValidTo { get; set; }
    [Column("is_primary")] public bool IsPrimary { get; set; }
}

[Table("map_location_alias", Schema = "md")]
public class LocationAlias
{
    [Key, Column("alias_id")] public int AliasId { get; set; }
    [Column("location_code")] public string LocationCode { get; set; } = "";
    [Column("alias")] public string Alias { get; set; } = "";
    [Column("alias_norm"), DatabaseGenerated(DatabaseGeneratedOption.Computed)] public string? AliasNorm { get; set; }
    [Column("alias_type")] public string AliasType { get; set; } = "OTHER";
    [Column("scope")] public string Scope { get; set; } = "GLOBAL";
    [Column("source_system")] public string? SourceSystem { get; set; }
    [Column("valid_from")] public DateOnly? ValidFrom { get; set; }
    [Column("valid_to")] public DateOnly? ValidTo { get; set; }
    [Column("notes")] public string? Notes { get; set; }
    [Column("created_by")] public string? CreatedBy { get; set; }
    [Column("created_utc")] public DateTime CreatedUtc { get; set; }
}

[Table("map_country_geo", Schema = "md")]
public class CountryGeo
{
    [Column("iso3")] public string Iso3 { get; set; } = "";
    [Column("geo_node_code")] public string GeoNodeCode { get; set; } = "";
    [Column("valid_from")] public DateOnly ValidFrom { get; set; }
    [Column("valid_to")] public DateOnly? ValidTo { get; set; }
}

// ---------------------------------------------------------------- reference lists
[Table("inf_country", Schema = "md")]
public class Country
{
    [Key, Column("iso3")] public string Iso3 { get; set; } = "";
    [Column("iso2")] public string? Iso2 { get; set; }
    [Column("country_name")] public string CountryName { get; set; } = "";
}

[Table("inf_region", Schema = "md")]
public class Region
{
    [Key, Column("region_code")] public string RegionCode { get; set; } = "";
    [Column("region_name")] public string RegionName { get; set; } = "";
    [Column("country_iso3")] public string CountryIso3 { get; set; } = "";
}

[Table("inf_area", Schema = "md")]
public class Area
{
    [Key, Column("area_code")] public string AreaCode { get; set; } = "";
    [Column("area_name")] public string AreaName { get; set; } = "";
    [Column("region_code")] public string RegionCode { get; set; } = "";
    [Column("is_provisional")] public bool IsProvisional { get; set; } = true;
}

[Table("inf_geo_node", Schema = "md")]
public class GeoNode
{
    [Key, Column("geo_node_code")] public string GeoNodeCode { get; set; } = "";
    [Column("geo_node_name")] public string GeoNodeName { get; set; } = "";
    [Column("parent_node_code")] public string? ParentNodeCode { get; set; }
    [Column("level_code")] public string LevelCode { get; set; } = "GEO_REGION";
    [Column("sort_order")] public int SortOrder { get; set; }
    [Column("is_provisional")] public bool IsProvisional { get; set; }
}

[Table("inf_legal_entity", Schema = "md")]
public class LegalEntity
{
    [Key, Column("legal_entity_code")] public string LegalEntityCode { get; set; } = "";
    [Column("legal_entity_name")] public string LegalEntityName { get; set; } = "";
    [Column("country_iso3")] public string? CountryIso3 { get; set; }
    [Column("ledger_currency")] public string? LedgerCurrency { get; set; }
    [Column("is_elimination_entity")] public bool IsEliminationEntity { get; set; }
}

[Table("inf_team", Schema = "md")]
public class Team
{
    [Key, Column("team_code")] public string TeamCode { get; set; } = "";
    [Column("team_name")] public string TeamName { get; set; } = "";
    [Column("division_code")] public string? DivisionCode { get; set; }
    [Column("service_line")] public string? ServiceLine { get; set; }
    [Column("is_provisional")] public bool IsProvisional { get; set; }
}

[Table("inf_source_system", Schema = "md")]
public class SourceSystem
{
    [Key, Column("source_code")] public string SourceCode { get; set; } = "";
    [Column("source_name")] public string SourceName { get; set; } = "";
    [Column("source_object")] public string? SourceObject { get; set; }
    [Column("owner_function")] public string? OwnerFunction { get; set; }
    [Column("is_active")] public bool IsActive { get; set; } = true;
    [Column("source_group")] public string? SourceGroup { get; set; }
    [Column("note")] public string? Note { get; set; }
}

[Table("map_survivorship", Schema = "md")]
public class Survivorship
{
    [Key, Column("attribute")] public string Attribute { get; set; } = "";
    [Column("rank_1")] public string? Rank1 { get; set; }
    [Column("rank_2")] public string? Rank2 { get; set; }
    [Column("rank_3")] public string? Rank3 { get; set; }
    [Column("note")] public string? Note { get; set; }
}

[Table("dq_rule", Schema = "md")]
public class DqRule
{
    [Key, Column("rule_id"), DatabaseGenerated(DatabaseGeneratedOption.None)] public int RuleId { get; set; }
    [Column("rule_text")] public string RuleText { get; set; } = "";
    [Column("rule_action")] public string? RuleAction { get; set; }
    [Column("entity")] public string Entity { get; set; } = "location";
    [Column("is_active")] public bool IsActive { get; set; } = true;
}

// ---------------------------------------------------------------- app security + log
[Table("app_user", Schema = "md")]
public class AppUser
{
    [Key, Column("user_id")] public int UserId { get; set; }
    [Column("email")] public string Email { get; set; } = "";
    [Column("display_name")] public string DisplayName { get; set; } = "";
    [Column("entra_object_id")] public Guid? EntraObjectId { get; set; }
    [Column("is_active")] public bool IsActive { get; set; } = true;
    [Column("last_sign_in_utc")] public DateTime? LastSignInUtc { get; set; }
    [Column("created_utc")] public DateTime CreatedUtc { get; set; }
    [Column("created_by")] public string? CreatedBy { get; set; }
    public List<AppUserRole> Roles { get; set; } = new();
}

[Table("app_user_role", Schema = "md")]
public class AppUserRole
{
    [Column("user_id")] public int UserId { get; set; }
    [Column("role_code")] public string RoleCode { get; set; } = "";
    /// <summary>'*' or a source_group (Finance, HR, HSSE, ERP) for STEWARD.</summary>
    [Column("scope")] public string Scope { get; set; } = "*";
    [Column("granted_by")] public string? GrantedBy { get; set; }
    [Column("granted_utc")] public DateTime GrantedUtc { get; set; }
}

[Table("app_change_log", Schema = "md")]
public class ChangeLog
{
    [Key, Column("change_id")] public long ChangeId { get; set; }
    [Column("entity")] public string Entity { get; set; } = "";
    [Column("entity_key")] public string EntityKey { get; set; } = "";
    [Column("field_name")] public string? FieldName { get; set; }
    [Column("old_value")] public string? OldValue { get; set; }
    [Column("new_value")] public string? NewValue { get; set; }
    [Column("reason")] public string? Reason { get; set; }
    [Column("changed_by")] public string ChangedBy { get; set; } = "";
    [Column("changed_utc")] public DateTime ChangedUtc { get; set; }
}

/// <summary>One version of a location from md.inf_location FOR SYSTEM_TIME ALL (History tab).</summary>
public sealed class LocationVersion
{
    public DateTime ValidFrom { get; set; }
    public DateTime ValidTo { get; set; }
    public Location Row { get; set; } = null!;
}
