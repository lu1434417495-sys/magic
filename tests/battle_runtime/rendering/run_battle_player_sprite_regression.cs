using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Godot;

public partial class run_battle_player_sprite_regression : LifecycleTestSceneTree
{
    private readonly TestHarness _test = new();

    public override void _Initialize() => RunAfterProcessStartup(Run);

    private async void Run()
    {
        BattleBoard2D board = null;
        BattleState state = null;
        try
        {
            state = BuildState();
            var builder = new BattleBoardSnapshotBuilder();
            BattleBoardRenderSnapshot snapshot = builder.Build(state);
            foreach (string kind in new[] { "warrior", "mage", "archer" })
            {
                _test.Eq(snapshot.GetUnit(kind).BattleSpriteAssetId,
                    new StringName($"battle.unit.player.{kind}"), "Party loadout selects basic artwork.");
                _test.Eq(state.GetUnit(kind).battle_sprite_asset_id, new StringName(""),
                    "Rendering must not write inferred artwork into canonical state.");
            }
            _test.Eq(snapshot.GetUnit("enemy").BattleSpriteAssetId, new StringName(""),
                "A non-party unit without authored artwork keeps its glyph.");

            board = EngineAssetAccess.ResolveCodeAssetBorrowed<PackedScene>(
                "res://scenes/ui/battle_board_2d.tscn").Instantiate<BattleBoard2D>();
            Root.AddChild(board);
            await Frames(2);
            board.SetViewportSize(new Vector2(1280, 720));
            board.Configure(snapshot, new Vector2I(4, 3), Array.Empty<Vector2I>(),
                Array.Empty<Vector2I>(), "single_unit", 1, 1, new Dictionary<Vector2I, string>());
            await Frames(3);
            foreach (string kind in new[] { "warrior", "mage", "archer" })
                AssertSprite(board, kind);
            foreach (string unitId in new[] { "warrior", "mage", "archer", "enemy" })
                AssertDirectionMarker(board, unitId, state.GetUnit(unitId).Facing);

            string captureDirectory = OS.GetEnvironment("MAGIC_BATTLE_SPRITE_CAPTURE_DIR");
            if (!string.IsNullOrEmpty(captureDirectory) && DisplayServer.GetName() != "headless")
            {
                System.IO.Directory.CreateDirectory(captureDirectory);
                foreach (Vector2I size in new[] { new Vector2I(1280, 720), new Vector2I(3840, 2160) })
                {
                    Root.ContentScaleSize = Vector2I.Zero;
                    Root.Size = size;
                    board.SetViewportSize(size);
                    await Frames(8);
                    foreach (string kind in new[] { "warrior", "mage", "archer" })
                        AssertSprite(board, kind);
                    await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
                    using Image capture = Root.GetTexture().GetImage();
                    _test.Eq(capture.SavePng(System.IO.Path.Combine(captureDirectory,
                        $"battle_players_{size.X}x{size.Y}.png")), Error.Ok, "Native screenshot saves.");
                }
            }

            BattleUnitState warrior = state.GetUnit("warrior");
            SetWeapon(warrior, "staff");
            BattleBoardUnitUpdateSnapshot update = builder.BuildUnitUpdate(state, new[] { warrior.unit_id });
            BattleBoardRenderSnapshot updated = snapshot.ApplyUnitUpdate(update);
            _test.Eq(snapshot.GetUnit("warrior").BattleSpriteAssetId,
                new StringName("battle.unit.player.warrior"), "Published snapshot remains detached.");
            _test.Eq(updated.GetUnit("warrior").BattleSpriteAssetId,
                new StringName("battle.unit.player.mage"), "Equipment delta changes artwork.");
            board.RefreshUnits(update);
            _test.True(ReferenceEquals(board.unit_layer.GetNode<Sprite2D>("warrior/UnitSprite").Texture,
                EngineAssetAccess.ResolveContentAssetBorrowed<Texture2D>("battle.unit.player.mage.front_right")),
                "Equipment delta reaches the actual board sprite.");

            SetWeapon(warrior, "greatsword");
            update = builder.BuildUnitUpdate(state, new[] { warrior.unit_id });
            _test.Eq(updated.ApplyUnitUpdate(update).GetUnit("warrior").BattleSpriteAssetId,
                new StringName("battle.unit.player.greatsword_warrior"), "巨剑武器投影选择巨剑战士。");
            _test.Eq(warrior.GetFootprintSize(), Vector2I.One, "巨剑贴图不扩大普通人物的单格占地。");
            _test.Eq(warrior.battle_sprite_asset_id, new StringName(""), "装备外观不写回角色状态。");
            board.RefreshUnits(update);
            _test.True(ReferenceEquals(board.unit_layer.GetNode<Sprite2D>("warrior/UnitSprite").Texture,
                EngineAssetAccess.ResolveContentAssetBorrowed<Texture2D>("battle.unit.player.greatsword_warrior.front_right")),
                "巨剑装备变化进入实际棋盘Sprite。");
            warrior.battle_sprite_asset_id = "battle.unit.enemy.wolf";
            _test.Eq(builder.Build(state).GetUnit("warrior").BattleSpriteAssetId,
                new StringName("battle.unit.enemy.wolf"), "Explicit artwork wins over loadout defaults.");
            await AssertDirectionalSprites(board, state, builder, captureDirectory,
                new[] { "warrior", "mage", "archer" });
            await AssertDirectionalSprites(board, state, builder, captureDirectory,
                new[] { "spear_warrior", "shield_warrior", "warlock" });
            await AssertDirectionalSprites(board, state, builder, captureDirectory,
                new[] { "assassin", "berserker", "knight" });
            await AssertDirectionalSprites(board, state, builder, captureDirectory,
                new[] { "greatsword_warrior", "warrior", "knight" });
            var grid = new BattleGridService();
            foreach (int height in new[] { -2, 3, 0 })
            {
                foreach (string unitId in new[] { "warrior", "mage", "archer" })
                    _test.True(grid.SetHeightOffset(state, state.GetUnit(unitId).GetAnchorCoord(), height),
                        "The grounding fixture can lower and raise occupied terrain.");
                board.Configure(builder.Build(state), new Vector2I(4, 3));
                await Frames(2);
                foreach (string unitId in new[] { "warrior", "mage", "archer" })
                    AssertSprite(board, unitId);
            }
        }
        catch (Exception exception)
        {
            _test.Fail($"Player sprite regression exception: {exception}");
        }
        finally
        {
            if (board != null)
            {
                board.QueueFree();
                await Frames(1);
            }
            if (state != null)
                BattleTestFixture.DisposeBattleState(state);
            RequestTestExit(_test.Finish("Battle player sprite regression"));
        }
    }

    private void AssertSprite(BattleBoard2D board, string unitId)
    {
        Node2D token = board.unit_layer.GetNode<Node2D>(unitId);
        Sprite2D sprite = token.GetNodeOrNull<Sprite2D>("UnitSprite");
        _test.True(sprite?.Texture != null, "Party member renders real Texture2D artwork.");
        _test.False(token.GetNode<Label>("UnitGlyphLabel").Visible, "Artwork replaces the glyph.");
        if (sprite?.Texture == null)
            return;
        using Image image = sprite.Texture.GetImage();
        if (image.IsCompressed())
            image.Decompress();
        image.Convert(Image.Format.Rgba8);
        byte[] pixels = image.GetData();
        bool hasTransparentPixel = false, hasOpaquePixel = false;
        for (int offset = 3; offset < pixels.Length && !(hasTransparentPixel && hasOpaquePixel); offset += 4)
        {
            hasTransparentPixel |= pixels[offset] == 0;
            hasOpaquePixel |= pixels[offset] >= 230;
        }
        _test.True(hasTransparentPixel && hasOpaquePixel,
            "Sprite has transparent surroundings and an opaque body regardless of the weapon's crop bounds.");
        _test.True(token.GetNode<Control>("HealthBarRoot").Position.Y < sprite.Position.Y,
            "Health bar stays above the character's body.");
        AssertGroundContact(board, token, sprite, image);
    }

    private void AssertDirectionMarker(BattleBoard2D board, string unitId, BattleFacing facing)
    {
        Node2D token = board.unit_layer.GetNode<Node2D>(unitId);
        BattleDirectionMarker marker = token.TokenDirectionMarker();
        _test.True(marker != null, "Every ally, enemy, and glyph unit has the shared direction component.");
        if (marker == null) return;
        _test.Eq(marker.Facing, facing, "The common marker consumes the unit's projected defensive facing.");
        _test.True(marker.IsVisibleInTree(), "Ordinary unit direction remains visible.");
        BattleUnitTokenDecoration decoration = token.TokenDecoration();
        decoration.Visible = false;
        _test.False(marker.IsVisibleInTree(), "Teleport and swap decoration hiding also hides its direction marker.");
        decoration.Visible = true;
        _test.True(marker.IsVisibleInTree(), "Restoring decorations restores the direction marker.");
    }

    private void AssertGroundContact(BattleBoard2D board, Node2D token, Sprite2D sprite, Image image)
    {
        _test.True(sprite.Texture is BattleUnitSpriteTexture,
            "Player artwork carries authored sole contacts instead of a silhouette-bottom pivot.");
        if (sprite.Texture is not BattleUnitSpriteTexture artwork)
            return;
        foreach (Vector2 contact in new[] { artwork.LeftFootContact, artwork.RightFootContact })
        {
            Vector2I pixel = (Vector2I)(contact - artwork.Margin.Position).Round();
            _test.True(pixel.X >= 0 && pixel.Y >= 0 && pixel.X < image.GetWidth()
                && pixel.Y < image.GetHeight() && image.GetPixelv(pixel).A >= 0.5f,
                $"{artwork.ResourcePath}: each authored contact must touch an opaque boot sole.");
        }
        Vector2 leftSole = sprite.ToGlobal(artwork.LeftFootContact - artwork.GetSize() * 0.5f);
        Vector2 rightSole = sprite.ToGlobal(artwork.RightFootContact - artwork.GetSize() * 0.5f);
        Vector2I coord = token.GetMeta("board_coord").AsVector2I();
        Vector2 ground = board.CoordToViewportPosition(coord);
        _test.True(((leftSole + rightSole) * 0.5f).DistanceTo(ground) < 1,
            $"{artwork.ResourcePath}: the midpoint of both visible soles must coincide with the cell surface.");
        BattleUnitTokenDecoration decoration = token.GetNode<BattleUnitTokenDecoration>("UnitDecoration");
        _test.True(decoration.ToGlobal(decoration.GroundAnchor).DistanceTo(ground) < 1,
            "The ground decoration and the actual cell surface share the same anchor.");
        _test.True(decoration.ShowFootContacts
            && decoration.ToGlobal(decoration.LeftFootContact).DistanceTo(leftSole) < 1
            && decoration.ToGlobal(decoration.RightFootContact).DistanceTo(rightSole) < 1,
            "Each boot sole has a contact shadow at its rendered ground position.");
    }

    private async Task AssertDirectionalSprites(BattleBoard2D board, BattleState state,
        BattleBoardSnapshotBuilder builder, string captureDirectory, string[] kinds)
    {
        StringName[] unitIds = { "warrior", "mage", "archer" };
        var scalesByAppearance = new Dictionary<string, Vector2>();
        foreach (string direction in new[] { "front_left", "front_right", "back_left", "back_right" })
        {
            for (int i = 0; i < unitIds.Length; i++)
            {
                state.GetUnit(unitIds[i]).battle_sprite_asset_id = $"battle.unit.player.{kinds[i]}.front_right";
                state.GetUnit(unitIds[i]).SetFacing(direction switch
                {
                    "front_left" => BattleFacing.South,
                    "back_left" => BattleFacing.West,
                    "back_right" => BattleFacing.North,
                    _ => BattleFacing.East,
                });
            }
            state.GetUnit("enemy").SetFacing(state.GetUnit(unitIds[0]).Facing);
            board.RefreshUnits(builder.BuildUnitUpdate(state, new StringName[] { "warrior", "mage", "archer", "enemy" }));
            await Frames(2);
            foreach (string unitId in new[] { "warrior", "mage", "archer", "enemy" })
                AssertDirectionMarker(board, unitId, state.GetUnit(unitId).Facing);
            foreach (StringName unitId in unitIds)
            {
                AssertSprite(board, unitId.ToString());
                Node2D token = board.unit_layer.GetNode<Node2D>(unitId.ToString());
                Sprite2D sprite = token.GetNode<Sprite2D>("UnitSprite");
                Texture2D texture = sprite.Texture;
                _test.True(texture is AtlasTexture,
                    "Each authored direction resolves a single atlas frame on the actual board.");
                _test.True(ReferenceEquals(texture, EngineAssetAccess.ResolveContentAssetBorrowed<Texture2D>(
                    $"battle.unit.player.{kinds[Array.IndexOf(unitIds, unitId)]}.{direction}")), "Runtime facing reaches the sprite.");
                string appearance = kinds[Array.IndexOf(unitIds, unitId)];
                if (scalesByAppearance.TryGetValue(appearance, out Vector2 initialScale))
                    _test.True(sprite.Scale.IsEqualApprox(initialScale),
                        "Directional artwork keeps the same pixel scale even when frames have different crop sizes.");
                else scalesByAppearance.Add(appearance, sprite.Scale);
            }
            if (string.IsNullOrEmpty(captureDirectory) || DisplayServer.GetName() == "headless")
                continue;
            foreach (Vector2I size in new[] { new Vector2I(1280, 720), new Vector2I(3840, 2160) })
            {
                Root.ContentScaleSize = Vector2I.Zero;
                Root.Size = size;
                board.SetViewportSize(size);
                await Frames(8);
                foreach (StringName unitId in unitIds)
                    AssertSprite(board, unitId.ToString());
                await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
                using Image capture = Root.GetTexture().GetImage();
                _test.Eq(capture.SavePng(System.IO.Path.Combine(captureDirectory,
                    $"battle_players_{kinds[0]}_{direction}_{size.X}x{size.Y}.png")), Error.Ok,
                    "Directional sprite native screenshot saves.");
            }
        }
    }

    private BattleState BuildState()
    {
        var state = new BattleState { battle_id = "player_sprites", map_size = new Vector2I(9, 7),
            terrain_profile_id = "canyon", phase = "unit_acting", active_unit_id = "warrior" };
        var cells = new List<BattleCellState>();
        for (int y = 0; y < 7; y++)
        for (int x = 0; x < 9; x++)
            cells.Add(new BattleCellState { coord = new Vector2I(x, y),
                base_terrain = y == 0 ? "forest" : x == 8 ? "water" : "land" });
        state.SetCells(cells);
        var grid = new BattleGridService();
        var units = new[] { ("warrior", "战士", "sword", new Vector2I(3, 4)),
            ("mage", "法师", "staff", new Vector2I(4, 3)),
            ("archer", "弓箭手", "bow", new Vector2I(5, 2)),
            ("enemy", "敌", "unarmed", new Vector2I(7, 4)) };
        foreach ((string id, string name, string family, Vector2I coord) in units)
        {
            var unit = new BattleUnitState { unit_id = id, source_member_id = id == "enemy" ? "" : id,
                display_name = name, faction_id = id == "enemy" ? "hostile" : "player" }
                .WithCombatResourcesForTest(hp: 40, mp: 20, stamina: 20, ap: 2, isAlive: true);
            unit.attribute_snapshot.SetValue(AttributeService.HP_MAX, 40);
            SetWeapon(unit, family);
            state.SetUnit(unit);
            if (id == "enemy") state.enemy_unit_ids.Add(id);
            else state.ally_unit_ids.Add(id);
            _test.True(grid.PlaceUnit(state, unit, coord, true), "Fixture placement succeeds.");
        }
        return state;
    }

    private static void SetWeapon(BattleUnitState unit, StringName family) =>
        unit.ApplyWeaponProjectionTyped(new WeaponProjection {
            weapon_profile_kind = BattleUnitState.ToStringName(BattleWeaponProfileKind.Equipped),
            weapon_family = family, weapon_profile_type_id = family, weapon_range_type = "melee" });

    private async Task Frames(int count)
    {
        for (int i = 0; i < count; i++)
            await ToSignal(this, SceneTree.SignalName.ProcessFrame);
    }
}
