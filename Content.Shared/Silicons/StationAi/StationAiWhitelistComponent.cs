using Robust.Shared.GameStates;

namespace Content.Shared.Silicons.StationAi;

/// <summary>
/// Indicates an entity that has <see cref="StationAiHeldComponent"/> can interact with this.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState, Access(typeof(SharedStationAiSystem))]
public sealed partial class StationAiWhitelistComponent : Component
{
    [DataField, AutoNetworkedField]
    public bool Enabled = true;

    // Moff start - AI Access always visible
    /// If true this entity is visible and accessible outside of AI vision range.
    /// The entity will need to be anchored and powered to be accessed outside of AI vision range.
    [DataField, AutoNetworkedField]
    public bool BypassOverlay = true;
    // Moff end
}
