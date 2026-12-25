using Robust.Shared.Serialization.TypeSerializers.Implementations.Custom;

namespace Content.Server._Moffstation.GameTicking.Rules.Components;

/// <summary>
/// Game rule for blood bound. Handles conversion.
/// </summary>
[RegisterComponent, Access(typeof(BloodBoundRuleSystem)), AutoGenerateComponentPause]
public sealed partial class BloodBoundRuleComponent : Component
{
    [DataField]
    public TimeSpan ConvertibleUpdateInterval = TimeSpan.FromSeconds(10);

    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoPausedField]
    public TimeSpan NextConvertibleUpdate;
}
