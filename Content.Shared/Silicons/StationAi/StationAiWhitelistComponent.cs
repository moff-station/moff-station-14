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

    // Moffstation - AI Access always visible

    /// <summary>
    /// If true this device will be visible/accessible through the AI overlay only if it is anchored
    /// </summary>
    [DataField, AutoNetworkedField]
    public bool OverlayBypassRequireAnchored = true;

    /// <summary>
    /// If true this device will be visible/accessible through the AI overlay only if it is powered
    /// </summary>
    [DataField, AutoNetworkedField]
    public bool OverlayBypassRequirePowered = true;
    // Moffstation - end
}
