using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

public sealed partial class BattleBoardController
{
    private readonly Dictionary<StringName, BattleBarrierVisual> _barrierVisuals = new();
    private readonly HashSet<BattleBarrierPresentation> _playedBarrierContacts = new(ReferenceEqualityComparer.Instance);
    private sealed record BarrierCaption(BattleDamageCaption Node, double At, StringName UnitId,
        int TotalDamage, Vector2I? From, Vector2I? To);
    private readonly List<BarrierCaption> _barrierCaptions = new();
    private double _barrierClock;
    internal IReadOnlyCollection<BattleBarrierVisual> BarrierVisuals => _barrierVisuals.Values;

    private BattleBarrierVisual EnsureBarrierVisual(BattleBarrierVisualSnapshot snapshot)
    {
        if (!_barrierVisuals.TryGetValue(snapshot.InstanceId, out var visual) || !GodotObject.IsInstanceValid(visual))
        {
            visual = new BattleBarrierVisual { Name = $"Barrier_{snapshot.InstanceId}", ZAsRelative = false };
            _unit_layer.AddChild(visual);
            _barrierVisuals[snapshot.InstanceId] = visual;
        }
        visual.Configure(this, snapshot);
        UpdateBarrierDecorationStrengths();
        return visual;
    }

    private void UpdateBarrierDecorationStrengths()
    {
        foreach (var field in _barrierVisuals.Values)
            field.DecorationStrength = _barrierVisuals.Count > 1
                && field.Snapshot.OwnerId != _snapshot?.ActiveUnitId ? .5f : 1;
    }

    private void SyncBarrierVisuals()
    {
        var ids = new HashSet<StringName>();
        foreach (var snapshot in _snapshot?.Barriers ?? Array.Empty<BattleBarrierVisualSnapshot>())
        {
            if (snapshot.ActiveLayerCount == 0 || snapshot.RemainingTu <= 0) continue;
            ids.Add(snapshot.InstanceId);
            var visual = EnsureBarrierVisual(snapshot); visual.Reveal = 1; visual.Opacity = 1;
        }
        foreach (var id in _barrierVisuals.Keys.ToArray())
            if (!ids.Contains(id)) RemoveBarrierVisual(id);
    }

    private void RemoveBarrierVisual(StringName id)
    {
        if (!_barrierVisuals.Remove(id, out var visual) || !GodotObject.IsInstanceValid(visual)) return;
        visual.GetParent()?.RemoveChild(visual); visual.Free();
        UpdateBarrierDecorationStrengths();
    }

    private void ClearBarrierVisuals()
    {
        foreach (var id in _barrierVisuals.Keys.ToArray()) RemoveBarrierVisual(id);
        foreach (var caption in _barrierCaptions) caption.Node.Free();
        _barrierCaptions.Clear();
        _playedBarrierContacts.Clear();
    }

    internal bool AdvanceBarrierVisuals(double delta)
    {
        if (!double.IsFinite(delta)) return false;
        _barrierClock += Math.Clamp(delta, 0, .05);
        foreach (var visual in _barrierVisuals.Values) visual.Advance(delta);
        for (int i = _barrierCaptions.Count - 1; i >= 0; i--)
        {
            var caption = _barrierCaptions[i];
            float age = (float)(_barrierClock - caption.At);
            if (age >= .85f) { caption.Node.Free(); _barrierCaptions.RemoveAt(i); }
            else caption.Node.Seek(age / .85f);
        }
        return _barrierVisuals.Count > 0 || _barrierCaptions.Count > 0;
    }

    internal void PresentBarrierContact(BattleBarrierPresentation contact, Vector2? point = null)
    {
        if (contact == null || !_playedBarrierContacts.Add(contact)) return;
        if (!_barrierVisuals.TryGetValue(contact.InstanceId, out var visual))
            visual = EnsureBarrierVisual(contact.Before ?? contact.After);
        visual.Contact(contact, point);
        if (contact.Kind == BattleBarrierPresentationKind.Passage && contact.UnitAfter != null
            && _unitNodesById.TryGetValue(contact.UnitAfter.UnitId, out var token))
        {
            var position = token.Position;
            SetPresentationPose(token, contact.UnitAfter);
            SetPresentationHealth(token, contact.UnitAfter);
            token.Position = position;
            int damage = Math.Max(0, contact.UnitBefore.Hp - contact.UnitAfter.Hp);
            int totalDamage = damage;
            for (int i = _barrierCaptions.Count - 1; i >= 0; i--)
            {
                var previous = _barrierCaptions[i];
                if (previous.UnitId != contact.UnitAfter.UnitId) continue;
                if (previous.From == contact.PassageFrom && previous.To == contact.PassageTo)
                    totalDamage += previous.TotalDamage;
                previous.Node.Free(); _barrierCaptions.RemoveAt(i);
            }
            var previousStatuses = contact.UnitBefore.StatusVisuals ?? Array.Empty<BattleStatusVisualSnapshot>();
            string status = string.Join(" · ", (contact.UnitAfter.StatusVisuals ?? Array.Empty<BattleStatusVisualSnapshot>())
                .Where(value => !previousStatuses.Any(previous => previous.StatusId == value.StatusId))
                .Select(value => BattleStatusSemanticTable.GetDisplayLabel(value.StatusId)));
            string layer = contact.Before.Layers.First(value => value.LayerId == contact.LayerId).DisplayName;
            if (!contact.UnitAfter.IsAlive && contact.UnitAfter.Hp > 0) status = "离场";
            string label = !string.IsNullOrEmpty(status) ? status : totalDamage > 0 ? $"−{totalDamage}" : "穿越";
            string details = !string.IsNullOrEmpty(status) && totalDamage > 0 ? $"穿越总伤害 −{totalDamage}"
                : totalDamage > 0 ? $"穿越累计 · {layer}" : layer;
            var caption = BattleDamageCaption.Create("BarrierPassage", label,
                PresentationCaptionAnchor(token), details);
            AddPresentationNode(caption); _barrierCaptions.Add(new(caption, _barrierClock,
                contact.UnitAfter.UnitId, totalDamage, contact.PassageFrom, contact.PassageTo));
        }
    }

    internal void SetBarrierPresentation(BattleBarrierPresentation fact, float progress)
    {
        if (!_barrierVisuals.TryGetValue(fact.InstanceId, out var visual))
            visual = EnsureBarrierVisual(fact.After ?? fact.Before);
        if (fact.Kind == BattleBarrierPresentationKind.Created)
        { visual.Reveal = Math.Clamp((progress - .15f) / .64f, 0, 1); visual.Opacity = 1; }
        else if (fact.Kind == BattleBarrierPresentationKind.Expired)
        { visual.Reveal = 1; visual.Opacity = 1 - progress * progress; }
    }

    internal void CompleteBarrierPresentation(BattleBarrierPresentation fact)
    {
        if (fact.After == null || fact.After.ActiveLayerCount == 0)
            RemoveBarrierVisual(fact.InstanceId);
        else
        {
            var visual = EnsureBarrierVisual(fact.After); visual.Reveal = 1; visual.Opacity = 1;
        }
    }
}
