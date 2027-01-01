// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using System.Diagnostics;
using System.Globalization;
using Content.Client.Chemistry.EntitySystems;
using Content.Shared.Chemistry.Reaction;
using Content.Shared.Chemistry.Reagent;
using Content.Shared.Guidebook;
using Content.Shared.Kitchen;
using Content.Shared.Research.Prototypes;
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
    ProtoId<ReagentPrototype>? PreviewReagent = null,
    string? MatchedItemName = null);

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
    [Dependency] private ILogManager _logManager = default!;

    private const int FoodProcessorBatchSize = 64;

    private readonly ISawmill _sawmill;

    // Persistent content caches (preserved across re-opening the same or subset guidebooks).
    private readonly Dictionary<ProtoId<GuideEntryPrototype>, IndexedGuideEntry> _cache = new();
    private readonly Dictionary<string, List<DynamicSearchItem>> _dynamicSourceCache = new();

    // Single-pass O(N) prototype grouping caches.
    private Dictionary<string, List<ReactionPrototype>>? _reactionsByProduct;
    private Dictionary<string, List<ReagentPrototype>>? _reagentsByGroup;
    private Dictionary<string, List<FoodRecipePrototype>>? _recipesByGroup;
    private Dictionary<string, List<TechnologyPrototype>>? _techsByDiscipline;

    // Structure caches for the currently loaded guidebook entry set (cleared on OnGuidesUpdated).
    private readonly HashSet<ProtoId<GuideEntryPrototype>> _allowedRuleEntriesCache = new();
    private readonly Dictionary<ProtoId<GuideEntryPrototype>, HashSet<string>> _descendantSourcesCache = new();
    private bool _structureBuilt;

    // Incremental indexing state.
    private readonly Queue<(ProtoId<GuideEntryPrototype> Id, GuideEntry Entry)> _pendingXmlEntries = new();
    private readonly Queue<string> _pendingDynamicSources = new();
    private IReadOnlyDictionary<ProtoId<GuideEntryPrototype>, GuideEntry>? _pendingAvailableEntries;
    private ProtoId<GuideEntryPrototype> _pendingActiveCoreRuleId;
    private IEnumerator<EntityPrototype>? _foodProcessorEnumerator;
    private List<DynamicSearchItem>? _foodProcessorPendingItems;
    private bool _indexingCompletedForCurrentStructure;
    private Stopwatch? _coldIndexStopwatch;

    // Locale and chemistry registry invalidation tracking (WeakReference avoids retaining unloaded systems).
    private CultureInfo? _indexedCulture;
    private bool _hadChemSystem;
    private WeakReference<ChemistryGuideDataSystem>? _indexedChemSystem;
    private int _indexedRegistryVersion = -1;
    private bool _subscribed;

    public GuidebookSearchIndex()
    {
        IoCManager.InjectDependencies(this);
        _sawmill = _logManager.GetSawmill("guidebook.search");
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

    /// <summary>
    /// Clears all cached XML text, dynamic sources, prototype groupings, and structure caches.
    /// </summary>
    public void Invalidate()
    {
        _cache.Clear();
        _dynamicSourceCache.Clear();
        _reactionsByProduct = null;
        _reagentsByGroup = null;
        _recipesByGroup = null;
        _techsByDiscipline = null;
        _indexedCulture = null;
        InvalidateStructureCache();
    }

    /// <summary>
    /// Clears structure caches and any in-progress incremental indexing when the loaded guidebook set changes.
    /// Cached XML entries and dynamic sources are preserved to avoid redundant re-indexing.
    /// </summary>
    public void InvalidateStructureCache()
    {
        _allowedRuleEntriesCache.Clear();
        _descendantSourcesCache.Clear();
        _structureBuilt = false;
        ResetIndexingProgress();
    }

    private void ResetIndexingProgress()
    {
        _pendingXmlEntries.Clear();
        _pendingDynamicSources.Clear();
        _pendingAvailableEntries = null;
        _indexingCompletedForCurrentStructure = false;
        _coldIndexStopwatch = null;
        DisposeFoodProcessorEnumerator();
    }

    private void DisposeFoodProcessorEnumerator()
    {
        _foodProcessorEnumerator?.Dispose();
        _foodProcessorEnumerator = null;
        _foodProcessorPendingItems = null;
    }

    private void EnsureLocaleAndChemistryFresh()
    {
        if (_indexedCulture != _loc.DefaultCulture)
        {
            Invalidate();
            _indexedCulture = _loc.DefaultCulture;
        }

        SyncChemistryRegistryVersion();
    }

    private void SyncChemistryRegistryVersion()
    {
        var hasChemSystem = _systemManager.TryGetEntitySystem<ChemistryGuideDataSystem>(out var chemData);
        var changed = false;

        if (!_hadChemSystem && hasChemSystem)
        {
            changed = true;
        }
        else if (_hadChemSystem && !hasChemSystem)
        {
            changed = true;
        }
        else if (hasChemSystem)
        {
            if (_indexedChemSystem == null ||
                !_indexedChemSystem.TryGetTarget(out var prevSystem) ||
                !ReferenceEquals(prevSystem, chemData) ||
                _indexedRegistryVersion != chemData!.RegistryVersion)
            {
                changed = true;
            }
        }

        if (!changed)
            return;

        _hadChemSystem = hasChemSystem;
        _indexedChemSystem = hasChemSystem ? new WeakReference<ChemistryGuideDataSystem>(chemData!) : null;
        _indexedRegistryVersion = hasChemSystem ? chemData!.RegistryVersion : -1;

        InvalidateReagentSources();
    }

    private void InvalidateReagentSources()
    {
        List<string>? toRemove = null;
        foreach (var key in _dynamicSourceCache.Keys)
        {
            if (!key.StartsWith(SourcePrefixReagentGroup, StringComparison.Ordinal) &&
                !key.StartsWith(SourcePrefixReagent, StringComparison.Ordinal))
            {
                continue;
            }

            toRemove ??= new List<string>();
            toRemove.Add(key);
        }

        if (toRemove != null)
        {
            foreach (var key in toRemove)
            {
                _dynamicSourceCache.Remove(key);
            }
        }

        ResetIndexingProgress();
    }

    /// <summary>
    /// Prepares incremental indexing for the currently active guidebook set.
    /// Returns <c>true</c> if all required XML entries and uncovered dynamic sources are already cached
    /// and search can run immediately without showing an indexing indicator.
    /// </summary>
    public bool PrepareIndexing(
        IReadOnlyDictionary<ProtoId<GuideEntryPrototype>, GuideEntry> availableEntries,
        ProtoId<GuideEntryPrototype> activeCoreRuleId)
    {
        EnsureLocaleAndChemistryFresh();

        if (_indexingCompletedForCurrentStructure &&
            _structureBuilt &&
            _pendingActiveCoreRuleId == activeCoreRuleId)
        {
            return true;
        }

        ResetIndexingProgress();
        _pendingAvailableEntries = availableEntries;
        _pendingActiveCoreRuleId = activeCoreRuleId;

        if (!_structureBuilt)
        {
            _allowedRuleEntriesCache.Clear();
            CollectAllowedRuleEntries(activeCoreRuleId, availableEntries, _allowedRuleEntriesCache);
        }

        foreach (var (id, entry) in availableEntries)
        {
            if (entry.RuleEntry && !_allowedRuleEntriesCache.Contains(id))
                continue;

            if (!_cache.ContainsKey(id))
                _pendingXmlEntries.Enqueue((id, entry));
        }

        if (_pendingXmlEntries.Count == 0)
        {
            BuildStructureAndEnqueueDynamicSources(availableEntries);
            if (_pendingDynamicSources.Count == 0)
            {
                _indexingCompletedForCurrentStructure = true;
                return true;
            }
        }

        _coldIndexStopwatch = Stopwatch.StartNew();
        return false;
    }

    /// <summary>
    /// Advances incremental indexing within the target <paramref name="budgetMs"/> frame budget.
    /// Returns <c>true</c> while more work remains, or <c>false</c> when indexing is complete.
    /// </summary>
    public bool StepBuildIndex(double budgetMs = 1.0)
    {
        EnsureLocaleAndChemistryFresh();

        if (_indexingCompletedForCurrentStructure)
            return false;

        var availableEntries = _pendingAvailableEntries;
        if (availableEntries == null)
            return false;

        var frameSw = Stopwatch.StartNew();

        while (_pendingXmlEntries.Count > 0 && frameSw.Elapsed.TotalMilliseconds < budgetMs)
        {
            var (id, entry) = _pendingXmlEntries.Dequeue();
            if (!_cache.ContainsKey(id))
                GetOrBuildEntry(id, entry);
        }

        if (_pendingXmlEntries.Count > 0)
            return true;

        if (!_structureBuilt)
        {
            BuildStructureAndEnqueueDynamicSources(availableEntries);
            if (frameSw.Elapsed.TotalMilliseconds >= budgetMs && _pendingDynamicSources.Count > 0)
                return true;
        }

        while ((_foodProcessorEnumerator != null || _pendingDynamicSources.Count > 0) &&
               frameSw.Elapsed.TotalMilliseconds < budgetMs)
        {
            if (_foodProcessorEnumerator != null)
            {
                if (StepFoodProcessorIndex(frameSw, budgetMs))
                    return true;

                continue;
            }

            var sourceKey = _pendingDynamicSources.Dequeue();
            if (_dynamicSourceCache.ContainsKey(sourceKey))
                continue;

            if (sourceKey == SourceKeyFoodProcessor)
            {
                BeginFoodProcessorIndex();
                if (StepFoodProcessorIndex(frameSw, budgetMs))
                    return true;
            }
            else
            {
                GetOrBuildDynamicSource(sourceKey);
            }
        }

        if (_foodProcessorEnumerator != null || _pendingDynamicSources.Count > 0)
            return true;

        _indexingCompletedForCurrentStructure = true;
        if (_coldIndexStopwatch != null)
        {
            _coldIndexStopwatch.Stop();
            _sawmill.Debug($"Guidebook search index built in {_coldIndexStopwatch.Elapsed.TotalMilliseconds:F2} ms.");
            _coldIndexStopwatch = null;
        }

        return false;
    }

    private void BuildStructureAndEnqueueDynamicSources(
        IReadOnlyDictionary<ProtoId<GuideEntryPrototype>, GuideEntry> availableEntries)
    {
        _descendantSourcesCache.Clear();
        var visiting = new HashSet<ProtoId<GuideEntryPrototype>>();

        foreach (var (id, entry) in availableEntries)
        {
            if (entry.RuleEntry && !_allowedRuleEntriesCache.Contains(id))
                continue;

            GetDescendantDynamicSources(id, availableEntries, visiting);
        }

        _structureBuilt = true;

        var queuedSources = new HashSet<string>();
        foreach (var (id, entry) in availableEntries)
        {
            if (entry.RuleEntry && !_allowedRuleEntriesCache.Contains(id))
                continue;

            if (!_cache.TryGetValue(id, out var indexed))
                continue;

            var covered = _descendantSourcesCache.GetValueOrDefault(id);
            foreach (var sourceKey in indexed.DynamicSourceKeys)
            {
                if (covered != null && covered.Contains(sourceKey))
                    continue;

                if (!_dynamicSourceCache.ContainsKey(sourceKey) && queuedSources.Add(sourceKey))
                    _pendingDynamicSources.Enqueue(sourceKey);
            }
        }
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

        if (!PrepareIndexing(availableEntries, activeCoreRuleId))
        {
            while (StepBuildIndex(double.PositiveInfinity))
            {
            }
        }

        var tokens = query.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (tokens.Length == 0)
            return results;

        Array.Sort(tokens, CompareTokensByLengthDesc);

        var searchSw = Stopwatch.StartNew();
        var bestByTextPath = new Dictionary<ResPath, GuidebookSearchResult>();

        foreach (var (id, entry) in availableEntries)
        {
            if (entry.RuleEntry && !_allowedRuleEntriesCache.Contains(id))
                continue;

            var indexed = GetOrBuildEntry(id, entry);
            var coveredByDescendants = _descendantSourcesCache.GetValueOrDefault(id);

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

        searchSw.Stop();
        _sawmill.Debug($"Guidebook search '{query}' returned {results.Count} results in {searchSw.Elapsed.TotalMilliseconds:F2} ms.");

        return results;
    }

    private HashSet<string> GetDescendantDynamicSources(
        ProtoId<GuideEntryPrototype> id,
        IReadOnlyDictionary<ProtoId<GuideEntryPrototype>, GuideEntry> availableEntries,
        HashSet<ProtoId<GuideEntryPrototype>> visiting)
    {
        if (_descendantSourcesCache.TryGetValue(id, out var cached))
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

                if (childEntry.RuleEntry && !_allowedRuleEntriesCache.Contains(childId))
                    continue;

                var childIndexed = GetOrBuildEntry(childId, childEntry);
                foreach (var sourceKey in childIndexed.DynamicSourceKeys)
                {
                    sources.Add(sourceKey);
                }

                var childDescendantSources = GetDescendantDynamicSources(childId, availableEntries, visiting);
                sources.UnionWith(childDescendantSources);
            }
        }

        visiting.Remove(id);
        _descendantSourcesCache[id] = sources;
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

    private static int CompareTokensByLengthDesc(string a, string b)
    {
        return b.Length.CompareTo(a.Length);
    }

    private static bool IsBetterDuplicate(GuidebookSearchResult candidate, GuidebookSearchResult existing)
    {
        if (candidate.Score != existing.Score)
            return candidate.Score > existing.Score;

        return candidate.Breadcrumb.Length > existing.Breadcrumb.Length;
    }

    private static int CompareResults(GuidebookSearchResult a, GuidebookSearchResult b)
    {
        var scoreCompare = b.Score.CompareTo(a.Score);
        if (scoreCompare != 0)
            return scoreCompare;

        return string.Compare(a.Title, b.Title, StringComparison.CurrentCultureIgnoreCase);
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
