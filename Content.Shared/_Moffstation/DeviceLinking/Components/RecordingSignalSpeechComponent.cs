using Content.Shared.DeviceLinking;
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;

namespace Content.Shared._Moffstation.DeviceLinking.Components;

/// <summary>
/// This is used for entities recording voicelines for a <see cref="SignalSpeechComponent"/>
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class RecordingSignalSpeechComponent : Component
{
    /// <summary>
    /// Port being recorded
    /// </summary>
    [DataField, AutoNetworkedField]
    public ProtoId<SinkPortPrototype> RecordingPort;

    /// <summary>
    /// Minimum lenght for a valid voice line, in characters
    /// </summary>
    [DataField, AutoNetworkedField]
    public int MinLength = 3;

    /// <summary>
    /// Maximum length for a valid voice line, in characters
    /// </summary>
    [DataField, AutoNetworkedField]
    public int MaxLength = 50;
}
