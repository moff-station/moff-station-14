using System.Numerics;
using Robust.Shared.GameStates;
using Robust.Shared.Serialization;
using Robust.Shared.Utility;

namespace Content.Shared._Moffstation.Footprints;

/// The footprints on one tile, each with its own color.
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState(raiseAfterAutoHandleState: true)]
[Access(typeof(FootprintSystem))]
public sealed partial class FootprintComponent : Component
{
    // Not a DataField: footprint entities aren't saved.
    [AutoNetworkedField, ViewVariables]
    public List<FootprintData> Prints = new();

    /// Adding a print to a tile that already holds this many drops the oldest.
    [DataField]
    public int MaxPrints = 4;

    [DataField]
    public ResPath Sprites = new("/Textures/_Funkystation/Effects/footprints.rsi");
}

[Serializable, NetSerializable]
public readonly record struct FootprintData(Vector2 Offset, Angle Rotation, Color Color, string State);

/// Raised on a footprint entity when a print is added to it.
[ByRefEvent]
public readonly record struct FootprintsChangedEvent;
