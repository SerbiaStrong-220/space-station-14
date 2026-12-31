// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Content.Server.SS220.Discord;
using Content.Shared.Ghost;
using Content.Shared.Players;
using Content.Shared.SS220.CCVars;
using Content.Shared.SS220.Ghost;
using Robust.Shared.Configuration;
using Robust.Shared.Enums;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Server.SS220.Ghost;

public sealed partial class GhostThemeSystem : EntitySystem
{
    [Dependency] private INetConfigurationManager _config = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;
    [Dependency] private DiscordPlayerManager _discord = default!;
    [Dependency] private ISharedPlayerManager _players = default!;
    [Dependency] private IGameTiming _timing = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeNetworkEvent<SelectGhostThemeEvent>(OnSelect);
        SubscribeLocalEvent<GhostThemeComponent, OpenGhostThemeActionEvent>(OnOpenAction);
        SubscribeLocalEvent<GhostThemeComponent, PlayerAttachedEvent>(OnAttached);
        SubscribeLocalEvent<GhostThemeComponent, PlayerDetachedEvent>(OnDetached);
        _discord.SponsorInfoUpdated += Restore;
        _players.PlayerStatusChanged += OnPlayerStatusChanged;
        _prototypes.PrototypesReloaded += OnPrototypesReloaded;
    }

    public override void Shutdown()
    {
        _discord.SponsorInfoUpdated -= Restore;
        _players.PlayerStatusChanged -= OnPlayerStatusChanged;
        _prototypes.PrototypesReloaded -= OnPrototypesReloaded;
        base.Shutdown();
    }

    private void OnPrototypesReloaded(PrototypesReloadedEventArgs args)
    {
        if (!args.WasModified<GhostThemePrototype>())
            return;

        foreach (var session in _players.Sessions)
            Restore(session);
    }

    private void OnAttached(Entity<GhostThemeComponent> ent, ref PlayerAttachedEvent args)
    {
        SetTheme(ent, GetPreference(args.Player));
    }

    private void OnDetached(Entity<GhostThemeComponent> ent, ref PlayerDetachedEvent args)
    {
        SetTheme(ent, GhostThemePrototype.Default);
    }

    private void OnPlayerStatusChanged(object? sender, SessionStatusEventArgs args)
    {
        if (args.NewStatus == SessionStatus.Disconnected && args.Session.ContentData() is { } data)
        {
            data.SelectedGhostTheme = null;
            data.NextGhostThemeSelection = TimeSpan.Zero;
        }
    }

    private void Restore(ICommonSession session)
    {
        if (session.AttachedEntity is { } uid && TryComp<GhostThemeComponent>(uid, out var theme))
            SetTheme((uid, theme), GetPreference(session));
    }

    private ProtoId<GhostThemePrototype> GetPreference(ICommonSession session)
    {
        var id = session.ContentData()?.SelectedGhostTheme ??
            new ProtoId<GhostThemePrototype>(_config.GetClientCVar(session.Channel, CCVars220.GhostTheme));
        return CanUse(session, id) ? id : GhostThemePrototype.Default;
    }

    private bool CanUse(ICommonSession session, ProtoId<GhostThemePrototype> id)
    {
        return id.Id != null && _prototypes.TryIndex(id, out var theme) &&
               theme.CanUse(session.ContentData()?.SponsorInfo?.Tiers ?? []);
    }

    private void OnSelect(SelectGhostThemeEvent request, EntitySessionEventArgs args)
    {
        var session = args.SenderSession;
        if (session.ContentData() is not { } data || _timing.CurTime < data.NextGhostThemeSelection)
            return;

        // Rate-limit all requests (including invalid ones) before sending any reply.
        // Over-limit requests are dropped; the client has a bounded selection timeout.
        data.NextGhostThemeSelection = _timing.CurTime + SelectGhostThemeEvent.SelectionInterval;
        if (session.AttachedEntity is not { } uid || !HasComp<GhostComponent>(uid) ||
            !TryComp<GhostThemeComponent>(uid, out var theme) || !CanUse(session, request.Theme))
        {
            RaiseNetworkEvent(new GhostThemeResultEvent(request.RequestId, null), session);
            return;
        }

        data.SelectedGhostTheme = request.Theme;
        SetTheme((uid, theme), request.Theme);
        RaiseNetworkEvent(new GhostThemeResultEvent(request.RequestId, request.Theme), session);
    }

    private void OnOpenAction(Entity<GhostThemeComponent> ent, ref OpenGhostThemeActionEvent args)
    {
        if (args.Handled || args.Performer != ent.Owner || !HasComp<GhostComponent>(ent) ||
            !TryComp<ActorComponent>(ent, out var actor))
            return;

        args.Handled = true;
        RaiseNetworkEvent(new OpenGhostThemeWindowEvent(), actor.PlayerSession);
    }

    private void SetTheme(Entity<GhostThemeComponent> ent, ProtoId<GhostThemePrototype> id)
    {
        if (ent.Comp.Theme == id)
            return;

        ent.Comp.Theme = id;
        Dirty(ent);
    }
}
