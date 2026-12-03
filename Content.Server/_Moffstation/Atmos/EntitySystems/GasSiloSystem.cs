using Content.Server._Moffstation.Atmos.Components;
using Content.Server._Moffstation.NodeContainer.Nodes;
using Content.Server.NodeContainer.EntitySystems;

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
}
