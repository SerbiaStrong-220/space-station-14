// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using System.Numerics;
using Content.Server.Decals;
using Content.Shared.Database;
using Content.Shared.Decals;
using Content.Shared.Interaction;
using Content.Shared.Revenant.Components;
using Content.Shared.SS220.Revenant;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;

namespace Content.Server.Revenant.EntitySystems;

public sealed partial class RevenantSystem
{
    [Dependency] private DecalSystem _socialDecals = default!;
    [Dependency] private IPrototypeManager _socialPrototypes = default!;

    private const int BloodWritingLength = 60;
    private const int BloodWritingColumns = 18;
    private const int BloodGlyphsPerTile = 4;
    // At most four complete 4 x 2 glyph layers may coexist on one tile.
    private const int MaxBloodGlyphsPerTile = BloodGlyphsPerTile * 2 * 4;
    private const int BloodBaseCost = 4;
    private const int BloodMinimumCost = BloodBaseCost + 1;
    private const string BloodGlyphTag = "revenant-blood-glyph";
    private static readonly Color BloodWritingColor = Color.FromHex("#8F1818");

    private void InitializeBloodWriting()
    {
        SubscribeLocalEvent<RevenantComponent, RevenantBloodWritingActionEvent>(OnRevenantBloodWriting);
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
            () => FinishSocialDialog(session, token), maxLength: BloodWritingLength, timeout: SocialDialogTimeout);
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

        var source = _transformSystem.ToMapCoordinates(Transform(uid).Coordinates);
        SharedInteractionSystem.Ignored ignored = ent => ent == uid;
        var glyphCounts = new Dictionary<Vector2i, int>();
        var placements = new List<(ProtoId<DecalPrototype> Prototype, EntityCoordinates Position)>(glyphs.Count);
        foreach (var glyph in glyphs)
        {
            var tile = new Vector2i(glyph.Column / BloodGlyphsPerTile, -(glyph.Row / 2));
            var tileOrigin = start.Offset((Vector2) tile * grid.TileSize - new Vector2(grid.TileSize / 2f));
            var position = tileOrigin.Offset(BloodGlyphOffset(glyph.Column, glyph.Row));
            var glyphCenter = position.Offset(new Vector2(4f / 32f, 7f / 32f));

            if (!SocialPointReachable(source, glyphCenter, ignored) || _turf.GetTileRef(glyphCenter) is not { } tileRef ||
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
            if (!_socialDecals.TryAddDecal(prototype.Id, position, out var id, BloodWritingColor, cleanable: true))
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

    private const string BloodGlyphCharacters = "АБВГДЕЁЖЗИЙКЛМНОПРСТУФХЦЧШЩЪЫЬЭЮЯ0123456789!?.,:;()-";
    private static readonly Dictionary<char, ProtoId<DecalPrototype>> BloodGlyphPrototypes = CreateBloodGlyphPrototypes();

    private static Dictionary<char, ProtoId<DecalPrototype>> CreateBloodGlyphPrototypes()
    {
        var prototypes = new Dictionary<char, ProtoId<DecalPrototype>>(BloodGlyphCharacters.Length);
        foreach (var character in BloodGlyphCharacters)
            prototypes.Add(character, new ProtoId<DecalPrototype>($"RevenantBloodGlyphU{(int) character:X4}"));

        return prototypes;
    }

    internal static ProtoId<DecalPrototype> BloodGlyphPrototype(char character) => BloodGlyphPrototypes[character];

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
