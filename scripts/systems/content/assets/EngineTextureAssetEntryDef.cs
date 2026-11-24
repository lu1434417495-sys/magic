using Godot;

[GlobalClass]
public partial class EngineTextureAssetEntryDef : Resource
{
    [Export]
    public StringName asset_id { get; set; } = "";

    [Export]
    public string resource_path { get; set; } = "";
}
