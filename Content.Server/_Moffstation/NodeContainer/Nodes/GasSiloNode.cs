using Content.Server.NodeContainer.Nodes;
using Content.Shared.Atmos;
using Content.Shared.NodeContainer;
using Robust.Shared.Map.Components;

namespace Content.Server._Moffstation.NodeContainer.Nodes;

/// <summary>
/// Only connect to <see cref="PipeNode"/> on the same time when anchored, regardless of layer.
/// Do not connect with anything else.
/// </summary>
[DataDefinition]
public sealed partial class GasSiloNode : PipeNode
{
    public override void Initialize(EntityUid owner, IEntityManager entMan)
    {
        base.Initialize(owner, entMan);
        OriginalPipeDirection = PipeDirection.None;
        RotationsEnabled = false;
    }

    // i think it should work ?
    public override IEnumerable<Node> GetReachableNodes(Entity<TransformComponent> xform,
        EntityQuery<NodeContainerComponent> nodeQuery,
        EntityQuery<TransformComponent> xformQuery,
        Entity<MapGridComponent>? grid,
        IEntityManager entMan)
    {
        if (! xform.Comp.Anchored || grid == null)
            yield break;

        var mapSystem = entMan.System<SharedMapSystem>();
        var pos = mapSystem.TileIndicesFor(grid.Value, xform.Comp.Coordinates);

        foreach (var node in NodeHelpers.GetNodesInTile(nodeQuery, grid.Value, pos, mapSystem))
        {
            if (node is PipeNode pipe && pipe != this)
                yield return pipe;
        }

        foreach (var node in base.GetReachableNodes(xform, nodeQuery, xformQuery, grid, entMan))
        {
            yield return node;
        }
    }
}
