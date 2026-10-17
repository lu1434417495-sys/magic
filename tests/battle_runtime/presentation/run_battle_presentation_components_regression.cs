using System;
using System.Collections.Generic;
using Godot;

public partial class run_battle_presentation_components_regression : LifecycleTestSceneTree
{
    private readonly TestHarness _test = new();
    public override void _Initialize() => RunAfterProcessStartup(Run);

    private void Run()
    {
        try
        {
            CheckEventOrdering();
            CheckEventCancellation();
            CheckInvalidEvents();
            CheckPoseAndFeedback();
            CheckOwnedChildren();
            CheckGroundImpactCaptions();
        }
        catch (Exception exception) { _test.Fail(exception.ToString()); }
        finally { RequestTestExit(_test.Finish("Battle presentation components regression")); }
    }

    private void CheckEventOrdering()
    {
        var entries = new List<BattlePresentationTimedEvent<string>> {
            new(0.1, "before"), new(0.2, "contact"), new(0.2, "after"), new(0.3, "next")
        };
        var applied = new List<string>();
        BattlePresentationEventCursor<string> cursor = null;
        cursor = new(entries, entry => {
            applied.Add(entry.Value);
            cursor.AdvanceTo(1); // A callback cannot recursively drain or reorder later events.
        });
        entries.Clear();
        cursor.AdvanceTo(0.09);
        _test.Eq(applied.Count, 0, "No contact is applied early.");
        cursor.AdvanceTo(0.2);
        _test.Eq(string.Join(",", applied), "before,contact,after", "Equal-time events retain authored order.");
        cursor.AdvanceTo(0.2);
        cursor.AdvanceTo(0);
        _test.Eq(applied.Count, 3, "Repeated or earlier sampling does not replay contacts.");
        cursor.AdvanceTo(10);
        cursor.AdvanceTo(10);
        _test.Eq(string.Join(",", applied), "before,contact,after,next", "A stalled frame drains each crossed event once.");
    }

    private void CheckEventCancellation()
    {
        var applied = new List<int>();
        BattlePresentationEventCursor<int> cursor = null;
        cursor = new(new[] { new BattlePresentationTimedEvent<int>(0, 1), new(0, 2), new(0.2, 3) }, entry => {
            applied.Add(entry.Value);
            cursor.Cancel();
        });
        cursor.AdvanceTo(1);
        cursor.Cancel();
        cursor.AdvanceTo(2);
        _test.Eq(string.Join(",", applied), "1", "Cancellation during contact suppresses the remaining events.");
    }

    private void CheckInvalidEvents()
    {
        foreach (var events in new[] {
            new[] { new BattlePresentationTimedEvent<int>(-0.1, 0) },
            new[] { new BattlePresentationTimedEvent<int>(double.NaN, 0) },
            new[] { new BattlePresentationTimedEvent<int>(0.2, 0), new(0.1, 1) }
        })
        {
            bool rejected = false;
            try { _ = new BattlePresentationEventCursor<int>(events, _ => { }); }
            catch (ArgumentException) { rejected = true; }
            _test.True(rejected, "Invalid event schedules are rejected before playback.");
        }
    }

    private void CheckPoseAndFeedback()
    {
        var token = new Node2D { Name = "PoseFixture", Modulate = new Color(0.7f, 0.8f, 0.9f, 0.65f) };
        var texture = EngineAssetAccess.ResolveContentAssetBorrowed<Texture2D>("battle.animation.fireball_atlas");
        var body = new Sprite2D { Name = BattleUnitTokenParts.BodyName, Texture = texture,
            Position = new(11, -37), Scale = new(1.2f, 0.9f), Rotation = 0.07f, Skew = 0.03f,
            SelfModulate = new Color(0.8f, 0.6f, 0.4f, 0.75f), FlipH = true };
        var decoration = new BattleUnitTokenDecoration { Name = BattleUnitTokenParts.DecorationName,
            LeftFootContact = new(-5, 4), RightFootContact = new(9, 3) };
        token.AddChild(body); token.AddChild(decoration); Root.AddChild(token);
        try
        {
            Vector2 ground = new(3, 6), position = body.Position, scale = body.Scale;
            Color bodyColor = body.SelfModulate, tokenColor = token.Modulate;
            var pose = new BattlePresentationBodyPose(token, ground);
            body.Texture = null; body.Position = new(40, -90); body.Scale = new(0.4f, 3);
            body.Rotation = 0.8f; body.Skew = -0.2f; body.FlipH = false; body.FlipV = true;
            body.SelfModulate = Colors.Red;
            decoration.LeftFootContact = Vector2.Zero; decoration.RightFootContact = Vector2.Zero;
            pose.Restore();
            _test.True(body.Texture == texture && body.FlipH && !body.FlipV, "Restoration returns the borrowed standing artwork and flip state.");
            _test.True(body.Position.IsEqualApprox(position) && body.Scale.IsEqualApprox(scale)
                && Mathf.IsEqualApprox(body.Rotation, 0.07f) && Mathf.IsEqualApprox(body.Skew, 0.03f),
                "Restoration returns the standing transform.");
            _test.Eq(body.SelfModulate, bodyColor, "Damage tint cannot leak into the next action.");
            _test.Eq(decoration.LeftFootContact, new Vector2(-5, 4), "Left foot marker is restored.");
            _test.Eq(decoration.RightFootContact, new Vector2(9, 3), "Right foot marker is restored.");
            pose.LeanAroundFeet(Vector2.Right, 0.025f, 0.02f, 120, new Vector2(0, -80));
            _test.True((body.Transform * pose.FootLocal).DistanceTo(ground) < 0.001f,
                "Recoil preserves the authored ground point with asymmetric transforms.");
            BattlePresentationHitFeedback.Flash(pose, Colors.White, 0.6f);
            _test.Eq(body.SelfModulate, bodyColor.Lerp(Colors.White, 0.6f), "Feedback uses the captured color, not the previous flash.");
            BattlePresentationHitFeedback.Flash(pose, Colors.White, 0);
            _test.Eq(body.SelfModulate, bodyColor, "Feedback can be sampled back to its baseline.");
            BattlePresentationHitFeedback.Fade(token, tokenColor, 0.5f);
            _test.True(Mathf.IsEqualApprox(token.Modulate.A, tokenColor.A * 0.5f), "Death fade preserves the original opacity.");
            BattlePresentationHitFeedback.Fade(token, tokenColor, 1, hideWhenComplete: true);
            _test.False(token.Visible, "Completed death fade hides the token.");
            token.Visible = true;
            BattlePresentationHitFeedback.Fade(token, tokenColor, 0);
            _test.Eq(token.Modulate, tokenColor, "A new alive state can restore the baseline opacity.");
            pose.Restore();
            body.Position = new(25, -60); body.Scale = new(0.7f, 1.1f);
            decoration.LeftFootContact = new(-8, 2);
            pose.Capture();
            body.Position = Vector2.Zero; body.Scale = Vector2.One;
            pose.Restore();
            _test.Eq(body.Position, new Vector2(25, -60), "A new projected facing becomes the next standing baseline.");
            _test.Eq(decoration.LeftFootContact, new Vector2(-8, 2), "Recapture includes the new facing's foot marker.");
        }
        finally { token.Free(); }
    }

    private void CheckOwnedChildren()
    {
        var parent = new Node2D();
        Root.AddChild(parent);
        var effect = new Node2D();
        var audio = new AudioStreamPlayer();
        parent.AddChild(effect); parent.AddChild(audio);
        using var resources = new BattlePresentationResources(null);
        try
        {
            resources.Track(effect); resources.Track(audio);
            resources.Dispose(); resources.Dispose();
            _test.Eq(parent.GetChildCount(), 0, "Cancel removes token-attached effects and sound nodes without removing their token.");
            _test.False(GodotObject.IsInstanceValid(effect) || GodotObject.IsInstanceValid(audio),
                "Owned children are freed before the parent and cleanup is idempotent.");
        }
        finally { parent.Free(); }
    }

    private void CheckGroundImpactCaptions()
    {
        StringName burning = "burning";
        BattleActionUnitSnapshot Unit(bool alive, params StringName[] statuses) => new(
            "caption_target", "Target", "enemy", "", Vector2I.Zero, Vector2I.One, BattleFacing.South,
            0, alive ? 10 : 0, 20, 0, 0, alive,
            StatusVisuals: Array.ConvertAll(statuses, id => new BattleStatusVisualSnapshot(id, 1)));
        BattleGroundImpactTarget Hit(int damage, bool immune = false, bool saved = false) => new(
            Unit(true), Unit(true), damage, 0, saved, false, immune, Array.Empty<BattleGroundImpactSave>())
        {
            AppliedStatusIds = new[] { burning },
        };
        string burningLabel = BattleStatusSemanticTable.GetDisplayLabel(burning);

        var statusOnly = BattleGroundImpactPresentationPlayerBase.DescribeResult(Hit(0), Unit(true, burning));
        _test.Eq(statusOnly.Label, "生效", "A visible status without damage reads as applied, not negated.");
        _test.Eq(statusOnly.Details, burningLabel, "Status details use the shared status display label.");

        var damaged = BattleGroundImpactPresentationPlayerBase.DescribeResult(Hit(7, saved: true), Unit(true, burning));
        _test.Eq(damaged.Label, "−7", "Damage keeps the numeric label.");
        _test.Eq(damaged.Details, $"豁免成功·半伤 · {burningLabel}", "Save and status details keep their order.");

        var expired = BattleGroundImpactPresentationPlayerBase.DescribeResult(Hit(0, immune: true), Unit(true));
        _test.Eq(expired.Label, "免疫", "A status absent from the impact snapshot is not claimed.");
        _test.Eq(expired.Details, "", "Absent statuses add no details.");

        var killed = BattleGroundImpactPresentationPlayerBase.DescribeResult(Hit(0), Unit(false, burning));
        _test.Eq(killed.Label, "抵消", "A defeated target does not report a lingering status.");

        var missed = BattleGroundImpactPresentationPlayerBase.DescribeResult(
            Hit(0) with { HasAttackRoll = true, Hit = false, Critical = true }, Unit(true, burning));
        _test.Eq(missed.Label, "未命中", "A missed attack roll reads as a miss.");
        _test.Eq(missed.Details, "", "A miss reports neither critical nor status details.");
    }
}
