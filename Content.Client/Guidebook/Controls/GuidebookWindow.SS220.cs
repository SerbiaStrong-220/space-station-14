// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using System.Globalization;
using System.Linq;
using System.Numerics;
using Content.Client.SS220.Guidebook;
using Content.Client.SS220.Guidebook.Controls;
using Content.Client.UserInterface.ControlExtensions;
using Content.Client.UserInterface.Controls.FancyTree;
using Content.Client.UserInterface.Systems.Info;
using Content.Shared.CCVar;
using Content.Shared.Chemistry.Reagent;
using Content.Shared.Guidebook;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Client.ResourceManagement;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Configuration;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;
using Robust.Shared.Utility;

namespace Content.Client.Guidebook.Controls;

public sealed partial class GuidebookWindow
{
    [Dependency] private IEntityManager _entityManager = default!;
    [Dependency] private IConfigurationManager _configuration = default!;
    [Dependency] private IPrototypeManager _prototypeManager = default!;
    [Dependency] private IResourceCache _resourceCache = default!;
    [Dependency] private ILocalizationManager _loc = default!;

    public const string StyleIdentifierTreeButton = "guidebook-tree-button";

    private const int MinSearchLength = 2;
    private const int MaxDisplayedSearchResults = 50;
    private const float SearchDebounceSeconds = 0.15f;
    private const double IndexStepBudgetMs = 1.0;
    private const int TreeDepthIndent = 14;
    private const string ArrowUpTexturePath = "/Textures/SS220/Interface/Misc/up.png";
    private const string ArrowDownTexturePath = "/Textures/SS220/Interface/Misc/down.png";
    private static readonly Vector2 TreeIconSize = new(16, 16);
    private static readonly SpriteSpecifier.Rsi BeakerBaseSpecifier = new(new("Objects/Specific/Chemistry/beaker.rsi"), "beaker");
    private static readonly SpriteSpecifier.Rsi BeakerFillSpecifier = new(new("Objects/Specific/Chemistry/beaker.rsi"), "beaker5");

    private GuidebookSearchIndex? _searchIndex;
    private readonly Stack<ProtoId<GuideEntryPrototype>> _backHistory = new();
    private readonly Stack<ProtoId<GuideEntryPrototype>> _forwardHistory = new();
    private readonly Dictionary<ProtoId<GuideEntryPrototype>, string> _entryBreadcrumbs = new();

    private ProtoId<GuideEntryPrototype>? _currentDisplayedEntry;
    private bool _suppressHistoryPush;
    private bool _suppressSelectionShow;

    private bool _expandToggleDirty;
    private bool? _lastAnyExpanded;
    private CultureInfo? _lastExpandButtonCulture;

    private bool _searchDirty;
    private float _searchDebounceRemaining;
    private bool _userWantsSearchResults;
    private bool _indexingInProgress;
    private bool _pendingAllowShortQuery;
    private string _activeSearchQuery = string.Empty;
    private string? _pendingFilterHint;
    private string? _pendingFallbackFilterName;
    private bool _openedFromSearch;

    public void SetSearchIndex(GuidebookSearchIndex index)
    {
        _searchIndex = index;
    }

    private void InitializeSS220()
    {
        Tree.DrawLines = false;
        Tree.ShowLeafFoldIcon = false;
        Tree.OnItemExpandedChanged += _ => _expandToggleDirty = true;

        NavBackButton.OnPressed += _ => NavigateBack();
        NavForwardButton.OnPressed += _ => NavigateForward();
        NavHomeButton.OnPressed += _ => NavigateHome();
        ToggleExpandButton.OnPressed += _ => ToggleTreeExpansion();
        HomeButton.OnPressed += _ => NavigateToRulesRoot();

        GlobalSearchBar.OnTextChanged += OnGlobalSearchTextChanged;
        GlobalSearchBar.OnTextEntered += OnGlobalSearchTextEntered;
        ClearGlobalSearchButton.OnPressed += _ => ClearGlobalSearch();
        BackToSearchButton.OnPressed += _ => ReturnToSearchResults();

        UpdateNavigationButtons();
        UpdateExpandToggleButton();
    }

    private void ApplyEntryIconSS220(TreeItem item, GuideEntry entry)
    {
        var depth = GetTreeItemDepth(item);
        var isRoot = depth == 0;

        item.Padding.MinWidth = 0;
        item.Button.StyleIdentifier = StyleIdentifierTreeButton;
        item.Button.Margin = new Thickness(depth * TreeDepthIndent + 2, 2, 4, 2);
        item.Button.MinHeight = isRoot ? 32 : 28;
        item.Button.OnPressed += _ => OnTreeItemPressedSS220(entry);

        item.FoldIcon.VerticalAlignment = VAlignment.Center;
        item.Label.VerticalAlignment = VAlignment.Center;
        item.Label.Margin = new Thickness(4, 0, 4, 0);
        if (isRoot)
            item.Label.StyleClasses.Add("LabelKeyText");

        var texture = ResolveEntryIcon(entry);
        if (texture == null)
        {
            item.Icon.Texture = null;
            item.Icon.Visible = false;
            return;
        }

        item.Icon.Texture = texture;
        item.Icon.SetSize = TreeIconSize;
        item.Icon.Stretch = TextureRect.StretchMode.KeepAspectCentered;
        item.Icon.CanShrink = true;
        item.Icon.VerticalExpand = false;
        item.Icon.VerticalAlignment = VAlignment.Center;
        item.Icon.Margin = new Thickness(4, 0, 4, 0);
        item.Icon.Visible = true;
    }

    private void OnTreeItemPressedSS220(GuideEntry entry)
    {
        if (Tree.SelectedItem?.Metadata is GuideEntry selected &&
            selected.Id == entry.Id &&
            (_currentDisplayedEntry != entry.Id || SearchResultsPanel.Visible))
        {
            ShowGuide(entry);
        }
    }

    private static int GetTreeItemDepth(TreeItem item)
    {
        var depth = 0;
        var parent = item.Parent;
        while (parent != null)
        {
            if (parent is TreeItem)
                depth++;

            parent = parent.Parent;
        }

        return depth;
    }

    private Texture? ResolveEntryIcon(GuideEntry entry)
    {
        if (entry.Icon == null)
            return null;

        return _entityManager.System<SpriteSystem>().Frame0(entry.Icon);
    }

    private void OnGuidesUpdatedSS220()
    {
        _backHistory.Clear();
        _forwardHistory.Clear();
        _currentDisplayedEntry = null;
        _indexingInProgress = false;
        _searchIndex?.InvalidateStructureCache();

        _expandToggleDirty = true;
        _lastAnyExpanded = null;

        RebuildBreadcrumbs();
        ClearGlobalSearch();
        UpdateNavigationButtons();
    }

    private void SelectEntryWithoutHistorySS220(GuideEntry entry)
    {
        _suppressHistoryPush = true;
        try
        {
            SelectEntry(entry);
        }
        finally
        {
            _suppressHistoryPush = false;
            UpdateNavigationButtons();
        }
    }

    private void OnBeforeEntryShownSS220(GuideEntry entry)
    {
        if (!_suppressHistoryPush &&
            _currentDisplayedEntry != null &&
            _currentDisplayedEntry.Value != entry.Id)
        {
            _backHistory.Push(_currentDisplayedEntry.Value);
            _forwardHistory.Clear();
        }

        _currentDisplayedEntry = entry.Id;

        if (!_openedFromSearch)
        {
            _userWantsSearchResults = false;
            _searchDirty = false;
            HideSearchResultsView();
            SearchReturnContainer.Visible = false;
        }
    }

    private void OnAfterGuideShownSS220(GuideEntry entry)
    {
        ReturnContainer.Visible = entry.RuleEntry;

        if (_pendingFilterHint != null)
        {
            var hint = _pendingFilterHint;
            var fallbackName = _pendingFallbackFilterName;
            _pendingFilterHint = null;
            _pendingFallbackFilterName = null;

            if (entry.FilterEnabled)
            {
                SearchBar.Text = hint;
                var visibleCount = ApplyLocalFilter(hint);
                if (visibleCount == 0 &&
                    !string.IsNullOrEmpty(fallbackName) &&
                    !fallbackName.Equals(hint, StringComparison.OrdinalIgnoreCase))
                {
                    SearchBar.Text = fallbackName;
                    ApplyLocalFilter(fallbackName);
                }
            }
        }

        UpdateNavigationButtons();
    }

    private void HandleFilterSS220()
    {
        ApplyLocalFilter(SearchBar.Text);
    }

    private int ApplyLocalFilter(string rawQuery)
    {
        if (_currentDisplayedEntry == null ||
            !_entries.TryGetValue(_currentDisplayedEntry.Value, out var entry) ||
            !entry.FilterEnabled)
        {
            return 0;
        }

        var foundElements = EntryContainer.GetSearchableControls();
        var query = rawQuery.Trim();
        var tokens = query.Length == 0
            ? Array.Empty<string>()
            : query.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

        var visibleCount = 0;
        foreach (var element in foundElements)
        {
            var matched = tokens.Length == 0 || MatchesAllTokens(element, tokens);
            if (element is Control control)
                control.Visible = matched;
            else
                element.SetHiddenState(matched, string.Empty);

            if (matched)
                visibleCount++;
        }

        return visibleCount;
    }

    private static bool MatchesAllTokens(ISearchableControl element, string[] tokens)
    {
        foreach (var token in tokens)
        {
            if (!element.CheckMatchesSearch(token))
                return false;
        }

        return true;
    }

    protected override void FrameUpdate(FrameEventArgs args)
    {
        base.FrameUpdate(args);

        if (_expandToggleDirty)
        {
            _expandToggleDirty = false;
            UpdateExpandToggleButton();
        }

        if (!IsOpen)
            return;

        if (_indexingInProgress && _searchIndex != null)
        {
            if (_searchIndex.StepBuildIndex(IndexStepBudgetMs))
                return;

            _indexingInProgress = false;

            if (_userWantsSearchResults && !string.IsNullOrWhiteSpace(GlobalSearchBar.Text))
            {
                _searchDirty = false;
                ExecuteGlobalSearch(GlobalSearchBar.Text, _pendingAllowShortQuery);
            }

            return;
        }

        if (!_searchDirty)
            return;

        _searchDebounceRemaining -= args.DeltaSeconds;
        if (_searchDebounceRemaining > 0f)
            return;

        _searchDirty = false;
        if (_userWantsSearchResults)
            ExecuteGlobalSearch(GlobalSearchBar.Text, allowShortQuery: false);
    }

    private void OnGlobalSearchTextChanged(LineEdit.LineEditEventArgs args)
    {
        var hasText = !string.IsNullOrWhiteSpace(args.Text);
        ClearGlobalSearchButton.Visible = hasText;

        if (!hasText)
        {
            _userWantsSearchResults = false;
            _searchDirty = false;
            _activeSearchQuery = string.Empty;
            HideSearchResultsView();
            SearchReturnContainer.Visible = false;
            return;
        }

        _userWantsSearchResults = true;
        _searchDirty = true;
        _searchDebounceRemaining = SearchDebounceSeconds;
    }

    private void OnGlobalSearchTextEntered(LineEdit.LineEditEventArgs args)
    {
        _searchDirty = false;
        _userWantsSearchResults = !string.IsNullOrWhiteSpace(args.Text);
        ExecuteGlobalSearch(args.Text, allowShortQuery: true);
    }

    private void ExecuteGlobalSearch(string rawQuery, bool allowShortQuery)
    {
        var query = rawQuery.Trim();
        _activeSearchQuery = query;
        ClearGlobalSearchButton.Visible = query.Length > 0;

        if (query.Length == 0)
        {
            _userWantsSearchResults = false;
            _searchDirty = false;
            HideSearchResultsView();
            SearchReturnContainer.Visible = false;
            return;
        }

        SearchResultsContainer.RemoveAllChildren();
        ShowSearchResultsView();

        if (!allowShortQuery && query.Length < MinSearchLength)
        {
            SearchResultsHeader.Text = Loc.GetString("ss220-guidebook-search-min-length");
            return;
        }

        _searchIndex ??= new GuidebookSearchIndex();
        var activeCoreRuleId = UserInterfaceManager.GetUIController<InfoUIController>().GetCoreRuleEntry().Id;

        if (!_searchIndex.PrepareIndexing(_entries, activeCoreRuleId))
        {
            _indexingInProgress = true;
            _pendingAllowShortQuery = allowShortQuery;
            SearchResultsHeader.Text = Loc.GetString("ss220-guidebook-search-indexing");
            return;
        }

        _indexingInProgress = false;
        var results = _searchIndex.Search(query, _entries, _entryBreadcrumbs, activeCoreRuleId);

        if (results.Count == 0)
        {
            SearchResultsHeader.Text = Loc.GetString("ss220-guidebook-search-no-results", ("query", query));
            return;
        }

        var shownCount = Math.Min(results.Count, MaxDisplayedSearchResults);
        SearchResultsHeader.Text = results.Count > MaxDisplayedSearchResults
            ? Loc.GetString("ss220-guidebook-search-results-count-limited", ("shown", shownCount), ("count", results.Count))
            : Loc.GetString("ss220-guidebook-search-results-count", ("count", results.Count));

        for (var i = 0; i < shownCount; i++)
        {
            var result = results[i];
            var icon = _entries.TryGetValue(result.EntryId, out var entry)
                ? ResolveEntryIcon(entry)
                : null;

            var card = new GuidebookSearchResultItem();
            card.SetData(result.Title, result.Breadcrumb, result.SnippetMarkup, icon, result.PreviewEntity);
            if (result.PreviewReagent is { } reagentId &&
                TryResolveReagentPreview(reagentId, out var baseTex, out var fillTex, out var fillColor))
            {
                card.SetReagentPreview(baseTex, fillTex, fillColor);
            }

            card.OnPressed += _ => OpenSearchResult(result);
            SearchResultsContainer.AddChild(card);
        }

        SearchResultsScroll.SetScrollValue(default);
    }

    private bool TryResolveReagentPreview(
        ProtoId<ReagentPrototype> reagentId,
        out Texture baseTexture,
        out Texture? fillTexture,
        out Color fillColor)
    {
        baseTexture = default!;
        fillTexture = null;
        fillColor = Color.White;

        if (!_prototypeManager.TryIndex(reagentId, out var reagent))
            return false;

        var spriteSystem = _entityManager.System<SpriteSystem>();

        if (reagent.MetamorphicSprite is SpriteSpecifier.Rsi rsiSpec &&
            _resourceCache.TryGetResource<RSIResource>(SpriteSystem.TextureRoot / rsiSpec.RsiPath, out var rsiRes) &&
            rsiRes.RSI.TryGetState(rsiSpec.RsiState, out var baseState))
        {
            baseTexture = baseState.Frame0;

            if (!string.IsNullOrEmpty(reagent.MetamorphicFillBaseName) && reagent.MetamorphicMaxFillLevels > 0)
            {
                var fillStateName = $"{reagent.MetamorphicFillBaseName}{reagent.MetamorphicMaxFillLevels}";
                if (rsiRes.RSI.TryGetState(fillStateName, out var fillState))
                {
                    fillTexture = fillState.Frame0;
                    fillColor = reagent.MetamorphicChangeColor ? reagent.SubstanceColor : Color.White;
                }
            }

            return true;
        }

        if (reagent.MetamorphicSprite != null)
        {
            baseTexture = spriteSystem.Frame0(reagent.MetamorphicSprite);
            return true;
        }

        baseTexture = spriteSystem.Frame0(BeakerBaseSpecifier);
        fillTexture = spriteSystem.Frame0(BeakerFillSpecifier);
        fillColor = reagent.SubstanceColor;
        return true;
    }

    private void OpenSearchResult(GuidebookSearchResult result)
    {
        if (!_entries.TryGetValue(result.EntryId, out var entry))
            return;

        _searchDirty = false;
        _userWantsSearchResults = false;
        _openedFromSearch = true;
        _pendingFilterHint = result.FilterHint;
        _pendingFallbackFilterName = result.MatchedItemName;

        try
        {
            HideSearchResultsView();
            SelectEntry(entry);

            if (!string.IsNullOrEmpty(_activeSearchQuery))
            {
                BackToSearchButton.Text = Loc.GetString(
                    "ss220-guidebook-search-back-to-results",
                    ("query", _activeSearchQuery));
                SearchReturnContainer.Visible = true;
            }
        }
        finally
        {
            _openedFromSearch = false;
            _pendingFilterHint = null;
            _pendingFallbackFilterName = null;
        }
    }

    private void ReturnToSearchResults()
    {
        if (string.IsNullOrWhiteSpace(_activeSearchQuery))
        {
            SearchReturnContainer.Visible = false;
            return;
        }

        _userWantsSearchResults = true;
        SearchReturnContainer.Visible = false;
        ShowSearchResultsView();
    }

    private void ClearGlobalSearch()
    {
        _userWantsSearchResults = false;
        _searchDirty = false;
        _activeSearchQuery = string.Empty;
        GlobalSearchBar.Text = string.Empty;
        ClearGlobalSearchButton.Visible = false;
        SearchResultsContainer.RemoveAllChildren();
        HideSearchResultsView();
        SearchReturnContainer.Visible = false;
    }

    private void ShowSearchResultsView()
    {
        SearchResultsPanel.Visible = true;
        Scroll.Visible = false;
        SearchContainer.Visible = false;
        SearchReturnContainer.Visible = false;
    }

    private void HideSearchResultsView()
    {
        SearchResultsPanel.Visible = false;
        Scroll.Visible = true;

        if (_currentDisplayedEntry != null &&
            _entries.TryGetValue(_currentDisplayedEntry.Value, out var entry))
        {
            SearchContainer.Visible = entry.FilterEnabled;
        }
    }

    private void NavigateBack()
    {
        if (_backHistory.Count == 0)
            return;

        var target = _backHistory.Pop();
        if (_currentDisplayedEntry != null)
            _forwardHistory.Push(_currentDisplayedEntry.Value);

        NavigateToWithoutHistory(target);
    }

    private void NavigateForward()
    {
        if (_forwardHistory.Count == 0)
            return;

        var target = _forwardHistory.Pop();
        if (_currentDisplayedEntry != null)
            _backHistory.Push(_currentDisplayedEntry.Value);

        NavigateToWithoutHistory(target);
    }

    private void NavigateHome()
    {
        ClearGlobalSearch();

        ProtoId<GuideEntryPrototype> defaultId = _configuration.GetCVar(CCVars.DefaultGuide);
        if (_entries.TryGetValue(defaultId, out var defaultEntry))
        {
            SelectEntry(defaultEntry);
            return;
        }

        if (Tree.Items.FirstOrDefault()?.Metadata is GuideEntry firstEntry)
            SelectEntry(firstEntry);
    }

    private void NavigateToRulesRoot()
    {
        var coreRuleId = UserInterfaceManager.GetUIController<InfoUIController>().GetCoreRuleEntry().Id;
        if (_entries.TryGetValue(coreRuleId, out var coreRuleEntry))
            SelectEntry(coreRuleEntry);
    }

    private void NavigateToWithoutHistory(ProtoId<GuideEntryPrototype> id)
    {
        if (!_entries.TryGetValue(id, out var entry))
        {
            UpdateNavigationButtons();
            return;
        }

        _userWantsSearchResults = false;
        _searchDirty = false;
        _suppressHistoryPush = true;
        try
        {
            HideSearchResultsView();
            SearchReturnContainer.Visible = false;
            SelectEntry(entry);
        }
        finally
        {
            _suppressHistoryPush = false;
            UpdateNavigationButtons();
        }
    }

    private void SelectEntry(GuideEntry entry)
    {
        if (Tree.TryGetIndexFromMetadata(entry, out var index))
        {
            Tree.ExpandParentEntries(index.Value);
            if (Tree.SelectedIndex == index)
                ShowGuide(entry);
            else
                Tree.SetSelectedIndex(index);

            return;
        }

        if (entry.RuleEntry)
        {
            var coreRuleId = UserInterfaceManager.GetUIController<InfoUIController>().GetCoreRuleEntry().Id;
            if (_entries.TryGetValue(coreRuleId, out var coreRuleEntry) &&
                Tree.TryGetIndexFromMetadata(coreRuleEntry, out var coreIndex))
            {
                _suppressSelectionShow = true;
                try
                {
                    Tree.ExpandParentEntries(coreIndex.Value);
                    Tree.SetSelectedIndex(coreIndex);
                }
                finally
                {
                    _suppressSelectionShow = false;
                }
            }
        }
        else
        {
            _suppressSelectionShow = true;
            try
            {
                Tree.SetSelectedIndex(null);
            }
            finally
            {
                _suppressSelectionShow = false;
            }
        }

        ShowGuide(entry);
    }

    private bool HasAnyExpandedSection()
    {
        foreach (var item in Tree.Items)
        {
            if (item.Body.ChildCount > 0 && item.Expanded)
                return true;
        }

        return false;
    }

    private void ToggleTreeExpansion()
    {
        if (HasAnyExpandedSection())
            Tree.SetAllExpanded(false);
        else
            Tree.SetAllExpanded(true);

        _expandToggleDirty = true;
    }

    private void UpdateExpandToggleButton()
    {
        if (_lastExpandButtonCulture != _loc.DefaultCulture)
        {
            _lastAnyExpanded = null;
            _lastExpandButtonCulture = _loc.DefaultCulture;
        }

        var anyExpanded = HasAnyExpandedSection();
        if (_lastAnyExpanded == anyExpanded)
            return;

        _lastAnyExpanded = anyExpanded;
        ToggleExpandTopArrow.TexturePath = anyExpanded ? ArrowDownTexturePath : ArrowUpTexturePath;
        ToggleExpandBottomArrow.TexturePath = anyExpanded ? ArrowUpTexturePath : ArrowDownTexturePath;
        ToggleExpandLabel.Text = Loc.GetString(anyExpanded
            ? "ss220-guidebook-nav-collapse-all-button"
            : "ss220-guidebook-nav-expand-all-button");
        ToggleExpandButton.ToolTip = Loc.GetString(anyExpanded
            ? "ss220-guidebook-nav-collapse-all-tooltip"
            : "ss220-guidebook-nav-expand-all-tooltip");
    }

    private void UpdateNavigationButtons()
    {
        NavBackButton.Disabled = _backHistory.Count == 0;
        NavForwardButton.Disabled = _forwardHistory.Count == 0;
        NavHomeButton.Disabled = _entries.Count == 0;
    }

    private void RebuildBreadcrumbs()
    {
        _entryBreadcrumbs.Clear();

        foreach (var child in Tree.Body.Children)
        {
            if (child is TreeItem rootItem)
                PopulateBreadcrumbs(rootItem, string.Empty);
        }
    }

    private void PopulateBreadcrumbs(TreeItem item, string parentPath)
    {
        if (item.Metadata is not GuideEntry entry)
            return;

        if (!string.IsNullOrEmpty(parentPath))
            _entryBreadcrumbs[entry.Id] = parentPath;

        var title = Loc.GetString(entry.Name);
        var currentPath = string.IsNullOrEmpty(parentPath)
            ? title
            : $"{parentPath} › {title}";

        foreach (var child in item.Body.Children)
        {
            if (child is TreeItem childItem)
                PopulateBreadcrumbs(childItem, currentPath);
        }

        // Also map rule child entries that are linked from a rule root rather than added to FancyTree.
        if (entry.RuleEntry)
            PopulateRuleChildBreadcrumbs(entry, currentPath);
    }

    private void PopulateRuleChildBreadcrumbs(GuideEntry parent, string parentPath)
    {
        foreach (var childId in parent.Children)
        {
            if (_entryBreadcrumbs.ContainsKey(childId) || !_entries.TryGetValue(childId, out var childEntry))
                continue;

            _entryBreadcrumbs[childId] = parentPath;
            var childPath = $"{parentPath} › {Loc.GetString(childEntry.Name)}";
            PopulateRuleChildBreadcrumbs(childEntry, childPath);
        }
    }
}
