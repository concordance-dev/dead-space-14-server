// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Numerics;
using Content.Goobstation.Shared.ModSuits;
using Content.Goobstation.Shared.ModSuits.Components;
using Content.Shared.Actions;
using Content.Shared.Damage.Components;
using Content.Shared.FixedPoint;
using Content.Shared.Inventory;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Components;
using Content.Shared.Popups;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Map;
using Robust.Shared.Network;
using Robust.Shared.Timing;

namespace Content.DeadSpace14.Shared.Rigs;

/// <summary>
/// Implements holographic RIG signal scanning for <see cref="DS14RigLocatorModuleComponent"/>.
/// </summary>
public sealed partial class SharedDS14RigLocatorSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private INetManager _net = default!;
    [Dependency] private InventorySystem _inventory = default!;
    [Dependency] private SharedActionsSystem _actions = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedTransformSystem _transform = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<DS14RigLocatorModuleComponent, ModModuleUsedEvent>(OnLocatorUsed);
        SubscribeLocalEvent<DS14RigLocatorModuleComponent, ModSuitWearerChangedEvent>(OnWearerChanged);
    }

    private void OnWearerChanged(Entity<DS14RigLocatorModuleComponent> ent, ref ModSuitWearerChangedEvent args)
    {
        SetHighlight(ent, false);
    }

    private void OnLocatorUsed(Entity<DS14RigLocatorModuleComponent> ent, ref ModModuleUsedEvent args)
    {
        if (args.Handled)
            return;

        args.Handled = true;
        var user = args.User;
        _audio.PlayPredicted(ent.Comp.PingSound, user, user);

        var userXform = Transform(user);
        var userMap = _transform.GetMapCoordinates(user, userXform);
        var best = FindNearestRigBeacon(user, userMap, ent.Comp.MaxRange);

        if (best == null)
        {
            _popup.PopupClient(Loc.GetString("ds14-rig-locator-none"), user, user);
            return;
        }

        SetHighlight(ent, true);

        var delta = best.Value.Position.Position - userMap.Position;
        var distanceRaw = delta.Length();
        var distance = MathF.Round(distanceRaw);
        var direction = distanceRaw > 0.001f ? delta / distanceRaw : Vector2.UnitY;

        var statusLoc = best.Value.State switch
        {
            MobState.Critical => "ds14-rig-locator-signal-critical",
            MobState.Dead => "ds14-rig-locator-signal-dead",
            _ => "ds14-rig-locator-signal",
        };
        _popup.PopupClient(Loc.GetString(statusLoc, ("distance", distance)), user, user);

        if (_net.IsClient)
            return;

        var angle = direction.ToWorldAngle();
        SpawnAtPosition(ent.Comp.TargetPrototype, _transform.ToCoordinates(best.Value.Position));

        if (distanceRaw >= 0.35f)
        {
            var arrowOffset = MathF.Min(0.65f, distanceRaw * 0.5f);
            var arrowMap = new MapCoordinates(userMap.Position + direction * arrowOffset, userMap.MapId);
            var arrow = SpawnAtPosition(ent.Comp.ArrowPrototype, _transform.ToCoordinates(arrowMap));
            _transform.SetWorldRotation(arrow, angle);
        }

        SpawnBeamSegments(ent, userMap, direction, distanceRaw, angle);
    }

    private void SpawnBeamSegments(
        Entity<DS14RigLocatorModuleComponent> ent,
        MapCoordinates userMap,
        Vector2 direction,
        float distance,
        Angle angle)
    {
        const float beamStart = 0.45f;
        var beamEnd = MathF.Min(distance - 0.35f, ent.Comp.MaxBeamLength);
        var beamSpan = beamEnd - beamStart;
        if (beamSpan < 0.4f)
            return;

        if (beamSpan <= 1f)
        {
            var mid = (beamStart + beamEnd) * 0.5f;
            var beamMap = new MapCoordinates(userMap.Position + direction * mid, userMap.MapId);
            var beam = SpawnAtPosition(ent.Comp.BeamPrototype, _transform.ToCoordinates(beamMap));
            _transform.SetWorldRotation(beam, angle);
            return;
        }

        var count = (int) MathF.Ceiling(beamSpan);
        var firstCenter = beamStart + 0.5f;
        var lastCenter = beamEnd - 0.5f;
        for (var i = 0; i < count; i++)
        {
            var t = count > 1 ? i / (float) (count - 1) : 0f;
            var offset = firstCenter + (lastCenter - firstCenter) * t;
            var beamMap = new MapCoordinates(userMap.Position + direction * offset, userMap.MapId);
            var beam = SpawnAtPosition(ent.Comp.BeamPrototype, _transform.ToCoordinates(beamMap));
            _transform.SetWorldRotation(beam, angle);
        }
    }

    private void SetHighlight(Entity<DS14RigLocatorModuleComponent> ent, bool active)
    {
        ent.Comp.HighlightUntil = active && ent.Comp.HighlightDuration > 0f
            ? _timing.CurTime + TimeSpan.FromSeconds(ent.Comp.HighlightDuration)
            : null;
        Dirty(ent);

        if (TryComp<ModModuleComponent>(ent.Owner, out var module) && module.ActionEntity is { } action)
            _actions.SetToggled(action, active);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        if (!_timing.IsFirstTimePredicted)
            return;

        var now = _timing.CurTime;
        var query = EntityQueryEnumerator<DS14RigLocatorModuleComponent>();
        while (query.MoveNext(out var uid, out var comp))
        {
            if (comp.HighlightUntil is not { } end)
                continue;

            var suitInactive = !TryComp<ModModuleComponent>(uid, out var mod)
                || !TryComp<ModSuitComponent>(mod.Suit, out var suit)
                || suit.State != ModSuitState.Active;

            if (suitInactive || now >= end)
                SetHighlight((uid, comp), false);
        }
    }

    private (EntityUid Target, MapCoordinates Position, MobState State, int Priority)? FindNearestRigBeacon(
        EntityUid user,
        MapCoordinates userMap,
        float maxRange)
    {
        (EntityUid Target, MapCoordinates Position, MobState State, int Priority, float DistSq)? best = null;
        var maxRangeSq = maxRange * maxRange;

        var query = EntityQueryEnumerator<InventoryComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out var inv, out var xform))
        {
            if (uid == user || xform.MapID != userMap.MapId || TerminatingOrDeleted(uid))
                continue;

            if (!_inventory.TryGetSlotEntity(uid, "back", out var backItem, inv) ||
                !HasComp<DS14RigHealthbarComponent>(backItem.Value))
                continue;

            var targetMap = _transform.GetMapCoordinates(uid, xform);
            var distSq = (targetMap.Position - userMap.Position).LengthSquared();
            if (distSq > maxRangeSq)
                continue;

            var state = TryComp<MobStateComponent>(uid, out var mobState) ? mobState.CurrentState : MobState.Alive;
            var injured = TryComp<DamageableComponent>(uid, out var dmg) && dmg.TotalDamage > FixedPoint2.Zero;

            // Lower priority number wins: critical first, then dead/flatlined beacons, then injured, then healthy.
            var priority = state switch
            {
                MobState.Critical => 0,
                MobState.Dead => 1,
                MobState.Alive when injured => 2,
                _ => 3,
            };

            if (best == null ||
                priority < best.Value.Priority ||
                (priority == best.Value.Priority && distSq < best.Value.DistSq))
            {
                best = (uid, targetMap, state, priority, distSq);
            }
        }

        return best == null ? null : (best.Value.Target, best.Value.Position, best.Value.State, best.Value.Priority);
    }
}
