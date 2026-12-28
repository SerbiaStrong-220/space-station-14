// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using System.Globalization;
using System.Linq;
using System.Numerics;
using Content.Server.Administration;
using Content.Server.Administration.Logs;
using Content.Server.Chat.Managers;
using Content.Server.Decals;
using Content.Shared.ActionBlocker;
using Content.Shared.Actions;
using Content.Shared.Actions.Components;
using Content.Shared.Actions.Events;
using Content.Shared.Chat;
using Content.Shared.Database;
using Content.Shared.Decals;
using Content.Shared.FixedPoint;
using Content.Shared.Ghost;
using Content.Shared.IdentityManagement;
using Content.Shared.Revenant.Components;
using Content.Shared.SS220.Revenant;
using Robust.Shared.Enums;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;

namespace Content.Server.Revenant.EntitySystems;

public sealed partial class RevenantSystem
{
    [Dependency] private QuickDialogSystem _socialDialog = default!;
    [Dependency] private IChatManager _socialChat = default!;
    [Dependency] private IAdminLogManager _socialLogs = default!;
    [Dependency] private DecalSystem _socialDecals = default!;
    [Dependency] private IPrototypeManager _socialPrototypes = default!;
    [Dependency] private ActionBlockerSystem _socialBlocker = default!;
    [Dependency] private SharedActionsSystem _socialActions = default!;

    private const float SocialRange = 7f;
    private const int WhisperLength = 100;
    private const int BloodWritingLength = 60;
    private const int BloodWritingColumns = 18;
    private const int BloodGlyphsPerTile = 4;
    // At most four complete 4 x 2 glyph layers may coexist on one tile.
    private const int MaxBloodGlyphsPerTile = BloodGlyphsPerTile * 2 * 4;
    private const int BloodBaseCost = 4;
    private const int BloodMinimumCost = BloodBaseCost + 1;
    private const string BloodGlyphTag = "revenant-blood-glyph";
    private static readonly TimeSpan SocialDialogInterval = TimeSpan.FromSeconds(1);
    private static readonly TimeSpan SocialDialogTimeout = TimeSpan.FromSeconds(30);
    private static readonly Color BloodWritingColor = Color.FromHex("#8F1818");

    // Keep ownership/rate limits across body changes without retaining disconnected sessions.
    private readonly System.Runtime.CompilerServices.ConditionalWeakTable<ICommonSession, SocialDialogState> _socialDialogs = new();

    private sealed class SocialDialogState
    {
        public object? PendingToken;
        public TimeSpan NextOpen;
    }

    private bool TryBeginSocialDialog(EntityUid uid, ICommonSession session, out object token)
    {
        var state = _socialDialogs.GetValue(session, static _ => new SocialDialogState());
        token = default!;
        var now = _horrorTiming.RealTime;
        if (now < state.NextOpen)
            return false;

        state.NextOpen = now + SocialDialogInterval;
        if (state.PendingToken != null)
        {
            _popup.PopupEntity(Loc.GetString("revenant-social-dialog-pending"), uid, uid);
            return false;
        }

        token = new object();
        state.PendingToken = token;
        return true;
    }

    // Consume this exact dialog once; stale callbacks cannot close a newer dialog or apply its effects.
    private bool FinishSocialDialog(ICommonSession session, object token)
    {
        if (!_socialDialogs.TryGetValue(session, out var state) || !ReferenceEquals(state.PendingToken, token))
            return false;

        state.PendingToken = null;
        return true;
    }

    private void InitializeSocialAbilities()
    {
        SubscribeLocalEvent<RevenantComponent, RevenantWhisperActionEvent>(OnRevenantWhisper);
        SubscribeLocalEvent<RevenantComponent, RevenantBloodWritingActionEvent>(OnRevenantBloodWriting);
    }

    private void OnRevenantWhisper(EntityUid uid, RevenantComponent component, RevenantWhisperActionEvent args)
    {
        if (args.Handled || args.Performer != uid || !TryComp<ActorComponent>(uid, out var actor))
            return;

        var session = actor.PlayerSession;
        var target = args.Target;
        var action = args.Action.Owner;
        if (!TryGetWhisperRecipient(uid, target, out var recipient) ||
            !CanContinueSocialAction<RevenantWhisperActionEvent>(uid, action, session, 0, out _))
        {
            _popup.PopupEntity(Loc.GetString("revenant-whisper-unavailable"), uid, uid);
            return;
        }

        var expires = _horrorTiming.RealTime + SocialDialogTimeout;
        if (!TryBeginSocialDialog(uid, session, out var token))
            return;

        // Opening an input dialog is not a performed action: Handled would start the use delay prematurely.
        _socialDialog.OpenDialog<string>(session,
            Loc.GetString("revenant-whisper-title", ("target", Identity.Name(target, EntityManager))),
            Loc.GetString("revenant-whisper-description"),
            Loc.GetString("revenant-whisper-prompt"),
            text =>
            {
                if (!FinishSocialDialog(session, token) || _horrorTiming.RealTime >= expires ||
                    !CanContinueSocialAction<RevenantWhisperActionEvent>(uid, action, session, 0, out _) ||
                    !TryGetWhisperRecipient(uid, target, out var currentRecipient) || currentRecipient != recipient)
                    return;

                text = text.Trim();
                if (!IsValidWhisper(text))
                {
                    _popup.PopupEntity(Loc.GetString("revenant-whisper-invalid"), uid, uid);
                    return;
                }

                var escaped = FormattedMessage.EscapeText(text);
                var received = Loc.GetString("revenant-whisper-received", ("message", escaped));
                var sent = Loc.GetString("revenant-whisper-sent", ("target", FormattedMessage.EscapeText(Identity.Name(target, EntityManager))), ("message", escaped));
                // No public speech, impersonation, or disclosure of the sender's entity to the recipient.
                _socialChat.ChatMessageToOne(ChatChannel.Telepathy, text, received, EntityUid.Invalid, false, recipient.Channel);
                _socialChat.ChatMessageToOne(ChatChannel.Telepathy, text, sent, EntityUid.Invalid, false, session.Channel);
                _socialLogs.Add(LogType.Chat, LogImpact.Low, $"Revenant whisper from {ToPrettyString(uid):user} to {ToPrettyString(target):target}: {text}");
                CompleteSocialAction(uid, action);
            },
            () => FinishSocialDialog(session, token), maxLength: WhisperLength);
    }

    private bool TryGetWhisperRecipient(EntityUid uid, EntityUid target, out ICommonSession session)
    {
        session = default!;
        if (target == uid || TerminatingOrDeleted(target) || EntityManager.IsQueuedForDeletion(target) ||
            HasComp<RevenantComponent>(target) || HasComp<GhostComponent>(target) ||
            HasComp<SpectralComponent>(target) ||
            !(_mobState.IsAlive(target) || _mobState.IsCritical(target)) || !TryComp<ActorComponent>(target, out var actor) ||
            actor.PlayerSession.Status != SessionStatus.InGame || actor.PlayerSession.AttachedEntity != target ||
            !_harvestMind.TryGetMind(target, out _, out var mind) || mind.UserId != actor.PlayerSession.UserId ||
            _revenantContainers.IsEntityInContainer(target) ||
            !SocialPointReachable(uid, Transform(target).Coordinates, target))
            return false;

        session = actor.PlayerSession;
        return true;
    }

    private void OnRevenantBloodWriting(EntityUid uid, RevenantComponent component, RevenantBloodWritingActionEvent args)
    {
        if (args.Handled || args.Performer != uid || !TryComp<ActorComponent>(uid, out var actor))
            return;

        var session = actor.PlayerSession;
        var action = args.Action.Owner;
        if (!CanContinueSocialAction<RevenantBloodWritingActionEvent>(uid, action, session, BloodMinimumCost, out _) ||
            !TryGetWritingStart(uid, args.Target, out var start))
        {
            _popup.PopupEntity(Loc.GetString("revenant-blood-writing-invalid-floor"), uid, uid);
            return;
        }

        var expires = _horrorTiming.RealTime + SocialDialogTimeout;
        if (!TryBeginSocialDialog(uid, session, out var token))
            return;

        // Opening an input dialog is not a performed action: Handled would start the use delay prematurely.
        _socialDialog.OpenDialog<string>(session,
            Loc.GetString("revenant-blood-writing-title"),
            Loc.GetString("revenant-blood-writing-description"),
            Loc.GetString("revenant-blood-writing-prompt"),
            text =>
            {
                if (!FinishSocialDialog(session, token) || _horrorTiming.RealTime >= expires ||
                    !CanContinueSocialAction<RevenantBloodWritingActionEvent>(uid, action, session, BloodMinimumCost, out var current))
                    return;

                if (text.Length > BloodWritingLength || !TryLayoutBloodMessage(text.Trim(), out var glyphs))
                {
                    _popup.PopupEntity(Loc.GetString("revenant-blood-writing-invalid-text"), uid, uid);
                    return;
                }

                text = text.Trim();
                var cost = BloodWritingCost(glyphs.Count);
                if (!CanUseAbility(uid, current, cost))
                    return;

                if (!TryWriteBloodMessage(uid, current, start, text, glyphs, cost))
                {
                    _popup.PopupEntity(Loc.GetString("revenant-blood-writing-invalid-floor"), uid, uid);
                    return;
                }

                CompleteSocialAction(uid, action);
            },
            () => FinishSocialDialog(session, token), maxLength: BloodWritingLength);
    }

    /// <summary>
    /// Completes a successful asynchronous action without repeating its input event.
    /// </summary>
    private void CompleteSocialAction(EntityUid uid, EntityUid action)
    {
        _socialActions.StartUseDelay(action);
        var performed = new ActionPerformedEvent(uid);
        RaiseLocalEvent(action, ref performed);
    }

    /// <summary>
    /// Revalidates identity, action ownership and ability restrictions after user input.
    /// </summary>
    private bool CanContinueSocialAction<TEvent>(EntityUid uid, EntityUid action, ICommonSession session,
        FixedPoint2 cost, out RevenantComponent component) where TEvent : BaseActionEvent
    {
        component = default!;
        if (TerminatingOrDeleted(uid) || !TryComp<RevenantComponent>(uid, out var revenant))
            return false;

        component = revenant;
        return !TerminatingOrDeleted(action) &&
            !EntityManager.IsQueuedForDeletion(uid) && !EntityManager.IsQueuedForDeletion(action) &&
            session.AttachedEntity == uid && TryComp<ActorComponent>(uid, out var actor) && actor.PlayerSession == session &&
            _mobState.IsAlive(uid) &&
            TryComp<ActionComponent>(action, out var actionComponent) && actionComponent.AttachedEntity == uid && actionComponent.Enabled &&
            !_socialActions.IsCooldownActive(actionComponent) &&
            _socialActions.GetEvent(action) is TEvent &&
            _socialActions.GetActions(uid).Any(granted => granted.Owner == action) &&
            !_revenantContainers.IsEntityInContainer(uid) && _socialBlocker.CanInteract(uid, null) &&
            CanUseAbility(uid, component, cost);
    }

    private bool SocialPointReachable(EntityUid uid, EntityCoordinates coordinates, EntityUid? target = null)
    {
        if (!coordinates.IsValid(EntityManager))
            return false;

        var source = _transformSystem.ToMapCoordinates(Transform(uid).Coordinates);
        var destination = _transformSystem.ToMapCoordinates(coordinates);
        if (source.MapId == MapId.Nullspace || source.MapId != destination.MapId ||
            !float.IsFinite(source.Position.X) || !float.IsFinite(source.Position.Y) ||
            !float.IsFinite(destination.Position.X) || !float.IsFinite(destination.Position.Y))
            return false;

        return _interact.InRangeUnobstructed(source, destination, SocialRange,
            predicate: ent => ent == uid || ent == target, checkAccess: true);
    }

    private bool TryGetWritingStart(EntityUid uid, EntityCoordinates coordinates, out EntityCoordinates start)
    {
        start = default;
        if (!SocialPointReachable(uid, coordinates) || _turf.GetTileRef(coordinates) is not { } tile ||
            _turf.IsSpace(tile) || !TryComp<MapGridComponent>(tile.GridUid, out var grid))
            return false;

        start = _mapSystem.GridTileToLocal(tile.GridUid, grid, tile.GridIndices);
        return SocialPointReachable(uid, start);
    }

    /// <summary>
    /// Validates every occupied tile and glyph before placement. All glyphs are ordinary cleanable decals,
    /// anchored to their own tile so washing the floor also removes the fractional-position letters.
    /// </summary>
    private bool TryWriteBloodMessage(EntityUid uid, RevenantComponent component, EntityCoordinates start,
        string text, List<BloodGlyph> glyphs, int cost)
    {
        if (!start.IsValid(EntityManager) || !TryComp<MapGridComponent>(start.EntityId, out var grid))
            return false;

        var glyphCounts = new Dictionary<Vector2i, int>();
        var placements = new List<(string Prototype, EntityCoordinates Position)>(glyphs.Count);
        foreach (var glyph in glyphs)
        {
            var tile = new Vector2i(glyph.Column / BloodGlyphsPerTile, -(glyph.Row / 2));
            var tileOrigin = start.Offset((Vector2) tile * grid.TileSize - new Vector2(grid.TileSize / 2f));
            var position = tileOrigin.Offset(BloodGlyphOffset(glyph.Column, glyph.Row));
            var glyphCenter = position.Offset(new Vector2(4f / 32f, 7f / 32f));

            if (!SocialPointReachable(uid, glyphCenter) || _turf.GetTileRef(glyphCenter) is not { } tileRef ||
                tileRef.GridUid != start.EntityId || _turf.IsSpace(tileRef))
                return false;

            if (!glyphCounts.TryGetValue(tile, out var glyphCount))
            {
                // Native decals have independent IDs and draw in insertion order at the same Z-index.
                // Existing writing stays in place. Bound the number of blood glyphs per tile so repeated
                // inscriptions cannot accumulate an unlimited amount of replicated decal data.
                var bounds = Box2.FromDimensions(tileOrigin.Position, new Vector2(grid.TileSize - 0.001f));
                foreach (var (_, existing) in _socialDecals.GetDecalsIntersecting(start.EntityId, bounds))
                {
                    if (_socialPrototypes.TryIndex<DecalPrototype>(existing.Id, out var existingPrototype) &&
                        existingPrototype.Tags.Contains(BloodGlyphTag))
                        glyphCount++;
                }
            }

            if (glyphCount >= MaxBloodGlyphsPerTile)
                return false;

            glyphCounts[tile] = glyphCount + 1;

            var prototype = BloodGlyphPrototype(glyph.Character);
            if (!_socialPrototypes.TryIndex<DecalPrototype>(prototype, out var decal) || !decal.Tags.Contains(BloodGlyphTag))
                return false;

            placements.Add((prototype, position));
        }

        // All-or-nothing: a failed insertion must not leave a partial or unpaid message.
        var added = new List<uint>(placements.Count);
        foreach (var (prototype, position) in placements)
        {
            if (!_socialDecals.TryAddDecal(prototype, position, out var id, BloodWritingColor, cleanable: true))
            {
                foreach (var addedId in added)
                    _socialDecals.RemoveDecal(start.EntityId, addedId);

                return false;
            }

            added.Add(id);
        }

        if (!ChangeEssenceAmount(uid, -cost, component, allowDeath: false))
        {
            foreach (var id in added)
                _socialDecals.RemoveDecal(start.EntityId, id);

            return false;
        }

        _socialLogs.Add(LogType.CrayonDraw, LogImpact.Low,
            $"{ToPrettyString(uid):user} drew revenant blood writing ({added.Count} glyphs): {text}");
        return true;
    }

    internal readonly record struct BloodGlyph(char Character, int Column, int Row);

    // Every texture is 32 x 32 with an 8 x 14 glyph in its lower-left corner.
    // Four letters and two text rows fit within one standard floor tile, with vertical margins.
    internal static Vector2 BloodGlyphOffset(int column, int row)
        => new((column % BloodGlyphsPerTile) * 8f / 32f, (row % 2 == 0 ? 16f : 2f) / 32f);

    internal static string BloodGlyphPrototype(char character) => $"RevenantBloodGlyphU{(int) character:X4}";

    internal static int BloodWritingCost(int glyphCount) => BloodBaseCost + (glyphCount + 3) / 4;

    /// <summary>
    /// Wraps Russian text at word boundaries, splitting exceptionally long words only when needed.
    /// Spaces affect layout without creating decals or increasing essence cost.
    /// </summary>
    internal static bool TryLayoutBloodMessage(string text, out List<BloodGlyph> glyphs)
    {
        glyphs = new List<BloodGlyph>();
        if (!TryCountBloodGlyphs(text, out var count))
            return false;

        glyphs.EnsureCapacity(count);
        var column = 0;
        var row = 0;
        foreach (var word in text.ToUpperInvariant().Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            if (column > 0)
            {
                if (column + 1 + word.Length > BloodWritingColumns)
                {
                    column = 0;
                    row++;
                }
                else
                {
                    column++;
                }
            }

            foreach (var character in word)
            {
                if (column == BloodWritingColumns)
                {
                    column = 0;
                    row++;
                }

                glyphs.Add(new BloodGlyph(character, column++, row));
            }
        }

        return true;
    }

    internal static bool IsValidWhisper(string text)
    {
        if (string.IsNullOrWhiteSpace(text) || text.Length > WhisperLength)
            return false;

        foreach (var character in text)
        {
            if (char.IsControl(character) || char.IsSurrogate(character) ||
                char.GetUnicodeCategory(character) == UnicodeCategory.Format ||
                (char.IsWhiteSpace(character) && character != ' '))
                return false;
        }

        return true;
    }

    internal static bool TryCountBloodGlyphs(string text, out int count)
    {
        count = 0;
        if (text.Length == 0 || text.Length > BloodWritingLength)
            return false;

        foreach (var character in text)
        {
            if (character == ' ')
                continue;

            if (character is not (>= 'А' and <= 'Я') and not (>= 'а' and <= 'я') and not 'Ё' and not 'ё' &&
                character is not (>= '0' and <= '9') && !"!?.,:;()-".Contains(character))
                return false;

            count++;
        }

        return count > 0;
    }
}
