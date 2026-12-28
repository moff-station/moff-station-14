using Content.Shared._Moffstation.Footprints;
using Robust.Client.GameObjects;

namespace Content.Client._Moffstation.Footprints;

/// Draws one sprite layer per print on a footprint entity.
public sealed partial class FootprintVisualsSystem : EntitySystem
{
    [Dependency] private SpriteSystem _sprite = default!;

    [Dependency] private EntityQuery<SpriteComponent> _spriteQuery;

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
        if (!_spriteQuery.TryComp(entity, out var spriteComp))
            return;

        var sprite = (entity.Owner, spriteComp);
        var prints = entity.Comp.Prints;

        for (var index = 0; index < prints.Count; index++)
        {
            var print = prints[index];
            if (!_sprite.TryGetLayer(sprite, index, out var layer, logMissing: false))
                layer = _sprite.AddBlankLayer(sprite);

            _sprite.LayerSetOffset(layer, print.Offset);
            _sprite.LayerSetRotation(layer, print.Rotation);
            _sprite.LayerSetColor(layer, print.Color);
            _sprite.LayerSetRsiState(layer, print.State);
        }

        while (_sprite.LayerExists(sprite, prints.Count))
        {
            _sprite.RemoveLayer(sprite, prints.Count);
        }
    }
}
