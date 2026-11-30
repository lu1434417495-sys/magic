using System.Collections.Generic;
using Godot;

[GlobalClass]
public partial class WorldPresetPickerWindow : SelectableListWindow
{
    [Signal]
    public delegate void preset_confirmedEventHandler(StringName preset_id);

    [Signal]
    public delegate void cancelledEventHandler();

    protected override string _format_item_label(IReadOnlyDictionary<string, object> item)
    {
        return $"{DictString(item, "display_name", "未命名世界")}  |  {DictString(item, "size_label", "")}";
    }

    protected override string _format_detail_text(IReadOnlyDictionary<string, object> item)
    {
        string presetId = DictString(item, "preset_id", "");
        string presetName = DictString(item, "display_name", "世界");
        string sizeLabel = DictString(item, "size_label", "未知尺寸");
        return string.Join(
            "\n",
            new[]
            {
                $"世界类型：{presetName}",
                $"地图尺寸：{sizeLabel}",
                DescribeWorldScale(presetId, sizeLabel),
                "确认后将进入角色创建，完成后自动建立全新独立存档。",
            }
        );
    }

    private static string DescribeWorldScale(string presetId, string sizeLabel) => presetId switch
    {
        "ashen_intersection" => "世界尺度：精巧边界区域，紧凑高密度探索，适合快速体验主线与据点周遭。",
        "small" => "世界尺度：推荐开局规模，路程节奏紧凑，适合完整推进单次冒险历程。",
        "medium" => "世界尺度：广阔疆域与更多定居点，适合偏爱长线远征与自由探索的旅者。",
        "giant" => "世界尺度：辽阔宏大的完整大陆，远途跋涉漫长，适合超长周期的深度游玩。",
        "test" => "世界尺度：开发与功能验证专用地图，范围紧凑便于快速往返。",
        _ => $"世界尺度：按 {sizeLabel} 规模生成的独立冒险世界。",
    };

    protected override string _format_empty_detail() => "当前没有可用的世界预设。";

    protected override StringName _get_item_id(IReadOnlyDictionary<string, object> item)
    {
        return new StringName(DictString(item, "preset_id", ""));
    }

    protected override void _emit_confirmed_for_id(StringName item_id)
    {
        EmitSignal("preset_confirmed", item_id);
    }

    protected override void _emit_cancelled()
    {
        EmitSignal("cancelled");
    }

    private static string DictString(
        IReadOnlyDictionary<string, object> values,
        string key,
        string defaultValue
    )
    {
        if (values == null || !values.TryGetValue(key, out object value))
            return defaultValue;
        return value switch
        {
            string stringValue => stringValue,
            StringName stringNameValue => stringNameValue.ToString(),
            _ => defaultValue,
        };
    }
}
