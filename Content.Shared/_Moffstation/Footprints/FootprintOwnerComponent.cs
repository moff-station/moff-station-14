using Robust.Shared.GameStates;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;

namespace Content.Shared._Moffstation.Footprints;

[RegisterComponent, NetworkedComponent, AutoGenerateComponentState, Access(typeof(FootprintSystem))]
public sealed partial class FootprintOwnerComponent : Component
{
    [DataField]
    public int MaxFootprints = 8;

    [DataField]
    public int MaxBodyprints = 4;

    [DataField]
    public EntProtoId<FootprintComponent> FootprintPrototype = "Footprint";

    [DataField]
    public string FootState = "foot";

    [DataField]
    public List<string> DragStates = new()
    {
        "dragging-1",
        "dragging-2",
        "dragging-3",
        "dragging-4",
        "dragging-5",
    };

    [DataField, AutoNetworkedField]
    public Color PrintColor = Color.White;

    [DataField, AutoNetworkedField]
    public int PrintsLeft;

    /// Grid position of the last print or puddle step; the next print is measured from here.
    [DataField, AutoNetworkedField]
    public EntityCoordinates? LastPrintPosition;

    [DataField]
    public float FootstepDistance = 0.5f;

    [DataField]
    public float DragDistance = 1f;

    [DataField]
    public float AlternateStepOffset = 0.0625f;
}
