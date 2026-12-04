// SPDX-License-Identifier: AGPL-3.0-or-later

using Robust.Shared.Audio;
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization.TypeSerializers.Implementations.Custom;

namespace Content.DeadSpace14.Shared.Rigs;

/// <summary>
/// RIG locator module that pings for nearby RIG signals and spawns holographic directional, beam, and target markers.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState, AutoGenerateComponentPause]
public sealed partial class DS14RigLocatorModuleComponent : Component
{
    [DataField]
    public float MaxRange = 120f;

    [DataField]
    public float MaxBeamLength = 12f;

    [DataField]
    public float HighlightDuration = 2.5f;

    [DataField]
    public EntProtoId ArrowPrototype = "DS14LocatorArrow";

    [DataField]
    public EntProtoId BeamPrototype = "DS14LocatorBeam";

    [DataField]
    public EntProtoId TargetPrototype = "DS14LocatorTarget";

    [DataField]
    public SoundSpecifier? PingSound;

    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoNetworkedField, AutoPausedField]
    public TimeSpan? HighlightUntil;
}
