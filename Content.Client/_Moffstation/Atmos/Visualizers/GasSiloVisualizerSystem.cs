using Content.Shared.Atmos.Piping;
using Robust.Client.GameObjects;

namespace Content.Client._Moffstation.Atmos.Visualizers;


public sealed partial class GasSiloVisualizerSystem : VisualizerSystem<GasSiloVisualsComponent>
{
    protected override void OnAppearanceChange(EntityUid uid, GasSiloVisualsComponent component, ref AppearanceChangeEvent args)
    {
        if (args.Sprite == null || !args.TryGetData<Color>(PipeColorVisuals.Color, out var color))
            return;

        var layer = args.Sprite[component.ColoredLayerKey];
        layer.Color = color.WithAlpha(layer.Color.A);
    }
}
