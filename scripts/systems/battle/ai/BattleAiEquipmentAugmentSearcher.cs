using System;
using System.Collections.Generic;
using Godot;

internal sealed record BattleAiEquipmentAugmentSearchRequest(
    BattleAiContext Context,
    SkillDefinition SkillDefinition,
    IReadOnlyList<CombatEffectDefinition> EffectDefinitions,
    BattleCommand BaselineCommand,
    BattlePreview BaselinePreview,
    BattleAiScoreInput BaselineScoreInput,
    string BaselineLabel,
    Func<BattleCommand, BattlePreview, BattleAiScoreInput> ScoreCandidate,
    Action<string> OnLabelUpdated = null,
    Func<BattlePreview, bool> ValidateSpellBoostPreview = null,
    Func<BattleAiScoreInput, bool> AcceptsSpellBoostScore = null,
    AiActionTrace ActionTrace = null
);

internal sealed record BattleAiEquipmentAugmentSearchResult(
    BattleCommand Command,
    BattlePreview Preview,
    BattleAiScoreInput ScoreInput,
    string CandidateLabel,
    bool SpellModifierSelected,
    bool MeleeAugmentSelected,
    bool RangedAugmentSelected,
    bool HuntCaptureSelected
);

/// <summary>
/// Shared greedy equipment-augmentation option searcher used by Unit, Multi-Unit and Ground AI
/// skill evaluators so every targeting mode evaluates spell modifiers, melee charges/bursts,
/// ranged volleys and hunt capture options through the same canonical preview contract.
/// </summary>
internal static class BattleAiEquipmentAugmentSearcher
{
    internal static BattleAiEquipmentAugmentSearchResult Search(
        BattleAiEquipmentAugmentSearchRequest request
    )
    {
        ArgumentNullException.ThrowIfNull(request);

        BattleCommand command = request.BaselineCommand;
        BattlePreview preview = request.BaselinePreview;
        BattleAiScoreInput scoreInput = request.BaselineScoreInput;
        string candidateLabel = request.BaselineLabel ?? "";
        bool spellModifierSelected = false;
        bool meleeAugmentSelected = false;
        bool rangedAugmentSelected = false;
        bool huntCaptureSelected = false;

        if (
            request.Context == null
            || request.SkillDefinition == null
            || command == null
            || preview?.allowed != true
            || scoreInput == null
            || request.ScoreCandidate == null
        )
        {
            return new BattleAiEquipmentAugmentSearchResult(
                command,
                preview,
                scoreInput,
                candidateLabel,
                spellModifierSelected,
                meleeAugmentSelected,
                rangedAugmentSelected,
                huntCaptureSelected
            );
        }

        IReadOnlyList<CombatEffectDefinition> effectDefinitions =
            request.EffectDefinitions ?? Array.Empty<CombatEffectDefinition>();

        BattleEquipmentSpellOptionSnapshot equipmentSpellOption =
            request.Context.QueryEquipmentSpellOption(
                request.SkillDefinition,
                effectDefinitions
            );
        if (equipmentSpellOption.IsValid && equipmentSpellOption.Available)
        {
            BattleCommand boostedCommand = command.Clone();
            boostedCommand.SetEquipmentSpellModifierId(equipmentSpellOption.ModifierId);
            BattlePreview boostedPreview = request.Context.PreviewCommand(boostedCommand);
            bool previewAccepted =
                boostedPreview?.allowed == true
                && (
                    request.ValidateSpellBoostPreview == null
                    || request.ValidateSpellBoostPreview(boostedPreview)
                );
            BattleAiScoreInput boostedScoreInput = previewAccepted
                ? request.ScoreCandidate(boostedCommand, boostedPreview)
                : null;
            bool spendForLethalGain =
                BattleAiEquipmentSpellModifierPolicy.ShouldSpendRareUse(
                    scoreInput,
                    boostedScoreInput
                )
                && (
                    request.AcceptsSpellBoostScore == null
                    || request.AcceptsSpellBoostScore(boostedScoreInput)
                );
            if (spendForLethalGain)
            {
                command = boostedCommand;
                preview = boostedPreview;
                scoreInput = boostedScoreInput;
                candidateLabel =
                    $"{candidateLabel}（{equipmentSpellOption.DiceCount}D{equipmentSpellOption.DiceSides} 强化）";
                request.OnLabelUpdated?.Invoke(candidateLabel);
                request.ActionTrace?.Increment("equipment_spell_modifier_selected_count", 1);
                spellModifierSelected = true;
            }
        }

        BattleAiEquipmentMeleeChoice meleeChoice = BattleAiEquipmentMeleePolicy.SelectBest(
            request.Context,
            request.SkillDefinition,
            effectDefinitions,
            command,
            preview,
            scoreInput,
            request.ScoreCandidate
        );
        if (meleeChoice != null)
        {
            command = meleeChoice.Command;
            preview = meleeChoice.Preview;
            scoreInput = meleeChoice.ScoreInput;
            meleeAugmentSelected = true;
        }

        BattleAiEquipmentRangedAugmentChoice rangedChoice =
            BattleAiEquipmentRangedAugmentPolicy.SelectBest(
                request.Context,
                request.SkillDefinition,
                effectDefinitions,
                command,
                preview,
                scoreInput,
                request.ScoreCandidate
            );
        if (rangedChoice != null)
        {
            command = rangedChoice.Command;
            preview = rangedChoice.Preview;
            scoreInput = rangedChoice.ScoreInput;
            candidateLabel = rangedChoice.Mode == BattleEquipmentRangedAugmentMode.Focus
                ? $"{candidateLabel}（齐射·集火）"
                : $"{candidateLabel}（齐射·散射 {command.GetEquipmentRangedAugmentTargetUnitIds().Count} 次目标）";
            request.OnLabelUpdated?.Invoke(candidateLabel);
            request.ActionTrace?.Increment("equipment_ranged_augment_selected_count", 1);
            rangedAugmentSelected = true;
        }

        BattleAiHuntCaptureChoice captureChoice = BattleAiHuntCapturePolicy.SelectBest(
            request.Context,
            command,
            preview,
            scoreInput,
            request.ScoreCandidate
        );
        if (captureChoice != null)
        {
            command = captureChoice.Command;
            preview = captureChoice.Preview;
            scoreInput = captureChoice.ScoreInput;
            candidateLabel += captureChoice.Quote.Mode == EquipmentHuntCaptureMode.Complete
                ? "（完整收网）"
                : "（简式收网）";
            request.OnLabelUpdated?.Invoke(candidateLabel);
            request.ActionTrace?.Increment("hunt_capture_selected_count", 1);
            huntCaptureSelected = true;
        }

        return new BattleAiEquipmentAugmentSearchResult(
            command,
            preview,
            scoreInput,
            candidateLabel,
            spellModifierSelected,
            meleeAugmentSelected,
            rangedAugmentSelected,
            huntCaptureSelected
        );
    }
}
