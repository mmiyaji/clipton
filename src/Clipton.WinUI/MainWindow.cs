using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Clipton.Core;
using Microsoft.UI;
using Microsoft.UI.Input;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Threading;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Markup;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;
using Windows.Graphics;
using Windows.Foundation;
using Windows.Services.Store;
using Windows.Storage.Pickers;
using Windows.Storage.Streams;
using Windows.System;
using Windows.UI.Core;
using Windows.UI.ViewManagement;
using WinRT.Interop;

namespace Clipton.WinUI;

public sealed class MainWindow : Window
{
    private const int HistoryDisplayBatchSize = 50;
    private const double SettingsPageMaxWidth = 920;
    private const double SidebarExpandedWidth = 248;
    private const double SidebarCollapsedWidth = 72;
    private const double ContentMinWidth = 300;
    private const double SidebarAutoCollapseWidth = 1040;
    private const double SidebarAutoExpandWidth = 1120;
    private const double SettingControlHeight = 36;
    private const double SearchControlHeight = 32;
    private const int HistorySearchDebounceMilliseconds = 150;
    private const int StoreUpdateManualCheckMinimumBusyMilliseconds = 700;
    private const int DefaultDpi = 96;
    private const int InitialWindowWidth = 1120;
    private const int InitialWindowHeight = 760;
    private const string TermsUrl = "https://mmiyaji.github.io/clipton/terms/";
    private const string PrivacyUrl = "https://mmiyaji.github.io/clipton/privacy/";
    private const string MicrosoftStoreUrl = "https://apps.microsoft.com/detail/9nss9p4f6s5m";
    private const string AuthorUrl = "https://ruhenheim.org";
    private const string ChangelogUrl = "https://github.com/mmiyaji/clipton/blob/main/CHANGELOG.md";
    private const string DonationUrl = "https://www.buymeacoffee.com/erumdoor";
    private const string SnippetVariablesUrl = "https://mmiyaji.github.io/clipton/snippet-variables/";
    private readonly CliptonRuntime _runtime;
    private readonly Grid _root = new();
    private readonly SemaphoreSlim _dialogGate = new(1, 1);
    private ContentDialog? _protectedDialog;
    private readonly NavigationView _navigationView = new();
    private readonly ScrollViewer _contentScroller = new();
    private readonly StackPanel _generalPage = FlatSettingsPage();
    private readonly StackPanel _historyPage = SettingsPage();
    private readonly StackPanel _historySettingsPage = FlatSettingsPage();
    private readonly StackPanel _advancedPage = FlatSettingsPage();
    private readonly StackPanel _snippetPage = SettingsPage();
    private readonly StackPanel _donationPage = FlatSettingsPage();
    private readonly StackPanel _aboutPage = FlatSettingsPage();
    private readonly StackPanel _historyListHost = new() { Spacing = 10 };
    private readonly ListView _historyListView = new();
    private readonly Grid _historyLayoutGrid = new() { ColumnSpacing = 0, RowSpacing = 12 };
    private readonly Grid _historySearchRow = new() { ColumnSpacing = 8, RowSpacing = 8 };
    private readonly StackPanel _historyDetailPanel = new() { Spacing = 10 };
    private readonly TextBlock _historyDetailTitle = Header(16);
    private readonly TextBlock _historyDetailMeta = Description();
    private readonly TextBox _historyDetailText = new() { IsReadOnly = true, AcceptsReturn = true,
        TextWrapping = TextWrapping.Wrap, MinHeight = 132, MaxHeight = 250 };
    private readonly ContentControl _historyDetailImage = new() { HorizontalContentAlignment = HorizontalAlignment.Center };
    private readonly Button _historyCopyButton = new();
    private readonly Button _historyPinButton = new();
    private readonly Button _historyMoreButton = new();
    private readonly TextBlock _historyCopyStatus = Description();
    private readonly Grid _historyDetailActionGrid = new() { ColumnSpacing = 8, RowSpacing = 8 };
    private HistoryItemViewModel? _historyDetailItem;
    private Border? _historyMasterBorder;
    private Border? _historyDetailBorder;
    private bool _historyCopyPending;
    private (bool Compact, int Columns)? _historyAdaptiveLayout;
    private readonly Grid _snippetToolbarGrid = new() { ColumnSpacing = 8, RowSpacing = 8 };
    private readonly TextBlock _historyEmptyText = Description();
    private readonly TreeView _snippetTree = new();
    private readonly Dictionary<TreeViewNode, SnippetItemViewModel> _snippetNodes = [];
    private readonly Dictionary<TreeViewNode, string> _snippetFolderNodes = [];
    private readonly HashSet<string> _collapsedSnippetFolders = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<Border> _cards = [];
    private readonly List<Border> _rowSeparators = [];
    private readonly List<Border> _sectionSeparators = [];
    private readonly List<NavigationViewItem> _navItems = [];
    private readonly NavigationViewItemHeader _navClipboardHeader = new();
    private readonly NavigationViewItemHeader _navSettingsHeader = new();
    private readonly NavigationViewItemHeader _navSupportHeader = new();
    private readonly Dictionary<ToggleSwitch, TextBlock> _toggleStateLabels = [];
    private readonly List<(TextBlock TextBlock, string Key)> _localizedTextBlocks = [];
    private readonly List<(FrameworkElement Element, string TitleKey, string DescriptionKey)> _settingAutomationTargets = [];
    private readonly List<(Grid Grid, FrameworkElement Texts, FrameworkElement Action, double MaxActionWidth)> _settingCardLayouts = [];
    private readonly List<(FrameworkElement Element, string HelpKey)> _settingDetails = [];
    private readonly List<(TextBlock Header, TextBlock Description)> _pageHeaderHelp = [];
    private readonly List<(StackPanel Panel, double StackBelow)> _settingActionPanels = [];
    private readonly List<TextBlock> _descriptionTextBlocks = [];
    private readonly TextBlock _titleText = Header(20);
    private readonly TextBlock _hotkeyText = Description();
    private readonly TextBlock _captureStatusText = Description();
    private readonly UIElement _brandHeader;
    private readonly Image _appLogoImage = new() { Width = 32, Height = 32 };
    private readonly StackPanel _navigationPaneFooter = new() { Padding = new Thickness(8, 10, 8, 0), Spacing = 12 };
    private readonly Border _hotkeyPill;
    private readonly Button _captureStatusPill;
    private readonly FontIcon _captureStatusLinkIcon = new()
    {
        Glyph = "\uE76C",
        FontFamily = new FontFamily("Segoe Fluent Icons"),
        FontSize = 11,
        VerticalAlignment = VerticalAlignment.Center
    };
    private readonly FontIcon _captureStatusIcon = new()
    {
        Glyph = "",
        FontFamily = new FontFamily("Segoe Fluent Icons"),
        FontSize = 13,
        VerticalAlignment = VerticalAlignment.Center
    };
    private readonly List<Button> _criticalButtons = [];
    private readonly TextBlock _generalHeaderText = Header();
    private readonly TextBlock _generalDescriptionText = Description();
    private readonly TextBlock _historyHeaderText = Header();
    private readonly TextBlock _historyDescriptionText = Description();
    private readonly TextBlock _historySettingsHeaderText = Header();
    private readonly TextBlock _historySettingsDescriptionText = Description();
    private readonly TextBlock _advancedHeaderText = Header();
    private readonly TextBlock _advancedDescriptionText = Description();
    private readonly TextBlock _snippetHeaderText = Header();
    private readonly TextBlock _donationHeaderText = Header();
    private readonly TextBlock _donationDescriptionText = Description();
    private readonly TextBlock _aboutHeaderText = Header();
    private readonly TextBlock _aboutDescriptionText = Description();
    private readonly ComboBox _hotkeyBox = new();
    private readonly Button _captureHotkeyButton = new();
    private readonly Button _resetHotkeyButton = new();
    private readonly Dictionary<string, Button> _shortcutResetButtons = new(StringComparer.Ordinal);
    private readonly ComboBox _themeBox = new();
    private readonly ComboBox _localeBox = new();
    private readonly ComboBox _quickMenuTopLevelHistoryItemsBox = new();
    private readonly ComboBox _quickMenuDisplayModeBox = new();
    private readonly ComboBox _quickMenuImagePreviewSizeBox = new();
    private readonly Button _quickMenuSearchShortcutBox = new();
    private readonly Button _quickMenuPlainTextShortcutBox = new();
    private readonly Button _quickMenuMaskShortcutBox = new();
    private readonly Button _quickMenuCapturedAtShortcutBox = new();
    private readonly Dictionary<string, (ToggleSwitch Toggle, string LabelKey, FrameworkElement Row)> _quickMenuPasteOptionToggles = [];
    private readonly List<(string TitleKey, Expander Expander, IReadOnlyList<(string Id, string LabelKey)> Options)> _quickMenuPasteOptionGroups = [];
    private readonly Dictionary<Expander, bool> _quickMenuPasteOptionExpansionBeforeSearch = [];
    private readonly Grid _quickMenuPasteOptionsSearchHost = new();
    private readonly TextBox _quickMenuPasteOptionsSearchBox = new();
    private readonly FontIcon _quickMenuPasteOptionsSearchIcon = new();
    private readonly TextBlock _quickMenuPasteOptionsStatusText = Description();
    private readonly Button _resetQuickMenuPasteOptionsButton = new();
    private bool _quickMenuPasteOptionSearchActive;
    private readonly ToggleSwitch _quickMenuShowCapturedAtToggle = CompactToggle();
    private readonly ToggleSwitch _quickMenuShowShortcutHintsToggle = CompactToggle();
    private readonly ToggleSwitch _startupToggle = CompactToggle();
    private readonly ToggleSwitch _hideSettingsWindowOnStartupToggle = CompactToggle();
    private readonly ToggleSwitch _pauseCaptureToggle = CompactToggle();
    private readonly Button _savePausedCaptureButton = new();
    private readonly TextBlock _capturePausePendingText = Description();
    private readonly ToggleSwitch _diagnosticLoggingToggle = CompactToggle();
    private readonly ToggleSwitch _autoCheckStoreUpdatesToggle = CompactToggle();
    private readonly ToggleSwitch _persistHistoryToggle = CompactToggle();
    private readonly ToggleSwitch _saveSourceMetadataToggle = CompactToggle();
    private readonly TextBox _excludedCaptureAppsBox = new();
    private readonly Button _toggleExcludedCaptureAppsEditorButton = new();
    private readonly Button _saveExcludedCaptureAppsButton = new();
    private readonly TextBlock _excludedCaptureAppsStatusText = Description();
    private readonly StackPanel _excludedCaptureAppsEditorPanel = new()
    {
        Spacing = 8,
        Visibility = Visibility.Collapsed
    };
    private readonly ToggleSwitch _historyAccessLockToggle = CompactToggle();
    private readonly ComboBox _historyAccessLockTimeoutBox = new();
    private readonly Button _historyAccessLockPinButton = new();
    private readonly Button _historyAccessLockResetButton = new();
    private readonly Button _historyAccessLockNowButton = new();
    private readonly TextBlock _historyAccessLockStatusText = Description();
    private readonly ToggleSwitch _maskSensitiveContentToggle = CompactToggle();
    private readonly Button _maskDefinitionsButton = new();
    private readonly StackPanel _maskDefinitionsPanel = new() { Spacing = 12 };
    private readonly ComboBox _maskPrefixBox = new();
    private readonly ToggleSwitch _maskEmailToggle = CompactToggle();
    private readonly ToggleSwitch _maskCreditCardToggle = CompactToggle();
    private readonly ToggleSwitch _maskSecretKeywordToggle = CompactToggle();
    private readonly ToggleSwitch _maskBearerTokenToggle = CompactToggle();
    private readonly ToggleSwitch _maskLongTokenToggle = CompactToggle();
    private readonly ToggleSwitch _maskShortAlphanumericCodeToggle = CompactToggle();
    private readonly ToggleSwitch _maskPhoneNumberToggle = CompactToggle();
    private readonly ToggleSwitch _maskCustomPatternToggle = CompactToggle();
    private readonly Dictionary<string, TextBox> _maskRulePatternBoxes = [];
    private readonly TextBox _maskPatternsBox = new();
    private readonly TextBox _maskTestBox = new();
    private readonly Button _maskDefinitionsResetButton = new();
    private readonly Button _maskDefinitionsSaveButton = new();
    private readonly TextBlock _maskDefinitionsErrorText = Description();
    private readonly TextBlock _maskTestResultText = Description();
    private readonly ComboBox _maxHistoryItemsBox = new();
    private readonly ComboBox _clipboardCaptureDelayBox = new();
    private readonly Button _registerFromHistoryButton = new();
    private readonly DropDownButton _manageHistoryButton = new() { VerticalAlignment = VerticalAlignment.Top };
    private readonly MenuFlyoutItem _exportHistoryItem = new();
    private readonly MenuFlyoutItem _importHistoryItem = new();
    private readonly MenuFlyoutItem _clearHistoryItem = new();
    private readonly Grid _historySearchHost = new();
    private readonly TextBox _historySearchBox = new();
    private readonly FontIcon _historySearchIcon = new();
    private readonly Button _advancedHistorySearchButton = new();
    private readonly Button _clearHistoryFiltersButton = new();
    private readonly TextBlock _historyFilterSummaryText = Description();
    private readonly StackPanel _historyAdvancedSearchPanel = new() { Spacing = 10 };
    private readonly ToggleButton _historyTypeTextFilter = new();
    private readonly ToggleButton _historyTypeRichFilter = new();
    private readonly ToggleButton _historyTypeHtmlFilter = new();
    private readonly ToggleButton _historyTypeImageFilter = new();
    private readonly ToggleButton _historyTypeFileFilter = new();
    private readonly ToggleButton _historyPinnedFilter = new();
    private readonly ToggleButton _historyUrlFilter = new();
    private readonly Button _loadMoreHistoryButton = new();
    private readonly TextBlock _historySearchStatusText = Description();
    private readonly StackPanel _historyPausedPanel = new() { Orientation = Orientation.Horizontal, Spacing = 8 };
    private readonly TextBlock _historyPausedText = new() { VerticalAlignment = VerticalAlignment.Center };
    private readonly Button _historyResumeButton = new();
    private readonly Grid _snippetSearchHost = new();
    private readonly TextBox _snippetSearchBox = new();
    private readonly FontIcon _snippetSearchIcon = new();
    private readonly TextBlock _snippetSelectionTitleText = Header(16);
    private readonly TextBlock _snippetSelectionMetaText = Description();
    private readonly TextBox _snippetPreviewBox = new();
    private readonly Grid _snippetLayoutGrid = new() { ColumnSpacing = 16 };
    private Border? _snippetDetailsCard;
    private readonly Button _newSnippetButton = new();
    private readonly Button _exportSnippetsButton = new();
    private readonly Button _importSnippetsButton = new();
    private readonly Button _saveSnippetButton = new();
    private readonly Button _copySnippetButton = new();
    private readonly TextBlock _snippetCopyStatus = Description();
    private string? _snippetCopyStatusKey;
    private readonly Button _deleteSnippetButton = new();
    private readonly Button _termsButton = new();
    private readonly Button _privacyButton = new();
    private readonly Button _licensesButton = new();
    private readonly Button _donationButton = new();
    private readonly TextBlock _donationFallbackText = new();
    private bool _donationImageFailed;
    private readonly Image _donationImage = new() { MaxWidth = 272, Height = 76.4, Stretch = Stretch.Uniform };
    private readonly Image _aboutLogoImage = new() { Width = 56, Height = 56, Stretch = Stretch.Uniform };
    private readonly TextBlock _storeUpdateStatusText = Description();
    private readonly Button _checkStoreUpdateButton = new();
    private readonly Button _installStoreUpdateButton = new();
    private readonly HyperlinkButton _changelogLinkButton = new();
    private readonly ProgressRing _storeUpdateProgressRing = new()
    {
        Width = 20,
        Height = 20,
        IsActive = false,
        Visibility = Visibility.Collapsed
    };
    private readonly Button _exitApplicationButton = new();
    private readonly Button _openLogsButton = new();
    private readonly Button _clearLogsButton = new();
    private bool _dataDirectoryDefaultResetPending;
    private readonly TextBlock _dataDirectoryText = Description();
    private readonly Button _openDataDirectoryButton = new();
    private readonly Button _changeDataDirectoryButton = new();
    private readonly Button _resetDataDirectoryButton = new();
    private string? _selectedHistoryId;
    // Only a stable identity is kept during asynchronous search; never keep the old row or preview.
    private string? _historySelectionRestoreId;
    private bool _historySearchPending;
    private SnippetItemViewModel? _selectedSnippet;
    private string _selectedSnippetFolder = string.Empty;
    private bool _updatingSnippetTreeSelection;
    private string _historySearchQuery = string.Empty;
    private string _pendingHistorySearchQuery = string.Empty;
    private CancellationTokenSource? _historySearchCancellation;
    private bool _historySearchDebouncing;
    private IReadOnlyList<ClipboardSnapshot>? _historySearchMatches;
    private string _snippetSearchQuery = string.Empty;
    private int _historyVisibleLimit = HistoryDisplayBatchSize;
    private readonly Dictionary<string, ListViewItem> _historyRowCache = new(StringComparer.Ordinal);
    private bool _loading;
    private bool _startupRegistrationSaving;
    private bool _historyOptionsSaving;
    private bool _snippetDeleteInProgress;
    private bool _historyItemDeleteInProgress;
    private bool _updatingNavSelection;
    private bool _updatingHistorySearchBox;
    private bool _updatingHistorySearchFilters;
    private int _selectedPageIndex;
    private bool _sidebarCollapsed;
    private bool _autoSidebarApplied;
    private Microsoft.UI.Windowing.AppWindow? _appWindow;
    private readonly NativeMethods.WindowProc _windowProc;
    private IntPtr _hwnd;
    private IntPtr _originalWndProc;
    private bool _hiddenToTray;
    private bool _openingNewSnippetEditor;
    private bool _maskDefinitionsExpanded;
    private bool _excludedCaptureAppsEditorExpanded;
    private bool _onboardingDialogOpen;
    private Microsoft.UI.Dispatching.DispatcherQueueTimer? _onboardingTimer;
    private Microsoft.UI.Dispatching.DispatcherQueueTimer? _historySearchDebounceTimer;
    private Border? _maskDefinitionsCard;
    private IReadOnlyList<StorePackageUpdate> _storePackageUpdates = [];
    private string _storeUpdateStatusKey = "StoreUpdateStatusIdle";
    private string? _storeUpdateStatusDetail;
    private bool _storeUpdateCheckStarted;
    private bool _storeUpdateChecking;
    private bool _storeUpdateInstalling;
    private bool _storeUpdateAvailable = IsDebugStoreUpdateAvailableForced();
    private bool _storeUpdateCheckCompleted;
    private readonly ClickCooldown _checkStoreUpdateCooldown = new(TimeSpan.FromSeconds(3));
    private readonly ClickCooldown _installStoreUpdateCooldown = new(TimeSpan.FromSeconds(3));

    public MainWindow(CliptonRuntime runtime)
    {
        _runtime = runtime;
        _storeUpdateAvailable |= runtime.StoreUpdateAvailable;
        _brandHeader = BuildBrandHeader();
        _hotkeyPill = Pill(_hotkeyText);
        var captureStatusContent = new Grid { ColumnSpacing = 6 };
        captureStatusContent.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        captureStatusContent.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        captureStatusContent.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        _captureStatusText.VerticalAlignment = VerticalAlignment.Center;
        _captureStatusText.TextWrapping = TextWrapping.Wrap;
        Grid.SetColumn(_captureStatusText, 1);
        Grid.SetColumn(_captureStatusLinkIcon, 2);
        captureStatusContent.Children.Add(_captureStatusIcon);
        captureStatusContent.Children.Add(_captureStatusText);
        captureStatusContent.Children.Add(_captureStatusLinkIcon);
        _captureStatusPill = new Button
        {
            Content = captureStatusContent,
            Padding = new Thickness(10, 7, 10, 8),
            CornerRadius = new CornerRadius(5),
            BorderThickness = new Thickness(1),
            HorizontalAlignment = HorizontalAlignment.Stretch,
            HorizontalContentAlignment = HorizontalAlignment.Stretch,
            VerticalContentAlignment = VerticalAlignment.Center
        };
        _captureStatusPill.Click += (_, _) => NavigateToPauseCaptureSetting();
        ConfigureAutomationIds();
        _windowProc = WindowProc;
        TrackDescriptionText(
            _hotkeyText,
            _captureStatusText,
            _generalDescriptionText,
            _historyDescriptionText,
            _historySettingsDescriptionText,
            _advancedDescriptionText,
            _donationDescriptionText,
            _aboutDescriptionText,
            _storeUpdateStatusText,
            _historySearchStatusText,
            _historyEmptyText,
            _snippetSelectionMetaText,
            _dataDirectoryText,
            _excludedCaptureAppsStatusText,
            _historyAccessLockStatusText,
            _quickMenuPasteOptionsStatusText,
            _historyFilterSummaryText,
            _maskDefinitionsErrorText,
            _maskTestResultText);
        Title = "Clipton";
        BuildUi();
        ApplyTheme();
        SizeWindow();
        RefreshTexts();
        RefreshItems();
        _runtime.HighContrastChanged += OnHighContrastChanged;
        _runtime.StoreUpdateAvailabilityChanged += OnStoreUpdateAvailabilityChanged;
        Closed += (_, _) =>
        {
            _historySearchDebounceTimer?.Stop();
            CancelHistorySearch();
            _runtime.HighContrastChanged -= OnHighContrastChanged;
            _runtime.StoreUpdateAvailabilityChanged -= OnStoreUpdateAvailabilityChanged;
            RestoreWindowProc();
            _runtime.OnMainWindowClosed(this);
        };
    }

    public void ShowSettingsWindow()
    {
        if (_hiddenToTray)
        {
            _appWindow?.Show();
            _hiddenToTray = false;
        }

        Activate();
    }

    public bool IsHiddenToTray => _hiddenToTray;

    public void HideSettingsWindowToTray()
    {
        _appWindow?.Hide();
        _hiddenToTray = true;
    }

    public async Task ShowHistoryPageAsync()
    {
        if (!await EnsureHistoryAccessUnlockedAsync(showWindow: true))
        {
            return;
        }

        SelectPage(1);
        ShowSettingsWindow();
    }

    public async Task ShowNewSnippetEditorAsync()
    {
        if (_openingNewSnippetEditor)
        {
            return;
        }

        _openingNewSnippetEditor = true;
        try
        {
            if (!await EnsureHistoryAccessUnlockedAsync(showWindow: true))
            {
                return;
            }

            SelectPage(4);
            ShowSettingsWindow();
            AppDiagnostics.Info("Snippet editor", $"Window activated; root loaded={_root.IsLoaded}, XamlRoot available={_root.XamlRoot is not null}.");
            await WaitForRootLoadedAsync();
            AppDiagnostics.Info("Snippet editor", $"Window root ready; XamlRoot available={_root.XamlRoot is not null}.");
            await OpenSnippetEditorAsync(null, _selectedSnippetFolder, string.Empty, string.Empty);
        }
        finally
        {
            _openingNewSnippetEditor = false;
        }
    }

    public async Task ShowHistorySnippetEditorAsync(string historyId)
    {
        if (_openingNewSnippetEditor)
        {
            return;
        }

        _openingNewSnippetEditor = true;
        try
        {
            if (!await EnsureHistoryAccessUnlockedAsync(showWindow: true))
            {
                return;
            }

            var plainText = _runtime.GetHistoryPlainText(historyId);
            if (string.IsNullOrWhiteSpace(plainText))
            {
                return;
            }

            SelectPage(4);
            ShowSettingsWindow();
            await WaitForRootLoadedAsync();
            await OpenSnippetEditorAsync(null, "History", CreateSnippetName(plainText), plainText);
        }
        catch (Exception ex)
        {
            AppDiagnostics.Log(ex, "History snippet editor failed to open.");
        }
        finally
        {
            _openingNewSnippetEditor = false;
        }
    }

    private async Task WaitForRootLoadedAsync()
    {
        if (_root.IsLoaded && _root.XamlRoot is not null)
        {
            return;
        }

        var loaded = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var closed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        RoutedEventHandler handler = (_, _) => loaded.TrySetResult();
        TypedEventHandler<object, WindowEventArgs> closedHandler = (_, _) => closed.TrySetResult();
        _root.Loaded += handler;
        Closed += closedHandler;

        // Loaded may have fired between the initial check and event subscription.
        if (_root.IsLoaded && _root.XamlRoot is not null)
        {
            loaded.TrySetResult();
        }

        try
        {
            await WindowReadinessWaiter.WaitAsync(
                loaded.Task,
                closed.Task,
                () => _root.IsLoaded && _root.XamlRoot is not null,
                TimeSpan.FromSeconds(10));
        }
        finally
        {
            _root.Loaded -= handler;
            Closed -= closedHandler;
        }
    }

    public async Task<bool> RequestHistoryAccessUnlockAsync(bool showWindow)
    {
        return await EnsureHistoryAccessUnlockedAsync(showWindow);
    }

    internal void DismissProtectedDialog()
    {
        _protectedDialog?.Hide();
    }

    public void HideHistoryPageForLock()
    {
        _historySelectionRestoreId = null;
        _historySearchPending = false;
        _selectedHistoryId = null;
        _historyListView.SelectedItem = null;
        if (IsProtectedPageIndex(_selectedPageIndex))
        {
            SelectPage(0);
        }
        UpdateHistoryDetail();
    }

    private async Task<bool> EnsureHistoryAccessUnlockedAsync(bool showWindow)
    {
        if (!_runtime.IsHistoryAccessLockEnabled)
        {
            return true;
        }

        if (!_runtime.RequiresHistoryAccessUnlock)
        {
            _runtime.RefreshHistoryAccessUnlockWindow();
            return true;
        }

        if (IsProtectedPageIndex(_selectedPageIndex))
        {
            SelectPage(0);
        }

        if (showWindow)
        {
            ShowSettingsWindow();
        }

        return await PromptForHistoryAccessUnlockAsync();
    }

    public void ShowOnboardingIfNeeded()
    {
        if (_runtime.Settings.InitialLaunchCompleted || _onboardingDialogOpen)
        {
            return;
        }

        _onboardingDialogOpen = true;
        _onboardingTimer?.Stop();
        var timer = DispatcherQueue.CreateTimer();
        _onboardingTimer = timer;
        timer.Interval = TimeSpan.FromMilliseconds(250);
        timer.IsRepeating = false;
        timer.Tick += async (_, _) =>
        {
            timer.Stop();
            _onboardingTimer = null;
            try
            {
                await ShowOnboardingDialogAsync();
            }
            catch (Exception exception)
            {
                AppDiagnostics.Log(exception, "Onboarding");
            }
            finally
            {
                _onboardingDialogOpen = false;
            }
        };
        timer.Start();
    }

    public void RefreshItems()
    {
        // Display-affecting state (masking, language, pin state, ...) may have
        // changed, so cached rows must be rebuilt.
        _historyRowCache.Clear();
        RefreshItemsCore();
    }

    // Membership-only refresh (new capture, search filter, load more): row
    // visuals per snapshot are unchanged, so cached rows are reused instead of
    // rebuilding view models, row UI and context flyouts for every item.
    public void RefreshItemsIncremental()
    {
        RefreshItemsCore();
    }

    private void RefreshItemsCore()
    {
        CancelHistorySearch();
        if (_runtime.RequiresHistoryAccessUnlock)
        {
            _historySelectionRestoreId = null;
            _historySearchPending = false;
            _historyListView.Items.Clear();
            _historyRowCache.Clear();
            _selectedHistoryId = null;
            _historyEmptyText.Text = _runtime.Translate("UnlockHistoryAccess");
            _historyEmptyText.Visibility = Visibility.Visible;
            _loadMoreHistoryButton.Visibility = Visibility.Collapsed;
            UpdateHistorySearchStatus(syncControls: false);
            UpdateHistoryActionButtons();
            RefreshSnippetTree();
            return;
        }

        if (_historySearchDebouncing || _historySearchQuery.Length > 0)
        {
            ShowHistorySearchPending();
            if (!_historySearchDebouncing)
            {
                _ = SearchHistoryAsync();
            }
            RefreshSnippetTree();
            return;
        }

        RenderHistory(_runtime.History.Items, _runtime.AvailableHistoryCount);
        RefreshSnippetTree();
    }

    private void CancelHistorySearch()
    {
        _historySearchCancellation?.Cancel();
        _historySearchCancellation = null;
        _historySearchMatches = null;
    }

    private void ShowHistorySearchPending()
    {
        if (_historyListView.SelectedItem is ListViewItem { Tag: HistoryItemViewModel selected })
            _historySelectionRestoreId = selected.Id;
        _historySearchPending = true;
        _selectedHistoryId = null;
        _historyListView.Items.Clear();
        _historyEmptyText.Text = _runtime.Translate("QuickMenuFolderLoading");
        _historyEmptyText.Visibility = Visibility.Visible;
        _loadMoreHistoryButton.Visibility = Visibility.Collapsed;
        UpdateHistoryActionButtons();
        UpdateHistorySearchStatus(syncControls: false);
    }

    private async Task SearchHistoryAsync()
    {
        using var cancellation = new CancellationTokenSource();
        _historySearchCancellation = cancellation;
        var token = cancellation.Token;
        var version = _runtime.ProtectedAccessVersion;
        try
        {
            var filter = SearchFilter.Parse(_historySearchQuery);
            var pinnedIds = _runtime.Settings.PinnedHistoryIds.ToHashSet(StringComparer.Ordinal);
            var formatLabels = Enum.GetValues<ClipboardFormatKind>().ToDictionary(format => format, TranslateHistoryFormatForSearch);
            var snippetNames = _runtime.Snippets.Snippets.Select(snippet => snippet.Text).Distinct(StringComparer.Ordinal)
                .ToDictionary(text => text, text => _runtime.Snippets.FindByText(text)?.DisplayName, StringComparer.Ordinal);
            var candidates = _runtime.GetHistorySearchCandidates(token);
            var matches = await Task.Run(() => candidates.Where(snapshot =>
                HistoryMatchesSearch(filter, snapshot, pinnedIds, formatLabels, snippetNames)).ToArray(), token);
            if (!token.IsCancellationRequested && _runtime.CanUseProtectedData(version))
            {
                _historySearchMatches = matches;
                UpdateHistorySearchStatus(syncControls: false);
                RenderHistory(matches, matches.Length);
            }
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
        }
        catch (Exception exception)
        {
            AppDiagnostics.Log(exception, "Settings history search");
            if (!token.IsCancellationRequested && _runtime.CanUseProtectedData(version))
            {
                _historySelectionRestoreId = null;
                _historySearchPending = false;
                _historyEmptyText.Text = _runtime.Translate("HistorySearchFailed");
                UpdateHistoryActionButtons();
            }
        }
        finally
        {
            if (ReferenceEquals(_historySearchCancellation, cancellation))
            {
                _historySearchCancellation = null;
            }
        }
    }

    private void RenderHistory(IReadOnlyList<ClipboardSnapshot> history, int totalCount)
    {
        // Consume the saved identity once. A nonmatching or nonvisible result
        // must not leave a latent selection which can reappear on a later query.
        var selectedId = _historyListView.SelectedItem is ListViewItem { Tag: HistoryItemViewModel selected }
            ? selected.Id : _historySelectionRestoreId;
        _historySelectionRestoreId = null;
        _selectedHistoryId = null;
        _historySearchPending = false;
        _historyListView.Items.Clear();
        var visibleCount = Math.Min(_historyVisibleLimit, history.Count);
        PruneHistoryRowCache(history.Take(visibleCount));
        foreach (var snapshot in history.Take(visibleCount))
        {
            _historyListView.Items.Add(GetOrCreateHistoryRow(snapshot));
        }

        _historyEmptyText.Text = _historySearchMatches is null ? _runtime.Translate("HistoryEmpty") : _runtime.Translate("NoSearchResults");
        _historyEmptyText.Visibility = visibleCount == 0 ? Visibility.Visible : Visibility.Collapsed;
        var remaining = Math.Max(0, totalCount - visibleCount);
        _loadMoreHistoryButton.Visibility = remaining > 0 ? Visibility.Visible : Visibility.Collapsed;
        if (remaining > 0)
        {
            _loadMoreHistoryButton.Content = string.Format(_runtime.Translate("LoadMoreHistory"), remaining);
        }

        if (selectedId is not null)
        {
            foreach (ListViewItem item in _historyListView.Items)
            {
                if (item.Tag is HistoryItemViewModel historyItem && string.Equals(historyItem.Id, selectedId, StringComparison.Ordinal))
                {
                    _historyListView.SelectedItem = item;
                    break;
                }
            }
        }

        UpdateHistorySearchStatus(syncControls: false);
        UpdateHistoryActionButtons();
    }

    private ListViewItem GetOrCreateHistoryRow(ClipboardSnapshot snapshot)
    {
        if (_historyRowCache.TryGetValue(snapshot.Id, out var cached))
        {
            return cached;
        }

        var payloadOnDisk = _historySearchMatches is not null && _runtime.History.Find(snapshot.Id) is null;
        var item = _runtime.CreateHistoryItemViewModel(snapshot);
        var content = item.IsImage ? HistoryImageListRow(item, payloadOnDisk) : HistoryListRow(item);
        var listItem = new ListViewItem
        {
            Content = content,
            Tag = item,
            ContextFlyout = CreateHistoryContextFlyout(item.Id, payloadOnDisk),
            HorizontalContentAlignment = HorizontalAlignment.Stretch,
            Padding = new Thickness(0),
            MinHeight = 56,
            UseSystemFocusVisuals = true
        };
        AutomationProperties.SetName(listItem, item.ToString());
        listItem.DoubleTapped += (_, _) =>
        {
            if (!_historySearchPending && !_runtime.RequiresHistoryAccessUnlock
                && _historyListView.Items.Contains(listItem))
                _runtime.PasteHistoryItem(item.Id, asPlainText: false);
        };
        listItem.RightTapped += (_, _) =>
        {
            if (_historySearchPending || _runtime.RequiresHistoryAccessUnlock
                || !_historyListView.Items.Contains(listItem)) return;
            _selectedHistoryId = item.Id;
            _historyListView.SelectedItem = listItem;
        };
        _historyRowCache[snapshot.Id] = listItem;
        return listItem;
    }

    private void PruneHistoryRowCache(IEnumerable<ClipboardSnapshot> visibleItems)
    {
        var activeIds = visibleItems.Select(snapshot => snapshot.Id).ToHashSet(StringComparer.Ordinal);
        foreach (var staleId in _historyRowCache.Keys.Where(id => !activeIds.Contains(id)).ToArray())
        {
            _historyRowCache.Remove(staleId);
        }
    }

    public void RefreshTexts()
    {
        _loading = true;
        var t = _runtime.Translate;
        _titleText.Text = t("AppName");
        _hotkeyText.Text = $"{t("Hotkey")}: {_runtime.Settings.Hotkey}";
        UpdateNavButtonContents();
        _generalHeaderText.Text = t("General");
        _generalDescriptionText.Text = t("GeneralDescription");
        _historyHeaderText.Text = t("History");
        _historyDescriptionText.Text = t("HistoryDescription");
        _historySettingsHeaderText.Text = t("HistorySettings");
        _historySettingsDescriptionText.Text = t("HistorySettingsDescription");
        _advancedHeaderText.Text = t("Advanced");
        _advancedDescriptionText.Text = t("AdvancedDescription");
        _snippetHeaderText.Text = t("Snippets");
        _donationHeaderText.Text = t("Donation");
        _donationDescriptionText.Text = t("DonationDescription");
        _aboutHeaderText.Text = t("About");
        _aboutDescriptionText.Text = t("AboutDescription");
        SetCommandButton(_registerFromHistoryButton, "\uE8EC", t("RegisterFromHistory"));
        _manageHistoryButton.Content = t("ManageHistory");
        _exportHistoryItem.Text = t("Export");
        _importHistoryItem.Text = t("Import");
        _clearHistoryItem.Text = t("ClearHistory");
        SetCommandButton(_maskDefinitionsButton, "\uE713", t("MaskDefinitions"));
        _historySearchBox.PlaceholderText = t("SearchPlaceholder");
        SetCommandButton(_advancedHistorySearchButton, "\uE71C", t("AdvancedSearch"));
        UpdateAdvancedHistorySearchButtonState();
        SetCommandButton(_clearHistoryFiltersButton, "\uE711", t("ClearSearch"));
        RefreshHistoryFilterToggleVisuals();
        _loadMoreHistoryButton.Content = string.Format(t("LoadMoreHistory"), 0);
        SetCommandButton(_newSnippetButton, "\uE710", t("NewSnippet"));
        SetCommandButton(_exportSnippetsButton, "\uEDE1", t("Export"));
        SetCommandButton(_importSnippetsButton, "\uE896", t("Import"));
        SetCommandButton(_saveSnippetButton, "\uE70F", t("EditSnippet"));
        SetCommandButton(_copySnippetButton, "\uE8C8", t("Copy"));
        RefreshSnippetCopyStatus();
        SetCommandButton(_deleteSnippetButton, "\uE74D", t("Delete"));
        ApplyCritical(_deleteSnippetButton);
        _snippetSearchBox.PlaceholderText = t("SnippetSearchPlaceholder");
        _snippetPreviewBox.PlaceholderText = t("SnippetPreviewPlaceholder");
        AutomationProperties.SetName(_snippetSearchBox, t("SnippetSearchPlaceholder"));
        AutomationProperties.SetName(_snippetPreviewBox, t("SnippetPreviewPlaceholder"));
        _termsButton.Content = t("TermsOfUse");
        _privacyButton.Content = t("PrivacyPolicy");
        _licensesButton.Content = t("ThirdPartyLicenses");
        _donationFallbackText.Text = t("BuyMeACoffee");
        AutomationProperties.SetName(_donationButton, t("BuyMeACoffee"));
        AutomationProperties.SetHelpText(_donationButton, t("DonationOpenBuyMeACoffee"));
        RefreshStoreUpdateTexts();
        SetCommandButton(_exitApplicationButton, "\uE7E8", t("ExitApplication"));
        ApplyCritical(_exitApplicationButton);
        SetCommandButton(_openLogsButton, "\uE838", t("OpenLogs"));
        SetCommandButton(_clearLogsButton, "\uE74D", t("ClearLogs"));
        ApplyCritical(_clearLogsButton);
        SetCommandButton(_openDataDirectoryButton, "\uE838", t("OpenFolder"));
        SetCommandButton(_changeDataDirectoryButton, "\uE8B7", t("Change"));
        SetCommandButton(_resetDataDirectoryButton, "\uE777", t("UseDefault"));
        _maskPatternsBox.PlaceholderText = t("MaskPatternDefinitions");
        _maskTestBox.PlaceholderText = t("MaskTestText");
        _maskDefinitionsResetButton.Content = t("ResetToDefaults");
        AutomationProperties.SetName(_maskDefinitionsResetButton, t("ResetToDefaults"));
        _maskDefinitionsSaveButton.Content = t("Save");
        AutomationProperties.SetName(_maskDefinitionsSaveButton, t("Save"));
        _captureHotkeyButton.Content = t("CaptureHotkey");
        RefreshShortcutResetButton(_resetHotkeyButton, "Hotkey", HotkeyGesture.Default.ToString(),
            _runtime.Settings.Hotkey, _runtime.HotkeyNeedsSave);
        SetCommandButton(_resetQuickMenuPasteOptionsButton, "\uE777", t("UseDefault"));
        _quickMenuPasteOptionsSearchBox.PlaceholderText = $"{t("Search")} — {t("QuickMenuPasteOptionsSection")}";
        AutomationProperties.SetName(_quickMenuPasteOptionsSearchBox, _quickMenuPasteOptionsSearchBox.PlaceholderText);
        SetComboBoxText(_themeBox, "system", t("ThemeSystem"));
        SetComboBoxText(_themeBox, "light", t("ThemeLight"));
        SetComboBoxText(_themeBox, "dark", t("ThemeDark"));
        SetComboBoxText(_localeBox, "system", t("LanguageSystem"));
        foreach (var supportedLocale in LocalizationCatalog.SupportedLocales)
        {
            SetComboBoxText(_localeBox, supportedLocale.Code, t(supportedLocale.DisplayNameKey));
        }
        SetComboBoxText(_quickMenuDisplayModeBox, "default", t("QuickMenuDisplayModeDefault"));
        SetComboBoxText(_quickMenuDisplayModeBox, "rich", t("QuickMenuDisplayModeRich"));
        SetComboBoxText(_quickMenuImagePreviewSizeBox, "none", t("ImagePreviewSizeNone"));
        SetComboBoxText(_quickMenuImagePreviewSizeBox, "small", t("ImagePreviewSizeSmall"));
        SetComboBoxText(_quickMenuImagePreviewSizeBox, "medium", t("ImagePreviewSizeMedium"));
        SetComboBoxText(_quickMenuImagePreviewSizeBox, "large", t("ImagePreviewSizeLarge"));
        foreach (var count in QuickMenuHistoryBuckets.TopLevelHistoryItemOptions)
        {
            SetComboBoxText(_quickMenuTopLevelHistoryItemsBox, count.ToString(), count.ToString());
        }
        SetComboBoxText(_clipboardCaptureDelayBox, "0", t("ClipboardCaptureDelayImmediate"));
        SetComboBoxText(_clipboardCaptureDelayBox, "50", string.Format(t("Milliseconds"), 50));
        SetComboBoxText(_clipboardCaptureDelayBox, "100", string.Format(t("Milliseconds"), 100));
        SetComboBoxText(_clipboardCaptureDelayBox, "150", string.Format(t("Milliseconds"), 150));
        SetComboBoxText(_clipboardCaptureDelayBox, "250", string.Format(t("Milliseconds"), 250));
        SetComboBoxText(_clipboardCaptureDelayBox, "500", string.Format(t("Milliseconds"), 500));
        SetComboBoxText(_clipboardCaptureDelayBox, "1000", string.Format(t("Milliseconds"), 1000));
        SetComboBoxText(_historyAccessLockTimeoutBox, "0", t("HistoryAccessLockTimeoutEveryTime"));
        SetComboBoxText(_historyAccessLockTimeoutBox, "1", string.Format(t("Minutes"), 1));
        SetComboBoxText(_historyAccessLockTimeoutBox, "5", string.Format(t("Minutes"), 5));
        SetComboBoxText(_historyAccessLockTimeoutBox, "15", string.Format(t("Minutes"), 15));
        SetComboBoxText(_historyAccessLockTimeoutBox, "30", string.Format(t("Minutes"), 30));
        SetComboBoxText(_historyAccessLockTimeoutBox, "60", string.Format(t("Minutes"), 60));
        SetCommandButton(_historyAccessLockPinButton, "\uE72E", _runtime.IsHistoryAccessLockConfigured ? t("ChangePin") : t("SetPin"));
        SetCommandButton(_historyAccessLockResetButton, "\uE777", t("ResetPinAndClearHistory"));
        ApplyCritical(_historyAccessLockResetButton);
        SetCommandButton(_historyAccessLockNowButton, "\uE785", t("LockNow"));
        SetCommandButton(_saveExcludedCaptureAppsButton, "\uE74E", t("Save"));
        UpdateExcludedCaptureApplicationsEditorVisibility();
        _excludedCaptureAppsBox.PlaceholderText = t("ExcludedCaptureApplicationsPlaceholder");
        _startupToggle.IsOn = _runtime.Settings.StartWithWindows;
        _hideSettingsWindowOnStartupToggle.IsOn = _runtime.Settings.HideSettingsWindowOnStartup;
        _pauseCaptureToggle.IsOn = _runtime.Settings.PauseCapture;
        _diagnosticLoggingToggle.IsOn = _runtime.Settings.DiagnosticLoggingEnabled;
        _autoCheckStoreUpdatesToggle.IsOn = _runtime.Settings.AutoCheckStoreUpdates;
        _persistHistoryToggle.IsOn = _runtime.Settings.PersistEncryptedHistory;
        _saveSourceMetadataToggle.IsOn = _runtime.Settings.SaveHistorySourceMetadata;
        _historyAccessLockToggle.IsOn = _runtime.Settings.HistoryAccessLockEnabled && _runtime.IsHistoryAccessLockConfigured;
        _maskSensitiveContentToggle.IsOn = _runtime.Settings.MaskSensitiveContent;
        RefreshExcludedCaptureApplicationsEditor();
        ApplyMaskRuleDefinitionsToUi();
        _maskCustomPatternToggle.IsOn = _runtime.Settings.MaskRules.CustomPattern;
        EnsureHistoryLimitComboItem(_runtime.Settings.MaxHistoryItems);
        SetComboSelection(_maxHistoryItemsBox, _runtime.Settings.MaxHistoryItems.ToString(), refreshSelectionBox: true);
        SetComboSelection(_clipboardCaptureDelayBox, _runtime.Settings.ClipboardCaptureDelayMilliseconds.ToString(), refreshSelectionBox: true);
        SetComboSelection(_historyAccessLockTimeoutBox, _runtime.Settings.HistoryAccessLockTimeoutMinutes.ToString(), refreshSelectionBox: true);
        SetComboSelection(_quickMenuTopLevelHistoryItemsBox, _runtime.Settings.QuickMenuTopLevelHistoryItems.ToString(), refreshSelectionBox: true);
        _quickMenuShowCapturedAtToggle.IsOn = _runtime.Settings.QuickMenuShowCapturedAt;
        _quickMenuShowShortcutHintsToggle.IsOn = _runtime.Settings.QuickMenuShowShortcutHints;
        _startupToggle.IsEnabled = !_runtime.IsSafeMode;
        UpdateCaptureStatus();
        RefreshToggleStateLabels();
        RefreshLocalizedTextBlocks();
        EnsureHotkeyComboItem(_runtime.Settings.Hotkey);
        SetComboSelection(_hotkeyBox, _runtime.Settings.Hotkey, refreshSelectionBox: true);
        SetComboSelection(_themeBox, _runtime.Settings.Theme, refreshSelectionBox: true);
        SetComboSelection(_localeBox, _runtime.Settings.Locale, refreshSelectionBox: true);
        SetComboSelection(_quickMenuDisplayModeBox, _runtime.Settings.QuickMenuDisplayMode, refreshSelectionBox: true);
        SetComboSelection(_quickMenuImagePreviewSizeBox, _runtime.Settings.QuickMenuImagePreviewSize, refreshSelectionBox: true);
        RefreshShortcutButton(_quickMenuSearchShortcutBox, nameof(QuickMenuShortcutSettings.Search));
        RefreshShortcutButton(_quickMenuPlainTextShortcutBox, nameof(QuickMenuShortcutSettings.PastePlainText));
        RefreshShortcutButton(_quickMenuMaskShortcutBox, nameof(QuickMenuShortcutSettings.ToggleMaskReveal));
        RefreshShortcutButton(_quickMenuCapturedAtShortcutBox, nameof(QuickMenuShortcutSettings.ToggleCapturedAt));
        RefreshQuickMenuPasteOptionChecks();
        UpdateHistoryAccessLockUi();
        UpdateSelectedSnippetText();
        RefreshSnippetTree();
        UpdateHistorySearchStatus(syncControls: !_historySearchDebouncing);
        UpdateHistoryDetail();
        UpdateMaskTestPreview();
        RefreshSettingControlAutomation();
        RefreshSettingDetails();
        UpdateDataDirectoryText();
        _loading = false;
    }

    private void ConfigureAutomationIds()
    {
        SetAutomationId(_navigationView, "MainNavigation");
        SetAutomationId(_contentScroller, "SettingsContentScroller");
        SetAutomationId(_hotkeyBox, "HotkeyComboBox");
        SetAutomationId(_captureHotkeyButton, "ChangeHotkeyButton");
        SetAutomationId(_resetHotkeyButton, "ResetHotkeyButton");
        SetAutomationId(_themeBox, "ThemeComboBox");
        SetAutomationId(_localeBox, "LanguageComboBox");
        SetAutomationId(_startupToggle, "StartupToggle");
        SetAutomationId(_hideSettingsWindowOnStartupToggle, "BackgroundStartupToggle");
        SetAutomationId(_quickMenuTopLevelHistoryItemsBox, "QuickMenuTopLevelCountComboBox");
        SetAutomationId(_quickMenuDisplayModeBox, "QuickMenuDisplayModeComboBox");
        SetAutomationId(_quickMenuImagePreviewSizeBox, "QuickMenuImagePreviewSizeComboBox");
        SetAutomationId(_quickMenuShowCapturedAtToggle, "QuickMenuCapturedAtToggle");
        SetAutomationId(_quickMenuShowShortcutHintsToggle, "QuickMenuShortcutHintsToggle");
        SetAutomationId(_quickMenuSearchShortcutBox, "QuickMenuSearchShortcutInputButton");
        SetAutomationId(_quickMenuPlainTextShortcutBox, "QuickMenuPlainTextShortcutInputButton");
        SetAutomationId(_quickMenuMaskShortcutBox, "QuickMenuMaskShortcutInputButton");
        SetAutomationId(_quickMenuCapturedAtShortcutBox, "QuickMenuCapturedAtShortcutInputButton");
        SetAutomationId(_pauseCaptureToggle, "PauseCaptureToggle");
        SetAutomationId(_captureStatusPill, "CapturePausedSettingsButton");
        SetAutomationId(_diagnosticLoggingToggle, "DiagnosticLoggingToggle");
        SetAutomationId(_autoCheckStoreUpdatesToggle, "AutoCheckStoreUpdatesToggle");
        SetAutomationId(_persistHistoryToggle, "PersistHistoryToggle");
        SetAutomationId(_saveSourceMetadataToggle, "SaveSourceMetadataToggle");
        SetAutomationId(_historyAccessLockToggle, "HistoryAccessLockToggle");
        SetAutomationId(_historyAccessLockTimeoutBox, "HistoryAccessLockTimeoutComboBox");
        SetAutomationId(_historyAccessLockPinButton, "HistoryAccessLockPinButton");
        SetAutomationId(_historyAccessLockResetButton, "HistoryAccessLockResetButton");
        SetAutomationId(_historyAccessLockNowButton, "HistoryAccessLockNowButton");
        SetAutomationId(_maskSensitiveContentToggle, "MaskSensitiveContentToggle");
        SetAutomationId(_maskDefinitionsButton, "MaskDefinitionsButton");
        SetAutomationId(_maskPrefixBox, "MaskVisiblePrefixComboBox");
        SetAutomationId(_maskPatternsBox, "MaskPatternsTextBox");
        SetAutomationId(_maskTestBox, "MaskTestTextBox");
        SetAutomationId(_maskDefinitionsResetButton, "ResetMaskDefinitionsButton");
        SetAutomationId(_maskDefinitionsSaveButton, "SaveMaskDefinitionsButton");
        SetAutomationId(_maskEmailToggle, "MaskEmailToggle");
        SetAutomationId(_maskCreditCardToggle, "MaskCreditCardToggle");
        SetAutomationId(_maskSecretKeywordToggle, "MaskSecretKeywordToggle");
        SetAutomationId(_maskBearerTokenToggle, "MaskBearerTokenToggle");
        SetAutomationId(_maskLongTokenToggle, "MaskLongTokenToggle");
        SetAutomationId(_maskShortAlphanumericCodeToggle, "MaskShortCodeToggle");
        SetAutomationId(_maskPhoneNumberToggle, "MaskPhoneNumberToggle");
        SetAutomationId(_maskCustomPatternToggle, "MaskCustomPatternToggle");
        SetAutomationId(_excludedCaptureAppsBox, "ExcludedCaptureAppsTextBox");
        SetAutomationId(_toggleExcludedCaptureAppsEditorButton, "EditExcludedCaptureAppsButton");
        SetAutomationId(_saveExcludedCaptureAppsButton, "SaveExcludedCaptureAppsButton");
        SetAutomationId(_openLogsButton, "OpenLogsButton");
        SetAutomationId(_clearLogsButton, "ClearLogsButton");
        SetAutomationId(_maxHistoryItemsBox, "MaxHistoryItemsComboBox");
        SetAutomationId(_clipboardCaptureDelayBox, "ClipboardCaptureDelayComboBox");
        SetAutomationId(_historySearchBox, "HistorySearchBox");
        SetAutomationId(_advancedHistorySearchButton, "HistoryFiltersButton");
        SetAutomationId(_clearHistoryFiltersButton, "ClearHistoryFiltersButton");
        SetAutomationId(_historyTypeTextFilter, "HistoryFilterText");
        SetAutomationId(_historyTypeRichFilter, "HistoryFilterRichText");
        SetAutomationId(_historyTypeHtmlFilter, "HistoryFilterHtml");
        SetAutomationId(_historyTypeImageFilter, "HistoryFilterImage");
        SetAutomationId(_historyTypeFileFilter, "HistoryFilterFile");
        SetAutomationId(_historyPinnedFilter, "HistoryFilterPinned");
        SetAutomationId(_historyUrlFilter, "HistoryFilterUrl");
        SetAutomationId(_registerFromHistoryButton, "RegisterHistoryButton");
        SetAutomationId(_manageHistoryButton, "ManageHistoryButton");
        SetAutomationId(_exportHistoryItem, "ExportHistoryButton");
        SetAutomationId(_importHistoryItem, "ImportHistoryButton");
        SetAutomationId(_clearHistoryItem, "ClearHistoryButton");
        SetAutomationId(_historyListView, "HistoryList");
        SetAutomationId(_historySearchStatusText, "HistorySearchStatus");
        SetAutomationId(_historyEmptyText, "HistoryEmptyStatus");
        SetAutomationId(_loadMoreHistoryButton, "LoadMoreHistoryButton");
        SetAutomationId(_resetQuickMenuPasteOptionsButton, "ResetQuickMenuPasteOptionsButton");
        SetAutomationId(_quickMenuPasteOptionsSearchBox, "QuickMenuPasteOptionsSearchBox");
        SetAutomationId(_quickMenuPasteOptionsStatusText, "QuickMenuPasteOptionsStatus");
        SetAutomationId(_snippetSearchBox, "SnippetSearchBox");
        SetAutomationId(_snippetTree, "SnippetTree");
        SetAutomationId(_snippetPreviewBox, "SnippetPreviewTextBox");
        SetAutomationId(_newSnippetButton, "NewSnippetButton");
        SetAutomationId(_saveSnippetButton, "EditSnippetButton");
        SetAutomationId(_copySnippetButton, "CopySnippetButton");
        SetAutomationId(_deleteSnippetButton, "DeleteSnippetButton");
        SetAutomationId(_exportSnippetsButton, "ExportSnippetsButton");
        SetAutomationId(_importSnippetsButton, "ImportSnippetsButton");
        SetAutomationId(_checkStoreUpdateButton, "CheckStoreUpdateButton");
        SetAutomationId(_installStoreUpdateButton, "InstallStoreUpdateButton");
        SetAutomationId(_termsButton, "TermsButton");
        SetAutomationId(_privacyButton, "PrivacyButton");
        SetAutomationId(_licensesButton, "ThirdPartyLicensesButton");
        SetAutomationId(_donationButton, "DonationButton");
        SetAutomationId(_openDataDirectoryButton, "OpenDataDirectoryButton");
        SetAutomationId(_changeDataDirectoryButton, "ChangeDataDirectoryButton");
        SetAutomationId(_resetDataDirectoryButton, "ResetDataDirectoryButton");
        SetAutomationId(_exitApplicationButton, "ExitApplicationButton");
    }

    private static void SetAutomationId(DependencyObject element, string automationId)
    {
        AutomationProperties.SetAutomationId(element, automationId);
    }

    private void BuildUi()
    {
        _root.SizeChanged += (_, e) => UpdateSidebarForWindowWidth(e.NewSize.Width);
        Content = _root;

        _navigationView.IsSettingsVisible = false;
        _navigationView.IsBackButtonVisible = NavigationViewBackButtonVisible.Collapsed;
        _navigationView.PaneDisplayMode = NavigationViewPaneDisplayMode.Left;
        _navigationView.OpenPaneLength = SidebarExpandedWidth;
        _navigationView.CompactPaneLength = SidebarCollapsedWidth;
        _navigationView.IsPaneOpen = true;
        _navigationView.PaneTitle = string.Empty;
        _navigationView.SelectionChanged += async (_, args) =>
        {
            if (_updatingNavSelection || args.SelectedItem is not NavigationViewItem item || item.Tag is not int index)
            {
                return;
            }

            await SelectPageAsync(index);
        };
        _navigationView.PaneOpened += (_, _) =>
        {
            _sidebarCollapsed = false;
            UpdateNavigationPaneFooterVisibility();
        };
        _navigationView.PaneOpening += (_, _) =>
        {
            _sidebarCollapsed = false;
            UpdateNavigationPaneFooterVisibility();
        };
        _navigationView.PaneClosing += (_, _) =>
        {
            _sidebarCollapsed = true;
            UpdateNavigationPaneFooterVisibility();
        };
        _navigationView.PaneClosed += (_, _) =>
        {
            _sidebarCollapsed = true;
            UpdateNavigationPaneFooterVisibility();
        };
        _navigationPaneFooter.Children.Add(_captureStatusPill);
        _navigationPaneFooter.Children.Add(_hotkeyPill);
        _hotkeyText.Margin = new Thickness(8, 0, 8, 4);
        _navigationPaneFooter.Children.Add(_brandHeader);
        _navigationView.PaneFooter = _navigationPaneFooter;
        foreach (var index in Enumerable.Range(0, 7))
        {
            _navItems.Add(CreateNavItem(index));
        }

        // Page indexes stay fixed; only the sidebar placement is grouped:
        // settings pages, then clipboard pages, then donation and about. The pane footer is
        // reserved for the hotkey and brand block, so nothing goes into FooterMenuItems.
        _navigationView.MenuItems.Add(_navSettingsHeader);
        _navigationView.MenuItems.Add(_navItems[0]);
        _navigationView.MenuItems.Add(_navItems[2]);
        _navigationView.MenuItems.Add(_navItems[3]);
        _navigationView.MenuItems.Add(new NavigationViewItemSeparator());
        _navigationView.MenuItems.Add(_navClipboardHeader);
        _navigationView.MenuItems.Add(_navItems[1]);
        _navigationView.MenuItems.Add(_navItems[4]);
        _navigationView.MenuItems.Add(new NavigationViewItemSeparator());
        _navigationView.MenuItems.Add(_navSupportHeader);
        _navigationView.MenuItems.Add(_navItems[5]);
        _navigationView.MenuItems.Add(_navItems[6]);

        _contentScroller.MinWidth = ContentMinWidth;
        _contentScroller.Padding = new Thickness(36, 30, 36, 16);
        _contentScroller.HorizontalScrollBarVisibility = ScrollBarVisibility.Auto;
        _contentScroller.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
        var contentHost = new Grid { HorizontalAlignment = HorizontalAlignment.Left, MinWidth = ContentMinWidth };
        _contentScroller.Content = contentHost;
        _contentScroller.SizeChanged += (_, e) =>
        {
            UpdateSettingsPageWidth(Math.Max(0, e.NewSize.Width - _contentScroller.Padding.Left - _contentScroller.Padding.Right));
        };
        contentHost.Children.Add(_generalPage);
        contentHost.Children.Add(_historyPage);
        contentHost.Children.Add(_historySettingsPage);
        contentHost.Children.Add(_advancedPage);
        contentHost.Children.Add(_snippetPage);
        contentHost.Children.Add(_donationPage);
        contentHost.Children.Add(_aboutPage);
        _navigationView.Content = _contentScroller;
        _root.Children.Add(_navigationView);

        BuildGeneralPage();
        BuildHistoryPage();
        BuildHistorySettingsPage();
        BuildAdvancedPage();
        BuildSnippetPage();
        BuildDonationPage();
        BuildAboutPage();
        SelectPage(0);
    }

    private void BuildGeneralPage()
    {
        _generalPage.Children.Add(PageHeader(_generalHeaderText, _generalDescriptionText));
        _generalPage.Children.Add(SectionHeader("ActivationSection"));
        foreach (var hotkey in HotkeyGesture.Presets.Select(preset => preset.ToString()))
        {
            _hotkeyBox.Items.Add(new ComboBoxItem { Content = hotkey, Tag = hotkey });
        }

        _hotkeyBox.SelectionChanged += async (_, _) =>
        {
            if (_loading || (_hotkeyBox.SelectedItem as ComboBoxItem)?.Tag is not string hotkey) return;
            await TryApplyHotkeyAsync(hotkey);
        };
        _captureHotkeyButton.Click += async (_, _) => await CaptureCustomHotkeyAsync();
        _resetHotkeyButton.Click += async (_, _) => await ConfirmAndResetHotkeyAsync();
        var hotkeyControls = SettingActionPanel(600);
        _hotkeyBox.MinWidth = 180;
        AlignSettingControl(_hotkeyBox);
        AlignSettingControl(_captureHotkeyButton);
        ConfigureShortcutResetButton(_resetHotkeyButton);
        hotkeyControls.Children.Add(_hotkeyBox);
        hotkeyControls.Children.Add(ShortcutControlPair(_captureHotkeyButton, _resetHotkeyButton));
        _generalPage.Children.Add(SettingCard("Hotkey", "HotkeyDescription", hotkeyControls));

        _startupToggle.Toggled += (_, _) => _ = SetStartupAsyncSafely();
        _generalPage.Children.Add(SettingCard("Startup", "StartupDescription", _startupToggle));
        _hideSettingsWindowOnStartupToggle.Toggled += (_, _) => SaveStartupWindowOptions();
        _generalPage.Children.Add(SettingCard("HideSettingsWindowOnStartup", "HideSettingsWindowOnStartupDescription", _hideSettingsWindowOnStartupToggle));

        _generalPage.Children.Add(SectionHeader("AppearanceSection"));
        _themeBox.Items.Add(new ComboBoxItem { Tag = "system" });
        _themeBox.Items.Add(new ComboBoxItem { Tag = "light" });
        _themeBox.Items.Add(new ComboBoxItem { Tag = "dark" });
        _themeBox.SelectionChanged += (_, _) =>
        {
            if (_loading || (_themeBox.SelectedItem as ComboBoxItem)?.Tag is not string theme) return;
            _runtime.SetTheme(theme);
            ApplyTheme();
        };
        _generalPage.Children.Add(SettingCard("Theme", "ThemeDescription", _themeBox, showDescription: false));

        _localeBox.Items.Add(new ComboBoxItem { Tag = "system" });
        foreach (var supportedLocale in LocalizationCatalog.SupportedLocales)
        {
            _localeBox.Items.Add(new ComboBoxItem { Tag = supportedLocale.Code });
        }
        _localeBox.SelectionChanged += (_, _) =>
        {
            if (_loading || (_localeBox.SelectedItem as ComboBoxItem)?.Tag is not string locale) return;
            _runtime.SetLocale(locale);
            RefreshTexts();
        };
        _generalPage.Children.Add(SettingCard("Language", "LanguageDescription", _localeBox, showDescription: false));

        _generalPage.Children.Add(SectionHeader("QuickMenuSection"));
        foreach (var mode in new[] { "default", "rich" })
        {
            _quickMenuDisplayModeBox.Items.Add(new ComboBoxItem { Tag = mode });
        }

        _quickMenuDisplayModeBox.Width = 180;
        _quickMenuDisplayModeBox.SelectionChanged += (_, _) => ChangeQuickMenuDisplayMode();
        _generalPage.Children.Add(SettingCard("QuickMenuDisplayMode", "QuickMenuDisplayModeDescription", _quickMenuDisplayModeBox));

        foreach (var count in QuickMenuHistoryBuckets.TopLevelHistoryItemOptions)
        {
            _quickMenuTopLevelHistoryItemsBox.Items.Add(new ComboBoxItem { Tag = count.ToString() });
        }

        _quickMenuTopLevelHistoryItemsBox.Width = 180;
        _quickMenuTopLevelHistoryItemsBox.SelectionChanged += (_, _) => ChangeQuickMenuTopLevelHistoryItems();
        _generalPage.Children.Add(SettingCard("QuickMenuTopLevelHistoryItems", "QuickMenuTopLevelHistoryItemsDescription", _quickMenuTopLevelHistoryItemsBox));

        foreach (var size in new[] { "none", "small", "medium", "large" })
        {
            _quickMenuImagePreviewSizeBox.Items.Add(new ComboBoxItem { Tag = size });
        }

        _quickMenuImagePreviewSizeBox.Width = 180;
        _quickMenuImagePreviewSizeBox.SelectionChanged += (_, _) => ChangeQuickMenuImagePreviewSize();
        _generalPage.Children.Add(SettingCard("ImagePreviewSize", "ImagePreviewSizeDescription", _quickMenuImagePreviewSizeBox));
        _quickMenuShowCapturedAtToggle.Toggled += (_, _) => SaveQuickMenuDisplayOptions();
        _generalPage.Children.Add(SettingCard("QuickMenuShowCapturedAt", "QuickMenuShowCapturedAtDescription", _quickMenuShowCapturedAtToggle));
        _quickMenuShowShortcutHintsToggle.Toggled += (_, _) => SaveQuickMenuDisplayOptions();
        _generalPage.Children.Add(SettingCard("QuickMenuShowShortcutHints", "QuickMenuShowShortcutHintsDescription", _quickMenuShowShortcutHintsToggle));

        _generalPage.Children.Add(SectionHeader("StorageSection"));
        _generalPage.Children.Add(BuildDataDirectoryCard());

        _generalPage.Children.Add(SectionHeader("QuickMenuShortcutsSection"));
        _generalPage.Children.Add(BuildQuickMenuShortcutsPanel());
    }

    private void BuildAdvancedPage()
    {
        _advancedPage.Children.Add(PageHeader(_advancedHeaderText, _advancedDescriptionText));
        _advancedPage.Children.Add(SectionHeader("QuickMenuPasteOptionsSection"));
        _advancedPage.Children.Add(BuildQuickMenuPasteOptionsPanel());
        _advancedPage.Children.Add(SectionHeader("DiagnosticLoggingSection"));
        _advancedPage.Children.Add(BuildDiagnosticLoggingCard());
    }

    private UIElement BuildQuickMenuPasteOptionsPanel()
    {
        var panel = new StackPanel { Spacing = 14 };
        var introduction = new Grid { ColumnSpacing = 16 };
        introduction.ColumnDefinitions.Add(new ColumnDefinition());
        introduction.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var introductionText = new StackPanel { Spacing = 4 };
        AttachSettingDetails(_quickMenuPasteOptionsSearchBox, "QuickMenuPasteOptionsDescription");
        introductionText.Children.Add(_quickMenuPasteOptionsStatusText);
        introduction.Children.Add(introductionText);
        _resetQuickMenuPasteOptionsButton.HorizontalAlignment = HorizontalAlignment.Right;
        _resetQuickMenuPasteOptionsButton.VerticalAlignment = VerticalAlignment.Center;
        _resetQuickMenuPasteOptionsButton.Click += (_, _) => ResetQuickMenuPasteOptionsToDefaults();
        Grid.SetColumn(_resetQuickMenuPasteOptionsButton, 1);
        introduction.Children.Add(_resetQuickMenuPasteOptionsButton);
        panel.Children.Add(introduction);

        _quickMenuPasteOptionsSearchHost.Height = SearchControlHeight;
        _quickMenuPasteOptionsSearchBox.Height = SearchControlHeight;
        _quickMenuPasteOptionsSearchBox.MinHeight = SearchControlHeight;
        _quickMenuPasteOptionsSearchBox.Padding = new Thickness(34, 4, 4, 0);
        _quickMenuPasteOptionsSearchBox.VerticalContentAlignment = VerticalAlignment.Center;
        _quickMenuPasteOptionsSearchBox.HorizontalAlignment = HorizontalAlignment.Stretch;
        _quickMenuPasteOptionsSearchBox.TextChanged += (_, _) => FilterQuickMenuPasteOptions();
        _quickMenuPasteOptionsSearchIcon.Glyph = "\uE721";
        _quickMenuPasteOptionsSearchIcon.FontFamily = new FontFamily("Segoe Fluent Icons");
        _quickMenuPasteOptionsSearchIcon.FontSize = 14;
        _quickMenuPasteOptionsSearchIcon.Foreground = DescriptionBrush();
        _quickMenuPasteOptionsSearchIcon.IsHitTestVisible = false;
        _quickMenuPasteOptionsSearchIcon.HorizontalAlignment = HorizontalAlignment.Left;
        _quickMenuPasteOptionsSearchIcon.VerticalAlignment = VerticalAlignment.Center;
        _quickMenuPasteOptionsSearchIcon.Margin = new Thickness(12, 0, 0, 0);
        _quickMenuPasteOptionsSearchHost.Children.Add(_quickMenuPasteOptionsSearchBox);
        _quickMenuPasteOptionsSearchHost.Children.Add(_quickMenuPasteOptionsSearchIcon);
        panel.Children.Add(_quickMenuPasteOptionsSearchHost);

        panel.Children.Add(BuildQuickMenuPasteOptionGroup(
            "QuickMenuPasteOptionsCommonGroup",
            [
                (QuickMenuPasteOptionIds.PasteOriginal, "PasteOriginal"),
                (QuickMenuPasteOptionIds.TogglePin, "QuickMenuPasteOptionTogglePin")
            ]));
        panel.Children.Add(BuildQuickMenuPasteOptionGroup(
            "QuickMenuPasteOptionsTextGroup",
            [
                (QuickMenuPasteOptionIds.PastePlain, "PastePlain"),
                (QuickMenuPasteOptionIds.EditAndPaste, "EditAndPaste"),
                (QuickMenuPasteOptionIds.PasteNoLineBreaks, "PasteNoLineBreaks"),
                (QuickMenuPasteOptionIds.PasteUppercase, "PasteUppercase"),
                (QuickMenuPasteOptionIds.PasteLowercase, "PasteLowercase"),
                (QuickMenuPasteOptionIds.PasteTrimmed, "PasteTrimmed"),
                (QuickMenuPasteOptionIds.PasteJsonString, "PasteJsonString"),
                (QuickMenuPasteOptionIds.PasteExtractUrls, "PasteExtractUrls"),
                (QuickMenuPasteOptionIds.PasteFormattedJson, "PasteFormattedJson")
            ]));
        panel.Children.Add(BuildQuickMenuPasteOptionGroup(
            "QuickMenuPasteOptionsImageGroup",
            [
                (QuickMenuPasteOptionIds.PasteImageOriginal, "PasteImageOriginal"),
                (QuickMenuPasteOptionIds.PasteImagePng, "PasteImagePng"),
                (QuickMenuPasteOptionIds.PasteImageJpeg, "PasteImageJpeg"),
                (QuickMenuPasteOptionIds.PasteImageResizeHalf, "PasteImageResizeHalf"),
                (QuickMenuPasteOptionIds.PasteImageFile, "PasteImageFile"),
                (QuickMenuPasteOptionIds.CopyImageOnly, "CopyImageOnly")
            ]));
        panel.Children.Add(BuildQuickMenuPasteOptionGroup(
            "QuickMenuPasteOptionsFileGroup",
            [
                (QuickMenuPasteOptionIds.PasteFilePaths, "PasteFilePaths"),
                (QuickMenuPasteOptionIds.PasteFileNames, "PasteFileNames"),
                (QuickMenuPasteOptionIds.PasteFileNamesWithoutExtension, "PasteFileNamesWithoutExtension"),
                (QuickMenuPasteOptionIds.PasteFileDirectories, "PasteFileDirectories")
            ]));
        return FlatSettingsBlock(panel);
    }

    private UIElement BuildQuickMenuPasteOptionGroup(string titleKey, IReadOnlyList<(string Id, string LabelKey)> options)
    {
        var group = new StackPanel { Spacing = 0 };
        for (var i = 0; i < options.Count; i++)
        {
            group.Children.Add(QuickMenuPasteOptionRow(options[i].Id, options[i].LabelKey));
            if (i < options.Count - 1)
            {
                group.Children.Add(RowSeparator());
            }
        }

        var expander = new Expander
        {
            Header = _runtime.Translate(titleKey),
            Content = group,
            HorizontalAlignment = HorizontalAlignment.Stretch,
            HorizontalContentAlignment = HorizontalAlignment.Stretch,
            IsExpanded = titleKey is "QuickMenuPasteOptionsCommonGroup"
        };
        SetAutomationId(expander, titleKey switch
        {
            "QuickMenuPasteOptionsCommonGroup" => "QuickMenuOptionsCommonGroup",
            "QuickMenuPasteOptionsTextGroup" => "QuickMenuOptionsTextGroup",
            "QuickMenuPasteOptionsImageGroup" => "QuickMenuOptionsImageGroup",
            "QuickMenuPasteOptionsFileGroup" => "QuickMenuOptionsFileGroup",
            _ => $"QuickMenuOptions{_quickMenuPasteOptionGroups.Count}Group"
        });
        _quickMenuPasteOptionGroups.Add((titleKey, expander, options));
        return expander;
    }

    private UIElement QuickMenuPasteOptionRow(string optionId, string labelKey)
    {
        var row = new Grid
        {
            Padding = new Thickness(10, 7, 10, 7),
            ColumnSpacing = 12,
            VerticalAlignment = VerticalAlignment.Center
        };
        row.ColumnDefinitions.Add(new ColumnDefinition());
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        row.Children.Add(LocalizedText(labelKey, wrapping: TextWrapping.Wrap));

        var toggle = CompactToggle();
        SetAutomationId(toggle, $"QuickMenuOption_{optionId.Replace("-", "_", StringComparison.Ordinal)}");
        toggle.Toggled += (_, _) => SaveQuickMenuPasteOption(toggle, optionId);
        _quickMenuPasteOptionToggles[optionId] = (toggle, labelKey, row);
        var toggleHost = ToggleActionHost(toggle);
        Grid.SetColumn(toggleHost, 1);
        row.Children.Add(toggleHost);
        return row;
    }

    private UIElement BuildQuickMenuShortcutsPanel()
    {
        ConfigureShortcutInput(_quickMenuSearchShortcutBox, nameof(QuickMenuShortcutSettings.Search), "QuickMenuShortcutSearch");
        ConfigureShortcutInput(_quickMenuPlainTextShortcutBox, nameof(QuickMenuShortcutSettings.PastePlainText), "QuickMenuShortcutPastePlainText");
        ConfigureShortcutInput(_quickMenuMaskShortcutBox, nameof(QuickMenuShortcutSettings.ToggleMaskReveal), "QuickMenuShortcutToggleMask");
        ConfigureShortcutInput(_quickMenuCapturedAtShortcutBox, nameof(QuickMenuShortcutSettings.ToggleCapturedAt), "QuickMenuShortcutToggleCapturedAt");

        var rows = new StackPanel { Spacing = 0 };
        rows.Children.Add(SectionHeader("QuickMenuEditableShortcutsSection", isSubsection: true));
        rows.Children.Add(ShortcutSettingRow("QuickMenuShortcutSearch", "QuickMenuShortcutSearchDescription", _quickMenuSearchShortcutBox, nameof(QuickMenuShortcutSettings.Search)));
        rows.Children.Add(RowSeparator(0));
        rows.Children.Add(ShortcutSettingRow("QuickMenuShortcutPastePlainText", "QuickMenuShortcutPastePlainTextDescription", _quickMenuPlainTextShortcutBox, nameof(QuickMenuShortcutSettings.PastePlainText)));
        rows.Children.Add(RowSeparator(0));
        rows.Children.Add(ShortcutSettingRow("QuickMenuShortcutToggleMask", "QuickMenuShortcutToggleMaskDescription", _quickMenuMaskShortcutBox, nameof(QuickMenuShortcutSettings.ToggleMaskReveal)));
        rows.Children.Add(RowSeparator(0));
        rows.Children.Add(ShortcutSettingRow("QuickMenuShortcutToggleCapturedAt", "QuickMenuShortcutToggleCapturedAtDescription", _quickMenuCapturedAtShortcutBox, nameof(QuickMenuShortcutSettings.ToggleCapturedAt)));
        rows.Children.Add(SectionHeader("QuickMenuFixedShortcutsSection", isSubsection: true));
        rows.Children.Add(ShortcutReadOnlyRow("QuickMenuShortcutImagePreview", "QuickMenuShortcutImagePreviewDescription", "Space"));
        rows.Children.Add(RowSeparator(0));
        rows.Children.Add(ShortcutReadOnlyRow("QuickMenuShortcutImagePreviewCopy", "QuickMenuShortcutImagePreviewCopyDescription", "Ctrl+C / Ctrl+X"));
        rows.Children.Add(RowSeparator(0));
        rows.Children.Add(ShortcutReadOnlyRow("QuickMenuShortcutImagePreviewZoom", "QuickMenuShortcutImagePreviewZoomDescription", "Ctrl++ / Ctrl+- / Ctrl+0"));
        rows.Children.Add(RowSeparator(0));
        rows.Children.Add(ShortcutReadOnlyRow("QuickMenuShortcutNavigate", "QuickMenuShortcutNavigateDescription", "\u2191 / \u2193 / \u2190 / \u2192"));
        rows.Children.Add(RowSeparator(0));
        rows.Children.Add(ShortcutReadOnlyRow("QuickMenuShortcutConfirm", "QuickMenuShortcutConfirmDescription", "Enter"));
        rows.Children.Add(RowSeparator(0));
        rows.Children.Add(ShortcutReadOnlyRow("QuickMenuShortcutCancel", "QuickMenuShortcutCancelDescription", "Esc"));
        return FlatSettingsBlock(rows);
    }

    private void ConfigureShortcutInput(Button button, string action, string titleKey)
    {
        button.Tag = titleKey;
        button.MinWidth = 150;
        AlignSettingControl(button);
        var reset = new Button();
        ConfigureShortcutResetButton(reset);
        SetAutomationId(reset, $"QuickMenu{action}ShortcutResetButton");
        _shortcutResetButtons.Add(action, reset);
        reset.Click += async (_, _) =>
        {
            if (_loading || !reset.IsEnabled) return;
            reset.IsEnabled = false;
            try
            {
                var result = _runtime.ResetQuickMenuShortcut(action);
                if (result != ShortcutInputResult.Valid)
                    await ShowMessageDialogAsync(_runtime.Translate(titleKey), ShortcutValidationMessage(result), _runtime.Translate("Close"));
                else
                    button.Focus(FocusState.Programmatic);
            }
            finally
            {
                RefreshTexts();
            }
        };
        button.Click += async (_, _) =>
        {
            if (_loading) return;
            var shortcut = await PromptForShortcutAsync(action, titleKey, button);
            if (shortcut is null) return;
            var result = _runtime.SetQuickMenuShortcut(action, shortcut);
            if (result != ShortcutInputResult.Valid)
                await ShowMessageDialogAsync(_runtime.Translate(titleKey), ShortcutValidationMessage(result), _runtime.Translate("Close"));
            RefreshTexts();
        };
    }

    private void RefreshShortcutButton(Button button, string action)
    {
        var shortcut = QuickMenuShortcutPolicy.Get(_runtime.Settings.QuickMenuShortcuts, action);
        button.Content = shortcut;
        if (button.Tag is string titleKey)
        {
            var label = $"{_runtime.Translate(titleKey)}: {shortcut}. {_runtime.Translate("CaptureHotkey")}";
            AutomationProperties.SetName(button, label);
            ToolTipService.SetToolTip(button, label);
            if (_shortcutResetButtons.TryGetValue(action, out var reset))
                RefreshShortcutResetButton(reset, titleKey, QuickMenuShortcutPolicy.DefaultFor(action), shortcut);
        }
    }

    private static void ConfigureShortcutResetButton(Button reset)
    {
        AlignSettingControl(reset);
        reset.Width = SettingControlHeight;
        reset.MinWidth = SettingControlHeight;
        reset.Padding = new Thickness(0);
        reset.HorizontalAlignment = HorizontalAlignment.Right;
        reset.HorizontalContentAlignment = HorizontalAlignment.Center;
        reset.VerticalContentAlignment = VerticalAlignment.Center;
    }

    private void RefreshShortcutResetButton(Button reset, string titleKey, string defaultShortcut, string currentShortcut, bool needsSave = false)
    {
        var label = string.Format(_runtime.Translate("ResetShortcutToDefault"), _runtime.Translate(titleKey), defaultShortcut);
        SetIconButton(reset, "\uE777", label);
        reset.IsEnabled = needsSave || !string.Equals(currentShortcut, defaultShortcut, StringComparison.OrdinalIgnoreCase);
    }

    private static Grid ShortcutControlPair(FrameworkElement input, Button reset)
    {
        var controls = new Grid { ColumnSpacing = 8, HorizontalAlignment = HorizontalAlignment.Right };
        controls.ColumnDefinitions.Add(new ColumnDefinition());
        controls.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        input.HorizontalAlignment = HorizontalAlignment.Stretch;
        controls.Children.Add(input);
        Grid.SetColumn(reset, 1);
        controls.Children.Add(reset);
        return controls;
    }

    private UIElement ShortcutSettingRow(string titleKey, string descriptionKey, FrameworkElement control, string action)
    {
        ApplySettingControlAutomation(control, titleKey, descriptionKey);
        return SettingsRowContent(titleKey, descriptionKey,
            ShortcutControlPair(control, _shortcutResetButtons[action]), showDescription: false);
    }

    private UIElement ShortcutReadOnlyRow(string titleKey, string descriptionKey, string shortcut)
    {
        var keyText = TrackDescriptionText(new TextBlock
        {
            Text = shortcut,
            VerticalAlignment = VerticalAlignment.Center,
            HorizontalAlignment = HorizontalAlignment.Right,
            Foreground = DescriptionBrush(),
            TextAlignment = TextAlignment.Right,
            TextWrapping = TextWrapping.Wrap,
            MaxWidth = 230
        });
        AttachSettingDetails(keyText, descriptionKey);
        return SettingsRowContent(titleKey, descriptionKey, keyText, showDescription: false);
    }

    private Border RowSeparator(double inset = 16)
    {
        var separator = new Border
        {
            Height = 1,
            Margin = new Thickness(inset, 0, inset, 0),
            Background = RowSeparatorBrush()
        };
        _rowSeparators.Add(separator);
        return separator;
    }

    private void BuildHistoryPage()
    {
        _historyPage.Children.Add(PageHeader(_historyHeaderText, _historyDescriptionText));
        var management = new MenuFlyout();
        management.Items.Add(_exportHistoryItem);
        management.Items.Add(_importHistoryItem);
        management.Items.Add(new MenuFlyoutSeparator());
        management.Items.Add(_clearHistoryItem);
        _manageHistoryButton.Flyout = management;
        _manageHistoryButton.HorizontalAlignment = HorizontalAlignment.Left;
        _historyPausedPanel.Children.Add(_historyPausedText);
        _historyPausedPanel.Children.Add(_historyResumeButton);
        _historyResumeButton.Click += (_, _) => _pauseCaptureToggle.IsOn = false;
        SetAutomationId(_historyResumeButton, "HistoryResumeButton");
        _historyPage.Children.Add(_historyPausedPanel);
        _historyPage.Children.Add(BuildHistorySearchPanel());
        _historyListView.SelectionMode = ListViewSelectionMode.Single;
        _historyListView.HorizontalAlignment = HorizontalAlignment.Stretch;
        // Constrain the virtualized list independently from the outer page scroll.
        _historyListView.MaxHeight = 430;
        _historyListView.SelectionChanged += (_, _) =>
        {
            if (_historyListView.SelectedItem is ListViewItem { Tag: HistoryItemViewModel item })
            {
                _selectedHistoryId = item.Id;
            }
            else
            {
                _selectedHistoryId = null;
            }

            UpdateHistoryActionButtons();
        };
        _historyEmptyText.Margin = new Thickness(4, 6, 4, 6);
        _loadMoreHistoryButton.HorizontalAlignment = HorizontalAlignment.Left;
        _historyListHost.Children.Add(_historyListView);
        _historyListHost.Children.Add(_historyEmptyText);
        _historyListHost.Children.Add(_loadMoreHistoryButton);

        _registerFromHistoryButton.Click += (_, _) => RegisterSelectedHistory();
        _clearHistoryItem.Click += async (_, _) => await ConfirmAndClearHistoryAsync();
        _loadMoreHistoryButton.Click += (_, _) => LoadMoreHistory();
        _exportHistoryItem.Click += async (_, _) => await ExportHistoryAsync();
        _importHistoryItem.Click += async (_, _) => await ImportHistoryAsync();
        _registerFromHistoryButton.HorizontalAlignment = HorizontalAlignment.Left;
        _historyPage.Children.Add(_historySearchStatusText);
        BuildHistoryDetailPanel();
        _historyMasterBorder = Card(_historyListHost, new Thickness(4, 4, 4, 8));
        _historyDetailBorder = Card(_historyDetailPanel, new Thickness(16));
        _historyLayoutGrid.Children.Add(_historyMasterBorder);
        _historyLayoutGrid.Children.Add(_historyDetailBorder);
        _historyPage.Children.Add(_historyLayoutGrid);
        LayoutHistoryAndSnippetPanels(SettingsPageMaxWidth);
    }

    private void BuildHistoryDetailPanel()
    {
        TrackDescriptionText(_historyDetailMeta, _historyCopyStatus);
        _historyDetailTitle.Text = _runtime.Translate("HistoryDetailTitle");
        _historyDetailTitle.TextWrapping = TextWrapping.Wrap;
        _historyDetailMeta.TextWrapping = TextWrapping.Wrap;
        _historyDetailText.HorizontalAlignment = HorizontalAlignment.Stretch;
        ScrollViewer.SetVerticalScrollBarVisibility(_historyDetailText, ScrollBarVisibility.Auto);
        SetAutomationId(_historyDetailText, "HistoryDetailPreview");
        SetAutomationId(_historyCopyButton, "HistoryCopyButton");
        SetAutomationId(_historyPinButton, "HistoryPinButton");
        SetAutomationId(_historyMoreButton, "HistoryMoreButton");
        AutomationProperties.SetLiveSetting(_historyCopyStatus, AutomationLiveSetting.Polite);

        _historyCopyButton.Click += async (_, _) =>
        {
            if (_historyCopyPending || _historyDetailItem is not { } current || !CanActOnSelectedHistory(current.Id))
                return;
            _historyCopyPending = true;
            _historyCopyButton.IsEnabled = false;
            var version = _runtime.ProtectedAccessVersion;
            try
            {
                var copied = await _runtime.CopyHistoryItemAsync(current.Id);
                if (_runtime.CanUseProtectedData(version) && _historyDetailItem?.Id == current.Id)
                    _historyCopyStatus.Text = _runtime.Translate(copied ? "ImagePreviewFeedbackCopy" : "HistoryCopyFailed");
            }
            finally
            {
                _historyCopyPending = false;
                UpdateHistoryDetail();
            }
        };
        _historyPinButton.Click += (_, _) =>
        {
            if (_historyDetailItem is { } current && CanActOnSelectedHistory(current.Id))
                _runtime.TogglePinnedHistoryItem(current.Id);
        };
        SetCommandButton(_historyCopyButton, "\uE8C8", _runtime.Translate("Copy"));
        if (Application.Current.Resources["AccentButtonStyle"] is Style accent)
            _historyCopyButton.Style = accent;
        SetCommandButton(_historyMoreButton, "\uE712", _runtime.Translate("PasteOptions"));
        _historyDetailActionGrid.Children.Add(_historyCopyButton);
        _historyDetailActionGrid.Children.Add(_historyPinButton);
        _historyDetailActionGrid.Children.Add(_registerFromHistoryButton);
        _historyDetailActionGrid.Children.Add(_historyMoreButton);
        _historyDetailPanel.Children.Add(_historyDetailTitle);
        _historyDetailPanel.Children.Add(_historyDetailMeta);
        _historyDetailPanel.Children.Add(_historyDetailText);
        _historyDetailPanel.Children.Add(_historyDetailImage);
        _historyDetailPanel.Children.Add(_historyDetailActionGrid);
        _historyDetailPanel.Children.Add(_historyCopyStatus);
    }

    private void UpdateHistoryDetail()
    {
        var item = _historyListView.SelectedItem is ListViewItem { Tag: HistoryItemViewModel selected }
            && CanActOnSelectedHistory(selected.Id) ? selected : null;
        _historyDetailTitle.Text = _runtime.Translate("HistoryDetailTitle");
        AutomationProperties.SetName(_historyDetailText, _runtime.Translate("HistoryDetailTitle"));
        SetCommandButton(_historyCopyButton, "\uE8C8", _runtime.Translate("Copy"));
        SetCommandButton(_historyMoreButton, "\uE712", _runtime.Translate("PasteOptions"));
        SetCommandButton(_historyPinButton, item is not null && _runtime.IsHistoryPinned(item.Id) ? "\uE77A" : "\uE718",
            _runtime.Translate(item is not null && _runtime.IsHistoryPinned(item.Id) ? "UnpinHistory" : "PinHistory"));
        _historyCopyButton.IsEnabled = item is not null && !_historyCopyPending;
        _historyPinButton.IsEnabled = _historyMoreButton.IsEnabled = item is not null;
        if (!ReferenceEquals(item, _historyDetailItem))
        {
            _historyDetailItem = item;
            _historyCopyStatus.Text = string.Empty;
            _historyDetailImage.Content = null;
            _historyMoreButton.Flyout = null;
            _historyDetailMeta.Text = item is null ? string.Empty : $"{item.FormatSummary}  ·  {item.CapturedAtText}";
            _historyDetailText.Text = item is not null && FindDisplayedHistoryItem(item.Id) is { } snapshot
                ? _runtime.GetHistoryDetailDisplayText(snapshot, item.Preview) : string.Empty;
            if (item is not null)
            {
                var diskOnly = _historySearchMatches is not null && _runtime.History.Find(item.Id) is null;
                _historyMoreButton.Flyout = CreateHistoryContextFlyout(item.Id, diskOnly);
                if (item.IsImage)
                    _historyDetailImage.Content = HistoryPreviewSlot(item, 200, 120, diskOnly);
            }
        }
        _historyDetailImage.Visibility = item?.IsImage == true ? Visibility.Visible : Visibility.Collapsed;
        _historyDetailText.Visibility = item?.IsImage == true ? Visibility.Collapsed : Visibility.Visible;
        _historyDetailActionGrid.Visibility = item is null ? Visibility.Collapsed : Visibility.Visible;
        _historyDetailText.PlaceholderText = _runtime.Translate(_runtime.RequiresHistoryAccessUnlock ? "UnlockHistoryAccess" : "HistoryDetailEmpty");
    }

    private void LayoutHistoryAndSnippetPanels(double width)
    {
        // Stack below the list at compact widths. Avoid hiding the selected item or moving keyboard focus.
        var compact = width < 700;
        var cols = width < 440 || (!compact && width < 820) ? 1 : 2;
        if (_historyAdaptiveLayout == (compact, cols)) return;
        _historyAdaptiveLayout = (compact, cols);
        if (_historyMasterBorder is not null && _historyDetailBorder is not null)
        {
            _historyLayoutGrid.ColumnDefinitions.Clear();
            _historyLayoutGrid.RowDefinitions.Clear();
            _historyLayoutGrid.ColumnDefinitions.Add(new ColumnDefinition());
            if (compact)
            {
                _historyLayoutGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                _historyLayoutGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                Grid.SetColumn(_historyDetailBorder, 0);
                Grid.SetRow(_historyDetailBorder, 1);
                _historyListView.MaxHeight = 260;
            }
            else
            {
                _historyLayoutGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(0.9, GridUnitType.Star) });
                Grid.SetColumn(_historyDetailBorder, 1);
                Grid.SetRow(_historyDetailBorder, 0);
                _historyListView.MaxHeight = 430;
            }
        }

        LayoutHistoryToolbar(compact);
        LayoutSnippetToolbar(compact);
        _historyDetailActionGrid.ColumnDefinitions.Clear();
        _historyDetailActionGrid.RowDefinitions.Clear();
        for (int col = 0; col < cols; col++)
            _historyDetailActionGrid.ColumnDefinitions.Add(new ColumnDefinition());
        for (int rowIndex = 0; rowIndex < (4 + cols - 1) / cols; rowIndex++)
            _historyDetailActionGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        for (int i = 0; i < _historyDetailActionGrid.Children.Count; i++)
        {
            var child = (FrameworkElement)_historyDetailActionGrid.Children[i];
            child.HorizontalAlignment = HorizontalAlignment.Stretch;
            Grid.SetColumn(child, i % cols);
            Grid.SetRow(child, i / cols);
        }
    }

    private void LayoutHistoryToolbar(bool compact)
    {
        _historySearchRow.ColumnDefinitions.Clear();
        _historySearchRow.RowDefinitions.Clear();
        _historySearchRow.ColumnDefinitions.Add(new ColumnDefinition());
        if (compact)
        {
            _historySearchRow.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            _historySearchRow.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            _historySearchRow.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            Grid.SetRow(_advancedHistorySearchButton, 1);
            Grid.SetColumn(_advancedHistorySearchButton, 0);
            Grid.SetRow(_manageHistoryButton, 2);
            Grid.SetColumn(_manageHistoryButton, 0);
        }
        else
        {
            _historySearchRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            _historySearchRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            Grid.SetRow(_advancedHistorySearchButton, 0);
            Grid.SetColumn(_advancedHistorySearchButton, 1);
            Grid.SetRow(_manageHistoryButton, 0);
            Grid.SetColumn(_manageHistoryButton, 2);
        }
    }

    private void LayoutSnippetToolbar(bool compact)
    {
        _snippetToolbarGrid.ColumnDefinitions.Clear();
        _snippetToolbarGrid.RowDefinitions.Clear();
        _snippetToolbarGrid.ColumnDefinitions.Add(new ColumnDefinition());
        if (compact)
        {
            for (int i = 0; i < 4; i++)
                _snippetToolbarGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            Grid.SetRow(_newSnippetButton, 0);
            Grid.SetRow(_snippetSearchHost, 1);
            Grid.SetRow(_importSnippetsButton, 2);
            Grid.SetRow(_exportSnippetsButton, 3);
            Grid.SetColumn(_newSnippetButton, 0);
            Grid.SetColumn(_snippetSearchHost, 0);
            Grid.SetColumn(_importSnippetsButton, 0);
            Grid.SetColumn(_exportSnippetsButton, 0);
        }
        else
        {
            _snippetToolbarGrid.ColumnDefinitions.Clear();
            _snippetToolbarGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            _snippetToolbarGrid.ColumnDefinitions.Add(new ColumnDefinition());
            _snippetToolbarGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            _snippetToolbarGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            Grid.SetRow(_newSnippetButton, 0);
            Grid.SetRow(_snippetSearchHost, 0);
            Grid.SetRow(_importSnippetsButton, 0);
            Grid.SetRow(_exportSnippetsButton, 0);
            Grid.SetColumn(_newSnippetButton, 0);
            Grid.SetColumn(_snippetSearchHost, 1);
            Grid.SetColumn(_importSnippetsButton, 2);
            Grid.SetColumn(_exportSnippetsButton, 3);
        }
    }

    private void BuildHistorySettingsPage()
    {
        _historySettingsPage.Children.Add(PageHeader(_historySettingsHeaderText, _historySettingsDescriptionText));
        _historySettingsPage.Children.Add(SectionHeader("HistoryRecordingSection"));
        foreach (var toggle in new[] { _pauseCaptureToggle, _persistHistoryToggle, _saveSourceMetadataToggle, _maskSensitiveContentToggle })
        {
            toggle.Toggled += async (_, _) => await SaveHistoryOptionsAsync();
        }

        _historySettingsPage.Children.Add(SettingCard("PauseCapture", "PauseCaptureDescription", _pauseCaptureToggle, showDescription: true));
        _capturePausePendingText.Visibility = Visibility.Collapsed;
        _capturePausePendingText.TextWrapping = TextWrapping.Wrap;
        _historySettingsPage.Children.Add(_capturePausePendingText);
        _savePausedCaptureButton.Visibility = Visibility.Collapsed;
        _savePausedCaptureButton.Click += async (_, _) => await SaveHistoryOptionsAsync();
        SetAutomationId(_savePausedCaptureButton, "SavePausedCaptureButton");
        _historySettingsPage.Children.Add(_savePausedCaptureButton);
        _historySettingsPage.Children.Add(BuildExcludedCaptureApplicationsCard());
        _clipboardCaptureDelayBox.Width = 180;
        foreach (var delay in new[] { 0, 50, 100, 150, 250, 500, 1000 })
        {
            _clipboardCaptureDelayBox.Items.Add(new ComboBoxItem { Tag = delay.ToString() });
        }

        _clipboardCaptureDelayBox.SelectionChanged += (_, _) => ChangeClipboardCaptureDelay();
        _historySettingsPage.Children.Add(SettingCard("ClipboardCaptureDelay", "ClipboardCaptureDelayDescription", _clipboardCaptureDelayBox));
        _historySettingsPage.Children.Add(SectionHeader("HistoryStorageSection"));
        _historySettingsPage.Children.Add(SettingCard("PersistHistory", "PersistHistoryDescription", _persistHistoryToggle, showDescription: true, summaryKey: "PersistHistorySummary"));
        _historySettingsPage.Children.Add(SettingCard("SaveHistorySourceMetadata", "SaveHistorySourceMetadataDescription", _saveSourceMetadataToggle, showDescription: true, summaryKey: "SourceMetadataSummary"));
        _maxHistoryItemsBox.Width = 180;
        foreach (var count in new[] { 50, 100, 200, 500, 1000 })
        {
            _maxHistoryItemsBox.Items.Add(new ComboBoxItem { Tag = count.ToString(), Content = count.ToString() });
        }

        _maxHistoryItemsBox.SelectionChanged += async (_, _) => await ChangeMaxHistoryItemsAsync();
        _historySettingsPage.Children.Add(SettingCard("MaxHistoryItems", "MaxHistoryItemsDescription", _maxHistoryItemsBox));
        _historySettingsPage.Children.Add(SectionHeader("HistoryDisplayLockSection"));
        _historySettingsPage.Children.Add(BuildHistoryAccessLockCard());
        var maskControls = SettingActionPanel(460);
        maskControls.Children.Add(_maskDefinitionsButton);
        maskControls.Children.Add(ToggleActionHost(_maskSensitiveContentToggle, "MaskSensitiveContent", "MaskSensitiveContentDescription"));
        _maskDefinitionsButton.Click += (_, _) => ToggleMaskDefinitionsPanel();
        _historySettingsPage.Children.Add(SettingCard("MaskSensitiveContent", "MaskSensitiveContentDescription", maskControls, showDescription: true, summaryKey: "MaskPreviewSummary"));
        _historySettingsPage.Children.Add(BuildMaskDefinitionsPanel());
    }

    private UIElement BuildDiagnosticLoggingCard()
    {
        _diagnosticLoggingToggle.Toggled += (_, _) => SaveDiagnosticLogging();
        var diagnosticControls = SettingActionPanel(600);
        _openLogsButton.Click += (_, _) => _runtime.OpenDiagnosticLogDirectory();
        _clearLogsButton.Click += async (_, _) => await ConfirmAndClearLogsAsync();
        diagnosticControls.Children.Add(_openLogsButton);
        diagnosticControls.Children.Add(_clearLogsButton);
        diagnosticControls.Children.Add(ToggleActionHost(_diagnosticLoggingToggle, "DiagnosticLogging", "DiagnosticLoggingDescription"));
        return SettingCard("DiagnosticLogging", "DiagnosticLoggingDescription", diagnosticControls, showDescription: true, summaryKey: "DiagnosticLoggingSummary");
    }

    private UIElement BuildExcludedCaptureApplicationsCard()
    {
        _excludedCaptureAppsBox.AcceptsReturn = true;
        _excludedCaptureAppsBox.TextWrapping = TextWrapping.NoWrap;
        _excludedCaptureAppsBox.MinHeight = 92;
        _excludedCaptureAppsBox.MaxHeight = 160;
        _excludedCaptureAppsBox.MaxWidth = 420;
        _excludedCaptureAppsBox.HorizontalAlignment = HorizontalAlignment.Stretch;
        ScrollViewer.SetVerticalScrollBarVisibility(_excludedCaptureAppsBox, ScrollBarVisibility.Auto);
        ScrollViewer.SetHorizontalScrollBarVisibility(_excludedCaptureAppsBox, ScrollBarVisibility.Auto);
        _excludedCaptureAppsBox.TextChanged += (_, _) =>
        {
            if (_loading)
            {
                return;
            }

            UpdateExcludedCaptureApplicationsSaveState();
        };

        _saveExcludedCaptureAppsButton.HorizontalAlignment = HorizontalAlignment.Right;
        _saveExcludedCaptureAppsButton.Click += (_, _) => SaveExcludedCaptureApplications();
        _toggleExcludedCaptureAppsEditorButton.HorizontalAlignment = HorizontalAlignment.Right;
        _toggleExcludedCaptureAppsEditorButton.Click += (_, _) => ToggleExcludedCaptureApplicationsEditor();

        _excludedCaptureAppsStatusText.VerticalAlignment = VerticalAlignment.Center;
        _excludedCaptureAppsStatusText.TextAlignment = TextAlignment.Right;

        _excludedCaptureAppsEditorPanel.Children.Add(DescriptionText("ExcludedAppsInputHint", fontSize: 12, wrapping: TextWrapping.Wrap));
        AttachSettingDetails(_excludedCaptureAppsBox, "ExcludedCaptureApplicationsDescription");
        _excludedCaptureAppsEditorPanel.Children.Add(_excludedCaptureAppsBox);
        _excludedCaptureAppsEditorPanel.Children.Add(_saveExcludedCaptureAppsButton);

        var summary = new Grid
        {
            ColumnSpacing = 8,
            HorizontalAlignment = HorizontalAlignment.Right,
            MaxWidth = 420
        };
        summary.ColumnDefinitions.Add(new ColumnDefinition());
        summary.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        summary.Children.Add(_excludedCaptureAppsStatusText);
        Grid.SetColumn(_toggleExcludedCaptureAppsEditorButton, 1);
        summary.Children.Add(_toggleExcludedCaptureAppsEditorButton);

        var controls = new StackPanel
        {
            Spacing = 8,
            HorizontalAlignment = HorizontalAlignment.Right,
            MaxWidth = 420,
            Children =
            {
                summary,
                _excludedCaptureAppsEditorPanel
            }
        };

        return SettingCard("ExcludedCaptureApplications", "ExcludedCaptureApplicationsDescription", controls);
    }

    private UIElement BuildHistoryAccessLockCard()
    {
        _historyAccessLockTimeoutBox.Width = 180;
        foreach (var minutes in HistoryAccessLockCredential.AllowedTimeoutMinutes)
        {
            _historyAccessLockTimeoutBox.Items.Add(new ComboBoxItem { Tag = minutes.ToString() });
        }

        _historyAccessLockToggle.Toggled += async (_, _) => await ChangeHistoryAccessLockEnabledAsync();
        _historyAccessLockTimeoutBox.SelectionChanged += (_, _) => ChangeHistoryAccessLockTimeout();
        _historyAccessLockPinButton.Click += async (_, _) => await ChangeHistoryAccessPinAsync();
        _historyAccessLockResetButton.Click += async (_, _) => await ConfirmAndResetHistoryAccessLockAsync();
        _historyAccessLockNowButton.Click += (_, _) =>
        {
            _runtime.LockHistoryAccess();
            UpdateHistoryAccessLockUi();
        };

        var buttons = SettingActionPanel(760);
        buttons.Children.Add(_historyAccessLockPinButton);
        buttons.Children.Add(_historyAccessLockNowButton);
        buttons.Children.Add(ToggleActionHost(_historyAccessLockToggle, "HistoryAccessLock", "HistoryAccessLockDescription"));

        var controls = new StackPanel
        {
            Spacing = 8,
            HorizontalAlignment = HorizontalAlignment.Right
        };
        _historyAccessLockStatusText.TextAlignment = TextAlignment.Right;
        _historyAccessLockStatusText.TextWrapping = TextWrapping.Wrap;
        _historyAccessLockStatusText.MaxWidth = 420;
        controls.Children.Add(_historyAccessLockStatusText);
        controls.Children.Add(_historyAccessLockTimeoutBox);
        controls.Children.Add(buttons);
        _historyAccessLockResetButton.HorizontalAlignment = HorizontalAlignment.Right;
        controls.Children.Add(_historyAccessLockResetButton);
        return SettingCard("HistoryAccessLock", "HistoryAccessLockDescription", controls, showDescription: true, summaryKey: "HistoryPinSummary");
    }

    private UIElement BuildDataDirectoryCard()
    {
        var dataDirectoryControls = new StackPanel
        {
            Spacing = 8,
            HorizontalAlignment = HorizontalAlignment.Right
        };
        _dataDirectoryText.TextWrapping = TextWrapping.Wrap;
        _dataDirectoryText.TextAlignment = TextAlignment.Right;
        _dataDirectoryText.MaxWidth = 420;
        var dataDirectoryButtons = SettingActionPanel(600);
        _openDataDirectoryButton.Click += (_, _) => _runtime.OpenDataDirectory();
        _changeDataDirectoryButton.Click += async (_, _) => await ChangeDataDirectoryAsync();
        _resetDataDirectoryButton.Click += async (_, _) => await ResetDataDirectoryAsync();
        dataDirectoryButtons.Children.Add(_openDataDirectoryButton);
        dataDirectoryButtons.Children.Add(_changeDataDirectoryButton);
        dataDirectoryButtons.Children.Add(_resetDataDirectoryButton);
        dataDirectoryControls.Children.Add(_dataDirectoryText);
        dataDirectoryControls.Children.Add(dataDirectoryButtons);
        return SettingCard("DataDirectory", "DataDirectoryDescription", dataDirectoryControls, showDescription: true, summaryKey: "DataDirectoryRestartSummary");
    }

    private UIElement BuildHistorySearchPanel()
    {
        _historySearchHost.Height = SearchControlHeight;
        _historySearchHost.HorizontalAlignment = HorizontalAlignment.Stretch;
        _historySearchBox.Height = SearchControlHeight;
        _historySearchBox.MinHeight = SearchControlHeight;
        _historySearchBox.PlaceholderText = _runtime.Translate("SearchPlaceholder");
        _historySearchBox.Text = _historySearchQuery;
        _historySearchBox.Padding = new Thickness(34, 4, 34, 0);
        _historySearchBox.VerticalContentAlignment = VerticalAlignment.Center;
        _historySearchBox.VerticalAlignment = VerticalAlignment.Stretch;
        _historySearchBox.HorizontalAlignment = HorizontalAlignment.Stretch;
        _historySearchBox.TextChanged += (_, _) =>
        {
            if (_updatingHistorySearchBox)
            {
                return;
            }

            ScheduleHistorySearch(BuildHistorySearchQueryFromFilters(_historySearchBox.Text));
        };
        _historySearchIcon.Glyph = "\uE721";
        _historySearchIcon.FontFamily = new FontFamily("Segoe Fluent Icons");
        _historySearchIcon.FontSize = 14;
        _historySearchIcon.Foreground = DescriptionBrush();
        _historySearchIcon.IsHitTestVisible = false;
        _historySearchIcon.HorizontalAlignment = HorizontalAlignment.Left;
        _historySearchIcon.VerticalAlignment = VerticalAlignment.Center;
        _historySearchIcon.Width = 16;
        _historySearchIcon.Margin = new Thickness(12, 0, 0, 0);
        _historySearchHost.Children.Add(_historySearchBox);
        _historySearchHost.Children.Add(_historySearchIcon);

        _advancedHistorySearchButton.MinWidth = SearchControlHeight;
        _advancedHistorySearchButton.Height = SearchControlHeight;
        _advancedHistorySearchButton.MinHeight = SearchControlHeight;
        _advancedHistorySearchButton.Padding = new Thickness(12, 0, 12, 0);
        _advancedHistorySearchButton.Opacity = 0.72;
        _advancedHistorySearchButton.Click += (_, _) => ToggleAdvancedHistorySearch();

        BuildHistoryAdvancedSearchPanel();

        _historySearchRow.Children.Add(_historySearchHost);
        _advancedHistorySearchButton.HorizontalAlignment = HorizontalAlignment.Left;
        _historySearchRow.Children.Add(_advancedHistorySearchButton);
        _historySearchRow.Children.Add(_manageHistoryButton);

        return new StackPanel
        {
            Spacing = 8,
            Children =
            {
                _historySearchRow,
                _historyAdvancedSearchPanel
            }
        };
    }

    private void BuildHistoryAdvancedSearchPanel()
    {
        _historyAdvancedSearchPanel.Visibility = Visibility.Collapsed;
        _historyAdvancedSearchPanel.Margin = new Thickness(2, 4, 0, 0);

        var filterActions = new Grid { ColumnSpacing = 8 };
        filterActions.ColumnDefinitions.Add(new ColumnDefinition());
        filterActions.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        _historyFilterSummaryText.VerticalAlignment = VerticalAlignment.Center;
        filterActions.Children.Add(_historyFilterSummaryText);
        _clearHistoryFiltersButton.Click += (_, _) => ClearHistoryFilters();
        _clearHistoryFiltersButton.Visibility = Visibility.Collapsed;
        Grid.SetColumn(_clearHistoryFiltersButton, 1);
        filterActions.Children.Add(_clearHistoryFiltersButton);

        var typeRow = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        typeRow.Children.Add(DescriptionText("SearchFilterFormat", fontSize: 12));
        typeRow.Children.Add(_historyTypeTextFilter);
        typeRow.Children.Add(_historyTypeRichFilter);
        typeRow.Children.Add(_historyTypeHtmlFilter);
        typeRow.Children.Add(_historyTypeImageFilter);
        typeRow.Children.Add(_historyTypeFileFilter);

        var optionRow = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        optionRow.Children.Add(DescriptionText("SearchFilterOptions", fontSize: 12));
        optionRow.Children.Add(_historyPinnedFilter);
        optionRow.Children.Add(_historyUrlFilter);

        foreach (var button in HistoryFilterButtons())
        {
            button.Height = 30;
            button.MinWidth = 72;
            button.Padding = new Thickness(12, 0, 12, 0);
            button.VerticalAlignment = VerticalAlignment.Center;
            button.HorizontalContentAlignment = HorizontalAlignment.Center;
            button.VerticalContentAlignment = VerticalAlignment.Center;
            button.UseSystemFocusVisuals = true;
            button.Checked += (_, _) => ApplyAdvancedHistoryFiltersFromUi();
            button.Unchecked += (_, _) => ApplyAdvancedHistoryFiltersFromUi();
        }

        _historyAdvancedSearchPanel.Children.Add(filterActions);
        _historyAdvancedSearchPanel.Children.Add(typeRow);
        _historyAdvancedSearchPanel.Children.Add(optionRow);
    }

    private UIElement BuildMaskDefinitionsPanel()
    {
        _maskPrefixBox.Width = 150;
        _maskPrefixBox.Height = SettingControlHeight;
        _maskPrefixBox.VerticalAlignment = VerticalAlignment.Center;
        _maskPrefixBox.Items.Clear();
        for (var i = 0; i <= 12; i++)
        {
            _maskPrefixBox.Items.Add(new ComboBoxItem { Content = i.ToString(), Tag = i.ToString() });
        }
        SetComboSelection(_maskPrefixBox, Math.Clamp(_runtime.Settings.MaskVisiblePrefixLength, 0, 12).ToString());
        _maskPrefixBox.SelectionChanged += (_, _) => UpdateMaskTestPreview();

        var prefixRow = new Grid { ColumnSpacing = 16 };
        prefixRow.ColumnDefinitions.Add(new ColumnDefinition());
        prefixRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var prefixTexts = new StackPanel { Spacing = 3, VerticalAlignment = VerticalAlignment.Center };
        prefixTexts.Children.Add(LocalizedText("MaskVisiblePrefixLength", fontWeight: Microsoft.UI.Text.FontWeights.SemiBold));
        AttachSettingDetails(_maskPrefixBox, "MaskPrefixHelp");
        prefixRow.Children.Add(prefixTexts);
        Grid.SetColumn(_maskPrefixBox, 1);
        prefixRow.Children.Add(_maskPrefixBox);

        foreach (var toggle in new[]
        {
            _maskEmailToggle,
            _maskCreditCardToggle,
            _maskSecretKeywordToggle,
            _maskBearerTokenToggle,
            _maskLongTokenToggle,
            _maskShortAlphanumericCodeToggle,
            _maskPhoneNumberToggle,
            _maskCustomPatternToggle
        })
        {
            toggle.Toggled += (_, _) => UpdateMaskTestPreview();
        }

        _maskPatternsBox.MinHeight = 120;
        _maskPatternsBox.HorizontalAlignment = HorizontalAlignment.Stretch;
        _maskPatternsBox.AcceptsReturn = true;
        _maskPatternsBox.TextWrapping = TextWrapping.NoWrap;
        _maskPatternsBox.Text = string.Join(Environment.NewLine, _runtime.Settings.CustomMaskPatterns);
        _maskPatternsBox.PlaceholderText = _runtime.Translate("MaskPatternDefinitions");
        _maskPatternsBox.Padding = new Thickness(12, 8, 12, 8);
        _maskPatternsBox.TextChanged += (_, _) => UpdateMaskTestPreview();

        _maskTestBox.MinHeight = 64;
        _maskTestBox.HorizontalAlignment = HorizontalAlignment.Stretch;
        _maskTestBox.AcceptsReturn = true;
        _maskTestBox.TextWrapping = TextWrapping.Wrap;
        _maskTestBox.PlaceholderText = _runtime.Translate("MaskTestText");
        _maskTestBox.Padding = new Thickness(12, 8, 12, 8);
        _maskTestBox.TextChanged += (_, _) => UpdateMaskTestPreview();
        _maskTestResultText.Text = _runtime.Translate("MaskTestEmpty");
        _maskTestResultText.Margin = new Thickness(2, 0, 0, 0);

        _maskDefinitionsErrorText.Visibility = Visibility.Collapsed;
        _maskDefinitionsResetButton.MinWidth = 128;
        _maskDefinitionsResetButton.Height = 32;
        _maskDefinitionsResetButton.HorizontalAlignment = HorizontalAlignment.Right;
        _maskDefinitionsResetButton.Margin = new Thickness(0, 2, 0, 0);
        _maskDefinitionsResetButton.Click += (_, _) => ResetMaskDefinitionsToDefaults();
        _maskDefinitionsSaveButton.MinWidth = 96;
        _maskDefinitionsSaveButton.Height = 32;
        _maskDefinitionsSaveButton.HorizontalAlignment = HorizontalAlignment.Right;
        _maskDefinitionsSaveButton.Margin = new Thickness(0, 2, 0, 0);
        _maskDefinitionsSaveButton.Click += (_, _) => SaveMaskDefinitions();
        var actionRow = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right,
            Spacing = 8
        };
        actionRow.Children.Add(_maskDefinitionsResetButton);
        actionRow.Children.Add(_maskDefinitionsSaveButton);

        _maskDefinitionsPanel.Children.Add(prefixRow);
        var ruleHeading = LocalizedText("MaskRuleOptions", fontWeight: Microsoft.UI.Text.FontWeights.SemiBold);
        AttachSettingDetails(ruleHeading, "MaskRuleOptionsDescription");
        _maskDefinitionsPanel.Children.Add(ruleHeading);
        _maskDefinitionsPanel.Children.Add(BuildMaskRuleOptions());
        _maskDefinitionsPanel.Children.Add(LocalizedText("MaskPatternDefinitions", fontWeight: Microsoft.UI.Text.FontWeights.SemiBold));
        _maskDefinitionsPanel.Children.Add(DescriptionText("MaskPatternInputHint", fontSize: 12, wrapping: TextWrapping.Wrap));
        AttachSettingDetails(_maskPatternsBox, "MaskDefinitionsDescription");
        _maskDefinitionsPanel.Children.Add(_maskPatternsBox);
        _maskDefinitionsPanel.Children.Add(LocalizedText("MaskTestText", fontWeight: Microsoft.UI.Text.FontWeights.SemiBold));
        AttachSettingDetails(_maskTestBox, "MaskTestDescription");
        _maskDefinitionsPanel.Children.Add(_maskTestBox);
        _maskDefinitionsPanel.Children.Add(_maskTestResultText);
        _maskDefinitionsPanel.Children.Add(_maskDefinitionsErrorText);
        _maskDefinitionsPanel.Children.Add(actionRow);
        _maskDefinitionsCard = Card(_maskDefinitionsPanel);
        _maskDefinitionsCard.Visibility = Visibility.Collapsed;
        return _maskDefinitionsCard;
    }

    private FrameworkElement BuildMaskRuleOptions()
    {
        var grid = new Grid
        {
            ColumnSpacing = 12,
            RowSpacing = 8
        };
        grid.ColumnDefinitions.Add(new ColumnDefinition());

        var rules = new (string Id, string Key, ToggleSwitch Toggle)[]
        {
            (MaskRuleIds.Email, "MaskRuleEmail", _maskEmailToggle),
            (MaskRuleIds.CreditCard, "MaskRuleCreditCard", _maskCreditCardToggle),
            (MaskRuleIds.SecretKeyword, "MaskRuleSecretKeyword", _maskSecretKeywordToggle),
            (MaskRuleIds.BearerToken, "MaskRuleBearerToken", _maskBearerTokenToggle),
            (MaskRuleIds.LongToken, "MaskRuleLongToken", _maskLongTokenToggle),
            (MaskRuleIds.ShortAlphanumericCode, "MaskRuleShortAlphanumericCode", _maskShortAlphanumericCodeToggle),
            (MaskRuleIds.PhoneNumber, "MaskRulePhoneNumber", _maskPhoneNumberToggle)
        };

        for (var i = 0; i < rules.Length; i++)
        {
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            var row = MaskRuleRow(rules[i].Id, rules[i].Key, rules[i].Toggle);
            Grid.SetRow(row, i);
            grid.Children.Add(row);
        }

        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        var customPatternRow = MaskCustomPatternRow();
        Grid.SetRow(customPatternRow, rules.Length);
        grid.Children.Add(customPatternRow);

        return grid;
    }

    private FrameworkElement MaskRuleRow(string ruleId, string labelKey, ToggleSwitch toggle)
    {
        var row = new Grid { ColumnSpacing = 10, RowSpacing = 4 };
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(190) });
        row.ColumnDefinitions.Add(new ColumnDefinition());
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var label = _runtime.Translate(labelKey);
        var labelBlock = LocalizedText(labelKey, fontSize: 12, fontWeight: Microsoft.UI.Text.FontWeights.SemiBold);
        labelBlock.VerticalAlignment = VerticalAlignment.Center;
        row.Children.Add(labelBlock);

        var patternBox = new TextBox
        {
            Height = SettingControlHeight,
            Text = GetConfiguredMaskRule(ruleId).Pattern,
            TextWrapping = TextWrapping.NoWrap,
            FontFamily = new FontFamily("Cascadia Mono, Consolas"),
            FontSize = 12,
            Padding = new Thickness(10, 6, 10, 6),
            HorizontalAlignment = HorizontalAlignment.Stretch
        };
        patternBox.TextChanged += (_, _) => UpdateMaskTestPreview();
        AutomationProperties.SetName(patternBox, string.Format(_runtime.Translate("MaskRulePatternAutomationName"), label));
        _maskRulePatternBoxes[ruleId] = patternBox;
        Grid.SetColumn(patternBox, 1);
        row.Children.Add(patternBox);

        AutomationProperties.SetName(toggle, label);
        ToolTipService.SetToolTip(toggle, label);
        Grid.SetColumn(toggle, 2);
        row.Children.Add(toggle);
        return row;
    }

    private FrameworkElement MaskCustomPatternRow()
    {
        var row = new Grid { ColumnSpacing = 10, RowSpacing = 4 };
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(190) });
        row.ColumnDefinitions.Add(new ColumnDefinition());
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var label = _runtime.Translate("MaskRuleCustomPattern");
        var labelBlock = LocalizedText("MaskRuleCustomPattern", fontSize: 12, fontWeight: Microsoft.UI.Text.FontWeights.SemiBold);
        labelBlock.VerticalAlignment = VerticalAlignment.Center;
        row.Children.Add(labelBlock);

        AttachSettingDetails(labelBlock, "MaskDefinitionsDescription");
        AttachSettingDetails(_maskCustomPatternToggle, "MaskDefinitionsDescription");

        AutomationProperties.SetName(_maskCustomPatternToggle, label);
        ToolTipService.SetToolTip(_maskCustomPatternToggle, label);
        Grid.SetColumn(_maskCustomPatternToggle, 2);
        row.Children.Add(_maskCustomPatternToggle);
        return row;
    }

    private void ToggleMaskDefinitionsPanel()
    {
        _maskDefinitionsExpanded = !_maskDefinitionsExpanded;
        if (_maskDefinitionsCard is not null)
        {
            _maskDefinitionsCard.Visibility = _maskDefinitionsExpanded ? Visibility.Visible : Visibility.Collapsed;
        }
        if (_maskDefinitionsExpanded)
        {
            ScrollMaskDefinitionsIntoViewAndFocus();
        }
    }

    private async void ScrollMaskDefinitionsIntoViewAndFocus()
    {
        await Task.Delay(80);
        DispatcherQueue.TryEnqueue(() =>
        {
            if (!_maskDefinitionsExpanded || _maskDefinitionsCard is null)
            {
                return;
            }

            var point = _maskDefinitionsCard.TransformToVisual(_contentScroller).TransformPoint(new Windows.Foundation.Point(0, 0));
            var targetOffset = Math.Max(0, _contentScroller.VerticalOffset + point.Y - 28);
            _contentScroller.ChangeView(null, targetOffset, null, true);
        });

        await Task.Delay(180);
        DispatcherQueue.TryEnqueue(() =>
        {
            _maskEmailToggle.Focus(FocusState.Programmatic);
        });
    }

    private void SaveMaskDefinitions()
    {
        var patterns = GetCurrentMaskPatterns();
        var rules = GetCurrentMaskRules();
        var ruleDefinitions = GetCurrentMaskRuleDefinitions();
        var invalidRule = GetInvalidMaskRuleDefinition(ruleDefinitions);
        if (invalidRule is not null)
        {
            _maskDefinitionsErrorText.Text = string.Format(
                _runtime.Translate("MaskRuleDefinitionInvalid"),
                _runtime.Translate(invalidRule.NameKey),
                invalidRule.Pattern);
            _maskDefinitionsErrorText.Visibility = Visibility.Visible;
            return;
        }

        var invalidPatterns = rules.CustomPattern
            ? SensitiveContentDetector.GetInvalidCustomPatterns(patterns)
            : [];
        if (invalidPatterns.Length > 0)
        {
            _maskDefinitionsErrorText.Text = string.Format(_runtime.Translate("MaskDefinitionInvalid"), invalidPatterns[0]);
            _maskDefinitionsErrorText.Visibility = Visibility.Visible;
            return;
        }

        _maskDefinitionsErrorText.Visibility = Visibility.Collapsed;
        _runtime.SetMaskDefinitionOptions(GetSelectedMaskPrefixLength(), patterns, rules, ruleDefinitions);
        RefreshItems();
    }

    private void ResetMaskDefinitionsToDefaults()
    {
        SetComboSelection(_maskPrefixBox, "3");
        ApplyMaskRuleDefinitionsToUi(MaskRuleDefinitionDefaults.CreateDefaultRules());
        _maskCustomPatternToggle.IsOn = true;
        _maskPatternsBox.Text = string.Empty;
        _maskDefinitionsErrorText.Visibility = Visibility.Collapsed;
        UpdateMaskTestPreview();
    }

    private string[] GetCurrentMaskPatterns()
    {
        return _maskPatternsBox.Text
            .ReplaceLineEndings("\n")
            .Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
    }

    private int GetSelectedMaskPrefixLength()
    {
        return _maskPrefixBox.SelectedItem is ComboBoxItem { Tag: string tag } && int.TryParse(tag, out var parsed)
            ? Math.Clamp(parsed, 0, 12)
            : 0;
    }

    private MaskRuleSettings GetCurrentMaskRules()
    {
        var rules = MaskRuleDefinitionDefaults.ToSettings(GetCurrentMaskRuleDefinitions());
        rules.CustomPattern = _maskCustomPatternToggle.IsOn;
        return rules;
    }

    private MaskRuleDefinition[] GetCurrentMaskRuleDefinitions()
    {
        return
        [
            CurrentRule(MaskRuleIds.Email, "MaskRuleEmail", 10, _maskEmailToggle),
            CurrentRule(MaskRuleIds.CreditCard, "MaskRuleCreditCard", 20, _maskCreditCardToggle),
            CurrentRule(MaskRuleIds.SecretKeyword, "MaskRuleSecretKeyword", 30, _maskSecretKeywordToggle),
            CurrentRule(MaskRuleIds.BearerToken, "MaskRuleBearerToken", 40, _maskBearerTokenToggle),
            CurrentRule(MaskRuleIds.LongToken, "MaskRuleLongToken", 50, _maskLongTokenToggle),
            CurrentRule(MaskRuleIds.ShortAlphanumericCode, "MaskRuleShortAlphanumericCode", 60, _maskShortAlphanumericCodeToggle),
            CurrentRule(MaskRuleIds.PhoneNumber, "MaskRulePhoneNumber", 70, _maskPhoneNumberToggle)
        ];
    }

    private MaskRuleDefinition CurrentRule(string id, string nameKey, int order, ToggleSwitch toggle)
    {
        var fallback = GetConfiguredMaskRule(id);
        return new MaskRuleDefinition
        {
            Id = id,
            NameKey = nameKey,
            Pattern = _maskRulePatternBoxes.TryGetValue(id, out var box) ? box.Text.Trim() : fallback.Pattern,
            Enabled = toggle.IsOn,
            BuiltIn = true,
            Order = order
        };
    }

    private MaskRuleDefinition GetConfiguredMaskRule(string id)
    {
        return MaskRuleDefinitionDefaults.Normalize(_runtime.Settings.MaskRuleDefinitions, _runtime.Settings.MaskRules)
            .First(rule => string.Equals(rule.Id, id, StringComparison.Ordinal));
    }

    private void ApplyMaskRuleDefinitionsToUi()
    {
        ApplyMaskRuleDefinitionsToUi(MaskRuleDefinitionDefaults.Normalize(_runtime.Settings.MaskRuleDefinitions, _runtime.Settings.MaskRules));
        _maskCustomPatternToggle.IsOn = _runtime.Settings.MaskRules.CustomPattern;
    }

    private void ApplyMaskRuleDefinitionsToUi(IEnumerable<MaskRuleDefinition> ruleDefinitions)
    {
        var rules = MaskRuleDefinitionDefaults.Normalize(ruleDefinitions)
            .ToDictionary(rule => rule.Id, StringComparer.Ordinal);
        _maskEmailToggle.IsOn = rules[MaskRuleIds.Email].Enabled;
        _maskCreditCardToggle.IsOn = rules[MaskRuleIds.CreditCard].Enabled;
        _maskSecretKeywordToggle.IsOn = rules[MaskRuleIds.SecretKeyword].Enabled;
        _maskBearerTokenToggle.IsOn = rules[MaskRuleIds.BearerToken].Enabled;
        _maskLongTokenToggle.IsOn = rules[MaskRuleIds.LongToken].Enabled;
        _maskShortAlphanumericCodeToggle.IsOn = rules[MaskRuleIds.ShortAlphanumericCode].Enabled;
        _maskPhoneNumberToggle.IsOn = rules[MaskRuleIds.PhoneNumber].Enabled;

        foreach (var (id, box) in _maskRulePatternBoxes)
        {
            box.Text = rules[id].Pattern;
        }
    }

    private static MaskRuleDefinition? GetInvalidMaskRuleDefinition(IEnumerable<MaskRuleDefinition> rules)
    {
        foreach (var rule in rules.Where(rule => rule.Enabled))
        {
            if (SensitiveContentDetector.GetInvalidCustomPatterns([rule.Pattern]).Length > 0)
            {
                return rule;
            }
        }

        return null;
    }

    private void UpdateMaskTestPreview()
    {
        if (_maskTestResultText is null)
        {
            return;
        }

        var testText = _maskTestBox.Text;
        if (string.IsNullOrWhiteSpace(testText))
        {
            _maskTestResultText.Text = _runtime.Translate("MaskTestEmpty");
            _maskTestResultText.Foreground = DescriptionBrush();
            return;
        }

        var rules = GetCurrentMaskRules();
        var ruleDefinitions = GetCurrentMaskRuleDefinitions();
        var invalidRule = GetInvalidMaskRuleDefinition(ruleDefinitions);
        if (invalidRule is not null)
        {
            _maskTestResultText.Text = string.Format(
                _runtime.Translate("MaskRuleDefinitionInvalid"),
                _runtime.Translate(invalidRule.NameKey),
                invalidRule.Pattern);
            _maskTestResultText.Foreground = ErrorBrush();
            return;
        }

        var patterns = GetCurrentMaskPatterns();
        var invalidPatterns = rules.CustomPattern
            ? SensitiveContentDetector.GetInvalidCustomPatterns(patterns)
            : [];
        if (invalidPatterns.Length > 0)
        {
            _maskTestResultText.Text = string.Format(_runtime.Translate("MaskDefinitionInvalid"), invalidPatterns[0]);
            _maskTestResultText.Foreground = ErrorBrush();
            return;
        }

        try
        {
            var preview = SensitiveContentDetector.CreateMaskedPreview(
                testText,
                GetSelectedMaskPrefixLength(),
                ruleDefinitions,
                patterns,
                rules.CustomPattern);
            var matchedRules = SensitiveContentDetector.FindMatchedRules(
                testText,
                ruleDefinitions,
                patterns,
                rules.CustomPattern);
            var result = preview is not null
                ? string.Format(
                    _runtime.Translate("MaskTestResult"),
                    string.Join(", ", matchedRules.Select(match => _runtime.Translate(match.NameKey)).Distinct(StringComparer.Ordinal)),
                    preview)
                : _runtime.Translate("MaskTestNoMatch");
            _maskTestResultText.Text = result;
            _maskTestResultText.Foreground = DescriptionBrush();
        }
        catch (RegexMatchTimeoutException)
        {
            _maskTestResultText.Text = _runtime.Translate("MaskTestTimeout");
            _maskTestResultText.Foreground = WarningBrush();
        }
    }

    internal static bool HistoryMatchesSearch(
        SearchFilter filter,
        ClipboardSnapshot item,
        IReadOnlySet<string> pinnedIds,
        IReadOnlyDictionary<ClipboardFormatKind, string> formatLabels,
        IReadOnlyDictionary<string, string?> snippetNames)
    {
        if (filter.IsEmpty)
        {
            return true;
        }

        if (!filter.MatchesDate(item.CapturedAt)
            || !filter.MatchesPinned(pinnedIds.Contains(item.Id))
            || !filter.MatchesType(item.Formats))
        {
            return false;
        }

        string? plainText = null;
        string GetPlainText() => plainText ??= ClipboardBridge.GetPlainText(item) ?? string.Empty;
        if (filter.HasUrl is not null
            && !filter.MatchesUrl(CliptonRuntime.ExtractUrls(GetPlainText()).Length > 0))
        {
            return false;
        }

        return filter.MatchesText(() =>
        {
            var text = GetPlainText();
            var fileNames = string.Join(" ", item.FilePaths.Select(Path.GetFileName));
            // The search cache omits image bytes. Its preview should match the full image.
            var preview = item.Formats.Contains(ClipboardFormatKind.Image) && string.IsNullOrWhiteSpace(item.Text) && item.FilePaths.Count == 0
                ? nameof(ClipboardFormatKind.Image)
                : item.Preview;
            return string.Join(
                " ",
                string.Join(" ", item.Formats),
                string.Join(" ", item.Formats.Select(format => formatLabels.GetValueOrDefault(format, format.ToString()))),
                snippetNames.GetValueOrDefault(text),
                text,
                string.Join(" ", item.FilePaths),
                fileNames,
                item.SourceApplicationName,
                item.SourceWindowTitle,
                preview);
        });
    }

    private string TranslateHistoryFormatForSearch(ClipboardFormatKind format)
    {
        return format switch
        {
            ClipboardFormatKind.Text => _runtime.Translate("FormatText"),
            ClipboardFormatKind.RichText => _runtime.Translate("FormatRichText"),
            ClipboardFormatKind.Html => _runtime.Translate("FormatHtml"),
            ClipboardFormatKind.Image => _runtime.Translate("Image"),
            ClipboardFormatKind.FileDrop => _runtime.Translate("FormatFileDrop"),
            _ => format.ToString()
        };
    }

    private void ScheduleHistorySearch(string query)
    {
        _pendingHistorySearchQuery = query;
        _historySearchDebouncing = true;
        if (!_runtime.RequiresHistoryAccessUnlock)
        {
            CancelHistorySearch();
            ShowHistorySearchPending();
        }

        _historySearchDebounceTimer ??= CreateHistorySearchDebounceTimer();
        _historySearchDebounceTimer.Stop();
        _historySearchDebounceTimer.Start();
    }

    private Microsoft.UI.Dispatching.DispatcherQueueTimer CreateHistorySearchDebounceTimer()
    {
        var timer = DispatcherQueue.CreateTimer();
        timer.Interval = TimeSpan.FromMilliseconds(HistorySearchDebounceMilliseconds);
        timer.Tick += (_, _) =>
        {
            timer.Stop();
            ApplyHistorySearch(_pendingHistorySearchQuery);
        };
        return timer;
    }

    private void ApplyHistorySearch(string query)
    {
        var normalized = query.Trim();
        _historySearchDebounceTimer?.Stop();
        _historySearchDebouncing = false;
        _pendingHistorySearchQuery = normalized;
        _historySearchQuery = normalized;
        _historyVisibleLimit = HistoryDisplayBatchSize;
        CancelHistorySearch();
        UpdateHistorySearchStatus();
        RefreshItemsIncremental();
    }

    private void ClearHistoryFilters()
    {
        ApplyHistorySearch(BuildHistorySearchTextBoxValue(_pendingHistorySearchQuery));
    }

    private void UpdateHistoryActionButtons()
    {
        var locked = _runtime.RequiresHistoryAccessUnlock;
        var hasHistory = !locked && _runtime.AvailableHistoryCount > 0;
        _registerFromHistoryButton.IsEnabled = _selectedHistoryId is not null
            && CanActOnSelectedHistory(_selectedHistoryId)
            && !string.IsNullOrWhiteSpace(FindDisplayedHistoryItem(_selectedHistoryId)?.Text);
        _registerFromHistoryButton.Visibility = Visibility.Visible;
        _exportHistoryItem.IsEnabled = hasHistory;
        _clearHistoryItem.IsEnabled = hasHistory;
        _importHistoryItem.IsEnabled = !locked;
        UpdateHistoryDetail();
    }

    private bool CanActOnSelectedHistory(string id) =>
        !_historySearchPending && !_runtime.RequiresHistoryAccessUnlock
        && _historyListView.SelectedItem is ListViewItem { Tag: HistoryItemViewModel item }
        && string.Equals(item.Id, id, StringComparison.Ordinal)
        && FindDisplayedHistoryItem(id) is not null;

    private ClipboardSnapshot? FindDisplayedHistoryItem(string id) =>
        _historySearchMatches?.FirstOrDefault(item => string.Equals(item.Id, id, StringComparison.Ordinal))
        ?? _runtime.History.Find(id);

    private void ToggleAdvancedHistorySearch()
    {
        _historyAdvancedSearchPanel.Visibility = _historyAdvancedSearchPanel.Visibility == Visibility.Visible
            ? Visibility.Collapsed
            : Visibility.Visible;
        UpdateAdvancedHistorySearchButtonState();
    }

    private void UpdateAdvancedHistorySearchButtonState()
    {
        var expanded = _historyAdvancedSearchPanel.Visibility == Visibility.Visible;
        _advancedHistorySearchButton.Opacity = expanded ? 1.0 : 0.72;
        AutomationProperties.SetHelpText(
            _advancedHistorySearchButton,
            _runtime.Translate(expanded ? "AdvancedSearchExpanded" : "AdvancedSearchCollapsed"));
    }

    private void ApplyAdvancedHistoryFiltersFromUi()
    {
        if (_updatingHistorySearchFilters)
        {
            return;
        }

        _updatingHistorySearchFilters = true;
        try
        {
            var selectedTypeButton = CheckedHistoryTypeFilter();
            if (selectedTypeButton is not null)
            {
                foreach (var (button, _) in HistoryTypeFilterButtons())
                {
                    if (!ReferenceEquals(button, selectedTypeButton))
                    {
                        button.IsChecked = false;
                    }
                }
            }

            var query = BuildHistorySearchQueryFromFilters(_historySearchBox.Text);
            ApplyHistorySearch(query);
        }
        finally
        {
            _updatingHistorySearchFilters = false;
        }

        RefreshHistoryFilterToggleVisuals();
    }

    private string BuildHistorySearchQueryFromFilters(string currentQuery)
    {
        var tokens = TokenizeSearchQuery(currentQuery)
            .Where(token => !IsUiManagedSearchFilterToken(token))
            .Select(QuoteSearchTokenIfNeeded)
            .ToList();

        var selectedType = SelectedHistoryTypeFilterValue();
        if (selectedType is not null)
        {
            tokens.Add($"type:{selectedType}");
        }

        if (_historyPinnedFilter.IsChecked == true)
        {
            tokens.Add("pinned:true");
        }

        if (_historyUrlFilter.IsChecked == true)
        {
            tokens.Add("url:true");
        }

        return string.Join(" ", tokens);
    }

    private void SyncAdvancedHistoryFiltersFromQuery()
    {
        if (_updatingHistorySearchFilters)
        {
            return;
        }

        var filter = SearchFilter.Parse(_historySearchQuery);
        _updatingHistorySearchFilters = true;
        try
        {
            foreach (var (button, value) in HistoryTypeFilterButtons())
            {
                button.IsChecked = string.Equals(filter.Type, value, StringComparison.OrdinalIgnoreCase);
            }

            _historyPinnedFilter.IsChecked = filter.Pinned == true;
            _historyUrlFilter.IsChecked = filter.HasUrl == true;
        }
        finally
        {
            _updatingHistorySearchFilters = false;
        }

        RefreshHistoryFilterToggleVisuals();
    }

    private ToggleButton? CheckedHistoryTypeFilter()
    {
        return HistoryTypeFilterButtons().FirstOrDefault(item => item.Button.IsChecked == true).Button;
    }

    private string? SelectedHistoryTypeFilterValue()
    {
        return HistoryTypeFilterButtons().FirstOrDefault(item => item.Button.IsChecked == true).Value;
    }

    private IEnumerable<(ToggleButton Button, string Value)> HistoryTypeFilterButtons()
    {
        yield return (_historyTypeTextFilter, "text");
        yield return (_historyTypeRichFilter, "rich");
        yield return (_historyTypeHtmlFilter, "html");
        yield return (_historyTypeImageFilter, "image");
        yield return (_historyTypeFileFilter, "file");
    }

    private IEnumerable<ToggleButton> HistoryFilterButtons()
    {
        foreach (var (button, _) in HistoryTypeFilterButtons())
        {
            yield return button;
        }

        yield return _historyPinnedFilter;
        yield return _historyUrlFilter;
    }

    private static bool IsUiManagedSearchFilterToken(string token)
    {
        var separator = token.IndexOf(':');
        if (separator <= 0)
        {
            return false;
        }

        return token[..separator].ToLowerInvariant() switch
        {
            "type" or "format" or "pinned" or "pin" or "url" or "hasurl" => true,
            _ => false
        };
    }

    private static string QuoteSearchTokenIfNeeded(string token)
    {
        return token.Any(char.IsWhiteSpace)
            ? $"\"{token.Replace("\"", "\\\"", StringComparison.Ordinal)}\""
            : token;
    }

    private static string[] TokenizeSearchQuery(string query)
    {
        var tokens = new List<string>();
        var current = new List<char>();
        var quoted = false;
        foreach (var ch in query)
        {
            if (ch == '"')
            {
                quoted = !quoted;
                continue;
            }

            if (char.IsWhiteSpace(ch) && !quoted)
            {
                AddCurrent();
                continue;
            }

            current.Add(ch);
        }

        AddCurrent();
        return tokens.ToArray();

        void AddCurrent()
        {
            if (current.Count == 0)
            {
                return;
            }

            var token = new string(current.ToArray()).Trim();
            if (token.Length > 0)
            {
                tokens.Add(token);
            }

            current.Clear();
        }
    }

    private void LoadMoreHistory()
    {
        _historyVisibleLimit += HistoryDisplayBatchSize;
        if (_historySearchMatches is { } matches)
        {
            RenderHistory(matches, matches.Count);
            return;
        }

        _runtime.LoadMorePersistedHistory(HistoryDisplayBatchSize);
        RefreshItemsIncremental();
    }

    private void UpdateHistorySearchStatus(bool syncControls = true)
    {
        if (_historySearchDebouncing)
        {
            _historySearchStatusText.Visibility = Visibility.Collapsed;
            return;
        }

        var hasQuery = !string.IsNullOrWhiteSpace(_historySearchQuery);
        _historySearchStatusText.Text = hasQuery
            ? string.Format(_runtime.Translate("SearchResults"), BuildHistorySearchStatusLabel())
            : _runtime.RequiresHistoryAccessUnlock ? string.Empty
                : string.Format(_runtime.Translate("QuickMenuItemCount"), _runtime.AvailableHistoryCount.ToString("N0"));
        if (hasQuery && _historySearchMatches is { } matches && !_runtime.RequiresHistoryAccessUnlock)
        {
            _historySearchStatusText.Text += $" ({matches.Count:N0})";
        }

        _historySearchStatusText.Visibility = _runtime.RequiresHistoryAccessUnlock ? Visibility.Collapsed : Visibility.Visible;
        if (!syncControls)
        {
            return;
        }

        var displayQuery = BuildHistorySearchTextBoxValue(_historySearchQuery);
        if (!string.Equals(_historySearchBox.Text, displayQuery, StringComparison.Ordinal))
        {
            _updatingHistorySearchBox = true;
            _historySearchBox.Text = displayQuery;
            _updatingHistorySearchBox = false;
        }

        SyncAdvancedHistoryFiltersFromQuery();
    }

    private string BuildHistorySearchTextBoxValue(string query)
    {
        return string.Join(" ", TokenizeSearchQuery(query)
            .Where(token => !IsUiManagedSearchFilterToken(token))
            .Select(QuoteSearchTokenIfNeeded));
    }

    private string BuildHistorySearchStatusLabel()
    {
        var parts = new List<string>();
        var keyword = BuildHistorySearchTextBoxValue(_historySearchQuery);
        if (!string.IsNullOrWhiteSpace(keyword))
        {
            parts.Add(keyword);
        }

        var filter = SearchFilter.Parse(_historySearchQuery);
        var typeLabel = filter.Type?.ToLowerInvariant() switch
        {
            "text" => _runtime.Translate("FormatText"),
            "rich" or "rtf" => _runtime.Translate("FormatRichText"),
            "html" => _runtime.Translate("FormatHtml"),
            "image" => _runtime.Translate("Image"),
            "file" or "files" => _runtime.Translate("FormatFileDrop"),
            _ => null
        };
        if (typeLabel is not null)
        {
            parts.Add(typeLabel);
        }

        if (filter.Pinned == true)
        {
            parts.Add(_runtime.Translate("PinnedHistory"));
        }

        if (filter.HasUrl == true)
        {
            parts.Add(_runtime.Translate("SearchFilterUrl"));
        }

        return parts.Count == 0 ? _historySearchQuery : string.Join(" / ", parts);
    }

    private UIElement BuildSnippetListPanel()
    {
        _snippetSearchHost.Height = SearchControlHeight;
        _snippetSearchHost.HorizontalAlignment = HorizontalAlignment.Stretch;
        _snippetSearchBox.Height = SearchControlHeight;
        _snippetSearchBox.MinHeight = SearchControlHeight;
        _snippetSearchBox.Text = _snippetSearchQuery;
        _snippetSearchBox.Padding = new Thickness(34, 4, 4, 0);
        _snippetSearchBox.VerticalContentAlignment = VerticalAlignment.Center;
        _snippetSearchBox.VerticalAlignment = VerticalAlignment.Stretch;
        _snippetSearchBox.HorizontalAlignment = HorizontalAlignment.Stretch;
        _snippetSearchBox.TextChanged += (_, _) =>
        {
            var query = _snippetSearchBox.Text?.Trim() ?? string.Empty;
            if (string.Equals(_snippetSearchQuery, query, StringComparison.Ordinal))
            {
                return;
            }

            _snippetSearchQuery = query;
            RefreshSnippetTree();
        };
        _snippetSearchBox.KeyDown += (_, args) =>
        {
            if (args.Key == Windows.System.VirtualKey.Escape && _snippetSearchBox.Text.Length > 0)
            {
                _snippetSearchBox.Text = string.Empty;
                args.Handled = true;
            }
        };

        _snippetSearchIcon.Glyph = "\uE721";
        _snippetSearchIcon.FontFamily = new FontFamily("Segoe Fluent Icons");
        _snippetSearchIcon.FontSize = 14;
        _snippetSearchIcon.Foreground = DescriptionBrush();
        _snippetSearchIcon.IsHitTestVisible = false;
        _snippetSearchIcon.HorizontalAlignment = HorizontalAlignment.Left;
        _snippetSearchIcon.VerticalAlignment = VerticalAlignment.Center;
        _snippetSearchIcon.Width = 16;
        _snippetSearchIcon.Margin = new Thickness(12, 0, 0, 0);
        _snippetSearchHost.Children.Add(_snippetSearchBox);
        _snippetSearchHost.Children.Add(_snippetSearchIcon);

        return new StackPanel
        {
            Spacing = 10,
            Children =
            {
                _snippetTree
            }
        };
    }

    private void BuildSnippetPage()
    {
        _snippetPage.Children.Add(_snippetHeaderText);
        _newSnippetButton.HorizontalAlignment = HorizontalAlignment.Left;
        if (Application.Current.Resources["AccentButtonStyle"] is Style accentButtonStyle)
        {
            _newSnippetButton.Style = accentButtonStyle;
        }
        _snippetToolbarGrid.Children.Add(_newSnippetButton);
        _snippetToolbarGrid.Children.Add(_importSnippetsButton);
        _snippetToolbarGrid.Children.Add(_exportSnippetsButton);
        _snippetPage.Children.Add(_snippetToolbarGrid);
        _snippetLayoutGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(320) });
        _snippetLayoutGrid.ColumnDefinitions.Add(new ColumnDefinition());
        _snippetTree.SelectionMode = TreeViewSelectionMode.Single;
        _snippetTree.HorizontalAlignment = HorizontalAlignment.Stretch;
        var rowStyle = new Style(typeof(TreeViewItem));
        rowStyle.Setters.Add(new Setter(FrameworkElement.MinHeightProperty, 36d));
        rowStyle.Setters.Add(new Setter(Control.HorizontalContentAlignmentProperty, HorizontalAlignment.Stretch));
        _snippetTree.ItemContainerStyle = rowStyle;
        Application.Current.Resources["CliptonSnippetTreeRowConverter"] = new SnippetTreeRowConverter();
        _snippetTree.ItemTemplate = (DataTemplate)XamlReader.Load("""
            <DataTemplate xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation">
                <ContentPresenter Content="{Binding Content, Converter={StaticResource CliptonSnippetTreeRowConverter}}" />
            </DataTemplate>
            """);
        _snippetTree.ItemInvoked += (_, e) =>
        {
            if (_updatingSnippetTreeSelection)
            {
                return;
            }

            var content = e.InvokedItem is TreeViewNode node ? node.Content : e.InvokedItem;
            if (content is SnippetTreeRowContent { Snippet: { } item })
            {
                SelectSnippet(item);
            }
        };
        _snippetTree.SelectionChanged += (_, _) =>
        {
            if (_updatingSnippetTreeSelection)
            {
                return;
            }

            if (_snippetTree.SelectedNode is { } node && _snippetNodes.TryGetValue(node, out var item))
            {
                SetSelectedSnippet(item);
            }
            else if (_snippetTree.SelectedNode is { } folderNode && _snippetFolderNodes.TryGetValue(folderNode, out var folder))
            {
                SetSelectedSnippetFolder(folder);
            }
        };
        _snippetLayoutGrid.Children.Add(Card(BuildSnippetListPanel(), new Thickness(8)));
        _snippetToolbarGrid.Children.Add(_snippetSearchHost);
        _snippetTree.MaxHeight = 430;

        var details = new StackPanel { Spacing = 12 };
        var detailsHeader = new Grid { ColumnSpacing = 12 };
        detailsHeader.ColumnDefinitions.Add(new ColumnDefinition());
        detailsHeader.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        _snippetSelectionTitleText.TextWrapping = TextWrapping.Wrap;
        _snippetSelectionTitleText.VerticalAlignment = VerticalAlignment.Center;
        detailsHeader.Children.Add(_snippetSelectionTitleText);
        details.Children.Add(detailsHeader);
        _snippetPreviewBox.IsReadOnly = true;
        _snippetPreviewBox.AcceptsReturn = true;
        _snippetPreviewBox.TextWrapping = TextWrapping.Wrap;
        _snippetPreviewBox.MinHeight = 140;
        _snippetPreviewBox.MaxHeight = 220;
        _snippetPreviewBox.HorizontalAlignment = HorizontalAlignment.Stretch;
        _snippetPreviewBox.Visibility = Visibility.Collapsed;
        ScrollViewer.SetVerticalScrollBarVisibility(_snippetPreviewBox, ScrollBarVisibility.Auto);
        details.Children.Add(_snippetSelectionMetaText);
        details.Children.Add(_snippetPreviewBox);
        var buttons = new Grid { ColumnSpacing = 8, RowSpacing = 8, HorizontalAlignment = HorizontalAlignment.Stretch };
        buttons.ColumnDefinitions.Add(new ColumnDefinition());
        buttons.ColumnDefinitions.Add(new ColumnDefinition());
        buttons.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        buttons.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        Grid.SetColumn(_saveSnippetButton, 1);
        Grid.SetRow(_deleteSnippetButton, 1);
        Grid.SetColumnSpan(_deleteSnippetButton, 2);
        _copySnippetButton.HorizontalAlignment = _saveSnippetButton.HorizontalAlignment = _deleteSnippetButton.HorizontalAlignment = HorizontalAlignment.Stretch;
        _newSnippetButton.Click += async (_, _) => await OpenSnippetEditorAsync(null, _selectedSnippetFolder, string.Empty, string.Empty);
        _saveSnippetButton.Click += async (_, _) =>
        {
            if (_selectedSnippet is null) return;
            var snippet = _runtime.Snippets.Find(_selectedSnippet.Folder, _selectedSnippet.Name);
            await OpenSnippetEditorAsync(_selectedSnippet, snippet?.Folder ?? _selectedSnippet.Folder, snippet?.Name ?? _selectedSnippet.Name, snippet?.Text ?? string.Empty);
        };
        _copySnippetButton.Click += async (_, _) =>
        {
            if (_selectedSnippet is not { } selected)
            {
                return;
            }

            _copySnippetButton.IsEnabled = false;
            var copied = await _runtime.CopySnippetAsync(selected.Folder, selected.Name);
            UpdateSelectedSnippetText();
            if (_selectedSnippet == selected && !_runtime.RequiresHistoryAccessUnlock)
            {
                _snippetCopyStatusKey = copied ? "SnippetCopied" : "SnippetCopyFailed";
                RefreshSnippetCopyStatus();
            }
        };
        _deleteSnippetButton.Click += async (_, _) => await ConfirmAndDeleteSelectedSnippetAsync();
        _exportSnippetsButton.Click += async (_, _) => await ExportSnippetsAsync();
        _importSnippetsButton.Click += async (_, _) => await ImportSnippetsAsync();
        if (Application.Current.Resources["AccentButtonStyle"] is Style copyAccent)
            _copySnippetButton.Style = copyAccent;
        buttons.Children.Add(_copySnippetButton);
        buttons.Children.Add(_saveSnippetButton);
        buttons.Children.Add(_deleteSnippetButton);
        details.Children.Add(buttons);
        _snippetCopyStatus.TextWrapping = TextWrapping.Wrap;
        _snippetCopyStatus.Visibility = Visibility.Collapsed;
        AutomationProperties.SetLiveSetting(_snippetCopyStatus, AutomationLiveSetting.Polite);
        details.Children.Add(_snippetCopyStatus);
        _snippetDetailsCard = Card(details);
        Grid.SetColumn(_snippetDetailsCard, 1);
        _snippetLayoutGrid.Children.Add(_snippetDetailsCard);
        _snippetPage.Children.Add(_snippetLayoutGrid);
        _historyAdaptiveLayout = null;
        LayoutHistoryAndSnippetPanels(SettingsPageMaxWidth);
    }

    private void BuildAboutPage()
    {
        // Identity is one visual group, not four equal data cards.
        AutomationProperties.SetHeadingLevel(_aboutHeaderText, Microsoft.UI.Xaml.Automation.Peers.AutomationHeadingLevel.Level1);
        _aboutPage.Children.Add(_aboutHeaderText);

        var identity = new Grid { ColumnSpacing = 16, Margin = new Thickness(0, 14, 0, 4) };
        identity.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        identity.ColumnDefinitions.Add(new ColumnDefinition());
        AutomationProperties.SetAccessibilityView(_aboutLogoImage, AccessibilityView.Raw);
        identity.Children.Add(_aboutLogoImage);
        var identityText = new StackPanel { Spacing = 4, VerticalAlignment = VerticalAlignment.Center };
        var appIdentity = new TextBlock { Text = "Clipton", FontSize = 24, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold };
        AutomationProperties.SetHeadingLevel(appIdentity, Microsoft.UI.Xaml.Automation.Peers.AutomationHeadingLevel.Level2);
        identityText.Children.Add(appIdentity);
        var version = new Grid { ColumnSpacing = 8 };
        version.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        version.ColumnDefinitions.Add(new ColumnDefinition());
        version.Children.Add(DescriptionText("Version", wrapping: TextWrapping.Wrap));
        var versionValue = new TextBlock { Text = _runtime.AppVersion, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap };
        Grid.SetColumn(versionValue, 1);
        version.Children.Add(versionValue);
        identityText.Children.Add(version);
        // Keep the genuine package identity available without competing with app name/version.
        var packageLabel = DescriptionText(_runtime.PackageStatus == "Unpackaged" ? "PackageDesktopSummary" : "PackageStoreSummary", fontSize: 12, wrapping: TextWrapping.Wrap);
        AutomationProperties.SetHelpText(packageLabel, _runtime.PackageStatus);
        ToolTipService.SetToolTip(packageLabel, _runtime.PackageStatus);
        identityText.Children.Add(packageLabel);
        Grid.SetColumn(identityText, 1);
        identity.Children.Add(identityText);
        _aboutPage.Children.Add(identity);

        _aboutPage.Children.Add(SectionHeader("AppUpdateSection"));
        _aboutPage.Children.Add(BuildStoreUpdateCard());

        _aboutPage.Children.Add(SectionHeader("InformationSupportSection"));
        var documents = new StackPanel { Spacing = 9 };
        documents.Children.Add(InfoLinkRow("Author", "ruhenheim.org", AuthorUrl));
        documents.Children.Add(InfoLinkRow("StorePage", "Microsoft Store", MicrosoftStoreUrl));
        documents.Children.Add(DescriptionText("LocalPrivacySummary", fontSize: 12, wrapping: TextWrapping.Wrap));
        var buttons = SettingActionPanel(640, HorizontalAlignment.Left);
        _termsButton.Click += async (_, _) => await ShowLegalDocumentAsync("TermsOfUse", LegalDocuments.Terms, TermsUrl);
        _privacyButton.Click += async (_, _) => await ShowLegalDocumentAsync("PrivacyPolicy", LegalDocuments.Privacy, PrivacyUrl);
        _licensesButton.Click += async (_, _) => await ShowLegalDocumentAsync("ThirdPartyLicenses", LegalDocuments.ThirdPartyNotices, null);
        buttons.Children.Add(_termsButton);
        buttons.Children.Add(_privacyButton);
        buttons.Children.Add(_licensesButton);
        documents.Children.Add(buttons);
        _aboutPage.Children.Add(FlatSettingsBlock(documents));

        // Exit remains distinct from navigation and document links; existing confirmation is unchanged.
        _aboutPage.Children.Add(RowSeparator(10));
        _exitApplicationButton.Click += async (_, _) => await ConfirmAndExitApplicationAsync();
        _aboutPage.Children.Add(SettingCard("ExitApplication", "ExitApplicationDescription", _exitApplicationButton));
    }

    private async Task ShowLegalDocumentAsync(string titleKey, string documentName, string? webUrl)
    {
        if (_root.XamlRoot is null)
        {
            return;
        }

        var language = _runtime.EffectiveLocale.Split('-')[0];
        var markdown = LegalDocuments.Load(documentName, language);
        if (markdown is null)
        {
            if (webUrl is not null)
            {
                OpenExternalUrl(webUrl);
            }

            return;
        }

        var viewer = new ScrollViewer
        {
            Content = LegalDocuments.BuildView(markdown),
            MaxHeight = 440,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            Padding = new Thickness(0, 0, 12, 0)
        };
        var dialog = new ContentDialog
        {
            Title = _runtime.Translate(titleKey),
            Content = viewer,
            CloseButtonText = _runtime.Translate("Close"),
            DefaultButton = ContentDialogButton.Close,
            XamlRoot = _root.XamlRoot,
            RequestedTheme = DialogTheme
        };
        dialog.Resources["ContentDialogMaxWidth"] = 760.0;
        if (webUrl is not null)
        {
            dialog.PrimaryButtonText = _runtime.Translate("OpenInBrowser");
            dialog.PrimaryButtonClick += (_, _) => OpenExternalUrl(webUrl);
        }

        await ShowContentDialogAsync(dialog);
    }

    private UIElement BuildStoreUpdateCard()
    {
        var body = new StackPanel { Spacing = 9 };
        body.Children.Add(DescriptionText("StoreUpdateConsentSummary", fontSize: 12, wrapping: TextWrapping.Wrap));


        var status = new Grid { ColumnSpacing = 8 };
        status.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        status.ColumnDefinitions.Add(new ColumnDefinition());
        status.Children.Add(_storeUpdateProgressRing);
        Grid.SetColumn(_storeUpdateStatusText, 1);
        status.Children.Add(_storeUpdateStatusText);
        body.Children.Add(status);

        var actions = SettingActionPanel(640, HorizontalAlignment.Left);
        _checkStoreUpdateButton.Click += async (_, _) =>
        {
            if (!_checkStoreUpdateButton.IsEnabled || !_checkStoreUpdateCooldown.TryEnter())
            {
                return;
            }

            _checkStoreUpdateButton.IsEnabled = false;
            await CheckStoreUpdatesAsync(userInitiated: true);
        };
        _installStoreUpdateButton.Click += async (_, _) =>
        {
            if (!_installStoreUpdateButton.IsEnabled || !_installStoreUpdateCooldown.TryEnter())
            {
                return;
            }

            _installStoreUpdateButton.IsEnabled = false;
            await InstallStoreUpdatesAsync();
        };
        _installStoreUpdateButton.Visibility = Visibility.Collapsed;
        _changelogLinkButton.Padding = new Thickness(0);
        _changelogLinkButton.VerticalAlignment = VerticalAlignment.Center;
        _changelogLinkButton.Click += (_, _) => OpenExternalUrl(ChangelogUrl);
        ToolTipService.SetToolTip(_changelogLinkButton, ChangelogUrl);
        actions.Children.Add(_checkStoreUpdateButton);
        actions.Children.Add(_installStoreUpdateButton);
        actions.Children.Add(_changelogLinkButton);
        body.Children.Add(actions);

        _autoCheckStoreUpdatesToggle.IsEnabled = CanUseStoreUpdates;
        _autoCheckStoreUpdatesToggle.Toggled += (_, _) =>
        {
            if (_loading) return;
            _runtime.SetAutoCheckStoreUpdates(_autoCheckStoreUpdatesToggle.IsOn);
        };
        body.Children.Add(SettingsRowContent("AutoCheckStoreUpdates", "AutoCheckStoreUpdatesDescription", _autoCheckStoreUpdatesToggle, false));
        ApplySettingControlAutomation(_autoCheckStoreUpdatesToggle, "AutoCheckStoreUpdates", "AutoCheckStoreUpdatesDescription");

        if (_runtime.StoreUpdateLastCheckedAt is { } lastChecked && !IsDebugStoreUpdateAvailableForced())
        {
            SetStoreUpdateStatus(
                _storeUpdateAvailable ? "StoreUpdateStatusAvailable" : "StoreUpdateStatusNotAvailable",
                isBusy: false,
                canCheck: true,
                canInstall: _storeUpdateAvailable,
                FormatStoreUpdateCheckedAt(lastChecked));
        }
        else
        {
            SetStoreUpdateStatus("StoreUpdateStatusIdle", isBusy: false, canCheck: true, canInstall: false);
        }

        return FlatSettingsBlock(body);
    }

    private void BuildDonationPage()
    {
        _donationPage.Children.Add(PageHeader(_donationHeaderText, _donationDescriptionText));

        var content = new StackPanel { Spacing = 16 };
        content.Children.Add(DescriptionText("DonationSupportMessage", fontSize: 14, wrapping: TextWrapping.Wrap));

        _donationFallbackText.FontWeight = Microsoft.UI.Text.FontWeights.SemiBold;
        _donationFallbackText.Text = _runtime.Translate("BuyMeACoffee");
        _donationButton.HorizontalAlignment = HorizontalAlignment.Left;
        _donationButton.HorizontalContentAlignment = HorizontalAlignment.Center;
        _donationButton.MaxWidth = 272;
        _donationButton.MinHeight = 44;
        _donationButton.Click += (_, _) => OpenExternalUrl(DonationUrl);
        AutomationProperties.SetName(_donationButton, _runtime.Translate("BuyMeACoffee"));
        AutomationProperties.SetHelpText(_donationButton, _runtime.Translate("DonationOpenBuyMeACoffee"));
        ToolTipService.SetToolTip(_donationButton, DonationUrl);
        AutomationProperties.SetAccessibilityView(_donationImage, AccessibilityView.Raw);
        _donationImage.ImageFailed += (_, _) => { _donationImageFailed = true; RefreshDonationButtonImage(); };
        RefreshDonationButtonImage();
        content.Children.Add(_donationButton);
        _donationPage.Children.Add(FlatSettingsBlock(content));
    }

    private void RefreshDonationButtonImage()
    {
        // The official local asset is used without tint or aspect-ratio changes.
        // High contrast / missing file gets a fully native, readable text button.
        var showImage = !_runtime.IsHighContrast && !_donationImageFailed && File.Exists(AppAssets.DonationImagePath);
        if (showImage && _donationImage.Source is null)
        {
            _donationImage.Source = new BitmapImage(new Uri(AppAssets.DonationImagePath));
        }
        _donationButton.Padding = showImage ? new Thickness(0) : new Thickness(12, 6, 12, 6);
        _donationButton.BorderThickness = showImage ? new Thickness(0) : new Thickness(1);
        _donationButton.Content = showImage ? _donationImage : _donationFallbackText;
    }

    private static async void OpenExternalUrl(string url)
    {
        try
        {
            if (!await ExternalLauncher.OpenUriAsync(url))
            {
                QueueUrlClipboardFallback(url);
            }
        }
        catch
        {
            QueueUrlClipboardFallback(url);
        }
    }

    private static void QueueUrlClipboardFallback(string url)
    {
        _ = Task.Run(() =>
        {
            try
            {
                ClipboardBridge.PutText(url);
            }
            catch (Exception exception)
            {
                AppDiagnostics.Log(exception, "Open URL fallback");
            }
        });
    }

    private async Task EnsureStoreUpdateCheckStartedAsync()
    {
        if (_storeUpdateCheckStarted || !_runtime.Settings.AutoCheckStoreUpdates)
        {
            return;
        }

        _storeUpdateCheckStarted = true;
        try
        {
            await CheckStoreUpdatesAsync(userInitiated: false);
        }
        catch (Exception exception)
        {
            AppDiagnostics.Log(exception, "Store update auto-check");
        }
    }

    private async Task CheckStoreUpdatesAsync(bool userInitiated)
    {
        if (!DispatcherQueue.HasThreadAccess)
        {
            await RunOnUiThreadAsync(() => CheckStoreUpdatesAsync(userInitiated));
            return;
        }

        if (_storeUpdateChecking || _storeUpdateInstalling)
        {
            return;
        }

        _storeUpdateChecking = true;
        _storeUpdateCheckCompleted = false;
        var checkStartedTimestamp = Stopwatch.GetTimestamp();
        SetStoreUpdateStatus("StoreUpdateStatusChecking", isBusy: true, canCheck: false, canInstall: false);
        try
        {
            if (IsDebugStoreUpdateAvailableForced())
            {
                _storePackageUpdates = [];
                _storeUpdateAvailable = true;
                await DelayStoreUpdateResultIfNeededAsync(checkStartedTimestamp, userInitiated);
                SetStoreUpdateStatus("StoreUpdateStatusAvailable", isBusy: false, canCheck: true, canInstall: false, FormatStoreUpdateCheckedAt());
                UpdateNavButtonContents();
                return;
            }

            if (string.Equals(_runtime.PackageStatus, "Unpackaged", StringComparison.Ordinal))
            {
                _storePackageUpdates = [];
                _storeUpdateAvailable = false;
                await DelayStoreUpdateResultIfNeededAsync(checkStartedTimestamp, userInitiated);
                SetStoreUpdateStatus("StoreUpdateStatusNotSupported", isBusy: false, canCheck: true, canInstall: false);
                UpdateNavButtonContents();
                return;
            }

            var context = StoreContext.GetDefault();
            InitializeStoreContextWindow(context);
            _storePackageUpdates = (await context.GetAppAndOptionalStorePackageUpdatesAsync()).ToArray();
            _storeUpdateAvailable = _storePackageUpdates.Count > 0;
            _runtime.ReportStoreUpdateAvailability(_storeUpdateAvailable);
            await DelayStoreUpdateResultIfNeededAsync(checkStartedTimestamp, userInitiated);
            SetStoreUpdateStatus(
                _storeUpdateAvailable ? "StoreUpdateStatusAvailable" : "StoreUpdateStatusNotAvailable",
                isBusy: false,
                canCheck: true,
                canInstall: _storeUpdateAvailable,
                FormatStoreUpdateCheckedAt());
            UpdateNavButtonContents();
        }
        catch (Exception exception)
        {
            AppDiagnostics.Log(exception, userInitiated ? "Store update manual-check" : "Store update auto-check");
            _storePackageUpdates = [];
            _storeUpdateAvailable = false;
            await DelayStoreUpdateResultIfNeededAsync(checkStartedTimestamp, userInitiated);
            SetStoreUpdateStatus("StoreUpdateStatusFailed", isBusy: false, canCheck: true, canInstall: false, exception.Message);
            UpdateNavButtonContents();
        }
        finally
        {
            _storeUpdateChecking = false;
            if (userInitiated)
            {
                _checkStoreUpdateCooldown.Restart();
                ScheduleStoreUpdateButtonRefresh(_checkStoreUpdateCooldown);
            }

            if (!string.Equals(_storeUpdateStatusKey, "StoreUpdateStatusChecking", StringComparison.Ordinal))
            {
                _storeUpdateCheckCompleted = true;
            }

            RefreshStoreUpdateTexts();
            UpdateStoreUpdateButtons();
        }
    }

    private void ScheduleStoreUpdateButtonRefresh(ClickCooldown cooldown)
    {
        _ = Task.Delay(cooldown.Duration + TimeSpan.FromMilliseconds(100))
            .ContinueWith(_ => DispatcherQueue.TryEnqueue(UpdateStoreUpdateButtons), TaskScheduler.Default);
    }

    private static async Task DelayStoreUpdateResultIfNeededAsync(long startedTimestamp, bool userInitiated)
    {
        if (!userInitiated)
        {
            return;
        }

        var remaining = TimeSpan.FromMilliseconds(StoreUpdateManualCheckMinimumBusyMilliseconds) - Stopwatch.GetElapsedTime(startedTimestamp);
        if (remaining > TimeSpan.Zero)
        {
            await Task.Delay(remaining);
        }
    }

    private async Task InstallStoreUpdatesAsync()
    {
        if (!DispatcherQueue.HasThreadAccess)
        {
            await RunOnUiThreadAsync(InstallStoreUpdatesAsync);
            return;
        }

        if (_storeUpdateInstalling)
        {
            return;
        }

        if (_storePackageUpdates.Count == 0)
        {
            await CheckStoreUpdatesAsync(userInitiated: true);
            if (_storePackageUpdates.Count == 0)
            {
                return;
            }
        }

        _storeUpdateInstalling = true;
        SetStoreUpdateStatus("StoreUpdateStatusInstalling", isBusy: true, canCheck: false, canInstall: false);
        try
        {
            _runtime.PrepareForUpdate();
            var context = StoreContext.GetDefault();
            InitializeStoreContextWindow(context);
            var result = await context.RequestDownloadAndInstallStorePackageUpdatesAsync(_storePackageUpdates);
            if (result.OverallState == StorePackageUpdateState.Completed)
            {
                _storePackageUpdates = [];
                _storeUpdateAvailable = false;
                _runtime.ReportStoreUpdateAvailability(false);
                SetStoreUpdateStatus("StoreUpdateResultCompleted", isBusy: false, canCheck: true, canInstall: false);
            }
            else
            {
                SetStoreUpdateStatus(
                    GetStoreUpdateResultKey(result.OverallState),
                    isBusy: false,
                    canCheck: true,
                    canInstall: _storePackageUpdates.Count > 0);
            }

            UpdateNavButtonContents();
        }
        catch (Exception exception)
        {
            AppDiagnostics.Log(exception, "Store update install");
            SetStoreUpdateStatus("StoreUpdateStatusFailed", isBusy: false, canCheck: true, canInstall: _storePackageUpdates.Count > 0, exception.Message);
        }
        finally
        {
            _storeUpdateInstalling = false;
            _installStoreUpdateCooldown.Restart();
            ScheduleStoreUpdateButtonRefresh(_installStoreUpdateCooldown);
            UpdateStoreUpdateButtons();
        }
    }

    private static string GetStoreUpdateResultKey(StorePackageUpdateState state) => state switch
    {
        StorePackageUpdateState.Canceled => "StoreUpdateResultCanceled",
        StorePackageUpdateState.ErrorLowBattery => "StoreUpdateResultLowBattery",
        StorePackageUpdateState.ErrorWiFiRecommended or StorePackageUpdateState.ErrorWiFiRequired => "StoreUpdateResultWiFi",
        _ => "StoreUpdateResultFailed"
    };

    private InfoBadge CreateUpdateBadge()
    {
        Brush background = new SolidColorBrush(ColorHelper.FromArgb(0xFF, 0x32, 0x84, 0xF5));
        Brush foreground = new SolidColorBrush(Colors.White);
        if (_runtime.IsHighContrast
            && Application.Current.Resources.TryGetValue("SystemColorHighlightColorBrush", out var highlight) && highlight is Brush highlightBrush
            && Application.Current.Resources.TryGetValue("SystemColorHighlightTextColorBrush", out var highlightText) && highlightText is Brush highlightTextBrush)
        {
            background = highlightBrush;
            foreground = highlightTextBrush;
        }

        var badge = new InfoBadge();
        if (Application.Current.Resources.TryGetValue("AttentionDotInfoBadgeStyle", out var style) && style is Style badgeStyle)
        {
            badge.Style = badgeStyle;
        }

        badge.Width = 24;
        badge.Height = 24;
        badge.MinWidth = 24;
        badge.MinHeight = 24;
        badge.MaxHeight = 24;
        badge.Padding = new Thickness(2);
        badge.Background = background;
        badge.Foreground = foreground;
        badge.Template = (ControlTemplate)XamlReader.Load(UpdateBadgeTemplate);
        return badge;
    }

    private const string UpdateBadgeTemplate =
        "<ControlTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' TargetType='InfoBadge'>" +
        "<Grid><Ellipse Fill='{TemplateBinding Background}' />" +
        "<Viewbox Margin='{TemplateBinding Padding}' Stretch='Uniform'><Canvas Width='960' Height='960'>" +
        "<Path Fill='{TemplateBinding Foreground}' Data='M480-344.46 317.23-507.23l37.16-36.38L454-444v-352h52v352l99.61-99.61 37.16 36.38L480-344.46ZM276.03-212q-27.03 0-45.53-18.65T212-276.31v-60.46h52v60.46q0 4.62 3.85 8.46 3.84 3.85 8.46 3.85h407.38q4.62 0 8.46-3.85 3.85-3.84 3.85-8.46v-60.46h52v60.46q0 27.01-18.66 45.66Q710.68-212 683.65-212H276.03Z'>" +
        "<Path.RenderTransform><TranslateTransform Y='960' /></Path.RenderTransform></Path>" +
        "</Canvas></Viewbox></Grid></ControlTemplate>";

    private void InitializeStoreContextWindow(StoreContext context)
    {
        if (_hwnd != IntPtr.Zero)
        {
            InitializeWithWindow.Initialize(context, _hwnd);
        }
    }

    private static bool IsDebugStoreUpdateAvailableForced()
    {
#if DEBUG
        var value = Environment.GetEnvironmentVariable("CLIPTON_DEBUG_STORE_UPDATE_AVAILABLE");
        return string.Equals(value, "1", StringComparison.Ordinal)
            || string.Equals(value, "true", StringComparison.OrdinalIgnoreCase);
#else
        return false;
#endif
    }

    private string FormatStoreUpdateCheckedAt(DateTimeOffset? checkedAt = null)
    {
        return (checkedAt ?? DateTimeOffset.Now).ToString("HH:mm", System.Globalization.CultureInfo.CurrentCulture);
    }

    private void OnStoreUpdateAvailabilityChanged(object? sender, EventArgs e)
    {
        _ = DispatcherQueue.TryEnqueue(() =>
        {
            var available = _runtime.StoreUpdateAvailable;
            if (_storeUpdateChecking || _storeUpdateInstalling || available == _storeUpdateAvailable)
            {
                return;
            }

            _storeUpdateAvailable = available;
            SetStoreUpdateStatus(
                available ? "StoreUpdateStatusAvailable" : "StoreUpdateStatusNotAvailable",
                isBusy: false,
                canCheck: true,
                canInstall: available,
                FormatStoreUpdateCheckedAt(_runtime.StoreUpdateLastCheckedAt));
            UpdateNavButtonContents();
        });
    }

    private void SetStoreUpdateStatus(string key, bool isBusy, bool canCheck, bool canInstall, string? detail = null)
    {
        _storeUpdateStatusKey = key;
        _storeUpdateStatusDetail = detail;
        _storeUpdateProgressRing.IsActive = isBusy;
        _storeUpdateProgressRing.Visibility = isBusy ? Visibility.Visible : Visibility.Collapsed;
        _checkStoreUpdateButton.Tag = canCheck;
        _installStoreUpdateButton.Tag = canInstall;
        RefreshStoreUpdateTexts();
        UpdateStoreUpdateButtons();
    }

    private void RefreshStoreUpdateTexts()
    {
        var checkLabelKey = _storeUpdateChecking
            ? "CheckingForUpdates"
            : _storeUpdateCheckCompleted
                ? "CheckAgainForUpdates"
                : "CheckForUpdates";
        SetCommandButton(_checkStoreUpdateButton, "\uE72C", _runtime.Translate(checkLabelKey));
        SetCommandButton(_installStoreUpdateButton, "\uE895", _runtime.Translate("InstallUpdate"));
        _changelogLinkButton.Content = _runtime.Translate("OpenChangelog");
        AutomationProperties.SetName(_changelogLinkButton, _runtime.Translate("OpenChangelog"));
        var text = _runtime.Translate(_storeUpdateStatusKey);
        var detail = _storeUpdateStatusDetail is null ? text : string.Format(text, _storeUpdateStatusDetail);
        _storeUpdateStatusText.Text = _storeUpdateStatusKey == "StoreUpdateStatusFailed"
            ? _runtime.Translate("StoreUpdateFailedSummary") : detail;
        AutomationProperties.SetHelpText(_storeUpdateStatusText, detail);
        ToolTipService.SetToolTip(_storeUpdateStatusText, detail);
        ApplySettingDetails(_checkStoreUpdateButton, _storeUpdateStatusKey == "StoreUpdateStatusFailed"
            ? $"{_runtime.Translate("StoreUpdateDescription")}\n{detail}"
            : _runtime.Translate("StoreUpdateDescription"));
    }

    private void UpdateStoreUpdateButtons()
    {
        var canCheck = _checkStoreUpdateButton.Tag is bool check && check;
        var canInstall = _installStoreUpdateButton.Tag is bool install && install;
        _checkStoreUpdateButton.IsEnabled = canCheck && !_storeUpdateChecking && !_storeUpdateInstalling
            && !_checkStoreUpdateCooldown.IsCoolingDown;
        _installStoreUpdateButton.IsEnabled = canInstall && !_storeUpdateChecking && !_storeUpdateInstalling
            && !_installStoreUpdateCooldown.IsCoolingDown;
        _installStoreUpdateButton.Visibility = canInstall ? Visibility.Visible : Visibility.Collapsed;
    }

    private async Task SetStartupAsync()
    {
        if (!DispatcherQueue.HasThreadAccess)
        {
            await RunOnUiThreadAsync(SetStartupAsync);
            return;
        }

        if (_loading || _startupRegistrationSaving) return;
        _startupRegistrationSaving = true;
        _startupToggle.IsEnabled = false;
        var requested = _startupToggle.IsOn;
        var previous = _runtime.Settings.StartWithWindows;
        Exception? startupException = null;
        try
        {
            await _runtime.SetStartWithWindowsAsync(requested).ConfigureAwait(false);
        }
        catch (Exception exception)
        {
            startupException = exception;
            AppDiagnostics.Log(exception, "Startup registration");
            _runtime.Settings.StartWithWindows = previous;
        }
        finally
        {
            await RunOnUiThreadAsync(() =>
            {
                _loading = true;
                try
                {
                    _startupToggle.IsOn = startupException is null
                        ? _runtime.Settings.StartWithWindows
                        : previous;
                }
                finally
                {
                    _loading = false;
                    _startupToggle.IsEnabled = !_runtime.IsSafeMode;
                    _startupRegistrationSaving = false;
                    RefreshTexts();
                }
            });
        }
    }

    private async Task SetStartupAsyncSafely()
    {
        try
        {
            await SetStartupAsync();
        }
        catch (Exception exception)
        {
            AppDiagnostics.Log(exception, "Startup toggle");
            try
            {
                await RunOnUiThreadAsync(() =>
                {
                    _loading = true;
                    try
                    {
                        _startupToggle.IsOn = _runtime.Settings.StartWithWindows;
                    }
                    finally
                    {
                        _loading = false;
                        _startupToggle.IsEnabled = !_runtime.IsSafeMode;
                        _startupRegistrationSaving = false;
                    }
                });
            }
            catch (Exception recoveryException)
            {
                AppDiagnostics.Log(recoveryException, "Startup toggle recovery");
            }
        }
    }

    private Task RunOnUiThreadAsync(Action action)
    {
        if (DispatcherQueue.HasThreadAccess)
        {
            action();
            return Task.CompletedTask;
        }

        var completion = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        if (!DispatcherQueue.TryEnqueue(() =>
        {
            try
            {
                action();
                completion.SetResult();
            }
            catch (Exception exception)
            {
                completion.SetException(exception);
            }
        }))
        {
            completion.SetException(new InvalidOperationException("Unable to enqueue UI work."));
        }

        return completion.Task;
    }

    private Task RunOnUiThreadAsync(Func<Task> action)
    {
        if (DispatcherQueue.HasThreadAccess)
        {
            return action();
        }

        var completion = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        if (!DispatcherQueue.TryEnqueue(async () =>
        {
            try
            {
                await action();
                completion.SetResult();
            }
            catch (Exception exception)
            {
                completion.SetException(exception);
            }
        }))
        {
            completion.SetException(new InvalidOperationException("Unable to enqueue UI work."));
        }

        return completion.Task;
    }

    private void SaveStartupWindowOptions()
    {
        if (_loading) return;
        _runtime.SetHideSettingsWindowOnStartup(_hideSettingsWindowOnStartupToggle.IsOn);
    }

    private async Task TryApplyHotkeyAsync(string hotkey)
    {
        if (_loading)
        {
            return;
        }

        var result = _runtime.ApplyHotkey(hotkey);
        if (result == ShortcutInputResult.Valid)
        {
            RefreshTexts();
            return;
        }

        await ShowMessageDialogAsync(
            _runtime.Translate("Hotkey"),
            result is ShortcutInputResult.SaveFailed or ShortcutInputResult.RecoveryFailed
                ? ShortcutValidationMessage(result, global: true)
                : _runtime.Translate("HotkeyUnavailable"),
            _runtime.Translate("Close"));
        RefreshTexts();
    }

    private async Task ConfirmAndResetHotkeyAsync()
    {
        var defaultHotkey = HotkeyGesture.Default.ToString();
        if (!_runtime.HotkeyNeedsSave && string.Equals(_runtime.Settings.Hotkey, defaultHotkey, StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        var confirmed = await ConfirmDialogAsync(
            _runtime.Translate("ConfirmResetHotkeyTitle"),
            string.Format(_runtime.Translate("ConfirmResetHotkeyMessage"), defaultHotkey),
            _runtime.Translate("ResetHotkey"),
            _runtime.Translate("Cancel"));
        if (!confirmed)
        {
            return;
        }

        await TryApplyHotkeyAsync(defaultHotkey);
        if (!_resetHotkeyButton.IsEnabled) _hotkeyBox.Focus(FocusState.Programmatic);
    }

    private async Task CaptureCustomHotkeyAsync()
    {
        var hotkey = await PromptForHotkeyAsync();
        if (hotkey is not null)
        {
            await TryApplyHotkeyAsync(hotkey);
        }
    }

    private async Task SaveHistoryOptionsAsync()
    {
        if (_loading || _historyOptionsSaving) return;
        _historyOptionsSaving = true;
        try
        {
            if (_runtime.Settings.PersistEncryptedHistory && !_persistHistoryToggle.IsOn)
            {
                var confirmed = await ConfirmDialogAsync(
                    _runtime.Translate("ConfirmDisablePersistHistoryTitle"),
                    _runtime.Translate("ConfirmDisablePersistHistoryMessage"),
                    _runtime.Translate("DisablePersistHistory"),
                    _runtime.Translate("Cancel"),
                critical: true);
                if (!confirmed)
                {
                    _loading = true;
                    try
                    {
                        _persistHistoryToggle.IsOn = true;
                    }
                    finally
                    {
                        _loading = false;
                    }

                    return;
                }
            }

            if (_runtime.Settings.PauseCapture != _pauseCaptureToggle.IsOn || _runtime.PauseCaptureNeedsSave)
            {
                if (!_runtime.SetPauseCapture(_pauseCaptureToggle.IsOn))
                {
                    RefreshTexts();
                    await ShowMessageDialogAsync(_runtime.Translate("PauseCapture"),
                        _runtime.Translate("CapturePauseSaveFailed"), _runtime.Translate("Close"));
                    return;
                }
            }

            if (_runtime.Settings.PersistEncryptedHistory != _persistHistoryToggle.IsOn)
            {
                _runtime.SetPersistEncryptedHistory(_persistHistoryToggle.IsOn);
            }

            if (_runtime.Settings.SaveHistorySourceMetadata != _saveSourceMetadataToggle.IsOn)
            {
                _runtime.SetSaveHistorySourceMetadata(_saveSourceMetadataToggle.IsOn);
            }

            if (_runtime.Settings.MaskSensitiveContent != _maskSensitiveContentToggle.IsOn)
            {
                _runtime.SetMaskSensitiveContent(_maskSensitiveContentToggle.IsOn);
            }

            RefreshItems();
            UpdateCaptureStatus();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.Cryptography.CryptographicException)
        {
            AppDiagnostics.Log(ex, "Save history options");
            RefreshTexts();
            await ShowMessageDialogAsync(_runtime.Translate("HistorySettings"),
                _runtime.Translate("HistoryOptionsSaveFailed"), _runtime.Translate("Close"));
        }
        finally
        {
            _historyOptionsSaving = false;
        }
    }

    private void RefreshExcludedCaptureApplicationsEditor()
    {
        var text = string.Join(Environment.NewLine, _runtime.Settings.ExcludedCaptureApplicationPatterns);
        if (!string.Equals(_excludedCaptureAppsBox.Text, text, StringComparison.Ordinal))
        {
            _excludedCaptureAppsBox.Text = text;
        }

        UpdateExcludedCaptureApplicationsSaveState();
    }

    private void SaveExcludedCaptureApplications()
    {
        if (_loading)
        {
            return;
        }

        _runtime.SetExcludedCaptureApplicationPatterns(GetExcludedCaptureApplicationPatternsFromEditor());
        RefreshExcludedCaptureApplicationsEditor();
        _excludedCaptureAppsEditorExpanded = false;
        UpdateExcludedCaptureApplicationsEditorVisibility();
    }

    private void UpdateExcludedCaptureApplicationsSaveState()
    {
        var editorPatterns = GetExcludedCaptureApplicationPatternsFromEditor();
        var hasChanges = !editorPatterns.SequenceEqual(
            _runtime.Settings.ExcludedCaptureApplicationPatterns,
            StringComparer.OrdinalIgnoreCase);
        _saveExcludedCaptureAppsButton.IsEnabled = hasChanges;
        _excludedCaptureAppsStatusText.Text = hasChanges
            ? _runtime.Translate("ExcludedCaptureApplicationsUnsaved")
            : _runtime.Settings.ExcludedCaptureApplicationPatterns.Length == 0
                ? _runtime.Translate("ExcludedCaptureApplicationsEmpty")
                : string.Format(
                    _runtime.Translate("ExcludedCaptureApplicationsSaved"),
                    _runtime.Settings.ExcludedCaptureApplicationPatterns.Length);
    }

    private void ToggleExcludedCaptureApplicationsEditor()
    {
        _excludedCaptureAppsEditorExpanded = !_excludedCaptureAppsEditorExpanded;
        UpdateExcludedCaptureApplicationsEditorVisibility();
        if (_excludedCaptureAppsEditorExpanded)
        {
            _excludedCaptureAppsBox.Focus(FocusState.Programmatic);
        }
    }

    private void UpdateExcludedCaptureApplicationsEditorVisibility()
    {
        _excludedCaptureAppsEditorPanel.Visibility = _excludedCaptureAppsEditorExpanded
            ? Visibility.Visible
            : Visibility.Collapsed;

        SetCommandButton(
            _toggleExcludedCaptureAppsEditorButton,
            _excludedCaptureAppsEditorExpanded ? "\uE711" : "\uE70F",
            _runtime.Translate(_excludedCaptureAppsEditorExpanded
                ? "ExcludedCaptureApplicationsCollapse"
                : "ExcludedCaptureApplicationsExpand"));
    }

    private string[] GetExcludedCaptureApplicationPatternsFromEditor()
    {
        return ApplicationExclusionList.Normalize(_excludedCaptureAppsBox.Text
            .Split(["\r\n", "\n", "\r"], StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries));
    }

    private async Task ChangeHistoryAccessLockEnabledAsync()
    {
        if (_loading)
        {
            return;
        }

        var requested = _historyAccessLockToggle.IsOn;
        if (requested)
        {
            if (!_runtime.IsHistoryAccessLockConfigured)
            {
                var pin = await PromptForNewHistoryAccessPinAsync();
                if (pin is null)
                {
                    ResetHistoryAccessLockControls();
                    return;
                }

                _runtime.ConfigureHistoryAccessLock(pin, GetSelectedHistoryAccessLockTimeout());
            }
            else
            {
                _runtime.SetHistoryAccessLockEnabled(true);
            }
        }
        else
        {
            if (_runtime.IsHistoryAccessLockEnabled && !await PromptForHistoryAccessPinAsync(_runtime.Translate("DisableHistoryAccessLock")))
            {
                ResetHistoryAccessLockControls();
                return;
            }

            _runtime.SetHistoryAccessLockEnabled(false);
        }

        UpdateHistoryAccessLockUi();
    }

    private async Task ChangeHistoryAccessPinAsync()
    {
        if (_runtime.IsHistoryAccessLockConfigured
            && !await PromptForHistoryAccessPinAsync(_runtime.Translate("ChangePin")))
        {
            return;
        }

        var pin = await PromptForNewHistoryAccessPinAsync();
        if (pin is null)
        {
            return;
        }

        _runtime.ConfigureHistoryAccessLock(pin, GetSelectedHistoryAccessLockTimeout());
        ResetHistoryAccessLockControls();
    }

    private async Task ConfirmAndResetHistoryAccessLockAsync()
    {
        var confirmed = await ConfirmDialogAsync(
            _runtime.Translate("ConfirmResetHistoryAccessLockTitle"),
            _runtime.Translate("ConfirmResetHistoryAccessLockMessage"),
            _runtime.Translate("ResetPinAndClearHistory"),
            _runtime.Translate("Cancel"),
                critical: true);
        if (!confirmed)
        {
            return;
        }

        try
        {
            _runtime.ResetHistoryAccessLockAndClearProtectedData();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.Cryptography.CryptographicException)
        {
            await ShowMessageDialogAsync(
                _runtime.Translate("ConfirmResetHistoryAccessLockTitle"),
                string.Format(_runtime.Translate("ImportExportFailed"), ex.Message),
                _runtime.Translate("Close"));
        }
        finally
        {
            ResetHistoryAccessLockControls();
        }
    }

    private void ChangeHistoryAccessLockTimeout()
    {
        if (_loading)
        {
            return;
        }

        _runtime.SetHistoryAccessLockTimeoutMinutes(GetSelectedHistoryAccessLockTimeout());
        UpdateHistoryAccessLockUi();
    }

    private int GetSelectedHistoryAccessLockTimeout()
    {
        return _historyAccessLockTimeoutBox.SelectedItem is ComboBoxItem { Tag: string tag } && int.TryParse(tag, out var parsed)
            ? HistoryAccessLockCredential.NormalizeTimeoutMinutes(parsed)
            : _runtime.Settings.HistoryAccessLockTimeoutMinutes;
    }

    private void ResetHistoryAccessLockControls()
    {
        _loading = true;
        try
        {
            _historyAccessLockToggle.IsOn = _runtime.Settings.HistoryAccessLockEnabled && _runtime.IsHistoryAccessLockConfigured;
            SetComboSelection(_historyAccessLockTimeoutBox, _runtime.Settings.HistoryAccessLockTimeoutMinutes.ToString(), refreshSelectionBox: true);
        }
        finally
        {
            _loading = false;
        }

        UpdateHistoryAccessLockUi();
    }

    private void UpdateHistoryAccessLockUi()
    {
        var configured = _runtime.IsHistoryAccessLockConfigured;
        var enabled = _runtime.IsHistoryAccessLockEnabled;
        SetCommandButton(_historyAccessLockPinButton, "\uE72E", configured ? _runtime.Translate("ChangePin") : _runtime.Translate("SetPin"));
        SetCommandButton(_historyAccessLockResetButton, "\uE777", _runtime.Translate("ResetPinAndClearHistory"));
        SetCommandButton(_historyAccessLockNowButton, "\uE785", _runtime.Translate("LockNow"));
        _historyAccessLockTimeoutBox.IsEnabled = configured;
        _historyAccessLockResetButton.IsEnabled = configured;
        _historyAccessLockNowButton.IsEnabled = enabled;
        _historyAccessLockStatusText.Text = !configured
            ? _runtime.Translate("HistoryAccessLockStatusNotConfigured")
            : enabled
                ? _runtime.Translate("HistoryAccessLockStatusEnabled")
                : _runtime.Translate("HistoryAccessLockStatusDisabled");
    }

    private void UpdateCaptureStatus()
    {
        var t = _runtime.Translate;
        _captureStatusText.Text = $"{t("PauseCapture")}: {t("ToggleOn")}";
        _savePausedCaptureButton.Content = t("SavePausedCapture");
        _savePausedCaptureButton.Visibility = _runtime.PauseCaptureNeedsSave ? Visibility.Visible : Visibility.Collapsed;
        _capturePausePendingText.Text = t("CapturePauseSaveFailed");
        _capturePausePendingText.Visibility = _savePausedCaptureButton.Visibility;
        AutomationProperties.SetName(_savePausedCaptureButton, t("SavePausedCapture"));
        ToolTipService.SetToolTip(_savePausedCaptureButton, t("CapturePauseSaveFailed"));
        AutomationProperties.SetName(_captureStatusPill, $"{_captureStatusText.Text} · {t("HistorySettings")}");
        ToolTipService.SetToolTip(_captureStatusPill, _runtime.PauseCaptureNeedsSave ? t("CapturePauseSaveFailed") : t("HistorySettings"));
        UpdateNavigationPaneFooterVisibility();
    }

    private void NavigateToPauseCaptureSetting()
    {
        if (!_runtime.Settings.PauseCapture)
        {
            return;
        }

        // Navigation only: explicitly changing the switch is the action
        // that resumes clipboard recording.
        SelectPage(2);
        DispatcherQueue.TryEnqueue(() =>
        {
            if (_selectedPageIndex != 2)
            {
                return;
            }

            _pauseCaptureToggle.StartBringIntoView(new BringIntoViewOptions { AnimationDesired = false, VerticalAlignmentRatio = 0.0 });
            _pauseCaptureToggle.Focus(FocusState.Programmatic);
        });
    }

    private void ChangeQuickMenuTopLevelHistoryItems()
    {
        if (_loading || _quickMenuTopLevelHistoryItemsBox.SelectedItem is not ComboBoxItem selected || selected.Tag is not string tag)
        {
            return;
        }

        var count = int.TryParse(tag, out var parsed) ? parsed : _runtime.Settings.QuickMenuTopLevelHistoryItems;
        if (_runtime.Settings.QuickMenuTopLevelHistoryItems == count)
        {
            return;
        }

        _runtime.SetQuickMenuTopLevelHistoryItems(count);
    }

    private void SaveDiagnosticLogging()
    {
        if (_loading) return;
        _runtime.SetDiagnosticLogging(_diagnosticLoggingToggle.IsOn);
    }

    private void UpdateDataDirectoryText()
    {
        var configured = _runtime.ConfiguredDataDirectory;
        var active = _runtime.DataDirectory;
        var (target, pending, usesDefault) = DataDirectoryDisplayState(
            configured, active, _runtime.DefaultDataDirectory, _dataDirectoryDefaultResetPending);
        var status = _runtime.Translate(usesDefault ? "DataDirectoryDefault" : "DataDirectoryActiveCustom");
        _dataDirectoryText.Text = pending ? $"{status} · {_runtime.Translate("DataDirectoryPendingSummary")}" : status;
        var detail = pending ? $"{target}\n{string.Format(_runtime.Translate("DataDirectoryCurrent"), active)}" : active;
        AutomationProperties.SetHelpText(_dataDirectoryText, detail);
        ToolTipService.SetToolTip(_dataDirectoryText, detail);
        AutomationProperties.SetHelpText(_openDataDirectoryButton, $"{_runtime.Translate("DataDirectoryDescription")}\n{detail}");
        ToolTipService.SetToolTip(_openDataDirectoryButton, $"{_runtime.Translate("OpenFolder")}\n{detail}");
    }

    internal static (string Target, bool Pending, bool UsesDefault) DataDirectoryDisplayState(
        string? configured, string active, string defaultDirectory, bool defaultSelectedThisSession)
    {
        var isDefault = string.IsNullOrWhiteSpace(configured);
        var target = isDefault ? defaultDirectory : configured!;
        // A launch-time override is already active, not a pending change.
        // A confirmed selection of the default folder is pending until restart.
        var pending = (!isDefault || defaultSelectedThisSession) &&
            !string.Equals(target, active, StringComparison.OrdinalIgnoreCase);
        var usesDefault = isDefault && (pending || string.Equals(target, active, StringComparison.OrdinalIgnoreCase));
        return (target, pending, usesDefault);
    }

    private async Task ChangeDataDirectoryAsync()
    {
        var path = await SelectFolderAsync();
        if (string.IsNullOrWhiteSpace(path))
        {
            return;
        }

        await SaveDataDirectoryAsync(path);
    }

    private async Task ResetDataDirectoryAsync()
    {
        var confirmed = await ConfirmDialogAsync(
            _runtime.Translate("ConfirmResetDataDirectoryTitle"),
            _runtime.Translate("ConfirmResetDataDirectoryMessage"),
            _runtime.Translate("ResetToDefaults"),
            _runtime.Translate("Cancel"));
        if (confirmed)
        {
            await SaveDataDirectoryAsync(null);
        }
    }

    private async Task ConfirmAndExitApplicationAsync()
    {
        var confirmed = await ConfirmDialogAsync(
            _runtime.Translate("ConfirmExitTitle"),
            _runtime.Translate("ConfirmExitMessage"),
            _runtime.Translate("ExitApplication"),
            _runtime.Translate("Cancel"),
            critical: true);
        if (confirmed)
        {
            _runtime.ExitApplication();
        }
    }

    private async Task SaveDataDirectoryAsync(string? path)
    {
        try
        {
            _runtime.SetConfiguredDataDirectory(path);
            _dataDirectoryDefaultResetPending = string.IsNullOrWhiteSpace(_runtime.ConfiguredDataDirectory);
            UpdateDataDirectoryText();
            await ShowMessageDialogAsync(
                _runtime.Translate("DataDirectoryChangedTitle"),
                _runtime.Translate("DataDirectoryChangedMessage"),
                _runtime.Translate("Close"));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            await ShowMessageDialogAsync(
                _runtime.Translate("DataDirectory"),
                string.Format(_runtime.Translate("DataDirectoryChangeFailed"), ex.Message),
                _runtime.Translate("Close"));
        }
    }

    private async Task ConfirmAndClearHistoryAsync()
    {
        var confirmed = await ConfirmDialogAsync(
            _runtime.Translate("ConfirmClearHistoryTitle"),
            _runtime.Translate("ConfirmClearHistoryMessage"),
            _runtime.Translate("ClearHistory"),
            _runtime.Translate("Cancel"),
                critical: true);
        if (!confirmed)
        {
            return;
        }

        _historySelectionRestoreId = null;
        _selectedHistoryId = null;
        _historyListView.SelectedItem = null;
        _runtime.ClearHistory();
    }

    private async Task ConfirmAndClearLogsAsync()
    {
        var confirmed = await ConfirmDialogAsync(
            _runtime.Translate("ConfirmClearLogsTitle"),
            _runtime.Translate("ConfirmClearLogsMessage"),
            _runtime.Translate("ClearLogs"),
            _runtime.Translate("Cancel"),
                critical: true);
        if (!confirmed)
        {
            return;
        }

        _runtime.ClearDiagnosticLogs();
    }

    private async Task ConfirmAndDeleteSelectedSnippetAsync()
    {
        if (_selectedSnippet is null || _snippetDeleteInProgress)
        {
            return;
        }

        _snippetDeleteInProgress = true;
        var version = _runtime.ProtectedAccessVersion;
        try
        {
            var selected = _selectedSnippet;
            var confirmed = await ConfirmDialogAsync(
                _runtime.Translate("ConfirmDeleteSnippetTitle"),
                string.Format(_runtime.Translate("ConfirmDeleteSnippetMessage"), selected.DisplayName),
                _runtime.Translate("Delete"),
                _runtime.Translate("Cancel"),
                critical: true,
                protectedVersion: version);
            if (!confirmed || !_runtime.CanUseProtectedData(version))
            {
                return;
            }

            _runtime.RemoveSnippet(selected.Folder, selected.Name);
            if (_selectedSnippet is not null
                && string.Equals(_selectedSnippet.Folder, selected.Folder, StringComparison.Ordinal)
                && string.Equals(_selectedSnippet.Name, selected.Name, StringComparison.Ordinal))
            {
                _selectedSnippet = null;
            }

            UpdateSelectedSnippetText();
            RefreshItems();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.Cryptography.CryptographicException)
        {
            await ShowMessageDialogAsync(
                _runtime.Translate("Delete"),
                string.Format(_runtime.Translate("ImportExportFailed"), ex.Message),
                _runtime.Translate("Close"),
                version);
        }
        finally
        {
            _snippetDeleteInProgress = false;
        }
    }

    private async Task ConfirmAndDeleteHistoryItemAsync(string id)
    {
        if (_historyItemDeleteInProgress)
        {
            return;
        }

        _historyItemDeleteInProgress = true;
        var version = _runtime.ProtectedAccessVersion;
        try
        {
            var confirmed = await ConfirmDialogAsync(
                _runtime.Translate("ConfirmDeleteHistoryItemTitle"),
                _runtime.Translate("ConfirmDeleteHistoryItemMessage"),
                _runtime.Translate("Delete"),
                _runtime.Translate("Cancel"),
                critical: true,
                protectedVersion: version);
            if (!confirmed || !_runtime.CanUseProtectedData(version))
            {
                return;
            }

            if (string.Equals(_historySelectionRestoreId, id, StringComparison.Ordinal))
                _historySelectionRestoreId = null;
            if (string.Equals(_selectedHistoryId, id, StringComparison.Ordinal))
            {
                _selectedHistoryId = null;
                _historyListView.SelectedItem = null;
            }
            _runtime.RemoveHistoryItem(id);

            RefreshItems();
        }
        finally
        {
            _historyItemDeleteInProgress = false;
        }
    }

    private async Task ChangeMaxHistoryItemsAsync()
    {
        if (_loading || _maxHistoryItemsBox.SelectedItem is not ComboBoxItem selected || selected.Tag is not string tag)
        {
            return;
        }

        var count = int.TryParse(tag, out var parsed) ? Math.Clamp(parsed, 1, 1000) : _runtime.Settings.MaxHistoryItems;
        if (_runtime.Settings.MaxHistoryItems == count)
        {
            return;
        }

        var currentHistoryCount = _runtime.History.Items.Count;
        if (count < currentHistoryCount)
        {
            var confirmed = await ConfirmDialogAsync(
                _runtime.Translate("ConfirmReduceHistoryLimitTitle"),
                string.Format(_runtime.Translate("ConfirmReduceHistoryLimitMessage"), currentHistoryCount - count, count),
                _runtime.Translate("Apply"),
                _runtime.Translate("Cancel"));
            if (!confirmed)
            {
                _loading = true;
                try
                {
                    SetComboSelection(_maxHistoryItemsBox, _runtime.Settings.MaxHistoryItems.ToString());
                }
                finally
                {
                    _loading = false;
                }

                return;
            }
        }

        _runtime.SetMaxHistoryItems(count);
    }

    private void ChangeClipboardCaptureDelay()
    {
        if (_loading || _clipboardCaptureDelayBox.SelectedItem is not ComboBoxItem selected || selected.Tag is not string tag)
        {
            return;
        }

        var delay = int.TryParse(tag, out var parsed) ? parsed : _runtime.Settings.ClipboardCaptureDelayMilliseconds;
        if (_runtime.Settings.ClipboardCaptureDelayMilliseconds == delay)
        {
            return;
        }

        _runtime.SetClipboardCaptureDelay(delay);
    }

    private void ChangeQuickMenuImagePreviewSize()
    {
        if (_loading || _quickMenuImagePreviewSizeBox.SelectedItem is not ComboBoxItem selected || selected.Tag is not string size)
        {
            return;
        }

        _runtime.SetQuickMenuImagePreviewSize(size);
    }

    private void ChangeQuickMenuDisplayMode()
    {
        if (_loading || _quickMenuDisplayModeBox.SelectedItem is not ComboBoxItem selected || selected.Tag is not string mode)
        {
            return;
        }

        _runtime.SetQuickMenuDisplayMode(mode);
    }

    private void SaveQuickMenuDisplayOptions()
    {
        if (_loading) return;
        _runtime.SetQuickMenuShowCapturedAt(_quickMenuShowCapturedAtToggle.IsOn);
        _runtime.SetQuickMenuShowShortcutHints(_quickMenuShowShortcutHintsToggle.IsOn);
    }

    private void RefreshQuickMenuPasteOptionChecks()
    {
        foreach (var (optionId, entry) in _quickMenuPasteOptionToggles)
        {
            var label = _runtime.Translate(entry.LabelKey);
            entry.Toggle.IsOn = _runtime.IsQuickMenuPasteOptionEnabled(optionId);
            AutomationProperties.SetName(entry.Toggle, label);
            AutomationProperties.SetHelpText(entry.Toggle, label);
            ToolTipService.SetToolTip(entry.Toggle, label);
        }

        var enabledCount = _quickMenuPasteOptionToggles.Count(entry => entry.Value.Toggle.IsOn);
        _quickMenuPasteOptionsStatusText.Text = $"{enabledCount} / {_quickMenuPasteOptionToggles.Count} {_runtime.Translate("ToggleOn")}";
        foreach (var group in _quickMenuPasteOptionGroups)
        {
            var groupEnabledCount = group.Options.Count(option => _runtime.IsQuickMenuPasteOptionEnabled(option.Id));
            group.Expander.Header = $"{_runtime.Translate(group.TitleKey)} · {groupEnabledCount} / {group.Options.Count} {_runtime.Translate("ToggleOn")}";
        }

        var disabled = QuickMenuPasteOptionSettings.NormalizeDisabledOptionIds(
            _runtime.Settings.QuickMenuPasteOptions?.DisabledOptionIds);
        _resetQuickMenuPasteOptionsButton.IsEnabled = !disabled.ToHashSet(StringComparer.Ordinal)
            .SetEquals(QuickMenuPasteOptionIds.OptionalByDefault);
        FilterQuickMenuPasteOptions();
    }

    private void FilterQuickMenuPasteOptions()
    {
        var query = _quickMenuPasteOptionsSearchBox.Text?.Trim() ?? string.Empty;
        var searchActive = !string.IsNullOrWhiteSpace(query);
        if (searchActive && !_quickMenuPasteOptionSearchActive)
        {
            _quickMenuPasteOptionExpansionBeforeSearch.Clear();
            foreach (var group in _quickMenuPasteOptionGroups)
            {
                _quickMenuPasteOptionExpansionBeforeSearch[group.Expander] = group.Expander.IsExpanded;
            }
        }

        var visibleCount = 0;
        foreach (var group in _quickMenuPasteOptionGroups)
        {
            var groupVisibleCount = 0;
            var groupMatches = searchActive
                && _runtime.Translate(group.TitleKey).Contains(query, StringComparison.OrdinalIgnoreCase);
            foreach (var option in group.Options)
            {
                var entry = _quickMenuPasteOptionToggles[option.Id];
                var visible = !searchActive || groupMatches
                    || _runtime.Translate(entry.LabelKey).Contains(query, StringComparison.OrdinalIgnoreCase);
                entry.Row.Visibility = visible ? Visibility.Visible : Visibility.Collapsed;
                if (visible)
                {
                    groupVisibleCount++;
                    visibleCount++;
                }
            }

            group.Expander.Visibility = groupVisibleCount > 0 ? Visibility.Visible : Visibility.Collapsed;
            if (searchActive && groupVisibleCount > 0)
            {
                group.Expander.IsExpanded = true;
            }
            else if (!searchActive && _quickMenuPasteOptionSearchActive
                && _quickMenuPasteOptionExpansionBeforeSearch.TryGetValue(group.Expander, out var wasExpanded))
            {
                group.Expander.IsExpanded = wasExpanded;
            }
        }

        if (searchActive)
        {
            _quickMenuPasteOptionsStatusText.Text = $"{string.Format(_runtime.Translate("SearchResults"), query)}: {visibleCount} / {_quickMenuPasteOptionToggles.Count}";
        }
        else
        {
            var enabledCount = _quickMenuPasteOptionToggles.Count(entry => entry.Value.Toggle.IsOn);
            _quickMenuPasteOptionsStatusText.Text = $"{enabledCount} / {_quickMenuPasteOptionToggles.Count} {_runtime.Translate("ToggleOn")}";
        }

        _quickMenuPasteOptionSearchActive = searchActive;
        if (!searchActive)
        {
            _quickMenuPasteOptionExpansionBeforeSearch.Clear();
        }
    }

    private void SaveQuickMenuPasteOption(ToggleSwitch toggle, string optionId)
    {
        if (_loading)
        {
            return;
        }

        _runtime.SetQuickMenuPasteOptionEnabled(optionId, toggle.IsOn);
        RefreshQuickMenuPasteOptionChecks();
        RefreshItems();
    }

    private void ResetQuickMenuPasteOptionsToDefaults()
    {
        _runtime.ResetQuickMenuPasteOptionsToDefaults();
        var wasLoading = _loading;
        _loading = true;
        try
        {
            RefreshQuickMenuPasteOptionChecks();
        }
        finally
        {
            _loading = wasLoading;
        }

        RefreshItems();
    }

    private void RegisterSelectedHistory()
    {
        if (_selectedHistoryId is null || !CanActOnSelectedHistory(_selectedHistoryId)) return;
        var item = FindDisplayedHistoryItem(_selectedHistoryId);
        if (string.IsNullOrWhiteSpace(item?.Text)) return;
        _ = OpenSnippetEditorAsync(null, "History", CreateSnippetName(item.Text), item.Text);
    }

    private async Task ExportHistoryAsync()
    {
        var version = _runtime.ProtectedAccessVersion;
        var path = await SelectExportPathAsync($"clipton-history-{DateTime.Now:yyyyMMdd-HHmmss}{EncryptedExportFile.Extension}");
        if (path is null || version != _runtime.ProtectedAccessVersion)
        {
            return;
        }

        var encrypted = EncryptedExportFile.HasEncryptedExtension(path);
        if (!await ConfirmProtectedDataExportAsync(encrypted ? "ConfirmExportHistoryEncryptedMessage" : "ConfirmExportHistoryMessage", version))
        {
            return;
        }

        var password = encrypted ? await PromptForExportPasswordAsync(version) : null;
        if (version != _runtime.ProtectedAccessVersion || (encrypted && password is null))
        {
            return;
        }

        await RunImportExportActionAsync(
            version,
            "ExportHistory",
            () => string.Format(
                _runtime.Translate("ExportComplete"),
                encrypted ? _runtime.ExportHistoryEncrypted(path, password!) : _runtime.ExportHistory(path)));
    }

    private async Task ImportHistoryAsync()
    {
        var version = _runtime.ProtectedAccessVersion;
        var path = await SelectImportPathAsync();
        if (path is null || version != _runtime.ProtectedAccessVersion)
        {
            return;
        }

        var encrypted = EncryptedExportFile.HasEncryptedExtension(path);
        var password = encrypted ? await PromptForImportPasswordAsync(version) : null;
        if (version != _runtime.ProtectedAccessVersion || (encrypted && password is null))
        {
            return;
        }

        try
        {
            var count = await _runtime.ImportHistoryWithConfirmationAsync(path, password, preview =>
                ConfirmDialogAsync(
                    _runtime.Translate("ConfirmImportHistoryTitle"),
                    string.Format(
                        _runtime.Translate("ConfirmImportHistoryPreviewMessage"),
                        preview.SourceItems,
                        preview.UniqueItems,
                        preview.ReplacementItems,
                        preview.RemovedByCapacityItems,
                        preview.Capacity),
                    _runtime.Translate("ImportHistory"),
                    _runtime.Translate("Cancel"),
                    protectedVersion: version));
            if (count.HasValue)
            {
                await ShowMessageDialogAsync(
                    _runtime.Translate("ImportHistory"),
                    string.Format(_runtime.Translate("ImportComplete"), count.Value),
                    _runtime.Translate("Close"),
                    version);
            }
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException or System.Text.Json.JsonException or InvalidOperationException or ArgumentException or FormatException)
        {
            await ShowMessageDialogAsync(
                _runtime.Translate("ImportHistory"),
                string.Format(_runtime.Translate("ImportExportFailed"), ex.Message),
                _runtime.Translate("Close"),
                version);
        }
    }

    private async Task ExportSnippetsAsync()
    {
        var version = _runtime.ProtectedAccessVersion;
        var path = await SelectExportPathAsync($"clipton-snippets-{DateTime.Now:yyyyMMdd-HHmmss}{EncryptedExportFile.Extension}");
        if (path is null || version != _runtime.ProtectedAccessVersion)
        {
            return;
        }

        var encrypted = EncryptedExportFile.HasEncryptedExtension(path);
        if (!await ConfirmProtectedDataExportAsync(encrypted ? "ConfirmExportSnippetsEncryptedMessage" : "ConfirmExportSnippetsMessage", version))
        {
            return;
        }

        var password = encrypted ? await PromptForExportPasswordAsync(version) : null;
        if (version != _runtime.ProtectedAccessVersion || (encrypted && password is null))
        {
            return;
        }

        await RunImportExportActionAsync(
            version,
            "ExportSnippets",
            () => string.Format(
                _runtime.Translate("ExportComplete"),
                encrypted ? _runtime.ExportSnippetsEncrypted(path, password!) : _runtime.ExportSnippets(path)));
    }

    private async Task<bool> ConfirmProtectedDataExportAsync(string messageKey, long version)
    {
        if (_root.XamlRoot is null)
        {
            return false;
        }

        var title = _runtime.Translate("ConfirmExportProtectedDataTitle");
        var message = _runtime.Translate(messageKey);
        if (!_runtime.IsHistoryAccessLockEnabled)
        {
            return await ConfirmDialogAsync(
                title,
                message,
                _runtime.Translate("Export"),
                _runtime.Translate("Cancel"),
                protectedVersion: version);
        }

        var pinBox = new PasswordBox
        {
            MaxLength = HistoryAccessLockCredential.MaxPinLength,
            PlaceholderText = _runtime.Translate("HistoryAccessPinPlaceholder")
        };
        var errorText = Description();
        errorText.Foreground = ErrorBrush();
        errorText.TextWrapping = TextWrapping.Wrap;
        var content = new StackPanel
        {
            Spacing = 10,
            MaxWidth = 420,
            Children =
            {
                new TextBlock
                {
                    Text = message,
                    TextWrapping = TextWrapping.Wrap
                },
                new TextBlock
                {
                    Text = _runtime.Translate("ConfirmExportProtectedDataPinDescription"),
                    TextWrapping = TextWrapping.Wrap,
                    Foreground = DescriptionBrush()
                },
                pinBox,
                errorText
            }
        };

        var confirmed = false;
        var dialog = new ContentDialog
        {
            Title = title,
            Content = content,
            PrimaryButtonText = _runtime.Translate("Export"),
            CloseButtonText = _runtime.Translate("Cancel"),
            DefaultButton = ContentDialogButton.Close,
            XamlRoot = _root.XamlRoot,
            RequestedTheme = DialogTheme
        };
        dialog.PrimaryButtonClick += (_, args) =>
        {
            if (!_runtime.UnlockHistoryAccess(pinBox.Password.Trim()))
            {
                errorText.Text = _runtime.Translate("HistoryAccessPinInvalid");
                pinBox.Password = string.Empty;
                pinBox.Focus(FocusState.Programmatic);
                args.Cancel = true;
                return;
            }

            confirmed = true;
        };

        pinBox.Loaded += (_, _) => pinBox.Focus(FocusState.Programmatic);
        confirmed = await ShowContentDialogAsync(dialog, version) == ContentDialogResult.Primary && confirmed;
        UpdateHistoryAccessLockUi();
        if (confirmed)
        {
            RefreshItems();
        }

        return confirmed;
    }

    private async Task<string?> PromptForExportPasswordAsync(long version)
    {
        if (_root.XamlRoot is null)
        {
            return null;
        }

        var passwordBox = new PasswordBox
        {
            MaxLength = 128,
            PlaceholderText = _runtime.Translate("ExportPasswordPlaceholder")
        };
        var confirmBox = new PasswordBox
        {
            MaxLength = 128,
            PlaceholderText = _runtime.Translate("ExportPasswordConfirmPlaceholder")
        };
        var errorText = Description();
        errorText.Foreground = ErrorBrush();
        errorText.TextWrapping = TextWrapping.Wrap;
        var content = new StackPanel
        {
            Spacing = 10,
            MaxWidth = 420,
            Children =
            {
                new TextBlock
                {
                    Text = string.Format(_runtime.Translate("SetExportPasswordDescription"), EncryptedExportFile.MinPassphraseLength),
                    TextWrapping = TextWrapping.Wrap
                },
                passwordBox,
                confirmBox,
                errorText
            }
        };

        string? password = null;
        var dialog = new ContentDialog
        {
            Title = _runtime.Translate("SetExportPassword"),
            Content = content,
            PrimaryButtonText = _runtime.Translate("Export"),
            CloseButtonText = _runtime.Translate("Cancel"),
            DefaultButton = ContentDialogButton.Close,
            XamlRoot = _root.XamlRoot,
            RequestedTheme = DialogTheme
        };
        dialog.PrimaryButtonClick += (_, args) =>
        {
            var entered = passwordBox.Password;
            if (!EncryptedExportFile.IsValidPassphrase(entered))
            {
                errorText.Text = string.Format(_runtime.Translate("ExportPasswordTooShort"), EncryptedExportFile.MinPassphraseLength);
                passwordBox.Password = string.Empty;
                confirmBox.Password = string.Empty;
                passwordBox.Focus(FocusState.Programmatic);
                args.Cancel = true;
                return;
            }

            if (!string.Equals(entered, confirmBox.Password, StringComparison.Ordinal))
            {
                errorText.Text = _runtime.Translate("ExportPasswordMismatch");
                confirmBox.Password = string.Empty;
                confirmBox.Focus(FocusState.Programmatic);
                args.Cancel = true;
                return;
            }

            password = entered;
        };

        passwordBox.Loaded += (_, _) => passwordBox.Focus(FocusState.Programmatic);
        return await ShowContentDialogAsync(dialog, version) == ContentDialogResult.Primary ? password : null;
    }

    private async Task<string?> PromptForImportPasswordAsync(long version)
    {
        if (_root.XamlRoot is null)
        {
            return null;
        }

        var passwordBox = new PasswordBox
        {
            MaxLength = 128,
            PlaceholderText = _runtime.Translate("ExportPasswordPlaceholder")
        };
        var errorText = Description();
        errorText.Foreground = ErrorBrush();
        errorText.TextWrapping = TextWrapping.Wrap;
        var content = new StackPanel
        {
            Spacing = 10,
            MaxWidth = 420,
            Children =
            {
                new TextBlock
                {
                    Text = _runtime.Translate("EnterExportPasswordDescription"),
                    TextWrapping = TextWrapping.Wrap
                },
                passwordBox,
                errorText
            }
        };

        string? password = null;
        var dialog = new ContentDialog
        {
            Title = _runtime.Translate("EnterExportPassword"),
            Content = content,
            PrimaryButtonText = _runtime.Translate("Import"),
            CloseButtonText = _runtime.Translate("Cancel"),
            DefaultButton = ContentDialogButton.Close,
            XamlRoot = _root.XamlRoot,
            RequestedTheme = DialogTheme
        };
        dialog.PrimaryButtonClick += (_, args) =>
        {
            if (!EncryptedExportFile.IsValidPassphrase(passwordBox.Password))
            {
                errorText.Text = string.Format(_runtime.Translate("ExportPasswordTooShort"), EncryptedExportFile.MinPassphraseLength);
                passwordBox.Password = string.Empty;
                passwordBox.Focus(FocusState.Programmatic);
                args.Cancel = true;
                return;
            }

            password = passwordBox.Password;
        };

        passwordBox.Loaded += (_, _) => passwordBox.Focus(FocusState.Programmatic);
        return await ShowContentDialogAsync(dialog, version) == ContentDialogResult.Primary ? password : null;
    }

    private async Task ImportSnippetsAsync()
    {
        var version = _runtime.ProtectedAccessVersion;
        var path = await SelectImportPathAsync();
        if (path is null || version != _runtime.ProtectedAccessVersion)
        {
            return;
        }

        var encrypted = EncryptedExportFile.HasEncryptedExtension(path);
        var password = encrypted ? await PromptForImportPasswordAsync(version) : null;
        if (version != _runtime.ProtectedAccessVersion || (encrypted && password is null))
        {
            return;
        }

        try
        {
            var count = await _runtime.ImportSnippetsWithConfirmationAsync(path, password, preview =>
                ConfirmDialogAsync(
                    _runtime.Translate("ConfirmImportSnippetsTitle"),
                    string.Format(
                        _runtime.Translate("ConfirmImportSnippetsPreviewMessage"),
                        preview.SourceItems, preview.ValidItems, preview.ReplacementItems),
                    _runtime.Translate("ImportSnippets"),
                    _runtime.Translate("Cancel"),
                    protectedVersion: version));
            if (!count.HasValue) return;

            _selectedSnippet = null;
            UpdateSelectedSnippetText();
            RefreshItems();
            await ShowMessageDialogAsync(
                _runtime.Translate("ImportSnippets"),
                string.Format(_runtime.Translate("ImportComplete"), count.Value),
                _runtime.Translate("Close"),
                version);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Text.Json.JsonException
            or InvalidOperationException or ArgumentException or FormatException or System.Security.Cryptography.CryptographicException)
        {
            await ShowMessageDialogAsync(
                _runtime.Translate("ImportSnippets"),
                string.Format(_runtime.Translate("ImportExportFailed"), ex.Message),
                _runtime.Translate("Close"),
                version);
        }
    }

    private async Task<string?> SelectExportPathAsync(string fileName)
    {
        var picker = new FileSavePicker
        {
            SuggestedFileName = fileName,
            DefaultFileExtension = EncryptedExportFile.Extension,
            SuggestedStartLocation = PickerLocationId.DocumentsLibrary
        };
        picker.FileTypeChoices.Add(_runtime.Translate("EncryptedExportFiles"), [EncryptedExportFile.Extension]);
        picker.FileTypeChoices.Add(_runtime.Translate("JsonFiles"), [".json"]);
        InitializeWithWindow.Initialize(picker, _hwnd);
        var file = await picker.PickSaveFileAsync();
        return file?.Path;
    }

    private async Task<string?> SelectImportPathAsync()
    {
        var picker = new FileOpenPicker
        {
            SuggestedStartLocation = PickerLocationId.DocumentsLibrary
        };
        picker.FileTypeFilter.Add(EncryptedExportFile.Extension);
        picker.FileTypeFilter.Add(".json");
        InitializeWithWindow.Initialize(picker, _hwnd);
        var file = await picker.PickSingleFileAsync();
        return file?.Path;
    }

    private async Task<string?> SelectFolderAsync()
    {
        var picker = new FolderPicker
        {
            SuggestedStartLocation = PickerLocationId.DocumentsLibrary
        };
        picker.FileTypeFilter.Add("*");
        InitializeWithWindow.Initialize(picker, _hwnd);
        var folder = await picker.PickSingleFolderAsync();
        return folder?.Path;
    }

    private async Task RunImportExportActionAsync(long version, string titleKey, Func<string> action)
    {
        if (version != _runtime.ProtectedAccessVersion)
        {
            return;
        }

        try
        {
            await ShowMessageDialogAsync(
                _runtime.Translate(titleKey),
                action(),
                _runtime.Translate("Close"),
                version);
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException or System.Text.Json.JsonException or InvalidOperationException or ArgumentException or FormatException)
        {
            await ShowMessageDialogAsync(
                _runtime.Translate(titleKey),
                string.Format(_runtime.Translate("ImportExportFailed"), ex.Message),
                _runtime.Translate("Close"),
                version);
        }
    }

    private async Task<ContentDialogResult> ShowContentDialogAsync(ContentDialog dialog, long? protectedVersion = null)
    {
        await _dialogGate.WaitAsync();
        try
        {
            if (protectedVersion is not null)
            {
                if (protectedVersion != _runtime.ProtectedAccessVersion)
                {
                    return ContentDialogResult.None;
                }

                _protectedDialog = dialog;
            }

            var result = await dialog.ShowAsync();
            return protectedVersion is null || protectedVersion == _runtime.ProtectedAccessVersion
                ? result
                : ContentDialogResult.None;
        }
        finally
        {
            _protectedDialog = null;
            _dialogGate.Release();
        }
    }

    private async Task ShowMessageDialogAsync(string title, string message, string closeText, long? protectedVersion = null)
    {
        if (_root.XamlRoot is null)
        {
            return;
        }

        var dialog = new ContentDialog
        {
            Title = title,
            Content = new TextBlock
            {
                Text = message,
                TextWrapping = TextWrapping.Wrap
            },
            CloseButtonText = closeText,
            DefaultButton = ContentDialogButton.Close,
            XamlRoot = _root.XamlRoot,
            RequestedTheme = DialogTheme
        };
        await ShowContentDialogAsync(dialog, protectedVersion);
    }

    private async Task<bool> PromptForHistoryAccessUnlockAsync()
    {
        return await PromptForHistoryAccessPinAsync(_runtime.Translate("UnlockHistoryAccess"));
    }

    private async Task<bool> PromptForHistoryAccessPinAsync(string title)
    {
        if (_root.XamlRoot is null)
        {
            return false;
        }

        var pinBox = new PasswordBox
        {
            MaxLength = HistoryAccessLockCredential.MaxPinLength,
            PlaceholderText = _runtime.Translate("HistoryAccessPinPlaceholder")
        };
        var errorText = Description();
        errorText.Foreground = ErrorBrush();
        errorText.TextWrapping = TextWrapping.Wrap;
        var content = new StackPanel
        {
            Spacing = 10,
            MaxWidth = 360,
            Children =
            {
                new TextBlock
                {
                    Text = _runtime.Translate("HistoryAccessUnlockDescription"),
                    TextWrapping = TextWrapping.Wrap
                },
                pinBox,
                errorText
            }
        };

        var unlocked = false;
        var dialog = new ContentDialog
        {
            Title = title,
            Content = content,
            PrimaryButtonText = _runtime.Translate("Unlock"),
            CloseButtonText = _runtime.Translate("Cancel"),
            DefaultButton = ContentDialogButton.Primary,
            XamlRoot = _root.XamlRoot,
            RequestedTheme = DialogTheme
        };
        dialog.PrimaryButtonClick += (_, args) =>
        {
            if (!_runtime.UnlockHistoryAccess(pinBox.Password.Trim()))
            {
                errorText.Text = _runtime.Translate("HistoryAccessPinInvalid");
                pinBox.Password = string.Empty;
                pinBox.Focus(FocusState.Programmatic);
                args.Cancel = true;
                return;
            }

            unlocked = true;
        };

        pinBox.Loaded += (_, _) => pinBox.Focus(FocusState.Programmatic);
        await ShowContentDialogAsync(dialog);
        UpdateHistoryAccessLockUi();
        if (unlocked)
        {
            RefreshItems();
        }

        return unlocked;
    }

    private async Task<string?> PromptForNewHistoryAccessPinAsync()
    {
        if (_root.XamlRoot is null)
        {
            return null;
        }

        var pinBox = new PasswordBox
        {
            MaxLength = HistoryAccessLockCredential.MaxPinLength,
            PlaceholderText = _runtime.Translate("HistoryAccessPinPlaceholder")
        };
        var confirmBox = new PasswordBox
        {
            MaxLength = HistoryAccessLockCredential.MaxPinLength,
            PlaceholderText = _runtime.Translate("HistoryAccessPinConfirmPlaceholder")
        };
        var errorText = Description();
        errorText.Foreground = ErrorBrush();
        errorText.TextWrapping = TextWrapping.Wrap;
        var content = new StackPanel
        {
            Spacing = 10,
            MaxWidth = 380,
            Children =
            {
                new TextBlock
                {
                    Text = _runtime.Translate("SetHistoryAccessPinDescription"),
                    TextWrapping = TextWrapping.Wrap
                },
                pinBox,
                confirmBox,
                errorText
            }
        };

        string? captured = null;
        var dialog = new ContentDialog
        {
            Title = _runtime.Translate("SetPin"),
            Content = content,
            PrimaryButtonText = _runtime.Translate("Save"),
            CloseButtonText = _runtime.Translate("Cancel"),
            DefaultButton = ContentDialogButton.Primary,
            XamlRoot = _root.XamlRoot,
            RequestedTheme = DialogTheme
        };
        dialog.PrimaryButtonClick += (_, args) =>
        {
            var pin = pinBox.Password.Trim();
            var confirm = confirmBox.Password.Trim();
            if (!HistoryAccessLockCredential.IsValidPin(pin))
            {
                errorText.Text = _runtime.Translate("HistoryAccessPinFormatInvalid");
                pinBox.Password = string.Empty;
                confirmBox.Password = string.Empty;
                pinBox.Focus(FocusState.Programmatic);
                args.Cancel = true;
                return;
            }

            if (!string.Equals(pin, confirm, StringComparison.Ordinal))
            {
                errorText.Text = _runtime.Translate("HistoryAccessPinMismatch");
                confirmBox.Password = string.Empty;
                confirmBox.Focus(FocusState.Programmatic);
                args.Cancel = true;
                return;
            }

            captured = pin;
        };

        pinBox.Loaded += (_, _) => pinBox.Focus(FocusState.Programmatic);
        await ShowContentDialogAsync(dialog);
        return captured;
    }

    private async Task ShowOnboardingDialogAsync()
    {
        if (_root.XamlRoot is null || _runtime.Settings.InitialLaunchCompleted)
        {
            return;
        }

        var content = new StackPanel { Spacing = 14, MaxWidth = 560 };
        content.Children.Add(new TextBlock
        {
            Text = _runtime.Translate("OnboardingDescription"),
            TextWrapping = TextWrapping.Wrap
        });

        var points = new StackPanel { Spacing = 8 };
        foreach (var key in new[] { "OnboardingPointLocal", "OnboardingPointPrivacy", "OnboardingPointControl" })
        {
            points.Children.Add(new TextBlock
            {
                Text = $"• {_runtime.Translate(key)}",
                TextWrapping = TextWrapping.Wrap
            });
        }

        content.Children.Add(points);
        content.Children.Add(new TextBlock
        {
            Text = _runtime.Translate("OnboardingAgreementNotice"),
            TextWrapping = TextWrapping.Wrap,
            Foreground = DescriptionBrush()
        });

        var links = new DialogActionRow { HorizontalAlignment = HorizontalAlignment.Left };
        var termsButton = DialogActionRow.CreateAction(_runtime.Translate("TermsOfUse"));
        var privacyButton = DialogActionRow.CreateAction(_runtime.Translate("PrivacyPolicy"));
        termsButton.Click += (_, _) => OpenExternalUrl(TermsUrl);
        privacyButton.Click += (_, _) => OpenExternalUrl(PrivacyUrl);
        links.Children.Add(termsButton);
        links.Children.Add(privacyButton);
        content.Children.Add(links);

        var dialog = new ContentDialog
        {
            Title = _runtime.Translate("OnboardingTitle"),
            Content = content,
            PrimaryButtonText = _runtime.Translate("StartUsing"),
            CloseButtonText = _runtime.Translate("Exit"),
            DefaultButton = ContentDialogButton.Primary,
            XamlRoot = _root.XamlRoot,
            RequestedTheme = DialogTheme
        };

        var result = await ShowContentDialogAsync(dialog);
        if (result == ContentDialogResult.Primary)
        {
            _runtime.CompleteOnboarding();
            return;
        }

        _runtime.ExitApplication();
    }

    private async Task<bool> ConfirmDialogAsync(string title, string message, string primaryText, string closeText, bool critical = false, long? protectedVersion = null)
    {
        if (_root.XamlRoot is null)
        {
            return false;
        }

        var dialog = new ContentDialog
        {
            Title = title,
            Content = new TextBlock
            {
                Text = message,
                TextWrapping = TextWrapping.Wrap
            },
            PrimaryButtonText = primaryText,
            CloseButtonText = closeText,
            DefaultButton = ContentDialogButton.Close,
            XamlRoot = _root.XamlRoot,
            RequestedTheme = DialogTheme
        };
        if (critical && !_runtime.IsHighContrast)
        {
            dialog.PrimaryButtonStyle = BuildCriticalDialogButtonStyle();
        }

        return await ShowContentDialogAsync(dialog, protectedVersion) == ContentDialogResult.Primary;
    }

    private Style BuildCriticalDialogButtonStyle()
    {
        var colors = CriticalColors();
        var style = new Style(typeof(Button))
        {
            BasedOn = Application.Current.Resources["DefaultButtonStyle"] as Style
        };
        style.Setters.Add(new Setter(Control.BackgroundProperty, new SolidColorBrush(colors.Hover)));
        style.Setters.Add(new Setter(Control.BorderBrushProperty, new SolidColorBrush(colors.Border)));
        style.Setters.Add(new Setter(Control.ForegroundProperty, new SolidColorBrush(colors.Text)));
        return style;
    }

    private async Task ShowHistoryImagePreviewAsync(HistoryItemViewModel item)
    {
        var version = _runtime.ProtectedAccessVersion;
        var imageBytes = _runtime.GetHistoryImagePreviewBytes(item.Id);
        if (_root.XamlRoot is null
            || imageBytes is not { Length: > 0 })
        {
            return;
        }

        var image = new Image
        {
            Source = await CreateBitmapImageAsync(imageBytes),
            Stretch = Stretch.Uniform,
            MaxWidth = 760,
            MaxHeight = 560,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center
        };

        if (!_runtime.CanUseProtectedData(version))
        {
            return;
        }

        var frame = new Border
        {
            MinWidth = 360,
            MinHeight = 240,
            MaxWidth = 800,
            MaxHeight = 600,
            Padding = new Thickness(8),
            CornerRadius = new CornerRadius(6),
            BorderThickness = new Thickness(1),
            BorderBrush = CardBorderBrush(),
            Background = CardBackground(),
            Child = image
        };

        var dialog = new ContentDialog
        {
            Title = _runtime.Translate("ImagePreview"),
            Content = frame,
            CloseButtonText = _runtime.Translate("Close"),
            DefaultButton = ContentDialogButton.Close,
            XamlRoot = _root.XamlRoot,
            RequestedTheme = DialogTheme
        };

        await ShowContentDialogAsync(dialog, version);
    }

    private void SelectSnippet(SnippetItemViewModel selected)
    {
        SetSelectedSnippet(selected);
        SelectSnippetTreeNode(selected);
    }

    private void SetSelectedSnippet(SnippetItemViewModel selected)
    {
        _selectedSnippet = selected;
        _selectedSnippetFolder = selected.Folder;
        UpdateSelectedSnippetText();
    }

    private void SetSelectedSnippetFolder(string folder)
    {
        _selectedSnippet = null;
        _selectedSnippetFolder = NormalizeSnippetFolder(folder);
        UpdateSelectedSnippetText();
    }

    private void RefreshSnippetCopyStatus()
    {
        _snippetCopyStatus.Text = _snippetCopyStatusKey is { } key ? _runtime.Translate(key) : string.Empty;
        _snippetCopyStatus.Visibility = _snippetCopyStatusKey is null ? Visibility.Collapsed : Visibility.Visible;
        if (FrameworkElementAutomationPeer.FromElement(_snippetCopyStatus) is { } peer)
        {
            peer.RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);
        }
    }

    private void UpdateSelectedSnippetText()
    {
        _snippetCopyStatusKey = null;
        RefreshSnippetCopyStatus();
        var locked = _runtime.RequiresHistoryAccessUnlock;
        var selected = locked ? null : _selectedSnippet;
        var canEdit = selected is not null;
        _saveSnippetButton.IsEnabled = canEdit;
        _copySnippetButton.IsEnabled = canEdit;
        _deleteSnippetButton.IsEnabled = canEdit;

        if (selected is null)
        {
            _snippetPreviewBox.Text = string.Empty;
            _snippetPreviewBox.Visibility = Visibility.Collapsed;
            var hasFolder = !locked && !string.IsNullOrWhiteSpace(_selectedSnippetFolder);
            _snippetSelectionTitleText.Text = hasFolder
                ? string.Format(_runtime.Translate("SnippetSelectedFolderMeta"), _selectedSnippetFolder)
                : _runtime.Translate(locked ? "SnippetEditor" : "SnippetSelectionEmptyTitle");
            _snippetSelectionMetaText.Text = string.Empty;
            _snippetSelectionMetaText.Visibility = Visibility.Collapsed;
            return;
        }

        var snippet = _runtime.Snippets.Find(selected.Folder, selected.Name);
        var folder = string.IsNullOrWhiteSpace(selected.Folder)
            ? _runtime.Translate("SnippetRootFolder")
            : selected.Folder;

        _snippetSelectionTitleText.Text = selected.Name;
        _snippetSelectionMetaText.Text = $"{_runtime.Translate("SnippetFolder")}: {folder}";
        _snippetSelectionMetaText.Visibility = Visibility.Visible;
        _snippetPreviewBox.Text = snippet?.Text ?? string.Empty;
        _snippetPreviewBox.Visibility = Visibility.Visible;
    }

    private void RefreshSnippetTree()
    {
        _updatingSnippetTreeSelection = true;
        foreach (var (node, folder) in _snippetFolderNodes)
        {
            if (node.IsExpanded)
            {
                _collapsedSnippetFolders.Remove(folder);
            }
            else
            {
                _collapsedSnippetFolders.Add(folder);
            }
        }

        _snippetNodes.Clear();
        _snippetFolderNodes.Clear();
        _snippetTree.RootNodes.Clear();
        var locked = _runtime.RequiresHistoryAccessUnlock;
        _snippetSearchBox.IsEnabled = !locked;
        _newSnippetButton.IsEnabled = !locked;
        _exportSnippetsButton.IsEnabled = !locked;
        _importSnippetsButton.IsEnabled = !locked;
        if (locked)
        {
            _collapsedSnippetFolders.Clear();
            _selectedSnippet = null;
            _selectedSnippetFolder = string.Empty;
            _snippetTree.RootNodes.Add(CreateSnippetTreeMessage("UnlockHistoryAccess"));
            _updatingSnippetTreeSelection = false;
            UpdateSelectedSnippetText();
            return;
        }

        var hasSearch = !string.IsNullOrWhiteSpace(_snippetSearchQuery);
        var snippets = _runtime.Snippets.Snippets
            .Where(snippet => !hasSearch || MatchesSnippetSearch(snippet, _snippetSearchQuery))
            .OrderBy(snippet => snippet.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();
        var folderNodesByPath = new Dictionary<string, TreeViewNode>(StringComparer.OrdinalIgnoreCase);
        if (!hasSearch)
        {
            var folders = CollectSnippetFolders(snippets).ToArray();
            _collapsedSnippetFolders.IntersectWith(folders);
            foreach (var folder in folders)
            {
                EnsureSnippetFolderNode(folder, folderNodesByPath);
            }
        }

        var duplicateNames = hasSearch
            ? snippets.GroupBy(snippet => snippet.Name, StringComparer.OrdinalIgnoreCase)
                .Where(group => group.Count() > 1)
                .Select(group => group.Key)
                .ToHashSet(StringComparer.OrdinalIgnoreCase)
            : null;
        foreach (var snippet in snippets)
        {
            var item = SnippetItemViewModel.FromSnippet(snippet);
            var folder = NormalizeSnippetFolder(snippet.Folder);
            var showFolder = duplicateNames?.Contains(item.Name) == true;
            var snippetNode = new TreeViewNode
            {
                Content = new SnippetTreeRowContent(() => SnippetTreeRow("\uE8A5", item.Name, folder, item, showFolder), item)
            };
            _snippetNodes[snippetNode] = item;

            if (!hasSearch && !string.IsNullOrEmpty(folder))
            {
                EnsureSnippetFolderNode(folder, folderNodesByPath).Children.Add(snippetNode);
            }
            else
            {
                _snippetTree.RootNodes.Add(snippetNode);
            }
        }

        if (_snippetTree.RootNodes.Count == 0)
        {
            _snippetTree.RootNodes.Add(CreateSnippetTreeMessage(hasSearch ? "SnippetSearchNoResults" : "SnippetEditorEmpty"));
        }

        _updatingSnippetTreeSelection = false;
        if (_selectedSnippet is not null)
        {
            SelectSnippetTreeNode(_selectedSnippet);
        }
        else if (!string.IsNullOrWhiteSpace(_selectedSnippetFolder))
        {
            SelectSnippetFolderTreeNode(_selectedSnippetFolder);
        }

        UpdateSelectedSnippetText();
    }

    private static bool MatchesSnippetSearch(Snippet snippet, string query)
    {
        var terms = query
            .Split([' ', '\t', '\r', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        return terms.Length == 0 || terms.All(term =>
            ContainsSearchTerm(snippet.Name, term)
            || ContainsSearchTerm(snippet.Folder, term)
            || ContainsSearchTerm(snippet.DisplayName, term)
            || ContainsSearchTerm(snippet.Text, term));
    }

    private static bool ContainsSearchTerm(string? value, string term)
    {
        return !string.IsNullOrWhiteSpace(value)
            && value.Contains(term, StringComparison.OrdinalIgnoreCase);
    }

    private static IEnumerable<string> CollectSnippetFolders(IEnumerable<Snippet> snippets)
    {
        return snippets
            .Select(snippet => snippet.Folder)
            .SelectMany(GetFolderAndParents)
            .Where(folder => !string.IsNullOrWhiteSpace(folder))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(folder => folder, StringComparer.OrdinalIgnoreCase);
    }

    private TreeViewNode EnsureSnippetFolderNode(string folder, Dictionary<string, TreeViewNode> nodesByPath)
    {
        var normalized = NormalizeSnippetFolder(folder);
        if (nodesByPath.TryGetValue(normalized, out var existing))
        {
            return existing;
        }

        var parts = normalized.Split('/', StringSplitOptions.RemoveEmptyEntries);
        var title = parts.Length == 0 ? normalized : parts[^1];
        var node = new TreeViewNode
        {
            Content = new SnippetTreeRowContent(() => SnippetTreeRow("\uE8B7", title, normalized)),
            IsExpanded = !_collapsedSnippetFolders.Contains(normalized)
        };
        _snippetFolderNodes[node] = normalized;
        nodesByPath[normalized] = node;

        var parent = GetParentFolder(normalized);
        if (string.IsNullOrEmpty(parent))
        {
            _snippetTree.RootNodes.Add(node);
        }
        else
        {
            EnsureSnippetFolderNode(parent, nodesByPath).Children.Add(node);
        }

        return node;
    }

    private sealed record SnippetTreeRowContent(Func<UIElement> CreateVisual, SnippetItemViewModel? Snippet = null);

    private sealed class SnippetTreeRowConverter : Microsoft.UI.Xaml.Data.IValueConverter
    {
        public object? Convert(object value, Type targetType, object parameter, string language)
        {
            // Collapsing a folder can recycle its row containers. Give each
            // presenter its own visual instead of sharing a node-owned element.
            return value is SnippetTreeRowContent row ? row.CreateVisual() : null;
        }

        public object ConvertBack(object value, Type targetType, object parameter, string language)
            => throw new NotSupportedException();
    }

    private TreeViewNode CreateSnippetTreeMessage(string messageKey)
    {
        return new TreeViewNode
        {
            Content = new SnippetTreeRowContent(() => new TextBlock
            {
                Text = _runtime.Translate(messageKey),
                Foreground = DescriptionBrush(),
                Margin = new Thickness(8, 6, 8, 6)
            })
        };
    }

    private UIElement SnippetTreeRow(string glyph, string title, string path, SnippetItemViewModel? item = null, bool showFolder = false)
    {
        var pathLabel = showFolder
            ? string.IsNullOrEmpty(path) ? _runtime.Translate("SnippetRootFolder") : path
            : null;
        var accessibleName = pathLabel is null ? item?.DisplayName ?? path : $"{pathLabel} / {title}";
        var row = new Grid
        {
            ColumnSpacing = 7,
            Padding = new Thickness(2, 3, 6, 3),
            VerticalAlignment = VerticalAlignment.Stretch
        };
        AutomationProperties.SetName(row, accessibleName);
        AutomationProperties.SetAutomationId(row, SnippetTreeAutomationId(item is null ? "Folder" : "Item", title, path));
        ToolTipService.SetToolTip(row, accessibleName);
        row.Loaded += (_, _) => ApplySnippetTreeItemAutomation(row, accessibleName);
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(20) });
        row.ColumnDefinitions.Add(new ColumnDefinition());
        row.Children.Add(new FontIcon
        {
            Glyph = glyph,
            FontFamily = new FontFamily("Segoe Fluent Icons"),
            FontSize = item is null ? 15 : 16,
            Foreground = item is null
                ? DescriptionBrush()
                : HighContrastForegroundOr(IsDark ? "#DADADA" : "#4A4A4A"),
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center
        });

        var nameText = new TextBlock
        {
            Text = title,
            TextTrimming = TextTrimming.CharacterEllipsis,
            VerticalAlignment = VerticalAlignment.Center
        };
        Grid.SetColumn(nameText, 1);
        row.Children.Add(nameText);
        if (pathLabel is not null)
        {
            var pathText = new TextBlock
            {
                Text = pathLabel,
                FontSize = 12,
                MaxWidth = 112,
                Foreground = DescriptionBrush(),
                TextTrimming = TextTrimming.CharacterEllipsis,
                VerticalAlignment = VerticalAlignment.Center
            };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            Grid.SetColumn(pathText, 2);
            row.Children.Add(pathText);
        }

        if (item is not null)
        {
            row.Tapped += (_, _) => SelectSnippet(item);
            row.DoubleTapped += (_, _) => _runtime.PasteSnippet(item.Folder, item.Name);
        }

        return row;
    }

    private static void ApplySnippetTreeItemAutomation(DependencyObject element, string accessibleName)
    {
        DependencyObject? current = element;
        while (current is not null && current is not TreeViewItem)
        {
            current = VisualTreeHelper.GetParent(current);
        }

        if (current is not TreeViewItem container)
        {
            return;
        }

        AutomationProperties.SetName(container, accessibleName);
        AutomationProperties.SetAutomationId(
            container,
            AutomationProperties.GetAutomationId(element));
    }

    private static string SnippetTreeAutomationId(string kind, string title, string subtitle)
    {
        var value = Regex.Replace($"{subtitle}_{title}", @"[^\p{L}\p{Nd}_]+", "_").Trim('_');
        if (value.Length > 64)
        {
            value = value[..64];
        }

        return $"Snippet{kind}_{value}";
    }

    private void SelectSnippetTreeNode(SnippetItemViewModel selected)
    {
        var node = _snippetNodes.FirstOrDefault(pair =>
            string.Equals(pair.Value.Folder, selected.Folder, StringComparison.Ordinal)
            && string.Equals(pair.Value.Name, selected.Name, StringComparison.Ordinal)).Key;
        if (node is null)
        {
            return;
        }

        _updatingSnippetTreeSelection = true;
        _snippetTree.SelectedNode = node;
        _updatingSnippetTreeSelection = false;
    }

    private void SelectSnippetFolderTreeNode(string folder)
    {
        var normalized = NormalizeSnippetFolder(folder);
        var node = _snippetFolderNodes.FirstOrDefault(pair => string.Equals(pair.Value, normalized, StringComparison.OrdinalIgnoreCase)).Key;
        if (node is null)
        {
            return;
        }

        _updatingSnippetTreeSelection = true;
        _snippetTree.SelectedNode = node;
        _updatingSnippetTreeSelection = false;
    }

    private async Task OpenSnippetEditorAsync(
        SnippetItemViewModel? existing, string folder, string name, string text, SnippetEditorDraft? baseline = null)
    {
        var version = _runtime.ProtectedAccessVersion;
        if (!_runtime.CanUseProtectedData(version))
        {
            return;
        }

        var initial = baseline ?? new SnippetEditorDraft(folder, name, text);
        var folderBox = SnippetEditorTextBox(folder, "Work/Templates");
        var nameBox = SnippetEditorTextBox(name);
        var textBox = SnippetEditorTextBox(text);
        var folderHint = _runtime.Translate("SnippetFolderHint");
        var nameHint = _runtime.Translate("SnippetNameWithFolderHint");
        ToolTipService.SetToolTip(folderBox, folderHint);
        ToolTipService.SetToolTip(nameBox, nameHint);
        AutomationProperties.SetHelpText(folderBox, folderHint);
        AutomationProperties.SetHelpText(nameBox, nameHint);
        SetAutomationId(folderBox, "SnippetEditorFolderTextBox");
        SetAutomationId(nameBox, "SnippetEditorNameTextBox");
        SetAutomationId(textBox, "SnippetEditorBodyTextBox");
        textBox.AcceptsReturn = true;
        textBox.TextWrapping = TextWrapping.Wrap;
        textBox.MinHeight = 180;
        textBox.MaxHeight = 260;
        ScrollViewer.SetVerticalScrollBarVisibility(textBox, ScrollBarVisibility.Auto);

        var validationText = DescriptionText("SnippetValidationRequired", fontSize: 12, wrapping: TextWrapping.Wrap);
        var content = new StackPanel
        {
            Spacing = 12,
            Children =
            {
                DescriptionText("SnippetDestinationHint", fontSize: 12, wrapping: TextWrapping.Wrap),
                SnippetEditorField("SnippetFolder", folderBox),
                SnippetEditorField("SnippetName", nameBox),
                SnippetEditorField("SnippetText", textBox),
                validationText,
                SnippetVariableSamplePanel(textBox)
            }
        };

        var editorScroll = new ScrollViewer
        {
            Content = content,
            HorizontalScrollMode = ScrollMode.Disabled,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto
        };
        var dialog = new ContentDialog
        {
            Title = _runtime.Translate(existing is null ? "NewSnippet" : "SnippetEditor"),
            Content = editorScroll,
            PrimaryButtonText = _runtime.Translate("Save"),
            CloseButtonText = _runtime.Translate("Cancel"),
            DefaultButton = ContentDialogButton.Primary,
            XamlRoot = _root.XamlRoot ?? throw new InvalidOperationException("The snippet editor cannot open before its window has a XamlRoot."),
            RequestedTheme = DialogTheme
        };
        SetAutomationId(dialog, "SnippetEditorDialog");
        dialog.Resources["ContentDialogMaxWidth"] = 568d;

        void UpdateSaveState()
        {
            var canSave = CanSaveSnippet(nameBox.Text, textBox.Text);
            dialog.IsPrimaryButtonEnabled = canSave;
            validationText.Visibility = canSave ? Visibility.Collapsed : Visibility.Visible;
        }

        UpdateSaveState();
        nameBox.TextChanged += (_, _) => UpdateSaveState();
        textBox.TextChanged += (_, _) => UpdateSaveState();
        dialog.Opened += (_, _) =>
        {
            nameBox.Focus(FocusState.Programmatic);
            nameBox.SelectAll();
        };

        // WinUI allows only one content dialog per XamlRoot. Keep the live editor
        // and its fields attached, and present the confirmation in the same dialog.
        var title = dialog.Title;
        var keepEditing = DialogActionRow.CreateAction(_runtime.Translate("KeepEditingSnippet"));
        var discard = DialogActionRow.CreateAction(_runtime.Translate("DiscardSnippetChanges"));
        SetAutomationId(keepEditing, "KeepEditingSnippetButton");
        SetAutomationId(discard, "DiscardSnippetChangesButton");
        if (Application.Current.Resources["AccentButtonStyle"] is Style accentButtonStyle)
        {
            keepEditing.Style = accentButtonStyle;
        }
        if (!_runtime.IsHighContrast)
        {
            discard.Style = BuildCriticalDialogButtonStyle();
        }

        var confirmation = new StackPanel
        {
            Spacing = 16,
            Visibility = Visibility.Collapsed,
            Children =
            {
                DescriptionText("DiscardSnippetChangesMessage", wrapping: TextWrapping.Wrap),
                new DialogActionRow
                {
                    Children = { discard, keepEditing }
                }
            }
        };
        dialog.Content = new Grid { Children = { editorScroll, confirmation } };
        var confirming = false;
        var explicitlyDiscarded = false;
        Control? priorFocus = null;

        void ResumeEditing()
        {
            confirming = false;
            confirmation.Visibility = Visibility.Collapsed;
            editorScroll.Visibility = Visibility.Visible;
            dialog.Title = title;
            dialog.PrimaryButtonText = _runtime.Translate("Save");
            dialog.CloseButtonText = _runtime.Translate("Cancel");
            dialog.DefaultButton = ContentDialogButton.Primary;
            UpdateSaveState();
            dialog.DispatcherQueue.TryEnqueue(() =>
            {
                if (!confirming && _runtime.CanUseProtectedData(version))
                {
                    (priorFocus ?? nameBox).Focus(FocusState.Programmatic);
                }
            });
        }

        keepEditing.Click += (_, _) => ResumeEditing();
        discard.Click += (_, _) =>
        {
            explicitlyDiscarded = true;
            dialog.Hide();
        };
        dialog.Closing += (_, args) =>
        {
            if (explicitlyDiscarded || !_runtime.CanUseProtectedData(version)
                || (!confirming && args.Result == ContentDialogResult.Primary))
            {
                return;
            }

            if (confirming)
            {
                args.Cancel = true;
                ResumeEditing();
                return;
            }

            if (!initial.HasChanges(folderBox.Text, nameBox.Text, textBox.Text))
            {
                return;
            }

            args.Cancel = true;
            var focused = FocusManager.GetFocusedElement(dialog.XamlRoot);
            priorFocus = focused is TextBox input && (input == folderBox || input == nameBox || input == textBox) ? input : null;
            confirming = true;
            editorScroll.Visibility = Visibility.Collapsed;
            confirmation.Visibility = Visibility.Visible;
            dialog.Title = _runtime.Translate("DiscardSnippetChangesTitle");
            dialog.DefaultButton = ContentDialogButton.None;
            dialog.PrimaryButtonText = string.Empty;
            dialog.CloseButtonText = string.Empty;
            dialog.DispatcherQueue.TryEnqueue(() =>
            {
                if (confirming && _runtime.CanUseProtectedData(version))
                {
                    keepEditing.Focus(FocusState.Programmatic);
                }
            });
        };

        var result = await ShowContentDialogAsync(dialog, version);
        if (explicitlyDiscarded || result != ContentDialogResult.Primary || !_runtime.CanUseProtectedData(version))
        {
            return;
        }

        var parsed = ParseSnippetNameAndFolder(folderBox.Text, nameBox.Text);
        var newName = parsed.Name;
        var newText = textBox.Text;
        if (!CanSaveSnippet(newName, newText))
        {
            return;
        }

        var newFolder = parsed.Folder;
        var original = existing is null ? null : _runtime.Snippets.Find(existing.Folder, existing.Name);
        var destination = _runtime.Snippets.Find(newFolder, newName);
        var overwritesDifferentSnippet = destination is not null && !ReferenceEquals(destination, original);
        if (overwritesDifferentSnippet)
        {
            var confirmed = await ConfirmDialogAsync(
                _runtime.Translate("ConfirmOverwriteSnippetTitle"),
                string.Format(_runtime.Translate("ConfirmOverwriteSnippetMessage"), new Snippet(newName, newText, newFolder).DisplayName),
                _runtime.Translate("Save"),
                _runtime.Translate("Cancel"),
                protectedVersion: version);
            if (!confirmed)
            {
                if (_runtime.CanUseProtectedData(version))
                {
                    await OpenSnippetEditorAsync(existing, folderBox.Text, nameBox.Text, textBox.Text, initial);
                }
                return;
            }
        }

        if (!_runtime.CanUseProtectedData(version))
        {
            return;
        }

        try
        {
            _runtime.SaveSnippet(new Snippet(newName, newText, newFolder), original);
        }
        catch (InvalidOperationException) when (!_runtime.CanUseProtectedData(version))
        {
            return;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.Cryptography.CryptographicException)
        {
            await ShowMessageDialogAsync(
                _runtime.Translate("SnippetEditor"),
                string.Format(_runtime.Translate("ImportExportFailed"), ex.Message),
                _runtime.Translate("Close"),
                version);
            return;
        }

        _selectedSnippet = SnippetItemViewModel.FromSnippet(new Snippet(newName, newText, newFolder));
        UpdateSelectedSnippetText();
        RefreshItems();
    }

    private static bool CanSaveSnippet(string name, string text)
    {
        return !string.IsNullOrWhiteSpace(name) && !string.IsNullOrWhiteSpace(text);
    }

    private UIElement SnippetEditorField(string labelKey, TextBox input)
    {
        var panel = new StackPanel { Spacing = 6 };
        var label = LocalizedText(labelKey, fontWeight: Microsoft.UI.Text.FontWeights.SemiBold);
        AutomationProperties.SetLabeledBy(input, label);
        panel.Children.Add(label);
        panel.Children.Add(input);
        return panel;
    }

    private UIElement SnippetVariableSamplePanel(TextBox target)
    {
        (string Id, string Token)[] samples =
        [
            ("Date", "{{date}}"),
            ("Time", "{{time}}"),
            ("FileName", "{{filename}}"),
            ("DateTime", "{{datetime}}"),
            ("FormattedDate", "{{date:yyyy/MM/dd}}"),
            ("Weekday", "{{weekday}}"),
            ("Tomorrow", "{{tomorrow}}"),
            ("NextWeek", "{{adddays:7}}"),
            ("LastWeek", "{{adddays:-7|yyyy/MM/dd}}"),
            ("FilePath", "{{filepath}}"),
            ("FileCount", "{{filecount}}"),
            ("Uuid", "{{uuid}}"),
            ("ShortUuid", "{{shortuuid}}"),
            ("RandomHex", "{{randomhex:8}}"),
            ("RandomNumber", "{{randomnumber:4}}"),
            ("LineBreak", "{{br}}")
        ];

        var heading = new SnippetVariableWrapPanel();
        var headingText = DescriptionText("SnippetVariableSamples", fontSize: 12, wrapping: TextWrapping.Wrap);
        headingText.VerticalAlignment = VerticalAlignment.Center;
        heading.Children.Add(headingText);
        var referenceButton = new HyperlinkButton
        {
            Content = _runtime.Translate("SnippetTemplateReference"),
            Padding = new Thickness(0)
        };
        SetAutomationId(referenceButton, "SnippetVariableReference");
        referenceButton.Click += (_, _) => OpenExternalUrl(SnippetVariablesUrl);
        heading.Children.Add(referenceButton);

        var buttons = new SnippetVariableWrapPanel();
        SetAutomationId(buttons, "SnippetVariableButtons");
        foreach (var (id, token) in samples)
        {
            buttons.Children.Add(SnippetVariableButton(id, token, target));
        }

        return new StackPanel
        {
            Spacing = 7,
            Children =
            {
                heading,
                buttons
            }
        };
    }

    private Button SnippetVariableButton(string id, string token, TextBox target)
    {
        var label = _runtime.Translate($"SnippetVariable{id}");
        var button = new Button
        {
            Content = new TextBlock { Text = label, TextWrapping = TextWrapping.Wrap },
            MinHeight = 32,
            Padding = new Thickness(10, 4, 10, 4),
            VerticalAlignment = VerticalAlignment.Center
        };
        SetAutomationId(button, $"SnippetVariable{id}Button");
        AutomationProperties.SetName(button, label);
        AutomationProperties.SetHelpText(button, token);
        ToolTipService.SetToolTip(button, token);
        button.Click += (_, _) => InsertSnippetVariable(target, token);
        return button;
    }

    private static void InsertSnippetVariable(TextBox target, string token)
    {
        var text = target.Text ?? string.Empty;
        var start = Math.Clamp(target.SelectionStart, 0, text.Length);
        var length = Math.Clamp(target.SelectionLength, 0, text.Length - start);
        target.Text = text.Remove(start, length).Insert(start, token);
        target.Focus(FocusState.Programmatic);
        target.SelectionStart = start + token.Length;
        target.SelectionLength = 0;
    }

    private static TextBox SnippetEditorTextBox(string text, string placeholder = "")
    {
        return new TextBox
        {
            Text = text,
            PlaceholderText = placeholder,
            HorizontalAlignment = HorizontalAlignment.Stretch
        };
    }

    private static (string Folder, string Name) ParseSnippetNameAndFolder(string folder, string name)
    {
        var trimmedName = name.Trim();
        var parts = trimmedName
            .Split(['/', '\\'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (parts.Length <= 1)
        {
            return (NormalizeSnippetFolder(folder), trimmedName);
        }

        return (string.Join("/", parts.Take(parts.Length - 1)), parts[^1]);
    }

    private static IEnumerable<string> GetFolderAndParents(string? folder)
    {
        var normalized = NormalizeSnippetFolder(folder);
        while (!string.IsNullOrWhiteSpace(normalized))
        {
            yield return normalized;
            normalized = GetParentFolder(normalized);
        }
    }

    private static string GetParentFolder(string folder)
    {
        var normalized = NormalizeSnippetFolder(folder);
        var index = normalized.LastIndexOf('/');
        return index <= 0 ? string.Empty : normalized[..index];
    }

    private static string NormalizeSnippetFolder(string? folder)
    {
        return string.Join(
            "/",
            (folder ?? string.Empty)
                .Split(['/', '\\'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));
    }

    private Task<string?> PromptForHotkeyAsync() =>
        PromptForShortcutAsync(null, "CaptureHotkey", _captureHotkeyButton);

    private string ShortcutValidationMessage(ShortcutInputResult result, bool global = false, bool mask = false) =>
        _runtime.Translate(result switch
        {
            ShortcutInputResult.SaveFailed => "ShortcutSaveFailed",
            ShortcutInputResult.RecoveryFailed => "ShortcutRecoveryFailed",
            ShortcutInputResult.Conflict => "ShortcutConflict",
            _ => global ? "HotkeyInvalid" : mask ? "ShortcutMaskInvalid" : "ShortcutMenuInvalid"
        });

    private async Task<string?> PromptForShortcutAsync(string? action, string titleKey, Button opener)
    {
        if (_root.XamlRoot is null) return null;
        var global = action is null;
        var mask = action == nameof(QuickMenuShortcutSettings.ToggleMaskReveal);
        var current = global ? _runtime.Settings.Hotkey : QuickMenuShortcutPolicy.Get(_runtime.Settings.QuickMenuShortcuts, action!);
        var captured = string.Empty;
        var acceptedByEnter = false;
        var captureActive = false;
        var preview = new Button
        {
            Content = current,
            HorizontalAlignment = HorizontalAlignment.Stretch,
            HorizontalContentAlignment = HorizontalAlignment.Center,
            MinHeight = 48,
            IsTabStop = true,
        };
        SetAutomationId(preview, "ShortcutCaptureInput");
        AutomationProperties.SetName(preview, _runtime.Translate("ShortcutCaptureInputLabel"));
        var status = new TextBlock { TextWrapping = TextWrapping.Wrap, Text = string.Empty };
        AutomationProperties.SetLiveSetting(status, AutomationLiveSetting.Polite);
        SetAutomationId(status, "ShortcutCaptureStatus");
        var prompt = global ? _runtime.Translate("CaptureHotkeyPrompt") : _runtime.Translate(mask ? "ShortcutMaskInvalid" : "ShortcutMenuInvalid");
        var content = new StackPanel
        {
            Spacing = 12,
            Children =
            {
                new TextBlock { Text = prompt, TextWrapping = TextWrapping.Wrap },
                preview,
                status,
            }
        };
        var dialog = new ContentDialog
        {
            Title = _runtime.Translate(titleKey),
            Content = content,
            PrimaryButtonText = _runtime.Translate("Save"),
            CloseButtonText = _runtime.Translate("Cancel"),
            DefaultButton = ContentDialogButton.Primary,
            IsPrimaryButtonEnabled = false,
            XamlRoot = _root.XamlRoot,
            RequestedTheme = DialogTheme
        };

        void CaptureCandidate(string? candidate)
        {
            var normalized = string.Empty;
            var result = ShortcutInputResult.Invalid;
            if (candidate is not null)
            {
                if (global)
                {
                    if (HotkeyGesture.TryParse(candidate, out var gesture) && (gesture.IsAvailableForNewAssignment() || string.Equals(gesture.ToString(), current, StringComparison.OrdinalIgnoreCase)))
                    {
                        normalized = gesture.ToString();
                        result = QuickMenuShortcutPolicy.ConflictsWithGlobal(_runtime.Settings.QuickMenuShortcuts, normalized)
                            ? ShortcutInputResult.Conflict : ShortcutInputResult.Valid;
                    }
                }
                else
                    result = QuickMenuShortcutPolicy.Validate(_runtime.Settings.QuickMenuShortcuts, action!, candidate, _runtime.Settings.Hotkey, out normalized);
            }

            captured = result == ShortcutInputResult.Valid ? normalized : string.Empty;
            preview.Content = candidate ?? current;
            status.Text = result == ShortcutInputResult.Valid ? string.Empty : ShortcutValidationMessage(result, global, mask);
            dialog.IsPrimaryButtonEnabled = result == ShortcutInputResult.Valid;
        }


        void CaptureKey(KeyRoutedEventArgs e)
        {
            if (e.Key == VirtualKey.Tab) return;
            if (e.Key == VirtualKey.Escape)
            {
                e.Handled = true;
                dialog.Hide();
                return;
            }
            if (e.Key == VirtualKey.Enter && !IsKeyDown(VirtualKey.Control)
                && !IsKeyDown(VirtualKey.Menu) && !IsKeyDown(VirtualKey.Shift))
            {
                e.Handled = true;
                if (dialog.IsPrimaryButtonEnabled)
                {
                    acceptedByEnter = true;
                    dialog.Hide();
                }
                return;
            }
            e.Handled = true;
            if (IsModifierKey(e.Key)) return;
            CaptureCandidate(BuildShortcutFromKeyEvent(e.Key, global));
        }

        preview.AddHandler(UIElement.KeyDownEvent, new KeyEventHandler((_, e) => CaptureKey(e)), true);
        // A button (not an editable textbox) accepts virtual keys without
        // invoking an IME or copying the captured gesture to the clipboard.
        dialog.Opened += (_, _) =>
        {
            _runtime.BeginShortcutCapture(CaptureCandidate);
            captureActive = true;
            preview.Focus(FocusState.Programmatic);
        };

        try
        {
            var result = await ShowContentDialogAsync(dialog);
            return (result == ContentDialogResult.Primary || acceptedByEnter) && !string.IsNullOrEmpty(captured)
                ? captured : null;
        }
        finally
        {
            if (captureActive) _runtime.EndShortcutCapture();
            opener.Focus(FocusState.Programmatic);
        }
    }

    private static bool IsModifierKey(VirtualKey key) => key is VirtualKey.Control or VirtualKey.Shift or VirtualKey.Menu
        or VirtualKey.LeftControl or VirtualKey.RightControl or VirtualKey.LeftShift or VirtualKey.RightShift
        or VirtualKey.LeftMenu or VirtualKey.RightMenu or VirtualKey.LeftWindows or VirtualKey.RightWindows;

    private static string? BuildShortcutFromKeyEvent(VirtualKey keyCode, bool global)
    {
        var ctrl = IsKeyDown(VirtualKey.Control);
        var shift = IsKeyDown(VirtualKey.Shift);
        var alt = IsKeyDown(VirtualKey.Menu);
        if (IsKeyDown(VirtualKey.LeftWindows) || IsKeyDown(VirtualKey.RightWindows)) return null;
        if (!global && (shift || alt)) return null;
        var key = keyCode switch
        {
            VirtualKey.Space when global => "Space",
            >= VirtualKey.A and <= VirtualKey.Z => keyCode.ToString(),
            >= VirtualKey.Number0 and <= VirtualKey.Number9 when global => ((char)('0' + (int)keyCode - (int)VirtualKey.Number0)).ToString(),
            >= VirtualKey.F1 and <= VirtualKey.F24 when global => keyCode.ToString(),
            _ => null
        };
        if (key is null || global && !ctrl && !alt) return null;
        var parts = new List<string>();
        if (ctrl) parts.Add("Ctrl");
        if (shift) parts.Add("Shift");
        if (alt) parts.Add("Alt");
        parts.Add(key);
        return string.Join("+", parts);
    }

    private static bool IsKeyDown(VirtualKey key)
    {
        return (InputKeyboardSource.GetKeyStateForCurrentThread(key) & CoreVirtualKeyStates.Down) == CoreVirtualKeyStates.Down;
    }

    private async Task SelectPageAsync(int index)
    {
        if (IsProtectedPageIndex(index) && !await EnsureHistoryAccessUnlockedAsync(showWindow: false))
        {
            RestoreNavigationSelection();
            return;
        }

        SelectPage(index);
    }

    private static bool IsProtectedPageIndex(int index) => index is 1 or 4;

    private void SelectPage(int index)
    {
        _selectedPageIndex = index;
        _generalPage.Visibility = index == 0 ? Visibility.Visible : Visibility.Collapsed;
        _historyPage.Visibility = index == 1 ? Visibility.Visible : Visibility.Collapsed;
        _historySettingsPage.Visibility = index == 2 ? Visibility.Visible : Visibility.Collapsed;
        _advancedPage.Visibility = index == 3 ? Visibility.Visible : Visibility.Collapsed;
        _snippetPage.Visibility = index == 4 ? Visibility.Visible : Visibility.Collapsed;
        _donationPage.Visibility = index == 5 ? Visibility.Visible : Visibility.Collapsed;
        _aboutPage.Visibility = index == 6 ? Visibility.Visible : Visibility.Collapsed;
        if (index == 6 && CanUseStoreUpdates)
        {
            _ = EnsureStoreUpdateCheckStartedAsync();
        }

        if (index >= 0 && index < _navItems.Count && !ReferenceEquals(_navigationView.SelectedItem, _navItems[index]))
        {
            _updatingNavSelection = true;
            _navigationView.SelectedItem = _navItems[index];
            _updatingNavSelection = false;
        }
    }

    private void RestoreNavigationSelection()
    {
        if (_selectedPageIndex >= 0 && _selectedPageIndex < _navItems.Count)
        {
            _updatingNavSelection = true;
            _navigationView.SelectedItem = _navItems[_selectedPageIndex];
            _updatingNavSelection = false;
        }
    }

    private void SetSidebarCollapsed(bool collapsed)
    {
        _sidebarCollapsed = collapsed;
        UpdateNavigationPaneFooterVisibility();
        _navigationView.PaneDisplayMode = collapsed
            ? NavigationViewPaneDisplayMode.LeftCompact
            : NavigationViewPaneDisplayMode.Left;
        _navigationView.IsPaneOpen = !collapsed;
        UpdateNavigationPaneFooterVisibility();
    }

    private void UpdateNavigationPaneFooterVisibility()
    {
        var hideExpandedFooter = _sidebarCollapsed;
        _historyPausedPanel.Visibility = _runtime.Settings.PauseCapture ? Visibility.Visible : Visibility.Collapsed;
        _historyPausedText.Text = $"{_runtime.Translate("PauseCapture")}: {_runtime.Translate("ToggleOn")}";
        _historyResumeButton.Content = _runtime.Translate("ResumeCapture");
        _captureStatusPill.Visibility = hideExpandedFooter || !_runtime.Settings.PauseCapture
            ? Visibility.Collapsed
            : Visibility.Visible;
        _hotkeyPill.Visibility = hideExpandedFooter ? Visibility.Collapsed : Visibility.Visible;
        _titleText.Visibility = hideExpandedFooter ? Visibility.Collapsed : Visibility.Visible;
        _navigationPaneFooter.Visibility = Visibility.Visible;
    }

    private void UpdateSidebarForWindowWidth(double width)
    {
        if (width <= SidebarAutoCollapseWidth)
        {
            _autoSidebarApplied = true;
            SetSidebarCollapsed(true);
            return;
        }

        if (width >= SidebarAutoExpandWidth && _autoSidebarApplied)
        {
            _autoSidebarApplied = false;
            SetSidebarCollapsed(false);
        }
    }

    private void UpdateNavButtonContents()
    {
        _navClipboardHeader.Content = _runtime.Translate("NavGroupClipboard");
        _navSettingsHeader.Content = _runtime.Translate("NavGroupSettings");
        _navSupportHeader.Content = _runtime.Translate("NavGroupSupport");
        SetNavItemContent(0, "\uE80F", "General");
        SetNavItemContent(1, "\uE81C", "History");
        SetNavItemContent(2, "\uE713", "HistorySettings");
        SetNavItemContent(3, "\uE9D9", "Advanced");
        SetNavItemContent(4, "\uE8C8", "Snippets");
        SetNavItemContent(5, "\uE8D7", "Donation");
        SetNavItemContent(6, "\uE946", "About");
    }

    private NavigationViewItem CreateNavItem(int index)
    {
        var item = new NavigationViewItem
        {
            Tag = index,
            UseSystemFocusVisuals = true
        };
        SetAutomationId(item, index switch
        {
            0 => "NavGeneral",
            1 => "NavHistory",
            2 => "NavHistorySettings",
            3 => "NavAdvanced",
            4 => "NavSnippets",
            5 => "NavDonation",
            6 => "NavAbout",
            _ => $"NavItem{index}"
        });
        return item;
    }

    private void SetNavItemContent(int index, string glyph, string labelKey)
    {
        if (index < 0 || index >= _navItems.Count)
        {
            return;
        }

        var item = _navItems[index];
        var label = _runtime.Translate(labelKey);
        var hasStoreUpdateBadge = _storeUpdateAvailable && string.Equals(labelKey, "About", StringComparison.Ordinal);
        var accessibleLabel = hasStoreUpdateBadge
            ? string.Format(_runtime.Translate("AboutUpdateAvailableTooltip"), label)
            : label;

        item.Content = label;
        item.Icon = new FontIcon
        {
            Glyph = glyph,
            FontFamily = new FontFamily("Segoe Fluent Icons"),
            FontSize = 16
        };
        item.InfoBadge = hasStoreUpdateBadge ? CreateUpdateBadge() : null;
        AutomationProperties.SetName(item, accessibleLabel);
        ToolTipService.SetToolTip(item, accessibleLabel);
    }

    private static void SetCommandButton(Button button, string glyph, string label)
    {
        button.Content = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 6,
            Children =
            {
                new FontIcon
                {
                    Glyph = glyph,
                    FontFamily = new FontFamily("Segoe Fluent Icons"),
                    FontSize = 14,
                    VerticalAlignment = VerticalAlignment.Center
                },
                new TextBlock
                {
                    Text = label,
                    TextTrimming = TextTrimming.CharacterEllipsis,
                    VerticalAlignment = VerticalAlignment.Center
                }
            }
        };
        AutomationProperties.SetName(button, label);
        ToolTipService.SetToolTip(button, label);
    }

    private static void SetIconButton(Button button, string glyph, string label)
    {
        button.Content = new FontIcon
        {
            Glyph = glyph,
            FontFamily = new FontFamily("Segoe Fluent Icons"),
            FontSize = 14,
            VerticalAlignment = VerticalAlignment.Center
        };
        AutomationProperties.SetName(button, label);
        ToolTipService.SetToolTip(button, label);
    }

    private void RefreshHistoryFilterToggleVisuals()
    {
        SetHistoryFilterToggle(_historyTypeTextFilter, _runtime.Translate("FormatText"));
        SetHistoryFilterToggle(_historyTypeRichFilter, _runtime.Translate("FormatRichText"));
        SetHistoryFilterToggle(_historyTypeHtmlFilter, _runtime.Translate("FormatHtml"));
        SetHistoryFilterToggle(_historyTypeImageFilter, _runtime.Translate("Image"));
        SetHistoryFilterToggle(_historyTypeFileFilter, _runtime.Translate("FormatFileDrop"));
        SetHistoryFilterToggle(_historyPinnedFilter, _runtime.Translate("PinnedHistory"));
        SetHistoryFilterToggle(_historyUrlFilter, _runtime.Translate("SearchFilterUrl"));
        var activeCount = ActiveHistoryFilterCount();
        var filterLabel = _runtime.Translate("AdvancedSearch");
        _historyFilterSummaryText.Text = $"{filterLabel}: {activeCount}";
        _historyFilterSummaryText.Visibility = activeCount > 0 ? Visibility.Visible : Visibility.Collapsed;
        _clearHistoryFiltersButton.Visibility = activeCount > 0 ? Visibility.Visible : Visibility.Collapsed;
        SetCommandButton(
            _advancedHistorySearchButton,
            "\uE71C",
            activeCount > 0 ? $"{filterLabel} ({activeCount})" : filterLabel);
        UpdateAdvancedHistorySearchButtonState();
    }

    private int ActiveHistoryFilterCount()
    {
        var count = CheckedHistoryTypeFilter() is null ? 0 : 1;
        if (_historyPinnedFilter.IsChecked == true) count++;
        if (_historyUrlFilter.IsChecked == true) count++;
        return count;
    }

    private void SetHistoryFilterToggle(ToggleButton button, string label)
    {
        button.Content = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 6,
            Children =
            {
                new FontIcon
                {
                    Glyph = "\uE73E",
                    FontFamily = new FontFamily("Segoe Fluent Icons"),
                    FontSize = 12,
                    Visibility = button.IsChecked == true ? Visibility.Visible : Visibility.Collapsed
                },
                new TextBlock
                {
                    Text = label,
                    VerticalAlignment = VerticalAlignment.Center
                }
            }
        };
        AutomationProperties.SetName(button, label);
        var state = _runtime.Translate(button.IsChecked == true ? "ToggleOn" : "ToggleOff");
        var helpText = $"{label}: {state}";
        AutomationProperties.SetHelpText(button, helpText);
        ToolTipService.SetToolTip(button, helpText);
    }

    private void ApplyTheme()
    {
        if (_runtime.IsHighContrast)
        {
            _root.RequestedTheme = ElementTheme.Default;
            _root.Background = SystemThemeColors.Resolve(
                "SystemColorWindowColorBrush",
                UIColorType.Background,
                ThemeColor.Opaque(0, 0, 0)).ToBrush();
        }
        else
        {
            var dark = IsDark;
            _root.RequestedTheme = dark ? ElementTheme.Dark : ElementTheme.Light;
            _root.Background = Brush(dark ? "#202020" : "#F5F5F5");
        }

        ApplyTitleBarTheme();
        ApplyWindowIcon();
        RefreshAppLogoImage();
        RefreshDonationButtonImage();
        foreach (var card in _cards)
        {
            card.Background = CardBackground();
            card.BorderBrush = CardBorderBrush();
        }

        foreach (var separator in _rowSeparators)
        {
            separator.Background = RowSeparatorBrush();
        }
        foreach (var separator in _sectionSeparators)
        {
            separator.Background = SectionSeparatorBrush();
        }

        RefreshThemeTextBrushes();
        RefreshItems();
        UpdateMaskTestPreview();
        SelectPage(_selectedPageIndex);
    }

    private void OnHighContrastChanged(object? sender, EventArgs args)
    {
        _ = DispatcherQueue.TryEnqueue(ApplyTheme);
    }

    private void RefreshThemeTextBrushes()
    {
        var brush = DescriptionBrush();
        foreach (var textBlock in _descriptionTextBlocks)
        {
            textBlock.Foreground = brush;
        }

        foreach (var label in _toggleStateLabels.Values)
        {
            label.Foreground = brush;
        }

        _historySearchIcon.Foreground = brush;
        _quickMenuPasteOptionsSearchIcon.Foreground = brush;
        _captureStatusText.Foreground = WarningBrush();
        _captureStatusIcon.Foreground = WarningBrush();
        _captureStatusLinkIcon.Foreground = WarningBrush();
        if (_runtime.IsHighContrast)
        {
            _captureStatusPill.Background = new SolidColorBrush(Microsoft.UI.Colors.Transparent);
            _captureStatusPill.BorderBrush = WarningBrush();
        }
        else
        {
            _captureStatusPill.Background = new SolidColorBrush(IsDark
                ? ColorHelper.FromArgb(0x26, 0xFF, 0xD8, 0x6B)
                : ColorHelper.FromArgb(0x1F, 0x9A, 0x67, 0x00));
            _captureStatusPill.BorderBrush = new SolidColorBrush(IsDark
                ? ColorHelper.FromArgb(0x66, 0xFF, 0xD8, 0x6B)
                : ColorHelper.FromArgb(0x66, 0x9A, 0x67, 0x00));
        }

        foreach (var button in _criticalButtons)
        {
            ApplyCriticalColors(button);
        }
    }

    private void ApplyCritical(Button button)
    {
        if (!_criticalButtons.Contains(button))
        {
            _criticalButtons.Add(button);
        }

        ApplyCriticalColors(button);
    }

    private void ApplyCriticalColors(Button button)
    {
        string[] keys =
        [
            "ButtonBackground", "ButtonBackgroundPointerOver", "ButtonBackgroundPressed",
            "ButtonBorderBrush", "ButtonBorderBrushPointerOver", "ButtonBorderBrushPressed",
            "ButtonForeground", "ButtonForegroundPointerOver", "ButtonForegroundPressed"
        ];
        if (_runtime.IsHighContrast)
        {
            foreach (var key in keys)
            {
                button.Resources.Remove(key);
            }

            return;
        }

        var colors = CriticalColors();
        button.Resources["ButtonBackground"] = new SolidColorBrush(colors.Normal);
        button.Resources["ButtonBackgroundPointerOver"] = new SolidColorBrush(colors.Hover);
        button.Resources["ButtonBackgroundPressed"] = new SolidColorBrush(colors.Pressed);
        button.Resources["ButtonBorderBrush"] = new SolidColorBrush(colors.Border);
        button.Resources["ButtonBorderBrushPointerOver"] = new SolidColorBrush(colors.Border);
        button.Resources["ButtonBorderBrushPressed"] = new SolidColorBrush(colors.Border);
        button.Resources["ButtonForeground"] = new SolidColorBrush(colors.Text);
        button.Resources["ButtonForegroundPointerOver"] = new SolidColorBrush(colors.Text);
        button.Resources["ButtonForegroundPressed"] = new SolidColorBrush(colors.Text);
    }

    private (Windows.UI.Color Normal, Windows.UI.Color Hover, Windows.UI.Color Pressed, Windows.UI.Color Border, Windows.UI.Color Text) CriticalColors()
    {
        if (IsDark)
        {
            return (
                ColorHelper.FromArgb(0x2A, 0xFF, 0x6B, 0x74),
                ColorHelper.FromArgb(0x40, 0xFF, 0x6B, 0x74),
                ColorHelper.FromArgb(0x54, 0xFF, 0x6B, 0x74),
                ColorHelper.FromArgb(0x99, 0xFF, 0x8A, 0x92),
                ColorHelper.FromArgb(0xFF, 0xFF, 0x9C, 0xA3));
        }

        return (
            ColorHelper.FromArgb(0x14, 0xC4, 0x2B, 0x31),
            ColorHelper.FromArgb(0x24, 0xC4, 0x2B, 0x31),
            ColorHelper.FromArgb(0x34, 0xC4, 0x2B, 0x31),
            ColorHelper.FromArgb(0x70, 0xC4, 0x2B, 0x31),
            ColorHelper.FromArgb(0xFF, 0xA8, 0x1F, 0x26));
    }

    private bool IsDark => string.Equals(_runtime.EffectiveTheme, "dark", StringComparison.OrdinalIgnoreCase);

    private bool CanUseStoreUpdates => _runtime.CanUseStoreUpdates;

    private ElementTheme DialogTheme => _runtime.IsHighContrast
        ? ElementTheme.Default
        : IsDark ? ElementTheme.Dark : ElementTheme.Light;

    private Border Card(UIElement child)
    {
        return Card(child, new Thickness(18));
    }

    private Border Card(UIElement child, Thickness padding)
    {
        var card = new Border
        {
            HorizontalAlignment = HorizontalAlignment.Stretch,
            Padding = padding,
            CornerRadius = new CornerRadius(6),
            BorderThickness = new Thickness(1),
            BorderBrush = CardBorderBrush(),
            Background = CardBackground(),
            Child = child
        };
        _cards.Add(card);
        return card;
    }

    private Border DialogCard(UIElement child) => new()
    {
        Padding = new Thickness(16),
        CornerRadius = new CornerRadius(6),
        BorderThickness = new Thickness(1),
        BorderBrush = CardBorderBrush(),
        Background = CardBackground(),
        Child = child
    };

    private void UpdateSettingsPageWidth(double availableWidth)
    {
        var width = Math.Min(SettingsPageMaxWidth, availableWidth);
        foreach (var page in new[] { _generalPage, _historyPage, _historySettingsPage, _advancedPage, _snippetPage, _donationPage, _aboutPage })
        {
            page.Width = width;
        }

        UpdateResponsiveLayouts(width);
    }

    private void UpdateResponsiveLayouts(double availableWidth)
    {
        var compact = availableWidth < 680;
        foreach (var (panel, stackBelow) in _settingActionPanels)
        {
            panel.Orientation = availableWidth < stackBelow ? Orientation.Vertical : Orientation.Horizontal;
        }

        foreach (var layout in _settingCardLayouts)
        {
            layout.Grid.ColumnDefinitions.Clear();
            layout.Grid.RowDefinitions.Clear();
            layout.Grid.ColumnDefinitions.Add(new ColumnDefinition());
            if (compact)
            {
                layout.Grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                layout.Grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                Grid.SetColumn(layout.Texts, 0);
                Grid.SetRow(layout.Texts, 0);
                Grid.SetColumn(layout.Action, 0);
                Grid.SetRow(layout.Action, 1);
                layout.Action.Margin = new Thickness(0, 6, 0, 0);
                layout.Action.MaxWidth = Math.Min(layout.MaxActionWidth, Math.Max(0, availableWidth));
            }
            else
            {
                layout.Grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                Grid.SetColumn(layout.Texts, 0);
                Grid.SetRow(layout.Texts, 0);
                Grid.SetColumn(layout.Action, 1);
                Grid.SetRow(layout.Action, 0);
                layout.Action.Margin = new Thickness(0);
                layout.Action.MaxWidth = layout.MaxActionWidth;
            }
        }

        LayoutHistoryAndSnippetPanels(availableWidth);
        if (_snippetDetailsCard is null)
        {
            return;
        }

        _snippetLayoutGrid.ColumnDefinitions.Clear();
        _snippetLayoutGrid.RowDefinitions.Clear();
        if (availableWidth < 700)
        {
            _snippetLayoutGrid.ColumnDefinitions.Add(new ColumnDefinition());
            _snippetLayoutGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            _snippetLayoutGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            Grid.SetColumn(_snippetDetailsCard, 0);
            Grid.SetRow(_snippetDetailsCard, 1);
            _snippetDetailsCard.Margin = new Thickness(0, 16, 0, 0);
        }
        else
        {
            _snippetLayoutGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(320) });
            _snippetLayoutGrid.ColumnDefinitions.Add(new ColumnDefinition());
            Grid.SetColumn(_snippetDetailsCard, 1);
            Grid.SetRow(_snippetDetailsCard, 0);
            _snippetDetailsCard.Margin = new Thickness(0);
        }
    }

    private UIElement SettingCard(string titleKey, string descriptionKey, FrameworkElement control, bool showDescription = false, string? summaryKey = null)
    {
        if (control is Control controlElement)
        {
            if (control is ComboBox && double.IsNaN(controlElement.Width))
            {
                controlElement.MinWidth = 180;
            }
        }

        ApplySettingControlAutomation(control, titleKey, descriptionKey);
        control.HorizontalAlignment = HorizontalAlignment.Right;
        var actionControl = control is ToggleSwitch toggle ? ToggleActionHost(toggle, titleKey, descriptionKey) : control;
        var row = SettingsRowContent(titleKey, descriptionKey, actionControl, showDescription, summaryKey);
        return new StackPanel { Spacing = 0, Children = { row, RowSeparator(0) } };
    }

    private Grid SettingsRowContent(string titleKey, string descriptionKey, FrameworkElement actionControl, bool showDescription, string? summaryKey = null)
    {
        var grid = new Grid
        {
            ColumnSpacing = 18,
            Padding = new Thickness(0, 9, 0, 9),
            MinHeight = 50,
            VerticalAlignment = VerticalAlignment.Center
        };
        grid.ColumnDefinitions.Add(new ColumnDefinition());
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var texts = new StackPanel { Spacing = 3, VerticalAlignment = VerticalAlignment.Center };
        var label = LocalizedText(titleKey, fontWeight: Microsoft.UI.Text.FontWeights.Normal, wrapping: TextWrapping.Wrap);
        texts.Children.Add(label);
        AttachSettingDetails(label, descriptionKey);
        if (showDescription)
        {
            texts.Children.Add(DescriptionText(summaryKey ?? descriptionKey, fontSize: 12, wrapping: TextWrapping.Wrap));
        }
        grid.Children.Add(texts);
        Grid.SetColumn(actionControl, 1);
        grid.Children.Add(actionControl);
        _settingCardLayouts.Add((grid, texts, actionControl, actionControl.MaxWidth));
        return grid;
    }

    private StackPanel SettingActionPanel(double stackBelow, HorizontalAlignment alignment = HorizontalAlignment.Right)
    {
        var panel = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = alignment,
            VerticalAlignment = VerticalAlignment.Center,
            Spacing = 8
        };
        _settingActionPanels.Add((panel, stackBelow));
        return panel;
    }

    private Border FlatSettingsBlock(UIElement child) => new()
    {
        HorizontalAlignment = HorizontalAlignment.Stretch,
        Padding = new Thickness(0, 10, 0, 12),
        Child = child
    };

    private void ApplySettingControlAutomation(FrameworkElement element, string titleKey, string descriptionKey)
    {
        _settingAutomationTargets.Add((element, titleKey, descriptionKey));
        var name = _runtime.Translate(titleKey);
        var helpText = _runtime.Translate(descriptionKey);
        ApplySettingControlAutomationValues(element, name, helpText);
    }

    private static void ApplySettingControlAutomationValues(FrameworkElement element, string name, string helpText)
    {
        if (element is ToggleSwitch toggle)
        {
            SetControlAutomation(toggle, name, helpText);
            return;
        }

        if (element is ComboBox comboBox)
        {
            SetControlAutomation(comboBox, name, helpText);
            return;
        }

        if (element is Button button)
        {
            // Do not replace an action-specific accessible name (e.g. reset).
            var actionName = AutomationProperties.GetName(button);
            AutomationProperties.SetHelpText(button, helpText);
            if (string.IsNullOrWhiteSpace(actionName)) actionName = button.Content as string ?? name;
            ToolTipService.SetToolTip(button, $"{actionName}\n{helpText}");
            return;
        }

        if (element is Panel panel)
        {
            foreach (var child in panel.Children.OfType<FrameworkElement>())
            {
                ApplySettingControlAutomationValues(child, name, helpText);
            }
        }
    }

    private static void SetControlAutomation(Control control, string name, string helpText)
    {
        AutomationProperties.SetName(control, name);
        AutomationProperties.SetHelpText(control, helpText);
        ToolTipService.SetToolTip(control, string.IsNullOrWhiteSpace(helpText) ? name : helpText);
    }

    private void AttachSettingDetails(FrameworkElement element, string descriptionKey)
    {
        _settingDetails.Add((element, descriptionKey));
        ApplySettingDetails(element, _runtime.Translate(descriptionKey));
    }

    private static void ApplySettingDetails(FrameworkElement element, string detail)
    {
        AutomationProperties.SetHelpText(element, detail);
        if (element is Button button && !string.IsNullOrWhiteSpace(AutomationProperties.GetName(button)))
            ToolTipService.SetToolTip(element, $"{AutomationProperties.GetName(button)}\n{detail}");
        else
            ToolTipService.SetToolTip(element, detail);
    }

    private void RefreshSettingDetails()
    {
        foreach (var (element, key) in _settingDetails)
            ApplySettingDetails(element, _runtime.Translate(key));
        foreach (var (header, description) in _pageHeaderHelp)
            ApplySettingDetails(header, description.Text);
    }

    private void RefreshSettingControlAutomation()
    {
        foreach (var (element, titleKey, descriptionKey) in _settingAutomationTargets)
        {
            ApplySettingControlAutomationValues(
                element,
                _runtime.Translate(titleKey),
                _runtime.Translate(descriptionKey));
        }
    }

    private Grid ToggleActionHost(ToggleSwitch toggle, string? titleKey = null, string? descriptionKey = null)
    {
        var status = new TextBlock
        {
            MinWidth = 34,
            TextAlignment = TextAlignment.Right,
            Foreground = DescriptionBrush(),
            VerticalAlignment = VerticalAlignment.Center
        };
        AutomationProperties.SetAccessibilityView(status, AccessibilityView.Raw);
        _descriptionTextBlocks.Add(status);
        _toggleStateLabels[toggle] = status;
        UpdateToggleStateLabel(toggle);

        if (titleKey is not null && descriptionKey is not null)
        {
            SetControlAutomation(toggle, _runtime.Translate(titleKey), _runtime.Translate(descriptionKey));
        }

        toggle.HorizontalAlignment = HorizontalAlignment.Right;
        toggle.VerticalAlignment = VerticalAlignment.Center;
        toggle.Toggled += (_, _) => UpdateToggleStateLabel(toggle);

        var host = new Grid
        {
            ColumnSpacing = 8,
            HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Center
        };
        host.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        host.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        host.Children.Add(status);
        Grid.SetColumn(toggle, 1);
        host.Children.Add(toggle);
        return host;
    }

    private static void AlignSettingControl(Control control)
    {
        control.Height = SettingControlHeight;
        control.VerticalAlignment = VerticalAlignment.Center;
    }

    private void RefreshToggleStateLabels()
    {
        foreach (var toggle in _toggleStateLabels.Keys)
        {
            UpdateToggleStateLabel(toggle);
        }
    }

    private void RefreshLocalizedTextBlocks()
    {
        foreach (var (textBlock, key) in _localizedTextBlocks)
        {
            textBlock.Text = _runtime.Translate(key);
        }
    }

    private void UpdateToggleStateLabel(ToggleSwitch toggle)
    {
        if (_toggleStateLabels.TryGetValue(toggle, out var label))
        {
            label.Text = _runtime.Translate(toggle.IsOn ? "ToggleOn" : "ToggleOff");
        }
    }

    private UIElement InfoRow(string labelKey, string value, string? valueKey = null)
    {
        var grid = new Grid { ColumnSpacing = 16 };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(160) });
        grid.ColumnDefinitions.Add(new ColumnDefinition());
        grid.Children.Add(DescriptionText(labelKey, wrapping: TextWrapping.Wrap));
        var valueText = valueKey is null
            ? new TextBlock
            {
                Text = value,
                TextWrapping = TextWrapping.Wrap
            }
            : LocalizedText(valueKey, wrapping: TextWrapping.Wrap);
        Grid.SetColumn(valueText, 1);
        grid.Children.Add(valueText);
        return grid;
    }

    private UIElement InfoLinkRow(string labelKey, string text, string url)
    {
        var grid = new Grid { ColumnSpacing = 16 };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(120) });
        grid.ColumnDefinitions.Add(new ColumnDefinition());
        grid.Children.Add(DescriptionText(labelKey, wrapping: TextWrapping.Wrap));
        var link = new HyperlinkButton
        {
            Content = text,
            Padding = new Thickness(0),
            HorizontalAlignment = HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Center
        };
        AutomationProperties.SetName(link, text);
        ToolTipService.SetToolTip(link, url);
        link.Click += (_, _) => OpenExternalUrl(url);
        Grid.SetColumn(link, 1);
        grid.Children.Add(link);
        return grid;
    }

    private Button ItemButton(string title, string subtitle)
    {
        return new Button
        {
            HorizontalAlignment = HorizontalAlignment.Stretch,
            HorizontalContentAlignment = HorizontalAlignment.Left,
            Padding = new Thickness(12, 9, 12, 9),
            Content = new StackPanel
            {
                Spacing = 2,
                Children =
                {
                    new TextBlock { Text = title, TextTrimming = TextTrimming.CharacterEllipsis },
                    TrackDescriptionText(new TextBlock { Text = subtitle, FontSize = 12, Foreground = DescriptionBrush() })
                }
            }
        };
    }

    private UIElement HistoryListRow(HistoryItemViewModel item)
    {
        var grid = new Grid
        {
            ColumnSpacing = 16,
            Padding = new Thickness(12, 7, 10, 7)
        };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(24) });
        grid.ColumnDefinitions.Add(new ColumnDefinition());
        IconElement glyph = item.IconGlyph == RichTextIcon.Marker
            ? RichTextIcon.Create(15)
            : new FontIcon
        {
            Glyph = item.IconGlyph,
            FontFamily = new FontFamily("Segoe Fluent Icons"),
            FontSize = 15,
            VerticalAlignment = VerticalAlignment.Center,
            IsHitTestVisible = false
        };
        glyph.Foreground = DescriptionBrush();
        glyph.IsHitTestVisible = false;
        grid.Children.Add(glyph);
        if (item.IconGlyph == RichTextIcon.Marker)
        {
            ToolTipService.SetToolTip(grid, item.FormatSummary);
        }
        var texts = new StackPanel { Spacing = 3 };
        Grid.SetColumn(texts, 1);
        texts.Children.Add(new TextBlock
        {
            Text = item.Preview,
            TextTrimming = TextTrimming.CharacterEllipsis
        });
        texts.Children.Add(new TextBlock
        {
            Text = $"{item.FormatSummary}  ·  {item.CapturedAtText}",
            FontSize = 12,
            Foreground = DescriptionBrush(),
            TextTrimming = TextTrimming.CharacterEllipsis
        });
        grid.Children.Add(texts);

        return grid;
    }

    private MenuFlyout CreateHistoryContextFlyout(string id, bool payloadOnDisk)
    {
        var flyout = new MenuFlyout();
        if (payloadOnDisk)
        {
            // Loading a disk-only payload is deferred until its menu is opened.
            flyout.Items.Add(CreateHistoryDeleteContextMenuItem(id));
            flyout.Opening += (_, _) => Populate();
        }
        else
        {
            Populate();
        }

        return flyout;

        void Populate()
        {
            flyout.Items.Clear();
            if (_runtime.RequiresHistoryAccessUnlock)
            {
                return;
            }

            foreach (var option in _runtime.CreateHistoryContextOptions(id))
            {
                flyout.Items.Add(CreateHistoryContextMenuItem(id, option));
            }

            if (flyout.Items.Count > 0)
            {
                flyout.Items.Add(new MenuFlyoutSeparator());
            }

            flyout.Items.Add(CreateHistoryDeleteContextMenuItem(id));
        }
    }

    private MenuFlyoutItem CreateHistoryDeleteContextMenuItem(string id)
    {
        var option = new QuickMenuPasteOption(_runtime.Translate("Delete"), "\uE74D", () => { });
        var menuItem = new MenuFlyoutItem
        {
            Text = option.Text,
            Icon = CreateHistoryContextIcon(option)
        };
        menuItem.Click += async (_, _) =>
        {
            if (CanActOnSelectedHistory(id)) await ConfirmAndDeleteHistoryItemAsync(id);
        };
        return menuItem;
    }

    private MenuFlyoutItem CreateHistoryContextMenuItem(string id, QuickMenuPasteOption option)
    {
        var menuItem = new MenuFlyoutItem
        {
            Text = option.Text,
            Icon = CreateHistoryContextIcon(option)
        };
        menuItem.Click += (_, _) =>
        {
            if (CanActOnSelectedHistory(id)) option.Invoke();
        };
        return menuItem;
    }

    private static IconElement? CreateHistoryContextIcon(QuickMenuPasteOption option)
    {
        if (string.IsNullOrWhiteSpace(option.IconGlyph))
        {
            return null;
        }

        return new FontIcon
        {
            Glyph = option.IconGlyph,
            FontFamily = new FontFamily(option.IconFontFamily ?? "Segoe Fluent Icons"),
            FontSize = 12
        };
    }

    private UIElement HistoryImageListRow(HistoryItemViewModel item, bool payloadOnDisk)
    {
        var grid = new Grid
        {
            ColumnSpacing = 12,
            Padding = new Thickness(12, 7, 10, 7)
        };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition());
        grid.Children.Add(HistoryPreviewSlot(item, 84, 48, payloadOnDisk));

        var labels = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Spacing = 3 };
        labels.Children.Add(new TextBlock
        {
            Text = _runtime.Translate("ImagePreview"),
            TextTrimming = TextTrimming.CharacterEllipsis
        });
        labels.Children.Add(new TextBlock
        {
            Text = $"{item.FormatSummary}  ·  {item.CapturedAtText}",
            FontSize = 12,
            Foreground = DescriptionBrush(),
            TextTrimming = TextTrimming.CharacterEllipsis
        });
        Grid.SetColumn(labels, 1);
        grid.Children.Add(labels);
        return grid;
    }

    private UIElement HistoryPreviewSlot(HistoryItemViewModel item, double width, double height, bool payloadOnDisk)
    {
        var host = new HandCursorGrid
        {
            Width = width,
            Height = height,
            VerticalAlignment = VerticalAlignment.Center
        };
        var border = new Border
        {
            Width = width,
            Height = height,
            CornerRadius = new CornerRadius(4),
            Background = CardBackground(),
            VerticalAlignment = VerticalAlignment.Center
        };
        host.Children.Add(border);

        if (item.HasPreviewImage || payloadOnDisk)
        {
            border.BorderBrush = CardBorderBrush();
            border.BorderThickness = new Thickness(1);
            var image = new Image
            {
                Stretch = Stretch.Uniform,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };
            image.Loaded += async (_, _) =>
            {
                if (image.Source is not null)
                {
                    return;
                }

                var version = _runtime.ProtectedAccessVersion;
                var thumbnailBytes = item.ThumbnailImageBytes ?? await _runtime.LoadHistorySearchThumbnailAsync(item.Id);
                if (thumbnailBytes is { Length: > 0 } && _runtime.CanUseProtectedData(version))
                {
                    var bitmap = await CreateBitmapImageAsync(thumbnailBytes);
                    if (_runtime.CanUseProtectedData(version)) image.Source = bitmap;
                }
            };
            border.Child = image;
            host.Tapped += async (_, e) =>
            {
                e.Handled = true;
                await ShowHistoryImagePreviewAsync(item);
            };
            ToolTipService.SetToolTip(host, _runtime.Translate("ImagePreview"));
        }
        else
        {
            host.Opacity = 0;
            host.IsHitTestVisible = false;
        }

        return host;
    }

    private UIElement BuildBrandHeader()
    {
        var grid = new Grid
        {
            ColumnSpacing = 12,
            Margin = new Thickness(4, 0, 4, 0),
            HorizontalAlignment = HorizontalAlignment.Stretch
        };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(42) });
        grid.ColumnDefinitions.Add(new ColumnDefinition());
        grid.Children.Add(new Border
        {
            Width = 42,
            Height = 42,
            CornerRadius = new CornerRadius(9),
            Background = AccentBrush(24),
            Child = _appLogoImage
        });
        Grid.SetColumn(_titleText, 1);
        _titleText.VerticalAlignment = VerticalAlignment.Center;
        grid.Children.Add(_titleText);
        return grid;
    }

    private static async Task<BitmapImage> CreateBitmapImageAsync(byte[] bytes)
    {
        var bitmap = new BitmapImage();
        using var stream = new InMemoryRandomAccessStream();
        using (var writer = new DataWriter(stream))
        {
            writer.WriteBytes(bytes);
            await writer.StoreAsync();
            await writer.FlushAsync();
            writer.DetachStream();
        }

        stream.Seek(0);
        await bitmap.SetSourceAsync(stream);
        return bitmap;
    }

    private static Border Pill(UIElement child) => new()
    {
        Padding = new Thickness(10, 7, 10, 8),
        CornerRadius = new CornerRadius(5),
        Background = new SolidColorBrush(ColorHelper.FromArgb(18, 128, 128, 128)),
        Child = child
    };

    private UIElement PageHeader(TextBlock header, TextBlock description)
    {
        AutomationProperties.SetHeadingLevel(header, Microsoft.UI.Xaml.Automation.Peers.AutomationHeadingLevel.Level1);
        _pageHeaderHelp.Add((header, description));
        return new StackPanel
        {
            Margin = new Thickness(0, 0, 0, 8),
            Children = { header }
        };
    }

    private UIElement SectionHeader(string key, bool isSubsection = false)
    {
        var text = LocalizedText(
            key,
            fontSize: isSubsection ? 15 : 18,
            fontWeight: Microsoft.UI.Text.FontWeights.SemiBold,
            wrapping: TextWrapping.Wrap);
        AutomationProperties.SetHeadingLevel(text, isSubsection ? Microsoft.UI.Xaml.Automation.Peers.AutomationHeadingLevel.Level3 : Microsoft.UI.Xaml.Automation.Peers.AutomationHeadingLevel.Level2);
        var separator = new Border
        {
            Height = 1,
            Background = SectionSeparatorBrush()
        };
        _sectionSeparators.Add(separator);
        var section = new StackPanel
        {
            Spacing = 8,
            Margin = new Thickness(0, isSubsection ? 12 : 24, 0, 0),
            Children = { text, separator }
        };
        return section;
    }

    private TextBlock DescriptionText(
        string key,
        double? fontSize = null,
        Windows.UI.Text.FontWeight? fontWeight = null,
        TextWrapping wrapping = TextWrapping.NoWrap)
    {
        return TrackDescriptionText(LocalizedText(key, fontSize, fontWeight, DescriptionBrush(), wrapping));
    }

    private TextBlock LocalizedText(
        string key,
        double? fontSize = null,
        Windows.UI.Text.FontWeight? fontWeight = null,
        Brush? foreground = null,
        TextWrapping wrapping = TextWrapping.NoWrap)
    {
        var textBlock = new TextBlock
        {
            Text = _runtime.Translate(key),
            TextWrapping = wrapping
        };
        if (fontSize is not null)
        {
            textBlock.FontSize = fontSize.Value;
        }

        if (fontWeight is not null)
        {
            textBlock.FontWeight = fontWeight.Value;
        }

        if (foreground is not null)
        {
            textBlock.Foreground = foreground;
        }

        _localizedTextBlocks.Add((textBlock, key));
        return textBlock;
    }

    private TextBlock TrackDescriptionText(TextBlock textBlock)
    {
        _descriptionTextBlocks.Add(textBlock);
        return textBlock;
    }

    private void TrackDescriptionText(params TextBlock[] textBlocks)
    {
        foreach (var textBlock in textBlocks)
        {
            _descriptionTextBlocks.Add(textBlock);
        }
    }

    private UIElement IconCircle(string glyph) => new Border
    {
        Width = 30,
        Height = 30,
        CornerRadius = new CornerRadius(15),
        Background = AccentBrush(28),
        Child = new FontIcon
        {
            Glyph = glyph,
            FontFamily = new FontFamily("Segoe Fluent Icons"),
            FontSize = 15,
            Foreground = AccentBrush(220)
        }
    };

    private void SizeWindow()
    {
        _hwnd = WindowNative.GetWindowHandle(this);
        var windowId = Win32Interop.GetWindowIdFromWindow(_hwnd);
        _appWindow = Microsoft.UI.Windowing.AppWindow.GetFromWindowId(windowId);
        _appWindow.Resize(ScaleToPhysicalPixels(InitialWindowWidth, InitialWindowHeight));
        ApplyWindowIcon();
        _originalWndProc = NativeMethods.SetWindowLongPtr(
            _hwnd,
            NativeMethods.GwlWndproc,
            Marshal.GetFunctionPointerForDelegate(_windowProc));
    }

    private void RestoreWindowProc()
    {
        if (_hwnd == IntPtr.Zero || _originalWndProc == IntPtr.Zero)
        {
            return;
        }

        NativeMethods.SetWindowLongPtr(_hwnd, NativeMethods.GwlWndproc, _originalWndProc);
        _originalWndProc = IntPtr.Zero;
    }

    private SizeInt32 ScaleToPhysicalPixels(int width, int height)
    {
        var dpi = _hwnd == IntPtr.Zero ? DefaultDpi : NativeMethods.GetDpiForWindow(_hwnd);
        var scale = dpi == 0 ? 1.0 : dpi / (double)DefaultDpi;
        return new SizeInt32(
            Math.Max(1, (int)Math.Round(width * scale)),
            Math.Max(1, (int)Math.Round(height * scale)));
    }

    private void ApplyWindowIcon()
    {
        var iconPath = AppAssets.GetAppIconPath(_runtime.EffectiveTheme);
        if (_appWindow is not null && File.Exists(iconPath))
        {
            _appWindow.SetIcon(iconPath);
        }
    }

    private IntPtr WindowProc(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam)
    {
        if (msg == NativeMethods.WmClose && !_runtime.IsExiting)
        {
            _appWindow?.Hide();
            _hiddenToTray = true;
            return IntPtr.Zero;
        }

        return NativeMethods.CallWindowProc(_originalWndProc, hWnd, msg, wParam, lParam);
    }

    private void ApplyTitleBarTheme()
    {
        var hwnd = WindowNative.GetWindowHandle(this);
        if (hwnd == IntPtr.Zero)
        {
            return;
        }

        if (_runtime.IsHighContrast)
        {
            var defaultColor = unchecked((int)0xFFFFFFFF);
            _ = DwmSetWindowAttribute(hwnd, 35, ref defaultColor, sizeof(int));
            _ = DwmSetWindowAttribute(hwnd, 36, ref defaultColor, sizeof(int));
            return;
        }

        var dark = IsDark;
        var darkMode = dark ? 1 : 0;
        _ = DwmSetWindowAttribute(hwnd, 20, ref darkMode, sizeof(int));

        var captionColor = ColorRef(dark ? "#171717" : "#F7F7F7");
        var textColor = ColorRef(dark ? "#F3F3F3" : "#1F1F1F");
        _ = DwmSetWindowAttribute(hwnd, 35, ref captionColor, sizeof(int));
        _ = DwmSetWindowAttribute(hwnd, 36, ref textColor, sizeof(int));
    }

    private Brush CardBackground() => _runtime.IsHighContrast
        ? SystemThemeColors.Resolve(
            "SystemColorWindowColorBrush",
            UIColorType.Background,
            ThemeColor.Opaque(0, 0, 0)).ToBrush()
        : Brush(IsDark ? "#2B2B2B" : "#FFFFFF");

    private Brush CardBorderBrush() => HighContrastForegroundOr(
        IsDark ? "#3F3F3F" : "#E5E5E5");

    private Brush RowSeparatorBrush() => HighContrastForegroundOr(
        IsDark ? "#3F3F3F" : "#EAECF0");

    private Brush SectionSeparatorBrush() => HighContrastForegroundOr(
        IsDark ? "#606060" : "#C5CAD1");

    private Brush DescriptionBrush() => HighContrastForegroundOr(
        IsDark ? "#D0D5DD" : "#344054");

    private Brush ErrorBrush() => HighContrastForegroundOr("#CD3131");

    private Brush WarningBrush() => HighContrastForegroundOr(IsDark ? "#FFD86B" : "#9A6700");

    private Brush HighContrastForegroundOr(string fallback) => _runtime.IsHighContrast
        ? SystemThemeColors.Resolve(
            "SystemColorWindowTextColorBrush",
            UIColorType.Foreground,
            ThemeColor.Opaque(255, 255, 255)).ToBrush()
        : Brush(fallback);

    private static SolidColorBrush AccentBrush(byte alpha)
    {
        if (!SystemThemeColors.IsHighContrast)
        {
            return new SolidColorBrush(ColorHelper.FromArgb(alpha, 0, 120, 212));
        }

        return alpha < 128
            ? SystemThemeColors.Resolve(
                "SystemColorHighlightColorBrush",
                UIColorType.Accent,
                ThemeColor.Opaque(0, 120, 215)).ToBrush()
            : SystemThemeColors.Resolve(
                "SystemColorHighlightTextColorBrush",
                UIColorType.Foreground,
                ThemeColor.Opaque(255, 255, 255)).ToBrush();
    }

    private static SolidColorBrush Brush(string color)
    {
        if (color.Length == 9)
        {
            return new SolidColorBrush(Microsoft.UI.ColorHelper.FromArgb(
                Convert.ToByte(color.Substring(1, 2), 16),
                Convert.ToByte(color.Substring(3, 2), 16),
                Convert.ToByte(color.Substring(5, 2), 16),
                Convert.ToByte(color.Substring(7, 2), 16)));
        }

        return new SolidColorBrush(Microsoft.UI.ColorHelper.FromArgb(
            255,
            Convert.ToByte(color.Substring(1, 2), 16),
            Convert.ToByte(color.Substring(3, 2), 16),
            Convert.ToByte(color.Substring(5, 2), 16)));
    }

    private static int ColorRef(string color)
    {
        var r = Convert.ToByte(color.Substring(1, 2), 16);
        var g = Convert.ToByte(color.Substring(3, 2), 16);
        var b = Convert.ToByte(color.Substring(5, 2), 16);
        return r | (g << 8) | (b << 16);
    }

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int attributeValue, int attributeSize);

    private static TextBlock Header(double size = 28) => new() { FontSize = size, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold };

    private static TextBlock Description() => new() { Foreground = Brush("#344054"), TextWrapping = TextWrapping.Wrap };

    private static StackPanel FlatSettingsPage() => new()
    {
        Spacing = 0,
        MaxWidth = SettingsPageMaxWidth,
        HorizontalAlignment = HorizontalAlignment.Left
    };

    private static StackPanel SettingsPage() => new()
    {
        Spacing = 18,
        MaxWidth = SettingsPageMaxWidth,
        HorizontalAlignment = HorizontalAlignment.Left
    };

    private static ToggleSwitch CompactToggle() => new()
    {
        Width = 44,
        MinWidth = 44,
        OnContent = string.Empty,
        OffContent = string.Empty
    };

    private void RefreshAppLogoImage()
    {
        var path = AppAssets.GetAppImagePath(_runtime.EffectiveTheme);
        var source = File.Exists(path) ? new BitmapImage(new Uri(path)) : null;
        _appLogoImage.Source = source;
        _aboutLogoImage.Source = source;
    }

    private static void SetComboSelection(ComboBox comboBox, string tag, bool refreshSelectionBox = false)
    {
        foreach (ComboBoxItem item in comboBox.Items)
        {
            if (Equals(item.Tag, tag))
            {
                if (refreshSelectionBox && ReferenceEquals(comboBox.SelectedItem, item))
                {
                    comboBox.SelectedItem = null;
                }

                comboBox.SelectedItem = item;
                return;
            }
        }
    }

    private static void SetComboBoxText(ComboBox comboBox, string tag, string content)
    {
        foreach (ComboBoxItem item in comboBox.Items)
        {
            if (Equals(item.Tag, tag))
            {
                item.Content = content;
                return;
            }
        }
    }

    private void EnsureHotkeyComboItem(string hotkey)
    {
        foreach (ComboBoxItem item in _hotkeyBox.Items)
        {
            if (Equals(item.Tag, hotkey))
            {
                item.Content = hotkey;
                return;
            }
        }

        _hotkeyBox.Items.Add(new ComboBoxItem { Content = hotkey, Tag = hotkey });
    }

    private void EnsureHistoryLimitComboItem(int count)
    {
        var tag = count.ToString();
        foreach (ComboBoxItem item in _maxHistoryItemsBox.Items)
        {
            if (Equals(item.Tag, tag))
            {
                item.Content = tag;
                return;
            }
        }

        _maxHistoryItemsBox.Items.Add(new ComboBoxItem { Content = tag, Tag = tag });
    }

    private static string CreateSnippetName(string text)
    {
        var normalized = string.Join(" ", text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        return normalized.Length <= 32 ? normalized : normalized[..32];
    }
}

public sealed record HistoryItemViewModel(
    string Id,
    string Preview,
    string FormatSummary,
    DateTimeOffset CapturedAt,
    string CapturedAtText,
    bool IsImage = false,
    byte[]? ThumbnailImageBytes = null,
    string IconGlyph = "\uE8D2")
{
    public bool HasPreviewImage => ThumbnailImageBytes is { Length: > 0 };

    public override string ToString() => $"{Preview}  {FormatSummary}  {CapturedAtText}";
}

public sealed record SnippetItemViewModel(string Folder, string Name, string DisplayName)
{
    public static SnippetItemViewModel FromSnippet(Snippet snippet)
    {
        return new SnippetItemViewModel(snippet.Folder, snippet.Name, snippet.DisplayName);
    }

    public override string ToString() => DisplayName;
}

public sealed class HandCursorGrid : Grid
{
    public HandCursorGrid()
    {
        ProtectedCursor = InputSystemCursor.Create(InputSystemCursorShape.Hand);
    }
}
