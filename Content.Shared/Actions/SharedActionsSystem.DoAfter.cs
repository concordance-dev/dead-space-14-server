using Content.Shared._Shitmed.DoAfter;
using Content.Shared.Actions.Components;
using Content.Shared.Actions.Events;
using Content.Shared.DoAfter;

namespace Content.Shared.Actions;

public abstract partial class SharedActionsSystem
{
    protected void InitializeActionDoAfter()
    {
        SubscribeLocalEvent<DoAfterArgsComponent, ActionDoAfterEvent>(OnActionDoAfter);
        SubscribeLocalEvent<ActionComponent, InstantActionDoAfterEvent>(OnInstantActionDoAfter);
    }

    private bool TryStartInstantActionDelay(Entity<ActionComponent> action, Entity<DoAfterComponent> performer, RequestPerformActionEvent input)
    {
        var delayEv = new GetDoAfterDelayMultiplierEvent();
        RaiseLocalEvent(performer.Owner, delayEv);
        if (delayEv.MinimumDelay <= TimeSpan.Zero)
            return false;

        var doAfterArgs = new DoAfterArgs(
            EntityManager,
            performer.Owner,
            delayEv.MinimumDelay,
            new InstantActionDoAfterEvent(GetNetEntity(performer.Owner), input),
            action.Owner,
            performer.Owner)
        {
            MultiplyDelay = false,
            ColorOverride = delayEv.ColorOverride,
            BreakOnMove = false,
            NeedHand = false,
            RequireCanInteract = action.Comp.CheckCanInteract,
            DuplicateCondition = DuplicateConditions.SameEvent,
            BlockDuplicate = true,
            CancelDuplicate = false,
        };

        _doAfter.TryStartDoAfter(doAfterArgs, performer.Comp);
        return true;
    }

    private void OnInstantActionDoAfter(Entity<ActionComponent> ent, ref InstantActionDoAfterEvent args)
    {
        if (args.Handled || args.Cancelled)
            return;

        if (!TryGetEntity(args.Performer, out var performer))
            return;

        args.Handled = TryPerformAction(args.Input, performer.Value, skipDoActionRequest: true);
    }

    private bool TryStartActionDoAfter(Entity<DoAfterArgsComponent> ent, Entity<DoAfterComponent?> performer, TimeSpan? originalUseDelay, RequestPerformActionEvent input)
    {
        // relay to user
        if (!Resolve(performer, ref performer.Comp))
            return false;

        var delay = ent.Comp.Delay;

        var netEnt = GetNetEntity(performer);

        var actionDoAfterEvent = new ActionDoAfterEvent(netEnt, originalUseDelay, input);

        var doAfterArgs = new DoAfterArgs(EntityManager, performer, delay, actionDoAfterEvent, ent.Owner, performer)
        {
            AttemptFrequency = ent.Comp.AttemptFrequency,
            Broadcast = ent.Comp.Broadcast,
            Hidden = ent.Comp.Hidden,
            NeedHand = ent.Comp.NeedHand,
            BreakOnHandChange = ent.Comp.BreakOnHandChange,
            BreakOnDropItem = ent.Comp.BreakOnDropItem,
            BreakOnMove = ent.Comp.BreakOnMove,
            BreakOnWeightlessMove = ent.Comp.BreakOnWeightlessMove,
            MovementThreshold = ent.Comp.MovementThreshold,
            DistanceThreshold = ent.Comp.DistanceThreshold,
            BreakOnDamage = ent.Comp.BreakOnDamage,
            DamageThreshold = ent.Comp.DamageThreshold,
            RequireCanInteract = ent.Comp.RequireCanInteract
        };

        return _doAfter.TryStartDoAfter(doAfterArgs, performer);
    }

    private void OnActionDoAfter(Entity<DoAfterArgsComponent> ent, ref ActionDoAfterEvent args)
    {
        if (!_actionQuery.TryComp(ent, out var actionComp))
            return;

        var performer = GetEntity(args.Performer);
        var action = (ent, actionComp);

        // If this doafter is on repeat and was cancelled, start use delay as expected
        if (args.Cancelled && ent.Comp.Repeat)
        {
            SetUseDelay(action, args.OriginalUseDelay);
            RemoveCooldown(action);
            StartUseDelay(action);
            UpdateAction(action);
            return;
        }

        args.Repeat = ent.Comp.Repeat;

        // Set the use delay to 0 so this can repeat properly
        if (ent.Comp.Repeat)
        {
            SetUseDelay(action, TimeSpan.Zero);
        }

        if (args.Cancelled)
            return;

        // Post original doafter, reduce the time on it now for other casts if ables
        if (ent.Comp.DelayReduction != null)
            args.Args.Delay = ent.Comp.DelayReduction.Value;

        // Validate again for charges, blockers, etc
        if (TryPerformAction(args.Input, performer, skipDoActionRequest: true))
            return;

        // Cancel this doafter if we can't validate the action
        _doAfter.Cancel(args.DoAfter.Id, force: true);
    }
}
