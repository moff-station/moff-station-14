using System.Diagnostics.CodeAnalysis;
using System.Linq;
using Content.Server._Moffstation.BloodBound.EntitySystems;
using Content.Server._Moffstation.GameTicking.Rules.Components;
using Content.Server._Moffstation.Roles;
using Content.Server._Moffstation.Station;
using Content.Shared._Moffstation.Extensions;
using Content.Server.Administration.Logs;
using Content.Server.Mind;
using Content.Server.Objectives;
using Content.Server.Objectives.Components;
using Content.Server.Objectives.Systems;
using Content.Server.Popups;
using Content.Server.Preferences.Managers;
using Content.Server.Roles;
using Content.Server.Stunnable;
using Content.Shared._Moffstation.BloodBound.Components;
using Content.Shared.Antag;
using Content.Shared.Database;
using Content.Shared.GameTicking.Components;
using Content.Shared.GameTicking.Rules;
using Content.Shared.Humanoid;
using Content.Shared.IdentityManagement;
using Content.Shared.Mind;
using Content.Shared.Mindshield;
using Content.Shared.Mobs.Systems;
using Content.Shared.NPC.Systems;
using Content.Shared.Popups;
using Content.Shared.Roles;
using Content.Shared.Roles.Components;
using Content.Shared.Zombies;
using Robust.Server.Player;
using Robust.Shared.Network;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;

namespace Content.Server._Moffstation.GameTicking.Rules;

public sealed partial class BloodBoundRuleSystem : GameRuleSystem<BloodBoundRuleComponent>
{
    [Dependency] private IAdminLogManager _adminLogManager = default!;
    [Dependency] private IEntityManager _entityManager = default!;
    [Dependency] private IPlayerManager _playerManager = default!;
    [Dependency] private IServerPreferencesManager _preferencesManager = default!;
    [Dependency] private AntagSelectionSystem _antagSystem = default!;
    [Dependency] private MindShieldSystem _mindShield = default!;
    [Dependency] private MindSystem _mindSystem = default!;
    [Dependency] private MobStateSystem _mobStateSystem = default!;
    [Dependency] private NpcFactionSystem _npcFactionSystem = default!;
    [Dependency] private ObjectivesSystem _objectivesSystem = default!;
    [Dependency] private PopupSystem _popupSystem = default!;
    [Dependency] private RoleSystem _roleSystem = default!;
    [Dependency] private StunSystem _stunSystem = default!;
    [Dependency] private TargetObjectiveSystem _targetObjectiveSystem = default!;
    [Dependency] private ServerBloodBoundSystem _bloodBound = default!;
    [Dependency] private MoffProfileSpawnedSystem _moffProfileSpawned = default!;

    [Dependency] private EntityQuery<BloodBoundComponent> _bloodBoundQuery;
    [Dependency] private EntityQuery<TargetObjectiveComponent> _targetObjectiveQuery;
    [Dependency] private EntityQuery<ZombieComponent> _zombieQuery;

    private static readonly ProtoId<RoleTypePrototype>[] ImmuneRoleTypes =
        {"SoloAntagonist", "TeamAntagonist"}; // Traitors and Nukies and other team antags

    private static readonly ProtoId<AntagPrototype> RequiredAntagPreference = "BloodBoundConvertible";

    private static readonly LocId FailedNoMind = "moff-blood-bound-convert-failed-no-mind";
    private static readonly LocId FailedAlreadyBound = "moff-blood-bound-convert-failed-already-bound";
    private static readonly LocId FailedHasBound = "moff-blood-bound-convert-failed-has-bound";
    private static readonly LocId FailedTarget = "moff-blood-bound-convert-failed-target";
    private static readonly LocId FailedZombie = "moff-blood-bound-convert-failed-zombie";
    private static readonly LocId FailedShielded = "moff-blood-bound-convert-failed-shielded";
    private static readonly LocId FailedDead = "moff-blood-bound-convert-failed-dead";
    private static readonly LocId FailedPreference = "moff-blood-bound-convert-failed-preference";

    protected override void ActiveTick(EntityUid uid,
        BloodBoundRuleComponent component,
        GameRuleComponent gameRule,
        float frameTime)
    {
        base.ActiveTick(uid, component, gameRule, frameTime);

        if (Timing.CurTime < component.NextConvertibleUpdate)
            return;

        component.NextConvertibleUpdate = Timing.CurTime + component.ConvertibleUpdateInterval;

        // Check if any blood bounds can even convert in the first place.
        // If they can't then don't bother running the expensive ass check on everyone in the round
        var anyCanConvert = false;
        foreach (var initial in EntityQueryEnumerator<InitialBloodBoundComponent>())
        {
            if (!CanConvert(initial.AsNullable(), out _))
                continue;

            anyCanConvert = true;
            break;
        }

        if (!anyCanConvert)
        {
            _bloodBound.ClearConvertible();
            return;
        }

        // This checks over every player in the round to see if they can be converted.
        foreach (var target in EntityQueryEnumerator<HumanoidProfileComponent>())
        {
            _bloodBound.SetConvertible(target, CanBeConverted(target, out _));
        }
    }

    protected override void Ended(Entity<BloodBoundRuleComponent> rule, ref GameRuleEndedEvent args)
    {
        base.Ended(rule, ref args);

        _bloodBound.ClearConvertible();
    }

    [SubscribeLocalEvent]
    private void OnObjectivesTextPrepend(Entity<BloodBoundRuleComponent> entity, ref ObjectivesTextPrependEvent args)
    {
        var antags = _antagSystem.GetAntagIdentifiers(entity.Owner);

        foreach (var (mind, sessionData, name) in antags)
        {
            if (!_roleSystem.MindHasRole<BloodBoundRoleComponent>(mind, out var role))
                continue;

            var boundRole = role.Value.Comp2;

            if (boundRole.Bound == null)
                continue;

            if (!_mindSystem.TryGetMind(boundRole.Bound.Value, out _, out var boundMind)
                || boundMind.UserId == null)
            {
                args.Text += "\n" + Loc.GetString("moff-blood-bound-round-end-no-mind",
                    ("name", name),
                    ("username", sessionData.UserName),
                    ("boundName", MetaData(role.Value).EntityName));

                continue;
            }

            var boundUsername = _playerManager.GetPlayerData(boundMind.UserId.Value).UserName;

            args.Text += "\n" + Loc.GetString("moff-blood-bound-round-end",
                ("name", name),
                ("username", sessionData.UserName),
                ("boundName", MetaData(boundRole.Bound.Value).EntityName),
                ("boundUsername", (boundUsername)));
        }
    }

    /// <summary>
    /// Converts someone to blood bound
    /// </summary>
    [SubscribeLocalEvent]
    private void OnBloodBoundConvert(Entity<InitialBloodBoundComponent> entity,
        ref BloodBoundConvertActionEvent args)
    {
        // Check if convertible
        if (!TryComp<BloodBoundComponent>(entity, out var originalComponent))
            return;

        if (!CanConvert(entity.AsNullable(), args.Target, out var failureMessage))
        {
            _popupSystem.PopupEntity(
                Loc.GetString(failureMessage,
                    ("converter", Identity.Entity(entity, _entityManager)),
                    ("converted", Identity.Entity(args.Target, _entityManager))),
                args.Target,
                entity,
                PopupType.MediumCaution);
            return;
        }

        if (!_mindSystem.TryGetMind(entity, out var mindId, out _))
            return;

        if (!_mindSystem.TryGetMind(args.Target, out var targetMindId, out var targetMind))
            return;

        // Actual conversion logic
        var convertedComp = CopyComp(entity, args.Target, originalComponent);

        _npcFactionSystem.AddFaction(args.Target, entity.Comp.BloodBoundFaction);

        _adminLogManager.Add(LogType.Mind,
            LogImpact.Medium,
            $"{ToPrettyString(entity)} converted {ToPrettyString(args.Target)} into their Blood Bound");

        originalComponent.Bound = args.Target;
        if (_roleSystem.MindHasRole<BloodBoundRoleComponent>(mindId, out var role))
            role.Value.Comp2.Bound = args.Target;

        if (!_roleSystem.MindHasRole(targetMindId, out Entity<MindRoleComponent, BloodBoundRoleComponent>? targetRole))
        {
            _roleSystem.MindAddRole(targetMindId, entity.Comp.BloodBoundMindRole, targetMind);
            _roleSystem.MindHasRole(targetMindId, out targetRole);
        }

        DebugTools.AssertNotNull(targetRole, "Blood bound role was null after assigning it.");

        convertedComp.Bound = entity;
        targetRole!.Value.Comp2.Bound = entity;

        if (!_objectivesSystem.TryCreateObjective((targetMindId, targetMind),
                entity.Comp.ConvertedBoundObjective,
                out var newObjective))
            return;

        var targetObjective = EnsureComp<TargetObjectiveComponent>(newObjective.Value);

        _targetObjectiveSystem.SetTarget(newObjective.Value, mindId, targetObjective);

        _mindSystem.AddObjective(targetMindId, targetMind, newObjective.Value);

        // Visuals
        _antagSystem.SendBriefing(args.Target,
            Loc.GetString(entity.Comp.BriefingText),
            entity.Comp.BriefingColor,
            entity.Comp.BriefingSound);

        _popupSystem.PopupEntity(
            Loc.GetString(
                entity.Comp.ConvertPopupText,
                ("converter", Identity.Entity(entity, _entityManager)),
                ("converted", Identity.Entity(args.Target, _entityManager))),
            args.Target,
            PopupType.LargeCaution);

        if (entity.Comp.ConvertStunTime != null)
            _stunSystem.TryAddParalyzeDuration(args.Target, entity.Comp.ConvertStunTime.Value);

        // Cleanup the data
        RemCompDeferred<InitialBloodBoundComponent>(entity);

        Dirty(entity, originalComponent);
        Dirty(args.Target, convertedComp);
    }

    /// Checks whether a blood bound is capable of converting anyone at all.
    public bool CanConvert(
        Entity<InitialBloodBoundComponent?> entity,
        [NotNullWhen(false)] out string? errorMessage)
    {
        errorMessage = null;

        if (!Resolve(entity.Owner, ref entity.Comp) || !_mindSystem.TryGetMind(entity.Owner, out _, out _))
        {
            errorMessage = FailedNoMind;
            return false;
        }

        if (!_bloodBoundQuery.TryComp(entity.Owner, out var converterBBComp) || converterBBComp.Bound != null)
        {
            Log.Error($"{ToPrettyString(entity.Owner)} tried to convert but was missing a {nameof(BloodBoundComponent)} or already had a bound.");
            errorMessage = FailedHasBound;
            return false;
        }

        return true;
    }

    /// Checks whether a blood bound can convert a specific target.
    public bool CanConvert(
        Entity<InitialBloodBoundComponent?> entity,
        EntityUid target,
        [NotNullWhen(false)] out string? errorMessage)
    {
        if (!CanConvert(entity, out errorMessage) || !CanBeConverted(target, out errorMessage))
            return false;

        if (_mindSystem.TryGetMind(entity.Owner, out _, out var converterMind)
            && _mindSystem.TryGetMind(target, out var targetMindId, out _)
            && GetObjectiveTargets(converterMind).Contains(targetMindId))
        {
            errorMessage = FailedTarget;
            return false;
        }

        return true;
    }

    /// Checks whether a target can be converted to a blood bound.
    private bool CanBeConverted(
        EntityUid target,
        [NotNullWhen(false)] out string? errorMessage)
    {
        errorMessage = null;

        if (_bloodBoundQuery.HasComp(target))
        {
            errorMessage = FailedAlreadyBound;
            return false;
        }

        if (_zombieQuery.HasComp(target))
        {
            errorMessage = FailedZombie;
            return false;
        }

        if (!_mobStateSystem.IsAlive(target))
        {
            errorMessage = FailedDead;
            return false;
        }

        if (!_mindSystem.TryGetMind(target, out _, out var targetMind) || targetMind.UserId is not { } userId)
        {
            errorMessage = FailedNoMind;
            return false;
        }

        _mindShield.GetMindshieldStatus(target, out var targetIsMindshielded, out _);
        if (targetIsMindshielded)
        {
            errorMessage = FailedShielded;
            return false;
        }

        if (ImmuneRoleTypes.Contains(targetMind.RoleType) || !HasAntagPreference(userId))
        {
            errorMessage = FailedPreference;
            return false;
        }

        return true;
    }

    private bool HasAntagPreference(NetUserId userId)
    {
        var profile = _moffProfileSpawned.GetSpawnedProfile(userId).Profile;
        if (profile == null && _preferencesManager.TryGetCachedPreferences(userId, out var preferences))
            profile = preferences.SelectedCharacter;

        return profile != null && profile.AntagPreferences.Contains(RequiredAntagPreference);
    }

    private IEnumerable<EntityUid> GetObjectiveTargets(MindComponent mind) => _targetObjectiveQuery
        .ResolveAll(mind.Objectives, logMissing: false)
        .Select(it => it.Comp.Target)
        .OfType<EntityUid>();
}
