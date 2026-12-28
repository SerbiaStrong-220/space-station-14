// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Content.Server.Antag;
using Content.Server.GameTicking;
using Content.Server.Objectives;
using Content.Server.SS220.Vampire.Components;
using Content.Shared.Body.Components;
using Content.Shared.Ghost;
using Content.Shared.Humanoid;
using Content.Shared.Humanoid.Prototypes;
using Content.Shared.Mind;
using Content.Shared.Mind.Components;
using Content.Shared.Roles;
using Content.Shared.SS220.Ipc;
using Content.Shared.SS220.Vampire.Components;
using Robust.Shared.Prototypes;

namespace Content.Server.SS220.Vampire.Systems;

public sealed partial class VampireSystem
{
    [Dependency] private GameTicker _ticker = default!;

    private static readonly ProtoId<SpeciesPrototype> Diona = "Diona";
    private static readonly ProtoId<SpeciesPrototype> Moth = "Moth";
    private static readonly ProtoId<SpeciesPrototype> SlimePerson = "SlimePerson";
    private static readonly ProtoId<SpeciesPrototype> Arachnid = "Arachnid";
    private static readonly ProtoId<SpeciesPrototype> Vox = "Vox";

    private void InitializeLifecycle()
    {
        SubscribeLocalEvent<VampireRuleComponent, AfterAntagEntitySelectedEvent>(OnSelected);
        SubscribeLocalEvent<VampireRuleComponent, ObjectivesTextGetInfoEvent>(OnReport);
        SubscribeLocalEvent<VampireComponent, MindAddedMessage>(OnMindAdded);
        SubscribeLocalEvent<VampireComponent, MindRemovedMessage>(OnMindRemoved);
        SubscribeLocalEvent<VampireMindLifecycleComponent, MindGotAddedEvent>(OnMindGotAdded);
        SubscribeLocalEvent<RoleRemovedEvent>(OnRoleRemoved);
    }

    /// <summary>
    /// Checks only physical compatibility for explicit admin assignment. Automatic rule eligibility stays separate.
    /// </summary>
    public bool IsEligibleAdminBody(EntityUid body)
    {
        if (TerminatingOrDeleted(body) || !TryComp<HumanoidProfileComponent>(body, out var profile))
            return false;

        if (profile.Species == Diona || profile.Species == Moth || profile.Species == SlimePerson)
            return false;

        if (!HasComp<BloodstreamComponent>(body) || HasComp<IpcComponent>(body))
            return false;

        if (HasComp<GhostComponent>(body))
            return false;

        return true;
    }

    /// <summary>
    /// Reverts one curse without removing unrelated roles, gear or objectives.
    /// </summary>
    public void RemoveCurse(EntityUid body)
    {
        if (!TryComp<VampireComponent>(body, out var vampire))
            return;

        vampire.Revoked = true;
        RemComp<VampireComponent>(body);
    }

    private void OnSelected(Entity<VampireRuleComponent> ent, ref AfterAntagEntitySelectedEvent args)
    {
        if (!TryComp<VampireComponent>(args.EntityUid, out var vampire) ||
            !_minds.TryGetMind(args.EntityUid, out var mindId, out var mind))
            return;

        vampire.BoundMind = mindId;
        vampire.Rule = ent.Owner;
        EnsureComp<VampireMindLifecycleComponent>(mindId).Body = args.EntityUid;

        RecordParticipant(ent.Owner, mindId, Name(args.EntityUid));
        EnsureEscapeObjective(mindId, mind);
    }

    private void RecordParticipant(EntityUid? ruleUid, EntityUid mind, string name)
    {
        if (!TryComp<VampireRuleComponent>(ruleUid, out var active))
            return;

        // A revived character can enter a second rule. The round-end report must not count that mind twice.
        var rules = AllEntityQuery<VampireRuleComponent>();

        while (rules.MoveNext(out _, out var rule))
        {
            rule.Vampires.Remove(mind);
        }

        active.Vampires[mind] = name;
    }

    private void EnsureEscapeObjective(EntityUid mindId, MindComponent mind)
    {
        if (!_minds.TryFindObjective(mindId, EscapeObjective.Id, out _))
        {
            _minds.TryAddObjective(mindId, mind, EscapeObjective);
        }
    }

    private void RemoveEscapeObjective(EntityUid mindId, MindComponent mind)
    {
        if (_minds.TryFindObjective(mindId, EscapeObjective.Id, out var objective))
        {
            _minds.TryRemoveObjective(mindId, mind, objective.Value);
        }
    }

    private void OnReport(Entity<VampireRuleComponent> ent, ref ObjectivesTextGetInfoEvent args)
    {
        args.AgentName = Loc.GetString("vampire-report-role");
        args.Minds = [];

        foreach (var (mind, name) in ent.Comp.Vampires)
        {
            args.Minds.Add((mind, Loc.GetString("vampire-report-vampire", ("name", name))));
        }
    }

    private void OnMindAdded(Entity<VampireComponent> ent, ref MindAddedMessage args)
    {
        // A temporary visit/SSD does not remove a mind. A different occupant does not inherit someone else's curse.
        if (ent.Comp.BoundMind is { } owner &&
            (owner != args.Mind.Owner || !_roles.MindHasRole<VampireRoleComponent>(owner)))
        {
            RemoveCurse(ent.Owner);
        }
    }

    private void OnMindRemoved(Entity<VampireComponent> ent, ref MindRemovedMessage args)
    {
        if (ent.Comp.BoundMind != args.Mind.Owner || TerminatingOrDeleted(ent.Owner))
            return;

        // Keep the dead player's final role and objective for the round end.
        if (_mobs.IsDead(ent.Owner) && (args.TransferEntity == null || HasComp<GhostComponent>(args.TransferEntity)))
            return;

        RemoveCurse(ent.Owner);
    }

    private void OnMindGotAdded(Entity<VampireMindLifecycleComponent> ent, ref MindGotAddedEvent args)
    {
        var body = args.Container.Owner;

        if (HasComp<GhostComponent>(body))
            return;

        if (!_roles.MindHasRole<VampireRoleComponent>(ent.Owner))
            return;

        if (TryComp<VampireComponent>(body, out var vampire) && vampire.BoundMind == ent.Owner)
            return;

        // A permanent body swap or cloning must not duplicate the original curse.
        _roles.MindRemoveRole<VampireRoleComponent>((args.Mind.Owner, args.Mind.Comp));
        RemoveEscapeObjective(ent.Owner, args.Mind.Comp);
    }

    private void OnRoleRemoved(RoleRemovedEvent args)
    {
        if (!TryComp<VampireMindLifecycleComponent>(args.MindId, out var lifecycle) ||
            _roles.MindHasRole<VampireRoleComponent>(args.MindId))
            return;

        // Use the original cursed body even when its owner is currently a non-returnable ghost.
        if (lifecycle.Body is { } vampireBody &&
            TryComp<VampireComponent>(vampireBody, out var vampire) &&
            !vampire.Revoked)
        {
            RemoveCurse(vampireBody);
        }

        RemoveEscapeObjective(args.MindId, args.Mind);
        RemCompDeferred<VampireMindLifecycleComponent>(args.MindId);
    }

    private void ForgetBody(Entity<VampireComponent> ent)
    {
        if (ent.Comp.BoundMind is { } mind &&
            TryComp<VampireMindLifecycleComponent>(mind, out var lifecycle) &&
            lifecycle.Body == ent.Owner)
        {
            lifecycle.Body = null;
        }
    }

    private void UnregisterVampire(Entity<VampireComponent> ent)
    {
        var boundMind = ent.Comp.BoundMind;

        if (boundMind == null && _minds.TryGetMind(ent.Owner, out var current, out _))
        {
            boundMind = current;
        }

        if (boundMind is not { } mindId || !TryComp<MindComponent>(mindId, out var mind))
            return;

        // Removing the component via VV also reverts its own objective and explicit mind-role.
        if (_roles.MindHasRole<VampireRoleComponent>(mindId))
        {
            _roles.MindRemoveRole<VampireRoleComponent>((mindId, mind));
        }

        RemoveEscapeObjective(mindId, mind);

        if (ent.Comp.Rule is { } ruleUid &&
            TryComp<VampireRuleComponent>(ruleUid, out var rule) &&
            rule.Vampires.Remove(mindId) &&
            rule.Vampires.Count == 0)
        {
            // End the explicit one-player rule as well. Native selection otherwise retains its
            // preselected session and can block future manual grants even after the role is removed.
            _ticker.EndGameRule(ruleUid);
        }
    }
}
