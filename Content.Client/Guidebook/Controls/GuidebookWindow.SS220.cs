// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using System.Linq;
using System.Numerics;
using Content.Client.SS220.Guidebook;
using Content.Client.SS220.Guidebook.Controls;
using Content.Client.UserInterface.Controls.FancyTree;
using Content.Client.UserInterface.Systems.Info;
using Content.Shared.CCVar;
using Content.Shared.Chemistry.Reagent;
using Content.Shared.Guidebook;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Client.ResourceManagement;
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

    public const string StyleIdentifierTreeButton = "guidebook-tree-button";

    private const int MinSearchLength = 2;
    private const int MaxDisplayedSearchResults = 50;
    private const float SearchDebounceSeconds = 0.15f;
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

    private bool _searchDirty;
    private float _searchDebounceRemaining;
    private string _activeSearchQuery = string.Empty;
    private string? _pendingFilterHint;
    private bool _openedFromSearch;

    public void SetSearchIndex(GuidebookSearchIndex index)
    {
        _searchIndex = index;
    }

    private void InitializeSS220()
    {
        Tree.DrawLines = false;
        Tree.ShowLeafFoldIcon = false;
        Tree.OnItemExpandedChanged += _ => UpdateExpandToggleButton();

        NavBackButton.OnPressed += _ => NavigateBack();
        NavForwardButton.OnPressed += _ => NavigateForward();
        NavHomeButton.OnPressed += _ => NavigateHome();
        ToggleExpandButton.OnPressed += _ => ToggleTreeExpansion();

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
        _currentDisplayedEntry = Tree.SelectedItem?.Metadata is GuideEntry selectedEntry
            ? selectedEntry.Id
            : null;
        UpdateExpandToggleButton();

        RebuildBreadcrumbs();
        ClearGlobalSearch();
        UpdateNavigationButtons();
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
            HideSearchResultsView();
            SearchReturnContainer.Visible = false;
        }

        UpdateNavigationButtons();
    }

    private void OnAfterGuideShownSS220(GuideEntry entry)
    {
        if (!_suppressHistoryPush &&
            _currentDisplayedEntry != null &&
            _currentDisplayedEntry.Value != entry.Id)
        {
            _backHistory.Push(_currentDisplayedEntry.Value);
            _forwardHistory.Clear();
        }

        _currentDisplayedEntry = entry.Id;

        if (_pendingFilterHint != null)
        {
            var hint = _pendingFilterHint;
            _pendingFilterHint = null;

            if (entry.FilterEnabled)
            {
                SearchBar.Text = hint;
                HandleFilter();
            }
        }

        UpdateNavigationButtons();
    }

    protected override void FrameUpdate(FrameEventArgs args)
    {
        base.FrameUpdate(args);

        if (!_searchDirty)
            return;

        _searchDebounceRemaining -= args.DeltaSeconds;
        if (_searchDebounceRemaining > 0f)
            return;

        _searchDirty = false;
        ExecuteGlobalSearch(GlobalSearchBar.Text, allowShortQuery: false);
    }

    private void OnGlobalSearchTextChanged(LineEdit.LineEditEventArgs args)
    {
        var hasText = !string.IsNullOrWhiteSpace(args.Text);
        ClearGlobalSearchButton.Visible = hasText;

        if (!hasText)
        {
            _searchDirty = false;
            _activeSearchQuery = string.Empty;
            HideSearchResultsView();
            SearchReturnContainer.Visible = false;
            return;
        }

        _searchDirty = true;
        _searchDebounceRemaining = SearchDebounceSeconds;
    }

    private void OnGlobalSearchTextEntered(LineEdit.LineEditEventArgs args)
    {
        _searchDirty = false;
        ExecuteGlobalSearch(args.Text, allowShortQuery: true);
    }

    private void ExecuteGlobalSearch(string rawQuery, bool allowShortQuery)
    {
        var query = rawQuery.Trim();
        _activeSearchQuery = query;
        ClearGlobalSearchButton.Visible = query.Length > 0;

        if (query.Length == 0)
        {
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

        _openedFromSearch = true;
        _pendingFilterHint = result.FilterHint;

        try
        {
            HideSearchResultsView();

            if (Tree.TryGetIndexFromMetadata(entry, out var index))
            {
                Tree.ExpandParentEntries(index.Value);
                if (Tree.SelectedIndex == index)
                {
                    ShowGuide(entry);
                }
                else
                {
                    Tree.SetSelectedIndex(index);
                }
            }
            else
            {
                ShowGuide(entry);
            }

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
        }
    }

    private void ReturnToSearchResults()
    {
        if (string.IsNullOrWhiteSpace(_activeSearchQuery))
        {
            SearchReturnContainer.Visible = false;
            return;
        }

        SearchReturnContainer.Visible = false;
        ShowSearchResultsView();
    }

    private void ClearGlobalSearch()
    {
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

    private void NavigateToWithoutHistory(ProtoId<GuideEntryPrototype> id)
    {
        if (!_entries.TryGetValue(id, out var entry))
        {
            UpdateNavigationButtons();
            return;
        }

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
        }
        else
        {
            ShowGuide(entry);
        }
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

        UpdateExpandToggleButton();
    }

    private void UpdateExpandToggleButton()
    {
        var anyExpanded = HasAnyExpandedSection();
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
