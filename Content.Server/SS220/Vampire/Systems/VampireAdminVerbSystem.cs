// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Content.Server.Administration.Managers;
using Content.Server.Antag;
using Content.Server.Antag.Components;
using Content.Server.GameTicking;
using Content.Server.SS220.Vampire.Components;
using Content.Shared.Administration;
using Content.Shared.Database;
using Content.Shared.Mind;
using Content.Shared.Mobs.Systems;
using Content.Shared.Popups;
using Content.Shared.Roles;
using Content.Shared.SS220.Vampire.Components;
using Content.Shared.Players;
using Content.Shared.Verbs;
using Robust.Shared.Player;
using Robust.Shared.Enums;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;

namespace Content.Server.SS220.Vampire.Systems;

/// <summary>
/// Admin-only context menu actions. Each grant uses an isolated rule without selecting random players.
/// </summary>
public sealed partial class VampireAdminVerbSystem : EntitySystem
{
    [Dependency] private IAdminManager _admins = default!;
    [Dependency] private AntagSelectionSystem _antags = default!;
    [Dependency] private GameTicker _ticker = default!;
    [Dependency] private VampireSystem _vampires = default!;
    [Dependency] private MobStateSystem _mobs = default!;
    [Dependency] private SharedMindSystem _minds = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedRoleSystem _roles = default!;

    private static readonly EntProtoId AdminRule = "VampireAdminRule";
    private static readonly SpriteSpecifier VampireIcon =
        new SpriteSpecifier.Rsi(new ResPath("/Textures/SS220/Interface/Misc/vampire_role.rsi"), "vampir");

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<GetVerbsEvent<Verb>>(OnVerbs);
    }

    private bool CanAdmin(EntityUid user)
    {
        return TryComp<ActorComponent>(user, out var actor) &&
            _admins.HasAdminFlag(actor.PlayerSession, AdminFlags.Fun);
    }

    private bool TryGetGrantMind(EntityUid target, out EntityUid mind)
    {
        mind = default;

        if (!_mobs.IsAlive(target) || HasComp<VampireComponent>(target))
            return false;

        if (!_vampires.IsEligibleAdminBody(target))
            return false;

        if (!TryComp<ActorComponent>(target, out var actor))
            return false;

        var session = actor.PlayerSession;
        if (session.Status != SessionStatus.InGame || session.AttachedEntity != target)
            return false;

        // The native force-grant path must retain the player's original mind, rather than creating a new one.
        if (!_minds.TryGetMind(target, out mind, out var mindComp))
            return false;

        if (session.GetMind() != mind || mindComp.OwnedEntity != target)
            return false;

        return !_roles.MindHasRole<VampireRoleComponent>(mind);
    }

    private void OnVerbs(GetVerbsEvent<Verb> args)
    {
        if (!CanAdmin(args.User))
            return;

        var user = args.User;
        var target = args.Target;

        if (TryGetGrantMind(target, out var boundMind))
        {
            args.Verbs.Add(new Verb
            {
                Text = Loc.GetString("vampire-admin-grant"),
                Category = VerbCategory.Antag,
                Icon = VampireIcon,
                Impact = LogImpact.High,
                Message = Loc.GetString("vampire-admin-grant-desc"),
                Act = () => Grant(user, target, boundMind),
            });
        }

        if (!TryComp<VampireComponent>(target, out var vampire))
            return;

        args.Verbs.Add(new Verb
        {
            Text = Loc.GetString("vampire-admin-remove"),
            Category = VerbCategory.Antag,
            Icon = VampireIcon,
            Impact = LogImpact.High,
            Message = Loc.GetString("vampire-admin-remove-desc"),
            Act = () => Revoke(user, target, vampire),
        });
    }

    private void Revoke(EntityUid user, EntityUid target, VampireComponent previousCurse)
    {
        // A stale menu must not retain an administrator's former permissions or remove a later conversion.
        if (!CanAdmin(user) || TerminatingOrDeleted(target))
            return;

        if (ReferenceEquals(CompOrNull<VampireComponent>(target), previousCurse))
        {
            _vampires.RemoveCurse(target);
        }
    }

    private void Grant(EntityUid user, EntityUid target, EntityUid expectedMind)
    {
        if (!CanAdmin(user))
            return;

        if (!TryGetGrantMind(target, out var mind) || mind != expectedMind)
            return;

        var session = Comp<ActorComponent>(target).PlayerSession;
        var rule = _ticker.AddGameRule(AdminRule.Id);
        Entity<AntagSelectionComponent> selection = (rule, Comp<AntagSelectionComponent>(rule));

        // Like other Fun admin antagonist verbs, explicitly force selection; ordinary job,
        // mindshield and antag preference restrictions are for automatic selection only.
        // Keep a separate zero-quota rule for each grant so removal is isolated.
        if (selection.Comp.Definitions.Count != 1)
        {
            QueueDel(rule);
            _popup.PopupEntity(Loc.GetString("vampire-admin-ineligible"), user, user);
            return;
        }

        _antags.MakeAntag(selection, session, selection.Comp.Definitions[0]);

        var hasCurse = TryComp<VampireComponent>(target, out var vampire) &&
            vampire.BoundMind == expectedMind && vampire.Rule == rule;
        if (!hasCurse || !_roles.MindHasRole<VampireRoleComponent>(expectedMind))
        {
            if (vampire != null && (vampire.Rule == rule || vampire.Rule == null))
            {
                _vampires.RemoveCurse(target);
            }

            QueueDel(rule);
            _popup.PopupEntity(Loc.GetString("vampire-admin-ineligible"), user, user);
            return;
        }

        _ticker.StartGameRule(rule);
    }
}
