// SPDX-License-Identifier: AGPL-3.0-or-later

using Robust.Shared.Map;

namespace Content.Shared.Interaction;

/// <summary>
/// Identifies which user interaction entrypoint is about to execute.
/// </summary>
public enum UserInteractionKind : byte
{
    InteractHand,
    InteractUsing,
    UseInHand,
    ActivateInWorld,
    AltInteract,
}

/// <summary>
/// Raised directed on a user right before an immediate interaction runs so effects like stasis can defer it via DoAfter.
/// </summary>
[ByRefEvent]
public record struct BeforeUserInteractionAttemptEvent(
    EntityUid User,
    UserInteractionKind Kind,
    EntityUid? Target,
    EntityUid? Used,
    EntityCoordinates ClickLocation,
    bool CheckCanInteract = true,
    bool CheckCanUse = true,
    bool CheckUseDelay = true,
    bool CheckAccess = true)
{
    public bool Handled;
}
