using Content.Server._Moffstation.Atmos.Components;
using Content.Server._Moffstation.NodeContainer.Nodes;
using Content.Server.Atmos.EntitySystems;
using Content.Server.NodeContainer.EntitySystems;
namespace Content.Server._Moffstation.Atmos.EntitySystems;

public sealed partial class GasSiloSystem : EntitySystem
{
    [Dependency] private NodeContainerSystem _nodes = default!;

    [SubscribeLocalEvent]
    private void OnGasAnalyzed(Entity<GasSiloComponent> ent, ref GasAnalyzerScanEvent ev)
    {
        if (!_nodes.TryGetNode<GasSiloNode>(ent.Owner, ent.Comp.SiloNode, out var node))
            return;

        ev.GasMixtures ??= [];
        ev.GasMixtures.Add(("Silo", node.Air)); // todo : change that (see old code)
    }
}
