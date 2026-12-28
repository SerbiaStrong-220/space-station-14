// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using System.Diagnostics;
using System.Text;
using System.Text.RegularExpressions;
using Content.Client.Chemistry.EntitySystems;
using Content.Client.Research;
using Content.Shared.Chemistry.Reaction;
using Content.Shared.Chemistry.Reagent;
using Content.Shared.FixedPoint;
using Content.Shared.Guidebook;
using Content.Shared.Kitchen;
using Content.Shared.Research.Prototypes;
using Content.Shared.Silicons.Laws;
using Content.Shared.SS220.Kitchen.FoodProcessor;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;

namespace Content.Client.SS220.Guidebook;

public sealed partial class GuidebookSearchIndex
{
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
            BeginFoodProcessorIndex();
            var sw = Stopwatch.StartNew();
            while (StepFoodProcessorIndex(sw, double.PositiveInfinity))
            {
            }

            return _dynamicSourceCache.GetValueOrDefault(SourceKeyFoodProcessor) ?? items;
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

        foreach (var list in map.Values)
        {
            list.Sort(CompareReactions);
        }

        _reactionsByProduct = map;
        return map;
    }

    private static int CompareReactions(ReactionPrototype a, ReactionPrototype b)
    {
        var priorityCompare = a.Priority.CompareTo(b.Priority);
        if (priorityCompare != 0)
            return priorityCompare;

        return a.Products.Count.CompareTo(b.Products.Count);
    }

    private Dictionary<string, List<ReagentPrototype>> GetReagentsByGroup()
    {
        if (_reagentsByGroup != null)
            return _reagentsByGroup;

        var map = new Dictionary<string, List<ReagentPrototype>>();
        foreach (var reagent in _prototypeManager.EnumeratePrototypes<ReagentPrototype>())
        {
            map.GetOrNew(reagent.Group).Add(reagent);
        }

        _reagentsByGroup = map;
        return map;
    }

    private Dictionary<string, List<FoodRecipePrototype>> GetRecipesByGroup()
    {
        if (_recipesByGroup != null)
            return _recipesByGroup;

        var map = new Dictionary<string, List<FoodRecipePrototype>>();
        foreach (var recipe in _prototypeManager.EnumeratePrototypes<FoodRecipePrototype>())
        {
            map.GetOrNew(recipe.Group).Add(recipe);
        }

        _recipesByGroup = map;
        return map;
    }

    private Dictionary<string, List<TechnologyPrototype>> GetTechsByDiscipline()
    {
        if (_techsByDiscipline != null)
            return _techsByDiscipline;

        var map = new Dictionary<string, List<TechnologyPrototype>>();
        foreach (var tech in _prototypeManager.EnumeratePrototypes<TechnologyPrototype>())
        {
            map.GetOrNew(tech.Discipline.Id).Add(tech);
        }

        _techsByDiscipline = map;
        return map;
    }

    private void IndexReagentGroup(string group, List<DynamicSearchItem> output)
    {
        if (!GetReagentsByGroup().TryGetValue(group, out var reagents))
            return;

        foreach (var reagent in reagents)
        {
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
            foreach (var reaction in reactions)
            {
                var reactantParts = formattedRecipe == null ? new List<string>() : null;
                foreach (var (reactantId, reactantProto) in reaction.Reactants)
                {
                    if (!_prototypeManager.TryIndex<ReagentPrototype>(reactantId, out var reactant))
                        continue;

                    details.Append(' ');
                    details.Append(reactant.LocalizedName);

                    if (reactantParts != null)
                    {
                        reactantParts.Add(reactantProto.Catalyst
                            ? _loc.GetString("ss220-guidebook-search-reagent-catalyst", ("name", reactant.LocalizedName))
                            : $"{reactant.LocalizedName} ×{reactantProto.Amount}");
                    }
                }

                if (reactantParts != null &&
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
        if (!GetRecipesByGroup().TryGetValue(group, out var recipes))
            return;

        var solidEntries = new List<KeyValuePair<string, FixedPoint2>>();
        var reagentEntries = new List<KeyValuePair<string, FixedPoint2>>();

        foreach (var recipe in recipes)
        {
            if (!_prototypeManager.TryIndex<EntityPrototype>(recipe.Result, out var resultProto))
                continue;

            var ingredientParts = new List<string>();
            var details = new StringBuilder();
            details.Append(resultProto.Description);

            solidEntries.Clear();
            foreach (var pair in recipe.IngredientsSolids)
            {
                solidEntries.Add(pair);
            }

            solidEntries.Sort(CompareIngredientAmountsDesc);
            foreach (var (solidId, amount) in solidEntries)
            {
                if (_prototypeManager.TryIndex<EntityPrototype>(solidId, out var ingredient))
                {
                    details.Append(' ');
                    details.Append(ingredient.Name);
                    ingredientParts.Add($"{ingredient.Name} ×{amount}");
                }
            }

            reagentEntries.Clear();
            foreach (var pair in recipe.IngredientsReagents)
            {
                reagentEntries.Add(pair);
            }

            reagentEntries.Sort(CompareIngredientAmountsDesc);
            foreach (var (reagentId, amount) in reagentEntries)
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

    private static int CompareIngredientAmountsDesc(
        KeyValuePair<string, FixedPoint2> a,
        KeyValuePair<string, FixedPoint2> b)
    {
        return b.Value.CompareTo(a.Value);
    }

    private void BeginFoodProcessorIndex()
    {
        DisposeFoodProcessorEnumerator();
        _foodProcessorEnumerator = _prototypeManager.EnumeratePrototypes<EntityPrototype>().GetEnumerator();
        _foodProcessorPendingItems = new List<DynamicSearchItem>();
    }

    /// <summary>
    /// Advances food processor entity scanning in bounded chunks without LINQ allocations.
    /// Returns <c>true</c> if more entities remain to scan, <c>false</c> when finished.
    /// </summary>
    private bool StepFoodProcessorIndex(Stopwatch frameSw, double budgetMs)
    {
        var enumerator = _foodProcessorEnumerator;
        var output = _foodProcessorPendingItems;
        if (enumerator == null || output == null)
            return false;

        var compFactory = _entityManager.ComponentFactory;
        var processed = 0;

        while (enumerator.MoveNext())
        {
            var source = enumerator.Current;
            processed++;

            if (!source.Abstract &&
                source.TryGetComponent(out FoodProcessorIngredientComponent? ingredient, compFactory) &&
                _prototypeManager.TryIndex<EntityPrototype>(ingredient.Result, out var result))
            {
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

            if (processed >= FoodProcessorBatchSize)
            {
                processed = 0;
                if (frameSw.Elapsed.TotalMilliseconds >= budgetMs)
                    return true;
            }
        }

        _dynamicSourceCache[SourceKeyFoodProcessor] = output;
        DisposeFoodProcessorEnumerator();
        return false;
    }

    private void IndexTechnologyDiscipline(string disciplineId, List<DynamicSearchItem> output)
    {
        if (!GetTechsByDiscipline().TryGetValue(disciplineId, out var techs))
            return;

        var hasResearch = _systemManager.TryGetEntitySystem<ResearchSystem>(out var research);

        foreach (var tech in techs)
        {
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
}
