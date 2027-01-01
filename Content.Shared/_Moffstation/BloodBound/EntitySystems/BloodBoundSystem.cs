using Content.Shared._Moffstation.BloodBound.Components;
using Content.Shared.Actions;
using Content.Shared.Antag;
using Robust.Shared.GameStates;
using Robust.Shared.Player;

namespace Content.Shared._Moffstation.BloodBound.EntitySystems;

public abstract partial class BloodBoundSystem : EntitySystem
{
    [Dependency] private SharedActionsSystem _actionsSystem = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<InitialBloodBoundComponent, MapInitEvent>(OnInitialBloodBoundMapInit);
        SubscribeLocalEvent<InitialBloodBoundComponent, ComponentShutdown>(OnInitialBloodBoundShutdown);
        SubscribeLocalEvent<BloodBoundComponent, ComponentGetStateAttemptEvent>(OnBloodBoundAttemptGetState);
    }

    private void OnInitialBloodBoundMapInit(Entity<InitialBloodBoundComponent> entity, ref MapInitEvent args)
    {
        _actionsSystem.AddAction(entity, ref entity.Comp.ConvertActionEntity, entity.Comp.ConvertAction);
        Dirty(entity);
        DirtyConvertibleMarkers();
    }

    [SubscribeLocalEvent]
    private void OnInitialBloodBoundPlayerAttached(Entity<InitialBloodBoundComponent> entity, ref PlayerAttachedEvent args)
    {
        DirtyConvertibleMarkers();
    }

    [SubscribeLocalEvent]
    private void OnConvertibleGetStateAttempt(
        Entity<BloodBoundConvertibleComponent> entity,
        ref ComponentGetStateAttemptEvent args)
    {
        args.Cancelled = !HasComp<InitialBloodBoundComponent>(args.Player?.AttachedEntity);
    }

    private void OnInitialBloodBoundShutdown(Entity<InitialBloodBoundComponent> entity, ref ComponentShutdown args)
    {
        _actionsSystem.RemoveAction(entity.Comp.ConvertActionEntity);
    }

    private void OnBloodBoundAttemptGetState(
        Entity<BloodBoundComponent> entity,
        ref ComponentGetStateAttemptEvent args)
    {
        args.Cancelled = !CanGetState(args.Player);
    }

    private bool CanGetState(ICommonSession? player)
    {
        //Apparently this can be null in replays so I am just returning true.
        if (player?.AttachedEntity is not {} uid)
            return true;

        return HasComp<BloodBoundComponent>(uid) || HasComp<ShowAntagIconsComponent>(uid);
    }

    public void SetConvertible(EntityUid target, bool convertible)
    {
        if (convertible)
            EnsureComp<BloodBoundConvertibleComponent>(target);
        else
            RemComp<BloodBoundConvertibleComponent>(target);
    }

    public void ClearConvertible()
    {
        foreach (var ent in EntityQueryEnumerator<BloodBoundConvertibleComponent>())
        {
            RemCompDeferred(ent.Owner, ent.Comp);
        }
    }

    // Markers added while a viewer couldn't see them are never sent unless dirtied again
    private void DirtyConvertibleMarkers()
    {
        foreach (var ent in EntityQueryEnumerator<BloodBoundConvertibleComponent>())
        {
            Dirty(ent.Owner, ent.Comp);
        }
    }
}
