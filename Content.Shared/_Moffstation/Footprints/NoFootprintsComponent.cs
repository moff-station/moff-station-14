using Robust.Shared.GameStates;

namespace Content.Shared._Moffstation.Footprints;

/// On an entity or its equipped shoes, stops it from leaving footprints.
[RegisterComponent, NetworkedComponent]
public sealed partial class NoFootprintsComponent : Component
{
}
