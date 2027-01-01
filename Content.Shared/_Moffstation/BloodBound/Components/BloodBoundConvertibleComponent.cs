using Content.Shared._Moffstation.BloodBound.EntitySystems;
using Content.Shared.StatusIcon;
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;

namespace Content.Shared._Moffstation.BloodBound.Components;

/// <summary>
/// Marks an entity that initial blood bound can convert. Only sent to initial blood bound.
/// </summary>
[RegisterComponent, NetworkedComponent, Access(typeof(BloodBoundSystem))]
public sealed partial class BloodBoundConvertibleComponent : Component
{
    [DataField]
    public ProtoId<StatusIconPrototype> Icon = "BloodBoundConvertible";

    public override bool SessionSpecific => true;
}
