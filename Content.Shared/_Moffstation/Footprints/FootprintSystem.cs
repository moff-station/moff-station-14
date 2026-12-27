using System.Linq;
using System.Numerics;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared._Moffstation.Fluids;
using Content.Shared.FixedPoint;
using Content.Shared.Fluids;
using Content.Shared.Fluids.Components;
using Content.Shared.Interaction;
using Content.Shared.Inventory;
using Content.Shared.Maps;
using Content.Shared.Popups;
using Content.Shared.Random.Helpers;
using Content.Shared.Standing;
using Content.Shared.Timing.Components;
using Content.Shared.Timing.Systems;
using JetBrains.Annotations;
using Robust.Shared.Audio.Systems;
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
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedMapSystem _map = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedPuddleSystem _puddle = default!;
    [Dependency] private SharedSolutionContainerSystem _solutionContainer = default!;
    [Dependency] private StandingStateSystem _standing = default!;
    [Dependency] private TurfSystem _turf = default!;
    [Dependency] private UseDelaySystem _useDelay = default!;

    [Dependency] private EntityQuery<FootprintComponent> _footprintQuery;
    [Dependency] private EntityQuery<MapGridComponent> _gridQuery;
    [Dependency] private EntityQuery<NoFootprintsComponent> _noFootprintsQuery;

    /// A move longer than this many strides is a teleport, not a step.
    private const float MaxStridesPerMove = 4f;

    [SubscribeLocalEvent]
    private void OnEntityMoved(Entity<FootprintOwnerComponent> ent, ref MoveEvent args)
    {
        if (_timing.ApplyingState)
            return;

        if (args.Component.GridUid is not { } gridUid || !_gridQuery.TryComp(gridUid, out var grid))
            return;

        if (args.OldPosition.EntityId != gridUid || args.NewPosition.EntityId != gridUid)
        {
            if (ent.Comp.LastPrintPosition != null)
            {
                ent.Comp.LastPrintPosition = null;
                Dirty(ent);
            }

            return;
        }

        // Puddles are only looked up when entering a tile, so walkers without prints never touch their state.
        var newCoords = args.NewPosition;
        var enteredTile = _map.CoordinatesToTile(gridUid, grid, args.OldPosition) !=
            _map.CoordinatesToTile(gridUid, grid, newCoords);
        if (!enteredTile && ent.Comp.PrintsLeft <= 0)
            return;

        if (_noFootprintsQuery.HasComp(ent) ||
            (_inventory.TryGetSlotEntity(ent.Owner, "shoes", out var shoes) && _noFootprintsQuery.HasComp(shoes)))
            return;

        var isStanding = !_standing.IsDown(ent.Owner);
        if (enteredTile && _puddle.GetTilePuddle(newCoords).FirstOrNull() is { } puddle)
        {
            // Water and other absorbents never color a print; a puddle of only those leaves the feet as they were.
            if (_solutionContainer.ResolveSolution(puddle.Owner,
                    puddle.Comp.SolutionName,
                    ref puddle.Comp.Solution,
                    out var solution) &&
                _puddle.GetAbsorbentReagents(solution) is var absorbents &&
                solution.GetTotalPrototypeQuantity(absorbents) < solution.Volume)
            {
                var refill = isStanding ? ent.Comp.MaxFootprints : ent.Comp.MaxBodyprints;

                // Prints still on the feet keep their share of the color.
                var oldShare = (float) ent.Comp.PrintsLeft / (ent.Comp.PrintsLeft + refill);
                ent.Comp.PrintColor = Color.InterpolateBetween(solution.GetColorWithout(ProtoMan, absorbents),
                    ent.Comp.PrintColor,
                    oldShare);
                ent.Comp.PrintsLeft = refill;
                ent.Comp.PrintsFromPuddle = refill;
                ent.Comp.LastPrintPosition = newCoords;
                Dirty(ent);
            }

            return;
        }

        if (ent.Comp.PrintsLeft <= 0)
            return;

        var requiredDistance = isStanding ? ent.Comp.FootstepDistance : ent.Comp.DragDistance;
        if (ent.Comp.LastPrintPosition is not { } last ||
            last.EntityId != gridUid ||
            (newCoords.Position - last.Position).Length() > requiredDistance * MaxStridesPerMove)
        {
            // First move after loading, a grid change or a teleport: measure from here instead of printing.
            ent.Comp.LastPrintPosition = newCoords;
            Dirty(ent);
            return;
        }

        var stride = newCoords.Position - last.Position;
        if (stride.Length() < requiredDistance)
            return;

        var walkAngle = stride.ToAngle();
        var rotation = walkAngle + Angle.FromDegrees(90);

        // Feet alternate by print count, which is networked, so the client picks the same side.
        var stepOffset = isStanding ? ent.Comp.AlternateStepOffset * (ent.Comp.PrintsLeft % 2 == 0 ? 1 : -1) : 0f;
        var rightVector = new Angle(walkAngle.Theta - Math.PI / 2).ToVec();
        var coords = new EntityCoordinates(gridUid, newCoords.Position + rightVector * stepOffset);

        ent.Comp.LastPrintPosition = newCoords;
        if (!_puddle.GetTilePuddle(coords).Any())
            CreateFootprint(ent, (gridUid, grid), coords, rotation, isStanding);

        Dirty(ent);
    }

    [SubscribeLocalEvent]
    private void OnPuddleMapInit(Entity<PuddleComponent> ent, ref MapInitEvent args)
    {
        // A puddle covers the footprints under it.
        var xform = Transform(ent);
        if (xform.GridUid is not { } gridUid || !_gridQuery.TryComp(gridUid, out var grid))
            return;

        if (GetTileFootprint((gridUid, grid), _map.CoordinatesToTile(gridUid, grid, xform.Coordinates)) is { } print)
            QueueDel(print);
    }

    [SubscribeLocalEvent]
    private void OnAbsorbentFloorInteract(Entity<AbsorbentComponent> ent, ref AbsorbentFloorInteractEvent args)
    {
        if (_turf.TryGetTileRef(args.ClickLocation, out var tile) && GetTileFootprint(tile.Value) is { } print)
            args.Handled = TryMop(ent, args.User, print);
    }

    // Cleanbots and other mobs that are their own mop.
    [SubscribeLocalEvent]
    private void OnActivateInWorld(Entity<FootprintComponent> ent, ref ActivateInWorldEvent args)
    {
        if (!args.Handled && TryComp<AbsorbentComponent>(args.User, out var absorbent))
            args.Handled = TryMop((args.User, absorbent), args.User, ent);
    }

    [SubscribeLocalEvent]
    private void OnAnchorChanged(Entity<FootprintComponent> ent, ref AnchorStateChangedEvent args)
    {
        if (!args.Anchored && !args.Detaching)
            QueueDel(ent);
    }

    [SubscribeLocalEvent]
    private void OnTileChanged(ref TileChangedEvent args)
    {
        foreach (var change in args.Changes)
        {
            if (_turf.IsSpace(change.NewTile) && GetTileFootprint(args.Entity, change.GridIndices) is { } print)
                QueueDel(print);
        }
    }

    /// The footprint entity on a tile, if it has one.
    [PublicAPI]
    public Entity<FootprintComponent>? GetTileFootprint(TileRef tile)
    {
        if (!_gridQuery.TryComp(tile.GridUid, out var grid))
            return null;

        return GetTileFootprint((tile.GridUid, grid), tile.GridIndices);
    }

    private bool TryMop(Entity<AbsorbentComponent> ent, EntityUid user, Entity<FootprintComponent> print)
    {
        if (TryComp<UseDelayComponent>(ent, out var useDelay) && _useDelay.IsDelayed((ent.Owner, useDelay)))
            return false;

        if (ent.Comp.UseAbsorberSolution &&
            (!_solutionContainer.TryGetSolution(ent.Owner, ent.Comp.SolutionName, out _, out var solution) ||
            solution.GetTotalPrototypeQuantity(_puddle.GetAbsorbentReagents(solution)) == FixedPoint2.Zero))
        {
            _popup.PopupEntity(Loc.GetString("mopping-system-no-water", ("used", ent)), ent, user);
            return true;
        }

        QueueDel(print);
        _audio.PlayPredicted(ent.Comp.PickupSound, user, user);
        if (useDelay != null)
            _useDelay.TryResetDelay((ent.Owner, useDelay));

        return true;
    }

    private void CreateFootprint(
        Entity<FootprintOwnerComponent> ent,
        Entity<MapGridComponent> grid,
        EntityCoordinates coords,
        Angle rotation,
        bool isStanding)
    {
        var alpha = Math.Clamp((float) ent.Comp.PrintsLeft / ent.Comp.PrintsFromPuddle, 0f, 1f);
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
        var color = ent.Comp.PrintColor.WithAlpha(alpha);
        print.Comp.Prints.Add(new FootprintData(coords.Position - tileCenter.Position, rotation, color, state));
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
