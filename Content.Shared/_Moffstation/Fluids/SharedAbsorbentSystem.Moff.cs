using System.Numerics;
using Content.Shared._Moffstation.Footprints;
using Content.Shared.Chemistry.Components;
using Content.Shared.FixedPoint;
using Content.Shared.Maps;
using Content.Shared.Timing.Components;
using Robust.Shared.Map;
using Robust.Shared.Utility;

// ReSharper disable once CheckNamespace
namespace Content.Shared.Fluids;

public abstract partial class SharedAbsorbentSystem
{
    [Dependency] private FootprintSystem _footprint = default!;
    [Dependency] private TurfSystem _turf = default!;

    [Dependency] private EntityQuery<FootprintComponent> _footprintQuery;

    /// The puddle on a tile, or its footprints if it has no puddle.
    private EntityUid? GetTileMoppable(EntityCoordinates coords)
    {
        if (Puddle.GetTilePuddle(coords).FirstOrNull() is { } puddle)
            return puddle.Owner;

        return _turf.TryGetTileRef(coords, out var tile) ? _footprint.GetTileFootprint(tile.Value)?.Owner : null;
    }

    private bool TryFootprintInteract(
        Entity<AbsorbentComponent, UseDelayComponent?> absorbEnt,
        Entity<SolutionComponent> absorberSoln,
        EntityUid user,
        EntityUid target)
    {
        if (!_footprintQuery.HasComp(target))
            return false;

        var (used, absorber, useDelay) = absorbEnt;
        var solution = absorberSoln.Comp.Solution;
        if (absorber.UseAbsorberSolution &&
            solution.GetTotalPrototypeQuantity(Puddle.GetAbsorbentReagents(solution)) == FixedPoint2.Zero)
        {
            _popups.PopupEntity(Loc.GetString("mopping-system-no-water", ("used", used)), used, user);
            return true;
        }

        QueueDel(target);
        _audio.PlayPredicted(absorber.PickupSound, user, user);
        if (useDelay != null)
            _useDelay.TryResetDelay((used, useDelay));

        var userXform = Transform(user);
        var localPos = Vector2.Transform(_transform.GetWorldPosition(target), _transform.GetInvWorldMatrix(userXform));
        _melee.DoLunge(user, used, Angle.Zero, userXform.LocalRotation.RotateVec(localPos), null);

        return true;
    }
}
