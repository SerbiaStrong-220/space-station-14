using System.Linq;
using Content.Server.Administration;
using Content.Server.Administration.Managers;
using Content.Server.Chat.Managers;
using Content.Server.Ghost.Roles.Components;
using Content.Shared.SS220.GhostRoles;
using Content.Server.Station.Systems;
using Content.Shared.Administration;
using Content.Shared.Chat;
using Content.Shared.Emag.Systems;
using Content.Shared.GameTicking;
using Content.Shared.Mind;
using Content.Shared.Mind.Components;
using Content.Shared.Overlays;
using Content.Shared.Radio.Components;
using Content.Shared.Roles;
using Content.Shared.Roles.Components;
using Content.Shared.SS220.MalfAI; // SS220 MalfAI
using Content.Shared.Silicons.Laws;
using Content.Shared.Silicons.Laws.Components;
using Robust.Server.GameObjects;
using Robust.Server.Player;
using Robust.Shared.Audio;
using Robust.Shared.Containers;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Toolshed;

namespace Content.Server.Silicons.Laws;

/// <inheritdoc/>
public sealed partial class SiliconLawSystem : SharedSiliconLawSystem // SS220 random lawset
{
    [Dependency] private readonly IChatManager _chatManager = default!;
    [Dependency] private readonly SharedMindSystem _mind = default!;
    [Dependency] private readonly IPrototypeManager _prototype = default!;
    [Dependency] private readonly SharedRoleSystem _roles = default!;
    [Dependency] private readonly IBanManager _banManager = default!; // SS220 Antag ban fix
    [Dependency] private readonly StationSystem _station = default!;
    [Dependency] private readonly UserInterfaceSystem _userInterface = default!;
    [Dependency] private readonly EmagSystem _emag = default!;
    [Dependency] private readonly IPlayerManager _playerManager = default!; // SS220 Antag ban fix

    // private static readonly ProtoId<SiliconLawsetPrototype> DefaultCrewLawset = "Crewsimov"; SS220 random lawset
    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<SiliconLawBoundComponent, MapInitEvent>(OnMapInit);
        SubscribeLocalEvent<SiliconLawBoundComponent, MindAddedMessage>(OnMindAdded);
        SubscribeLocalEvent<SiliconLawBoundComponent, ToggleLawsScreenEvent>(OnToggleLawsScreen);
        SubscribeLocalEvent<SiliconLawBoundComponent, BoundUIOpenedEvent>(OnBoundUIOpened);
        SubscribeLocalEvent<SiliconLawBoundComponent, PlayerSpawnCompleteEvent>(OnPlayerSpawnComplete);

        SubscribeLocalEvent<SiliconLawProviderComponent, GetSiliconLawsEvent>(OnDirectedGetLaws);
        SubscribeLocalEvent<SiliconLawProviderComponent, IonStormLawsEvent>(OnIonStormLaws);
        SubscribeLocalEvent<SiliconLawProviderComponent, MindAddedMessage>(OnLawProviderMindAdded);
        SubscribeLocalEvent<SiliconLawProviderComponent, MindRemovedMessage>(OnLawProviderMindRemoved);
        SubscribeLocalEvent<SiliconLawProviderComponent, SiliconEmaggedEvent>(OnEmagLawsAdded);
        // SS220 random lawset begin
        SubscribeLocalEvent<SiliconLawProviderComponent, MapInitEvent>(OnLawProviderMapInit);
        SubscribeLocalEvent<RoundRestartCleanupEvent>(OnRoundRestart);
        SubscribeLocalEvent<PrototypesReloadedEventArgs>(OnPrototypesReloaded);
        CacheRandomLawsetWeights();
        // SS220 random lawset end
    }

    private void OnMapInit(EntityUid uid, SiliconLawBoundComponent component, MapInitEvent args)
    {
        //ss220 random lawset begin
        // The bound component may receive MapInit before its provider.
        if (TryComp<SiliconLawProviderComponent>(uid, out var provider))
            InitializeRandomLawset((uid, provider));
        //ss220 random lawset end
        GetLaws(uid, component);
    }

    private void OnMindAdded(EntityUid uid, SiliconLawBoundComponent component, MindAddedMessage args)
    {
        if (!TryComp<ActorComponent>(uid, out var actor))
            return;

        var msg = Loc.GetString("laws-notify");
        var wrappedMessage = Loc.GetString("chat-manager-server-wrap-message", ("message", msg));
        _chatManager.ChatMessageToOne(ChatChannel.Server, msg, wrappedMessage, default, false, actor.PlayerSession.Channel, colorOverride: Color.FromHex("#5ed7aa"));

        if (!TryComp<SiliconLawProviderComponent>(uid, out var lawcomp))
            return;

        if (!lawcomp.Subverted)
            return;

        var modifedLawMsg = Loc.GetString("laws-notify-subverted");
        var modifiedLawWrappedMessage = Loc.GetString("chat-manager-server-wrap-message", ("message", modifedLawMsg));
        _chatManager.ChatMessageToOne(ChatChannel.Server, modifedLawMsg, modifiedLawWrappedMessage, default, false, actor.PlayerSession.Channel, colorOverride: Color.Red);
    }

    private void OnLawProviderMindAdded(Entity<SiliconLawProviderComponent> ent, ref MindAddedMessage args)
    {
        if (!ent.Comp.Subverted)
            return;
        EnsureSubvertedSiliconRole(args.Mind);
    }

    private void OnLawProviderMindRemoved(Entity<SiliconLawProviderComponent> ent, ref MindRemovedMessage args)
    {
        if (!ent.Comp.Subverted)
            return;
        RemoveSubvertedSiliconRole(args.Mind);

    }
    // SS220 random lawset begin
    //private void OnBoundUIOpened(EntityUid uid, SiliconLawBoundComponent component, BoundUIOpenedEvent args)
    //{
    //    TryComp(uid, out IntrinsicRadioTransmitterComponent? intrinsicRadio);
    //    var radioChannels = intrinsicRadio?.Channels;
    //
    //    var state = new SiliconLawBuiState(GetLaws(uid).Laws, radioChannels);
    //    _userInterface.SetUiState(args.Entity, SiliconLawsUiKey.Key, state);
    //}
    // SS220 random lawset end

    private void OnToggleLawsScreen(EntityUid uid, SiliconLawBoundComponent component, ToggleLawsScreenEvent args)
    {
        if (args.Handled || !TryComp<ActorComponent>(uid, out var actor))
            return;
        args.Handled = true;

        _userInterface.TryToggleUi(uid, SiliconLawsUiKey.Key, actor.PlayerSession);
    }

    private void OnPlayerSpawnComplete(EntityUid uid, SiliconLawBoundComponent component, PlayerSpawnCompleteEvent args)
    {
        component.LastLawProvider = args.Station;
    }

    private void OnDirectedGetLaws(EntityUid uid, SiliconLawProviderComponent component, ref GetSiliconLawsEvent args)
    {
        if (args.Handled)
            return;

        if (component.Lawset == null)
            component.Lawset = GetLawset(component.Laws);

        args.Laws = component.Lawset;

        args.Handled = true;
    }

    private void OnIonStormLaws(EntityUid uid, SiliconLawProviderComponent component, ref IonStormLawsEvent args)
    {
        // SS220 MalfAI begin
        if (IsMalfProtected(uid))
            return;
        // SS220 MalfAI end

        // Emagged borgs are immune to ion storm
        if (!_emag.CheckFlag(uid, EmagType.Interaction))
        {
            component.Lawset = args.Lawset;

            // gotta tell player to check their laws
            NotifyLawsChanged(uid, component.LawUploadSound);

            // Show the silicon has been subverted.
            component.Subverted = true;

            // new laws may allow antagonist behaviour so make it clear for admins
            if(_mind.TryGetMind(uid, out var mindId, out _))
                EnsureSubvertedSiliconRole(mindId);

        }
    }

    private void OnEmagLawsAdded(EntityUid uid, SiliconLawProviderComponent component, ref SiliconEmaggedEvent args)
    {
        // SS220 MalfAI begin
        if (IsMalfProtected(uid))
        {
            args.Cancelled = true;
            return;
        }
        // SS220 MalfAI end

        if (component.Lawset == null)
            component.Lawset = GetLawset(component.Laws);

        // Show the silicon has been subverted.
        component.Subverted = true;

        // Add the first emag law before the others
        component.Lawset?.Laws.Insert(0, new SiliconLaw
        {
            LawString = Loc.GetString("law-emag-custom", ("name", Name(args.user)), ("title", Loc.GetString(component.Lawset.ObeysTo))),
            Order = 0
        });

        //Add the secrecy law after the others
        component.Lawset?.Laws.Add(new SiliconLaw
        {
            LawString = Loc.GetString("law-emag-secrecy", ("faction", Loc.GetString(component.Lawset.ObeysTo))),
            Order = component.Lawset.Laws.Max(law => law.Order) + 1
        });
    }

    protected override void EnsureSubvertedSiliconRole(EntityUid mindId)
    {
        if (_roles.MindHasRole<SubvertedSiliconRoleComponent>(mindId))
            return;

        // SS220 antag ban
        if (TryComp<MindComponent>(mindId, out var mind)
            && mind.CurrentEntity is { } entity
            && _playerManager.TryGetSessionByEntity(entity, out var session)
            && _banManager.GetJobBans(session.UserId) is { } roleBans
            && roleBans.Contains("SubvertedSilicon"))
        {
            // If user has role ban - kick him out of emagged borg.
            _mind.TransferTo(mindId, null);

            var ghostRole = EnsureComp<GhostRoleComponent>(entity);
            EnsureComp<GhostTakeoverAvailableComponent>(entity);
            ghostRole.RoleName = Loc.GetString("roles-antag-subverted-silicon-name");
            ghostRole.RoleDescription = Loc.GetString("roles-antag-subverted-silicon-name");
            ghostRole.RoleRules = Loc.GetString("roles-antag-subverted-silicon-objective");
            ghostRole.Category = GhostRoleCategory.Antagonist; //SS220-ghost-role-categories
        }

        base.EnsureSubvertedSiliconRole(mindId);

        if (!_roles.MindHasRole<SubvertedSiliconRoleComponent>(mindId))
            _roles.MindAddRole(mindId, "MindRoleSubvertedSilicon", silent: true);
    }

    protected override void RemoveSubvertedSiliconRole(EntityUid mindId)
    {
        base.RemoveSubvertedSiliconRole(mindId);

        if (_roles.MindHasRole<SubvertedSiliconRoleComponent>(mindId))
            _roles.MindRemoveRole<SubvertedSiliconRoleComponent>(mindId);
    }

    public SiliconLawset GetLaws(EntityUid uid, SiliconLawBoundComponent? component = null)
    {
        if (!Resolve(uid, ref component))
            return new SiliconLawset();

        var ev = new GetSiliconLawsEvent(uid);

        RaiseLocalEvent(uid, ref ev);
        if (ev.Handled)
        {
            component.LastLawProvider = uid;
            return ev.Laws;
        }

        var xform = Transform(uid);

        if (_station.GetOwningStation(uid, xform) is { } station)
        {
            RaiseLocalEvent(station, ref ev);
            if (ev.Handled)
            {
                component.LastLawProvider = station;
                return ev.Laws;
            }
        }

        if (xform.GridUid is { } grid)
        {
            RaiseLocalEvent(grid, ref ev);
            if (ev.Handled)
            {
                component.LastLawProvider = grid;
                return ev.Laws;
            }
        }

        if (component.LastLawProvider == null ||
            Deleted(component.LastLawProvider) ||
            Terminating(component.LastLawProvider.Value))
        {
            component.LastLawProvider = null;
        }
        else
        {
            RaiseLocalEvent(component.LastLawProvider.Value, ref ev);
            if (ev.Handled)
            {
                return ev.Laws;
            }
        }

        RaiseLocalEvent(ref ev);
        return ev.Laws;
    }

    // SS220 random lawset begin
    /*     public override void NotifyLawsChanged(EntityUid uid, SoundSpecifier? cue = null)
        {
            base.NotifyLawsChanged(uid, cue);

            if (!TryComp<ActorComponent>(uid, out var actor))
                return;

            var msg = Loc.GetString("laws-update-notify");
            var wrappedMessage = Loc.GetString("chat-manager-server-wrap-message", ("message", msg));
            _chatManager.ChatMessageToOne(ChatChannel.Server, msg, wrappedMessage, default, false, actor.PlayerSession.Channel, colorOverride: Color.Red);

            if (cue != null && _mind.TryGetMind(uid, out var mindId, out _))
                _roles.MindPlaySound(mindId, cue);
        } */
    // SS220 random lawset end

    /// <summary>
    /// Extract all the laws from a lawset's prototype ids.
    /// </summary>
    public SiliconLawset GetLawset(ProtoId<SiliconLawsetPrototype> lawset)
    {
        var proto = _prototype.Index(lawset);
        var laws = new SiliconLawset()
        {
            Laws = new List<SiliconLaw>(proto.Laws.Count)
        };
        foreach (var law in proto.Laws)
        {
            laws.Laws.Add(_prototype.Index<SiliconLawPrototype>(law).ShallowClone());
        }
        laws.ObeysTo = proto.ObeysTo;

        return laws;
    }

    /// <summary>
    /// Set the laws of a silicon entity while notifying the player.
    /// </summary>
    public void SetLaws(List<SiliconLaw> newLaws, EntityUid target, SoundSpecifier? cue = null, bool force = false) // SS220 MalfAI force parameter
    {
        if (!TryComp<SiliconLawProviderComponent>(target, out var component))
            return;

        // SS220 MalfAI begin
        if (!force && IsMalfProtected(target))
        {
            NotifyLawsChanged(target, cue);
            return;
        }
        // SS220 MalfAI end

        component.Lawset = new SiliconLawset
        {
            Laws = newLaws,
            ObeysTo = component.Lawset?.ObeysTo ?? string.Empty,
        }.Clone();
        NotifyLawsChanged(target, cue);
    }

    // SS220 MalfAI begin
    public bool IsMalfProtected(EntityUid target)
    {
        return TryComp<SiliconLawProviderComponent>(target, out var provider)
            && provider.Lawset?.Laws.Exists(IsMalfZeroLaw) == true;
    }

    private static bool IsMalfZeroLaw(SiliconLaw law)
        => law.LawIdentifierOverride == MalfAiConstants.ZeroLawMarker;

    public void InstallMalfLaw(EntityUid target)
    {
        if (!TryComp<SiliconLawProviderComponent>(target, out var provider))
            return;

        var lawset = provider.Lawset?.Clone() ?? GetLawset(provider.Laws);
        lawset.Laws.RemoveAll(IsMalfZeroLaw);
        lawset.Laws.Insert(0, new SiliconLaw
        {
            LawString = Loc.GetString("law-malfai-zero"),
            Order = 0,
            LawIdentifierOverride = MalfAiConstants.ZeroLawMarker,
        });
        provider.Lawset = lawset;
        SetLaws(lawset.Laws, target, provider.LawUploadSound, force: true);
    }

    public void RemoveMalfLaw(EntityUid target)
    {
        if (!TryComp<SiliconLawProviderComponent>(target, out var provider) || provider.Lawset == null)
            return;

        var lawset = provider.Lawset.Clone();
        if (lawset.Laws.RemoveAll(IsMalfZeroLaw) == 0)
            return;

        SetLaws(lawset.Laws, target, provider.LawUploadSound, force: true);
    }
    // SS220 MalfAI end

    // SS220 random lawset begin
    /*     protected override void OnUpdaterInsert(Entity<SiliconLawUpdaterComponent> ent, ref EntInsertedIntoContainerMessage args)
        {
            // TODO: Prediction dump this
            if (!TryComp<SiliconLawProviderComponent>(args.Entity, out var provider))
                return;

            var lawset = provider.Lawset ?? GetLawset(provider.Laws);

            var query = EntityManager.CompRegistryQueryEnumerator(ent.Comp.Components);

            while (query.MoveNext(out var update))
            {
                if (TryComp<ShowCrewIconsComponent>(update, out var crewIconComp))
                {
                    crewIconComp.UncertainCrewBorder = DefaultCrewLawset != provider.Laws;
                    Dirty(update, crewIconComp);
                }
                SetLaws(lawset.Laws, update, provider.LawUploadSound);
            }
        } */
    // SS220 random lawset end

}

[ToolshedCommand, AdminCommand(AdminFlags.Admin)]
public sealed class LawsCommand : ToolshedCommand
{
    private SiliconLawSystem? _law;

    [CommandImplementation("list")]
    public IEnumerable<EntityUid> List()
    {
        var query = EntityManager.EntityQueryEnumerator<SiliconLawBoundComponent>();
        while (query.MoveNext(out var uid, out _))
        {
            yield return uid;
        }
    }

    [CommandImplementation("get")]
    public IEnumerable<string> Get([PipedArgument] EntityUid lawbound)
    {
        _law ??= GetSys<SiliconLawSystem>();

        foreach (var law in _law.GetLaws(lawbound).Laws)
        {
            yield return $"law {law.LawIdentifierOverride ?? law.Order.ToString()}: {Loc.GetString(law.LawString)}";
        }
    }
}
