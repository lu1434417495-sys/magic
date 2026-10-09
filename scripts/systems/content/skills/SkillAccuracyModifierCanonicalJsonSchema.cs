#nullable enable

internal static partial class SkillCanonicalJsonSchema
{
    internal static ContentCanonicalJsonValueSchema<CombatAccuracyModifierImportModel>
        BuildAccuracyModifierValueSchema()
    {
        ContentCanonicalJsonValueSchema<SkillImportStringName> stringName =
            ContentCanonicalJsonValue.StableBusinessString<SkillImportStringName>(
                static value => value.Value
            );

        return ContentCanonicalJsonValue.Object(
            new ContentCanonicalJsonObjectSchema<CombatAccuracyModifierImportModel>(
                ContentCanonicalJsonProperty<CombatAccuracyModifierImportModel>.Optional(
                    "coverage_mode", static value => value.CoverageMode,
                    CombatAccuracyModifierCoverageModeImportKind.Endpoint,
                    ContentCanonicalJsonValue.StableBusinessString<
                        CombatAccuracyModifierCoverageModeImportKind
                    >(SkillAccuracyModifierImportValueRules.GetWireValue)
                ),
                ContentCanonicalJsonProperty<CombatAccuracyModifierImportModel>.Optional(
                    "attack_delivery_filter", static value => value.AttackDeliveryFilter,
                    CombatAccuracyModifierDeliveryFilterImportKind.Any,
                    ContentCanonicalJsonValue.StableBusinessString<
                        CombatAccuracyModifierDeliveryFilterImportKind
                    >(SkillAccuracyModifierImportValueRules.GetWireValue)
                ),
                ContentCanonicalJsonProperty<CombatAccuracyModifierImportModel>.Optional(
                    "applies_to", static value => value.AppliesTo,
                    CombatAccuracyModifierApplyTargetImportKind.AttackRoll,
                    ContentCanonicalJsonValue.StableBusinessString<
                        CombatAccuracyModifierApplyTargetImportKind
                    >(SkillAccuracyModifierImportValueRules.GetWireValue)
                ),
                ContentCanonicalJsonProperty<CombatAccuracyModifierImportModel>.Optional(
                    "stack_key", static value => value.StackKey, CreateName(""), stringName
                ),
                ContentCanonicalJsonProperty<CombatAccuracyModifierImportModel>.Optional(
                    "stack_mode", static value => value.StackMode,
                    CombatAccuracyModifierStackModeImportKind.Add,
                    ContentCanonicalJsonValue.StableBusinessString<
                        CombatAccuracyModifierStackModeImportKind
                    >(SkillAccuracyModifierImportValueRules.GetWireValue)
                ),
                ContentCanonicalJsonProperty<CombatAccuracyModifierImportModel>.Optional(
                    "target_team_filter", static value => value.TargetTeamFilter,
                    CombatAccuracyModifierTargetTeamFilterImportKind.Any,
                    ContentCanonicalJsonValue.StableBusinessString<
                        CombatAccuracyModifierTargetTeamFilterImportKind
                    >(SkillAccuracyModifierImportValueRules.GetWireValue)
                ),
                ContentCanonicalJsonProperty<CombatAccuracyModifierImportModel>.Optional(
                    "label", static value => value.Label, "", ContentCanonicalJsonValue.Text
                )
            )
        );
    }
}
