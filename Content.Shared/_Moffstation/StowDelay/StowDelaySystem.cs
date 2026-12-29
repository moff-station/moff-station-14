using Content.Shared._ST.Interaction;
using Content.Shared.Clothing.Components;
using Content.Shared.DoAfter;
using Content.Shared.Examine;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Inventory;
using Content.Shared.Item;
using Content.Shared.Storage;
using Content.Shared.Storage.EntitySystems;
using Content.Shared.Strip.Components;
using Robust.Shared.Containers;

namespace Content.Shared._Moffstation.StowDelay;

/// <summary>
/// Delays moving an item between your hands and storage or your inventory slots, scaled by the item's size.
/// </summary>
public sealed partial class StowDelaySystem : EntitySystem
{
    [Dependency] private SharedContainerSystem _container = default!;
    [Dependency] private SharedDoAfterSystem _doAfter = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private SharedInteractionSystem _interaction = default!;
    [Dependency] private InventorySystem _inventory = default!;
    [Dependency] private SharedItemSystem _item = default!;
    [Dependency] private SharedStorageSystem _storage = default!;

    [Dependency] private EntityQuery<ClothingComponent> _clothingQuery;
    [Dependency] private EntityQuery<ItemComponent> _itemQuery;
    [Dependency] private EntityQuery<StorageComponent> _storageQuery;
    [Dependency] private EntityQuery<StowDelayMultiplierComponent> _multiplierQuery;

    private const SlotFlags MovementBreakSlots = SlotFlags.OUTERCLOTHING
                                                       | SlotFlags.INNERCLOTHING
                                                       | SlotFlags.FEET
                                                       | SlotFlags.BACK
                                                       | SlotFlags.BELT;

    // Slots that show the interaction particle when taking an item out, instead of when putting it in
    private const SlotFlags InverseParticleSlots = SlotFlags.SUITSTORAGE | SlotFlags.POCKET;

    // If a stow's doafter duration (with modifiers) is less than or equal to this time it will instead be instant
    private static readonly TimeSpan InstantThreshold = TimeSpan.FromSeconds(0.1);

    [SubscribeLocalEvent]
    private void OnExamined(Entity<StowDelayMultiplierComponent> ent, ref ExaminedEvent args)
    {
        if (!args.IsInDetailsRange)
            return;

        var multiplier = ent.Comp.Multiplier;
        if (multiplier <= 0 || MathHelper.CloseTo(multiplier, 1))
            return;

        var faster = multiplier < 1;
        args.PushMarkup(Loc.GetString(ent.Comp.ExamineText,
            ("faster", faster),
            ("mul", MathF.Round(faster ? 1f / multiplier : multiplier, 1))));
    }

    [SubscribeLocalEvent]
    private void OnStorageDoAfter(Entity<StorageComponent> ent, ref StowStorageDoAfterEvent args)
    {
        if (args.Handled
            || args.Cancelled
            || args.Used is not { } item
            || !_hands.IsHolding(args.User, item)
            || !_hands.CanDrop(args.User, item))
            return;

        args.Handled = args.Location is { } location
            ? _storage.InsertAt(ent.AsNullable(), item, location, out _, args.User, stackAutomatically: false)
            : _storage.PlayerInsertEntityInWorld(ent.AsNullable(), args.User, item);
    }

    [SubscribeLocalEvent]
    private void OnStorageRemoveDoAfter(Entity<StorageComponent> ent, ref UnstowStorageDoAfterEvent args)
    {
        if (args.Handled || args.Cancelled || args.Used is not { } item)
            return;

        if (args.TransferStorage is not { } netTransfer || args.Location is not { } location)
        {
            args.Handled = _storage.GrabItem(ent.AsNullable(), args.User, item);
            return;
        }

        if (!ent.Comp.Container.Contains(item)
            || !TryGetEntity(netTransfer, out var transfer)
            || !_hands.TryPickup(args.User, item, animate: false))
            return;

        args.Handled = _storage.InsertAt(transfer.Value, item, location, out _, args.User, stackAutomatically: false);
    }

    [SubscribeLocalEvent]
    private void OnTransferAllDoAfter(Entity<StorageComponent> ent, ref TransferAllStorageDoAfterEvent args)
    {
        if (args.Handled || args.Cancelled || args.Target is not { } target)
            return;

        _storage.TransferEntities(ent, target, args.User, ent.Comp);
        args.Handled = true;
    }

    [SubscribeLocalEvent]
    private void OnEquipDoAfter(Entity<ItemComponent> ent, ref StowEquipDoAfterEvent args)
    {
        if (args.Handled || args.Cancelled || !_hands.IsHolding(args.User, ent))
            return;

        EntityUid? swapped = null;
        if (_inventory.TryUnequip(args.User, args.Slot, out var removed, silent: true, predicted: true))
            swapped = removed;

        args.Handled = _inventory.TryEquip(args.User, ent, args.Slot, predicted: true, triggerHandContact: true);

        if (swapped != null)
            _hands.PickupOrDrop(args.User, swapped.Value);
    }

    [SubscribeLocalEvent]
    private void OnUnequipDoAfter(Entity<ItemComponent> ent, ref UnstowEquipDoAfterEvent args)
    {
        if (args.Handled
            || args.Cancelled
            || !_inventory.TryGetSlotEntity(args.User, args.Slot, out var current)
            || current != ent.Owner
            || !_inventory.TryUnequip(args.User, args.Slot, predicted: true, triggerHandContact: true))
            return;

        _hands.PickupOrDrop(args.User, ent);
        args.Handled = true;
    }

    public bool TryStartStorageDelay(EntityUid storage, EntityUid user, EntityUid item, ItemStorageLocation? location = null)
    {
        if (!_hands.IsHolding(user, item) || !_itemQuery.TryComp(item, out var itemComp))
            return false;

        var delay = GetStorageDelay(storage, itemComp, remove: false);
        return TryStartDoAfter(user, delay, new StowStorageDoAfterEvent(location), storage, storage, item, breakOnMove: false);
    }

    public bool TryStartStorageTransferDelay(
        Entity<StorageComponent?> storage,
        EntityUid user,
        EntityUid item,
        (EntityUid Storage, ItemStorageLocation Location)? transfer = null)
    {
        if (!Resolve(storage, ref storage.Comp, false)
            || !storage.Comp.Container.Contains(item)
            || !_itemQuery.TryComp(item, out var itemComp)
            || _hands.GetActiveHand(user) is not { } hand
            || !_hands.CanPickupToHand(user, item, hand, item: itemComp))
            return false;

        var delay = GetStorageDelay(storage, itemComp, remove: true);
        if (transfer is { } t)
            delay += GetStorageDelay(t.Storage, itemComp, remove: false);

        var ev = new UnstowStorageDoAfterEvent(GetNetEntity(transfer?.Storage), transfer?.Location);
        return TryStartDoAfter(
            user,
            delay,
            ev,
            storage,
            storage,
            item,
            breakOnMove: false,
            interactionParticles: true,
            particleType: StellarInteractionParticleType.InHandAndTarget);
    }

    public bool TryStartStorageTransferAllDelay(Entity<StorageComponent?> source, EntityUid target, EntityUid user)
    {
        if (!Resolve(source, ref source.Comp, false))
            return false;

        ItemComponent? largest = null;
        foreach (var contained in source.Comp.Container.ContainedEntities)
        {
            if (_itemQuery.TryComp(contained, out var itemComp)
                && (largest == null || _item.GetSizePrototype(itemComp.Size) > _item.GetSizePrototype(largest.Size)))
                largest = itemComp;
        }

        if (largest == null)
            return false;

        var delay = GetStorageDelay(source, largest, remove: true) + GetStorageDelay(target, largest, remove: false);
        return TryStartDoAfter(user, delay, new TransferAllStorageDoAfterEvent(), source, target, source, breakOnMove: false);
    }

    public bool TryStartEquipDelay(EntityUid user, EntityUid target, EntityUid item, string slot)
    {
        if (user != target
            || !_hands.IsHolding(user, item)
            || !_itemQuery.TryComp(item, out var itemComp)
            || !_inventory.TryGetSlot(target, slot, out var slotDefinition))
            return false;

        var delay = GetSlotDelay((item, itemComp), slotDefinition, unequip: false);
        if (_inventory.TryGetSlotEntity(target, slot, out var occupant))
        {
            if (!_itemQuery.TryComp(occupant, out var occupantComp)
                || !_inventory.CanUnequip(user, slot, out _))
                return false;

            delay += GetSlotDelay((occupant.Value, occupantComp), slotDefinition, unequip: true);
        }

        var displayParticles = (slotDefinition.SlotFlags & InverseParticleSlots) == 0;
        return TryStartDoAfter(user, delay, new StowEquipDoAfterEvent(slot), item, target, item, BreakOnMove(item, slotDefinition), interactionParticles: displayParticles);
    }

    public bool TryStartUnequipDelay(EntityUid user, EntityUid target, string slot)
    {
        if (user != target
            || !_inventory.TryGetSlotEntity(target, slot, out var item)
            || !_itemQuery.TryComp(item, out var itemComp)
            || !_inventory.TryGetSlot(target, slot, out var slotDefinition))
            return false;

        var delay = GetSlotDelay((item.Value, itemComp), slotDefinition, unequip: true);
        var displayParticles = (slotDefinition.SlotFlags & InverseParticleSlots) != 0;
        return TryStartDoAfter(user, delay, new UnstowEquipDoAfterEvent(slot), item.Value, target, item.Value, BreakOnMove(item.Value, slotDefinition), interactionParticles: displayParticles);
    }

    public bool TryStartPickupDelay(EntityUid user, EntityUid item)
    {
        if (!_container.TryGetContainingContainer(item, out var container))
            return false;

        if (_storageQuery.HasComp(container.Owner))
            return TryStartStorageTransferDelay(container.Owner, user, item);

        return container.Owner == user
            && _inventory.TryGetSlot(user, container.ID, out _)
            && TryStartUnequipDelay(user, user, container.ID);
    }

    private TimeSpan GetStorageDelay(EntityUid storage, ItemComponent item, bool remove)
    {
        // Nested storage is as slow as the slowest storage around it
        var multiplier = GetStorageMultiplier(storage, remove);
        foreach (var container in _container.GetContainingContainers(storage))
        {
            if (container.ID != StorageComponent.ContainerId)
                break;

            multiplier = MathF.Max(multiplier, GetStorageMultiplier(container.Owner, remove));
        }

        return _item.GetSizePrototype(item.Size).StowDelay * multiplier;
    }

    private float GetStorageMultiplier(EntityUid storage, bool remove)
    {
        if (!_multiplierQuery.TryComp(storage, out var multiplier))
            return 1f;

        return (remove ? multiplier.RemoveMultiplier : multiplier.InsertMultiplier) ?? multiplier.Multiplier;
    }

    private TimeSpan GetSlotDelay(Entity<ItemComponent> item, SlotDefinition slot, bool unequip)
    {
        var delay = _item.GetSizePrototype(item.Comp.Size).StowDelay;
        if (!_clothingQuery.TryComp(item, out var clothing) || (clothing.Slots & slot.SlotFlags) == 0)
            return delay;

        var clothingDelay = unequip ? clothing.UnequipDelay : clothing.EquipDelay;
        return clothingDelay > delay ? clothingDelay : delay;
    }

    private bool BreakOnMove(EntityUid item, SlotDefinition slot)
    {
        if ((slot.SlotFlags & MovementBreakSlots) == 0)
            return false;

        return !_clothingQuery.TryComp(item, out var clothing) || !clothing.EquipWhileMoving;
    }

    private bool TryStartDoAfter(
        EntityUid user,
        TimeSpan delay,
        DoAfterEvent ev,
        EntityUid eventTarget,
        EntityUid target,
        EntityUid item,
        bool breakOnMove,
        bool interactionParticles = false,
        StellarInteractionParticleType particleType = StellarInteractionParticleType.InHand)
    {
        if (delay <= TimeSpan.Zero)
            return false;

        var stealthEv = new BeforeStripEvent(TimeSpan.Zero);
        RaiseLocalEvent(user, ref stealthEv);

        if (delay <= InstantThreshold)
        {
            if (interactionParticles)
                _interaction.DoContactInteraction(user, eventTarget, item, true, interactionParticles: !stealthEv.Stealth, interactionParticleType: particleType);

            return false;
        }

        var started = _doAfter.TryStartDoAfter(new DoAfterArgs(EntityManager, user, delay, ev, eventTarget, target, item)
        {
            Hidden = stealthEv.Stealth,
            BreakOnMove = breakOnMove,
            NeedHand = true,
            BreakOnHandChange = false,
            DuplicateCondition = DuplicateConditions.SameEvent,
        });

        if (started && interactionParticles)
            _interaction.DoContactInteraction(user, eventTarget, item, true, interactionParticles: !stealthEv.Stealth, interactionParticleType: particleType);

        return true;
    }
}
