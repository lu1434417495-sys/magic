using System;
using System.Collections.Generic;
using System.Security.Cryptography;
using System.Text.Json;
using Godot;

public partial class windows_export_smoke_runner : Node
{
    private const string ProbePath =
        "res://data/configs/engine_assets/export_smoke_probe.json";
    private const string DiagnosticFixturePath =
        "res://tests/fixtures/skill_validator_diagnostic_golden/cases/active_missing_profile/skill.json";
    private const string MissingProbePath =
        "res://data/configs/engine_assets/export_smoke_missing.json";

    private static readonly StringName TextureAssetId =
        "battle.terrain.marker_preview";
    private static readonly StringName SkillIconAssetId =
        "archer_aimed_shot";
    private static readonly StringName ItemIconAssetId =
        "ui.item.icon.default";
    private static readonly (StringName ItemId, StringName IconAssetId)[] FlameMageItemIcons =
    {
        ("armor_flame_mage_head", "ui.item.flame_mage.head"),
        ("armor_flame_mage_body", "ui.item.flame_mage.body"),
        ("armor_flame_mage_hands", "ui.item.flame_mage.hands"),
        ("armor_flame_mage_feet", "ui.item.flame_mage.feet"),
        ("acc_flame_mage_cloak_4", "ui.item.flame_mage.cloak"),
        ("acc_flame_mage_necklace_4", "ui.item.flame_mage.necklace"),
        ("acc_flame_mage_ring_1_4", "ui.item.flame_mage.ring_burning"),
        ("acc_flame_mage_ring_2_4", "ui.item.flame_mage.ring_conversion"),
        ("acc_flame_mage_trinket_4", "ui.item.flame_mage.ash_bottle"),
        ("acc_flame_mage_badge_4", "ui.item.flame_mage.badge"),
    };
    private static readonly StringName SceneAssetId =
        "battle.board.prop_scene";
    private static readonly StringName ShaderAssetId =
        "ui.skill_icon.grayscale_shader";

    public override void _Ready()
    {
        string smokeCase = ReadSmokeCase();
        try
        {
            if (OS.HasFeature("editor"))
            {
                throw new InvalidOperationException(
                    "Windows export smoke must run from an export template, not the editor."
                );
            }

            AssertTestOnlyStartupOverrides();
            int exitCode = RunCase(smokeCase);
            string marker = exitCode == 0
                ? "WINDOWS_EXPORT_SMOKE_PASS"
                : "WINDOWS_EXPORT_SMOKE_EXPECTED_REJECTION";
            ConsoleProcessOutput.WriteStandard($"{marker} case={smokeCase}");
            GetTree().Quit(exitCode);
        }
        catch (Exception exception)
        {
            ConsoleProcessOutput.WriteFailure(
                $"WINDOWS_EXPORT_SMOKE_FAIL case={smokeCase} "
                    + $"{exception.GetType().Name}: {exception.Message}"
            );
            GetTree().Quit(1);
        }
    }

    private void AssertTestOnlyStartupOverrides()
    {
        Node root = GetTree().Root;
        if (
            root.GetNodeOrNull<windows_export_smoke_noop_autoload>(
                "ApplicationLifetimeCoordinator"
            )
                == null
            || root.GetNodeOrNull<windows_export_smoke_noop_autoload>("GameSession")
                == null
        )
        {
            throw new InvalidOperationException(
                "Temporary exported-project startup overrides were not applied."
            );
        }
    }

    private static int RunCase(string smokeCase)
    {
        switch (smokeCase)
        {
            case "success":
                AssertJsonNotPackaged(ProbePath);
                AssertJsonNotPackaged(DiagnosticFixturePath);
                AssertOnlyProductionJsonPackaged();
                AssertProductionCatalogPackaged();
                AssertStageFourJsonPackaged();
                AssertWorldJsonCatalogPackaged();
                return 0;
            case "missing_file":
                if (Godot.FileAccess.FileExists(MissingProbePath))
                    throw new InvalidOperationException("Missing-file probe unexpectedly exists in the pack.");
                return ExpectRejection<InvalidOperationException>(() => AssertJsonPackaged(MissingProbePath));
            case "missing_entry":
                return ExpectCatalogRejection<KeyNotFoundException>(resolver =>
                    resolver.ResolveContentAssetBorrowed<PackedScene>("export_smoke.missing")
                );
            case "type_mismatch":
            {
                int exitCode = 0;
                WithProductionCatalog(resolver =>
                {
                    resolver.ValidateContentAssetReference<PackedScene>(SceneAssetId);
                    exitCode = ExpectRejection<InvalidOperationException>(() =>
                        resolver.ResolveContentAssetBorrowed<Texture2D>(SceneAssetId));
                });
                return exitCode;
            }
            default:
                throw new ArgumentException(
                    $"Unknown Windows export smoke case: {smokeCase}."
                );
        }
    }

    private static int ExpectCatalogRejection<TException>(Action<EngineAssetResolver> action)
        where TException : Exception
    {
        int exitCode = 0;
        // Loading the catalog must succeed outside the expected-error boundary.
        WithProductionCatalog(resolver => exitCode = ExpectRejection<TException>(() => action(resolver)));
        return exitCode;
    }

    private static int ExpectRejection<TException>(Action action) where TException : Exception
    {
        try
        {
            action();
        }
        catch (TException)
        {
            return 1;
        }
        // This failure must not produce the expected-rejection marker.
        throw new InvalidOperationException("The export smoke operation unexpectedly accepted invalid input.");
    }

    private static void AssertJsonPackaged(string path)
    {
        using Godot.FileAccess file = Godot.FileAccess.Open(
            path,
            Godot.FileAccess.ModeFlags.Read
        );
        if (file == null)
        {
            throw new InvalidOperationException(
                $"Packaged JSON probe is unavailable through FileAccess: {path}."
            );
        }

        using JsonDocument document = JsonDocument.Parse(file.GetAsText(skipCr: false));
        if (document.RootElement.ValueKind != JsonValueKind.Object)
        {
            throw new InvalidOperationException(
                $"Packaged JSON file must contain an object root: {path}."
            );
        }
    }

    private static void AssertJsonNotPackaged(string path)
    {
        using Godot.FileAccess file = Godot.FileAccess.Open(
            path,
            Godot.FileAccess.ModeFlags.Read
        );
        if (file != null)
        {
            throw new InvalidOperationException(
                $"Excluded JSON unexpectedly exists in the exported PCK: {path}."
            );
        }
    }

    private static void AssertOnlyProductionJsonPackaged()
    {
        var unexpectedPaths = new List<string>();
        CollectUnexpectedPackagedJson("res://", unexpectedPaths);
        if (unexpectedPaths.Count != 0)
        {
            throw new InvalidOperationException(
                "Exported PCK contains JSON outside data/configs/json: "
                    + string.Join(", ", unexpectedPaths)
            );
        }
    }

    private static void CollectUnexpectedPackagedJson(
        string directoryPath,
        List<string> unexpectedPaths
    )
    {
        using DirAccess directory = DirAccess.Open(directoryPath);
        if (directory == null)
        {
            throw new InvalidOperationException(
                $"Unable to enumerate exported PCK directory: {directoryPath}."
            );
        }

        directory.ListDirBegin();
        string entryName = directory.GetNext();
        while (!string.IsNullOrEmpty(entryName))
        {
            if (!entryName.StartsWith(".", StringComparison.Ordinal))
            {
                string entryPath = directoryPath.EndsWith("/", StringComparison.Ordinal)
                    ? directoryPath + entryName
                    : directoryPath + "/" + entryName;
                if (directory.CurrentIsDir())
                {
                    CollectUnexpectedPackagedJson(entryPath, unexpectedPaths);
                }
                else if (
                    entryName.EndsWith(".json", StringComparison.OrdinalIgnoreCase)
                    && !entryPath.StartsWith(
                        "res://data/configs/json/",
                        StringComparison.Ordinal
                    )
                )
                {
                    unexpectedPaths.Add(entryPath);
                }
            }
            entryName = directory.GetNext();
        }
        directory.ListDirEnd();
    }

    private static void AssertProductionCatalogPackaged()
    {
        WithProductionCatalog(resolver =>
        {
            Texture2D texture = resolver.ResolveContentAssetBorrowed<Texture2D>(
                TextureAssetId
            );
            Texture2D skillIcon = resolver.ResolveContentAssetBorrowed<Texture2D>(
                SkillIconAssetId
            );
            Texture2D itemIcon = resolver.ResolveContentAssetBorrowed<Texture2D>(
                ItemIconAssetId
            );
            PackedScene scene = resolver.ResolveContentAssetBorrowed<PackedScene>(
                SceneAssetId
            );
            Shader shader = resolver.ResolveContentAssetBorrowed<Shader>(ShaderAssetId);
            if (
                texture == null
                || skillIcon == null
                || itemIcon == null
                || scene == null
                || shader == null
            )
            {
                throw new InvalidOperationException(
                    "Production catalog returned a missing typed borrowed asset."
                );
            }
            using var itemRegistry = new ItemContentRegistry();
            IReadOnlyDictionary<StringName, ItemDefinition> itemDefinitions =
                itemRegistry.GetItemDefsTyped();
            var textureIds = new HashSet<ulong>();
            foreach ((StringName itemId, StringName iconAssetId) in FlameMageItemIcons)
            {
                if (
                    !itemDefinitions.TryGetValue(itemId, out ItemDefinition definition)
                    || definition == null
                )
                {
                    throw new InvalidOperationException(
                        $"Packaged item registry is missing flame mage item {itemId}."
                    );
                }
                if (
                    !string.Equals(
                        definition.IconAssetId,
                        iconAssetId.ToString(),
                        StringComparison.Ordinal
                    )
                )
                {
                    throw new InvalidOperationException(
                        $"Packaged flame mage item {itemId} mapped to '{definition.IconAssetId}' instead of '{iconAssetId}'."
                    );
                }

                Texture2D icon = resolver.ResolveContentAssetBorrowed<Texture2D>(iconAssetId);
                if (icon == null)
                {
                    throw new InvalidOperationException(
                        $"Production catalog returned missing flame mage item icon {iconAssetId}."
                    );
                }
                textureIds.Add(icon.GetInstanceId());
            }
            if (textureIds.Count != FlameMageItemIcons.Length)
            {
                throw new InvalidOperationException(
                    "Packaged flame mage item icons must resolve to ten distinct Texture2D assets."
                );
            }

            IReadOnlyList<string> itemIconErrors = ItemIconAssetCatalogValidator.Validate(
                itemDefinitions,
                resolver
            );
            if (itemIconErrors.Count != 0)
            {
                throw new InvalidOperationException(
                    "Packaged item icon catalog validation failed: "
                        + string.Join(" | ", itemIconErrors)
                );
            }
        });
    }

    private static void AssertStageFourJsonPackaged()
    {
        using JsonDocument expectation = ReadExpectedContentManifest();
        JsonElement counts = expectation.RootElement.GetProperty("entry_counts");
        AssertExpectedContentFiles(expectation.RootElement.GetProperty("file_sha256"));
        var reader = new GodotContentJsonSourceReader();
        AssertImportBatch(
            "items",
            counts.GetProperty("items").GetInt32(),
            ItemContentJsonAuthoringDomain.CreateImportDescriptor(
                ItemContentJsonAuthoringDomain.ProductionDirectory,
                reader
            ).Import()
        );
        AssertImportBatch(
            "traits",
            counts.GetProperty("traits").GetInt32(),
            TraitContentJsonAuthoringDomain.CreateImportDescriptor(
                TraitContentJsonAuthoringDomain.ProductionDirectory,
                reader
            ).Import()
        );
        AssertImportBatch(
            "equipment_abilities",
            counts.GetProperty("equipment_abilities").GetInt32(),
            EquipmentAbilityContentJsonAuthoringDomain.CreateImportDescriptor(
                EquipmentAbilityContentJsonAuthoringDomain.ProductionDirectory,
                reader
            ).Import()
        );
        AssertImportBatch(
            "gear_sets",
            counts.GetProperty("gear_sets").GetInt32(),
            GearSetContentJsonAuthoringDomain.CreateImportDescriptor(
                GearSetContentJsonAuthoringDomain.ProductionDirectory,
                reader
            ).Import()
        );
        AssertImportBatch(
            "recipes",
            counts.GetProperty("recipes").GetInt32(),
            RecipeContentJsonAuthoringDomain.CreateImportDescriptor(
                RecipeContentJsonAuthoringDomain.ProductionDirectory,
                reader
            ).Import()
        );
    }

    private static JsonDocument ReadExpectedContentManifest()
    {
        string manifest = OS.GetEnvironment("MAGIC_EXPORT_SMOKE_EXPECTED_CONTENT");
        if (string.IsNullOrWhiteSpace(manifest))
            throw new InvalidOperationException("The pre-export authored-content manifest is required.");
        return JsonDocument.Parse(manifest);
    }

    private static void AssertExpectedContentFiles(JsonElement expectedFiles)
    {
        int checkedFiles = 0;
        foreach (JsonProperty expectedFile in expectedFiles.EnumerateObject())
        {
            string path = expectedFile.Name;
            if (!path.StartsWith("res://data/configs/json/", StringComparison.Ordinal))
                throw new InvalidOperationException($"Unexpected authored-content manifest path: {path}.");
            if (!Godot.FileAccess.FileExists(path))
                throw new InvalidOperationException($"Expected authored JSON file is missing from the export: {path}.");
            using Godot.FileAccess file = Godot.FileAccess.Open(path, Godot.FileAccess.ModeFlags.Read);
            if (file == null)
                throw new InvalidOperationException($"Unable to read expected packaged JSON file: {path}.");
            long length = checked((long)file.GetLength());
            byte[] bytes = file.GetBuffer(length);
            if (bytes.LongLength != length)
                throw new InvalidOperationException($"Incomplete packaged JSON file: {path}.");
            string actualHash = Convert.ToHexString(SHA256.HashData(bytes));
            if (!string.Equals(actualHash, expectedFile.Value.GetString(), StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException($"Packaged JSON differs from the pre-export source: {path}.");
            checkedFiles++;
        }
        if (checkedFiles == 0)
            throw new InvalidOperationException("The pre-export authored-content file manifest is empty.");
        ConsoleProcessOutput.WriteStandard($"WINDOWS_EXPORT_CONTENT_FILES_MATCH count={checkedFiles}");
    }

    private static void AssertImportBatch<TImport>(
        string domain,
        int expectedEntryCount,
        ContentImportBatch<TImport> batch
    )
    {
        if (batch.HasErrors || batch.Entries.Count != expectedEntryCount)
        {
            throw new InvalidOperationException(
                $"Packaged {domain} JSON import failed: expected={expectedEntryCount}, entries={batch.Entries.Count}, diagnostics={batch.Diagnostics.Count}."
            );
        }
    }

    private static void AssertWorldJsonCatalogPackaged()
    {
        var registry = new WorldContentRegistry();
        registry.Rebuild();
        if (registry.GetValidationErrors().Count != 0)
        {
            throw new InvalidOperationException(
                "Packaged world JSON registry reported validation errors: "
                    + string.Join(" | ", registry.GetValidationErrors())
            );
        }

        var presets = registry.GetPresets();
        var generations = registry.GetGenerations();
        if (presets.Count != 5 || generations.Count != 6)
        {
            throw new InvalidOperationException(
                $"Packaged world JSON registry count mismatch: presets={presets.Count}, generations={generations.Count}."
            );
        }
        if (
            !presets.TryGetValue("ashen_intersection", out WorldPresetDefinition preset)
            || preset.GenerationId != "ashen_intersection"
            || !generations.TryGetValue(
                preset.GenerationId,
                out WorldGenerationDefinition rootGeneration
            )
            || rootGeneration.MountedSubmaps.Count != 1
            || rootGeneration.MountedSubmaps[0].WorldGenerationId != "ashen_wastes"
        )
        {
            throw new InvalidOperationException(
                "Packaged world preset/root/mounted generation stable-ID closure is invalid."
            );
        }
        if (
            !generations.TryGetValue("test", out WorldGenerationDefinition sharedGeneration)
            || sharedGeneration.SharedContentId != "main_world_defaults"
            || sharedGeneration.EffectiveSettlementLibrary.Count == 0
            || sharedGeneration.EffectiveFacilityLibrary.Count == 0
            || sharedGeneration.EffectiveWildSpawnRules.Count == 0
        )
        {
            throw new InvalidOperationException(
                "Packaged world_shared JSON did not project into the test generation."
            );
        }
    }

    private static void WithProductionCatalog(Action<EngineAssetResolver> action)
    {
        var resolver = new EngineAssetResolver();
        try
        {
            EngineAssetCatalogBootstrap.LoadAndPublish(resolver);
            action(resolver);
        }
        finally
        {
            resolver.Dispose();
        }
    }

    private static string ReadSmokeCase()
    {
        foreach (string argument in OS.GetCmdlineUserArgs())
        {
            const string prefix = "--case=";
            if (argument.StartsWith(prefix, StringComparison.Ordinal))
                return argument[prefix.Length..];
        }

        return "success";
    }
}
