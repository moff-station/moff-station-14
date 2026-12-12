using Robust.Shared.GameStates;
using System.Numerics;

namespace Content.Shared.Pointing.Components;

[RegisterComponent, NetworkedComponent, AutoGenerateComponentState, AutoGenerateComponentPause]
public sealed partial class PointingArrowComponent : Component
{
    /// <summary>
    /// Used exclusively for the client to hide non-predicted pointing arrows due to animation prediction.
    /// Do not make it a datafield, if we load a game this needs resetting so they can see it.
    /// TODO: If engine ever networks animations cleanly then we can drop this.
    /// </summary>
    [AutoNetworkedField]
    public EntityUid User;

    /// <summary>
    /// The position of the sender when the point began.
    /// </summary>
    [DataField]
    [AutoNetworkedField]
    public Vector2 StartPosition;

    /// <summary>
    /// When the pointing arrow ends
    /// </summary>
    [DataField]
    [AutoNetworkedField]
    [AutoPausedField]
    public TimeSpan EndTime;

    /// <summary>
    /// Whether this arrow should become rogue when its normal lifetime ends.
    /// </summary>
    [DataField]
    [AutoNetworkedField]
    public bool Rogue;

    // MACRO start - point modifiers, custom arrows set their own float height
    /// <summary>
    /// How far the arrow moves up and down during the floating phase.
    /// </summary>
    [DataField]
    public Vector2 Offset = new(0, 0.25f);
    // MACRO end
}
