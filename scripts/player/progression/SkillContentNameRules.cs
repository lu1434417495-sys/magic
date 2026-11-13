#nullable enable

#if CONTENT_JSON_OFFLINE
using StringName = ContentValidationName;
#else
using Godot;
#endif

/// <summary>Shared scalar normalization for content values, with engine interop
/// confined to the production build. The standalone input graph contains CLR values.</summary>
internal static class SkillContentNameRules
{
    internal static StringName Normalize(object? value)
    {
#if CONTENT_JSON_OFFLINE
        if (value is StringName name)
            return name;
        string text = value?.ToString() ?? "";
        return new StringName(text == "<null>" ? "" : text);
#else
        return ProgressionDataUtils.to_string_name(value);
#endif
    }
}
