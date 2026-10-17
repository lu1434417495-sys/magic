using System;
using System.Collections.Generic;
using Godot;

internal static class StartingBoonHistoryPresentation
{
    internal static void AppendLines(
        ICollection<string> lines,
        StartingBoonReceipt receipt,
        IReadOnlyDictionary<StringName, StartingBoonDefinition> definitions
    )
    {
        ArgumentNullException.ThrowIfNull(lines);
        if (
            receipt == null
            || definitions == null
            || !definitions.TryGetValue(receipt.BoonId, out StartingBoonDefinition definition)
            || definition == null
            || definition.Id != receipt.BoonId
            || definition.TierId != receipt.TierId
        )
        {
            return;
        }

        lines.Add("");
        lines.Add($"奇遇经历（当时获得）：{definition.DisplayName}");
        if (!string.IsNullOrWhiteSpace(definition.Description))
            lines.Add(definition.Description);
    }
}
