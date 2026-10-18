#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization.Metadata;
using Godot;

public partial class run_equipment_json_optional_defaults_regression : LifecycleTestSceneTree
{
    private readonly TestHarness _test = new();
    public override void _Initialize() => RunAfterProcessStartup(Run);

    private void Run()
    {
        try
        {
            var serializer = EquipmentAbilityJsonSerializerContext.Default;
            var damage = Omit(new AddDamageDiceActionPayloadJsonDto(), serializer.AddDamageDiceActionPayloadJsonDto,
                "required_target_status_at_command_start");
            var attack = Omit(new AttackRollBonusActionPayloadJsonDto(), serializer.AttackRollBonusActionPayloadJsonDto,
                "required_target_status_at_command_start");
            var status = Omit(new ApplyStatusActionPayloadJsonDto(), serializer.ApplyStatusActionPayloadJsonDto,
                "save_dc_mode", "save_dc_source_ability", "save_dc_bonus");
            _test.Eq(damage.RequiredTargetStatusAtCommandStart, "", "缺省附伤条件保留空字符串，而非null。");
            _test.Eq(attack.RequiredTargetStatusAtCommandStart, "", "缺省攻击检定条件保留空字符串，而非null。");
            _test.Eq(status.SaveDcMode, "static", "缺省状态豁免DC模式保留当前schema的static默认值。");
            _test.Eq(status.SaveDcSourceAbility, "", "静态DC缺省来源属性保持为空。");
            _test.Eq(status.SaveDcBonus, 0, "缺省状态DC加值保持0。");

            var diagnostics = new List<ContentJsonDiagnostic>();
            var importDamage = EquipmentAbilityImportGraphMapper.FromDto(damage, null!, "", diagnostics);
            var importAttack = EquipmentAbilityImportGraphMapper.FromDto(attack, null!, "", diagnostics);
            var importStatus = EquipmentAbilityImportGraphMapper.FromDto(status, null!, "", diagnostics);
            _test.Eq(importDamage.required_target_status_at_command_start, "", "附伤导入不产生虚假的状态引用。");
            _test.Eq(importAttack.required_target_status_at_command_start, "", "攻击检定导入不产生虚假的状态引用。");
            _test.Eq(importStatus.save_dc_mode, "static", "导入阶段保留静态DC模式。");
            _test.Eq(importStatus.save_dc_source_ability, "", "导入阶段保留空DC来源属性。");

            var explicitDamage = Omit(new AddDamageDiceActionPayloadJsonDto
            {
                RequiredTargetStatusAtCommandStart = "missing_status", RequireActiveCommand = true,
            }, serializer.AddDamageDiceActionPayloadJsonDto);
            _test.Eq(explicitDamage.RequiredTargetStatusAtCommandStart, "missing_status", "显式状态引用不被默认值吞掉。");
            var errors = new List<string>();
            EquipmentAbilityBindingValidator.ValidateStatusReference(explicitDamage.RequiredTargetStatusAtCommandStart,
                new EquipmentAbilityContentValidationContext { KnownStatusIds = new HashSet<StringName>() }, "test", errors);
            _test.True(errors.Any(error => error.Contains("EQA_REFERENCE_UNKNOWN_STATUS", StringComparison.Ordinal)),
                "显式非法状态引用仍严格拒绝。");

            var explicitStatus = Omit(new ApplyStatusActionPayloadJsonDto
            {
                SaveDcMode = "caster_spell", SaveDcSourceAbility = "agility", SaveDcBonus = 2,
            }, serializer.ApplyStatusActionPayloadJsonDto);
            _test.Eq(explicitStatus.SaveDcMode, "caster_spell", "显式动态DC模式保留。");
            _test.Eq(explicitStatus.SaveDcSourceAbility, "agility", "显式动态DC属性保留。");
            _test.Eq(explicitStatus.SaveDcBonus, 2, "显式动态DC加值保留。");

            var stealth = JsonSerializer.Deserialize("{\"profile_id\":\"passive\",\"operation\":\"none\"}",
                serializer.EquipmentStealthProfileJsonDto)!;
            _test.Eq(stealth.SkillId, "", "被动profile缺省skill为空。");
            _test.Eq(stealth.RequiredStatusId, "", "被动profile缺省状态门为空。");
            _test.Eq(stealth.EffectGroupId, "", "被动profile缺省效果组为空。");
            _test.Eq(stealth.UsageGroupId, "", "被动profile缺省次数组为空。");
            _test.Eq(stealth.ApCostOverride, -1, "省略AP覆盖保持-1，不会免费化技能。");
            var free = JsonSerializer.Deserialize("{\"profile_id\":\"free\",\"operation\":\"none\",\"ap_cost_override\":0}",
                serializer.EquipmentStealthProfileJsonDto)!;
            _test.Eq(free.ApCostOverride, 0, "显式0AP仍被保留。");
        }
        catch (Exception exception) { _test.Fail(exception.ToString()); }
        RequestTestExit(_test.Finish("Equipment JSON optional defaults regression"));
    }

    private static T Omit<T>(T value, JsonTypeInfo<T> metadata, params string[] omitted)
    {
        var json = JsonNode.Parse(JsonSerializer.Serialize(value, metadata))!.AsObject();
        foreach (string property in omitted) json.Remove(property);
        return JsonSerializer.Deserialize(json.ToJsonString(), metadata)!;
    }
}
