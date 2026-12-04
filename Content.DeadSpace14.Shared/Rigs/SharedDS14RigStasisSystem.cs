// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Numerics;
using Content.Goobstation.Shared.ModSuits;
using Content.Goobstation.Shared.ModSuits.Systems;
using Content.Shared._Shitmed.DoAfter;
using Content.Shared.DoAfter;
using Content.Shared.Interaction;
using Content.Shared.Mobs.Components;
using Content.Shared.Movement.Systems;
using Content.Shared.Projectiles;
using Content.Shared.Tag;
using Content.Shared.Weapons.Melee.Events;
using Content.Shared.Weapons.Ranged.Systems;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Map;
using Robust.Shared.Network;
using Robust.Shared.Physics;
using Robust.Shared.Physics.Components;
using Robust.Shared.Physics.Events;
using Robust.Shared.Physics.Systems;
using Robust.Shared.Prototypes;
using Robust.Shared.Spawners;
using Robust.Shared.Timing;

namespace Content.DeadSpace14.Shared.Rigs;

/// <summary>
/// Handles firing RIG stasis bolts, applying stasis slow fields on impact, and expiring active stasis effects.
/// </summary>
public sealed partial class SharedDS14RigStasisSystem : EntitySystem
{
    private static readonly ProtoId<TagPrototype> InstantDoAftersTag = "InstantDoAfters";
    private static readonly Color StasisBarColor = new(0.24f, 0.90f, 1f, 1f);

    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private INetManager _net = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private ModSuitSystem _modSuit = default!;
    [Dependency] private MovementSpeedModifierSystem _movementSpeed = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedDoAfterSystem _doAfter = default!;
    [Dependency] private SharedGunSystem _gun = default!;
    [Dependency] private SharedInteractionSystem _interaction = default!;
    [Dependency] private SharedPhysicsSystem _physics = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private TagSystem _tag = default!;

    private readonly HashSet<EntityUid> _stasisTargets = new();
    private readonly List<EntityUid> _expired = new();
    private readonly HashSet<EntityUid> _bypassUsers = new();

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
        SubscribeLocalEvent<DS14StasisedComponent, GetDoAfterDelayMultiplierEvent>(OnGetDoAfterDelayMultiplier);
        SubscribeLocalEvent<DS14StasisedComponent, BeforeUserInteractionAttemptEvent>(OnBeforeUserInteractionAttempt);

        SubscribeLocalEvent<DoAfterComponent, DS14StasisDelayedActionDoAfterEvent>(OnStasisDelayedActionDoAfter);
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
        var sameMap = targetMapId == fromMap.MapId;
        var delta = sameMap ? targetWorldPos - fromMap.Position : Vector2.Zero;
        var distance = delta.Length();

        var dir = sameMap && distance >= 0.001f
            ? delta / distance
            : _transform.GetWorldRotation(xform).ToWorldVec();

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
            boltComp.DoAfterDelayMultiplier = module.Comp.DoAfterDelayMultiplier;
            boltComp.MinimumActionDelay = module.Comp.MinimumActionDelay;
            boltComp.ImpactSound = module.Comp.HitLoopSound ?? boltComp.ImpactSound;

            if (sameMap)
            {
                boltComp.HasTargetPoint = true;
                boltComp.TargetMapId = targetMapId;
                boltComp.TargetMapPos = targetWorldPos;
                boltComp.TravelDir = dir;
            }
        }

        if (sameMap && distance < 0.1f)
        {
            if (TryComp<ProjectileComponent>(bolt, out var projComp))
                projComp.Shooter = user;

            if (boltComp != null)
                DetonateStasis((bolt, boltComp));

            return;
        }

        if (sameMap && TryComp<TimedDespawnComponent>(bolt, out var despawn))
        {
            var travelTime = distance / MathF.Max(module.Comp.ShootSpeed, 1f);
            despawn.Lifetime = MathF.Max(despawn.Lifetime, travelTime + 0.2f);
        }

        EntityUid? suitUid = _modSuit.TryGetModuleSuit(module.Owner, out var suit) ? suit.Owner : null;
        _gun.ShootProjectile(bolt, dir, Vector2.Zero, suitUid, user, module.Comp.ShootSpeed);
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
                ApplyStasis(
                    target,
                    ent.Comp.Duration,
                    ent.Comp.MoveSpeedMultiplier,
                    ent.Comp.AttackRateMultiplier,
                    ent.Comp.DoAfterDelayMultiplier,
                    ent.Comp.MinimumActionDelay);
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
    public void ApplyStasis(
        EntityUid target,
        float durationSeconds,
        float moveSpeedMultiplier,
        float attackRateMultiplier,
        float doAfterDelayMultiplier = 3f,
        float minimumActionDelay = 0.85f)
    {
        var comp = EnsureComp<DS14StasisedComponent>(target);
        comp.EndTime = _timing.CurTime + TimeSpan.FromSeconds(durationSeconds);
        comp.MoveSpeedMultiplier = moveSpeedMultiplier;
        comp.AttackRateMultiplier = attackRateMultiplier;
        comp.DoAfterDelayMultiplier = doAfterDelayMultiplier;
        comp.MinimumActionDelay = minimumActionDelay;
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

    private void OnGetDoAfterDelayMultiplier(Entity<DS14StasisedComponent> ent, ref GetDoAfterDelayMultiplierEvent args)
    {
        if (ent.Comp.LifeStage >= ComponentLifeStage.Stopping)
            return;

        args.Multiplier *= ent.Comp.DoAfterDelayMultiplier;
        args.ColorOverride ??= StasisBarColor;

        if (!_bypassUsers.Contains(ent.Owner) && ent.Comp.MinimumActionDelay > 0f)
        {
            var minDelay = TimeSpan.FromSeconds(ent.Comp.MinimumActionDelay);
            if (minDelay > args.MinimumDelay)
                args.MinimumDelay = minDelay;
        }
    }

    private void OnBeforeUserInteractionAttempt(Entity<DS14StasisedComponent> ent, ref BeforeUserInteractionAttemptEvent args)
    {
        if (args.Handled
            || ent.Comp.LifeStage >= ComponentLifeStage.Stopping
            || _bypassUsers.Contains(ent.Owner)
            || ent.Comp.MinimumActionDelay <= 0f
            || _tag.HasTag(ent.Owner, InstantDoAftersTag)
            || !HasComp<DoAfterComponent>(ent.Owner))
        {
            return;
        }

        // Prevent un-gated execution while stasised even if a duplicate DoAfter blocks starting a second bar.
        args.Handled = true;

        var needHand = args.Kind is UserInteractionKind.UseInHand or UserInteractionKind.InteractUsing;
        var delayEv = new DS14StasisDelayedActionDoAfterEvent(
            args.Kind,
            GetNetEntity(args.Target),
            GetNetEntity(args.Used),
            GetNetCoordinates(args.ClickLocation),
            args.CheckCanInteract,
            args.CheckCanUse,
            args.CheckUseDelay,
            args.CheckAccess);

        var doAfterArgs = new DoAfterArgs(
            EntityManager,
            ent.Owner,
            TimeSpan.FromSeconds(ent.Comp.MinimumActionDelay),
            delayEv,
            ent.Owner,
            args.Target,
            args.Used)
        {
            MultiplyDelay = false,
            ColorOverride = StasisBarColor,
            NeedHand = needHand,
            BreakOnHandChange = needHand,
            BreakOnDropItem = needHand,
            BreakOnMove = false,
            RequireCanInteract = args.CheckCanInteract,
            DuplicateCondition = DuplicateConditions.SameEvent,
            BlockDuplicate = true,
            CancelDuplicate = false,
        };

        _doAfter.TryStartDoAfter(doAfterArgs);
    }

    private void OnStasisDelayedActionDoAfter(Entity<DoAfterComponent> ent, ref DS14StasisDelayedActionDoAfterEvent args)
    {
        if (args.Handled || args.Cancelled)
            return;

        args.Handled = true;
        var user = args.User;
        if (TerminatingOrDeleted(user))
            return;

        EntityUid? target = TryGetEntity(args.ActionTarget, out var parsedTarget) ? parsedTarget : null;
        EntityUid? used = TryGetEntity(args.ActionUsed, out var parsedUsed) ? parsedUsed : null;

        if (!_bypassUsers.Add(user))
            return;

        try
        {
            switch (args.Kind)
            {
                case UserInteractionKind.InteractHand:
                    if (target is { } handTarget && Exists(handTarget))
                        _interaction.InteractHand(user, handTarget);
                    break;

                case UserInteractionKind.InteractUsing:
                    if (used is { } interactUsed && Exists(interactUsed)
                        && target is { } interactTarget && Exists(interactTarget))
                    {
                        var coords = TryGetEntity(args.ClickLocation.NetEntity, out _)
                            ? GetCoordinates(args.ClickLocation)
                            : Transform(interactTarget).Coordinates;
                        if (!coords.IsValid(EntityManager))
                            coords = Transform(interactTarget).Coordinates;

                        _interaction.InteractUsing(user, interactUsed, interactTarget, coords, args.CheckCanInteract, args.CheckCanUse);
                    }
                    break;

                case UserInteractionKind.UseInHand:
                    if (used is { } handUsed && Exists(handUsed))
                        _interaction.UseInHandInteraction(user, handUsed, args.CheckCanUse, args.CheckCanInteract, args.CheckUseDelay);
                    break;

                case UserInteractionKind.ActivateInWorld:
                    if (target is { } activateTarget && Exists(activateTarget))
                        _interaction.InteractionActivate(user, activateTarget, args.CheckCanInteract, args.CheckUseDelay, args.CheckAccess);
                    break;

                case UserInteractionKind.AltInteract:
                    if (target is { } altTarget && Exists(altTarget))
                        _interaction.AltInteract(user, altTarget);
                    break;
            }
        }
        finally
        {
            _bypassUsers.Remove(user);
        }
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        if (_net.IsClient)
            return;

        var boltQuery = EntityQueryEnumerator<DS14StasisProjectileComponent, TransformComponent>();
        while (boltQuery.MoveNext(out var boltUid, out var boltComp, out var boltXform))
        {
            if (boltComp.Triggered || !boltComp.HasTargetPoint || boltXform.MapID != boltComp.TargetMapId)
                continue;

            var currentPos = _transform.GetMapCoordinates(boltUid, boltXform).Position;
            if (Vector2.Dot(currentPos - boltComp.TargetMapPos, boltComp.TravelDir) < 0f)
                continue;

            _transform.SetMapCoordinates((boltUid, boltXform), new MapCoordinates(boltComp.TargetMapPos, boltComp.TargetMapId));
            DetonateStasis((boltUid, boltComp));
        }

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
