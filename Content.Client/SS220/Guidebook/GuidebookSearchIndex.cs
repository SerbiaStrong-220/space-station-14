// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using Content.Client.Chemistry.EntitySystems;
using Content.Client.Research;
using Content.Shared.Chemistry.Reaction;
using Content.Shared.Chemistry.Reagent;
using Content.Shared.Guidebook;
using Content.Shared.Kitchen;
using Content.Shared.Research.Prototypes;
using Content.Shared.Silicons.Laws;
using Content.Shared.SS220.Kitchen.FoodProcessor;
using Robust.Shared.ContentPack;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;

namespace Content.Client.SS220.Guidebook;

/// <summary>
/// Single search hit returned by <see cref="GuidebookSearchIndex"/>.
/// </summary>
public readonly record struct GuidebookSearchResult(
    ProtoId<GuideEntryPrototype> EntryId,
    string Title,
    string Breadcrumb,
    string SnippetMarkup,
    string? FilterHint,
    int Score,
    EntProtoId? PreviewEntity = null,
    ProtoId<ReagentPrototype>? PreviewReagent = null);

/// <summary>
/// Builds and queries a lightweight in-memory search index across guidebook titles, XML text,
/// and dynamically embedded prototype data (reagents, recipes, technologies, silicon lawsets).
/// </summary>
public sealed partial class GuidebookSearchIndex
{
    [Dependency] private IPrototypeManager _prototypeManager = default!;
    [Dependency] private IResourceManager _resourceManager = default!;
    [Dependency] private IEntityManager _entityManager = default!;
    [Dependency] private IEntitySystemManager _systemManager = default!;
    [Dependency] private ILocalizationManager _loc = default!;

    private const int SnippetRadiusBefore = 45;
    private const int SnippetRadiusAfter = 95;
    private const string HighlightColorHex = "#ffd700";

    private const string SourcePrefixReagentGroup = "reagent-group:";
    private const string SourcePrefixReagent = "reagent:";
    private const string SourcePrefixMicrowaveGroup = "microwave-group:";
    private const string SourceKeyFoodProcessor = "food-processor";
    private const string SourcePrefixTechDiscipline = "tech-discipline:";
    private const string SourceKeyLawsets = "lawsets";

    private static readonly Regex XmlCommentRegex = new(@"<!--.*?-->", RegexOptions.Singleline | RegexOptions.Compiled);
    private static readonly Regex TextLinkRegex = new(@"\[textlink=""([^""]*)""[^\]]*\]", RegexOptions.Compiled);
    private static readonly Regex XmlTagRegex = new(@"<[^>]+>", RegexOptions.Singleline | RegexOptions.Compiled);
    private static readonly Regex MarkdownLinePrefixRegex = new(@"(?m)^\s*(?:#{1,6}\s+|-\s+)", RegexOptions.Compiled);
    private static readonly Regex MultiWhitespaceRegex = new(@"\s+", RegexOptions.Compiled);

    private static readonly Regex ReagentGroupTagRegex = new(@"<GuideReagentGroupEmbed\b[^>]*\bGroup=""([^""]+)""[^>]*/?>", RegexOptions.Compiled);
    private static readonly Regex ReagentSingleTagRegex = new(@"<GuideReagentEmbed\b[^>]*\bReagent=""([^""]+)""[^>]*/?>", RegexOptions.Compiled);
    private static readonly Regex MicrowaveGroupTagRegex = new(@"<GuideMicrowaveGroupEmbed\b[^>]*\bGroup=""([^""]+)""[^>]*/?>", RegexOptions.Compiled);
    private static readonly Regex FoodProcessorGroupTagRegex = new(@"<GuideFoodProcessorGroupEmbed\b[^>]*/?>", RegexOptions.Compiled);
    private static readonly Regex TechDisciplineTagRegex = new(@"<GuideTechDisciplineEmbed\b[^>]*\bDiscipline=""([^""]+)""[^>]*/?>", RegexOptions.Compiled);
    private static readonly Regex LawsetListTagRegex = new(@"<GuideLawsetListEmbed\b[^>]*/?>", RegexOptions.Compiled);
    private static readonly Regex EntityEmbedTagRegex = new(@"<GuideEntityEmbed\b([^>]*)/?>", RegexOptions.Compiled);
    private static readonly Regex EntityAttrRegex = new(@"\bEntity=""([^""]+)""", RegexOptions.Compiled);
    private static readonly Regex CaptionAttrRegex = new(@"\bCaption=""([^""]*)""", RegexOptions.Compiled);

    private readonly Dictionary<ProtoId<GuideEntryPrototype>, IndexedGuideEntry> _cache = new();
    private readonly Dictionary<string, List<DynamicSearchItem>> _dynamicSourceCache = new();
    private Dictionary<string, List<ReactionPrototype>>? _reactionsByProduct;
    private CultureInfo? _indexedCulture;
    private bool _subscribed;

    public GuidebookSearchIndex()
    {
        IoCManager.InjectDependencies(this);
        EnsureSubscribed();
    }

    private void EnsureSubscribed()
    {
        if (_subscribed)
            return;

        _prototypeManager.PrototypesReloaded += OnPrototypesReloaded;
        _subscribed = true;
    }

    private void OnPrototypesReloaded(PrototypesReloadedEventArgs args)
    {
        Invalidate();
    }

    public void Invalidate()
    {
        _cache.Clear();
        _dynamicSourceCache.Clear();
        _reactionsByProduct = null;
        _indexedCulture = null;
    }

    /// <summary>
    /// Searches the specified guidebook entries for <paramref name="rawQuery"/> and returns matches sorted by relevance.
    /// Aggregator parent entries skip dynamic sources already covered by their more specialized descendant entries.
    /// </summary>
    public List<GuidebookSearchResult> Search(
        string rawQuery,
        IReadOnlyDictionary<ProtoId<GuideEntryPrototype>, GuideEntry> availableEntries,
        IReadOnlyDictionary<ProtoId<GuideEntryPrototype>, string> breadcrumbs,
        ProtoId<GuideEntryPrototype> activeCoreRuleId)
    {
        var results = new List<GuidebookSearchResult>();
        var query = rawQuery.Trim();
        if (query.Length == 0)
            return results;

        if (_indexedCulture != _loc.DefaultCulture)
        {
            Invalidate();
            _indexedCulture = _loc.DefaultCulture;
        }

        var tokens = query.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (tokens.Length == 0)
            return results;

        var allowedRuleEntries = new HashSet<ProtoId<GuideEntryPrototype>>();
        CollectAllowedRuleEntries(activeCoreRuleId, availableEntries, allowedRuleEntries);

        var descendantSourcesCache = new Dictionary<ProtoId<GuideEntryPrototype>, HashSet<string>>();
        var visiting = new HashSet<ProtoId<GuideEntryPrototype>>();
        var bestByTextPath = new Dictionary<ResPath, GuidebookSearchResult>();

        foreach (var (id, entry) in availableEntries)
        {
            if (entry.RuleEntry && !allowedRuleEntries.Contains(id))
                continue;

            var indexed = GetOrBuildEntry(id, entry);
            var coveredByDescendants = GetDescendantDynamicSources(
                id,
                availableEntries,
                allowedRuleEntries,
                descendantSourcesCache,
                visiting);

            var result = ScoreEntry(
                indexed,
                coveredByDescendants,
                query,
                tokens,
                breadcrumbs.GetValueOrDefault(id, string.Empty));

            if (result == null)
                continue;

            if (!bestByTextPath.TryGetValue(indexed.TextPath, out var existing) ||
                IsBetterDuplicate(result.Value, existing))
            {
                bestByTextPath[indexed.TextPath] = result.Value;
            }
        }

        results.AddRange(bestByTextPath.Values);
        results.Sort(CompareResults);
        return results;
    }

    private static bool IsBetterDuplicate(GuidebookSearchResult candidate, GuidebookSearchResult existing)
    {
        if (candidate.Score != existing.Score)
            return candidate.Score > existing.Score;

        return candidate.Breadcrumb.Length > existing.Breadcrumb.Length;
    }

    private HashSet<string> GetDescendantDynamicSources(
        ProtoId<GuideEntryPrototype> id,
        IReadOnlyDictionary<ProtoId<GuideEntryPrototype>, GuideEntry> availableEntries,
        HashSet<ProtoId<GuideEntryPrototype>> allowedRuleEntries,
        Dictionary<ProtoId<GuideEntryPrototype>, HashSet<string>> cache,
        HashSet<ProtoId<GuideEntryPrototype>> visiting)
    {
        if (cache.TryGetValue(id, out var cached))
            return cached;

        var sources = new HashSet<string>();
        if (!visiting.Add(id))
            return sources;

        if (availableEntries.TryGetValue(id, out var entry))
        {
            foreach (var childId in entry.Children)
            {
                if (!availableEntries.TryGetValue(childId, out var childEntry))
                    continue;

                if (childEntry.RuleEntry && !allowedRuleEntries.Contains(childId))
                    continue;

                var childIndexed = GetOrBuildEntry(childId, childEntry);
                foreach (var sourceKey in childIndexed.DynamicSourceKeys)
                {
                    sources.Add(sourceKey);
                }

                var childDescendantSources = GetDescendantDynamicSources(
                    childId,
                    availableEntries,
                    allowedRuleEntries,
                    cache,
                    visiting);

                sources.UnionWith(childDescendantSources);
            }
        }

        visiting.Remove(id);
        cache[id] = sources;
        return sources;
    }

    private static void CollectAllowedRuleEntries(
        ProtoId<GuideEntryPrototype> id,
        IReadOnlyDictionary<ProtoId<GuideEntryPrototype>, GuideEntry> availableEntries,
        HashSet<ProtoId<GuideEntryPrototype>> allowed)
    {
        if (!allowed.Add(id) || !availableEntries.TryGetValue(id, out var entry))
            return;

        foreach (var childId in entry.Children)
        {
            CollectAllowedRuleEntries(childId, availableEntries, allowed);
        }
    }

    private static int CompareResults(GuidebookSearchResult a, GuidebookSearchResult b)
    {
        var scoreCompare = b.Score.CompareTo(a.Score);
        if (scoreCompare != 0)
            return scoreCompare;

        return string.Compare(a.Title, b.Title, StringComparison.CurrentCultureIgnoreCase);
    }

    private IndexedGuideEntry GetOrBuildEntry(ProtoId<GuideEntryPrototype> id, GuideEntry entry)
    {
        if (_cache.TryGetValue(id, out var existing))
            return existing;

        var built = BuildIndexedEntry(id, entry);
        _cache[id] = built;
        return built;
    }

    private IndexedGuideEntry BuildIndexedEntry(ProtoId<GuideEntryPrototype> id, GuideEntry entry)
    {
        var title = _loc.GetString(entry.Name);
        string rawXml;

        try
        {
            using var reader = _resourceManager.ContentFileReadText(entry.Text);
            rawXml = reader.ReadToEnd();
        }
        catch (Exception)
        {
            rawXml = string.Empty;
        }

        var dynamicSourceKeys = ExtractDynamicSourceKeys(rawXml);
        var plainText = ExtractPlainText(rawXml);

        return new IndexedGuideEntry(id, entry.Text, title, plainText, dynamicSourceKeys);
    }

    private static List<string> ExtractDynamicSourceKeys(string rawXml)
    {
        var keys = new List<string>();
        if (string.IsNullOrEmpty(rawXml))
            return keys;

        var seen = new HashSet<string>();

        foreach (Match match in ReagentGroupTagRegex.Matches(rawXml))
        {
            AddUniqueKey(keys, seen, $"{SourcePrefixReagentGroup}{match.Groups[1].Value}");
        }

        foreach (Match match in ReagentSingleTagRegex.Matches(rawXml))
        {
            AddUniqueKey(keys, seen, $"{SourcePrefixReagent}{match.Groups[1].Value}");
        }

        foreach (Match match in MicrowaveGroupTagRegex.Matches(rawXml))
        {
            AddUniqueKey(keys, seen, $"{SourcePrefixMicrowaveGroup}{match.Groups[1].Value}");
        }

        if (FoodProcessorGroupTagRegex.IsMatch(rawXml))
            AddUniqueKey(keys, seen, SourceKeyFoodProcessor);

        foreach (Match match in TechDisciplineTagRegex.Matches(rawXml))
        {
            AddUniqueKey(keys, seen, $"{SourcePrefixTechDiscipline}{match.Groups[1].Value}");
        }

        if (LawsetListTagRegex.IsMatch(rawXml))
            AddUniqueKey(keys, seen, SourceKeyLawsets);

        return keys;
    }

    private static void AddUniqueKey(List<string> keys, HashSet<string> seen, string key)
    {
        if (seen.Add(key))
            keys.Add(key);
    }

    private string ExtractPlainText(string rawXml)
    {
        if (string.IsNullOrEmpty(rawXml))
            return string.Empty;

        var text = XmlCommentRegex.Replace(rawXml, string.Empty);
        text = EntityEmbedTagRegex.Replace(text, ReplaceEntityEmbedWithLabel);
        text = TextLinkRegex.Replace(text, "$1");
        text = XmlTagRegex.Replace(text, " ");
        text = FormattedMessage.RemoveMarkupPermissive(text);
        text = MarkdownLinePrefixRegex.Replace(text, string.Empty);
        text = text.Replace("\\n", " ").Replace("\\t", " ");
        text = MultiWhitespaceRegex.Replace(text, " ").Trim();
        return text;
    }

    private string ReplaceEntityEmbedWithLabel(Match match)
    {
        var attrs = match.Groups[1].Value;
        var captionMatch = CaptionAttrRegex.Match(attrs);
        if (captionMatch.Success)
        {
            var caption = captionMatch.Groups[1].Value;
            return string.IsNullOrWhiteSpace(caption) ? " " : $" {caption} ";
        }

        var entityMatch = EntityAttrRegex.Match(attrs);
        if (entityMatch.Success && _prototypeManager.TryIndex<EntityPrototype>(entityMatch.Groups[1].Value, out var entProto))
            return $" {entProto.Name} ";

        return " ";
    }

    private List<DynamicSearchItem> GetOrBuildDynamicSource(string sourceKey)
    {
        if (_dynamicSourceCache.TryGetValue(sourceKey, out var cached))
            return cached;

        var items = new List<DynamicSearchItem>();

        if (sourceKey.StartsWith(SourcePrefixReagentGroup, StringComparison.Ordinal))
        {
            IndexReagentGroup(sourceKey[SourcePrefixReagentGroup.Length..], items);
        }
        else if (sourceKey.StartsWith(SourcePrefixReagent, StringComparison.Ordinal))
        {
            var reagentId = sourceKey[SourcePrefixReagent.Length..];
            if (_prototypeManager.TryIndex<ReagentPrototype>(reagentId, out var reagent))
                IndexSingleReagent(reagent, items);
        }
        else if (sourceKey.StartsWith(SourcePrefixMicrowaveGroup, StringComparison.Ordinal))
        {
            IndexMicrowaveGroup(sourceKey[SourcePrefixMicrowaveGroup.Length..], items);
        }
        else if (sourceKey == SourceKeyFoodProcessor)
        {
            IndexFoodProcessorRecipes(items);
        }
        else if (sourceKey.StartsWith(SourcePrefixTechDiscipline, StringComparison.Ordinal))
        {
            IndexTechnologyDiscipline(sourceKey[SourcePrefixTechDiscipline.Length..], items);
        }
        else if (sourceKey == SourceKeyLawsets)
        {
            IndexLawsets(items);
        }

        _dynamicSourceCache[sourceKey] = items;
        return items;
    }

    private Dictionary<string, List<ReactionPrototype>> GetReactionsByProduct()
    {
        if (_reactionsByProduct != null)
            return _reactionsByProduct;

        var map = new Dictionary<string, List<ReactionPrototype>>();
        foreach (var reaction in _prototypeManager.EnumeratePrototypes<ReactionPrototype>())
        {
            if (reaction.Source)
                continue;

            foreach (var productId in reaction.Products.Keys)
            {
                map.GetOrNew(productId).Add(reaction);
            }
        }

        _reactionsByProduct = map;
        return map;
    }

    private void IndexReagentGroup(string group, List<DynamicSearchItem> output)
    {
        foreach (var reagent in _prototypeManager.EnumeratePrototypes<ReagentPrototype>())
        {
            if (!reagent.Group.Equals(group, StringComparison.Ordinal))
                continue;

            IndexSingleReagent(reagent, output);
        }
    }

    private void IndexSingleReagent(ReagentPrototype reagent, List<DynamicSearchItem> output)
    {
        var details = new StringBuilder();
        details.Append(reagent.LocalizedDescription);

        if (!string.IsNullOrWhiteSpace(reagent.LocalizedPhysicalDescription))
        {
            details.Append(' ');
            details.Append(reagent.LocalizedPhysicalDescription);
        }

        string? formattedRecipe = null;
        if (GetReactionsByProduct().TryGetValue(reagent.ID, out var reactions))
        {
            var orderedReactions = reactions
                .OrderBy(p => p.Priority)
                .ThenBy(p => p.Products.Count);

            foreach (var reaction in orderedReactions)
            {
                var reactantParts = new List<string>();
                foreach (var (reactantId, reactantProto) in reaction.Reactants)
                {
                    if (!_prototypeManager.TryIndex<ReagentPrototype>(reactantId, out var reactant))
                        continue;

                    details.Append(' ');
                    details.Append(reactant.LocalizedName);

                    if (formattedRecipe == null)
                    {
                        reactantParts.Add(reactantProto.Catalyst
                            ? _loc.GetString("ss220-guidebook-search-reagent-catalyst", ("name", reactant.LocalizedName))
                            : $"{reactant.LocalizedName} ×{reactantProto.Amount}");
                    }
                }

                if (formattedRecipe == null &&
                    reactantParts.Count > 0 &&
                    reaction.Products.TryGetValue(reagent.ID, out var outputAmount))
                {
                    formattedRecipe = _loc.GetString(
                        "ss220-guidebook-search-reagent-recipe",
                        ("reactants", string.Join(" + ", reactantParts)),
                        ("output", outputAmount));
                }
            }
        }

        var effectSnippets = new List<string>();
        if (_systemManager.TryGetEntitySystem<ChemistryGuideDataSystem>(out var chemData) &&
            chemData.ReagentGuideRegistry.TryGetValue(reagent.ID, out var guideEntryRegistry))
        {
            if (guideEntryRegistry.GuideEntries != null)
            {
                foreach (var effect in guideEntryRegistry.GuideEntries.Values)
                {
                    foreach (var desc in effect.EffectDescriptions)
                    {
                        var cleanDesc = MultiWhitespaceRegex.Replace(FormattedMessage.RemoveMarkupPermissive(desc), " ").Trim();
                        if (string.IsNullOrEmpty(cleanDesc))
                            continue;

                        details.Append(' ');
                        details.Append(cleanDesc);

                        if (effectSnippets.Count < 2)
                            effectSnippets.Add(cleanDesc);
                    }
                }
            }

            if (guideEntryRegistry.PlantMetabolisms != null)
            {
                foreach (var desc in guideEntryRegistry.PlantMetabolisms)
                {
                    var cleanDesc = MultiWhitespaceRegex.Replace(FormattedMessage.RemoveMarkupPermissive(desc), " ").Trim();
                    if (string.IsNullOrEmpty(cleanDesc))
                        continue;

                    details.Append(' ');
                    details.Append(cleanDesc);

                    if (effectSnippets.Count < 2)
                        effectSnippets.Add(cleanDesc);
                }
            }
        }

        string? formattedEffects = null;
        if (effectSnippets.Count > 0)
        {
            var joinedEffects = string.Join("; ", effectSnippets);
            if (joinedEffects.Length > 130)
                joinedEffects = $"{joinedEffects[..130].TrimEnd()}...";

            formattedEffects = _loc.GetString("ss220-guidebook-search-reagent-effects", ("effects", joinedEffects));
        }

        var normalizedDetails = MultiWhitespaceRegex.Replace(details.ToString(), " ").Trim();
        var cleanDescription = MultiWhitespaceRegex.Replace(reagent.LocalizedDescription, " ").Trim();
        output.Add(new DynamicSearchItem(
            reagent.LocalizedName,
            normalizedDetails,
            PreviewReagent: reagent.ID,
            FormattedMeta: formattedRecipe,
            FormattedSecondaryMeta: formattedEffects,
            FormattedDescription: cleanDescription,
            AccentColor: reagent.SubstanceColor));
    }

    private void IndexMicrowaveGroup(string group, List<DynamicSearchItem> output)
    {
        foreach (var recipe in _prototypeManager.EnumeratePrototypes<FoodRecipePrototype>())
        {
            if (!recipe.Group.Equals(group, StringComparison.Ordinal))
                continue;

            if (!_prototypeManager.TryIndex<EntityPrototype>(recipe.Result, out var resultProto))
                continue;

            var ingredientParts = new List<string>();
            var details = new StringBuilder();
            details.Append(resultProto.Description);

            foreach (var (solidId, amount) in recipe.IngredientsSolids.OrderByDescending(p => p.Value))
            {
                if (_prototypeManager.TryIndex<EntityPrototype>(solidId, out var ingredient))
                {
                    details.Append(' ');
                    details.Append(ingredient.Name);
                    ingredientParts.Add($"{ingredient.Name} ×{amount}");
                }
            }

            foreach (var (reagentId, amount) in recipe.IngredientsReagents.OrderByDescending(p => p.Value))
            {
                if (_prototypeManager.TryIndex<ReagentPrototype>(reagentId, out var reagent))
                {
                    details.Append(' ');
                    details.Append(reagent.LocalizedName);
                    ingredientParts.Add(_loc.GetString(
                        "ss220-guidebook-search-recipe-reagent-unit",
                        ("name", reagent.LocalizedName),
                        ("amount", amount)));
                }
            }

            var formattedMeta = _loc.GetString(
                "ss220-guidebook-search-recipe-ingredients",
                ("ingredients", string.Join(", ", ingredientParts)),
                ("time", recipe.CookTime));

            output.Add(new DynamicSearchItem(
                resultProto.Name,
                MultiWhitespaceRegex.Replace(details.ToString(), " ").Trim(),
                recipe.Result,
                formattedMeta,
                MultiWhitespaceRegex.Replace(resultProto.Description, " ").Trim()));
        }
    }

    private void IndexFoodProcessorRecipes(List<DynamicSearchItem> output)
    {
        var compFactory = _entityManager.ComponentFactory;
        foreach (var source in _prototypeManager.EnumeratePrototypes<EntityPrototype>())
        {
            if (source.Abstract)
                continue;

            if (!source.TryGetComponent(out FoodProcessorIngredientComponent? ingredient, compFactory))
                continue;

            if (!_prototypeManager.TryIndex<EntityPrototype>(ingredient.Result, out var result))
                continue;

            var formattedMeta = _loc.GetString(
                "ss220-guidebook-search-recipe-processor",
                ("source", source.Name),
                ("result", result.Name),
                ("amount", ingredient.ResultCount));

            output.Add(new DynamicSearchItem(
                result.Name,
                $"{source.Name} -> {result.Name} {result.Description}".Trim(),
                ingredient.Result,
                formattedMeta,
                MultiWhitespaceRegex.Replace(result.Description, " ").Trim()));
        }
    }

    private void IndexTechnologyDiscipline(string disciplineId, List<DynamicSearchItem> output)
    {
        var hasResearch = _systemManager.TryGetEntitySystem<ResearchSystem>(out var research);

        foreach (var tech in _prototypeManager.EnumeratePrototypes<TechnologyPrototype>())
        {
            if (!tech.Discipline.Equals(disciplineId))
                continue;

            var name = _loc.GetString(tech.Name);
            var details = string.Empty;

            if (hasResearch && _prototypeManager.TryIndex(tech.Discipline, out var discipline))
            {
                var descMsg = research!.GetTechnologyDescription(tech, includePrereqs: true, disciplinePrototype: discipline);
                details = MultiWhitespaceRegex.Replace(descMsg.ToString(), " ").Trim();
            }

            output.Add(new DynamicSearchItem(name, details));
        }
    }

    private void IndexLawsets(List<DynamicSearchItem> output)
    {
        foreach (var lawset in _prototypeManager.EnumeratePrototypes<SiliconLawsetPrototype>())
        {
            var name = lawset.Name == null ? lawset.ID : _loc.GetString(lawset.Name);
            var details = new StringBuilder();

            foreach (var lawId in lawset.Laws)
            {
                if (_prototypeManager.TryIndex<SiliconLawPrototype>(lawId, out var law))
                {
                    details.Append(' ');
                    details.Append(FormattedMessage.RemoveMarkupPermissive(_loc.GetString(law.LawString)));
                }
            }

            output.Add(new DynamicSearchItem(name, MultiWhitespaceRegex.Replace(details.ToString(), " ").Trim()));
        }
    }

    private GuidebookSearchResult? ScoreEntry(
        IndexedGuideEntry entry,
        HashSet<string> coveredByDescendants,
        string fullQuery,
        string[] tokens,
        string breadcrumb)
    {
        var score = 0;
        DynamicSearchItem? bestDynamicItem = null;
        string? filterHint = null;

        var titleMatchedAll = ContainsAllTokens(entry.Title, tokens);
        if (entry.Title.Equals(fullQuery, StringComparison.OrdinalIgnoreCase))
            score += 100;
        else if (entry.Title.StartsWith(fullQuery, StringComparison.OrdinalIgnoreCase))
            score += 65;
        else if (entry.Title.Contains(fullQuery, StringComparison.OrdinalIgnoreCase))
            score += 45;
        else if (titleMatchedAll)
            score += 35;

        var bestDynamicScore = 0;
        var matchedDynamicNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var sourceKey in entry.DynamicSourceKeys)
        {
            if (coveredByDescendants.Contains(sourceKey))
                continue;

            var items = GetOrBuildDynamicSource(sourceKey);
            foreach (var item in items)
            {
                var itemScore = 0;
                if (item.Name.Equals(fullQuery, StringComparison.OrdinalIgnoreCase))
                    itemScore = 80;
                else if (item.Name.StartsWith(fullQuery, StringComparison.OrdinalIgnoreCase))
                    itemScore = 55;
                else if (item.Name.Contains(fullQuery, StringComparison.OrdinalIgnoreCase))
                    itemScore = 45;
                else if (ContainsAllTokens(item.Name, tokens))
                    itemScore = 35;
                else if (item.Details.Contains(fullQuery, StringComparison.OrdinalIgnoreCase))
                    itemScore = 22;
                else if (ContainsAllTokens(item.Details, tokens) || ContainsAllTokensAcross(item.Name, item.Details, tokens))
                    itemScore = 15;

                if (itemScore > 0)
                    matchedDynamicNames.Add(item.Name);

                if (itemScore > bestDynamicScore)
                {
                    bestDynamicScore = itemScore;
                    bestDynamicItem = item;
                    filterHint = fullQuery;
                }
            }
        }

        score += bestDynamicScore;

        var bodyMatched = false;
        if (entry.PlainText.Contains(fullQuery, StringComparison.OrdinalIgnoreCase))
        {
            score += 25;
            bodyMatched = true;
        }
        else if (ContainsAllTokens(entry.PlainText, tokens))
        {
            score += 18;
            bodyMatched = true;
        }
        else if (score == 0 && ContainsAllTokensAcross(entry.Title, entry.PlainText, tokens))
        {
            score += 12;
            bodyMatched = true;
        }

        if (score == 0)
            return null;

        EntProtoId? previewEntity = null;
        ProtoId<ReagentPrototype>? previewReagent = null;
        string snippetMarkup;
        if (bestDynamicItem is { } matchedItem && (bestDynamicScore >= 22 || !bodyMatched))
        {
            previewEntity = matchedItem.PreviewEntity;
            previewReagent = matchedItem.PreviewReagent;

            if (matchedItem.HasStructuredCard)
            {
                snippetMarkup = BuildStructuredSnippetMarkup(matchedItem, matchedDynamicNames.Count, tokens);
            }
            else
            {
                var highlightedName = HighlightText(matchedItem.Name, tokens);
                if (!string.IsNullOrEmpty(matchedItem.Details))
                {
                    var detailSnippet = BuildSnippetMarkup(matchedItem.Details, fullQuery, tokens);
                    snippetMarkup = $"{highlightedName} — {detailSnippet}";
                }
                else
                {
                    snippetMarkup = highlightedName;
                }
            }
        }
        else if (bodyMatched && !string.IsNullOrEmpty(entry.PlainText))
        {
            snippetMarkup = BuildSnippetMarkup(entry.PlainText, fullQuery, tokens);
        }
        else if (!string.IsNullOrEmpty(entry.PlainText))
        {
            var preview = entry.PlainText.Length > 130
                ? $"{entry.PlainText[..130].TrimEnd()}..."
                : entry.PlainText;
            snippetMarkup = FormattedMessage.EscapeText(preview);
        }
        else
        {
            snippetMarkup = string.Empty;
        }

        return new GuidebookSearchResult(
            entry.Id,
            entry.Title,
            breadcrumb,
            snippetMarkup,
            filterHint,
            score,
            previewEntity,
            previewReagent);
    }

    private string BuildStructuredSnippetMarkup(DynamicSearchItem item, int matchedDynamicCount, string[] tokens)
    {
        var sb = new StringBuilder();

        if (item.AccentColor is { } color)
            sb.Append($"[color={color.ToHex()}]■[/color] ");

        sb.Append($"[bold]{HighlightText(item.Name, tokens)}[/bold]");

        if (matchedDynamicCount > 1)
        {
            var extraText = _loc.GetString("ss220-guidebook-search-more-matches", ("count", matchedDynamicCount - 1));
            sb.Append($" [color=#9ea4b0]{FormattedMessage.EscapeText(extraText)}[/color]");
        }

        if (!string.IsNullOrEmpty(item.FormattedMeta))
        {
            sb.Append('\n');
            sb.Append(HighlightText(item.FormattedMeta, tokens));
        }

        if (!string.IsNullOrEmpty(item.FormattedSecondaryMeta))
        {
            sb.Append('\n');
            sb.Append(HighlightText(item.FormattedSecondaryMeta, tokens));
        }

        if (!string.IsNullOrEmpty(item.FormattedDescription))
        {
            var desc = item.FormattedDescription.Length > 140
                ? $"{item.FormattedDescription[..140].TrimEnd()}..."
                : item.FormattedDescription;
            sb.Append('\n');
            sb.Append($"[color=#b8b8c2]{HighlightText(desc, tokens)}[/color]");
        }

        return sb.ToString();
    }

    private static bool ContainsAllTokens(string source, string[] tokens)
    {
        if (string.IsNullOrEmpty(source))
            return false;

        foreach (var token in tokens)
        {
            if (!source.Contains(token, StringComparison.OrdinalIgnoreCase))
                return false;
        }

        return true;
    }

    private static bool ContainsAllTokensAcross(string first, string second, string[] tokens)
    {
        foreach (var token in tokens)
        {
            if (!first.Contains(token, StringComparison.OrdinalIgnoreCase) &&
                !second.Contains(token, StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }
        }

        return true;
    }

    private static string BuildSnippetMarkup(string text, string fullQuery, string[] tokens)
    {
        var matchIndex = text.IndexOf(fullQuery, StringComparison.OrdinalIgnoreCase);
        if (matchIndex < 0)
        {
            foreach (var token in tokens)
            {
                var idx = text.IndexOf(token, StringComparison.OrdinalIgnoreCase);
                if (idx >= 0 && (matchIndex < 0 || idx < matchIndex))
                    matchIndex = idx;
            }
        }

        if (matchIndex < 0)
            matchIndex = 0;

        var start = Math.Max(0, matchIndex - SnippetRadiusBefore);
        var end = Math.Min(text.Length, matchIndex + fullQuery.Length + SnippetRadiusAfter);

        if (start > 0)
        {
            var spaceAfter = text.IndexOf(' ', start);
            if (spaceAfter > start && spaceAfter < matchIndex)
                start = spaceAfter + 1;
        }

        if (end < text.Length)
        {
            var spaceBefore = text.LastIndexOf(' ', end - 1);
            if (spaceBefore > matchIndex && spaceBefore > start)
                end = spaceBefore;
        }

        var slice = text[start..end].Trim();
        var highlighted = HighlightText(slice, tokens);

        var prefix = start > 0 ? "..." : string.Empty;
        var suffix = end < text.Length ? "..." : string.Empty;
        return $"{prefix}{highlighted}{suffix}";
    }

    private static string HighlightText(string plainText, string[] tokens)
    {
        if (string.IsNullOrEmpty(plainText))
            return string.Empty;

        var sortedTokens = tokens
            .Where(t => t.Length > 0)
            .OrderByDescending(t => t.Length)
            .ToArray();

        if (sortedTokens.Length == 0)
            return FormattedMessage.EscapeText(plainText);

        var sb = new StringBuilder(plainText.Length + 32);
        var pos = 0;

        while (pos < plainText.Length)
        {
            var bestIdx = -1;
            var bestLen = 0;

            foreach (var token in sortedTokens)
            {
                var idx = plainText.IndexOf(token, pos, StringComparison.OrdinalIgnoreCase);
                if (idx < 0)
                    continue;

                if (bestIdx < 0 || idx < bestIdx || (idx == bestIdx && token.Length > bestLen))
                {
                    bestIdx = idx;
                    bestLen = token.Length;
                }
            }

            if (bestIdx < 0)
            {
                sb.Append(FormattedMessage.EscapeText(plainText[pos..]));
                break;
            }

            if (bestIdx > pos)
                sb.Append(FormattedMessage.EscapeText(plainText[pos..bestIdx]));

            var matched = FormattedMessage.EscapeText(plainText.Substring(bestIdx, bestLen));
            sb.Append($"[color={HighlightColorHex}][bold]{matched}[/bold][/color]");
            pos = bestIdx + bestLen;
        }

        return sb.ToString();
    }

    private sealed class IndexedGuideEntry(
        ProtoId<GuideEntryPrototype> id,
        ResPath textPath,
        string title,
        string plainText,
        List<string> dynamicSourceKeys)
    {
        public readonly ProtoId<GuideEntryPrototype> Id = id;
        public readonly ResPath TextPath = textPath;
        public readonly string Title = title;
        public readonly string PlainText = plainText;
        public readonly List<string> DynamicSourceKeys = dynamicSourceKeys;
    }

    private readonly record struct DynamicSearchItem(
        string Name,
        string Details,
        EntProtoId? PreviewEntity = null,
        string? FormattedMeta = null,
        string? FormattedDescription = null,
        ProtoId<ReagentPrototype>? PreviewReagent = null,
        string? FormattedSecondaryMeta = null,
        Color? AccentColor = null)
    {
        public bool HasStructuredCard =>
            PreviewEntity != null ||
            PreviewReagent != null ||
            !string.IsNullOrEmpty(FormattedMeta) ||
            !string.IsNullOrEmpty(FormattedSecondaryMeta);
    }
}
