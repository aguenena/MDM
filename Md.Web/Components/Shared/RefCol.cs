namespace Md.Web.Components.Shared;

public enum RefKind { Text, Int, Bool }

/// <summary>A column of a RefTable: entity property, label, editor kind, and optional choice list.</summary>
public sealed record RefCol(string Prop, string Label, RefKind Kind = RefKind.Text, bool IsKey = false, bool Required = false, int Max = 0,
                            (string Value, string Text)[]? Options = null, string? Hint = null, bool Wide = false);
