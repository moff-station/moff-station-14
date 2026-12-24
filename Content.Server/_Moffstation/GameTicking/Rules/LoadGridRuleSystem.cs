using System.Numerics;
using Content.Server._Moffstation.GameTicking.Rules.Components;
using Content.Server.Mapping;
using Content.Shared.Antag;
using Content.Shared.GameTicking;
using Content.Shared.GameTicking.Components;
using Content.Shared.Station.Components;
using Content.Shared.Station.Systems;
using Robust.Shared.EntitySerialization.Systems;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Random;

namespace Content.Server._Moffstation.GameTicking.Rules;

public sealed partial class LoadGridRuleSystem : EntitySystem
{
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private GameTicker _gameTicker = default!;
    [Dependency] private MapLoaderSystem _mapLoader = default!;
    [Dependency] private StationSystem _stationSystem = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private SharedMapSystem _mapManager = default!;

    [SubscribeLocalEvent(before: [typeof(AntagSelectionSystem)])] // Antag spawners are placed on this grid
    private void OnStarted(Entity<LoadGridRuleComponent> rule, ref GameRuleStartedEvent args)
    {
        var (uid, component) = rule;

        //Get the station
        if (!_stationSystem.TryGetRandomStation<StationEventEligibleComponent>(out var station))
        {
            Log.Warning($"Unable to find a valid station for {args.RuleId}!");
            _gameTicker.EndGameRule(args.Rule.AsNullable());
            return;
        }

        // Get the map that the main station exists on
        if (_stationSystem.GetLargestGrid(station.Value.Owner) is not { } largestGrid)
        {
            Log.Warning($"Unable to find map for GameRule {args.RuleId}!");
            _gameTicker.EndGameRule(args.Rule.AsNullable());
            return;
        }
        var map = Transform(largestGrid).MapID;
        if (map == MapId.Nullspace)
        {
            Log.Warning($"Attempted to load into nullspace for GameRule {args.RuleId}!");
            _gameTicker.EndGameRule(args.Rule.AsNullable());
            return;
        }

        // Get the next offset of the grid, make sure there are no collisions
        var stationLocation = _transform.GetWorldPosition(largestGrid);
        var offset = Vector2.Zero;

        var attempts = 0;
        while (offset == Vector2.Zero)
        {
            var currentOffset = stationLocation + _random.NextVector2(component.MinimumDistance, component.MaximumDistance);
            var safetyBounds = Box2.UnitCentered.Enlarged(component.SafetyZoneRadius);
            if (!HasCollisions(map, safetyBounds.Translated(currentOffset)))
                offset = currentOffset;
            else if (attempts > component.MaxAttempts)
            {
                Log.Warning($"Unable to find unobstructed location for GameRule {args.RuleId}!");
                _gameTicker.EndGameRule(args.Rule.AsNullable());
                return;
            }
            attempts++;
        }

        // Load the grid
        if (!_mapLoader.TryLoadGrid(map, component.GridPath, out var spawnedGrid, null, offset))
        {
            Log.Warning($"Unable to load grid for GameRule {args.RuleId}!");
            _gameTicker.EndGameRule(args.Rule.AsNullable());
            return;
        }

        var ev = new RuleLoadedGridsEvent(map, [spawnedGrid.Value.Owner]);
        RaiseLocalEvent(uid, ref ev);
    }

    private List<Entity<MapGridComponent>> _mapGrids = new();
    private bool HasCollisions(MapId mapId, Box2 point)
    {
        _mapGrids.Clear();
        _mapManager.FindGridsIntersecting(mapId, point, ref _mapGrids);
        return _mapGrids.Count > 0;
    }
}
