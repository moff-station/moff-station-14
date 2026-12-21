#nullable enable
using System.Collections.Generic;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.IntegrationTests.Utility;
using Content.Server.GameTicking;
using Content.Server.Ghost.Roles;
using Content.Server.Ghost.Roles.Components;
using Content.Server.Preferences.Managers;
using Content.Shared._ES.Voting.Components;
using Content.Shared.Antag;
using Content.Shared.Antag.Components;
using Content.Shared.Players;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;

namespace Content.IntegrationTests.Tests.GameRules;

public sealed partial class AntagGhostRoleTest : AntagTest
{
    public override PoolSettings PoolSettings => new()
    {
        Dirty = true,
        DummyTicker = false,
        Connected = false, // Moff - Client reconnects leak memory
        Map = PoolManager.TestStation,
    };

    [SidedDependency(Side.Server)] private IRobustRandom _random = default!;
    [SidedDependency(Side.Server)] private GhostRoleSystem _ghostRole = default!;

    // Moff Start - Client reconnects leak memory
    [SidedDependency(Side.Server)] private IServerPreferencesManager _prefs = default!;
    private ICommonSession _session = default!;

    public override async Task DoSetup()
    {
        await base.DoSetup();
        _session = await Server.AddDummySession();
        await PoolManager.WaitUntil(Server, () => _prefs.HavePreferencesLoaded(_session));
    }
    // Moff end

    private static readonly string[] AntagGameRules = GameDataScrounger.EntitiesWithComponent("AntagSelection");

    [Test]
    [TestOf(typeof(ServerGameTicker)), TestOf(typeof(AntagSelectionSystem)), TestOf(typeof(AntagSelectionComponent)), TestOf(typeof(GhostRoleSystem))]
    [TestCaseSource(nameof(AntagGameRules))]
    [Description($"Ensures all GameRule entities with {nameof(AntagSelectionComponent)} can properly spawn those roles and they can be taken.")]
    [RunOnSide(Side.Server)]
    public void TestAntagGhostRoles(string ruleId)
    {
        var rule = SProtoMan.Index<EntityPrototype>(ruleId);
        Assert.That(rule.TryComp<AntagSelectionComponent>(out var antag, SEntMan.ComponentFactory), Is.True);

        STicker.StartGameRule(ruleId, out var gameRule);

        Dictionary<ProtoId<AntagSpecifierPrototype>, int> rules = [];

        // Moff start - Enrolls don't spawn ghost roles. instead we check if vote entities were spawned
        if (antag!.SelectionTime == AntagSelectionTime.Enroll)
        {
            Assert.That(STryComp<ESSynchronizedVoteManagerComponent>(gameRule, out var voteManager), Is.True);
            Assert.That(voteManager!.VoteEntities, Is.Not.Empty);
            return;
        }
        // Moff end

        foreach (var selector in antag!.Antags)
        {
            var specifier = SProtoMan.Index(selector.Proto);
            var count = selector.GetTargetAntagCount(_random, 1);
            // We should always spawn at least one antag if we add a GameRule
            Assert.That(count, Is.GreaterThan(0));

            if (specifier.SpawnerPrototype == null)
                continue;

            var value = rules.GetValueOrDefault(specifier);
            rules[selector.Proto] = value + count;
        }

        var roleEnumerator = SEntMan.EntityQueryEnumerator<GhostRoleAntagSpawnerComponent, GhostRoleComponent, TransformComponent>();
        while (roleEnumerator.MoveNext(out var spawner, out var role, out var xform))
        {
            // Ensure the ghost role spawner spawned correctly!
            Assert.That(spawner.Rule, Is.EqualTo(gameRule?.Owner));
            Assert.That(spawner.Definition, Is.Not.Null);
            AssertGhostRoleTaken(spawner, role, xform);
            var value = rules[spawner.Definition.Value];
            rules[spawner.Definition.Value] = value - 1;
        }

        // Ensure all ghost roles spawned and were assigned!!!
        Assert.That(rules.Values, Is.All.Zero);

        // End all rules
        STicker.ClearGameRules();
        Assert.That(STicker.GetAddedGameRules(), Is.Empty);
    }

    [Test]
    [TestOf(typeof(ServerGameTicker)), TestOf(typeof(AntagSelectionSystem)), TestOf(typeof(AntagSelectionComponent)), TestOf(typeof(GhostRoleSystem))]
    [Description("Ensures a player can take all antag ghost roles sequentially without transferring unwanted mind data.")]
    [RunOnSide(Side.Server)]
    public void TestAntagGhostRolesSequential()
    {
        foreach (var ruleId in AntagGameRules)
        {
            var rule = SProtoMan.Index<EntityPrototype>(ruleId);
            Assert.That(rule.TryComp<AntagSelectionComponent>(out var antag, SEntMan.ComponentFactory), Is.True);
            // Moff start - Enrolls don't spawn ghost roles. instead we check if vote entities were spawned
            if (antag!.SelectionTime == AntagSelectionTime.Enroll)
                continue;
            // Moff end
            STicker.StartGameRule(ruleId);
        }

        var mind = _session.GetMind(); // Moff - Client reconnects leak memory

        var roleEnumerator = SEntMan.EntityQueryEnumerator<GhostRoleAntagSpawnerComponent, GhostRoleComponent, TransformComponent>();
        while (roleEnumerator.MoveNext(out var spawner, out var role, out var xform))
        {
            AssertGhostRoleTaken(spawner, role, xform);
            var newMind = _session.GetMind(); // Moff - Client reconnects leak memory
            Assert.That(newMind, Is.Not.EqualTo(mind));
            mind = newMind;
        }

        // End all rules
        STicker.ClearGameRules();
        Assert.That(STicker.GetAddedGameRules(), Is.Empty);
    }

    private void AssertGhostRoleTaken(GhostRoleAntagSpawnerComponent spawner, GhostRoleComponent role, TransformComponent xform)
    {
        // Ensure the ghost role spawner spawned correctly!
        Assert.That(spawner.Definition, Is.Not.Null);
        Assert.That(xform.MapUid, Is.Not.Null);
        Assert.That(xform.MapID, Is.Not.EqualTo(MapId.Nullspace));

        // Take the ghost role and ensure we take it!
        // Moff Start - Client reconnects leak memory
        Assert.That(_ghostRole.Takeover(_session, role.Identifier), Is.True);
        Assert.That(_session.AttachedEntity, Is.Not.Null);
        var antag = SProtoMan.Index(spawner.Definition);
        SAssertAntagInitialized(antag!, _session);

        // Ensure we spawned in the correct location
        var sessionXform = SEntMan.GetComponent<TransformComponent>(_session.AttachedEntity!.Value);
        // Moff end
        Assert.That(sessionXform.MapUid, Is.EqualTo(xform.MapUid));

        // We break it up like this cause otherwise it'll sometimes randomly fail
        // TODO: Engine IEquatable for EntityCoordinates
        Assert.That(sessionXform.Coordinates.EntityId, Is.EqualTo(xform.Coordinates.EntityId));

        // I will not get heisentest due to floating point errors
        Assert.That(MathHelper.CloseTo(sessionXform.Coordinates.X, xform.Coordinates.X, 0.001f), Is.True);
        Assert.That(MathHelper.CloseTo(sessionXform.Coordinates.Y, xform.Coordinates.Y, 0.001f), Is.True);
    }
}
