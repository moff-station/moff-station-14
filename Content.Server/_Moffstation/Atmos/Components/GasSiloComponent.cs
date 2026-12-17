namespace Content.Server._Moffstation.Atmos.Components;

/// <summary>
///     Act as a large pipe which connect to pipe nodes in the same tile when anchored.
/// </summary>
[RegisterComponent]
public sealed partial class GasSiloComponent : Component
{
    [DataField(required: true)]
    public string SiloNode;
}
