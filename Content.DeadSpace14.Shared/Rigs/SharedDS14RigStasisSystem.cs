// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Numerics;
using Content.Goobstation.Shared.ModSuits;
using Content.Goobstation.Shared.ModSuits.Systems;
using Content.Shared.Mobs.Components;
using Content.Shared.Movement.Systems;
using Content.Shared.Projectiles;
using Content.Shared.Weapons.Melee.Events;
using Content.Shared.Weapons.Ranged.Systems;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Map;
using Robust.Shared.Network;
using Robust.Shared.Physics;
using Robust.Shared.Physics.Components;
using Robust.Shared.Physics.Events;
using Robust.Shared.Physics.Systems;
using Robust.Shared.Spawners;
using Robust.Shared.Timing;

namespace Content.DeadSpace14.Shared.Rigs;

/// <summary>
/// Handles firing RIG stasis bolts, applying stasis slow fields on impact, and expiring active stasis effects.
/// </summary>
public sealed partial class SharedDS14RigStasisSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private INetManager _net = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private ModSuitSystem _modSuit = default!;
    [Dependency] private MovementSpeedModifierSystem _movementSpeed = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedGunSystem _gun = default!;
    [Dependency] private SharedPhysicsSystem _physics = default!;
    [Dependency] private SharedTransformSystem _transform = default!;

    private readonly HashSet<EntityUid> _stasisTargets = new();
    private readonly List<EntityUid> _expired = new();

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<DS14RigStasisModuleComponent, DS14RigStasisActionEvent>(OnStasisAction);
        SubscribeLocalEvent<DS14RigStasisModuleComponent, ModModuleUsedEvent>(OnStasisUiUsed);

        SubscribeLocalEvent<DS14StasisProjectileComponent, StartCollideEvent>(OnBoltCollide);
        SubscribeLocalEvent<DS14StasisProjectileComponent, TimedDespawnEvent>(OnBoltDespawn);

        SubscribeLocalEvent<DS14StasisedComponent, ComponentStartup>(OnStasisStartup);
        SubscribeLocalEvent<DS14StasisedComponent, ComponentShutdown>(OnStasisShutdown);
        SubscribeLocalEvent<DS14StasisedComponent, RefreshMovementSpeedModifiersEvent>(OnRefreshSpeed);
        SubscribeLocalEvent<DS14StasisedComponent, GetMeleeAttackRateEvent>(OnGetAttackRate);
    }

    private void OnStasisAction(Entity<DS14RigStasisModuleComponent> ent, ref DS14RigStasisActionEvent args)
    {
        if (args.Handled)
            return;

        args.Handled = true;
        var user = args.Performer;
        if (!_modSuit.TryStartModuleUse(ent.Owner, user))
            return;

        var targetMap = _transform.ToMapCoordinates(args.Target);
        FireStasisBolt(ent, user, targetMap.Position, targetMap.MapId);
    }

    private void OnStasisUiUsed(Entity<DS14RigStasisModuleComponent> ent, ref ModModuleUsedEvent args)
    {
        if (args.Handled)
            return;

        args.Handled = true;
        var xform = Transform(args.User);
        var mapPos = _transform.GetMapCoordinates(args.User, xform);
        var forward = _transform.GetWorldRotation(xform).ToWorldVec();
        FireStasisBolt(ent, args.User, mapPos.Position + forward * 4f, mapPos.MapId);
    }

    private void FireStasisBolt(
        Entity<DS14RigStasisModuleComponent> module,
        EntityUid user,
        Vector2 targetWorldPos,
        MapId targetMapId)
    {
        _audio.PlayPredicted(module.Comp.BlastSound, user, user);

        if (_net.IsClient)
            return;

        var xform = Transform(user);
        var fromMap = _transform.GetMapCoordinates(user, xform);
        var dir = targetMapId == fromMap.MapId
            ? targetWorldPos - fromMap.Position
            : _transform.GetWorldRotation(xform).ToWorldVec();

        if (dir.LengthSquared() < 0.001f)
            dir = _transform.GetWorldRotation(xform).ToWorldVec();

        if (dir.LengthSquared() < 0.001f)
            dir = Vector2.UnitY;

        dir = dir.Normalized();

        var bolt = SpawnAtPosition(module.Comp.ProjectilePrototype, xform.Coordinates);
        _transform.SetWorldRotation(bolt, dir.ToWorldAngle());

        if (TryComp<DS14StasisProjectileComponent>(bolt, out var boltComp))
        {
            boltComp.Duration = module.Comp.StasisDuration;
            boltComp.ImpactRadius = module.Comp.ImpactRadius;
            boltComp.MoveSpeedMultiplier = module.Comp.MoveSpeedMultiplier;
            boltComp.AttackRateMultiplier = module.Comp.AttackRateMultiplier;
            boltComp.ImpactSound = module.Comp.HitLoopSound ?? boltComp.ImpactSound;
        }

        EntityUid? suitUid = _modSuit.TryGetModuleSuit(module.Owner, out var suit) ? suit.Owner : null;
        var userVel = _physics.GetMapLinearVelocity(user);
        _gun.ShootProjectile(bolt, dir, userVel, suitUid, user, module.Comp.ShootSpeed);
    }

    private void OnBoltCollide(Entity<DS14StasisProjectileComponent> ent, ref StartCollideEvent args)
    {
        if (ent.Comp.Triggered || args.OurFixtureId != "projectile" || !args.OtherFixture.Hard)
            return;

        if (TryComp<ProjectileComponent>(ent.Owner, out var proj) && args.OtherEntity == proj.Shooter)
            return;

        DetonateStasis(ent);
    }

    private void OnBoltDespawn(Entity<DS14StasisProjectileComponent> ent, ref TimedDespawnEvent args)
    {
        DetonateStasis(ent);
    }

    private void DetonateStasis(Entity<DS14StasisProjectileComponent> ent)
    {
        if (ent.Comp.Triggered || _net.IsClient)
            return;

        ent.Comp.Triggered = true;

        var xform = Transform(ent.Owner);

        if (ent.Comp.ImpactSound != null)
            _audio.PlayPvs(ent.Comp.ImpactSound, xform.Coordinates);

        if (ent.Comp.ImpactEffect != null)
            SpawnAtPosition(ent.Comp.ImpactEffect.Value, xform.Coordinates);

        EntityUid? shooter = TryComp<ProjectileComponent>(ent.Owner, out var proj) ? proj.Shooter : null;

        _stasisTargets.Clear();
        _lookup.GetEntitiesInRange(xform.Coordinates, ent.Comp.ImpactRadius, _stasisTargets, LookupFlags.Dynamic);

        foreach (var target in _stasisTargets)
        {
            if (target == ent.Owner || target == shooter || TerminatingOrDeleted(target))
                continue;

            if (HasComp<MobStateComponent>(target))
            {
                ApplyStasis(target, ent.Comp.Duration, ent.Comp.MoveSpeedMultiplier, ent.Comp.AttackRateMultiplier);
                continue;
            }

            if (TryComp<PhysicsComponent>(target, out var body)
                && body.BodyType == BodyType.Dynamic
                && !Transform(target).Anchored)
            {
                _physics.SetLinearVelocity(target, body.LinearVelocity * ent.Comp.DynamicVelocityFactor, body: body);
            }
        }

        QueueDel(ent.Owner);
    }

    /// <summary>
    /// Applies or refreshes the stasis slowdown effect on a target entity.
    /// </summary>
    public void ApplyStasis(EntityUid target, float durationSeconds, float moveSpeedMultiplier, float attackRateMultiplier)
    {
        var comp = EnsureComp<DS14StasisedComponent>(target);
        comp.EndTime = _timing.CurTime + TimeSpan.FromSeconds(durationSeconds);
        comp.MoveSpeedMultiplier = moveSpeedMultiplier;
        comp.AttackRateMultiplier = attackRateMultiplier;
        Dirty(target, comp);
        _movementSpeed.RefreshMovementSpeedModifiers(target);
    }

    private void OnStasisStartup(Entity<DS14StasisedComponent> ent, ref ComponentStartup args)
    {
        _movementSpeed.RefreshMovementSpeedModifiers(ent.Owner);
        var ev = new DS14StasisVisualChangedEvent(true);
        RaiseLocalEvent(ent.Owner, ref ev);
    }

    private void OnStasisShutdown(Entity<DS14StasisedComponent> ent, ref ComponentShutdown args)
    {
        _movementSpeed.RefreshMovementSpeedModifiers(ent.Owner);
        var ev = new DS14StasisVisualChangedEvent(false);
        RaiseLocalEvent(ent.Owner, ref ev);
    }

    private void OnRefreshSpeed(Entity<DS14StasisedComponent> ent, ref RefreshMovementSpeedModifiersEvent args)
    {
        if (ent.Comp.LifeStage >= ComponentLifeStage.Stopping)
            return;

        args.ModifySpeed(ent.Comp.MoveSpeedMultiplier, ent.Comp.MoveSpeedMultiplier);
    }

    private void OnGetAttackRate(Entity<DS14StasisedComponent> ent, ref GetMeleeAttackRateEvent args)
    {
        if (ent.Comp.LifeStage >= ComponentLifeStage.Stopping)
            return;

        args.Multipliers *= ent.Comp.AttackRateMultiplier;
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        if (_net.IsClient)
            return;

        var now = _timing.CurTime;
        _expired.Clear();

        var query = EntityQueryEnumerator<DS14StasisedComponent>();
        while (query.MoveNext(out var uid, out var stasised))
        {
            if (now >= stasised.EndTime)
                _expired.Add(uid);
        }

        foreach (var uid in _expired)
        {
            RemCompDeferred<DS14StasisedComponent>(uid);
        }
    }
}
