using Clipton.Core;
using Microsoft.UI;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;
using System.Globalization;
using System.Runtime.InteropServices;
using Windows.Foundation;
using Windows.Graphics;
using Windows.Storage.Streams;
using Windows.System;
using Windows.UI;
using WinRT.Interop;

namespace Clipton.WinUI;

internal sealed class RichQuickMenuWindow : Window, IQuickMenuHostWindow
{
    private const int DefaultSearchDebounceMilliseconds = 150;
    private const int FastSearchDebounceMilliseconds = 70;
    private const int FastSearchDurationMilliseconds = 90;
    private const int FastSearchesBeforeShortDebounce = 2;
    private enum HeaderFilter
    {
        All,
        Pinned,
        Text,
        Image
    }

    private const int ScreenEdgePadding = 8;
    private const int MenuWidth = 392;
    private const int PreviewWidth = 320;
    private const int PreviewHeight = 338;
    private const int WindowHeight = 526;
    private const int WindowGap = 10;
    private const int DwmwaNcRenderingPolicy = 2;
    private const int DwmwaBorderColor = 34;
    private const int DwmncrpDisabled = 1;
    private const int DwmwaColorNone = unchecked((int)0xFFFFFFFE);
    private const int GwlStyle = -16;
    private const int VkPageUp = 0x21;
    private const int VkPageDown = 0x22;
    private const int VkEnd = 0x23;
    private const int VkHome = 0x24;
    private const long WsCaption = 0x00C00000L;
    private const long WsThickFrame = 0x00040000L;
    private const long WsBorder = 0x00800000L;
    private const long WsDlgFrame = 0x00400000L;
    private const uint SwpNoSize = 0x0001;
    private const uint SwpNoMove = 0x0002;
    private const uint SwpNoZOrder = 0x0004;
    private const uint SwpNoActivate = 0x0010;
    private const uint SwpFrameChanged = 0x0020;
    private static readonly NativeMethods.LowLevelKeyboardProc s_keyboardProc = OnStaticKeyboardHook;
    private static IntPtr s_keyboardHook;
    private static RichQuickMenuWindow? s_activeWindow;
    private readonly string _title;
    private readonly string _searchPlaceholder;
    private readonly RichQuickMenuPalette _palette;
    private readonly QuickMenuShortcutSettings _shortcuts;
    private readonly Action _openHistory;
    private readonly string _showAllHistoryText;
    private readonly string _previewImageText;
    private readonly string _pasteOptionsText;
    private readonly string _pasteOptionsButtonNameFormat;
    private readonly string _pasteOptionsHelpText;
    private readonly string _copyFeedbackText;
    private readonly string _cutFeedbackText;
    private readonly string _pinnedText;
    private readonly string _textFilterText;
    private readonly string _backText;
    private readonly string _closeText;
    private readonly string _pasteText;
    private readonly string _plainText;
    private readonly string _folderLoadingText;
    private readonly string _folderLoadingFormat;
    private readonly string _relativeTimeJustNow;
    private readonly string _relativeTimeSecondsAgoFormat;
    private readonly string _relativeTimeMinutesAgoFormat;
    private readonly string _relativeTimeHoursAgoFormat;
    private readonly CultureInfo _culture;
    private readonly Grid _root = new();
    private readonly Border _menuCard = new();
    private readonly StackPanel _itemHost = new() { Spacing = 0 };
    private Button? _pasteSelectedButton;
    private readonly TextBox _searchBox = new();
    private readonly Dictionary<HeaderFilter, ToggleButton> _filterButtons = [];
    private readonly Border _previewCard = new();
    private readonly Image _previewImage = new() { Stretch = Stretch.UniformToFill };
    private readonly TextBlock _previewMetaText;
    private readonly Border _feedbackPill = new();
    private readonly TextBlock _feedbackText;
    private readonly Border _loadingOverlay = new();
    private readonly ProgressRing _loadingRing = new() { Width = 22, Height = 22, IsActive = false };
    private readonly TextBlock _loadingText;
    private readonly DispatcherTimer _feedbackTimer = new() { Interval = TimeSpan.FromMilliseconds(900) };
    private readonly Stack<(IReadOnlyList<QuickMenuItem> Items, int SelectedIndex, HeaderFilter Filter)> _navigationStack = new();
    private IReadOnlyList<QuickMenuItem> _items = [];
    private readonly List<QuickMenuItem> _visibleItems = [];
    private readonly List<Button> _itemCards = [];
    private ScrollViewer? _scrollViewer;
    private Button? _backButton;
    private Button? _searchButton;
    private readonly TextBlock _shortcutHint = new();
    private readonly string _shortcutHintFormat;
    private int _selectedIndex;
    private int _lastStyledSelectedIndex = -1;
    private HeaderFilter _activeFilter = HeaderFilter.All;
    private AppWindow? _appWindow;
    private IntPtr _hwnd;
    private Window? _previewWindow;
    private AppWindow? _previewAppWindow;
    private IntPtr _previewHwnd;
    private NativeMethods.Point _anchorPoint;
    private NativeMethods.Point _lastHoverCursorPosition;
    private NativeMethods.Point _dragStartCursor;
    private PointInt32 _dragStartWindowPosition;
    private bool _hasAnchorPoint;
    private readonly RichQuickMenuPresentation _presentation = new();
    private bool _preparedInactive;
    private bool _dragging;
    private bool _previewVisible;
    private bool _folderLoading;
    private bool _searchBoxFocused;
    private bool _searchBoxComposing;
    private bool _startInSearchMode;
    private bool _showCapturedAt;
    private QuickMenuPasteOption? _focusedPasteOption;
    private MenuFlyout? _pasteOptionsFlyout;
    private FrameworkElement? _pasteOptionsAnchor;
    private IReadOnlyList<QuickMenuItem> _rootItemsForSearch = [];
    private QuickMenuItem[]? _searchResults;
    private Task<QuickMenuItem[]>? _searchSourceTask;
    private readonly Func<string, CancellationToken, IReadOnlyList<QuickMenuItem>>? _searchProvider;
    private CancellationTokenSource? _searchCancellation;
    private CancellationTokenSource? _searchDebounceCancellation;
    private long _searchVersion;
    private int _consecutiveFastSearches;
    private long _previewRequestId;
    private long _focusRequestId;
    private long _folderLoadRequestId;

    public RichQuickMenuWindow(
        string title,
        IReadOnlyList<QuickMenuItem> items,
        string theme,
        QuickMenuShortcutSettings shortcuts,
        Action openHistory,
        string showAllHistoryText,
        string previewImageText,
        string pasteOptionsText,
        string pasteOptionsButtonNameFormat,
        string pasteOptionsHelpText,
        string copyFeedbackText,
        string cutFeedbackText,
        string searchPlaceholder,
        string pinnedText,
        string textFilterText,
        string backText,
        string closeText,
        string pasteText,
        string plainText,
        string folderLoadingText,
        string folderLoadingFormat,
        string relativeTimeJustNow,
        string relativeTimeSecondsAgoFormat,
        string relativeTimeMinutesAgoFormat,
        string relativeTimeHoursAgoFormat,
        CultureInfo culture,
        bool showCapturedAt,
        bool startInSearchMode = false,
        Func<string, CancellationToken, IReadOnlyList<QuickMenuItem>>? searchProvider = null,
        string shortcutHintFormat = "Search {0} · Paste Enter")
    {
        _title = title;
        _items = items;
        _rootItemsForSearch = items;
        _searchPlaceholder = searchPlaceholder;
        _shortcutHintFormat = shortcutHintFormat;
        _startInSearchMode = startInSearchMode;
        _searchProvider = searchProvider;
        _palette = RichQuickMenuPalette.ForTheme(theme);
        _shortcuts = shortcuts;
        _openHistory = openHistory;
        _showAllHistoryText = showAllHistoryText;
        _previewImageText = previewImageText;
        _pasteOptionsText = pasteOptionsText;
        _pasteOptionsButtonNameFormat = pasteOptionsButtonNameFormat;
        _pasteOptionsHelpText = pasteOptionsHelpText;
        _copyFeedbackText = copyFeedbackText;
        _cutFeedbackText = cutFeedbackText;
        _pinnedText = pinnedText;
        _textFilterText = textFilterText;
        _backText = backText;
        _closeText = closeText;
        _pasteText = pasteText;
        _plainText = plainText;
        _folderLoadingText = folderLoadingText;
        _folderLoadingFormat = folderLoadingFormat;
        _relativeTimeJustNow = relativeTimeJustNow;
        _relativeTimeSecondsAgoFormat = relativeTimeSecondsAgoFormat;
        _relativeTimeMinutesAgoFormat = relativeTimeMinutesAgoFormat;
        _relativeTimeHoursAgoFormat = relativeTimeHoursAgoFormat;
        _culture = culture;
        _showCapturedAt = showCapturedAt;
        _previewMetaText = Text(12, 0.76);
        _feedbackText = Text(12, 0.94);
        _feedbackText.Foreground = Brush(_palette.FeedbackForeground);
        _loadingText = Text(string.Empty, 13, 0.92, Microsoft.UI.Text.FontWeights.SemiBold);

        Closed += (_, _) =>
        {
            CancelSearch();
            CancelSearchDebounce();
            _presentation.Reset(isActive: false);
            _searchVersion++;
            UninstallKeyboardHook();
            ClosePreviewWindow();
        };
        InitializeWindow();
        BuildContent();
        RebuildItems();
        _feedbackTimer.Tick += (_, _) =>
        {
            _feedbackTimer.Stop();
            _feedbackPill.Visibility = Visibility.Collapsed;
        };
    }

    public event EventHandler? Dismissed;

    public string DisplayMode => "rich";

    public bool IsDismissed => !_presentation.IsActive;

    internal void MarkPreparedInactive()
    {
        _preparedInactive = true;
        _presentation.Reset(isActive: false);
    }

    public void FocusMenu()
    {
        if (IsDismissed)
        {
            return;
        }

        InstallKeyboardHook();
        PositionNearCursor(resetAnchor: true);
        if (_startInSearchMode)
        {
            _startInSearchMode = false;
            ShowSearch();
        }

        FocusMenuNow();
        QueueFocusRetry();
    }

    public void ReopenWithSearch(IReadOnlyList<QuickMenuItem> items)
    {
        _startInSearchMode = true;
        Reopen(items);
    }

    public void Reopen(IReadOnlyList<QuickMenuItem> items)
    {
        CancelSearch();
        CancelSearchDebounce();
        _preparedInactive = false;
        _presentation.Reset(isActive: true);
        _items = items;
        _rootItemsForSearch = items;
        _selectedIndex = 0;
        _activeFilter = HeaderFilter.All;
        _navigationStack.Clear();
        _hasAnchorPoint = false;
        _searchVersion++;
        _searchResults = null;
        _searchSourceTask = null;
        _searchBox.Visibility = Visibility.Collapsed;
        if (_searchBox.Text.Length > 0)
        {
            _searchBox.Text = string.Empty;
        }

        RebuildItems();
        FocusMenu();
    }

    public void RefreshItems(IReadOnlyList<QuickMenuItem> items)
    {
        if (IsDismissed)
        {
            return;
        }

        _items = items;
        _rootItemsForSearch = items;
        if (_navigationStack.Count > 0 || _searchBox.Visibility == Visibility.Visible)
        {
            CancelSearch();
            _searchVersion++;
            _searchResults = null;
            _searchSourceTask = null;
            if (_searchBox.Visibility == Visibility.Visible) ScheduleSearchUpdate();
            return;
        }

        _selectedIndex = Math.Min(_selectedIndex, Math.Max(0, items.Count - 1));
        RebuildItems();
        QueueFocusRetry();
    }

    public void UpdateDisplayOptions(bool showCapturedAt, bool showShortcutHints)
    {
        _shortcutHint.Visibility = showShortcutHints ? Visibility.Visible : Visibility.Collapsed;
        if (_showCapturedAt == showCapturedAt)
        {
            return;
        }

        _showCapturedAt = showCapturedAt;
        if (!IsDismissed)
        {
            RebuildItems();
            QueueFocusRetry();
        }
    }

    public void Dismiss() => TryDismiss(out _);

    private bool TryDismiss(out long dismissalVersion)
    {
        if (!_presentation.TryDismiss(out dismissalVersion))
        {
            return false;
        }

        CancelSearch();
        CancelSearchDebounce();
        _searchVersion++;
        _searchBoxComposing = false;
        _feedbackTimer.Stop();
        HideFolderLoading();
        UninstallKeyboardHook();
        _focusedPasteOption = null;
        _pasteOptionsFlyout?.Hide();
        var version = dismissalVersion;
        DispatcherQueue.TryEnqueue(() =>
        {
            if (!_presentation.IsCurrentDismissal(version))
            {
                // Reopened or closed before the cleanup ran.
                return;
            }

            ClosePreviewWindow();
            _appWindow?.Hide();
            Dismissed?.Invoke(this, EventArgs.Empty);
        });
        return true;
    }

    private void InitializeWindow()
    {
        ExtendsContentIntoTitleBar = true;
        Content = _root;
        _root.IsTabStop = true;
        _root.RequestedTheme = _palette.RequestedTheme;
        _root.KeyDown += OnKeyDown;
        _root.Loaded += (_, _) =>
        {
            if (!_preparedInactive && !IsDismissed)
            {
                FocusMenuNow();
                QueueFocusRetry();
            }
        };
        var escapeAccelerator = new KeyboardAccelerator { Key = VirtualKey.Escape };
        escapeAccelerator.Invoked += (_, args) =>
        {
            if (_searchBoxFocused)
            {
                return;
            }

            args.Handled = true;
            Dismiss();
        };
        _root.KeyboardAccelerators.Add(escapeAccelerator);
        _root.Background = Brush(_palette.RootBackground);
        _hwnd = WindowNative.GetWindowHandle(this);
        var windowId = Win32Interop.GetWindowIdFromWindow(_hwnd);
        _appWindow = AppWindow.GetFromWindowId(windowId);
        ConfigureWindowStyle();
        if (_appWindow.Presenter is OverlappedPresenter presenter)
        {
            presenter.IsResizable = false;
            presenter.IsMaximizable = false;
            presenter.IsMinimizable = false;
            presenter.SetBorderAndTitleBar(false, false);
        }

        var menuSize = WindowDpi.ToPhysicalSize(_hwnd, MenuWidth, WindowHeight);
        _appWindow.Resize(menuSize);
        ApplyWindowRegion(_hwnd, menuSize.Width, menuSize.Height);
        DisableDwmBorder(_hwnd);
    }

    private void BuildContent()
    {
        _root.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(MenuWidth) });
        _root.Padding = new Thickness(0);

        _menuCard.Width = MenuWidth;
        _menuCard.Height = WindowHeight;
        _menuCard.CornerRadius = new CornerRadius(9);
        _menuCard.BorderThickness = new Thickness(0);
        _menuCard.Background = Brush(_palette.MenuBackground);
        _menuCard.Padding = new Thickness(10);
        _menuCard.Child = BuildMenuPanel();
        _root.Children.Add(_menuCard);

        _loadingRing.Foreground = Brush(_palette.LoadingRingForeground);
        var loadingPanel = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 10,
            VerticalAlignment = VerticalAlignment.Center,
            HorizontalAlignment = HorizontalAlignment.Center
        };
        loadingPanel.Children.Add(_loadingRing);
        loadingPanel.Children.Add(_loadingText);
        _loadingOverlay.Width = MenuWidth;
        _loadingOverlay.Height = WindowHeight;
        _loadingOverlay.Background = Brush(_palette.LoadingOverlayBackground);
        _loadingOverlay.CornerRadius = new CornerRadius(9);
        _loadingOverlay.Visibility = Visibility.Collapsed;
        _loadingOverlay.IsHitTestVisible = true;
        _loadingOverlay.Child = new Border
        {
            Background = Brush(_palette.LoadingPanelBackground),
            BorderBrush = Brush(_palette.LoadingPanelBorder),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(7),
            Padding = new Thickness(18, 13, 18, 13),
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            Child = loadingPanel
        };
        _root.Children.Add(_loadingOverlay);
    }

    private void EnsurePreviewWindow()
    {
        if (_previewWindow is not null)
        {
            return;
        }

        _previewWindow = new Window { ExtendsContentIntoTitleBar = true };
        _previewWindow.Closed += (_, _) =>
        {
            _previewWindow = null;
            _previewAppWindow = null;
            _previewHwnd = IntPtr.Zero;
        };
        _previewCard.Width = PreviewWidth;
        _previewCard.Height = PreviewHeight;
        _previewCard.CornerRadius = new CornerRadius(9);
        _previewCard.BorderThickness = new Thickness(0);
        _previewCard.Background = Brush(_palette.PreviewCardBackground);
        _previewCard.RequestedTheme = _palette.RequestedTheme;
        _previewCard.Padding = new Thickness(10);
        _previewCard.Visibility = Visibility.Collapsed;
        _previewCard.VerticalAlignment = VerticalAlignment.Center;
        _previewCard.IsTabStop = true;
        if (_previewCard.Child is null)
        {
            // The card survives closing its window. Its image and labels are
            // already parented after the first show, so reuse that visual tree.
            _previewCard.KeyDown += OnKeyDown;
            _previewCard.Child = BuildPreviewPanel();
            var escapeAccelerator = new KeyboardAccelerator { Key = VirtualKey.Escape };
            escapeAccelerator.Invoked += (_, args) =>
            {
                args.Handled = true;
                Dismiss();
            };
            _previewCard.KeyboardAccelerators.Add(escapeAccelerator);
        }
        _previewWindow.Content = _previewCard;

        _previewHwnd = WindowNative.GetWindowHandle(_previewWindow);
        var windowId = Win32Interop.GetWindowIdFromWindow(_previewHwnd);
        _previewAppWindow = AppWindow.GetFromWindowId(windowId);
        ConfigureToolWindowStyle(_previewHwnd);
        if (_previewAppWindow.Presenter is OverlappedPresenter presenter)
        {
            presenter.IsResizable = false;
            presenter.IsMaximizable = false;
            presenter.IsMinimizable = false;
            presenter.SetBorderAndTitleBar(false, false);
        }

        var previewSize = WindowDpi.ToPhysicalSize(_previewHwnd, PreviewWidth, PreviewHeight);
        _previewAppWindow.Resize(previewSize);
        ApplyWindowRegion(_previewHwnd, previewSize.Width, previewSize.Height);
        DisableDwmBorder(_previewHwnd);

    }

    private void ClosePreviewWindow()
    {
        if (_previewWindow is not { } window)
        {
            _previewAppWindow = null;
            _previewHwnd = IntPtr.Zero;
            return;
        }

        _previewWindow = null;
        _previewAppWindow = null;
        _previewHwnd = IntPtr.Zero;
        window.Content = null;
        window.Close();
    }

    private UIElement BuildMenuPanel()
    {
        var panel = new Grid();
        panel.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        panel.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        panel.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        panel.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        var toolbar = new Grid
        {
            Height = 38,
            Margin = new Thickness(0, 0, 0, 6),
            Background = new SolidColorBrush(Colors.Transparent)
        };
        toolbar.PointerPressed += OnHeaderPointerPressed;
        toolbar.PointerMoved += OnHeaderPointerMoved;
        toolbar.PointerReleased += OnHeaderPointerReleased;
        toolbar.PointerCanceled += OnHeaderPointerReleased;
        toolbar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        toolbar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        toolbar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        toolbar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        toolbar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        toolbar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        toolbar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        AddToolbarButton(toolbar, 0, "\uE8C8", _title, HeaderFilter.All);
        AddToolbarButton(toolbar, 1, "\uE718", _pinnedText, HeaderFilter.Pinned);
        AddToolbarButton(toolbar, 2, "\uE8D2", _textFilterText, HeaderFilter.Text);
        AddToolbarButton(toolbar, 3, "\uEB9F", _previewImageText, HeaderFilter.Image);
        _searchButton = IconButton("\uE721", _searchPlaceholder);
        AutomationProperties.SetAutomationId(_searchButton, "RichQuickMenuSearchButton");
        _searchButton.Margin = new Thickness(2, 0, 8, 0);
        _searchButton.Click += (_, _) => ToggleSearch();
        UpdateToolbarButton(_searchButton, selected: false);
        Grid.SetColumn(_searchButton, 4);
        toolbar.Children.Add(_searchButton);
        _backButton = IconButton("\uE72B", _backText);
        AutomationProperties.SetAutomationId(_backButton, "RichQuickMenuBackButton");
        _backButton.Margin = new Thickness(2, 0, 8, 0);
        _backButton.HorizontalAlignment = HorizontalAlignment.Right;
        _backButton.Click += (_, _) => NavigateBack();
        Grid.SetColumn(_backButton, 5);
        toolbar.Children.Add(_backButton);
        AddToolbarButton(toolbar, 6, "\uE711", _closeText, selected: false, Dismiss, "RichQuickMenuCloseButton");
        panel.Children.Add(toolbar);

        _searchBox.PlaceholderText = _searchPlaceholder;
        _searchBox.Height = 34;
        _searchBox.Margin = new Thickness(0, 0, 0, 8);
        _searchBox.VerticalContentAlignment = VerticalAlignment.Center;
        _searchBox.Visibility = Visibility.Collapsed;
        _searchBox.GotFocus += (_, _) => _searchBoxFocused = true;
        _searchBox.LostFocus += (_, _) => _searchBoxFocused = false;
        _searchBox.TextCompositionStarted += (_, _) =>
        {
            _searchBoxComposing = true;
            _searchVersion++;
            CancelSearch();
            CancelSearchDebounce();
        };
        _searchBox.TextCompositionEnded += (_, _) =>
        {
            _searchBoxComposing = false;
            ScheduleSearchUpdate();
        };
        _searchBox.TextChanged += (_, _) => ScheduleSearchUpdate();
        _searchBox.KeyDown += OnSearchBoxKeyDown;
        AutomationProperties.SetAutomationId(_searchBox, "RichQuickMenuSearchBox");
        AutomationProperties.SetName(_searchBox, _searchPlaceholder);
        Grid.SetRow(_searchBox, 1);
        panel.Children.Add(_searchBox);

        _scrollViewer = new ScrollViewer
        {
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            Content = _itemHost
        };
        Grid.SetRow(_scrollViewer, 2);
        panel.Children.Add(_scrollViewer);

        var allHistoryButton = new Button
        {
            Content = _showAllHistoryText,
            Height = 36,
            HorizontalAlignment = HorizontalAlignment.Stretch,
            Margin = new Thickness(0),
            Background = Brush(_palette.AllHistoryBackground),
            BorderBrush = Brush(_palette.AllHistoryBorder),
            Foreground = Brush(_palette.AllHistoryForeground)
        };
        AutomationProperties.SetAutomationId(allHistoryButton, "RichQuickMenuShowAllHistoryButton");
        AutomationProperties.SetName(allHistoryButton, _showAllHistoryText);
        allHistoryButton.Click += (_, _) =>
        {
            Dismiss();
            _openHistory();
        };
        _shortcutHint.Text = string.Format(_shortcutHintFormat, _shortcuts.Search);
        _shortcutHint.FontSize = 12;
        _shortcutHint.Foreground = Brush(_palette.AllHistoryForeground);
        _shortcutHint.TextWrapping = TextWrapping.Wrap;
        _shortcutHint.Margin = new Thickness(4, 4, 4, 0);
        var footerActions = new Grid { ColumnSpacing = 6, Margin = new Thickness(0, 6, 0, 0) };
        footerActions.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        footerActions.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.45, GridUnitType.Star) });
        _pasteSelectedButton = new Button
        {
            Content = _pasteText,
            Height = 36,
            HorizontalAlignment = HorizontalAlignment.Stretch,
            IsEnabled = false
        };
        if (Application.Current.Resources["AccentButtonStyle"] is Style pasteStyle) _pasteSelectedButton.Style = pasteStyle;
        AutomationProperties.SetName(_pasteSelectedButton, _pasteText);
        AutomationProperties.SetAutomationId(_pasteSelectedButton, "RichQuickMenuPasteSelectedButton");
        _pasteSelectedButton.Click += (_, _) => InvokeSelected();
        footerActions.Children.Add(_pasteSelectedButton);
        Grid.SetColumn(allHistoryButton, 1);
        footerActions.Children.Add(allHistoryButton);
        var footer = new StackPanel { Children = { footerActions, _shortcutHint } };
        Grid.SetRow(footer, 3);
        panel.Children.Add(footer);

        return panel;
    }

    private void ToggleSearch()
    {
        if (_searchBox.Visibility == Visibility.Visible)
        {
            HideSearch();
        }
        else
        {
            ShowSearch();
        }
    }

    private void ShowSearch()
    {
        // Warm up the flattened snapshot (folder materialization reads the
        // encrypted store) so the first keystroke filters without a long wait.
        if (_searchProvider is null) _searchSourceTask ??= CreateSearchSourceTask(_rootItemsForSearch);
        _searchBox.Visibility = Visibility.Visible;
        if (_searchButton is not null)
        {
            UpdateToolbarButton(_searchButton, selected: true);
        }

        _searchBox.Focus(FocusState.Programmatic);
        _searchBox.Select(_searchBox.Text.Length, 0);
    }

    private void HideSearch()
    {
        CancelSearch();
        CancelSearchDebounce();
        _searchVersion++;
        _searchBoxComposing = false;
        _searchBox.Visibility = Visibility.Collapsed;
        if (_searchButton is not null)
        {
            UpdateToolbarButton(_searchButton, selected: false);
        }
        if (_searchBox.Text.Length > 0)
        {
            _searchBox.Text = string.Empty;
        }

        if (_searchResults is not null)
        {
            _searchResults = null;
            _selectedIndex = 0;
            RebuildItems();
        }

        _root.Focus(FocusState.Programmatic);
    }

    private void OnSearchBoxKeyDown(object sender, KeyRoutedEventArgs args)
    {
        if (IsDismissed)
        {
            return;
        }

        // The IME owns Enter, Escape, Space, and the arrow keys while it is
        // composing or selecting a conversion candidate.
        if (_searchBoxComposing)
        {
            return;
        }

        static bool IsDown(VirtualKey virtualKey) => Microsoft.UI.Input.InputKeyboardSource
            .GetKeyStateForCurrentThread(virtualKey)
            .HasFlag(Windows.UI.Core.CoreVirtualKeyStates.Down);

        var ctrl = IsDown(VirtualKey.Control);
        var hasNonCtrlShortcutModifier = IsDown(VirtualKey.Shift)
            || IsDown(VirtualKey.Menu)
            || IsDown(VirtualKey.LeftWindows)
            || IsDown(VirtualKey.RightWindows);
        if (ctrl && MatchesShortcut(_shortcuts.Search, args.Key, ctrl, hasNonCtrlShortcutModifier))
        {
            args.Handled = true;
            HideSearch();
            return;
        }

        switch (args.Key)
        {
            case VirtualKey.Down:
                args.Handled = true;
                MoveSelection(1);
                break;
            case VirtualKey.Up:
                args.Handled = true;
                MoveSelection(-1);
                break;
            case VirtualKey.PageDown:
                args.Handled = true;
                MoveSelection(5);
                break;
            case VirtualKey.PageUp:
                args.Handled = true;
                MoveSelection(-5);
                break;
            case VirtualKey.Enter:
                args.Handled = true;
                InvokeSelected();
                break;
            case VirtualKey.Escape:
                args.Handled = true;
                HandleSearchEscape();
                break;
        }
    }

    private void HandleSearchEscape()
    {
        if (_searchBox.Text.Length > 0)
        {
            _searchBox.Text = string.Empty;
            return;
        }

        HideSearch();
    }

    private void ScheduleSearchUpdate()
    {
        CancelSearch();
        if (IsDismissed || _searchBox.Visibility != Visibility.Visible)
        {
            CancelSearchDebounce();
            return;
        }

        if (_searchBoxComposing)
        {
            CancelSearchDebounce();
            return;
        }

        CancelSearchDebounce();
        var version = ++_searchVersion;
        var cancellation = new CancellationTokenSource();
        _searchDebounceCancellation = cancellation;
        var delay = SearchDebounceInterval(_consecutiveFastSearches);
        _ = DelaySearchUpdateAsync(version, delay, cancellation.Token);
    }

    internal static TimeSpan SearchDebounceInterval(int consecutiveFastSearches) =>
        TimeSpan.FromMilliseconds(consecutiveFastSearches >= FastSearchesBeforeShortDebounce
            ? FastSearchDebounceMilliseconds
            : DefaultSearchDebounceMilliseconds);

    private async Task DelaySearchUpdateAsync(long version, TimeSpan delay, CancellationToken cancellationToken)
    {
        try
        {
            await Task.Delay(delay, cancellationToken).ConfigureAwait(false);
            DispatcherQueue.TryEnqueue(() =>
            {
                if (version == _searchVersion && !IsDismissed && !_searchBoxComposing)
                {
                    ApplySearchQuery(version);
                }
            });
        }
        catch (OperationCanceledException)
        {
        }
    }

    private void CancelSearchDebounce()
    {
        var previous = _searchDebounceCancellation;
        _searchDebounceCancellation = null;
        if (previous is null)
        {
            return;
        }

        previous.Cancel();
        previous.Dispose();
    }

    private async void ApplySearchQuery(long version)
    {
        var searchStarted = System.Diagnostics.Stopwatch.GetTimestamp();
        try
        {
            var query = _searchBox.Text.Trim();
            if (query.Length == 0)
            {
                if (_searchResults is not null)
                {
                    _searchResults = null;
                    _selectedIndex = 0;
                    RebuildItems();
                }

                return;
            }

            QuickMenuItem[] results;
            if (_searchProvider is not null)
            {
                CancelSearch();
                _searchCancellation = new CancellationTokenSource();
                var token = _searchCancellation.Token;
                results = await Task.Run(() => _searchProvider(query, token).ToArray(), token);
            }
            else
            {
                var sourceTask = _searchSourceTask ??= CreateSearchSourceTask(_rootItemsForSearch);
                var source = await sourceTask;
                results = await Task.Run(() =>
                {
                    var filter = SearchFilter.Parse(query);
                    return source.Where(item => QuickMenuWindow.MatchesSearch(filter, item)).Take(60).ToArray();
                });
            }

            if (version != _searchVersion || IsDismissed)
            {
                return;
            }

            var duration = System.Diagnostics.Stopwatch.GetElapsedTime(searchStarted).TotalMilliseconds;
            _consecutiveFastSearches = duration <= FastSearchDurationMilliseconds
                ? Math.Min(_consecutiveFastSearches + 1, FastSearchesBeforeShortDebounce)
                : 0;

            _searchResults = results;
            _selectedIndex = 0;
            RebuildItems();
            _scrollViewer?.ChangeView(null, 0, null, disableAnimation: true);
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception exception)
        {
            AppDiagnostics.Log(exception, "Rich quick menu search");
        }
    }

    private void CancelSearch()
    {
        _searchCancellation?.Cancel();
        _searchCancellation?.Dispose();
        _searchCancellation = null;
    }

    private static Task<QuickMenuItem[]> CreateSearchSourceTask(IReadOnlyList<QuickMenuItem> rootItems)
    {
        return Task.Run(() => QuickMenuWindow.FlattenSearchableItems(rootItems).ToArray());
    }

    private void OnHeaderPointerPressed(object sender, PointerRoutedEventArgs args)
    {
        if (_appWindow is null || sender is not UIElement element || IsFromButton(args.OriginalSource))
        {
            return;
        }

        var point = args.GetCurrentPoint(element);
        if (!point.Properties.IsLeftButtonPressed || !NativeMethods.GetCursorPos(out var cursor))
        {
            return;
        }

        _dragging = true;
        _dragStartCursor = cursor;
        _dragStartWindowPosition = _appWindow.Position;
        element.CapturePointer(args.Pointer);
        args.Handled = true;
    }

    private void OnHeaderPointerMoved(object sender, PointerRoutedEventArgs args)
    {
        if (!_dragging || _appWindow is null || sender is not UIElement element)
        {
            return;
        }

        var point = args.GetCurrentPoint(element);
        if (!point.Properties.IsLeftButtonPressed || !NativeMethods.GetCursorPos(out var cursor))
        {
            EndHeaderDrag(element, args);
            return;
        }

        var x = _dragStartWindowPosition.X + cursor.X - _dragStartCursor.X;
        var y = _dragStartWindowPosition.Y + cursor.Y - _dragStartCursor.Y;
        _appWindow.Move(new PointInt32(x, y));
        var menuSize = WindowDpi.ToPhysicalSize(_hwnd, MenuWidth, WindowHeight);
        ApplyWindowRegion(_hwnd, menuSize.Width, menuSize.Height);
        DisableDwmBorder(_hwnd);
        var anchorOffset = WindowDpi.ToPhysicalPixels(_hwnd, 18);
        _anchorPoint = new NativeMethods.Point { X = x + anchorOffset, Y = y + anchorOffset };
        _hasAnchorPoint = true;
        PositionPreviewWindow();
        args.Handled = true;
    }

    private void OnHeaderPointerReleased(object sender, PointerRoutedEventArgs args)
    {
        if (sender is UIElement element)
        {
            EndHeaderDrag(element, args);
        }
    }

    private void EndHeaderDrag(UIElement element, PointerRoutedEventArgs args)
    {
        if (!_dragging)
        {
            return;
        }

        _dragging = false;
        element.ReleasePointerCapture(args.Pointer);
        args.Handled = true;
    }

    private UIElement BuildPreviewPanel()
    {
        var panel = new Grid();
        panel.RowDefinitions.Add(new RowDefinition { Height = new GridLength(226) });
        panel.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        panel.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        var imageFrame = new Border
        {
            CornerRadius = new CornerRadius(5),
            Background = Brush(_palette.PreviewImageBackground),
            Clip = new RectangleGeometry { Rect = new Rect(0, 0, 298, 226) },
            Child = _previewImage
        };
        panel.Children.Add(imageFrame);

        _previewMetaText.Margin = new Thickness(0, 10, 0, 12);
        Grid.SetRow(_previewMetaText, 1);
        panel.Children.Add(_previewMetaText);

        var actions = new Grid { ColumnSpacing = 8 };
        for (var i = 0; i < 5; i++)
        {
            actions.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        }

        AddPreviewAction(actions, 0, "\uE8A7", _pasteText, InvokeSelected);
        AddPreviewAction(actions, 1, "\uE8C8", _copyFeedbackText, CopySelectedImage);
        AddPreviewAction(actions, 2, "\uE8E5", _plainText, InvokeSelectedPlainText);
        AddPreviewAction(actions, 3, "\uE74D", _cutFeedbackText, CutSelectedImage);
        AddPreviewAction(actions, 4, "\uE711", _closeText, HidePreviewOnly);
        Grid.SetRow(actions, 2);
        panel.Children.Add(actions);

        _feedbackPill.Background = Brush(_palette.FeedbackBackground);
        _feedbackPill.BorderBrush = Brush(_palette.FeedbackBorder);
        _feedbackPill.BorderThickness = new Thickness(1);
        _feedbackPill.CornerRadius = new CornerRadius(14);
        _feedbackPill.Padding = new Thickness(10, 5, 10, 5);
        _feedbackPill.HorizontalAlignment = HorizontalAlignment.Right;
        _feedbackPill.VerticalAlignment = VerticalAlignment.Bottom;
        _feedbackPill.Margin = new Thickness(0, 0, 8, 48);
        _feedbackPill.Visibility = Visibility.Collapsed;
        _feedbackPill.Child = _feedbackText;
        Grid.SetRowSpan(_feedbackPill, 3);
        panel.Children.Add(_feedbackPill);

        return panel;
    }

    private void RebuildItems()
    {
        _itemHost.Children.Clear();
        _visibleItems.Clear();
        _itemCards.Clear();
        _lastStyledSelectedIndex = -1;

        IEnumerable<QuickMenuItem> source = _searchResults ?? _items;
        foreach (var item in source.Where(item => !item.IsSeparator && MatchesFilter(item)))
        {
            _visibleItems.Add(item);
            var (host, button) = BuildItemCard(item, _visibleItems.Count - 1);
            _itemCards.Add(button);
            _itemHost.Children.Add(host);
        }

        for (var index = 0; index < _itemCards.Count; index++)
        {
            AutomationProperties.SetPositionInSet(_itemCards[index], index + 1);
            AutomationProperties.SetSizeOfSet(_itemCards[index], _itemCards.Count);
        }

        if (_visibleItems.Count == 0)
        {
            _selectedIndex = 0;
            UpdatePasteButton();
            _scrollViewer?.ChangeView(null, 0, null, disableAnimation: true);
            _ = UpdatePreviewAsync(null);
            UpdateToolbarSelection();
            return;
        }

        _selectedIndex = Math.Clamp(_selectedIndex, 0, _visibleItems.Count - 1);
        UpdateToolbarSelection();
        UpdateSelection();
    }

    private bool MatchesFilter(QuickMenuItem item)
    {
        return _activeFilter switch
        {
            HeaderFilter.Pinned => item.IsPinned,
            HeaderFilter.Text => MatchesTextFilter(item),
            HeaderFilter.Image => IsImageItem(item),
            _ => true
        };
    }

    internal static bool MatchesTextFilter(QuickMenuItem item)
    {
        return item.IsFolder || item.KindLabel is "T" or "R" or "S";
    }

    private void SetFilter(HeaderFilter filter)
    {
        if (_activeFilter == filter)
        {
            return;
        }

        _activeFilter = filter;
        _selectedIndex = 0;
        RebuildItems();
    }

    private (FrameworkElement Host, Button Button) BuildItemCard(QuickMenuItem item, int index)
    {
        var cardHeight = item.HasIconImage ? 68d : 54d;
        var button = new Button
        {
            Height = cardHeight,
            CornerRadius = new CornerRadius(3),
            BorderThickness = new Thickness(0, 0, 0, 1),
            BorderBrush = Brush(_palette.ItemBorder),
            Background = Brush(_palette.MenuBackground),
            Padding = new Thickness(8),
            HorizontalAlignment = HorizontalAlignment.Stretch,
            HorizontalContentAlignment = HorizontalAlignment.Stretch,
            VerticalContentAlignment = VerticalAlignment.Stretch,
            UseSystemFocusVisuals = true,
            Content = BuildItemContent(item)
        };
        button.PointerMoved += (_, _) => OnCardPointerHover(index);
        ApplyItemCardAutomation(button, item, index);
        button.Click += (_, _) => InvokeItem(item);

        if (!item.HasPasteOptions)
        {
            return (button, button);
        }

        var host = new Grid { Height = cardHeight };
        host.Children.Add(button);
        var pasteOptionsButton = CreatePasteOptionsButton(item);
        pasteOptionsButton.HorizontalAlignment = HorizontalAlignment.Right;
        pasteOptionsButton.VerticalAlignment = VerticalAlignment.Center;
        pasteOptionsButton.Margin = new Thickness(0, 0, 8, 0);
        pasteOptionsButton.PointerMoved += (_, _) => OnCardPointerHover(index);
        AutomationProperties.SetAutomationId(pasteOptionsButton, $"RichQuickMenuPasteOptions_{index}");
        host.Children.Add(pasteOptionsButton);
        return (host, button);
    }

    private UIElement BuildItemContent(QuickMenuItem item)
    {
        var hasThumbnail = item.HasIconImage;
        var iconWidth = hasThumbnail ? 70d : 26d;
        var grid = new Grid { ColumnSpacing = 10 };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(iconWidth) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var iconFrame = new Border
        {
            Width = iconWidth,
            Height = hasThumbnail ? 50 : 26,
            VerticalAlignment = VerticalAlignment.Center,
            CornerRadius = new CornerRadius(5),
            Background = hasThumbnail ? Brush(_palette.ItemIconBackground) : null,
            Child = CreateItemIcon(item)
        };
        grid.Children.Add(iconFrame);

        var textPanel = new StackPanel
        {
            VerticalAlignment = VerticalAlignment.Center,
            Spacing = 2
        };
        textPanel.Children.Add(Text(item.Title, 14, 0.96, Microsoft.UI.Text.FontWeights.Normal));
        textPanel.Children.Add(Text(CreateItemSubtitle(item), 12, 0.66));
        Grid.SetColumn(textPanel, 1);
        grid.Children.Add(textPanel);

        FrameworkElement trailing = item.IsFolder
            ? CreateFolderGlyph()
            : item.HasPasteOptions
                ? new Border { Width = 34 }
                : CreatePinnedGlyph(item);
        Grid.SetColumn(trailing, 2);
        grid.Children.Add(trailing);

        return grid;
    }

    private FrameworkElement CreatePasteOptionsButton(QuickMenuItem item)
    {
        var button = IconButton("\uE712", BuildPasteOptionsButtonName(item));
        button.Width = 34;
        button.Height = 34;
        button.Margin = new Thickness(0);
        button.Background = new SolidColorBrush(Colors.Transparent);
        button.BorderBrush = new SolidColorBrush(Colors.Transparent);
        AutomationProperties.SetHelpText(button, _pasteOptionsHelpText);
        button.Click += (_, _) => ShowPasteOptions(item, button);
        return button;
    }

    private static bool IsFromButton(object source)
    {
        var current = source as DependencyObject;
        while (current is not null)
        {
            if (current is Button)
            {
                return true;
            }

            current = VisualTreeHelper.GetParent(current);
        }

        return false;
    }

    private TextBlock CreatePinnedGlyph(QuickMenuItem item)
    {
        var trailing = Text("\uE734", 19, item.IsPinned ? 0.86 : 0.48);
        trailing.FontFamily = new FontFamily("Segoe Fluent Icons");
        trailing.VerticalAlignment = VerticalAlignment.Center;
        return trailing;
    }

    private TextBlock CreateFolderGlyph()
    {
        var trailing = Text("\uE974", 18, 0.78);
        trailing.FontFamily = new FontFamily("Segoe Fluent Icons");
        trailing.VerticalAlignment = VerticalAlignment.Center;
        return trailing;
    }

    private void ShowPasteOptions(QuickMenuItem item, FrameworkElement anchor, bool focusOptions = false)
    {
        if (IsDismissed || !item.HasPasteOptions)
        {
            return;
        }

        _pasteOptionsFlyout?.Hide();
        var flyout = new MenuFlyout
        {
            Placement = FlyoutPlacementMode.RightEdgeAlignedTop
        };
        _pasteOptionsFlyout = flyout;
        _pasteOptionsAnchor = anchor;
        foreach (var option in item.GetPasteOptions())
        {
            flyout.Items.Add(CreatePasteOptionMenuItem(option));
        }

        flyout.Closed += (_, _) =>
        {
            _focusedPasteOption = null;
            if (ReferenceEquals(_pasteOptionsFlyout, flyout))
            {
                _pasteOptionsFlyout = null;
                _pasteOptionsAnchor = null;
            }
        };
        flyout.ShowAt(anchor);
        if (focusOptions)
        {
            FocusWhenLoaded(FirstFocusableItem(flyout.Items));
        }
    }

    private MenuFlyoutItem CreatePasteOptionMenuItem(QuickMenuPasteOption option)
    {
        var optionItem = new MenuFlyoutItem
        {
            Text = option.Text,
            Icon = CreateOptionIcon(option),
            Tag = option
        };
        AutomationProperties.SetName(optionItem, option.Text);
        TrackPasteOptionFocus(optionItem, option);
        optionItem.Click += (_, _) => InvokePasteOption(option);
        return optionItem;
    }

    private void ApplyItemCardAutomation(Button card, QuickMenuItem item, int index)
    {
        AutomationProperties.SetAutomationId(card, $"RichQuickMenuItem_{index}");
        AutomationProperties.SetName(card, item.Title);
        var helpText = BuildItemHelpText(item, item.HasPasteOptions);
        if (!string.IsNullOrWhiteSpace(helpText))
        {
            AutomationProperties.SetHelpText(card, helpText);
        }
    }

    private string BuildPasteOptionsButtonName(QuickMenuItem item)
    {
        var target = string.IsNullOrWhiteSpace(item.Title) ? _pasteOptionsText : item.Title;
        if (string.IsNullOrWhiteSpace(_pasteOptionsButtonNameFormat))
        {
            return $"{_pasteOptionsText}: {target}";
        }

        return string.Format(_pasteOptionsButtonNameFormat, target);
    }

    private string BuildItemHelpText(QuickMenuItem item, bool opensPasteOptions)
    {
        var parts = new List<string>();
        var subtitle = CreateItemSubtitle(item);
        if (!string.IsNullOrWhiteSpace(subtitle))
        {
            parts.Add(subtitle);
        }

        if (opensPasteOptions && !string.IsNullOrWhiteSpace(_pasteOptionsHelpText))
        {
            parts.Add(_pasteOptionsHelpText);
        }

        return string.Join(" ", parts.Distinct(StringComparer.Ordinal));
    }

    private void TrackPasteOptionFocus(MenuFlyoutItem item, QuickMenuPasteOption option)
    {
        item.GotFocus += (_, _) => _focusedPasteOption = option;
        item.LostFocus += (_, _) =>
        {
            if (ReferenceEquals(_focusedPasteOption, option))
            {
                _focusedPasteOption = null;
            }
        };
    }

    private QuickMenuPasteOption? GetFocusedPasteOption() => _focusedPasteOption;

    private static MenuFlyoutItemBase? FirstFocusableItem(IEnumerable<MenuFlyoutItemBase> items)
    {
        return items.FirstOrDefault(item => item is not MenuFlyoutSeparator && item.IsEnabled);
    }

    private static void FocusWhenLoaded(MenuFlyoutItemBase? item)
    {
        if (item is null)
        {
            return;
        }

        if (item.IsLoaded)
        {
            item.Focus(FocusState.Keyboard);
            return;
        }

        RoutedEventHandler? handler = null;
        handler = (_, _) =>
        {
            item.Loaded -= handler;
            item.Focus(FocusState.Keyboard);
        };
        item.Loaded += handler;
    }

    private UIElement CreateItemIcon(QuickMenuItem item)
    {
        if (item.HasIconImage)
        {
            var image = new Image { Stretch = Stretch.UniformToFill };
            image.Loaded += async (_, _) => await SetImageSourceAsync(image, item);
            return image;
        }

        var glyph = item.IsFolder && item.IconGlyph == ">" ? GetFallbackGlyph(item) : item.IconGlyph ?? GetFallbackGlyph(item);
        IconElement icon = glyph == RichTextIcon.Marker
            ? RichTextIcon.Create(17)
            : new FontIcon
        {
            Glyph = glyph,
            FontFamily = new FontFamily(item.IconFontFamily ?? "Segoe Fluent Icons"),
            FontSize = 17,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center
        };
        icon.Foreground = Brush(_palette.IconForeground);
        if (item.KindLabel == "R" && !string.IsNullOrWhiteSpace(item.Subtitle))
        {
            ToolTipService.SetToolTip(icon, item.Subtitle);
        }
        return icon;
    }

    // Keyboard navigation scrolls the list, which slides other cards under a
    // stationary pointer and re-evaluates hit testing; that must not steal the
    // selection. Only honor hover when the mouse physically moved.
    private void OnCardPointerHover(int index)
    {
        if (!NativeMethods.GetCursorPos(out var cursor))
        {
            return;
        }

        if (cursor.X == _lastHoverCursorPosition.X && cursor.Y == _lastHoverCursorPosition.Y)
        {
            return;
        }

        _lastHoverCursorPosition = cursor;
        Select(index, bringIntoView: false);
    }

    private void Select(int index, bool bringIntoView = true)
    {
        if (index < 0 || index >= _visibleItems.Count || index == _selectedIndex)
        {
            return;
        }

        _selectedIndex = index;
        UpdateSelection(bringIntoView);
    }

    private void UpdateSelection(bool bringIntoView = true)
    {
        ApplyItemSelectionStyle(_lastStyledSelectedIndex, selected: false);
        ApplyItemSelectionStyle(_selectedIndex, selected: true);
        _lastStyledSelectedIndex = _selectedIndex;
        UpdatePasteButton();

        if (_searchBox.Visibility != Visibility.Visible)
        {
            _itemCards.ElementAtOrDefault(_selectedIndex)?.Focus(FocusState.Keyboard);
        }

        if (bringIntoView)
        {
            _itemCards.ElementAtOrDefault(_selectedIndex)?.StartBringIntoView(new BringIntoViewOptions
            {
                AnimationDesired = false,
                VerticalAlignmentRatio = 0.5
            });
        }

        _ = UpdatePreviewAsync(GetSelectedItem());
    }

    private void UpdatePasteButton()
    {
        if (_pasteSelectedButton is not null)
        {
            _pasteSelectedButton.IsEnabled = GetSelectedItem() is { IsEnabled: true, IsFolder: false, HasPasteOptions: true };
        }
    }

    private void ApplyItemSelectionStyle(int index, bool selected)
    {
        if (index < 0 || index >= _itemCards.Count)
        {
            return;
        }

        _itemCards[index].BorderBrush = selected ? Brush(_palette.ItemSelectedBorder) : Brush(_palette.ItemBorder);
        _itemCards[index].BorderThickness = selected ? new Thickness(1) : new Thickness(0, 0, 0, 1);
        _itemCards[index].Background = selected ? Brush(_palette.ItemSelectedBackground) : Brush(_palette.MenuBackground);
    }

    private async Task UpdatePreviewAsync(QuickMenuItem? item)
    {
        var presentationVersion = _presentation.Version;
        if (!_presentation.CanUpdate(presentationVersion))
        {
            return;
        }

        var requestId = Interlocked.Increment(ref _previewRequestId);
        var bytes = item?.PreviewImageBytesProvider is { } provider
            ? await Task.Run(provider) : item?.IconImageBytes;
        if (!_presentation.CanUpdate(presentationVersion) || requestId != _previewRequestId) return;
        if (item is null || bytes is not { Length: > 0 })
        {
            _previewCard.Visibility = Visibility.Collapsed;
            ResizeForPreview(showPreview: false);
            return;
        }

        var bitmap = await CreateBitmapImageAsync(bytes, decodePixelWidth: 600);
        if (!_presentation.CanUpdate(presentationVersion) || requestId != _previewRequestId)
        {
            return;
        }

        _previewImage.Source = bitmap;
        _previewMetaText.Text = CreatePreviewMeta(item, bytes.Length);
        EnsurePreviewWindow();
        _previewCard.Visibility = Visibility.Visible;
        ResizeForPreview(showPreview: true);
    }

    private void OnKeyDown(object sender, KeyRoutedEventArgs args)
    {
        if (IsDismissed || (_searchBoxFocused && _searchBoxComposing))
        {
            return;
        }

        var key = args.Key;
        static bool IsDown(VirtualKey virtualKey) => Microsoft.UI.Input.InputKeyboardSource
            .GetKeyStateForCurrentThread(virtualKey)
            .HasFlag(Windows.UI.Core.CoreVirtualKeyStates.Down);

        var ctrl = IsDown(VirtualKey.Control);
        var hasNonCtrlShortcutModifier = IsDown(VirtualKey.Shift)
            || IsDown(VirtualKey.Menu)
            || IsDown(VirtualKey.LeftWindows)
            || IsDown(VirtualKey.RightWindows);
        var hasShortcutModifier = ctrl || hasNonCtrlShortcutModifier;
        if (_folderLoading)
        {
            args.Handled = true;
            if (key == VirtualKey.Escape)
            {
                Dismiss();
            }

            return;
        }

        if (GetFocusedPasteOption() is { } focusedPasteOption)
        {
            if (key == VirtualKey.Enter)
            {
                args.Handled = true;
                InvokePasteOption(focusedPasteOption);
            }
            else if (key is VirtualKey.Left or VirtualKey.Back)
            {
                args.Handled = true;
                ClosePasteOptionsAndReturnFocus();
            }

            return;
        }

        switch (key)
        {
            case var numberKey when !hasShortcutModifier && TryGetNumberShortcutIndex((int)numberKey, out var numberShortcutIndex):
                args.Handled = true;
                InvokeNumberShortcut(numberShortcutIndex);
                break;
            case VirtualKey.Escape:
                args.Handled = true;
                Dismiss();
                break;
            case VirtualKey.Down:
                args.Handled = true;
                MoveSelection(1);
                break;
            case VirtualKey.Up:
                args.Handled = true;
                MoveSelection(-1);
                break;
            case VirtualKey.PageDown:
                args.Handled = true;
                MoveSelection(5);
                break;
            case VirtualKey.PageUp:
                args.Handled = true;
                MoveSelection(-5);
                break;
            case VirtualKey.Home:
                args.Handled = true;
                Select(0);
                break;
            case VirtualKey.End:
                args.Handled = true;
                Select(_visibleItems.Count - 1);
                break;
            case VirtualKey.Enter:
                args.Handled = true;
                InvokeSelected();
                break;
            case VirtualKey.Space:
                args.Handled = true;
                PreviewSelected();
                break;
            case VirtualKey.E when !hasShortcutModifier:
                args.Handled = true;
                EditSelected();
                break;
            case VirtualKey.Left:
            case VirtualKey.Back:
                args.Handled = true;
                NavigateBack();
                break;
            case VirtualKey.Right:
                args.Handled = true;
                OpenSelectedDetails();
                break;
            case VirtualKey.C when ctrl:
                args.Handled = true;
                CopySelectedImage();
                break;
            case VirtualKey.X when ctrl:
                args.Handled = true;
                CutSelectedImage();
                break;
            default:
                if (MatchesShortcut(_shortcuts.PastePlainText, key, ctrl, hasNonCtrlShortcutModifier))
                {
                    args.Handled = true;
                    InvokeSelectedPlainText();
                }
                else if (MatchesShortcut(_shortcuts.Search, key, ctrl, hasNonCtrlShortcutModifier))
                {
                    args.Handled = true;
                    ToggleSearch();
                }

                break;
        }
    }

    private void MoveSelection(int delta)
    {
        if (_visibleItems.Count == 0)
        {
            return;
        }

        Select((_selectedIndex + delta + _visibleItems.Count) % _visibleItems.Count);
    }

    private void SelectFirst() => Select(0);

    private void SelectLast() => Select(_visibleItems.Count - 1);

    private static bool TryGetNumberShortcutIndex(int key, out int index)
    {
        if (key is >= 0x31 and <= 0x39)
        {
            index = key - 0x31;
            return true;
        }

        if (key is >= 0x61 and <= 0x69)
        {
            index = key - 0x61;
            return true;
        }

        index = -1;
        return false;
    }

    private void InstallKeyboardHook()
    {
        s_activeWindow = this;
        if (s_keyboardHook == IntPtr.Zero)
        {
            s_keyboardHook = NativeMethods.SetWindowsHookEx(
                NativeMethods.WhKeyboardLl,
                s_keyboardProc,
                NativeMethods.GetModuleHandle(null),
                0);
        }
    }

    private void UninstallKeyboardHook()
    {
        if (ReferenceEquals(s_activeWindow, this))
        {
            s_activeWindow = null;
        }

        if (s_keyboardHook != IntPtr.Zero)
        {
            NativeMethods.UnhookWindowsHookEx(s_keyboardHook);
            s_keyboardHook = IntPtr.Zero;
        }
    }

    private static IntPtr OnStaticKeyboardHook(int nCode, IntPtr wParam, IntPtr lParam)
    {
        return s_activeWindow is { } active
            ? active.OnKeyboardHook(nCode, wParam, lParam)
            : NativeMethods.CallNextHookEx(s_keyboardHook, nCode, wParam, lParam);
    }

    private IntPtr OnKeyboardHook(int nCode, IntPtr wParam, IntPtr lParam)
    {
        if (nCode < 0 || (wParam.ToInt32() != NativeMethods.WmKeydown && wParam.ToInt32() != NativeMethods.WmSyskeydown))
        {
            return NativeMethods.CallNextHookEx(s_keyboardHook, nCode, wParam, lParam);
        }

        if (IsDismissed || !IsInteractionForeground())
        {
            return NativeMethods.CallNextHookEx(s_keyboardHook, nCode, wParam, lParam);
        }

        var key = Marshal.ReadInt32(lParam);
        static bool IsDown(int virtualKey) => (NativeMethods.GetAsyncKeyState(virtualKey) & 0x8000) != 0;

        var ctrl = IsDown(NativeMethods.VkControl);
        var hasNonCtrlShortcutModifier = IsDown(NativeMethods.VkShift)
            || IsDown(NativeMethods.VkMenu)
            || IsDown(NativeMethods.VkLWin)
            || IsDown(NativeMethods.VkRWin);
        var hasShortcutModifier = ctrl || hasNonCtrlShortcutModifier;
        if (_folderLoading)
        {
            if (key == NativeMethods.VkEscape)
            {
                DispatcherQueue.TryEnqueue(Dismiss);
            }

            return 1;
        }

        if (GetFocusedPasteOption() is { } focusedPasteOption)
        {
            if (key == NativeMethods.VkReturn)
            {
                DispatcherQueue.TryEnqueue(() => InvokePasteOption(focusedPasteOption));
                return 1;
            }

            if (key is NativeMethods.VkLeft or NativeMethods.VkBack)
            {
                DispatcherQueue.TryEnqueue(ClosePasteOptionsAndReturnFocus);
                return 1;
            }

            return NativeMethods.CallNextHookEx(s_keyboardHook, nCode, wParam, lParam);
        }

        // A low-level hook runs before the IME. Swallowing Enter, Escape, Space,
        // or an arrow key here prevents Japanese conversion and candidate
        // selection. Once the search box has focus, let its routed key handler
        // and the IME decide which keys are text input and which navigate results.
        if (_searchBoxFocused)
        {
            return NativeMethods.CallNextHookEx(s_keyboardHook, nCode, wParam, lParam);
        }

        switch (key)
        {
            case var numberKey when !hasShortcutModifier && TryGetNumberShortcutIndex(numberKey, out var numberShortcutIndex):
                DispatcherQueue.TryEnqueue(() => InvokeNumberShortcut(numberShortcutIndex));
                return 1;
            case NativeMethods.VkDown:
                DispatcherQueue.TryEnqueue(() => MoveSelection(1));
                return 1;
            case NativeMethods.VkUp:
                DispatcherQueue.TryEnqueue(() => MoveSelection(-1));
                return 1;
            case VkPageDown:
                DispatcherQueue.TryEnqueue(() => MoveSelection(5));
                return 1;
            case VkPageUp:
                DispatcherQueue.TryEnqueue(() => MoveSelection(-5));
                return 1;
            case VkHome:
                DispatcherQueue.TryEnqueue(SelectFirst);
                return 1;
            case VkEnd:
                DispatcherQueue.TryEnqueue(SelectLast);
                return 1;
            case NativeMethods.VkLeft:
            case NativeMethods.VkBack:
                DispatcherQueue.TryEnqueue(NavigateBack);
                return 1;
            case NativeMethods.VkRight:
                DispatcherQueue.TryEnqueue(OpenSelectedDetails);
                return 1;
            case NativeMethods.VkReturn:
                DispatcherQueue.TryEnqueue(InvokeSelected);
                return 1;
            case NativeMethods.VkSpace:
                DispatcherQueue.TryEnqueue(PreviewSelected);
                return 1;
            case NativeMethods.VkE when !hasShortcutModifier:
                DispatcherQueue.TryEnqueue(EditSelected);
                return 1;
            case NativeMethods.VkEscape:
                DispatcherQueue.TryEnqueue(Dismiss);
                return 1;
            case NativeMethods.VkC when ctrl:
                DispatcherQueue.TryEnqueue(CopySelectedImage);
                return 1;
            case NativeMethods.VkX when ctrl:
                DispatcherQueue.TryEnqueue(CutSelectedImage);
                return 1;
            default:
                if (MatchesShortcut(key, ctrl, hasNonCtrlShortcutModifier, _shortcuts.PastePlainText))
                {
                    DispatcherQueue.TryEnqueue(InvokeSelectedPlainText);
                    return 1;
                }

                if (MatchesShortcut(key, ctrl, hasNonCtrlShortcutModifier, _shortcuts.Search))
                {
                    DispatcherQueue.TryEnqueue(ToggleSearch);
                    return 1;
                }

                return NativeMethods.CallNextHookEx(s_keyboardHook, nCode, wParam, lParam);
        }
    }

    private bool IsInteractionForeground()
    {
        var foreground = NativeMethods.GetForegroundWindow();
        return foreground == _hwnd || (_previewHwnd != IntPtr.Zero && foreground == _previewHwnd);
    }

    private void InvokeSelected() => InvokeItem(GetSelectedItem());

    private void HidePreviewOnly()
    {
        _previewCard.Visibility = Visibility.Collapsed;
        ResizeForPreview(showPreview: false);
        FocusMenuNow();
        QueueFocusRetry();
    }

    private void PreviewSelected()
    {
        var item = GetSelectedItem();
        if (_folderLoading || item is null || !item.IsEnabled)
        {
            return;
        }

        if (item.PreviewImageBytesProvider is not null || item.IconImageBytes is { Length: > 0 })
        {
            _ = UpdatePreviewAsync(item);
            return;
        }

        if (item.PreviewInvoke is not null)
        {
            BeginInvokeAndDismiss(item.PreviewInvoke);
        }
    }

    private void EditSelected()
    {
        var item = GetSelectedItem();
        if (_folderLoading || item?.EditInvoke is null || !item.IsEnabled)
        {
            return;
        }

        BeginInvokeAndDismiss(item.EditInvoke);
    }

    private void InvokeNumberShortcut(int index)
    {
        if (_folderLoading || _navigationStack.Count > 0 || _searchBox.Visibility == Visibility.Visible)
        {
            return;
        }

        var item = _items
            .Where(item => item is { IsEnabled: true, IsSeparator: false, IsFolder: false, IsNumberShortcutEnabled: true })
            .ElementAtOrDefault(index);
        if (item is not null)
        {
            BeginInvokeAndDismiss(item.Invoke);
        }
    }

    private void OpenSelectedFolder()
    {
        if (GetSelectedItem() is { IsFolder: true } folder)
        {
            InvokeItem(folder);
        }
    }

    private void OpenSelectedDetails()
    {
        var item = GetSelectedItem();
        if (item is null)
        {
            return;
        }

        if (item.IsFolder)
        {
            InvokeItem(item);
            return;
        }

        if (item.HasPasteOptions && _itemCards.ElementAtOrDefault(_selectedIndex) is { } anchor)
        {
            ShowPasteOptions(item, anchor, focusOptions: true);
        }
    }

    private void InvokeSelectedPlainText()
    {
        var item = GetSelectedItem();
        if (item?.PlainTextInvoke is null)
        {
            InvokeItem(item);
            return;
        }

        if (_folderLoading || !item.IsEnabled)
        {
            return;
        }

        BeginInvokeAndDismiss(item.PlainTextInvoke);
    }

    private void InvokeItem(QuickMenuItem? item)
    {
        if (IsDismissed || _folderLoading || item is null || !item.IsEnabled)
        {
            return;
        }

        if (item.IsFolder)
        {
            OpenFolder(item);
            return;
        }

        BeginInvokeAndDismiss(item.Invoke);
    }

    // Hide the windows and release the hook before pasting: invoking while the
    // menu is still foreground races the paste-target restore and the injected
    // Ctrl+V can land in the wrong window.
    private void BeginInvokeAndDismiss(Action action)
    {
        // End this presentation before hiding either window. A pending preview
        // decode or focus retry must not show or activate them during the handoff.
        if (!TryDismiss(out var dismissalVersion))
        {
            return;
        }

        _previewAppWindow?.Hide();
        _appWindow?.Hide();
        _ = Task.Delay(90).ContinueWith(_ => DispatcherQueue.TryEnqueue(() =>
        {
            // A newer menu can have a different paste target. Do not use it
            // for an action selected from the old menu.
            if (_presentation.IsCurrentDismissal(dismissalVersion))
            {
                action();
            }
        }));
    }

    private async void OpenFolder(QuickMenuItem item)
    {
        var presentationVersion = _presentation.Version;
        var requestId = Interlocked.Increment(ref _folderLoadRequestId);
        ShowFolderLoading(item.Title);
        IReadOnlyList<QuickMenuItem> children;
        try
        {
            await Task.Yield();
            children = await Task.Run(item.GetChildren);
        }
        catch (Exception exception)
        {
            AppDiagnostics.Log(exception, $"Rich quick menu folder load failed. folder={item.Title}");
            children = [];
        }

        DispatcherQueue.TryEnqueue(() => CompleteOpenFolder(presentationVersion, requestId, children));
    }

    private void CompleteOpenFolder(long presentationVersion, long requestId, IReadOnlyList<QuickMenuItem> children)
    {
        if (!_presentation.CanUpdate(presentationVersion) || requestId != _folderLoadRequestId)
        {
            return;
        }

        HideFolderLoading();
        if (children.Count == 0)
        {
            return;
        }

        _navigationStack.Push((_items, _selectedIndex, _activeFilter));
        _items = children;
        _selectedIndex = 0;
        _activeFilter = HeaderFilter.All;
        RebuildItems();
        _scrollViewer?.ChangeView(null, 0, null, disableAnimation: true);
        if (_searchBox.Visibility == Visibility.Visible && _searchResults is null)
        {
            // An idle search box would keep keyboard focus and swallow the
            // Left/Back folder navigation keys; close it when entering a folder.
            HideSearch();
        }

        FocusMenuNow();
        QueueFocusRetry();
    }

    private void ShowFolderLoading(string title)
    {
        _folderLoading = true;
        _loadingText.Text = string.IsNullOrWhiteSpace(title)
            ? _folderLoadingText
            : string.Format(_culture, _folderLoadingFormat, TrimText(title, 18));
        _loadingRing.IsActive = true;
        _loadingOverlay.Visibility = Visibility.Visible;
        _previewAppWindow?.Hide();
    }

    private void HideFolderLoading()
    {
        _folderLoading = false;
        _loadingRing.IsActive = false;
        _loadingOverlay.Visibility = Visibility.Collapsed;
    }

    private void NavigateBack()
    {
        if (_navigationStack.Count == 0)
        {
            return;
        }

        var previous = _navigationStack.Pop();
        _items = previous.Items;
        _selectedIndex = previous.SelectedIndex;
        _activeFilter = previous.Filter;
        RebuildItems();
        _itemCards.ElementAtOrDefault(_selectedIndex)?.StartBringIntoView(new BringIntoViewOptions
        {
            AnimationDesired = false,
            VerticalAlignmentRatio = 0.5
        });
        FocusMenuNow();
        QueueFocusRetry();
    }

    private void InvokePasteOption(QuickMenuPasteOption option)
    {
        BeginInvokeAndDismiss(option.Invoke);
    }

    private void ClosePasteOptionsAndReturnFocus()
    {
        var presentationVersion = _presentation.Version;
        var anchor = _pasteOptionsAnchor;
        _focusedPasteOption = null;
        _pasteOptionsFlyout?.Hide();
        DispatcherQueue.TryEnqueue(() =>
        {
            if (!_presentation.CanUpdate(presentationVersion))
            {
                return;
            }

            if (anchor is not null)
            {
                anchor.Focus(FocusState.Programmatic);
            }

            FocusMenuNow();
            QueueFocusRetry();
        });
    }

    private void CopySelectedImage() => InvokeSelectedImageClipboardAction(cut: false);

    private void CutSelectedImage() => InvokeSelectedImageClipboardAction(cut: true);

    private async void InvokeSelectedImageClipboardAction(bool cut)
    {
        var presentationVersion = _presentation.Version;
        var item = GetSelectedItem();
        var action = cut ? item?.CutInvoke : item?.CopyInvoke;
        if (!_presentation.CanUpdate(presentationVersion) || action is null || !await action()
            || !_presentation.CanUpdate(presentationVersion) || !ReferenceEquals(item, GetSelectedItem()))
        {
            return;
        }

        ShowFeedback(cut ? _cutFeedbackText : _copyFeedbackText);
        if (cut)
        {
            await Task.Delay(450);
            if (_presentation.CanUpdate(presentationVersion) && ReferenceEquals(item, GetSelectedItem()))
            {
                Dismiss();
            }
        }
    }

    private void ShowFeedback(string text)
    {
        _feedbackText.Text = text;
        _feedbackPill.Visibility = Visibility.Visible;
        _feedbackTimer.Stop();
        _feedbackTimer.Start();
    }

    private QuickMenuItem? GetSelectedItem()
    {
        return _selectedIndex >= 0 && _selectedIndex < _visibleItems.Count ? _visibleItems[_selectedIndex] : null;
    }

    private void ResizeForPreview(bool showPreview)
    {
        _previewVisible = showPreview;
        if (!showPreview)
        {
            _previewAppWindow?.Hide();
        }
        else
        {
            PositionPreviewWindow();
        }
    }

    private void PositionNearCursor(bool resetAnchor)
    {
        if (_appWindow is null)
        {
            return;
        }

        if (resetAnchor || !_hasAnchorPoint)
        {
            _anchorPoint = NativeMethods.GetCursorPos(out var point)
                ? point
                : new NativeMethods.Point { X = 200, Y = 200 };
            _hasAnchorPoint = true;
        }

        // Move first so GetDpiForWindow observes the cursor's monitor on mixed-DPI setups.
        _appWindow.Move(new PointInt32(_anchorPoint.X, _anchorPoint.Y));
        var workArea = GetWorkArea(_anchorPoint);
        var menuSize = WindowDpi.ToPhysicalSize(_hwnd, MenuWidth, WindowHeight);
        var padding = WindowDpi.ToPhysicalPixels(_hwnd, ScreenEdgePadding);
        var anchorOffset = WindowDpi.ToPhysicalPixels(_hwnd, 18);
        var minX = workArea.Left + padding;
        var minY = workArea.Top + padding;
        var maxX = Math.Max(minX, workArea.Right - menuSize.Width - padding);
        var maxY = Math.Max(minY, workArea.Bottom - menuSize.Height - padding);
        var menuX = Math.Clamp(_anchorPoint.X - anchorOffset, minX, maxX);
        var y = Math.Clamp(_anchorPoint.Y - anchorOffset, minY, maxY);
        _appWindow.Resize(menuSize);
        _appWindow.Move(new PointInt32(menuX, y));
        ApplyWindowRegion(_hwnd, menuSize.Width, menuSize.Height);
        DisableDwmBorder(_hwnd);
        PositionPreviewWindow();
        BringToFront();
    }

    private void PositionPreviewWindow()
    {
        if (IsDismissed || !_previewVisible || _previewCard.Visibility != Visibility.Visible || _previewAppWindow is null || !_hasAnchorPoint)
        {
            return;
        }

        var workArea = GetWorkArea(_anchorPoint);
        var menuSize = WindowDpi.ToPhysicalSize(_hwnd, MenuWidth, WindowHeight);
        var previewSize = WindowDpi.ToPhysicalSize(_hwnd, PreviewWidth, PreviewHeight);
        var padding = WindowDpi.ToPhysicalPixels(_hwnd, ScreenEdgePadding);
        var anchorOffset = WindowDpi.ToPhysicalPixels(_hwnd, 18);
        var gap = WindowDpi.ToPhysicalPixels(_hwnd, WindowGap);
        var previewYOffset = WindowDpi.ToPhysicalPixels(_hwnd, 90);
        var minX = workArea.Left + padding;
        var minY = workArea.Top + padding;
        var maxMenuX = Math.Max(minX, workArea.Right - menuSize.Width - padding);
        var maxMenuY = Math.Max(minY, workArea.Bottom - menuSize.Height - padding);
        var menuX = Math.Clamp(_anchorPoint.X - anchorOffset, minX, maxMenuX);
        var menuY = Math.Clamp(_anchorPoint.Y - anchorOffset, minY, maxMenuY);
        var rightX = menuX + menuSize.Width + gap;
        var leftX = menuX - previewSize.Width - gap;
        var previewX = rightX + previewSize.Width <= workArea.Right - padding
            ? rightX
            : Math.Max(minX, leftX);
        var maxPreviewY = Math.Max(minY, workArea.Bottom - previewSize.Height - padding);
        var previewY = Math.Clamp(menuY + previewYOffset, minY, maxPreviewY);
        _previewAppWindow.Resize(previewSize);
        _previewAppWindow.Move(new PointInt32(previewX, previewY));
        ApplyWindowRegion(_previewHwnd, previewSize.Width, previewSize.Height);
        _previewAppWindow.Show();
        DisableDwmBorder(_previewHwnd);
        BringPreviewToFront();
        FocusMenuNow();
        QueueFocusRetry();
    }

    private void FocusMenuNow()
    {
        if (IsDismissed)
        {
            return;
        }

        Activate();
        BringToFront();
        if (_searchBox.Visibility == Visibility.Visible)
        {
            _searchBox.Focus(FocusState.Programmatic);
        }
        else
        {
            _root.Focus(FocusState.Programmatic);
        }
    }

    private void QueueFocusRetry()
    {
        var presentationVersion = _presentation.Version;
        var requestId = Interlocked.Increment(ref _focusRequestId);
        DispatcherQueue.TryEnqueue(() =>
        {
            _ = Task.Delay(60).ContinueWith(_ => DispatcherQueue.TryEnqueue(() =>
            {
                if (!_presentation.CanUpdate(presentationVersion) || requestId != _focusRequestId)
                {
                    return;
                }

                FocusMenuNow();
            }));
        });
    }

    private void ConfigureWindowStyle()
    {
        if (_hwnd == IntPtr.Zero)
        {
            return;
        }

        ConfigureToolWindowStyle(_hwnd);
#if CLIPTON_AUTOMATION_WINDOWS
        // Test-only: make the rich menu discoverable by desktop automation tools.
        // Normal builds keep the menu as a tool window and do not create a taskbar entry.
        Title = "Clipton paste diagnostic menu";
        var exStyle = NativeMethods.GetWindowLongPtr(_hwnd, NativeMethods.GwlExstyle).ToInt64();
        exStyle &= ~NativeMethods.WsExToolwindow;
        exStyle |= NativeMethods.WsExAppwindow;
        NativeMethods.SetWindowLongPtr(_hwnd, NativeMethods.GwlExstyle, new IntPtr(exStyle));
        _ = SetWindowPos(
            _hwnd,
            IntPtr.Zero,
            0,
            0,
            0,
            0,
            SwpNoMove | SwpNoSize | SwpNoZOrder | SwpNoActivate | SwpFrameChanged);
#endif
    }

    private static void ConfigureToolWindowStyle(IntPtr hwnd)
    {
        if (hwnd == IntPtr.Zero)
        {
            return;
        }

        var exStyle = NativeMethods.GetWindowLongPtr(hwnd, NativeMethods.GwlExstyle).ToInt64();
        exStyle |= NativeMethods.WsExLayered | NativeMethods.WsExToolwindow;
        exStyle &= ~NativeMethods.WsExAppwindow;
        NativeMethods.SetWindowLongPtr(hwnd, NativeMethods.GwlExstyle, new IntPtr(exStyle));
        NativeMethods.SetLayeredWindowAttributes(hwnd, 0, 255, NativeMethods.LwaAlpha);

        var style = NativeMethods.GetWindowLongPtr(hwnd, GwlStyle).ToInt64();
        style &= ~(WsCaption | WsThickFrame | WsBorder | WsDlgFrame);
        NativeMethods.SetWindowLongPtr(hwnd, GwlStyle, new IntPtr(style));
        _ = SetWindowPos(
            hwnd,
            IntPtr.Zero,
            0,
            0,
            0,
            0,
            SwpNoMove | SwpNoSize | SwpNoZOrder | SwpNoActivate | SwpFrameChanged);
    }

    private static void DisableDwmBorder(IntPtr hwnd)
    {
        if (hwnd == IntPtr.Zero)
        {
            return;
        }

        var borderColor = DwmwaColorNone;
        _ = DwmSetWindowAttribute(hwnd, DwmwaBorderColor, ref borderColor, sizeof(int));

        var ncRenderingPolicy = DwmncrpDisabled;
        _ = DwmSetWindowAttribute(hwnd, DwmwaNcRenderingPolicy, ref ncRenderingPolicy, sizeof(int));
    }

    private static void ApplyWindowRegion(IntPtr hwnd, int width, int height)
    {
        if (hwnd == IntPtr.Zero)
        {
            return;
        }

        var radius = WindowDpi.ToPhysicalPixels(hwnd, 18);
        var region = CreateRoundRectRgn(0, 1, width, height, radius, radius);
        if (region == IntPtr.Zero)
        {
            return;
        }

        if (SetWindowRgn(hwnd, region, true) == 0)
        {
            _ = DeleteObject(region);
        }
    }

    private void BringToFront()
    {
        if (_hwnd == IntPtr.Zero)
        {
            return;
        }

        NativeMethods.BringWindowToTop(_hwnd);
        NativeMethods.SetForegroundWindow(_hwnd);
        NativeMethods.SetActiveWindow(_hwnd);
        NativeMethods.SetFocus(_hwnd);
    }

    private void BringPreviewToFront()
    {
        if (_previewHwnd == IntPtr.Zero)
        {
            return;
        }

        NativeMethods.BringWindowToTop(_previewHwnd);
    }

    private static NativeMethods.Rect GetWorkArea(NativeMethods.Point point)
    {
        var monitor = NativeMethods.MonitorFromPoint(point, NativeMethods.MonitorDefaultToNearest);
        var info = new NativeMethods.MonitorInfo
        {
            Size = (uint)System.Runtime.InteropServices.Marshal.SizeOf<NativeMethods.MonitorInfo>()
        };

        return monitor != IntPtr.Zero && NativeMethods.GetMonitorInfo(monitor, ref info)
            ? info.Work
            : new NativeMethods.Rect { Left = 0, Top = 0, Right = 1920, Bottom = 1080 };
    }

    private void AddToolbarButton(
        Grid toolbar,
        int column,
        string glyph,
        string tooltip,
        bool selected,
        Action? action,
        string? automationId = null)
    {
        var button = IconButton(glyph, tooltip);
        button.Margin = new Thickness(2, 0, 8, 0);
        button.Background = selected ? Brush(_palette.ToolbarSelectedBackground) : Brush(_palette.ToolbarBackground);
        button.BorderBrush = selected ? Brush(_palette.ToolbarSelectedBorder) : Brush(_palette.ToolbarBackground);
        if (action is not null)
        {
            button.Click += (_, _) => action();
        }

        if (!string.IsNullOrWhiteSpace(automationId))
        {
            AutomationProperties.SetAutomationId(button, automationId);
        }

        Grid.SetColumn(button, column);
        toolbar.Children.Add(button);
    }

    private void AddToolbarButton(Grid toolbar, int column, string glyph, string tooltip, HeaderFilter filter)
    {
        var button = new ToggleButton
        {
            Width = 42,
            Height = 38,
            Padding = new Thickness(0),
            Foreground = Brush(_palette.ButtonForeground),
            Content = new FontIcon
            {
                Glyph = glyph,
                FontFamily = new FontFamily("Segoe Fluent Icons"),
                FontSize = 18
            }
        };
        ToolTipService.SetToolTip(button, tooltip);
        AutomationProperties.SetName(button, tooltip);
        AutomationProperties.SetAutomationId(button, $"RichQuickMenuFilter{filter}");
        button.Margin = new Thickness(2, 0, 8, 0);
        button.Click += (_, _) =>
        {
            SetFilter(filter);
            UpdateToolbarSelection();
        };
        _filterButtons[filter] = button;
        Grid.SetColumn(button, column);
        toolbar.Children.Add(button);
        UpdateToolbarButton(button, filter == _activeFilter);
    }

    private void UpdateToolbarSelection()
    {
        foreach (var (filter, button) in _filterButtons)
        {
            UpdateToolbarButton(button, filter == _activeFilter);
        }

        if (_backButton is not null)
        {
            _backButton.Visibility = _navigationStack.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
            _backButton.IsEnabled = _navigationStack.Count > 0;
        }
    }

    private void UpdateToolbarButton(Button button, bool selected)
    {
        button.Background = selected ? Brush(_palette.ToolbarSelectedBackground) : Brush(_palette.ToolbarBackground);
        button.BorderBrush = selected ? Brush(_palette.ToolbarSelectedBorder) : Brush(_palette.ToolbarBackground);
    }

    private void UpdateToolbarButton(ToggleButton button, bool selected)
    {
        button.IsChecked = selected;
        button.Background = selected ? Brush(_palette.ToolbarSelectedBackground) : Brush(_palette.ToolbarBackground);
        button.BorderBrush = selected ? Brush(_palette.ToolbarSelectedBorder) : Brush(_palette.ToolbarBackground);
    }

    private void AddPreviewAction(Grid actions, int column, string glyph, string tooltip, Action action)
    {
        var button = IconButton(glyph, tooltip);
        AutomationProperties.SetAutomationId(button, $"RichQuickMenuPreviewAction_{column}");
        button.Height = 42;
        button.Background = Brush(_palette.PreviewActionBackground);
        button.BorderBrush = Brush(_palette.PreviewActionBorder);
        button.Click += (_, _) => action();
        Grid.SetColumn(button, column);
        actions.Children.Add(button);
    }

    private Button IconButton(string glyph, string tooltip)
    {
        var button = new Button
        {
            Width = 42,
            Height = 38,
            Padding = new Thickness(0),
            Foreground = Brush(_palette.ButtonForeground),
            Content = new FontIcon
            {
                Glyph = glyph,
                FontFamily = new FontFamily("Segoe Fluent Icons"),
                FontSize = 18
            }
        };
        ToolTipService.SetToolTip(button, tooltip);
        AutomationProperties.SetName(button, tooltip);
        return button;
    }

    private static IconElement? CreateOptionIcon(QuickMenuPasteOption option)
    {
        if (string.IsNullOrWhiteSpace(option.IconGlyph))
        {
            return null;
        }

        return new FontIcon
        {
            Glyph = option.IconGlyph,
            FontFamily = new FontFamily(option.IconFontFamily ?? "Segoe Fluent Icons"),
            FontSize = option.IconFontFamily?.Equals("Segoe UI", StringComparison.OrdinalIgnoreCase) == true ? 13 : 12
        };
    }

    private TextBlock Text(string text, double size, double opacity, Windows.UI.Text.FontWeight? weight = null)
    {
        return new TextBlock
        {
            Text = text,
            FontSize = size,
            FontWeight = weight ?? Microsoft.UI.Text.FontWeights.Normal,
            Foreground = Brush(_palette.TextForeground),
            Opacity = opacity,
            TextTrimming = TextTrimming.CharacterEllipsis,
            MaxLines = 1
        };
    }

    private TextBlock Text(double size, double opacity) => Text(string.Empty, size, opacity);

    private static SolidColorBrush Brush(ThemeColor color) => color.ToBrush();

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int attributeValue, int attributeSize);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetWindowPos(
        IntPtr hWnd,
        IntPtr hWndInsertAfter,
        int x,
        int y,
        int cx,
        int cy,
        uint uFlags);

    [DllImport("gdi32.dll", SetLastError = true)]
    private static extern IntPtr CreateRoundRectRgn(int left, int top, int right, int bottom, int widthEllipse, int heightEllipse);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern int SetWindowRgn(IntPtr hWnd, IntPtr hRgn, bool redraw);

    [DllImport("gdi32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool DeleteObject(IntPtr hObject);

    private static string TrimText(string text, int max)
    {
        if (string.IsNullOrWhiteSpace(text) || text.Length <= max)
        {
            return text;
        }

        return $"{text[..Math.Max(0, max - 1)]}...";
    }

    private string CreateItemSubtitle(QuickMenuItem item)
    {
        if (_showCapturedAt && item.CapturedAt is { } capturedAt)
        {
            var relativeTime = CreateRelativeTime(capturedAt);
            return string.IsNullOrWhiteSpace(item.Subtitle)
                ? relativeTime
                : $"{relativeTime} · {item.Subtitle}";
        }

        return item.Subtitle;
    }

    private string CreateRelativeTime(DateTimeOffset capturedAt)
    {
        var elapsed = DateTimeOffset.UtcNow - capturedAt.ToUniversalTime();
        if (elapsed.TotalSeconds < 5)
        {
            return _relativeTimeJustNow;
        }

        if (elapsed.TotalSeconds < 60)
        {
            return string.Format(_culture, _relativeTimeSecondsAgoFormat, Math.Max(1, (int)elapsed.TotalSeconds));
        }

        if (elapsed.TotalMinutes < 60)
        {
            return string.Format(_culture, _relativeTimeMinutesAgoFormat, Math.Max(1, (int)elapsed.TotalMinutes));
        }

        return elapsed.TotalHours < 24
            ? string.Format(_culture, _relativeTimeHoursAgoFormat, Math.Max(1, (int)elapsed.TotalHours))
            : capturedAt.LocalDateTime.ToString("g", _culture);
    }

    private static string CreatePreviewMeta(QuickMenuItem item, int byteLength)
    {
        var size = byteLength >= 1024 * 1024
            ? $"{byteLength / 1024d / 1024d:0.0} MB"
            : $"{Math.Max(1, byteLength / 1024)} KB";
        return $"{TrimText(item.Title, 18)}    {size}";
    }

    private static string GetFallbackGlyph(QuickMenuItem item)
    {
        return item.IsFolder
            ? "\uE8B7"
            : item.KindLabel.Equals("Image", StringComparison.OrdinalIgnoreCase)
            ? "\uEB9F"
            : item.KindLabel.Equals("Link", StringComparison.OrdinalIgnoreCase)
                ? "\uE71B"
                : item.KindLabel.Equals("Code", StringComparison.OrdinalIgnoreCase)
                    ? "\uE943"
                    : "\uE8A5";
    }

    private static bool IsImageItem(QuickMenuItem item)
    {
        return item.KindLabel.Equals("Image", StringComparison.OrdinalIgnoreCase)
            || item.KindLabel == "I"
            || item.HasIconImage;
    }

    private static bool MatchesShortcut(string shortcut, VirtualKey key, bool ctrl, bool hasNonCtrlShortcutModifier)
    {
        if (string.IsNullOrWhiteSpace(shortcut))
        {
            return false;
        }

        var normalized = shortcut.Trim();
        var requiresCtrl = normalized.StartsWith("Ctrl+", StringComparison.OrdinalIgnoreCase);
        var keyText = requiresCtrl ? normalized[5..] : normalized;
        return !hasNonCtrlShortcutModifier
            && ctrl == requiresCtrl
            && Enum.TryParse<VirtualKey>(keyText, ignoreCase: true, out var parsedKey)
            && parsedKey == key;
    }

    private static bool MatchesShortcut(int key, bool ctrl, bool hasNonCtrlShortcutModifier, string shortcut)
    {
        if (string.IsNullOrWhiteSpace(shortcut))
        {
            return false;
        }

        var normalized = shortcut.Trim();
        var requiresCtrl = normalized.StartsWith("Ctrl+", StringComparison.OrdinalIgnoreCase);
        var keyText = requiresCtrl ? normalized[5..] : normalized;
        return !hasNonCtrlShortcutModifier
            && ctrl == requiresCtrl
            && Enum.TryParse<VirtualKey>(keyText, ignoreCase: true, out var parsedKey)
            && (int)parsedKey == key;
    }

    private static async Task SetImageSourceAsync(Image image, QuickMenuItem item)
    {
        try
        {
            var bytes = await item.GetIconImageBytesAsync();
            if (!image.IsLoaded || bytes is not { Length: > 0 })
            {
                return;
            }

            var bitmap = await CreateBitmapImageAsync(bytes, decodePixelWidth: 180);
            if (image.IsLoaded)
            {
                image.Source = bitmap;
            }
        }
        catch (Exception exception)
        {
            AppDiagnostics.Log(exception, "Rich quick menu thumbnail");
        }
    }

    private static async Task<BitmapImage> CreateBitmapImageAsync(byte[] bytes, int decodePixelWidth = 0)
    {
        var bitmap = new BitmapImage();
        if (decodePixelWidth > 0)
        {
            bitmap.DecodePixelWidth = decodePixelWidth;
        }

        using var stream = new InMemoryRandomAccessStream();
        using (var writer = new DataWriter(stream.GetOutputStreamAt(0)))
        {
            writer.WriteBytes(bytes);
            await writer.StoreAsync();
            await writer.FlushAsync();
        }

        stream.Seek(0);
        await bitmap.SetSourceAsync(stream);
        return bitmap;
    }
}
