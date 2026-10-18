using System.Collections.Generic;
using Godot;
using GArray = Godot.Collections.Array;
using GDictionary = Godot.Collections.Dictionary;
using GDictArray = Godot.Collections.Array<Godot.Collections.Dictionary>;
using GIntArray = Godot.Collections.Array<int>;
using GStringArray = Godot.Collections.Array<string>;

/// <summary>
/// 单阶段命中预览数据。
/// </summary>
public readonly record struct AttackPreviewStage
{
	public readonly int HitRatePercent;
	public readonly int SuccessRatePercent;
	public readonly int BaseHitRatePercent;
	public readonly int RequiredRoll;
	public readonly int DisplayRequiredRoll;
	public readonly string PreviewText;
	public readonly int ReachProbabilityBasisPoints;
	public readonly int DamageMultiplierPercent;

	public AttackPreviewStage(
		int hitRatePercent,
		int successRatePercent,
		int baseHitRatePercent,
		int requiredRoll,
		int displayRequiredRoll,
		string previewText,
		int reachProbabilityBasisPoints = 10000,
		int damageMultiplierPercent = 100
	)
	{
		HitRatePercent = hitRatePercent;
		SuccessRatePercent = successRatePercent;
		BaseHitRatePercent = baseHitRatePercent;
		RequiredRoll = requiredRoll;
		DisplayRequiredRoll = displayRequiredRoll;
		PreviewText = previewText;
		ReachProbabilityBasisPoints = Mathf.Clamp(reachProbabilityBasisPoints, 0, 10000);
		DamageMultiplierPercent = Mathf.Max(damageMultiplierPercent, 1);
	}
}

/// <summary>
/// 攻击命中预览的强类型表示。
/// 替代原 GDictionary 承载的 build_skill_attack_preview /
/// build_repeat_attack_preview / build_force_hit_no_crit_attack_preview 结果。
/// </summary>
public class AttackPreviewData
{
	private readonly List<BattleAttackRollModifierSpec> _attackRollModifierBreakdown = new();
	private BattleTerrainAttackDisadvantageContribution _terrainAttackDisadvantage;

	public string SummaryText { get; set; } = "";

	public List<AttackPreviewStage> Stages { get; set; } = new();

	public int HitRatePercent { get; set; }
	public int SuccessRatePercent { get; set; }
	public int BaseHitRatePercent { get; set; }

	public bool ForceHitNoCrit { get; set; }
	public bool ForceCriticalOnHit { get; set; }
	public int DefenderCriticalDowngradeBasisPoints { get; set; }
	public bool CritLocked { get; set; }
	public BattleFatePreviewData FatePreview { get; set; }

	// 仅多段攻击有效
	public int BaseAttackBonus { get; set; }
	public int FollowUpAttackPenalty { get; set; }
	public int RepeatAttackExpectedDamageBasisPoints { get; set; }
	public int RepeatAttackPotentialDamageBasisPoints { get; set; }

	internal IReadOnlyList<BattleAttackRollModifierSpec> AttackRollModifierBreakdownTyped =>
		_attackRollModifierBreakdown;

	// BattleAttackCheckPolicyService 追加的 modifier 分解信息。公开属性只做 Godot 边界投影。
	public GDictArray AttackRollModifierBreakdown => BuildAttackRollModifierBreakdownPayload(
		_attackRollModifierBreakdown
	);

	public GDictionary TerrainAttackDisadvantage => BuildTerrainAttackDisadvantagePayload();
	internal BattleTerrainAttackDisadvantageContribution TerrainAttackDisadvantageTyped =>
		_terrainAttackDisadvantage;

	// Special profile 来源标记（如陨星雨等自定义预览）
	public string Source { get; set; } = "";

	public bool IsEmpty => Stages.Count == 0 && SuccessRatePercent == 0 && BaseHitRatePercent == 0 && string.IsNullOrEmpty(SummaryText);
	public int StageCount => Stages.Count;

	public GDictionary ToDictionary()
	{
		return new GDictionary
		{
			["summary_text"] = SummaryText ?? "",
			["source"] = Source ?? "",
			["hit_rate_percent"] = HitRatePercent,
			["success_rate_percent"] = SuccessRatePercent,
			["base_hit_rate_percent"] = BaseHitRatePercent,
			["force_hit_no_crit"] = ForceHitNoCrit,
			["force_critical_on_hit"] = ForceCriticalOnHit,
			["defender_critical_downgrade_basis_points"] = DefenderCriticalDowngradeBasisPoints,
			["crit_locked"] = CritLocked,
			["stage_hit_rates"] = StageHitRates,
			["stage_success_rates"] = StageSuccessRates,
			["stage_base_hit_rates"] = StageBaseHitRates,
			["stage_required_rolls"] = StageRequiredRolls,
			["stage_preview_texts"] = StagePreviewTexts,
			["stage_reach_probability_basis_points"] = StageReachProbabilityBasisPoints,
			["stage_damage_multiplier_percent"] = StageDamageMultiplierPercents,
			["repeat_attack_expected_damage_basis_points"] = RepeatAttackExpectedDamageBasisPoints,
			["repeat_attack_potential_damage_basis_points"] = RepeatAttackPotentialDamageBasisPoints,
			["attack_roll_modifier_breakdown"] = AttackRollModifierBreakdown,
			["terrain_attack_disadvantage"] = TerrainAttackDisadvantage,
		};
	}

	internal void SetTerrainAttackDisadvantage(
		BattleTerrainAttackDisadvantageContribution contribution
	)
	{
		_terrainAttackDisadvantage = contribution?.Clone();
	}

	private GDictionary BuildTerrainAttackDisadvantagePayload()
	{
		if (_terrainAttackDisadvantage?.IsValid != true)
			return new GDictionary();
		var cells = new Godot.Collections.Array<Vector2I>();
		foreach (Vector2I cell in _terrainAttackDisadvantage.AffectedRayCells)
			cells.Add(cell);
		return new GDictionary
		{
			["label"] = "沙尘：攻击劣势",
			["source_caster_unit_id"] = _terrainAttackDisadvantage.SourceCasterUnitId,
			["source_skill_id"] = _terrainAttackDisadvantage.SourceSkillId,
			["source_skill_level"] = _terrainAttackDisadvantage.SourceSkillLevel,
			["field_instance_id"] = _terrainAttackDisadvantage.FieldInstanceId,
			["field_creation_sequence"] = _terrainAttackDisadvantage.FieldCreationSequence,
			["affected_ray_cells"] = cells,
		};
	}

	public void SetAttackRollModifierBreakdown(
		IEnumerable<BattleAttackRollModifierSpec> specs
	)
	{
		_attackRollModifierBreakdown.Clear();
		if (specs == null)
		{
			return;
		}
		foreach (BattleAttackRollModifierSpec spec in specs)
		{
			if (spec != null)
			{
				_attackRollModifierBreakdown.Add(spec.Clone());
			}
		}
	}

	public void SetAttackRollModifierBreakdownPayload(GDictArray payload)
	{
		_attackRollModifierBreakdown.Clear();
		if (payload == null)
		{
			return;
		}
		foreach (Godot.Collections.Dictionary item in payload)
		{
			AddAttackRollModifierBreakdownPayloadDictionary(item);
		}
	}

	public GDictArray BuildAttackRollModifierBreakdownPayload()
	{
		return BuildAttackRollModifierBreakdownPayload(_attackRollModifierBreakdown);
	}

	public static GDictArray BuildAttackRollModifierBreakdownPayload(
		IEnumerable<BattleAttackRollModifierSpec> specs
	)
	{
		return BattleAttackRollModifierProjection.ProjectBreakdown(specs);
	}

	private void AddAttackRollModifierBreakdownPayloadDictionary(
		Godot.Collections.Dictionary payload
	)
	{
		BattleAttackRollModifierSpec spec =
			BattleAttackRollModifierSpec.FromPartialDictionary(payload);
		if (spec != null)
		{
			_attackRollModifierBreakdown.Add(spec);
		}
	}

	// ---- 便捷属性：按字段名返回数组，减少现有调用者的改动量 ----

	public GIntArray StageHitRates
	{
		get
		{
			var result = new GIntArray();
			foreach (var stage in Stages)
				result.Add(stage.HitRatePercent);
			return result;
		}
	}

	public GIntArray StageSuccessRates
	{
		get
		{
			var result = new GIntArray();
			foreach (var stage in Stages)
				result.Add(stage.SuccessRatePercent);
			return result;
		}
	}

	public GIntArray StageBaseHitRates
	{
		get
		{
			var result = new GIntArray();
			foreach (var stage in Stages)
				result.Add(stage.BaseHitRatePercent);
			return result;
		}
	}

	public GIntArray StageRequiredRolls
	{
		get
		{
			var result = new GIntArray();
			foreach (var stage in Stages)
				result.Add(stage.DisplayRequiredRoll);
			return result;
		}
	}

	public GStringArray StagePreviewTexts
	{
		get
		{
			var result = new GStringArray();
			foreach (var stage in Stages)
				result.Add(stage.PreviewText);
			return result;
		}
	}

	public GIntArray StageReachProbabilityBasisPoints
	{
		get
		{
			var result = new GIntArray();
			foreach (var stage in Stages)
				result.Add(stage.ReachProbabilityBasisPoints);
			return result;
		}
	}

	public GIntArray StageDamageMultiplierPercents
	{
		get
		{
			var result = new GIntArray();
			foreach (var stage in Stages)
				result.Add(stage.DamageMultiplierPercent);
			return result;
		}
	}
}
