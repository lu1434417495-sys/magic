using System;
using System.Collections.Generic;
using System.Globalization;
using Godot;

public sealed partial class GameRuntimeFacade
{
    private static readonly StringName OverworldTerrainTag = "overworld";
    private static readonly StringName UnknownSubmapTerrainTag = "unknown_submap";
    private static readonly IReadOnlyDictionary<StringName, WorldHoverRiskLevel>
        EmptyEncounterRiskLevels = new Dictionary<StringName, WorldHoverRiskLevel>();
    private const int MaxHoverSettlementServiceLabels = 5;

    internal IReadOnlyDictionary<StringName, WorldHoverRiskLevel> BuildVisibleEncounterRiskLevelsTyped()
    {
        if (_fog_system == null)
            return EmptyEncounterRiskLevels;
        IReadOnlyList<EncounterAnchorData> anchors = GetActiveWorldRuntimeData()?.EncounterAnchors;
        if (anchors == null || anchors.Count == 0)
            return EmptyEncounterRiskLevels;

        _fog_system.GetFactionFogSets(
            _player_faction_id,
            out IReadOnlySet<Vector2I> visibleCoords,
            out _,
            out _
        );
        if (visibleCoords.Count == 0)
            return EmptyEncounterRiskLevels;

        EncounterChallengeCatalog challengeCatalog = null;
        int partyLevel = 1;
        Dictionary<StringName, WorldHoverRiskLevel> riskLevels = null;
        for (int i = 0; i < anchors.Count; i++)
        {
            EncounterAnchorData anchor = anchors[i];
            if (
                anchor == null
                || anchor.is_cleared
                || anchor.entity_id == null
                || anchor.entity_id.IsEmpty
                || !visibleCoords.Contains(anchor.world_coord)
            )
            {
                continue;
            }
            if (challengeCatalog == null)
            {
                challengeCatalog = GetOrBuildEncounterChallengeCatalog();
                partyLevel = ResolveHighestPartyMemberLevel();
                riskLevels = new Dictionary<StringName, WorldHoverRiskLevel>();
            }
            double maxCr = challengeCatalog.GetMaxChallengeRating(
                anchor.encounter_profile_id,
                anchor.growth_stage
            );
            bool hasFiniteCr = !double.IsInfinity(maxCr) && !double.IsNaN(maxCr);
            riskLevels[anchor.entity_id] = hasFiniteCr
                ? ResolveHoverRiskLevel(maxCr, partyLevel)
                : WorldHoverRiskLevel.None;
        }
        return riskLevels != null && riskLevels.Count > 0 ? riskLevels : EmptyEncounterRiskLevels;
    }

    public WorldWeatherSnapshot GetCurrentWorldWeather() =>
        WorldWeatherScheduleService.Resolve(BuildCurrentWorldWeatherQuery());

    public string GetCurrentWorldWeatherSummaryText()
    {
        WorldWeatherSnapshot weather = GetCurrentWorldWeather();
        string locationNote = weather.AllowsNaturalWeather ? "" : "（当前位置无自然天气）";
        return $"当前天气：{weather.DisplayName}{locationNote}";
    }

    public IReadOnlyList<StringName> GetCurrentWorldEnvironmentTagsTyped() =>
        GetCurrentWorldWeather().EnvironmentTags;

    public static IReadOnlyList<StringName> BuildWorldBattleEnvironmentTags(
        long worldSeed,
        Vector2I worldCoord,
        StringName terrainTag,
        int worldStep,
        WorldWeatherLocationKind locationKind
    ) =>
        WorldWeatherScheduleService.ResolveEnvironmentTags(
            new WorldWeatherQuery
            {
                WorldSeed = worldSeed,
                WorldCoord = worldCoord,
                TerrainTag = terrainTag,
                WorldStep = worldStep,
                LocationKind = locationKind,
            }
        );

    public ExplorationToolSnapshot GetExplorationToolSnapshot(StringName memberId)
    {
        EquipmentExplorationModifierSnapshot modifiers = ResolveExplorationModifiers(memberId);
        WorldWeatherQuery query = BuildCurrentWorldWeatherQuery();
        return new ExplorationToolSnapshot
        {
            CurrentWeather = WorldWeatherScheduleService.Resolve(query),
            CanForecastWeather = modifiers.HasWeatherForecast,
            WeatherForecast = modifiers.HasWeatherForecast
                ? WorldWeatherScheduleService.ForecastNextSteps(query)
                : Array.Empty<WorldWeatherSnapshot>(),
            AbilityCheckBonuses = modifiers.AbilityCheckBonuses,
        };
    }

    public AbilityCheckResult RunManualAbilityCheck(
        StringName memberId,
        AbilityCheckKind checkKind,
        int difficultyClass,
        IAbilityCheckD20Roller roller = null
    )
    {
        PartyMemberState member = _party_state?.GetMemberState(memberId);
        if (member == null || checkKind == AbilityCheckKind.Unknown || difficultyClass < 1)
            return AbilityCheckResult.Invalid;

        EquipmentExplorationModifierSnapshot modifiers =
            ResolveExplorationModifiers(member.member_id);
        return AbilityCheckService.Resolve(
            checkKind,
            difficultyClass,
            GetMemberAttributeSnapshot(member.member_id),
            modifiers.AbilityCheckBonuses,
            GetCurrentWorldEnvironmentTagsTyped(),
            roller
        );
    }

    internal WorldHoverCellInfo GetWorldHoverCellInfoTyped(Vector2I coord)
    {
        if (
            _generation_definition == null
            || _grid_system == null
            || _fog_system == null
            || !_grid_system.IsCellInsideWorld(coord)
        )
        {
            return WorldHoverCellInfo.Empty;
        }

        WorldMapFogStateKind fogState = WorldMapFogSystem.ToFogStateKind(
            _fog_system.GetFogState(coord, _player_faction_id)
        );
        int dist = Math.Abs(coord.X - _player_coord.X) + Math.Abs(coord.Y - _player_coord.Y);
        if (fogState == WorldMapFogStateKind.Unexplored)
        {
            return new WorldHoverCellInfo(
                coord,
                fogState,
                dist,
                false,
                "未探索区域",
                $"({coord.X}, {coord.Y})",
                "尚无侦察情报",
                "靠近以驱散迷雾"
            );
        }

        // 1. Settlement (visible or explored)
        WorldMapSettlementData settlement = _world_map_data_context.GetSettlementAt(coord);
        if (!settlement.IsEmpty)
        {
            SettlementOverviewWindowData overview = GetSettlementOverviewWindowData(
                settlement.SettlementId
            );
            string tierLabel = ResolveSettlementTierLabel(
                settlement.SettlementId,
                overview?.TierName
            );
            bool visited = IsSettlementVisited(settlement.SettlementId);
            string subtitle = $"{tierLabel} · {(visited ? "已造访" : "未造访")}";
            string details = BuildSettlementHoverDetails(settlement.SettlementId, overview);
            string actionHint =
                fogState == WorldMapFogStateKind.Visible
                    ? "左键/Enter：进入据点"
                    : "左键：寻路前往";
            return new WorldHoverCellInfo(
                coord,
                fogState,
                dist,
                true,
                settlement.DisplayNameOrFallback("据点"),
                subtitle,
                details,
                actionHint,
                WorldHoverRiskLevel.Safe
            );
        }

        // 2. EncounterAnchor (only when visible and not cleared)
        if (fogState == WorldMapFogStateKind.Visible)
        {
            EncounterAnchorData anchor = _get_encounter_anchor_at(coord);
            if (anchor != null && !anchor.is_cleared)
                return BuildEncounterHoverInfo(coord, fogState, dist, anchor);
        }

        // 3. ResourceNode (visible or explored)
        WorldMapResourceNodeData node = _world_map_data_context.GetResourceNodeAt(coord);
        if (node != null && node.Exists)
        {
            string itemName = GetItemDisplayName(node.YieldItemId);
            string subtitle = $"{itemName} · 剩余 {node.RemainingCharges}/{node.MaxCharges} 次";
            bool inRange = IsChebyshevWithinOne(coord, _player_coord);
            string details =
                node.RemainingCharges <= 0
                    ? "资源已采集殆尽"
                    : (inRange ? "已在采集范围内" : "需靠近至相邻格采集");
            string actionHint =
                node.RemainingCharges > 0 && inRange && fogState == WorldMapFogStateKind.Visible
                    ? "左键/Enter：采集资源"
                    : "左键：寻路前往";
            return new WorldHoverCellInfo(
                coord,
                fogState,
                dist,
                true,
                node.DisplayName,
                subtitle,
                details,
                actionHint,
                WorldHoverRiskLevel.Safe
            );
        }

        // 4. WorldEvent (visible or explored, discovered)
        WorldMapEventData worldEvent = _world_map_data_context.GetWorldEventAt(coord);
        if (worldEvent != null && worldEvent.IsDiscovered)
        {
            string title = ResolveWorldEventDisplayName(worldEvent, "世界事件");
            string subtitle = worldEvent.IsTriggerableSubmapEntry ? "子地图入口" : "世界事件";
            string details = coord == _player_coord ? "当前位于入口处" : "踏入该格可触发交互";
            string actionHint = coord == _player_coord ? "Enter：进入入口" : "左键：寻路前往";
            return new WorldHoverCellInfo(
                coord,
                fogState,
                dist,
                true,
                title,
                subtitle,
                details,
                actionHint
            );
        }

        // 5. WorldNpc (only when visible)
        if (fogState == WorldMapFogStateKind.Visible)
        {
            WorldMapNpcData npc = _world_map_data_context.GetWorldNpcAt(coord);
            if (npc != null && !npc.IsEmpty)
            {
                string title = string.IsNullOrWhiteSpace(npc.DisplayName)
                    ? "野外人物"
                    : npc.DisplayName;
                string details = !string.IsNullOrWhiteSpace(npc.FacilityName)
                    ? npc.FacilityName
                    : "";
                return new WorldHoverCellInfo(
                    coord,
                    fogState,
                    dist,
                    true,
                    title,
                    "野外人物",
                    details,
                    "右键：查看人物信息 / 左键：寻路",
                    WorldHoverRiskLevel.Safe
                );
            }
        }

        // 6. Empty discovered ground
        return new WorldHoverCellInfo(
            coord,
            fogState,
            dist,
            false,
            fogState == WorldMapFogStateKind.Visible ? "荒原空地" : "已探索荒原",
            $"({coord.X}, {coord.Y})",
            "",
            coord == _player_coord ? "当前所在位置" : $"左键：寻路前往（{dist}步）"
        );
    }

    private IReadOnlyList<WorldPartyMemberSummaryViewModel> BuildWorldPartyMemberSummaryViewModels()
    {
        if (
            _party_state == null
            || _party_state.active_member_ids == null
            || _party_state.active_member_ids.Count == 0
        )
        {
            return Array.Empty<WorldPartyMemberSummaryViewModel>();
        }

        StringName hpMaxAttrId = AttributeService.ToStringName(AttributeIdKind.HpMax);
        var members = new List<WorldPartyMemberSummaryViewModel>(_party_state.active_member_ids.Count);
        foreach (StringName memberId in _party_state.active_member_ids)
        {
            PartyMemberState member = _party_state.GetMemberState(memberId);
            if (member == null)
                continue;
            AttributeSnapshot snapshot = GetMemberAttributeSnapshot(member.member_id);
            int snapshotMaxHp = snapshot != null ? snapshot.GetValue(hpMaxAttrId) : 0;
            int maxHp = snapshotMaxHp > 0 ? snapshotMaxHp : Math.Max(member.current_hp, 1);
            members.Add(
                new WorldPartyMemberSummaryViewModel(
                    member.member_id,
                    GetMemberDisplayNameInternal(member.member_id),
                    Math.Max(member.current_hp, 0),
                    maxHp,
                    member.is_dead,
                    member.member_id == _party_state.leader_member_id
                )
            );
        }
        return members.AsReadOnly();
    }

    private void ResolvePartyWeatherForecast(out bool hasForecast, out StringName memberId)
    {
        hasForecast = false;
        memberId = "";
        if (_party_state?.active_member_ids == null)
            return;

        foreach (StringName candidateId in _party_state.active_member_ids)
        {
            if (candidateId == null || candidateId.IsEmpty)
                continue;
            if (ResolveExplorationModifiers(candidateId).HasWeatherForecast)
            {
                hasForecast = true;
                memberId = candidateId;
                return;
            }
        }
    }

    private string BuildCurrentCellSummary()
    {
        if (_world_map_data_context != null)
        {
            WorldMapSettlementData settlement = _world_map_data_context.GetSettlementAt(
                _player_coord
            );
            if (!settlement.IsEmpty)
            {
                string tierLabel = ResolveSettlementTierLabel(settlement.SettlementId);
                return $"{settlement.DisplayNameOrFallback("据点")}（{tierLabel}）";
            }

            WorldMapResourceNodeData node = _world_map_data_context.GetResourceNodeAt(
                _player_coord
            );
            if (node != null && node.Exists)
                return $"{node.DisplayName}（剩余 {node.RemainingCharges}/{node.MaxCharges}）";

            WorldMapEventData evt = GetTriggerableWorldEventAt(_player_coord);
            if (evt != null)
                return ResolveWorldEventDisplayName(evt, "世界事件");

            WorldMapNpcData npc = _world_map_data_context.GetWorldNpcAt(_player_coord);
            if (npc != null && !npc.IsEmpty)
                return string.IsNullOrWhiteSpace(npc.DisplayName) ? "野外人物" : npc.DisplayName;
        }

        return $"野外 · ({_player_coord.X}, {_player_coord.Y})";
    }

    private WorldContextActionViewModel ResolveCurrentWorldContextAction()
    {
        if (
            _generation_definition == null
            || _world_map_data_context == null
            || _fog_system == null
        )
        {
            return WorldContextActionViewModel.None;
        }

        bool selectedVisible = _fog_system.IsVisible(_selected_coord, _player_faction_id);
        bool playerVisible = _fog_system.IsVisible(_player_coord, _player_faction_id);

        // 1. Visible settlement at _selected_coord or _player_coord
        if (selectedVisible)
        {
            WorldMapSettlementData selectedSettlement = _world_map_data_context.GetSettlementAt(
                _selected_coord
            );
            if (!selectedSettlement.IsEmpty)
            {
                return new WorldContextActionViewModel(
                    WorldContextActionKind.EnterSettlement,
                    $"进入{selectedSettlement.DisplayNameOrFallback("据点")} · Enter",
                    _selected_coord,
                    true
                );
            }
        }
        if (_selected_coord != _player_coord && playerVisible)
        {
            WorldMapSettlementData playerSettlement = _world_map_data_context.GetSettlementAt(
                _player_coord
            );
            if (!playerSettlement.IsEmpty)
            {
                return new WorldContextActionViewModel(
                    WorldContextActionKind.EnterSettlement,
                    $"进入{playerSettlement.DisplayNameOrFallback("据点")} · Enter",
                    _player_coord,
                    true
                );
            }
        }

        // 2. Visible resource node with RemainingCharges > 0 at _selected_coord (Chebyshev <= 1) or _player_coord
        if (selectedVisible && IsChebyshevWithinOne(_selected_coord, _player_coord))
        {
            WorldMapResourceNodeData selectedNode = _world_map_data_context.GetResourceNodeAt(
                _selected_coord
            );
            if (selectedNode != null && selectedNode.Exists && selectedNode.RemainingCharges > 0)
            {
                return new WorldContextActionViewModel(
                    WorldContextActionKind.HarvestResource,
                    $"采集{selectedNode.DisplayName} · Enter",
                    selectedNode.WorldCoord,
                    true
                );
            }
        }
        if (_selected_coord != _player_coord && playerVisible)
        {
            WorldMapResourceNodeData playerNode = _world_map_data_context.GetResourceNodeAt(
                _player_coord
            );
            if (playerNode != null && playerNode.Exists && playerNode.RemainingCharges > 0)
            {
                return new WorldContextActionViewModel(
                    WorldContextActionKind.HarvestResource,
                    $"采集{playerNode.DisplayName} · Enter",
                    playerNode.WorldCoord,
                    true
                );
            }
        }

        // 3. Triggerable submap entry world event at _player_coord
        WorldMapEventData evt = GetTriggerableWorldEventAt(_player_coord);
        if (evt != null)
        {
            return new WorldContextActionViewModel(
                WorldContextActionKind.EnterSubmap,
                $"进入{ResolveWorldEventDisplayName(evt, "未知入口")} · Enter",
                evt.WorldCoord,
                true
            );
        }

        return WorldContextActionViewModel.None;
    }

    private WorldHoverCellInfo BuildEncounterHoverInfo(
        Vector2I coord,
        WorldMapFogStateKind fogState,
        int distanceSteps,
        EncounterAnchorData anchor
    )
    {
        string title = string.IsNullOrWhiteSpace(anchor.display_name)
            ? "敌对遭遇"
            : anchor.display_name.Trim();
        EncounterChallengeCatalog challengeCatalog = GetOrBuildEncounterChallengeCatalog();
        double maxCr = challengeCatalog.GetMaxChallengeRating(
            anchor.encounter_profile_id,
            anchor.growth_stage
        );
        bool hasFiniteCr = !double.IsInfinity(maxCr) && !double.IsNaN(maxCr);
        int partyLevel = ResolveHighestPartyMemberLevel();
        WorldHoverRiskLevel riskLevel = hasFiniteCr
            ? ResolveHoverRiskLevel(maxCr, partyLevel)
            : WorldHoverRiskLevel.None;

        bool isNest =
            EncounterAnchorData.ToEncounterKind(anchor.encounter_kind)
            == EncounterAnchorKind.Settlement;
        int currentStep = GetWorldStep();
        bool isSuppressed = anchor.suppressed_until_step > currentStep;
        bool isQuestTarget = GetActiveQuestEncounterAnchorIdsTyped().Contains(anchor.entity_id);

        var subtitleParts = new List<string>(3);
        if (hasFiniteCr)
        {
            subtitleParts.Add($"CR {FormatChallengeRating(maxCr)}");
            string riskLabel = FormatRiskLevelLabel(riskLevel);
            if (!string.IsNullOrEmpty(riskLabel))
                subtitleParts.Add(riskLabel);
        }
        if (isNest)
            subtitleParts.Add($"巢穴 Lv.{anchor.growth_stage + 1}");
        string subtitle =
            subtitleParts.Count > 0 ? string.Join(" · ", subtitleParts) : "敌对遭遇";

        var detailParts = new List<string>(3);
        if (isQuestTarget)
            detailParts.Add("★ 任务目标");
        if (isSuppressed)
            detailParts.Add($"已压制（剩余 {anchor.suppressed_until_step - currentStep} 步）");
        if (detailParts.Count == 0)
            detailParts.Add(isNest ? "敌对巢穴，随时间成长" : "野外敌对遭遇");

        return new WorldHoverCellInfo(
            coord,
            fogState,
            distanceSteps,
            true,
            title,
            subtitle,
            string.Join(" · ", detailParts),
            "左键：寻路迎战 / 右键：查看情报",
            riskLevel,
            isQuestTarget,
            isNest,
            isSuppressed
        );
    }

    private EncounterChallengeCatalog GetOrBuildEncounterChallengeCatalog()
    {
        if (_encounter_challenge_catalog != null)
            return _encounter_challenge_catalog;

        GameContentCatalog catalog = GetContentCatalogTyped();
        IReadOnlyDictionary<StringName, EnemyTemplateDefinition> templates =
            catalog?.GetEnemyTemplateDefinitions()
            ?? (IReadOnlyDictionary<StringName, EnemyTemplateDefinition>)
                new Dictionary<StringName, EnemyTemplateDefinition>();
        _encounter_challenge_catalog = new EncounterChallengeCatalog(
            _battle_encounter_definitions,
            _wild_encounter_roster_definitions,
            templates
        );
        return _encounter_challenge_catalog;
    }

    private int ResolveHighestPartyMemberLevel()
    {
        int highestLevel = 1;
        if (_party_state?.active_member_ids == null)
            return highestLevel;

        foreach (StringName memberId in _party_state.active_member_ids)
        {
            PartyMemberState member = _party_state.GetMemberState(memberId);
            UnitProgress progression = member?.progression;
            if (progression == null)
                continue;

            int memberLevel = progression.character_level;
            if (memberLevel <= 0 && progression.ProfessionsTyped != null)
            {
                int highestRank = 0;
                foreach (UnitProfessionProgress profession in progression.ProfessionsTyped.Values)
                {
                    if (profession != null && profession.rank > highestRank)
                        highestRank = profession.rank;
                }
                memberLevel = highestRank;
            }
            if (memberLevel > highestLevel)
                highestLevel = memberLevel;
        }
        return highestLevel;
    }

    private WorldMapSettlementRecordData FindSettlementRecordById(string settlementId)
    {
        if (string.IsNullOrEmpty(settlementId))
            return null;
        IReadOnlyList<WorldMapSettlementRecordData> settlements =
            GetActiveWorldRuntimeData()?.Settlements;
        if (settlements == null)
            return null;
        for (int i = 0; i < settlements.Count; i++)
        {
            WorldMapSettlementRecordData record = settlements[i];
            if (record != null && string.Equals(record.SettlementId, settlementId, StringComparison.Ordinal))
                return record;
        }
        return null;
    }

    private string ResolveSettlementTierLabel(string settlementId, string fallbackTierName = "")
    {
        WorldMapSettlementRecordData record = FindSettlementRecordById(settlementId);
        if (record != null)
            return FormatSettlementTierLabel(record.Tier, fallbackTierName);
        return FormatSettlementTierNameFallback(fallbackTierName);
    }

    private string BuildSettlementHoverDetails(
        string settlementId,
        SettlementOverviewWindowData overview
    )
    {
        var detailLines = new List<string>(2);
        if (overview?.Services != null && overview.Services.Count > 0)
        {
            var serviceLabels = new List<string>(MaxHoverSettlementServiceLabels);
            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (SettlementServiceEntryData service in overview.Services)
            {
                if (service == null || !service.IsEnabled)
                    continue;
                string label = !string.IsNullOrWhiteSpace(service.FacilityName)
                    ? service.FacilityName.Trim()
                    : UiDisplayLabels.SettlementService(service.ServiceType);
                if (string.IsNullOrWhiteSpace(label) || !seen.Add(label))
                    continue;
                serviceLabels.Add(label);
                if (serviceLabels.Count >= MaxHoverSettlementServiceLabels)
                    break;
            }
            if (serviceLabels.Count > 0)
                detailLines.Add($"服务：{string.Join(" · ", serviceLabels)}");
        }

        if (!string.IsNullOrEmpty(settlementId))
        {
            IReadOnlyDictionary<StringName, SettlementQuestBadgeKind> badges =
                GetSettlementQuestBadgesTyped();
            if (
                badges.TryGetValue(
                    new StringName(settlementId),
                    out SettlementQuestBadgeKind badgeKind
                )
            )
            {
                if (badgeKind == SettlementQuestBadgeKind.Claimable)
                    detailLines.Add("★ 有可交付任务");
                else if (badgeKind == SettlementQuestBadgeKind.Available)
                    detailLines.Add("! 有可接取任务");
            }
        }

        return string.Join("\n", detailLines);
    }

    private static string FormatSettlementTierLabel(int tier, string fallbackTierName = "") =>
        tier switch
        {
            (int)SettlementTierKind.Village => "村落",
            (int)SettlementTierKind.Town => "城镇",
            (int)SettlementTierKind.City => "城市",
            (int)SettlementTierKind.Capital => "主城",
            (int)SettlementTierKind.WorldStronghold => "世界据点",
            (int)SettlementTierKind.Metropolis => "大都会",
            _ => FormatSettlementTierNameFallback(fallbackTierName),
        };

    private static string FormatSettlementTierNameFallback(string tierName) =>
        (tierName ?? "").Trim() switch
        {
            "村" or "村落" => "村落",
            "镇" or "城镇" => "城镇",
            "城市" => "城市",
            "主城" => "主城",
            "世界据点" => "世界据点",
            "都会" or "大都会" => "大都会",
            string nonEmpty when nonEmpty.Length > 0 => nonEmpty,
            _ => "据点",
        };

    private static WorldHoverRiskLevel ResolveHoverRiskLevel(double maxCr, int partyLevel)
    {
        if (maxCr <= partyLevel - 1)
            return WorldHoverRiskLevel.Low;
        if (maxCr <= partyLevel + 1)
            return WorldHoverRiskLevel.Moderate;
        if (maxCr <= partyLevel + 3)
            return WorldHoverRiskLevel.High;
        return WorldHoverRiskLevel.Deadly;
    }

    private static string FormatRiskLevelLabel(WorldHoverRiskLevel riskLevel) =>
        riskLevel switch
        {
            WorldHoverRiskLevel.Safe => "安全",
            WorldHoverRiskLevel.Low => "低危",
            WorldHoverRiskLevel.Moderate => "中危",
            WorldHoverRiskLevel.High => "高危",
            WorldHoverRiskLevel.Deadly => "极危",
            _ => "",
        };

    private static string FormatChallengeRating(double cr) =>
        Math.Abs(cr - Math.Round(cr)) < 0.001
            ? ((int)Math.Round(cr)).ToString(CultureInfo.InvariantCulture)
            : cr.ToString("0.#", CultureInfo.InvariantCulture);

    private static bool IsChebyshevWithinOne(Vector2I a, Vector2I b) =>
        Math.Max(Math.Abs(a.X - b.X), Math.Abs(a.Y - b.Y)) <= 1;

    private WorldWeatherQuery BuildCurrentWorldWeatherQuery()
    {
        bool isSubmap = _world_map_data_context?.IsSubmapActive() == true;
        return new WorldWeatherQuery
        {
            WorldSeed = _world_map_data_context?.ActiveRuntimeData?.MapSeed ?? 1L,
            WorldCoord = _player_coord,
            WorldStep = GetWorldStep(),
            TerrainTag = isSubmap ? UnknownSubmapTerrainTag : OverworldTerrainTag,
            LocationKind = isSubmap
                ? WorldWeatherLocationKind.Unknown
                : WorldWeatherLocationKind.Outdoors,
        };
    }

    private EquipmentExplorationModifierSnapshot ResolveExplorationModifiers(
        StringName memberId
    )
    {
        PartyMemberState member = _party_state?.GetMemberState(memberId);
        GameContentCatalog catalog = GetContentCatalogTyped();
        if (member?.equipment_state == null || catalog == null || _character_management == null)
            return EquipmentExplorationModifierSnapshot.Empty;

        return EquipmentExplorationModifierResolver.Resolve(
            _character_management.BuildEffectiveTraitProjectionForEquipmentView(
                member.member_id,
                member.equipment_state
            ),
            member.equipment_state,
            catalog.GetEquipmentAbilityBindingDefinitionsTyped(),
            catalog.GetTraitDefsTyped(),
            catalog.GetItemDefsTyped()
        );
    }
}
