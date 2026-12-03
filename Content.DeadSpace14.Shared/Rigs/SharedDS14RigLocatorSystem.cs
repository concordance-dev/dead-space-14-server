// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Numerics;
using Content.Goobstation.Shared.ModSuits;
using Content.Shared.Damage.Components;
using Content.Shared.FixedPoint;
using Content.Shared.Inventory;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Components;
using Content.Shared.Popups;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Map;
using Robust.Shared.Network;

namespace Content.DeadSpace14.Shared.Rigs;

/// <summary>
/// Implements holographic RIG signal scanning for <see cref="DS14RigLocatorModuleComponent"/>.
/// </summary>
public sealed partial class SharedDS14RigLocatorSystem : EntitySystem
{
    [Dependency] private INetManager _net = default!;
    [Dependency] private InventorySystem _inventory = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedTransformSystem _transform = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<DS14RigLocatorModuleComponent, ModModuleUsedEvent>(OnLocatorUsed);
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

        var delta = best.Value.Position.Position - userMap.Position;
        var distance = MathF.Round(delta.Length());
        var direction = delta.LengthSquared() > 0.001f ? delta.Normalized() : Vector2.UnitY;

        var statusLoc = best.Value.State switch
        {
            MobState.Critical => "ds14-rig-locator-signal-critical",
            MobState.Dead => "ds14-rig-locator-signal-dead",
            _ => "ds14-rig-locator-signal",
        };
        _popup.PopupClient(Loc.GetString(statusLoc, ("distance", distance)), user, user);

        if (_net.IsClient)
            return;

        var spawnMap = new MapCoordinates(userMap.Position + direction * 0.7f, userMap.MapId);
        var arrow = SpawnAtPosition(ent.Comp.ArrowPrototype, _transform.ToCoordinates(spawnMap));
        _transform.SetWorldRotation(arrow, direction.ToWorldAngle());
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

            // Lower priority number wins: critical teammates first, then injured/active beacons, then flatlined beacons.
            var priority = state switch
            {
                MobState.Critical => 0,
                MobState.Alive when injured => 1,
                MobState.Alive => 2,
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
