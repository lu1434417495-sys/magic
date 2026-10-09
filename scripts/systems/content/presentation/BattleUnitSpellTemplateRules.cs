internal static class BattleUnitSpellTemplateRules
{
    internal static bool Contains(BattleAnimationTemplateKind template) => template is
        BattleAnimationTemplateKind.AshenMark or BattleAnimationTemplateKind.BlackFlame
        or BattleAnimationTemplateKind.BoulderThrow or BattleAnimationTemplateKind.CinderBolt
        or BattleAnimationTemplateKind.ConductiveMark or BattleAnimationTemplateKind.CryoLock
        or BattleAnimationTemplateKind.EarthenGrasp or BattleAnimationTemplateKind.EtherPull
        or BattleAnimationTemplateKind.FearWhisper or BattleAnimationTemplateKind.GlacialPrison
        or BattleAnimationTemplateKind.HexOfFrailty
        or BattleAnimationTemplateKind.IceLance
        or BattleAnimationTemplateKind.ManaBurst
        or BattleAnimationTemplateKind.MemorySpike
        or BattleAnimationTemplateKind.MirrorShard
        or BattleAnimationTemplateKind.PhantasmalBlade
        or BattleAnimationTemplateKind.ShadowBolt
        or BattleAnimationTemplateKind.ShatterLance
        or BattleAnimationTemplateKind.SparkJavelin
        or BattleAnimationTemplateKind.Spellbreaker
        or BattleAnimationTemplateKind.BoneChill
        or BattleAnimationTemplateKind.LifeDrain
        or BattleAnimationTemplateKind.PhantomCage
        or BattleAnimationTemplateKind.SealOfBinding
        or BattleAnimationTemplateKind.SoulCage
        or BattleAnimationTemplateKind.TimeDilate;
}
