using Content.Shared.SubFloor;

namespace Content.Shared._Moffstation.Subfloor;

/// <summary>
/// For entity that become transparent when seen with a t-ray scanner.
/// </summary>
[RegisterComponent]
public sealed partial class TrayTransparentComponent : Component
{
    /// <summary>
    /// Mode that need used to make the element appear transparent
    /// </summary>
    [DataField]
    public TrayScannerMode ScannerMode = TrayScannerMode.All;

    /// <summary>
    /// Alpha override when appearing transparent.
    /// </summary>
    [DataField]
    public float Alpha = 0.5f;

    public float BaseAlpha = 1f;
}
