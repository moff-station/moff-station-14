using System.Numerics;
using System.Linq; // Carpmosia-edit - AI Navmap
using Content.Client.Pinpointer.UI; // Carpmosia-edit - AI Navmap
using Content.Client.Graphics;
using Content.Shared.CCVar;
using Content.Shared.Power.EntitySystems;
using Content.Shared.Silicons.StationAi;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Client.Player;
using Robust.Shared.Collections; // Carpmosia-edit - AI Navmap
using Robust.Shared.Configuration;
using Robust.Shared.Enums;
using Robust.Shared.Map.Components;
using Robust.Shared.Physics;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Client.Silicons.StationAi;

public sealed partial class StationAiOverlay : Overlay
{
    private static readonly ProtoId<ShaderPrototype> CameraStaticShader = "CameraStatic";
    private static readonly ProtoId<ShaderPrototype> CameraStaticAccessibleShader = "CameraStaticAccessible";
    private static readonly ProtoId<ShaderPrototype> StencilMaskShader = "StencilMask";
    private static readonly ProtoId<ShaderPrototype> StencilDrawShader = "StencilDraw";

    [Dependency] private IClyde _clyde = default!;
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IEntityManager _entManager = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPlayerManager _player = default!;
    [Dependency] private IPrototypeManager _proto = default!;

    // Moff start- Ai Access always visible
    [Dependency] private IEyeManager _eye = default!;
    private SpriteSystem _sprite;
    private SharedTransformSystem _xform;
    private SharedPowerReceiverSystem _power;
    // Moff end

    public override OverlaySpace Space => OverlaySpace.WorldSpace;

    private readonly HashSet<Vector2i> _visibleTiles = new();
    private readonly NavMapControl _navMap = new(); // Carpmosia-edit - AI Navmap

    private readonly OverlayResourceCache<CachedResources> _resources = new();
    private Dictionary<Color, Color> _sRGBLookUp = new(); // Carpmosia-edit - AI Navmap

    private ProtoId<ShaderPrototype> _activeShader = CameraStaticShader;
    private float _updateRate = 1f / 30f;
    private float _accumulator;

    public StationAiOverlay()
    {
        IoCManager.InjectDependencies(this);
        _cfg.OnValueChanged(CCVars.DisableAiStatic, OnAiStaticChanged, invokeImmediately: true);
        // Carpmosia-start - AI Navmap
        _navMap.WallColor = new(102, 102, 102);
        _navMap.TileColor = new(30, 30, 30);
        // Carpmosia-end - AI Navmap

        // Moff start - Ai access always visible
        _sprite = _entManager.System<SpriteSystem>();
        _xform = _entManager.System<SharedTransformSystem>();
        _power = _entManager.System<SharedPowerReceiverSystem>();
        // Moff end
    }

    private void OnAiStaticChanged(bool toggle)
    {
        _activeShader = toggle ? CameraStaticAccessibleShader : CameraStaticShader;
    }

    protected override void Draw(in OverlayDrawArgs args)
    {
        var res = _resources.GetForViewport(args.Viewport, static _ => new CachedResources());

        if (res.StencilTexture?.Texture.Size != args.Viewport.Size)
        {
            res.StaticTexture?.Dispose();
            res.StencilTexture?.Dispose();
            res.StencilTexture = _clyde.CreateRenderTarget(args.Viewport.Size, new RenderTargetFormatParameters(RenderTargetColorFormat.Rgba8Srgb), name: "station-ai-stencil");
            res.StaticTexture = _clyde.CreateRenderTarget(args.Viewport.Size,
                new RenderTargetFormatParameters(RenderTargetColorFormat.Rgba8Srgb),
                name: "station-ai-static");
        }

        var worldHandle = args.WorldHandle;

        var worldBounds = args.WorldBounds;

        var playerEnt = _player.LocalEntity;
        _entManager.TryGetComponent(playerEnt, out TransformComponent? playerXform);
        var gridUid = playerXform?.GridUid ?? EntityUid.Invalid;
        _entManager.TryGetComponent(gridUid, out MapGridComponent? grid);
        _entManager.TryGetComponent(gridUid, out BroadphaseComponent? broadphase);

        var invMatrix = args.Viewport.GetWorldToLocalMatrix();
        _accumulator -= (float) _timing.FrameTime.TotalSeconds;

        if (grid != null && broadphase != null)
        {
            var lookups = _entManager.System<EntityLookupSystem>();
            var xforms = _entManager.System<SharedTransformSystem>();

            _navMap.AiFrameUpdate((float) _timing.FrameTime.TotalSeconds, gridUid); // Carpmosia-edit - AI Navmap
            if (_accumulator <= 0f)
            {
                _accumulator = MathF.Max(0f, _accumulator + _updateRate);
                _visibleTiles.Clear();
                _entManager.System<StationAiVisionSystem>().GetView((gridUid, broadphase, grid), worldBounds, _visibleTiles);
            }

            var gridMatrix = xforms.GetWorldMatrix(gridUid);
            var matty =  Matrix3x2.Multiply(gridMatrix, invMatrix);

            // Draw visible tiles to stencil
            worldHandle.RenderInRenderTarget(res.StencilTexture!, () =>
            {
                worldHandle.SetTransform(matty);

                foreach (var tile in _visibleTiles)
                {
                    var aabb = lookups.GetLocalBounds(tile, grid.TileSize);
                    worldHandle.DrawRect(aabb, Color.White);
                }
            },
            Color.Transparent);

            // Once this is gucci optimise rendering.
            worldHandle.RenderInRenderTarget(res.StaticTexture!,
            () =>
            {
                // Carpmosia-start - AI Navmap
                worldHandle.SetTransform(matty);
                // var shader = _proto.Index(CameraStaticShader).Instance();
                // worldHandle.UseShader(shader);
                // worldHandle.DrawRect(worldBounds, Color.White);
                DrawNavMap(worldHandle, grid);
                // Carpmosia-end - AI Navmap
            },
            Color.Black);
        }
        // Not on a grid
        else
        {
            worldHandle.RenderInRenderTarget(res.StencilTexture!, () =>
            {
            },
            Color.Transparent);

            worldHandle.RenderInRenderTarget(res.StaticTexture!,
            () =>
            {
                worldHandle.SetTransform(Matrix3x2.Identity);
                worldHandle.DrawRect(worldBounds, Color.Black);
            }, Color.Black);
        }

        // Use the lighting as a mask
        worldHandle.UseShader(_proto.Index(StencilMaskShader).Instance());
        worldHandle.DrawTextureRect(res.StencilTexture!.Texture, worldBounds);

        // Draw the static
        worldHandle.UseShader(_proto.Index(StencilDrawShader).Instance());
        worldHandle.DrawTextureRect(res.StaticTexture!.Texture, worldBounds);

        // Moffstation - AI Access always visible
        // Draw accessible devices
        DrawDevices(args.WorldHandle, gridUid);
        // Moffstation - end
    }

    protected override void DisposeBehavior()
    {
        _resources.Dispose();

        base.DisposeBehavior();
    }

    private sealed class CachedResources : IDisposable
    {
        public IRenderTexture? StaticTexture;
        public IRenderTexture? StencilTexture;

        public void Dispose()
        {
            StaticTexture?.Dispose();
            StencilTexture?.Dispose();
        }
    }

    // Carpmosia-start - AI Navmap
    private void DrawNavMap(DrawingHandleWorld handle, MapGridComponent grid)
    {
        if (!_sRGBLookUp.TryGetValue(_navMap.WallColor, out var wallsRGB))
        {
            wallsRGB = Color.ToSrgb(_navMap.WallColor);
            _sRGBLookUp[_navMap.WallColor] = wallsRGB;
        }

        // Draw floor tiles
        if (_navMap.TilePolygons.Any())
        {
            foreach (var (polygonVerts, polygonColor) in _navMap.TilePolygons)
            {
                handle.DrawPrimitives(DrawPrimitiveTopology.TriangleFan, polygonVerts[..polygonVerts.Length], polygonColor);
            }
        }

        // Draw map lines
        if (_navMap.TileLines.Any())
        {
            var lines = new ValueList<Vector2>(_navMap.TileLines.Count * 2);

            foreach (var (o, t) in _navMap.TileLines)
            {
                var origin = new Vector2(o.X, -o.Y);
                var terminus = new Vector2(t.X, -t.Y);

                lines.Add(origin);
                lines.Add(terminus);
            }

            if (lines.Count > 0)
                handle.DrawPrimitives(DrawPrimitiveTopology.LineList, lines.Span, wallsRGB);
        }

        // Draw map rects
        if (_navMap.TileRects.Any())
        {
            var rects = new ValueList<Vector2>(_navMap.TileRects.Count * 8);

            foreach (var (lt, rb) in _navMap.TileRects)
            {
                var leftTop = new Vector2(lt.X, -lt.Y);
                var rightBottom = new Vector2(rb.X, -rb.Y);

                var rightTop = new Vector2(rightBottom.X, leftTop.Y);
                var leftBottom = new Vector2(leftTop.X, rightBottom.Y);

                rects.Add(leftTop);
                rects.Add(rightTop);
                rects.Add(rightTop);
                rects.Add(rightBottom);
                rects.Add(rightBottom);
                rects.Add(leftBottom);
                rects.Add(leftBottom);
                rects.Add(leftTop);
            }

            if (rects.Count > 0)
                handle.DrawPrimitives(DrawPrimitiveTopology.LineList, rects.Span, wallsRGB);
        }
    }
    // Carpmosia-end - AI Navmap

    // Moffstation - AI Access always visible
    private void DrawDevices(DrawingHandleWorld handle, EntityUid? playerGrid)
    {
        var devices = _entManager.EntityQueryEnumerator<StationAiWhitelistComponent, TransformComponent, SpriteComponent>();
        foreach (var device in devices)
        {
            if (! device.Comp1.Enabled ||
                device.Comp2.GridUid != playerGrid ||
                device.Comp1.OverlayBypassRequireAnchored && !device.Comp2.Anchored ||
                device.Comp1.OverlayBypassRequirePowered && !_power.IsPowered(device.Owner))
                continue;

            _sprite.RenderSprite((device.Owner, device.Comp3),
                handle,
                _eye.CurrentEye.Rotation,
                _xform.GetWorldRotation(device.Owner),
                _xform.GetWorldPosition(device.Owner)
                );
        }
    }
    // Moffstation - end
}
