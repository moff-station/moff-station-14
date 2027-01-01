using Content.Shared._Moffstation.BloodBound.Components;
using Content.Shared._Moffstation.BloodBound.EntitySystems;
using Content.Shared.Antag;
using Content.Shared.StatusIcon.Components;
using Robust.Client.Player;
using Robust.Shared.Prototypes;

namespace Content.Client._Moffstation.BloodBound.EntitySystems;

public sealed partial class ClientBloodBoundSystem : BloodBoundSystem
{
    [Dependency] private IPlayerManager _playerManager = default!;
    [Dependency] private IPrototypeManager _prototypeManager = default!;

    [SubscribeLocalEvent]
    private void OnBloodBoundGetIcons(Entity<BloodBoundComponent> entity, ref GetStatusIconsEvent args)
    {
        if (_playerManager.LocalSession?.AttachedEntity is { } playerEntity &&
            !HasComp<ShowAntagIconsComponent>(playerEntity) &&
            entity.Owner != playerEntity &&
            entity.Comp.Bound != playerEntity)
            return;

        if (_prototypeManager.TryIndex(entity.Comp.BloodBoundIcon, out var iconPrototype))
            args.StatusIcons.Add(iconPrototype);
    }

    [SubscribeLocalEvent]
    private void OnConvertibleGetIcons(Entity<BloodBoundConvertibleComponent> entity, ref GetStatusIconsEvent args)
    {
        if (_prototypeManager.Resolve(entity.Comp.Icon, out var iconPrototype))
            args.StatusIcons.Add(iconPrototype);
    }
}
