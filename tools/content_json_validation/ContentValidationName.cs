#nullable enable

using System;

/// <summary>
/// Ordinal CLR identifier used only by the standalone build of shared immutable
/// value and validation sources. It has no engine identity, handles or lifecycle.
/// Production continues to compile those sources against Godot.StringName.
/// </summary>
public sealed class ContentValidationName : IEquatable<ContentValidationName>, IComparable<ContentValidationName>
{
    private readonly string _value;
    public ContentValidationName(string? value) => _value = value ?? "";
    public override string ToString() => _value;
    public bool Equals(ContentValidationName? other) => other is not null && _value == other._value;
    public override bool Equals(object? other) => other is ContentValidationName name && Equals(name);
    public override int GetHashCode() => StringComparer.Ordinal.GetHashCode(_value);
    public int CompareTo(ContentValidationName? other) => StringComparer.Ordinal.Compare(_value, other?._value);
    public static implicit operator ContentValidationName(string value) => new(value);
    public static explicit operator string(ContentValidationName? value) => value?._value ?? "";
    public static bool operator ==(ContentValidationName? left, ContentValidationName? right) => ReferenceEquals(left, right) || left?.Equals(right) == true;
    public static bool operator !=(ContentValidationName? left, ContentValidationName? right) => !(left == right);
}
