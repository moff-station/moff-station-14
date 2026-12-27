using Content.Shared._Moffstation.Footprints;
using Content.Shared.Chemistry.Reaction;
using Content.Shared.Chemistry.Reagent;
using Content.Shared.FixedPoint;
using Robust.Shared.Map;

namespace Content.Server._Moffstation.Chemistry.TileReactions;

/// Removes the footprints on a tile.
[DataDefinition]
public sealed partial class CleanFootprintsReaction : ITileReaction
{
    /// Reagent used up per cleaned tile.
    [DataField]
    public FixedPoint2 CleanCost = FixedPoint2.New(0.25f);

    public FixedPoint2 TileReact(TileRef tile,
        ReagentPrototype reagent,
        FixedPoint2 reactVolume,
        IEntityManager entityManager,
        List<ReagentData>? data)
    {
        if (reactVolume < CleanCost ||
            entityManager.System<FootprintSystem>().GetTileFootprint(tile) is not { } print)
        {
            return FixedPoint2.Zero;
        }

        entityManager.QueueDeleteEntity(print);
        return CleanCost;
    }
}
