// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Shared.Body.Part;
using Content.Shared.Body.Systems;

namespace Content.Shared._Shitmed.DoAfter;

public sealed class GetDoAfterDelayMultiplierEvent(float multiplier = 1f, BodyPartSymmetry? targetBodyPartSymmetry = null) : EntityEventArgs, IBodyPartRelayEvent, IBoneRelayEvent
{
    public float Multiplier = multiplier;

    /// <summary>
    /// Minimum duration applied to DoAfters and instant user actions (when greater than zero).
    /// </summary>
    public TimeSpan MinimumDelay = TimeSpan.Zero;

    /// <summary>
    /// Optional progress bar color override when the started DoAfter does not specify one.
    /// </summary>
    public Color? ColorOverride;

    public BodyPartType TargetBodyPart => BodyPartType.Hand;

    public BodyPartSymmetry? TargetBodyPartSymmetry => targetBodyPartSymmetry;

    public bool RaiseOnParent => true;
}
