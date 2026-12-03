// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Shared.Damage.Components;
using Content.Shared.Damage.Systems;
using Content.Shared.FixedPoint;
using Content.Shared.Inventory;
using Content.Shared.Inventory.Events;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Components;
using Content.Shared.Mobs.Systems;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Network;

namespace Content.Shared.DeadSpace14.Rigs;

/// <summary>
/// Updates equipped RIG spinal healthbar appearance data in response to equip, damage, and mob-state changes,
/// and triggers vitals audio cues on server state transitions.
/// </summary>
public sealed class SharedDS14RigHealthbarSystem : EntitySystem
{
    [Dependency] private readonly INetManager _net = default!;
    [Dependency] private readonly SharedAppearanceSystem _appearance = default!;
    [Dependency] private readonly SharedAudioSystem _audio = default!;
    [Dependency] private readonly InventorySystem _inventory = default!;
    [Dependency] private readonly MobThresholdSystem _mobThresholds = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<DS14RigHealthbarComponent, GotEquippedEvent>(OnGotEquipped);
        SubscribeLocalEvent<DS14RigHealthbarComponent, GotUnequippedEvent>(OnGotUnequipped);
        SubscribeLocalEvent<InventoryComponent, DamageChangedEvent>(OnWearerDamageChanged);
        SubscribeLocalEvent<InventoryComponent, MobStateChangedEvent>(OnWearerMobStateChanged);
    }

    private void OnGotEquipped(Entity<DS14RigHealthbarComponent> ent, ref GotEquippedEvent args)
    {
        if (args.Slot != ent.Comp.Slot)
            return;

        UpdateRigVisuals(ent, args.Equipee, equipped: true);
    }

    private void OnGotUnequipped(Entity<DS14RigHealthbarComponent> ent, ref GotUnequippedEvent args)
    {
        if (args.Slot != ent.Comp.Slot)
            return;

        UpdateRigVisuals(ent, null, equipped: false);
    }

    private void OnWearerDamageChanged(Entity<InventoryComponent> ent, ref DamageChangedEvent args)
    {
        if (!TryGetEquippedRig(ent, out var rig))
            return;

        UpdateRigVisuals(rig, ent.Owner, equipped: true);
    }

    private void OnWearerMobStateChanged(Entity<InventoryComponent> ent, ref MobStateChangedEvent args)
    {
        if (!TryGetEquippedRig(ent, out var rig))
            return;

        UpdateRigVisuals(rig, ent.Owner, equipped: true);

        if (!_net.IsServer)
            return;

        if (args.NewMobState == MobState.Critical && args.OldMobState == MobState.Alive)
        {
            _audio.PlayPvs(rig.Comp.CriticalSound, rig.Owner);
        }
        else if (args.NewMobState == MobState.Dead && args.OldMobState != MobState.Dead)
        {
            _audio.PlayPvs(rig.Comp.FlatlineSound, rig.Owner);
        }
    }

    private bool TryGetEquippedRig(Entity<InventoryComponent> wearer, out Entity<DS14RigHealthbarComponent> rig)
    {
        rig = default;

        if (!_inventory.TryGetSlotEntity(wearer.Owner, "back", out var backItem, wearer.Comp))
            return false;

        if (!TryComp<DS14RigHealthbarComponent>(backItem.Value, out var comp) || comp.Slot != "back")
            return false;

        rig = (backItem.Value, comp);
        return true;
    }

    private void UpdateRigVisuals(Entity<DS14RigHealthbarComponent> rig, EntityUid? wearer, bool equipped)
    {
        if (!TryComp<AppearanceComponent>(rig.Owner, out var appearance))
            return;

        var step = equipped && wearer != null ? ComputeHealthStep(wearer.Value) : 100;

        if (!_appearance.TryGetData<bool>(rig.Owner, DS14RigHealthbarVisuals.Equipped, out var prevEquipped, appearance) ||
            prevEquipped != equipped)
        {
            _appearance.SetData(rig.Owner, DS14RigHealthbarVisuals.Equipped, equipped, appearance);
        }

        if (!_appearance.TryGetData<int>(rig.Owner, DS14RigHealthbarVisuals.HealthStep, out var prevStep, appearance) ||
            prevStep != step)
        {
            _appearance.SetData(rig.Owner, DS14RigHealthbarVisuals.HealthStep, step, appearance);
        }
    }

    /// <summary>
    /// Computes the quantized RIG healthbar step (<c>0</c>, <c>10</c>, ..., <c>100</c>) for a wearer.
    /// </summary>
    public int ComputeHealthStep(EntityUid wearer)
    {
        if (TryComp<MobStateComponent>(wearer, out var mobState))
        {
            if (mobState.CurrentState == MobState.Dead)
                return 0;

            if (mobState.CurrentState == MobState.Critical)
                return 10;
        }

        if (!TryComp<DamageableComponent>(wearer, out var damageable) || damageable.TotalDamage <= FixedPoint2.Zero)
            return 100;

        if (!_mobThresholds.TryGetThresholdForState(wearer, MobState.Critical, out var threshold) ||
            threshold <= FixedPoint2.Zero)
        {
            if (!_mobThresholds.TryGetThresholdForState(wearer, MobState.Dead, out threshold) ||
                threshold <= FixedPoint2.Zero)
            {
                return 100;
            }
        }

        var fraction = Math.Clamp(1f - (float) (damageable.TotalDamage / threshold.Value), 0f, 1f);
        var rounded = (int) MathF.Round(fraction * 10f, MidpointRounding.AwayFromZero) * 10;
        return Math.Clamp(rounded, 10, 100);
    }
}
