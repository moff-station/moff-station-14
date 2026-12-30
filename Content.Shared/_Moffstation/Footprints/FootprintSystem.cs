using System.Linq;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared._Moffstation.Extensions;
using Content.Shared.Fluids;
using Content.Shared.Fluids.Components;
using Content.Shared.Inventory;
using Content.Shared.Maps;
using Content.Shared.Random.Helpers;
using Content.Shared.Standing;
using JetBrains.Annotations;
using Robust.Shared.GameStates;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Random;
using Robust.Shared.Timing;
using Robust.Shared.Utility;

namespace Content.Shared._Moffstation.Footprints;

public sealed partial class FootprintSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private InventorySystem _inventory = default!;
    [Dependency] private SharedMapSystem _map = default!;
    [Dependency] private SharedPuddleSystem _puddle = default!;
    [Dependency] private SharedSolutionContainerSystem _solutionContainer = default!;
    [Dependency] private StandingStateSystem _standing = default!;
    [Dependency] private TurfSystem _turf = default!;

    [Dependency] private EntityQuery<FootprintComponent> _footprintQuery;
    [Dependency] private EntityQuery<MapGridComponent> _gridQuery;
    [Dependency] private EntityQuery<NoFootprintsComponent> _noFootprintsQuery;

    /// A move longer than this doesn't get a print, as they're probably teleporting.
    private const float MaxStepsPerMove = 4f;

    [SubscribeLocalEvent]
    private void OnEntityMoved(Entity<FootprintOwnerComponent> ent, ref MoveEvent args)
    {
        if (_timing.ApplyingState)
            return;

        if (args.Component.GridUid is not { } gridUid ||
            args.OldPosition.EntityId != gridUid ||
            args.NewPosition.EntityId != gridUid)
        {
            if (ent.Comp.LastPrintPosition == null)
                return;

            ent.Comp.LastPrintPosition = null;
            Dirty(ent);

            return;
        }

        if (!_gridQuery.TryComp(gridUid, out var grid))
            return;

        var newCoords = args.NewPosition;
        var changedTile = _map.CoordinatesToTile(gridUid, grid, args.OldPosition) !=
            _map.CoordinatesToTile(gridUid, grid, newCoords);

        if (!changedTile && ent.Comp.PrintsLeft <= 0)
            return;

        var isStanding = !_standing.IsDown(ent.Owner);

        if (changedTile && _puddle.GetTilePuddle(args.OldPosition).FirstOrNull() is { } puddle)
        {
            if (CanLeaveFootprints(ent))
                StepInPuddle(ent, puddle, newCoords, isStanding);

            return;
        }

        if (ent.Comp.PrintsLeft <= 0)
            return;

        var requiredDistance = isStanding ? ent.Comp.FootstepDistance : ent.Comp.DragDistance;
        if (ent.Comp.LastPrintPosition is not { } last ||
            last.EntityId != gridUid ||
            (newCoords.Position - last.Position).Length() > requiredDistance * MaxStepsPerMove)
        {
            ent.Comp.LastPrintPosition = newCoords;
            Dirty(ent);
            return;
        }

        var stride = newCoords.Position - last.Position;
        if (stride.Length() < requiredDistance || !CanLeaveFootprints(ent))
            return;

        var rotation = stride.ToWorldAngle();

        var stepOffset = isStanding ? ent.Comp.AlternateStepOffset * (ent.Comp.PrintsLeft % 2 == 0 ? 1 : -1) : 0f;
        var coords = newCoords.Offset(rotation.ToVec() * stepOffset);

        ent.Comp.LastPrintPosition = newCoords;
        if (!_puddle.GetTilePuddle(coords).Any())
            CreateFootprint(ent, (gridUid, grid), coords, rotation, isStanding);

        Dirty(ent);
    }

    // Wipes out footprints on a tile after a puddle spawns
    [SubscribeLocalEvent]
    private void OnPuddleMapInit(Entity<PuddleComponent> ent, ref MapInitEvent args)
    {
        var xform = Transform(ent);
        if (xform.GridUid is not { } gridUid || !_gridQuery.TryComp(gridUid, out var grid))
            return;

        if (GetTileFootprint((gridUid, grid), _map.CoordinatesToTile(gridUid, grid, xform.Coordinates)) is { } print)
            QueueDel(print);
    }

    /// When it somehow gets unanchored we delete
    [SubscribeLocalEvent]
    private void OnAnchorChanged(Entity<FootprintComponent> ent, ref AnchorStateChangedEvent args)
    {
        if (args is { Anchored: false, Detaching: false })
            QueueDel(ent);
    }

    /// When a tile gets pried or destroyed or otherwise changed the foobrints go away
    [SubscribeLocalEvent]
    private void OnTileChanged(ref TileChangedEvent args)
    {
        foreach (var change in args.Changes)
        {
            if (_turf.IsSpace(change.NewTile) && GetTileFootprint(args.Entity, change.GridIndices) is { } print)
                QueueDel(print);
        }
    }

    // We be using deltas and shit
    [SubscribeLocalEvent]
    private static void OnGetState(Entity<FootprintComponent> ent, ref ComponentGetState args)
    {
        var prints = ent.Comp.Prints;
        var fromTick = args.FromTick;
        args.State = fromTick <= ent.Comp.CreationTick || prints.TrueForAll(print => print.Tick > fromTick)
            ? new FootprintState([.. prints])
            : new FootprintDeltaState(prints.FindAll(print => print.Tick > fromTick), prints.Count);
    }

    // We be using deltas and shit 2
    [SubscribeLocalEvent]
    private void OnHandleState(Entity<FootprintComponent> ent, ref ComponentHandleState args)
    {
        switch (args.Current)
        {
            case FootprintState state:
                ent.Comp.Prints = [.. state.Prints];
                break;
            case FootprintDeltaState delta:
                delta.ApplyTo(ent.Comp.Prints);
                break;
            default:
                return;
        }

        var ev = new FootprintsChangedEvent();
        RaiseLocalEvent(ent, ref ev);
    }

    /// The footprint entity on a tile, if it has one.
    [PublicAPI]
    public Entity<FootprintComponent>? GetTileFootprint(TileRef tile)
    {
        if (!_gridQuery.TryComp(tile.GridUid, out var grid))
            return null;

        return GetTileFootprint((tile.GridUid, grid), tile.GridIndices);
    }

    private bool CanLeaveFootprints(EntityUid uid)
    {
        return !_noFootprintsQuery.HasComp(uid) &&
            !_inventory.GetAllEquippedEntitiesWithComp(uid, _noFootprintsQuery, SlotFlags.FEET).Any();
    }

    private void StepInPuddle(
        Entity<FootprintOwnerComponent> ent,
        Entity<PuddleComponent> puddle,
        EntityCoordinates coords,
        bool isStanding)
    {
        if (!_solutionContainer.ResolveSolution(puddle.Owner,
                puddle.Comp.SolutionName,
                ref puddle.Comp.Solution,
                out var solution))
        {
            return;
        }

        var absorbents = _puddle.GetAbsorbentReagents(solution);
        if (solution.GetTotalPrototypeQuantity(absorbents) >= solution.Volume)
            return;

        var refill = isStanding ? ent.Comp.MaxFootprints : ent.Comp.MaxBodyprints;

        var oldShare = (float) ent.Comp.PrintsLeft / (ent.Comp.PrintsLeft + refill);
        ent.Comp.PrintColor = Color.InterpolateBetween(solution.GetColorWithout(ProtoMan, absorbents),
            ent.Comp.PrintColor,
            oldShare);
        ent.Comp.PrintsLeft = refill;
        ent.Comp.LastPrintPosition = coords;
        Dirty(ent);
    }

    private void CreateFootprint(
        Entity<FootprintOwnerComponent> ent,
        Entity<MapGridComponent> grid,
        EntityCoordinates coords,
        Angle rotation,
        bool isStanding)
    {
        var max = isStanding ? ent.Comp.MaxFootprints : ent.Comp.MaxBodyprints;
        var color = ent.Comp.PrintColor.WithAlpha(Math.Min(1f, (float) ent.Comp.PrintsLeft / max));
        ent.Comp.PrintsLeft--;

        var tile = _map.CoordinatesToTile(grid, grid, coords);
        var tileCenter = _map.GridTileToLocal(grid, grid, tile);
        if (GetTileFootprint(grid, tile) is not { } print)
        {
            var uid = PredictedSpawnAtPosition(ent.Comp.FootprintPrototype, tileCenter);
            print = (uid, Comp<FootprintComponent>(uid));
        }

        if (print.Comp.Prints.Count >= print.Comp.MaxPrints)
            print.Comp.Prints.RemoveAt(0);

        var random = SharedRandomExtensions.PredictedRandom(_timing, GetNetEntity(ent));
        var state = isStanding ? ent.Comp.FootState : random.Pick(ent.Comp.DragStates);

        print.Comp.Prints.Add(new FootprintData(coords.Position - tileCenter.Position, rotation, color, state, _timing.CurTick));
        Dirty(print);

        var ev = new FootprintsChangedEvent();
        RaiseLocalEvent(print, ref ev);
    }

    private Entity<FootprintComponent>? GetTileFootprint(Entity<MapGridComponent> grid, Vector2i tile)
    {
        var anchored = _map.GetAnchoredEntities(grid, tile);
        while (anchored.MoveNext(out var uid))
        {
            if (_footprintQuery.TryComp(uid, out var footprint))
                return (uid.Value, footprint);
        }

        return null;
    }
}
