// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Shared.Actions;
using Robust.Shared.Audio;
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization.TypeSerializers.Implementations.Custom;

namespace Content.DeadSpace14.Shared.Rigs;

/// <summary>
/// RIG module component allowing the wearer to fire a stasis energy bolt that temporarily slows targets.
/// </summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class DS14RigStasisModuleComponent : Component
{
    [DataField]
    public EntProtoId ProjectilePrototype = "DS14StasisBolt";

    [DataField]
    public float ShootSpeed = 14f;

    [DataField]
    public float StasisDuration = 5f;

    [DataField]
    public float ImpactRadius = 1.35f;

    [DataField]
    public float MoveSpeedMultiplier = 0.25f;

    [DataField]
    public float AttackRateMultiplier = 0.35f;

    [DataField]
    public SoundSpecifier? BlastSound;

    [DataField]
    public SoundSpecifier? HitLoopSound;
}

/// <summary>
/// Attached to stasis projectiles to trigger area stasis slowdown on collision or despawn.
/// </summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class DS14StasisProjectileComponent : Component
{
    [DataField]
    public float Duration = 5f;

    [DataField]
    public float ImpactRadius = 1.35f;

    [DataField]
    public float MoveSpeedMultiplier = 0.25f;

    [DataField]
    public float AttackRateMultiplier = 0.35f;

    [DataField]
    public float DynamicVelocityFactor = 0.15f;

    [DataField]
    public EntProtoId? ImpactEffect = "DS14StasisImpactEffect";

    [DataField]
    public SoundSpecifier? ImpactSound;

    [ViewVariables]
    public bool Triggered;
}

/// <summary>
/// Applied to entities slowed by a RIG stasis blast until <see cref="EndTime"/>.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState, AutoGenerateComponentPause]
public sealed partial class DS14StasisedComponent : Component
{
    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoNetworkedField, AutoPausedField]
    public TimeSpan EndTime;

    [DataField, AutoNetworkedField]
    public float MoveSpeedMultiplier = 0.25f;

    [DataField, AutoNetworkedField]
    public float AttackRateMultiplier = 0.35f;
}

/// <summary>
/// World-targeted action event for firing the RIG stasis module toward cursor coordinates.
/// </summary>
public sealed partial class DS14RigStasisActionEvent : WorldTargetActionEvent;

/// <summary>
/// Raised locally when stasis status starts or shuts down so client visualizers avoid duplicate component lifecycle subscriptions.
/// </summary>
[ByRefEvent]
public readonly record struct DS14StasisVisualChangedEvent(bool Active);
