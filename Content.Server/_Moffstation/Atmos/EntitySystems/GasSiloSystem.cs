using Content.Server._Moffstation.Atmos.Components;
//using Content.Server._Moffstation.NodeContainer.Nodes;
using Content.Server.Atmos.EntitySystems;
using Content.Server.NodeContainer.EntitySystems;
using Content.Server.NodeContainer.Nodes;

namespace Content.Server._Moffstation.Atmos.EntitySystems;

public sealed partial class GasSiloSystem : EntitySystem
{
    [Dependency] private NodeContainerSystem _nodes = default!;

    [SubscribeLocalEvent]
    private void OnAnchorChanged(Entity<GasSiloComponent> ent, ref AnchorStateChangedEvent args)
    {
        if (!_nodes.TryGetNode<GasSiloNode>(ent.Owner, ent.Comp.SiloNode, out var silo))
            return;

        silo.ConnectionsEnabled = args.Anchored;
    }

    [SubscribeLocalEvent]
    private void OnAnalyzed(Entity<GasSiloComponent> ent, ref GasAnalyzerScanEvent ev)
    {
        if (!_nodes.TryGetNode<GasSiloNode>(ent.Owner, ent.Comp.SiloNode, out var node))
            return;

        ev.GasMixtures ??= [];

        var airLocal = node.Air.Clone();
        airLocal.Multiply(node.Volume / node.Air.Volume);
        airLocal.Volume = node.Volume;

        ev.GasMixtures.Add(("Silo", airLocal));
    }
}
