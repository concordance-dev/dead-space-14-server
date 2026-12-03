// SPDX-License-Identifier: AGPL-3.0-or-later

using Robust.Shared.Audio;
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;

namespace Content.DeadSpace14.Shared.Rigs;

/// <summary>
/// RIG locator module that pings for nearby RIG signals and spawns a holographic direction arrow.
/// </summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class DS14RigLocatorModuleComponent : Component
{
    [DataField]
    public float MaxRange = 120f;

    [DataField]
    public EntProtoId ArrowPrototype = "DS14LocatorArrow";

    [DataField]
    public SoundSpecifier? PingSound;
}
