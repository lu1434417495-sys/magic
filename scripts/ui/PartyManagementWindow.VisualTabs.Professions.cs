using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

public partial class PartyManagementWindow
{
    private static readonly StringName ProfessionBabFull = "full";
    private static readonly StringName ProfessionBabThreeQuarter = "three_quarter";
    private static readonly StringName ProfessionBabHalf = "half";
    private static readonly Color PromotionBannerReadyBg = new(0.056f, 0.084f, 0.068f, 0.96f);
    private static readonly Color PromotionReadyRecessBg = new(0.032f, 0.056f, 0.046f, 0.92f);

    // =========================================================================
    // Tab 3: 职业
    // =========================================================================

    private void BuildProfessionsVisualTab(PartyMemberState memberState, UnitProgress progression)
    {
        if (_professionsVisualRoot == null || !GodotObject.IsInstanceValid(_professionsVisualRoot))
            return;

        PartyUiStyleFactory.ClearVisualContainer(_professionsVisualRoot);

        if (progression == null)
        {
            PanelContainer missingCard = PartyUiStyleFactory.CreateEmptyStateCard("暂无职业数据。");
            missingCard.Name = "ProfessionEmptyStateCard";
            _professionsVisualRoot.AddChild(missingCard);
            return;
        }

        PartyManagementMemberView memberView =
            memberState != null ? GetMemberView(memberState.member_id) : null;
        IReadOnlyList<PartyPromotionReadyProfessionSnapshot> readyProfessions =
            memberView?.PromotionReadyProfessions
            ?? Array.Empty<PartyPromotionReadyProfessionSnapshot>();

        var readyMap = new Dictionary<StringName, PartyPromotionReadyProfessionSnapshot>();
        int fallbackOfferSum = 0;
        foreach (PartyPromotionReadyProfessionSnapshot ready in readyProfessions)
        {
            if (ready == null || ready.ProfessionId == (StringName)"")
                continue;
            if (!readyMap.ContainsKey(ready.ProfessionId))
                readyMap[ready.ProfessionId] = ready;
            fallbackOfferSum += Math.Max(0, ready.OfferCount);
        }

        int totalOfferCount = memberView != null && memberView.PromotionOfferCount > 0
            ? memberView.PromotionOfferCount
            : fallbackOfferSum;

        var visibleProfessions = new List<(StringName ProfessionId, UnitProfessionProgress Progress)>();
        foreach (StringName professionId in progression.GetSortedProfessionIdsTyped())
        {
            UnitProfessionProgress progress = progression.GetProfessionProgress(professionId);
            if (progress == null || progress.is_hidden)
                continue;
            visibleProfessions.Add((professionId, progress));
        }

        int activeCount = visibleProfessions.Count(entry => entry.Progress.is_active);
        StringName capturedMemberId = memberState?.member_id ?? _selected_member_id;

        _professionsVisualRoot.AddChild(
            BuildProfessionSummaryBanner(
                progression,
                visibleProfessions.Count,
                activeCount,
                readyProfessions.Count,
                totalOfferCount,
                capturedMemberId
            )
        );

        if (readyProfessions.Count > 0)
        {
            _professionsVisualRoot.AddChild(
                BuildPromotionReadySection(readyProfessions, totalOfferCount, capturedMemberId)
            );
        }

        _professionsVisualRoot.AddChild(
            BuildOwnedProfessionsSection(
                progression,
                visibleProfessions,
                activeCount,
                readyProfessions.Count > 0,
                readyMap,
                capturedMemberId
            )
        );
    }

    private PanelContainer BuildProfessionSummaryBanner(
        UnitProgress progression,
        int ownedCount,
        int activeCount,
        int readyCount,
        int totalOfferCount,
        StringName capturedMemberId
    )
    {
        bool hasReady = readyCount > 0;
        var banner = new PanelContainer
        {
            Name = "ProfessionSummaryBanner",
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            MouseFilter = Control.MouseFilterEnum.Pass,
        };
        banner.AddThemeStyleboxOverride(
            "panel",
            PartyUiStyleFactory.CreateBannerStyle(
                bg: hasReady ? PromotionBannerReadyBg : PartyUiStyleFactory.HeroBannerBg,
                accentBorder: hasReady ? PartyUiStyleFactory.AccentEmerald : PartyUiStyleFactory.BorderGold,
                padH: 14,
                padV: 11
            )
        );

        HBoxContainer layoutRow = CreateVisualHBox(12);
        banner.AddChild(layoutRow);

        HBoxContainer kpiRow = CreateVisualHBox(8);
        layoutRow.AddChild(kpiRow);

        kpiRow.AddChild(
            CreateProfessionKpiTile(
                "人物等级",
                $"Lv.{progression.character_level}",
                "各职业阶位总和",
                PartyUiStyleFactory.TextBrightGold,
                PartyUiStyleFactory.TextSubtle
            )
        );

        kpiRow.AddChild(
            CreateProfessionKpiTile(
                "已就职职业",
                ownedCount > 0 ? $"{activeCount} / {ownedCount}" : "未就职",
                "激活 / 已就职",
                ownedCount > 0 ? PartyUiStyleFactory.TextIvory : PartyUiStyleFactory.TextMuted,
                PartyUiStyleFactory.TextSubtle
            )
        );

        kpiRow.AddChild(
            CreateProfessionKpiTile(
                "可晋升职业",
                $"{readyCount} 项",
                hasReady ? $"{totalOfferCount} 个成长方案" : "继续培养技能",
                hasReady
                    ? PartyUiStyleFactory.AccentEmerald.Lerp(PartyUiStyleFactory.TextIvory, 0.28f)
                    : PartyUiStyleFactory.TextSubtle,
                hasReady ? PartyUiStyleFactory.TextGold : PartyUiStyleFactory.TextSubtle,
                highlightedAccent: hasReady ? PartyUiStyleFactory.AccentEmerald : (Color?)null
            )
        );

        if (hasReady)
        {
            var actionColumn = new VBoxContainer
            {
                Alignment = BoxContainer.AlignmentMode.Center,
                SizeFlagsHorizontal = Control.SizeFlags.ShrinkEnd,
                SizeFlagsVertical = Control.SizeFlags.ExpandFill,
                MouseFilter = Control.MouseFilterEnum.Pass,
            };
            actionColumn.AddThemeConstantOverride("separation", 4);

            var promoteButton = new Button
            {
                Name = "ProfessionBannerPromoteButton",
                Text = "前往职业晋升",
                ThemeTypeVariation = "ChroniclePrimary",
                CustomMinimumSize = new Vector2(128, 36),
                SizeFlagsVertical = Control.SizeFlags.ShrinkCenter,
                TooltipText = "打开职业晋升窗口，选择成长方案完成就职或升阶。",
            };
            PartyUiStyleFactory.ApplyCompactButtonStyles(promoteButton, primary: true);
            promoteButton.Pressed += () => RequestMemberPromotion(capturedMemberId);
            actionColumn.AddChild(promoteButton);

            layoutRow.AddChild(actionColumn);
        }

        return banner;
    }

    private static PanelContainer CreateProfessionKpiTile(
        string title,
        string value,
        string subText,
        Color valueColor,
        Color subColor,
        Color? highlightedAccent = null
    )
    {
        var tile = new PanelContainer
        {
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            MouseFilter = Control.MouseFilterEnum.Pass,
        };
        StyleBoxFlat style = highlightedAccent.HasValue
            ? PartyUiStyleFactory.CreateCardStyle(
                bg: PromotionReadyRecessBg,
                leftAccentWidth: 2,
                leftAccentColor: highlightedAccent.Value,
                padH: 10,
                padV: 7,
                cornerRadius: 3
            )
            : PartyUiStyleFactory.CreateCardStyle(
                bg: PartyUiStyleFactory.RecessBg,
                border: PartyUiStyleFactory.BorderSubtle,
                padH: 10,
                padV: 7,
                cornerRadius: 3
            );
        tile.AddThemeStyleboxOverride("panel", style);

        VBoxContainer body = CreateVisualVBox(2);
        tile.AddChild(body);

        body.AddChild(CreateVisualLabel(title, 11, PartyUiStyleFactory.TextMuted, wrap: false));
        body.AddChild(CreateVisualLabel(value, 19, valueColor, wrap: false));
        body.AddChild(CreateVisualLabel(subText, 11, subColor, wrap: false));

        return tile;
    }

    private VBoxContainer BuildPromotionReadySection(
        IReadOnlyList<PartyPromotionReadyProfessionSnapshot> readyProfessions,
        int totalOfferCount,
        StringName capturedMemberId
    )
    {
        var section = new VBoxContainer
        {
            Name = "PromotionReadySection",
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            MouseFilter = Control.MouseFilterEnum.Pass,
        };
        section.AddThemeConstantOverride("separation", 10);

        section.AddChild(
            PartyUiStyleFactory.CreateSectionHeader(
                "当前可晋升职业",
                $"已触发 {readyProfessions.Count} 个职业 · {totalOfferCount} 方案",
                PartyUiStyleFactory.AccentEmerald
            )
        );

        foreach (PartyPromotionReadyProfessionSnapshot ready in readyProfessions)
        {
            if (ready == null || ready.ProfessionId == (StringName)"")
                continue;
            section.AddChild(BuildPromotionReadyCard(ready, capturedMemberId));
        }

        return section;
    }

    private PanelContainer BuildPromotionReadyCard(
        PartyPromotionReadyProfessionSnapshot ready,
        StringName capturedMemberId
    )
    {
        Color crestAccent = ResolveProfessionAccentColor(ready.BabProgression, ready.HitDieSides);
        Color cardAccent = ready.IsNewProfessionUnlock
            ? PartyUiStyleFactory.AccentEmerald
            : PartyUiStyleFactory.BorderActive;

        (PanelContainer card, VBoxContainer body) = PartyUiStyleFactory.CreateCard(
            accentColor: cardAccent,
            highlighted: true,
            padH: 15,
            padV: 12
        );
        card.Name = $"PromotionReadyCard_{ready.ProfessionId}";
        body.AddThemeConstantOverride("separation", 8);

        // Top Header Row: Crest + Identity/Pills/Description + Action CTA
        HBoxContainer headerRow = CreateVisualHBox(12);
        body.AddChild(headerRow);

        string crestSub = ready.IsNewProfessionUnlock
            ? "新职"
            : $"{ready.CurrentRank}→{ready.TargetRank}";
        headerRow.AddChild(
            PartyUiStyleFactory.CreateProfessionCrestBox(
                ready.DisplayName,
                crestSub,
                crestAccent,
                size: 48
            )
        );

        VBoxContainer middleCol = CreateVisualVBox(5);
        headerRow.AddChild(middleCol);

        HFlowContainer titleRow = CreateVisualFlowRow(7, 4);
        titleRow.AddChild(
            CreateVisualLabel(
                ready.DisplayName,
                17,
                PartyUiStyleFactory.TextBrightGold,
                wrap: false
            )
        );
        titleRow.AddChild(
            PartyUiStyleFactory.CreatePill(
                ready.IsNewProfessionUnlock
                    ? $"新职业已触发 · 可就职 {ready.TargetRank} 阶"
                    : $"已触发晋升 · {ready.CurrentRank} 阶 → {ready.TargetRank} 阶",
                ready.IsNewProfessionUnlock
                    ? PartyUiStyleFactory.AccentEmerald
                    : PartyUiStyleFactory.BorderActive,
                fontSize: 12
            )
        );
        if (ready.HitDieSides > 0)
        {
            titleRow.AddChild(
                PartyUiStyleFactory.CreateCompactPill(
                    $"生命骰 1d{ready.HitDieSides}",
                    PartyUiStyleFactory.AccentHp
                )
            );
        }
        string babLabel = FormatBabProgressionLabel(ready.BabProgression);
        if (!string.IsNullOrEmpty(babLabel))
        {
            titleRow.AddChild(
                PartyUiStyleFactory.CreateCompactPill($"基础攻击 {babLabel}", crestAccent)
            );
        }
        titleRow.AddChild(
            PartyUiStyleFactory.CreateCompactPill(
                $"{ready.OfferCount} 个方案",
                PartyUiStyleFactory.BorderGold
            )
        );
        middleCol.AddChild(titleRow);

        if (!string.IsNullOrWhiteSpace(ready.Description))
        {
            middleCol.AddChild(
                CreateVisualLabel(ready.Description, 12, PartyUiStyleFactory.TextMuted)
            );
        }

        var actionCol = new VBoxContainer
        {
            Alignment = BoxContainer.AlignmentMode.Center,
            SizeFlagsHorizontal = Control.SizeFlags.ShrinkEnd,
            SizeFlagsVertical = Control.SizeFlags.ExpandFill,
            MouseFilter = Control.MouseFilterEnum.Pass,
        };
        var actionBtn = new Button
        {
            Name = $"PromotionReadyActionButton_{ready.ProfessionId}",
            Text = ready.IsNewProfessionUnlock ? "立即就职" : $"晋升 {ready.TargetRank} 阶",
            ThemeTypeVariation = "ChroniclePrimary",
            CustomMinimumSize = new Vector2(106, 34),
            SizeFlagsVertical = Control.SizeFlags.ShrinkCenter,
            TooltipText = ready.IsNewProfessionUnlock
                ? $"前往职业晋升界面完成「{ready.DisplayName}」首次就职。"
                : $"前往职业晋升界面将「{ready.DisplayName}」晋升至 {ready.TargetRank} 阶。",
        };
        PartyUiStyleFactory.ApplyCompactButtonStyles(actionBtn, primary: true);
        actionBtn.Pressed += () => RequestMemberPromotion(capturedMemberId);
        actionCol.AddChild(actionBtn);
        headerRow.AddChild(actionCol);

        // Triggered Growth Skills Strip
        if (ready.TriggerOptions != null && ready.TriggerOptions.Count > 0)
        {
            var triggerBox = new PanelContainer
            {
                SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
                MouseFilter = Control.MouseFilterEnum.Pass,
            };
            triggerBox.AddThemeStyleboxOverride(
                "panel",
                PartyUiStyleFactory.CreateAccentRecessStyle(
                    PartyUiStyleFactory.AccentEmerald,
                    bg: PromotionReadyRecessBg,
                    padH: 10,
                    padV: 7
                )
            );

            VBoxContainer triggerBody = CreateVisualVBox(5);
            triggerBox.AddChild(triggerBody);

            triggerBody.AddChild(
                CreateVisualLabel(
                    "已达门槛触发技能",
                    11,
                    PartyUiStyleFactory.AccentEmerald.Lerp(PartyUiStyleFactory.TextIvory, 0.35f),
                    wrap: false
                )
            );

            HFlowContainer chipFlow = CreateVisualFlowRow(6, 5);
            foreach (PartyPromotionTriggerPreview trigger in ready.TriggerOptions)
            {
                if (trigger == null)
                    continue;
                PanelContainer chip = PartyUiStyleFactory.CreatePill(
                    $"{trigger.TriggerSkillDisplayName} Lv.{trigger.TriggerSkillLevel}",
                    PartyUiStyleFactory.AccentEmerald,
                    fontSize: 12
                );
                chip.Name = $"PromotionTriggerChip_{ready.ProfessionId}_{trigger.TriggerSkillId}";
                chip.TooltipText = BuildTriggerChipTooltip(trigger);
                chipFlow.AddChild(chip);
            }
            triggerBody.AddChild(chipFlow);
            body.AddChild(triggerBox);
        }

        // Promotion Gains Preview Strip
        HFlowContainer gainsFlow = CreateVisualFlowRow(6, 5);
        gainsFlow.AddChild(
            PartyUiStyleFactory.CreateCompactPill("人物等级 +1", PartyUiStyleFactory.BorderActive)
        );
        int displayMaxRank = Math.Max(ready.MaxRank, ready.TargetRank);
        gainsFlow.AddChild(
            PartyUiStyleFactory.CreateCompactPill(
                $"职业阶位 {ready.CurrentRank} → {ready.TargetRank} / {displayMaxRank}",
                PartyUiStyleFactory.AccentEmerald
            )
        );
        if (ready.RacialHitDieCount > 0 && ready.RacialHitDieSides > 0 && ready.HitDieSides > 0)
        {
            gainsFlow.AddChild(
                PartyUiStyleFactory.CreateCompactPill(
                    $"生命上限 +{ready.RacialHitDieCount}d{ready.RacialHitDieSides} + 1d{ready.HitDieSides} + 2×体质修正",
                    PartyUiStyleFactory.AccentHp
                )
            );
        }
        else if (ready.HitDieSides > 0)
        {
            gainsFlow.AddChild(
                PartyUiStyleFactory.CreateCompactPill(
                    $"职业生命骰 +1d{ready.HitDieSides}",
                    PartyUiStyleFactory.AccentHp
                )
            );
        }
        if (ready.NextRankGrantedSkillIds != null && ready.NextRankGrantedSkillIds.Count > 0)
        {
            gainsFlow.AddChild(
                PartyUiStyleFactory.CreateCompactPill(
                    $"解锁授予技能：{_format_skill_id_list(ready.NextRankGrantedSkillIds)}",
                    PartyUiStyleFactory.AccentAzure
                )
            );
        }
        body.AddChild(gainsFlow);

        // Next Rank Features Preview
        if (ready.NextRankFeatureSummaries != null && ready.NextRankFeatureSummaries.Count > 0)
        {
            var featureBox = new PanelContainer
            {
                SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
                MouseFilter = Control.MouseFilterEnum.Pass,
            };
            featureBox.AddThemeStyleboxOverride(
                "panel",
                PartyUiStyleFactory.CreateAccentRecessStyle(
                    PartyUiStyleFactory.AccentAmber,
                    padH: 10,
                    padV: 7
                )
            );

            VBoxContainer featureBody = CreateVisualVBox(4);
            featureBox.AddChild(featureBody);
            featureBody.AddChild(
                CreateVisualLabel(
                    $"晋升至 {ready.TargetRank} 阶解锁职业特性",
                    11,
                    PartyUiStyleFactory.TextGold,
                    wrap: false
                )
            );
            foreach (string summary in ready.NextRankFeatureSummaries)
            {
                if (string.IsNullOrWhiteSpace(summary))
                    continue;
                featureBody.AddChild(
                    CreateVisualLabel($"◆ {summary}", 12, PartyUiStyleFactory.TextIvory)
                );
            }
            body.AddChild(featureBox);
        }

        return card;
    }

    private VBoxContainer BuildOwnedProfessionsSection(
        UnitProgress progression,
        List<(StringName ProfessionId, UnitProfessionProgress Progress)> visibleProfessions,
        int activeCount,
        bool hasReadyProfessions,
        Dictionary<StringName, PartyPromotionReadyProfessionSnapshot> readyMap,
        StringName capturedMemberId
    )
    {
        var section = new VBoxContainer
        {
            Name = "OwnedProfessionsSection",
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            MouseFilter = Control.MouseFilterEnum.Pass,
        };
        section.AddThemeConstantOverride("separation", 10);

        string badgeText = visibleProfessions.Count > 0
            ? $"激活 {activeCount} / 共 {visibleProfessions.Count} 职业"
            : "尚未就职";
        section.AddChild(
            PartyUiStyleFactory.CreateSectionHeader(
                "已就职职业",
                badgeText,
                visibleProfessions.Count > 0
                    ? PartyUiStyleFactory.BorderGold
                    : PartyUiStyleFactory.AccentSlate
            )
        );

        if (visibleProfessions.Count == 0)
        {
            if (hasReadyProfessions)
            {
                var hintCard = new PanelContainer
                {
                    Name = "ProfessionFirstUnlockHintCard",
                    SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
                    MouseFilter = Control.MouseFilterEnum.Pass,
                };
                hintCard.AddThemeStyleboxOverride(
                    "panel",
                    PartyUiStyleFactory.CreateAccentRecessStyle(
                        PartyUiStyleFactory.BorderGold,
                        padH: 14,
                        padV: 12
                    )
                );
                VBoxContainer hintBody = CreateVisualVBox(4);
                hintCard.AddChild(hintBody);
                hintBody.AddChild(
                    CreateVisualLabel(
                        "尚未完成首次就职，请从上方「当前可晋升职业」中选择一项开启职业之路。",
                        13,
                        PartyUiStyleFactory.TextGold
                    )
                );
                section.AddChild(hintCard);
            }
            else
            {
                PanelContainer emptyCard = PartyUiStyleFactory.CreateEmptyStateCard(
                    "尚未就职任何职业",
                    "将未用于成长的技能练至基础上限并满足职业技能数量等条件后，可晋升职业会自动显示在此处。"
                );
                emptyCard.Name = "ProfessionEmptyStateCard";
                section.AddChild(emptyCard);
            }

            return section;
        }

        var progressionService = new ProgressionService();
        progressionService.SetupDefinitions(progression, _skill_definitions, _profession_defs);
        IReadOnlyList<ActiveProfessionFeature> activeFeatures = ProfessionRankFeatureRules.Resolve(
            progression,
            _profession_defs
        );

        foreach ((StringName professionId, UnitProfessionProgress progress) in visibleProfessions)
        {
            readyMap.TryGetValue(professionId, out PartyPromotionReadyProfessionSnapshot readyEntry);
            section.AddChild(
                BuildOwnedProfessionCard(
                    progression,
                    progressionService,
                    activeFeatures,
                    professionId,
                    progress,
                    readyEntry,
                    capturedMemberId
                )
            );
        }

        return section;
    }

    private PanelContainer BuildOwnedProfessionCard(
        UnitProgress progression,
        ProgressionService progressionService,
        IReadOnlyList<ActiveProfessionFeature> activeFeatures,
        StringName professionId,
        UnitProfessionProgress progress,
        PartyPromotionReadyProfessionSnapshot readyEntry,
        StringName capturedMemberId
    )
    {
        ProfessionDefinition professionDef = GetTypedObject(_profession_defs, professionId);
        bool isActive = progress.is_active;
        bool isReady = readyEntry != null;
        int maxRank = professionDef != null && professionDef.MaxRank > 0
            ? professionDef.MaxRank
            : Math.Max(progress.rank, 1);

        Color crestAccent = ResolveProfessionAccentColor(
            professionDef?.BabProgression ?? (StringName)"",
            professionDef?.HitDieSides ?? 0
        );
        Color cardAccent = isReady
            ? PartyUiStyleFactory.AccentEmerald
            : (isActive ? PartyUiStyleFactory.BorderGold : PartyUiStyleFactory.AccentSlate);

        (PanelContainer card, VBoxContainer body) = PartyUiStyleFactory.CreateCard(
            accentColor: cardAccent,
            highlighted: isReady || isActive,
            padH: 15,
            padV: 12
        );
        card.Name = $"ProfessionCard_{professionId}";
        body.AddThemeConstantOverride("separation", 8);

        // Header Row: Crest + Title/Pills/RankBar + Optional Promote CTA
        HBoxContainer headerRow = CreateVisualHBox(12);
        body.AddChild(headerRow);

        string displayName = _get_profession_display_name(professionId);
        headerRow.AddChild(
            PartyUiStyleFactory.CreateProfessionCrestBox(
                displayName,
                $"{progress.rank} 阶",
                isActive ? crestAccent : PartyUiStyleFactory.AccentSlate,
                size: 48
            )
        );

        VBoxContainer headerCenter = CreateVisualVBox(6);
        headerRow.AddChild(headerCenter);

        HFlowContainer titleFlow = CreateVisualFlowRow(7, 4);
        titleFlow.AddChild(
            CreateVisualLabel(
                displayName,
                17,
                isActive ? PartyUiStyleFactory.TextBrightGold : PartyUiStyleFactory.TextIvory,
                wrap: false
            )
        );
        titleFlow.AddChild(
            PartyUiStyleFactory.CreatePill(
                $"{progress.rank} / {maxRank} 阶",
                PartyUiStyleFactory.BorderActive,
                fontSize: 12
            )
        );
        titleFlow.AddChild(
            PartyUiStyleFactory.CreatePill(
                isActive ? "激活中" : "未激活",
                isActive ? PartyUiStyleFactory.AccentEmerald : PartyUiStyleFactory.AccentSlate,
                fontSize: 12
            )
        );
        if (isReady)
        {
            titleFlow.AddChild(
                PartyUiStyleFactory.CreatePill(
                    $"可晋升 → {readyEntry.TargetRank} 阶",
                    PartyUiStyleFactory.AccentEmerald,
                    fontSize: 12
                )
            );
        }
        if (professionDef != null && professionDef.HitDieSides > 0)
        {
            titleFlow.AddChild(
                PartyUiStyleFactory.CreateCompactPill(
                    $"生命骰 1d{professionDef.HitDieSides}",
                    PartyUiStyleFactory.AccentHp
                )
            );
        }
        string babLabel = FormatBabProgressionLabel(professionDef?.BabProgression ?? (StringName)"");
        if (!string.IsNullOrEmpty(babLabel))
        {
            titleFlow.AddChild(
                PartyUiStyleFactory.CreateCompactPill($"基础攻击 {babLabel}", crestAccent)
            );
        }
        if (progress.inactive_reason != (StringName)"")
        {
            titleFlow.AddChild(
                PartyUiStyleFactory.CreateCompactPill(
                    $"原因：{progress.inactive_reason}",
                    PartyUiStyleFactory.AccentAmber
                )
            );
        }
        headerCenter.AddChild(titleFlow);

        ProgressBar rankBar = PartyUiStyleFactory.CreateProgressBar(
            progress.rank,
            maxRank,
            isReady
                ? PartyUiStyleFactory.AccentEmerald
                : (isActive ? PartyUiStyleFactory.BorderGold : PartyUiStyleFactory.AccentSlate),
            height: 7
        );
        rankBar.Name = $"ProfessionRankBar_{professionId}";
        headerCenter.AddChild(rankBar);

        if (isReady)
        {
            var ctaColumn = new VBoxContainer
            {
                Alignment = BoxContainer.AlignmentMode.Center,
                SizeFlagsHorizontal = Control.SizeFlags.ShrinkEnd,
                SizeFlagsVertical = Control.SizeFlags.ExpandFill,
                MouseFilter = Control.MouseFilterEnum.Pass,
            };
            var promoteBtn = new Button
            {
                Name = $"ProfessionOwnedPromoteButton_{professionId}",
                Text = "前往晋升",
                ThemeTypeVariation = "ChroniclePrimary",
                CustomMinimumSize = new Vector2(92, 32),
                SizeFlagsVertical = Control.SizeFlags.ShrinkCenter,
                TooltipText = $"前往职业晋升界面将「{displayName}」晋升至 {readyEntry.TargetRank} 阶。",
            };
            PartyUiStyleFactory.ApplyCompactButtonStyles(promoteBtn, primary: true);
            promoteBtn.Pressed += () => RequestMemberPromotion(capturedMemberId);
            ctaColumn.AddChild(promoteBtn);
            headerRow.AddChild(ctaColumn);
        }

        // Description
        if (professionDef != null && !string.IsNullOrWhiteSpace(professionDef.Description))
            body.AddChild(CreateVisualLabel(professionDef.Description, 12, PartyUiStyleFactory.TextMuted));

        // Attribute Modifiers
        List<string> modifierLines = _build_modifier_lines(
            professionDef?.AttributeModifiers,
            progress.rank
        );
        if (modifierLines.Count > 0)
        {
            HFlowContainer modFlow = CreateVisualFlowRow(6, 4);
            foreach (string mod in modifierLines)
            {
                modFlow.AddChild(
                    PartyUiStyleFactory.CreatePill(mod, PartyUiStyleFactory.BorderGold, fontSize: 12)
                );
            }
            body.AddChild(modFlow);
        }

        // Active Profession Features
        var ownFeatures = activeFeatures
            .Where(f => f.SourceProfessionId == professionId)
            .ToList();
        if (ownFeatures.Count > 0)
        {
            foreach (ActiveProfessionFeature feature in ownFeatures)
            {
                var featBox = new PanelContainer
                {
                    SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
                    MouseFilter = Control.MouseFilterEnum.Pass,
                };
                featBox.AddThemeStyleboxOverride(
                    "panel",
                    PartyUiStyleFactory.CreateAccentRecessStyle(
                        PartyUiStyleFactory.AccentAmber,
                        padH: 10,
                        padV: 7
                    )
                );
                VBoxContainer featBody = CreateVisualVBox(3);
                featBox.AddChild(featBody);
                featBody.AddChild(
                    CreateVisualLabel(
                        $"{feature.Rank} 阶特性 · {feature.DisplayName}",
                        13,
                        PartyUiStyleFactory.TextGold
                    )
                );
                string effectText = ProfessionRankFeatureDisplayText.DescribeEffect(feature.Effect);
                if (!string.IsNullOrWhiteSpace(effectText))
                    featBody.AddChild(CreateVisualLabel(effectText, 12, PartyUiStyleFactory.TextIvory));
                body.AddChild(featBox);
            }
        }

        // Next Rank Requirements Block
        if (isReady)
        {
            var readyCallout = new PanelContainer
            {
                Name = $"ProfessionNextRankCard_{professionId}",
                SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
                MouseFilter = Control.MouseFilterEnum.Pass,
            };
            readyCallout.AddThemeStyleboxOverride(
                "panel",
                PartyUiStyleFactory.CreateAccentRecessStyle(
                    PartyUiStyleFactory.AccentEmerald,
                    bg: PromotionReadyRecessBg,
                    padH: 11,
                    padV: 8
                )
            );
            VBoxContainer calloutBody = CreateVisualVBox(4);
            readyCallout.AddChild(calloutBody);
            calloutBody.AddChild(
                CreateVisualLabel(
                    $"◆ 已满足 {readyEntry.TargetRank} 阶全部晋升条件",
                    12,
                    PartyUiStyleFactory.AccentEmerald.Lerp(PartyUiStyleFactory.TextIvory, 0.35f),
                    wrap: false
                )
            );
            if (readyEntry.TriggerOptions != null && readyEntry.TriggerOptions.Count > 0)
            {
                string triggerList = string.Join(
                    "、",
                    readyEntry.TriggerOptions.Select(
                        t => $"{t.TriggerSkillDisplayName} Lv.{t.TriggerSkillLevel}"
                    )
                );
                calloutBody.AddChild(
                    CreateVisualLabel($"可触发技能：{triggerList}", 12, PartyUiStyleFactory.TextIvory)
                );
            }
            body.AddChild(readyCallout);
        }
        else
        {
            PromotionRequirementProgress requirements =
                progressionService.GetPromotionRequirementProgress(professionId);
            if (requirements != null)
            {
                var reqBox = new PanelContainer
                {
                    Name = $"ProfessionNextRankCard_{professionId}",
                    SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
                    MouseFilter = Control.MouseFilterEnum.Pass,
                };
                reqBox.AddThemeStyleboxOverride(
                    "panel",
                    PartyUiStyleFactory.CreateAccentRecessStyle(
                        PartyUiStyleFactory.AccentAzure,
                        padH: 11,
                        padV: 8
                    )
                );
                VBoxContainer reqBody = CreateVisualVBox(6);
                reqBox.AddChild(reqBody);

                HFlowContainer reqHeader = CreateVisualFlowRow(8, 4);
                reqHeader.AddChild(
                    PartyUiStyleFactory.CreatePill(
                        $"下次晋升 · {requirements.TargetRank} 阶",
                        PartyUiStyleFactory.AccentAzure,
                        fontSize: 11
                    )
                );
                reqHeader.AddChild(
                    CreateVisualLabel(
                        "培养一项未消费成长技能至其基础门槛。",
                        12,
                        PartyUiStyleFactory.TextMuted
                    )
                );
                reqBody.AddChild(reqHeader);

                foreach (PromotionTagRequirementProgress rule in requirements.TagRequirements)
                {
                    string ruleLabel = rule.Requirement.RequirePreviousProfessionPromotion ? "旧核心深修"
                        : rule.Requirement.SkillStateKind == TagRequirementSkillState.CoreMax ? "当前满级核心"
                        : rule.Requirement.SelectionRoleKind == TagRequirementSelectionRole.Qualifier ? "已学资格技能"
                        : "合格职业核心";
                    string bookSuffix = rule.Requirement.LearnSourceFilterKind == TagRequirementLearnSourceFilter.Book
                        ? "（仅计技能书）"
                        : "";
                    bool satisfied = rule.Deficit <= 0;

                    VBoxContainer ruleBlock = CreateVisualVBox(4);
                    HBoxContainer ruleRow = CreateVisualHBox(8);

                    Label ruleNameLabel = CreateVisualLabel(
                        $"{ruleLabel}{bookSuffix}",
                        12,
                        PartyUiStyleFactory.TextIvory
                    );
                    ruleNameLabel.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
                    ruleRow.AddChild(ruleNameLabel);

                    ruleRow.AddChild(
                        CreateVisualLabel(
                            $"{rule.CurrentCount} / {rule.Requirement.Count}",
                            12,
                            satisfied ? PartyUiStyleFactory.AccentEmerald : PartyUiStyleFactory.TextMuted,
                            wrap: false
                        )
                    );
                    ruleRow.AddChild(
                        PartyUiStyleFactory.CreateCompactPill(
                            satisfied ? "已达标" : $"差 {rule.Deficit}",
                            satisfied ? PartyUiStyleFactory.AccentEmerald : PartyUiStyleFactory.AccentAmber
                        )
                    );
                    ruleBlock.AddChild(ruleRow);

                    ruleBlock.AddChild(
                        PartyUiStyleFactory.CreateProgressBar(
                            rule.CurrentCount,
                            Math.Max(rule.Requirement.Count, 1),
                            satisfied ? PartyUiStyleFactory.AccentEmerald : PartyUiStyleFactory.AccentAmber,
                            height: 6
                        )
                    );
                    if (rule.Requirement.RequirePreviousProfessionPromotion)
                    {
                        ruleBlock.AddChild(
                            CreateVisualLabel(
                                $"补练此前用于本职业晋升的现有核心：当前等级、上限均至少 {rule.Requirement.MinSkillLevel} 且满级；本次新成长不计入。",
                                11,
                                PartyUiStyleFactory.TextSubtle
                            )
                        );
                    }
                    reqBody.AddChild(ruleBlock);
                }
                body.AddChild(reqBox);
            }
            else if (progress.rank >= maxRank)
            {
                HFlowContainer maxRow = CreateVisualFlowRow(6, 4);
                maxRow.AddChild(
                    PartyUiStyleFactory.CreatePill("已达最高阶位", PartyUiStyleFactory.BorderGold, fontSize: 12)
                );
                body.AddChild(maxRow);
            }
        }

        // Core & Granted Skills
        if (progress.core_skill_ids.Count > 0 || progress.granted_skill_ids.Count > 0)
        {
            HFlowContainer skillPills = CreateVisualFlowRow(6, 5);
            foreach (StringName skillId in progress.core_skill_ids)
            {
                skillPills.AddChild(
                    PartyUiStyleFactory.CreateCompactPill(
                        $"核心 · {FormatSkillLabelWithLevel(progression, skillId)}",
                        PartyUiStyleFactory.BorderGold
                    )
                );
            }
            foreach (StringName skillId in progress.granted_skill_ids)
            {
                skillPills.AddChild(
                    PartyUiStyleFactory.CreateCompactPill(
                        $"授予 · {FormatSkillLabelWithLevel(progression, skillId)}",
                        PartyUiStyleFactory.AccentAzure
                    )
                );
            }
            body.AddChild(skillPills);
        }

        // Promotion History Timeline
        if (progress.PromotionHistoryTyped.Count > 0)
        {
            var timelineBox = new PanelContainer
            {
                Name = $"ProfessionHistoryCard_{professionId}",
                SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
                MouseFilter = Control.MouseFilterEnum.Pass,
            };
            timelineBox.AddThemeStyleboxOverride(
                "panel",
                PartyUiStyleFactory.CreateAccentRecessStyle(
                    PartyUiStyleFactory.BorderGold,
                    padH: 11,
                    padV: 8
                )
            );
            VBoxContainer timelineBody = CreateVisualVBox(6);
            timelineBox.AddChild(timelineBody);
            timelineBody.AddChild(
                CreateVisualLabel("晋升历程", 12, PartyUiStyleFactory.TextGold, wrap: false)
            );

            foreach (ProfessionPromotionRecord record in progress.PromotionHistoryTyped)
            {
                VBoxContainer milestone = CreateVisualVBox(3);
                HFlowContainer milestoneHead = CreateVisualFlowRow(6, 3);
                milestoneHead.AddChild(
                    PartyUiStyleFactory.CreateCompactPill(
                        $"{record.new_rank} 阶",
                        PartyUiStyleFactory.BorderGold
                    )
                );
                milestoneHead.AddChild(
                    CreateVisualLabel(
                        $"触发技能：{_get_skill_display_name(record.growth_trigger_skill_id)} Lv.{record.growth_trigger_level}",
                        12,
                        PartyUiStyleFactory.TextIvory,
                        wrap: false
                    )
                );
                milestone.AddChild(milestoneHead);

                if (record.consumed_skill_ids.Count > 0)
                {
                    milestone.AddChild(
                        CreateVisualLabel(
                            $"已用于成长：{_format_skill_id_list(record.consumed_skill_ids)}",
                            11,
                            PartyUiStyleFactory.TextMuted
                        )
                    );
                }
                if (record.qualifier_skill_ids.Count > 0)
                {
                    milestone.AddChild(
                        CreateVisualLabel(
                            $"资格技能：{_format_skill_id_list(record.qualifier_skill_ids)}",
                            11,
                            PartyUiStyleFactory.TextSubtle
                        )
                    );
                }
                timelineBody.AddChild(milestone);
            }
            body.AddChild(timelineBox);
        }

        return card;
    }

    private void RequestMemberPromotion(StringName memberId)
    {
        StringName targetId = memberId != (StringName)"" ? memberId : _selected_member_id;
        if (targetId == (StringName)"")
            return;
        EmitSignal(SignalName.promotion_requested, targetId);
    }

    private string FormatSkillLabelWithLevel(UnitProgress progression, StringName skillId)
    {
        string name = _get_skill_display_name(skillId);
        UnitSkillProgress skillProgress = progression?.GetSkillProgress(skillId);
        if (skillProgress != null && skillProgress.is_learned && skillProgress.skill_level > 0)
            return $"{name} Lv.{skillProgress.skill_level}";
        return name;
    }

    private string BuildTriggerChipTooltip(PartyPromotionTriggerPreview trigger)
    {
        var lines = new List<string>
        {
            $"触发成长技能：{trigger.TriggerSkillDisplayName}（当前 Lv.{trigger.TriggerSkillLevel} / 门槛 Lv.{trigger.TriggerMilestoneLevel}）",
        };
        if (trigger.AssignedCoreSkillIds != null && trigger.AssignedCoreSkillIds.Count > 0)
            lines.Add($"计入职业核心：{_format_skill_id_list(trigger.AssignedCoreSkillIds)}");
        if (trigger.QualifierSkillIds != null && trigger.QualifierSkillIds.Count > 0)
            lines.Add($"资格技能：{_format_skill_id_list(trigger.QualifierSkillIds)}");
        return string.Join("\n", lines);
    }

    private static Color ResolveProfessionAccentColor(StringName babProgression, int hitDieSides)
    {
        if (babProgression == ProfessionBabFull || hitDieSides >= 10)
            return PartyUiStyleFactory.AccentAmber;
        if (babProgression == ProfessionBabThreeQuarter || hitDieSides >= 8)
            return PartyUiStyleFactory.AccentEmerald;
        if (babProgression == ProfessionBabHalf)
            return PartyUiStyleFactory.AccentAzure;
        return PartyUiStyleFactory.BorderGold;
    }

    private static string FormatBabProgressionLabel(StringName babProgression)
    {
        if (babProgression == ProfessionBabFull)
            return "全额 (+1/阶)";
        if (babProgression == ProfessionBabThreeQuarter)
            return "3/4 (+0.75/阶)";
        if (babProgression == ProfessionBabHalf)
            return "半额 (+0.5/阶)";
        string raw = babProgression.ToString();
        return string.IsNullOrWhiteSpace(raw) ? "" : raw;
    }
}
