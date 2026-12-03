// SPDX-License-Identifier: AGPL-3.0-or-later

using Robust.Shared.Audio;
using Robust.Shared.GameStates;
using Robust.Shared.Serialization;

namespace Content.DeadSpace14.Shared.Rigs;

/// <summary>
/// Displays a directional spinal healthbar overlay on a worn RIG and plays vitals audio cues
/// when the wearer transitions into critical condition or flatlines.
/// </summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class DS14RigHealthbarComponent : Component
{
    /// <summary>
    /// Texture-root-relative RSI path containing <c>healthbar_{step}</c> directional states.
    /// </summary>
    [DataField(required: true)]
    public string RsiPath = string.Empty;

    /// <summary>
    /// Inventory slot in which this RIG tracks the wearer's health and renders its spinal healthbar.
    /// </summary>
    [DataField]
    public string Slot = "back";

    /// <summary>
    /// Audio cue played when the wearer transitions from alive to critical condition.
    /// </summary>
    [DataField]
    public SoundSpecifier? CriticalSound;

    /// <summary>
    /// Audio cue played when the wearer transitions to dead.
    /// </summary>
    [DataField]
    public SoundSpecifier? FlatlineSound;
}

/// <summary>
/// Appearance keys synchronized for <see cref="DS14RigHealthbarComponent"/>.
/// </summary>
[Serializable, NetSerializable]
public enum DS14RigHealthbarVisuals : byte
{
    Equipped,
    HealthStep,
}
