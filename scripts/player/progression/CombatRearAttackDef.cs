using Godot;

// Diagnostic fixture only; production authoring uses rear_attack_profile JSON.
public partial class CombatRearAttackDef : RefCounted
{
    public int maximum_height_delta { get; set; } = 1;
    public BattleBlinkStrikePresentationStyle presentation_style { get; set; }
}
