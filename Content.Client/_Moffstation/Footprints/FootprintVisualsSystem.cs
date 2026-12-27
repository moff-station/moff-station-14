using Content.Shared._Moffstation.Footprints;
using Robust.Client.GameObjects;
using Robust.Shared.Utility;

namespace Content.Client._Moffstation.Footprints;

/// Draws one sprite layer per print on a footprint entity.
public sealed partial class FootprintVisualsSystem : EntitySystem
{
    [Dependency] private SpriteSystem _sprite = default!;

    [SubscribeLocalEvent]
    private void OnStartup(Entity<FootprintComponent> entity, ref ComponentStartup args)
    {
        UpdateVisuals(entity);
    }

    [SubscribeLocalEvent]
    private void OnComponentState(Entity<FootprintComponent> entity, ref AfterAutoHandleStateEvent args)
    {
        UpdateVisuals(entity);
    }

    [SubscribeLocalEvent]
    private void OnFootprintsChanged(Entity<FootprintComponent> entity, ref FootprintsChangedEvent args)
    {
        UpdateVisuals(entity);
    }

    private void UpdateVisuals(Entity<FootprintComponent> entity)
    {
        if (!TryComp<SpriteComponent>(entity, out var spriteComp))
            return;

        var sprite = new Entity<SpriteComponent>(entity, spriteComp);
        var spriteNullable = sprite.AsNullable();

        for (var index = 0; index < entity.Comp.Prints.Count; index++)
        {
            var print = entity.Comp.Prints[index];
            var layer = _sprite.TryGetLayer(spriteNullable, index, out var existing, logMissing: false)
                ? existing
                : _sprite.AddBlankLayer(sprite, index);

            _sprite.LayerSetOffset(layer, print.Offset);
            _sprite.LayerSetRotation(layer, print.Rotation);
            _sprite.LayerSetColor(layer, print.Color);
            _sprite.LayerSetSprite(layer, new SpriteSpecifier.Rsi(entity.Comp.Sprites, print.State));
        }

        // A full tile drops its oldest print, which leaves a layer past the end.
        while (_sprite.TryGetLayer(spriteNullable, entity.Comp.Prints.Count, out _, logMissing: false))
        {
            _sprite.RemoveLayer(spriteNullable, entity.Comp.Prints.Count);
        }
    }
}
