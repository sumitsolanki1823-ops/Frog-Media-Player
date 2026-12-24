using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shell;
using System.Windows.Threading;
using FrogPlayer.App.Dialogs;
using FrogPlayer.App.Interop;
using FrogPlayer.AudioEngine;
using FrogPlayer.Domain.Media;
using FrogPlayer.Domain.Playback;
using FrogPlayer.Input;
using FrogPlayer.MediaEngine;
using FrogPlayer.UI.ViewModels;
using FrogPlayer.VideoEngine;
using Microsoft.Win32;

namespace FrogPlayer.App;

public partial class MainWindow : Window
{
    private readonly MainPlayerViewModel _viewModel;
    private readonly ILibVlcPlayerProvider _playerProvider;
    private readonly IKeybindingService _keybindings;
    private WindowState _restoreWindowState = WindowState.Normal;
    private WindowStyle _restoreWindowStyle = WindowStyle.SingleBorderWindow;
    private ResizeMode _restoreResizeMode = ResizeMode.CanResize;
    private readonly DispatcherTimer _fullscreenIdleTimer;
    private int _lastCursorX;
    private int _lastCursorY;
    private DateTime _lastFullscreenActivityUtc = DateTime.UtcNow;
    private bool _isVideoContextMenuOpen;
    private bool _isDraggingFullscreenPill;
    private Point _pillDragStart;
    private Point _pillOriginOffset;

    private EffectsDialog? _effectsDialog;
    private MediaInfoDialog? _mediaInfoDialog;
    private OpenMediaDialog? _openMediaDialog;
    private PreferencesDialog? _preferencesDialog;
    private LibraryDialog? _libraryDialog;
    private MessagesDialog? _messagesDialog;
    private ShortcutsDialog? _shortcutsDialog;
    private AboutDialog? _aboutDialog;

    private bool _lastTaskbarPlaying;
    private bool _lastTaskbarMuted;
    private bool _taskbarIconsInitialized;
    private static readonly DrawingImage ThumbPlayIcon = BuildThumbIcon("#2563EB", "M 4,2 L 14,8 L 4,14 Z", withPen: false);
    private static readonly DrawingImage ThumbPauseIcon = BuildThumbIcon("#2563EB", "M 3,2 H 6.5 V 14 H 3 Z M 9.5,2 H 13 V 14 H 9.5 Z", withPen: false);
    private static readonly DrawingImage ThumbUnmutedIcon = BuildThumbIcon("#475569", "M 2,5.5 H 5.5 L 10,2 V 14 L 5.5,10.5 H 2 Z M 11.5,4.5 L 14,8 L 11.5,11.5 L 11.5,9.5 L 12.6,8 L 11.5,6.5 Z", withPen: false);
    private static readonly DrawingImage ThumbMutedIcon = BuildThumbIcon("#EF4444", "M 2,5.5 H 5.5 L 10,2 V 14 L 5.5,10.5 H 2 Z M 11.5,5 L 14.5,11 M 14.5,5 L 11.5,11", withPen: true);

    private Rect _restoreMiniBounds;
    private double _restoreMinWidth;
    private double _restoreMinHeight;
    private bool _restoreMiniTopmost;
    private WindowState _restoreMiniWindowState = WindowState.Normal;

    public MainWindow(
        MainPlayerViewModel viewModel,
        ILibVlcPlayerProvider playerProvider,
        IKeybindingService keybindings)
    {
        ArgumentNullException.ThrowIfNull(viewModel);
        ArgumentNullException.ThrowIfNull(playerProvider);
        ArgumentNullException.ThrowIfNull(keybindings);

        InitializeComponent();
        _viewModel = viewModel;
        _playerProvider = playerProvider;
        _keybindings = keybindings;
        DataContext = _viewModel;

        SourceInitialized += (_, _) => ApplyWindowThemeBackdrop(this);
        Loaded += MainWindow_Loaded;
        Closed += MainWindow_Closed;
        _fullscreenIdleTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(150) };
        _fullscreenIdleTimer.Tick += FullscreenIdleTimer_Tick;
        _viewModel.Transport.PropertyChanged += Transport_PropertyChanged;
        _viewModel.Settings.PropertyChanged += Settings_PropertyChanged;
        _viewModel.PropertyChanged += ViewModel_PropertyChanged;
        _viewModel.CloseRequested += ViewModel_CloseRequested;
    }

    private void MainWindow_Loaded(object sender, RoutedEventArgs e)
    {
        ClampToWorkArea();
        VideoSurface.MediaPlayer = _playerProvider.NativeMediaPlayer;
        ApplyWindowThemeBackdrop(this);
        UpdateTaskbarProgress();
    }

    private void ApplyWindowThemeBackdrop(Window win) =>
        WindowsSystemInterop.ApplyMicaAndDarkTitleBar(
            win,
            !string.Equals(_viewModel.Settings.SelectedTheme, "FrogLight", StringComparison.Ordinal));

    private void ClampToWorkArea()
    {
        var work = SystemParameters.WorkArea;
        if (Width > work.Width - 16)
        {
            Width = Math.Max(MinWidth, work.Width - 16);
        }

        if (Height > work.Height - 16)
        {
            Height = Math.Max(MinHeight, work.Height - 16);
        }

        Left = work.Left + Math.Max(0, (work.Width - Width) / 2.0);
        Top = work.Top + Math.Max(0, (work.Height - Height) / 2.0);
    }

    private void MainWindow_Closed(object? sender, EventArgs e)
    {
        _fullscreenIdleTimer.Stop();
        _fullscreenIdleTimer.Tick -= FullscreenIdleTimer_Tick;
        Mouse.OverrideCursor = null;
        _viewModel.Transport.PropertyChanged -= Transport_PropertyChanged;
        _viewModel.Settings.PropertyChanged -= Settings_PropertyChanged;
        _viewModel.PropertyChanged -= ViewModel_PropertyChanged;
        _viewModel.CloseRequested -= ViewModel_CloseRequested;
        WindowsSystemInterop.SetPlaybackSleepPrevention(false);
        VideoSurface.MediaPlayer = null;
    }

    private void ViewModel_CloseRequested(object? sender, EventArgs e) => Close();

    private void Settings_PropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(SettingsViewModel.SelectedTheme))
        {
            ApplyWindowThemeBackdrop(this);
            foreach (Window owned in OwnedWindows)
            {
                ApplyWindowThemeBackdrop(owned);
            }
        }
    }

    private void ViewModel_PropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(MainPlayerViewModel.IsMiniMode))
        {
            ApplyMiniMode(_viewModel.IsMiniMode);
        }
    }

    private void ApplyMiniMode(bool enable)
    {
        if (enable)
        {
            if (_viewModel.Transport.IsFullscreen)
            {
                _viewModel.Transport.ToggleFullscreenCommand.Execute(null);
            }

            _restoreMiniWindowState = WindowState;
            _restoreMiniBounds = new Rect(Left, Top, Width, Height);
            _restoreMinWidth = MinWidth;
            _restoreMinHeight = MinHeight;
            _restoreMiniTopmost = Topmost;

            WindowState = WindowState.Normal;
            MinWidth = 360;
            MinHeight = 230;
            Width = 440;
            Height = 275;
            var work = SystemParameters.WorkArea;
            Left = work.Right - Width - 20;
            Top = work.Bottom - Height - 20;
            Topmost = true;
            _viewModel.ShowOsd("Compact Mini Mode (Ctrl+Shift+M to exit)");
        }
        else
        {
            Topmost = _restoreMiniTopmost;
            MinWidth = _restoreMinWidth > 0 ? _restoreMinWidth : 720;
            MinHeight = _restoreMinHeight > 0 ? _restoreMinHeight : 480;
            if (_restoreMiniBounds.Width > 0 && _restoreMiniBounds.Height > 0)
            {
                Left = _restoreMiniBounds.Left;
                Top = _restoreMiniBounds.Top;
                Width = _restoreMiniBounds.Width;
                Height = _restoreMiniBounds.Height;
            }

            WindowState = _restoreMiniWindowState;
        }
    }

    private void Transport_PropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(TransportViewModel.IsFullscreen))
        {
            ApplyFullscreenState(_viewModel.Transport.IsFullscreen);
        }
        else if (e.PropertyName == nameof(TransportViewModel.PlaybackState))
        {
            var isPlaying = _viewModel.Transport.PlaybackState == PlaybackState.Playing;
            WindowsSystemInterop.SetPlaybackSleepPrevention(isPlaying);
            UpdateTaskbarProgress();
            if (_viewModel.Transport.PlaybackState is PlaybackState.Stopped or PlaybackState.Error)
            {
                FullscreenPillTransform.X = 0;
                FullscreenPillTransform.Y = 0;
                _viewModel.IsFullscreenControlsVisible = false;
            }
        }
        else if (e.PropertyName is nameof(TransportViewModel.PositionSeconds)
                 or nameof(TransportViewModel.DurationSeconds)
                 or nameof(TransportViewModel.IsMuted))
        {
            UpdateTaskbarProgress();
        }
    }

    private void UpdateTaskbarProgress()
    {
        if (AppTaskbarItem is null)
        {
            return;
        }

        var state = _viewModel.Transport.PlaybackState;
        AppTaskbarItem.ProgressState = state switch
        {
            PlaybackState.Playing => TaskbarItemProgressState.Normal,
            PlaybackState.Paused => TaskbarItemProgressState.Paused,
            PlaybackState.Opening or PlaybackState.Buffering => TaskbarItemProgressState.Indeterminate,
            PlaybackState.Error => TaskbarItemProgressState.Error,
            _ => TaskbarItemProgressState.None,
        };

        var duration = _viewModel.Transport.DurationSeconds;
        var position = _viewModel.Transport.PositionSeconds;
        AppTaskbarItem.ProgressValue = duration > 0
            ? Math.Clamp(position / duration, 0.0, 1.0)
            : 0.0;

        var isPlaying = state == PlaybackState.Playing;
        var isMuted = _viewModel.Transport.IsMuted;
        if (!_taskbarIconsInitialized || isPlaying != _lastTaskbarPlaying)
        {
            _lastTaskbarPlaying = isPlaying;
            ThumbPlayPauseButton.Description = isPlaying ? "Pause" : "Play";
            ThumbPlayPauseButton.ImageSource = isPlaying ? ThumbPauseIcon : ThumbPlayIcon;
        }

        if (!_taskbarIconsInitialized || isMuted != _lastTaskbarMuted)
        {
            _lastTaskbarMuted = isMuted;
            ThumbMuteButton.Description = isMuted ? "Unmute" : "Mute";
            ThumbMuteButton.ImageSource = isMuted ? ThumbMutedIcon : ThumbUnmutedIcon;
        }

        _taskbarIconsInitialized = true;
    }

    private static DrawingImage BuildThumbIcon(string brushHex, string geometryData, bool withPen)
    {
        var group = new DrawingGroup();
        group.Children.Add(new GeometryDrawing(Brushes.Transparent, null, Geometry.Parse("M 0,0 L 16,0 L 16,16 L 0,16 Z")));
        var brush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(brushHex));
        var pen = withPen ? new Pen(brush, 1.4) : null;
        group.Children.Add(new GeometryDrawing(brush, pen, Geometry.Parse(geometryData)));
        var img = new DrawingImage(group);
        img.Freeze();
        return img;
    }

    private async void ThumbPlayPauseButton_Click(object? sender, EventArgs e)
    {
        if (_viewModel.Transport.PlayPauseCommand.CanExecute(null))
        {
            await _viewModel.Transport.PlayPauseCommand.ExecuteAsync(null);
        }
    }

    private async void ThumbPrevButton_Click(object? sender, EventArgs e) =>
        await _viewModel.Playlist.PreviousCommand.ExecuteAsync(null);

    private async void ThumbNextButton_Click(object? sender, EventArgs e) =>
        await _viewModel.Playlist.NextCommand.ExecuteAsync(null);

    private void ThumbMuteButton_Click(object? sender, EventArgs e) =>
        _viewModel.Transport.ToggleMuteCommand.Execute(null);

    private void SleepTimerPreset_Click(object sender, RoutedEventArgs e)
    {
        var minutes = ParseTagIndex(sender, 30);
        _viewModel.StartSleepTimer(TimeSpan.FromMinutes(minutes));
    }

    private void SleepTimerEndOfTrack_Click(object sender, RoutedEventArgs e) =>
        _viewModel.StartSleepAfterCurrentTrack();

    private void SleepTimerAction_Click(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: string raw } && Enum.TryParse<SleepTimerAction>(raw, out var action))
        {
            _viewModel.SetSleepTimerAction(action);
        }
    }

    private async void MainWindow_StateChanged(object? sender, EventArgs e)
    {
        await _viewModel.HandleWindowMinimizedStateAsync(WindowState == WindowState.Minimized);
    }

    private void MainWindow_Deactivated(object? sender, EventArgs e)
    {
        Mouse.OverrideCursor = null;
    }

    private void ApplyFullscreenState(bool fullscreen)
    {
        if (fullscreen)
        {
            _restoreWindowState = WindowState;
            _restoreWindowStyle = WindowStyle;
            _restoreResizeMode = ResizeMode;

            if (WindowState == WindowState.Maximized)
            {
                WindowState = WindowState.Normal;
            }

            WindowStyle = WindowStyle.None;
            ResizeMode = ResizeMode.NoResize;
            WindowState = WindowState.Maximized;

            FullscreenPillTransform.X = 0;
            FullscreenPillTransform.Y = 0;
            if (WindowsSystemInterop.TryGetCursorPosition(out var cx, out var cy))
            {
                _lastCursorX = cx;
                _lastCursorY = cy;
            }

            WakeFullscreenController();
            _fullscreenIdleTimer.Start();
            _viewModel.ShowOsd("Fullscreen (Esc / F to exit)");
        }
        else
        {
            _fullscreenIdleTimer.Stop();
            Mouse.OverrideCursor = null;
            _viewModel.IsFullscreenControlsVisible = false;
            ResizeMode = _restoreResizeMode;
            WindowStyle = _restoreWindowStyle;
            WindowState = _restoreWindowState;
        }
    }

    private void WakeFullscreenController()
    {
        _lastFullscreenActivityUtc = DateTime.UtcNow;
        Mouse.OverrideCursor = null;
        if (_viewModel.Transport.IsFullscreen)
        {
            _viewModel.IsFullscreenControlsVisible = _viewModel.Settings.ShowFullscreenController;
        }
    }

    private void FullscreenIdleTimer_Tick(object? sender, EventArgs e)
    {
        if (!_viewModel.Transport.IsFullscreen)
        {
            _fullscreenIdleTimer.Stop();
            Mouse.OverrideCursor = null;
            _viewModel.IsFullscreenControlsVisible = false;
            return;
        }

        if (WindowsSystemInterop.TryGetCursorPosition(out var x, out var y))
        {
            if (Math.Abs(x - _lastCursorX) + Math.Abs(y - _lastCursorY) >= 4)
            {
                _lastCursorX = x;
                _lastCursorY = y;
                WakeFullscreenController();
                return;
            }
        }

        if (_isVideoContextMenuOpen ||
            _isDraggingFullscreenPill ||
            _viewModel.Transport.IsUserScrubbing ||
            FullscreenControllerPill.IsMouseOver ||
            !WindowsSystemInterop.IsWindowOrOwnedActive(this))
        {
            _lastFullscreenActivityUtc = DateTime.UtcNow;
            Mouse.OverrideCursor = null;
            return;
        }

        var timeoutMs = Math.Clamp(_viewModel.Settings.MouseHideTimeoutMs, 500, 15000);
        if ((DateTime.UtcNow - _lastFullscreenActivityUtc).TotalMilliseconds >= timeoutMs)
        {
            _viewModel.IsFullscreenControlsVisible = false;
            if (_viewModel.Transport.PlaybackState is not (PlaybackState.Stopped or PlaybackState.Error))
            {
                Mouse.OverrideCursor = Cursors.None;
            }
        }
    }

    private void VideoStage_PreviewMouseMove(object sender, MouseEventArgs e)
    {
        if (_viewModel.Transport.IsFullscreen)
        {
            WakeFullscreenController();
        }
    }

    private void FullscreenControllerPill_MouseEnter(object sender, MouseEventArgs e)
    {
        WakeFullscreenController();
    }

    private void FullscreenPillHandle_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ClickCount == 2)
        {
            FullscreenPillTransform.X = 0;
            FullscreenPillTransform.Y = 0;
            e.Handled = true;
            return;
        }

        if (sender is IInputElement el)
        {
            _isDraggingFullscreenPill = true;
            _pillDragStart = e.GetPosition(VideoStageGrid);
            _pillOriginOffset = new Point(FullscreenPillTransform.X, FullscreenPillTransform.Y);
            el.CaptureMouse();
            e.Handled = true;
        }
    }

    private void FullscreenPillHandle_MouseMove(object sender, MouseEventArgs e)
    {
        if (!_isDraggingFullscreenPill || e.LeftButton != MouseButtonState.Pressed)
        {
            return;
        }

        var cur = e.GetPosition(VideoStageGrid);
        FullscreenPillTransform.X = _pillOriginOffset.X + (cur.X - _pillDragStart.X);
        FullscreenPillTransform.Y = Math.Min(20.0, _pillOriginOffset.Y + (cur.Y - _pillDragStart.Y));
    }

    private void FullscreenPillHandle_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (_isDraggingFullscreenPill && sender is IInputElement el)
        {
            _isDraggingFullscreenPill = false;
            el.ReleaseMouseCapture();
            e.Handled = true;
        }
    }

    private T ShowOrActivatePopup<T>(Func<T?> getter, Action<T?> setter, Func<T> factory) where T : Window
    {
        var existing = getter();
        if (existing is { IsLoaded: true })
        {
            existing.Activate();
            return existing;
        }

        var win = factory();
        win.Owner = this;
        var work = SystemParameters.WorkArea;
        if (win.Width > work.Width - 24)
        {
            win.Width = Math.Max(win.MinWidth, work.Width - 24);
        }

        if (win.Height > work.Height - 24)
        {
            win.Height = Math.Max(win.MinHeight, work.Height - 24);
        }

        win.Closed += (_, _) =>
        {
            if (ReferenceEquals(getter(), win))
            {
                setter(null);
            }
        };
        win.Loaded += (_, _) => ApplyWindowThemeBackdrop(win);
        win.PreviewKeyDown += (_, args) =>
        {
            if (args.Key == Key.Escape)
            {
                args.Handled = true;
                win.Close();
            }
        };
        setter(win);
        win.Show();
        return win;
    }

    private static int ParseTagIndex(object sender, int fallback = 0) =>
        sender is FrameworkElement { Tag: string raw } && int.TryParse(raw, CultureInfo.InvariantCulture, out var idx)
            ? idx
            : fallback;

    private void OpenEffectsPopup_Click(object sender, RoutedEventArgs e)
    {
        _viewModel.EffectsTabIndex = ParseTagIndex(sender);
        ShowOrActivatePopup(() => _effectsDialog, w => _effectsDialog = w, () => new EffectsDialog(_viewModel));
    }

    private void OpenMediaInfoPopup_Click(object sender, RoutedEventArgs e)
    {
        var tab = ParseTagIndex(sender);
        var dlg = ShowOrActivatePopup(() => _mediaInfoDialog, w => _mediaInfoDialog = w, () => new MediaInfoDialog(_viewModel, tab));
        dlg.SelectTab(tab);
    }

    private void OpenMediaPopupTab_Click(object sender, RoutedEventArgs e)
    {
        var tab = ParseTagIndex(sender);
        var dlg = ShowOrActivatePopup(() => _openMediaDialog, w => _openMediaDialog = w, () => new OpenMediaDialog(_viewModel, tab));
        dlg.SelectTab(tab);
    }

    private void OpenPreferencesPopup_Click(object sender, RoutedEventArgs e) =>
        ShowOrActivatePopup(() => _preferencesDialog, w => _preferencesDialog = w, () => new PreferencesDialog(_viewModel, _keybindings));

    private void OpenLibraryPopup_Click(object sender, RoutedEventArgs e) =>
        ShowOrActivatePopup(() => _libraryDialog, w => _libraryDialog = w, () => new LibraryDialog(_viewModel));

    private void ThemeMenuItem_Click(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: string themeName })
        {
            _viewModel.Settings.SelectedTheme = themeName;
        }
    }

    private void AlwaysOnTopMenuItem_Changed(object sender, RoutedEventArgs e)
    {
        if (sender is MenuItem item)
        {
            Topmost = item.IsChecked;
        }
    }

    private void AspectRatioMenuItem_Click(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: string raw } && Enum.TryParse<AspectRatioMode>(raw, out var mode))
        {
            _viewModel.VideoControls.SelectedAspectRatio = mode;
        }
    }

    private void CropModeMenuItem_Click(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: string raw } && Enum.TryParse<VideoCropMode>(raw, out var mode))
        {
            _viewModel.VideoControls.SelectedCropMode = mode;
        }
    }

    private void ScaleModeMenuItem_Click(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: string raw } && Enum.TryParse<VideoScaleMode>(raw, out var mode))
        {
            _viewModel.VideoControls.SelectedScaleMode = mode;
        }
    }

    private void TransformMenuItem_Click(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: string raw } && Enum.TryParse<VideoTransformMode>(raw, out var mode))
        {
            _viewModel.VideoControls.SelectedVideoTransform = mode;
            _viewModel.ShowOsd($"Transform: {mode}");
        }
    }

    private void VisualizationMenuItem_Click(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: string raw } && Enum.TryParse<AudioVisualizationMode>(raw, out var mode))
        {
            _viewModel.VideoControls.SelectedVisualization = mode;
            _viewModel.ShowOsd($"Visualization: {mode}");
        }
    }

    private void DeinterlaceMenuItem_Click(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: string raw } && Enum.TryParse<DeinterlaceAlgorithm>(raw, out var mode))
        {
            _viewModel.VideoControls.SelectedDeinterlaceMode = mode;
            _viewModel.ShowOsd($"Deinterlace: {mode}");
        }
    }

    private void StereoModeMenuItem_Click(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: string raw } && Enum.TryParse<AudioChannelMode>(raw, out var mode))
        {
            _viewModel.VideoControls.SelectedAudioChannelMode = mode;
            _viewModel.ShowOsd($"Stereo Mode: {mode}");
        }
    }

    private void CinemaAudioModeMenuItem_Click(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: string mode } && !string.IsNullOrWhiteSpace(mode))
        {
            _viewModel.Settings.CinemaAudioMode = mode;
        }
    }

    private void ExitMenuItem_Click(object sender, RoutedEventArgs e) => Close();

    private void ShortcutsMenuItem_Click(object sender, RoutedEventArgs e) =>
        ShowOrActivatePopup(() => _shortcutsDialog, w => _shortcutsDialog = w, () => new ShortcutsDialog());

    private async void CheckForUpdatesMenuItem_Click(object sender, RoutedEventArgs e) =>
        await _viewModel.Update.CheckForUpdatesAsync(explicitCheck: true).ConfigureAwait(true);

    private void AboutMenuItem_Click(object sender, RoutedEventArgs e) =>
        ShowOrActivatePopup(() => _aboutDialog, w => _aboutDialog = w, () => new AboutDialog(() => _viewModel.Update.CheckForUpdatesAsync(explicitCheck: true)));

    private void MessagesMenuItem_Click(object sender, RoutedEventArgs e) =>
        ShowOrActivatePopup(() => _messagesDialog, w => _messagesDialog = w, () => new MessagesDialog(_viewModel));

    private void MediaMenu_SubmenuOpened(object sender, RoutedEventArgs e)
    {
        RecentMediaMenuItem.Items.Clear();
        if (_viewModel.RecentMedia.Count == 0)
        {
            RecentMediaMenuItem.Items.Add(new MenuItem { Header = "(No recent media)", IsEnabled = false });
            return;
        }

        foreach (var path in _viewModel.RecentMedia)
        {
            var entry = path;
            var item = new MenuItem { Header = Path.GetFileName(entry) is { Length: > 0 } name ? $"{name} — {entry}" : entry };
            item.Click += async (_, _) => await _viewModel.OpenFromClipboardTextAsync(entry);
            RecentMediaMenuItem.Items.Add(item);
        }

        RecentMediaMenuItem.Items.Add(new Separator());
        var clearItem = new MenuItem { Header = "Clear Recent Media" };
        clearItem.Click += (_, _) => _viewModel.ClearRecentMediaCommand.Execute(null);
        RecentMediaMenuItem.Items.Add(clearItem);
    }

    private void PlaybackMenu_SubmenuOpened(object sender, RoutedEventArgs e)
    {
        _viewModel.VideoControls.RefreshTracksCommand.Execute(null);
        PopulateTitleMenu(TitleMenuItem);
        PopulateChapterMenu(ChapterMenuItem);
        PopulateBookmarksMenu(BookmarksMenuItem);
        PopulateRendererMenu(RendererMenuItem);
    }

    private void PopulateTitleMenu(MenuItem target)
    {
        target.Items.Clear();
        if (_viewModel.VideoControls.Titles.Count == 0)
        {
            target.Items.Add(new MenuItem { Header = "(No titles)", IsEnabled = false });
            return;
        }

        foreach (var t in _viewModel.VideoControls.Titles)
        {
            var captured = t;
            var mi = new MenuItem
            {
                Header = captured.Name,
                IsChecked = _viewModel.VideoControls.SelectedTitle?.Index == captured.Index,
            };
            mi.Click += (_, _) => _viewModel.VideoControls.SelectedTitle = captured;
            target.Items.Add(mi);
        }
    }

    private void PopulateChapterMenu(MenuItem target)
    {
        target.Items.Clear();
        if (_viewModel.VideoControls.Chapters.Count == 0)
        {
            target.Items.Add(new MenuItem { Header = "(No chapters)", IsEnabled = false });
            return;
        }

        foreach (var c in _viewModel.VideoControls.Chapters)
        {
            var captured = c;
            var mi = new MenuItem
            {
                Header = $"{captured.Name} ({captured.StartTime.ToString(@"hh\:mm\:ss", CultureInfo.InvariantCulture)})",
                IsChecked = _viewModel.VideoControls.SelectedChapter?.Index == captured.Index,
            };
            mi.Click += (_, _) => _viewModel.VideoControls.SelectedChapter = captured;
            target.Items.Add(mi);
        }

        target.Items.Add(new Separator());
        target.Items.Add(new MenuItem { Header = "Previous Chapter", InputGestureText = "Shift+P", Command = _viewModel.VideoControls.PreviousChapterCommand });
        target.Items.Add(new MenuItem { Header = "Next Chapter", InputGestureText = "Shift+N", Command = _viewModel.VideoControls.NextChapterCommand });
    }

    private void PopulateBookmarksMenu(MenuItem target)
    {
        target.Items.Clear();
        target.Items.Add(new MenuItem
        {
            Header = "Create Bookmark",
            InputGestureText = "Ctrl+B",
            Command = _viewModel.VideoControls.AddBookmarkCommand,
        });

        if (_viewModel.VideoControls.Bookmarks.Count > 0)
        {
            target.Items.Add(new Separator());
            foreach (var bm in _viewModel.VideoControls.Bookmarks)
            {
                var captured = bm;
                var mi = new MenuItem { Header = captured.Label };
                mi.Click += async (_, _) => await _viewModel.VideoControls.JumpToBookmarkCommand.ExecuteAsync(captured);
                target.Items.Add(mi);
            }

            target.Items.Add(new Separator());
            target.Items.Add(new MenuItem { Header = "Clear Bookmarks", Command = _viewModel.VideoControls.ClearBookmarksCommand });
        }
    }

    private void PopulateRendererMenu(MenuItem target)
    {
        target.Items.Clear();
        var localItem = new MenuItem
        {
            Header = "Local PC",
            IsChecked = _viewModel.VideoControls.SelectedRenderer is null,
        };
        localItem.Click += (_, _) => _viewModel.VideoControls.ClearRendererCommand.Execute(null);
        target.Items.Add(localItem);

        foreach (var r in _viewModel.VideoControls.Renderers)
        {
            var captured = r;
            var mi = new MenuItem
            {
                Header = $"{captured.Name} ({captured.Type})",
                IsChecked = _viewModel.VideoControls.SelectedRenderer?.Name == captured.Name,
            };
            mi.Click += (_, _) => _viewModel.VideoControls.SelectedRenderer = captured;
            target.Items.Add(mi);
        }

        target.Items.Add(new Separator());
        var scanItem = new MenuItem { Header = "Scan LAN Renderers..." };
        scanItem.Click += async (_, _) => await _viewModel.VideoControls.DiscoverRenderersCommand.ExecuteAsync(null);
        target.Items.Add(scanItem);
    }

    private void AudioMenu_SubmenuOpened(object sender, RoutedEventArgs e)
    {
        _viewModel.VideoControls.RefreshTracksCommand.Execute(null);
        _viewModel.VideoControls.RefreshAudioDevicesCommand.Execute(null);
        PopulateAudioTrackMenu(AudioTrackMenuItem);
        PopulateAudioDeviceMenu(AudioDeviceMenuItem);
    }

    private void PopulateAudioTrackMenu(MenuItem target)
    {
        target.Items.Clear();
        if (_viewModel.VideoControls.AudioTracks.Count == 0)
        {
            target.Items.Add(new MenuItem { Header = "(No audio tracks)", IsEnabled = false });
            return;
        }

        foreach (var track in _viewModel.VideoControls.AudioTracks)
        {
            var captured = track;
            var mi = new MenuItem
            {
                Header = captured.Label,
                IsChecked = _viewModel.VideoControls.SelectedAudioTrack?.Id == captured.Id,
            };
            mi.Click += (_, _) => _viewModel.VideoControls.SelectedAudioTrack = captured;
            target.Items.Add(mi);
        }
    }

    private void PopulateAudioDeviceMenu(MenuItem target)
    {
        target.Items.Clear();
        if (_viewModel.VideoControls.AudioDevices.Count == 0)
        {
            target.Items.Add(new MenuItem { Header = "(No WASAPI devices reported)", IsEnabled = false });
            return;
        }

        foreach (var dev in _viewModel.VideoControls.AudioDevices)
        {
            var captured = dev;
            var mi = new MenuItem
            {
                Header = captured.Name,
                IsChecked = _viewModel.VideoControls.SelectedAudioDevice?.Id == captured.Id || captured.IsDefault,
            };
            mi.Click += (_, _) => _viewModel.VideoControls.SelectedAudioDevice = captured;
            target.Items.Add(mi);
        }
    }

    private void VideoMenu_SubmenuOpened(object sender, RoutedEventArgs e)
    {
        _viewModel.VideoControls.RefreshTracksCommand.Execute(null);
        PopulateVideoTrackMenu(VideoTrackMenuItem);
        PopulateQualityMenu(QualityMenuItem);
    }

    private void PopulateQualityMenu(MenuItem target)
    {
        target.Items.Clear();
        if (_viewModel.Streaming.AvailableQualities.Count == 0)
        {
            target.Items.Add(new MenuItem { Header = "(No online stream active)", IsEnabled = false });
            return;
        }

        foreach (var q in _viewModel.Streaming.AvailableQualities)
        {
            var captured = q;
            var mi = new MenuItem
            {
                Header = captured.IsAutoOption ? captured.Label : $"{captured.Label} ({captured.FormattedSize})",
                IsChecked = string.Equals(_viewModel.Streaming.SelectedQuality?.Key, captured.Key, StringComparison.OrdinalIgnoreCase),
            };
            mi.Click += async (_, _) => await _viewModel.Streaming.SwitchQualityCommand.ExecuteAsync(captured);
            target.Items.Add(mi);
        }
    }

    private void PopulateVideoTrackMenu(MenuItem target)
    {
        target.Items.Clear();
        if (_viewModel.VideoControls.VideoTracks.Count == 0)
        {
            target.Items.Add(new MenuItem { Header = "(No video tracks)", IsEnabled = false });
            return;
        }

        foreach (var vt in _viewModel.VideoControls.VideoTracks)
        {
            var captured = vt;
            var mi = new MenuItem
            {
                Header = captured.Label,
                IsChecked = _viewModel.VideoControls.SelectedVideoTrack?.Id == captured.Id,
            };
            mi.Click += (_, _) => _viewModel.VideoControls.SelectedVideoTrack = captured;
            target.Items.Add(mi);
        }
    }

    private void SubtitleMenu_SubmenuOpened(object sender, RoutedEventArgs e)
    {
        _viewModel.VideoControls.RefreshTracksCommand.Execute(null);
        PopulateSubtitleTrackMenu(SubTrackMenuItem);
    }

    private void PopulateSubtitleTrackMenu(MenuItem target)
    {
        target.Items.Clear();
        if (_viewModel.VideoControls.SubtitleTracks.Count == 0)
        {
            target.Items.Add(new MenuItem { Header = "(No subtitle tracks)", IsEnabled = false });
            return;
        }

        foreach (var st in _viewModel.VideoControls.SubtitleTracks)
        {
            var captured = st;
            var mi = new MenuItem
            {
                Header = captured.Label,
                IsChecked = _viewModel.VideoControls.SelectedSubtitleTrack?.Id == captured.Id,
            };
            mi.Click += (_, _) => _viewModel.VideoControls.SelectedSubtitleTrack = captured;
            target.Items.Add(mi);
        }
    }

    private void VideoContextMenu_Opened(object sender, RoutedEventArgs e)
    {
        _isVideoContextMenuOpen = true;
        WakeFullscreenController();
        _viewModel.VideoControls.RefreshTracksCommand.Execute(null);
        _viewModel.VideoControls.RefreshAudioDevicesCommand.Execute(null);
        PopulateTitleMenu(CtxTitleMenuItem);
        PopulateChapterMenu(CtxChapterMenuItem);
        PopulateBookmarksMenu(CtxBookmarksMenuItem);
        PopulateAudioTrackMenu(CtxAudioTrackMenuItem);
        PopulateAudioDeviceMenu(CtxAudioDeviceMenuItem);
        PopulateVideoTrackMenu(CtxVideoTrackMenuItem);
        PopulateQualityMenu(CtxQualityMenuItem);
        PopulateSubtitleTrackMenu(CtxSubTrackMenuItem);
    }

    private void VideoContextMenu_Closed(object sender, RoutedEventArgs e)
    {
        _isVideoContextMenuOpen = false;
        WakeFullscreenController();
    }

    private void VideoStage_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ClickCount == 2)
        {
            _viewModel.Transport.ToggleFullscreenCommand.Execute(null);
            e.Handled = true;
        }
    }

    private void VideoStage_PreviewMouseWheel(object sender, MouseWheelEventArgs e)
    {
        _viewModel.Transport.AdjustVolumeCommand.Execute(e.Delta > 0 ? 0.05 : -0.05);
        e.Handled = true;
    }

    private void SeekSlider_MouseMove(object sender, MouseEventArgs e)
    {
        if (sender is not Slider slider)
        {
            return;
        }

        if (slider.ActualWidth <= 0 || _viewModel.Transport.DurationSeconds <= 0)
        {
            _viewModel.VideoControls.CancelTimelinePreview();
            return;
        }

        var ratio = Math.Clamp(e.GetPosition(slider).X / slider.ActualWidth, 0.0, 1.0);
        _viewModel.VideoControls.RequestTimelinePreview(
            TimeSpan.FromSeconds(ratio * _viewModel.Transport.DurationSeconds),
            loadImage: _viewModel.Settings.ShowSeekbarThumbnails);
    }

    private void SeekSlider_MouseLeave(object sender, MouseEventArgs e) =>
        _viewModel.VideoControls.CancelTimelinePreview();

    private async void SeekSlider_PreviewMouseWheel(object sender, MouseWheelEventArgs e)
    {
        var delta = e.Delta > 0 ? 5.0 : -5.0;
        await _viewModel.Transport.SeekDeltaCommand.ExecuteAsync(delta);
        _viewModel.ShowOsd($"Seek: {_viewModel.Transport.FormattedPosition} ({(delta > 0 ? "+5s" : "-5s")})");
        e.Handled = true;
    }

    private void SeekSlider_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e) =>
        _viewModel.Transport.IsUserScrubbing = true;

    private async void SeekSlider_PreviewMouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        await _viewModel.Transport.CommitSeekCommand.ExecuteAsync(null);
        _viewModel.ShowOsd($"Seek: {_viewModel.Transport.FormattedPosition}");
    }

    private async void JumpToTimeMenuItem_Click(object sender, RoutedEventArgs e) =>
        await ShowJumpToTimeDialogAsync();

    private async void OpenMediaButton_Click(object sender, RoutedEventArgs e) =>
        await OpenMediaWithDialogAsync();

    private async void OpenFolderMenuItem_Click(object sender, RoutedEventArgs e) =>
        await OpenFolderWithDialogAsync();

    private async void OpenClipboardMenuItem_Click(object sender, RoutedEventArgs e)
    {
        if (Clipboard.ContainsText())
        {
            await _viewModel.OpenFromClipboardTextAsync(Clipboard.GetText());
        }
    }

    private async void SavePlaylistMenuItem_Click(object sender, RoutedEventArgs e) =>
        await SavePlaylistWithDialogAsync();

    private async void OpenSubtitleButton_Click(object sender, RoutedEventArgs e) =>
        await OpenSubtitleWithDialogAsync();

    private void RemoveSelectedPlaylistItem_Click(object sender, RoutedEventArgs e)
    {
        if (PlaylistListBox.SelectedItem is MediaItem item)
        {
            _viewModel.Playlist.RemoveItemCommand.Execute(item);
        }
    }

    private async void PlaySelectedPlaylistItem_Click(object sender, RoutedEventArgs e)
    {
        if (PlaylistListBox.SelectedItem is MediaItem item)
        {
            await _viewModel.Playlist.PlayItemCommand.ExecuteAsync(item);
        }
    }

    private void MovePlaylistItemUp_Click(object sender, RoutedEventArgs e)
    {
        if (PlaylistListBox.SelectedItem is MediaItem item)
        {
            _viewModel.Playlist.MoveItemUpCommand.Execute(item);
            PlaylistListBox.SelectedItem = item;
        }
    }

    private void MovePlaylistItemDown_Click(object sender, RoutedEventArgs e)
    {
        if (PlaylistListBox.SelectedItem is MediaItem item)
        {
            _viewModel.Playlist.MoveItemDownCommand.Execute(item);
            PlaylistListBox.SelectedItem = item;
        }
    }

    private void OpenPlaylistItemFolder_Click(object sender, RoutedEventArgs e)
    {
        if (PlaylistListBox.SelectedItem is not MediaItem item || !File.Exists(item.SourceUri))
        {
            return;
        }

        try
        {
            Process.Start(new ProcessStartInfo
            {
                FileName = "explorer.exe",
                Arguments = $"/select,\"{item.SourceUri}\"",
                UseShellExecute = true,
            });
        }
        catch (Exception)
        {
            // Explorer launch failed; ignore gracefully.
        }
    }

    private async Task OpenMediaWithDialogAsync()
    {
        var dialog = new OpenFileDialog
        {
            Title = "Open Media or Playlist",
            Multiselect = true,
            Filter = "Media & Playlists|*.mp4;*.mkv;*.webm;*.avi;*.mov;*.wmv;*.flv;*.m4v;*.ts;*.m2ts;*.mts;*.mpg;*.mpeg;*.vob;*.3gp;*.ogv;*.mp3;*.flac;*.wav;*.aac;*.m4a;*.ogg;*.opus;*.wma;*.alac;*.aiff;*.m3u;*.m3u8;*.pls;*.xspf|All Files|*.*",
        };

        if (dialog.ShowDialog(this) == true)
        {
            await _viewModel.HandleDroppedPathsAsync(dialog.FileNames);
        }
    }

    private async Task OpenFolderWithDialogAsync()
    {
        var dialog = new OpenFolderDialog { Title = "Open Media Folder" };
        if (dialog.ShowDialog(this) == true)
        {
            await _viewModel.Playlist.OpenFolderAsync(dialog.FolderName);
        }
    }

    private async Task SavePlaylistWithDialogAsync()
    {
        var dialog = new SaveFileDialog
        {
            Title = "Save Playlist",
            FileName = "FrogPlaylist.m3u8",
            Filter = "M3U8 Playlist|*.m3u8|M3U Playlist|*.m3u|PLS Playlist|*.pls|XSPF Playlist|*.xspf",
        };

        if (dialog.ShowDialog(this) == true)
        {
            await _viewModel.Playlist.SavePlaylistAsync(dialog.FileName);
        }
    }

    private async Task OpenSubtitleWithDialogAsync()
    {
        var dialog = new OpenFileDialog
        {
            Title = "Load Subtitle Track",
            Multiselect = false,
            Filter = "Subtitle Files|*.srt;*.vtt;*.ass;*.ssa;*.sub;*.smi;*.ttml;*.dfxp;*.sup;*.idx|All Files|*.*",
        };

        if (dialog.ShowDialog(this) == true)
        {
            var result = await _viewModel.Subtitles.LoadSubtitleFileAsync(dialog.FileName);
            _viewModel.ShowOsd(result.Warning ?? $"Subtitle: {Path.GetFileName(dialog.FileName)}");
        }
    }

    private async Task ShowJumpToTimeDialogAsync()
    {
        var inputBox = new TextBox
        {
            Text = _viewModel.Transport.FormattedPosition,
            Padding = new Thickness(8, 5, 8, 5),
            Margin = new Thickness(0, 8, 0, 12),
        };

        var okButton = new Button
        {
            Content = "Jump",
            IsDefault = true,
            Padding = new Thickness(14, 5, 14, 5),
            Margin = new Thickness(0, 0, 8, 0),
        };

        var cancelButton = new Button
        {
            Content = "Cancel",
            IsCancel = true,
            Padding = new Thickness(14, 5, 14, 5),
        };

        var buttons = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right,
        };
        buttons.Children.Add(okButton);
        buttons.Children.Add(cancelButton);

        var root = new StackPanel { Margin = new Thickness(16) };
        root.Children.Add(new TextBlock { Text = "Enter timestamp (e.g. 120, 02:30, or 01:02:30):" });
        root.Children.Add(inputBox);
        root.Children.Add(buttons);

        var prompt = new Window
        {
            Title = "Jump to Time",
            Owner = this,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            SizeToContent = SizeToContent.WidthAndHeight,
            ResizeMode = ResizeMode.NoResize,
            Background = Background,
            Foreground = Foreground,
            Content = root,
            MinWidth = 320,
        };

        prompt.Loaded += (_, _) => ApplyWindowThemeBackdrop(prompt);
        okButton.Click += (_, _) =>
        {
            prompt.DialogResult = true;
            prompt.Close();
        };

        inputBox.SelectAll();
        inputBox.Focus();

        if (prompt.ShowDialog() == true && TryParseJumpTime(inputBox.Text, out var target))
        {
            await _viewModel.Transport.SeekToCommand.ExecuteAsync(target);
            _viewModel.ShowOsd($"Seek: {target.ToString(@"hh\:mm\:ss", CultureInfo.InvariantCulture)}");
        }
    }

    private static bool TryParseJumpTime(string raw, out TimeSpan result)
    {
        result = TimeSpan.Zero;
        if (string.IsNullOrWhiteSpace(raw))
        {
            return false;
        }

        var trimmed = raw.Trim();
        if (double.TryParse(trimmed, NumberStyles.Float, CultureInfo.InvariantCulture, out var seconds) && seconds >= 0)
        {
            result = TimeSpan.FromSeconds(seconds);
            return true;
        }

        if (TimeSpan.TryParseExact(trimmed, [@"m\:ss", @"mm\:ss", @"h\:mm\:ss", @"hh\:mm\:ss"], CultureInfo.InvariantCulture, out var parsed) &&
            parsed >= TimeSpan.Zero)
        {
            result = parsed;
            return true;
        }

        return TimeSpan.TryParse(trimmed, CultureInfo.InvariantCulture, out result) && result >= TimeSpan.Zero;
    }

    private void Window_DragOver(object sender, DragEventArgs e)
    {
        e.Effects = e.Data.GetDataPresent(DataFormats.FileDrop)
            ? DragDropEffects.Copy
            : DragDropEffects.None;
        e.Handled = true;
    }

    private async void Window_Drop(object sender, DragEventArgs e)
    {
        if (e.Data.GetData(DataFormats.FileDrop) is string[] files && files.Length > 0)
        {
            await _viewModel.HandleDroppedPathsAsync(files);
        }
    }

    private async void PlaylistListBox_MouseDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (PlaylistListBox.SelectedItem is MediaItem item)
        {
            await _viewModel.Playlist.PlayItemCommand.ExecuteAsync(item);
        }
    }

    private static GestureModifiers ToGestureModifiers(ModifierKeys modifiers)
    {
        var result = GestureModifiers.None;
        if ((modifiers & ModifierKeys.Control) != 0) result |= GestureModifiers.Control;
        if ((modifiers & ModifierKeys.Alt) != 0) result |= GestureModifiers.Alt;
        if ((modifiers & ModifierKeys.Shift) != 0) result |= GestureModifiers.Shift;
        return result;
    }

    private string? ResolveShortcut(KeyEventArgs e) =>
        _keybindings.Current.Keymap.Resolve(e.Key.ToString(), ToGestureModifiers(Keyboard.Modifiers));

    private async void Window_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.OriginalSource is TextBox)
        {
            return;
        }

        if (ResolveShortcut(e) is { } commandId &&
            await ExecuteCommandByIdAsync(commandId, sender, e))
        {
            e.Handled = true;
            return;
        }

        if (Keyboard.Modifiers == (ModifierKeys.Control | ModifierKeys.Shift) && e.Key == Key.O)
        {
            e.Handled = true;
            var dlg = ShowOrActivatePopup(() => _openMediaDialog, w => _openMediaDialog = w, () => new OpenMediaDialog(_viewModel, 0));
            dlg.SelectTab(0);
            return;
        }

        if (Keyboard.Modifiers == (ModifierKeys.Control | ModifierKeys.Shift) && e.Key == Key.M)
        {
            e.Handled = true;
            _viewModel.ToggleMiniModeCommand.Execute(null);
            return;
        }

        switch (e.Key)
        {
            case Key.MediaPlayPause:
                e.Handled = true;
                if (_viewModel.Transport.PlayPauseCommand.CanExecute(null))
                {
                    await _viewModel.Transport.PlayPauseCommand.ExecuteAsync(null);
                }

                return;
            case Key.MediaStop:
                e.Handled = true;
                if (_viewModel.Transport.StopCommand.CanExecute(null))
                {
                    await _viewModel.Transport.StopCommand.ExecuteAsync(null);
                }

                return;
            case Key.MediaNextTrack:
                e.Handled = true;
                await _viewModel.Playlist.NextCommand.ExecuteAsync(null);
                return;
            case Key.MediaPreviousTrack:
                e.Handled = true;
                await _viewModel.Playlist.PreviousCommand.ExecuteAsync(null);
                return;
            case Key.VolumeMute:
                e.Handled = true;
                _viewModel.Transport.ToggleMuteCommand.Execute(null);
                return;
            case Key.VolumeUp:
                e.Handled = true;
                _viewModel.Transport.AdjustVolumeCommand.Execute(0.05);
                return;
            case Key.VolumeDown:
                e.Handled = true;
                _viewModel.Transport.AdjustVolumeCommand.Execute(-0.05);
                return;
        }

        if (Keyboard.Modifiers == (ModifierKeys.Control | ModifierKeys.Alt))
        {
            switch (e.Key)
            {
                case Key.Left:
                    e.Handled = true;
                    await _viewModel.Transport.SeekDeltaCommand.ExecuteAsync(-300.0);
                    _viewModel.ShowOsd($"Seek: {_viewModel.Transport.FormattedPosition} (-5m)");
                    return;
                case Key.Right:
                    e.Handled = true;
                    await _viewModel.Transport.SeekDeltaCommand.ExecuteAsync(300.0);
                    _viewModel.ShowOsd($"Seek: {_viewModel.Transport.FormattedPosition} (+5m)");
                    return;
            }
        }

        if (Keyboard.Modifiers == ModifierKeys.Shift)
        {
            switch (e.Key)
            {
                case Key.S:
                    e.Handled = true;
                    _viewModel.VideoControls.CaptureSnapshotCommand.Execute(null);
                    return;
                case Key.R:
                    e.Handled = true;
                    await _viewModel.RecordActiveOrDesktopCommand.ExecuteAsync(null);
                    return;
                case Key.F1:
                    e.Handled = true;
                    AboutMenuItem_Click(sender, e);
                    return;
                case Key.Left:
                    e.Handled = true;
                    await _viewModel.Transport.SeekDeltaCommand.ExecuteAsync(-3.0);
                    _viewModel.ShowOsd($"Seek: {_viewModel.Transport.FormattedPosition} (-3s)");
                    return;
                case Key.Right:
                    e.Handled = true;
                    await _viewModel.Transport.SeekDeltaCommand.ExecuteAsync(3.0);
                    _viewModel.ShowOsd($"Seek: {_viewModel.Transport.FormattedPosition} (+3s)");
                    return;
                case Key.P:
                    e.Handled = true;
                    _viewModel.VideoControls.PreviousChapterCommand.Execute(null);
                    return;
                case Key.N:
                    e.Handled = true;
                    _viewModel.VideoControls.NextChapterCommand.Execute(null);
                    return;
                case Key.D:
                    e.Handled = true;
                    _viewModel.VideoControls.ToggleDeinterlaceCommand.Execute(null);
                    return;
                case Key.V:
                    e.Handled = true;
                    _viewModel.Subtitles.IsSubtitleEnabled = !_viewModel.Subtitles.IsSubtitleEnabled;
                    return;
                case Key.A:
                    e.Handled = true;
                    _viewModel.VideoControls.CycleAudioDeviceCommand.Execute(null);
                    return;
            }
        }

        if (Keyboard.Modifiers == ModifierKeys.Alt)
        {
            switch (e.Key)
            {
                case Key.Left:
                    e.Handled = true;
                    await _viewModel.Transport.SeekDeltaCommand.ExecuteAsync(-10.0);
                    _viewModel.ShowOsd("-10s");
                    return;
                case Key.Right:
                    e.Handled = true;
                    await _viewModel.Transport.SeekDeltaCommand.ExecuteAsync(10.0);
                    _viewModel.ShowOsd("+10s");
                    return;
            }
        }

        if (Keyboard.Modifiers == ModifierKeys.Control)
        {
            switch (e.Key)
            {
                case Key.O:
                    e.Handled = true;
                    await OpenMediaWithDialogAsync();
                    return;
                case Key.F:
                    e.Handled = true;
                    await OpenFolderWithDialogAsync();
                    return;
                case Key.D:
                    e.Handled = true;
                    OpenMediaPopupTab_Click(new FrameworkElement { Tag = "1" }, e);
                    return;
                case Key.N:
                    e.Handled = true;
                    OpenMediaPopupTab_Click(new FrameworkElement { Tag = "2" }, e);
                    return;
                case Key.C:
                    e.Handled = true;
                    OpenMediaPopupTab_Click(new FrameworkElement { Tag = "3" }, e);
                    return;
                case Key.R:
                    e.Handled = true;
                    OpenMediaPopupTab_Click(new FrameworkElement { Tag = "4" }, e);
                    return;
                case Key.V:
                    if (Clipboard.ContainsText())
                    {
                        e.Handled = true;
                        await _viewModel.OpenFromClipboardTextAsync(Clipboard.GetText());
                    }

                    return;
                case Key.S:
                case Key.Y:
                    e.Handled = true;
                    await SavePlaylistWithDialogAsync();
                    return;
                case Key.L:
                    e.Handled = true;
                    _viewModel.Playlist.ToggleDrawerCommand.Execute(null);
                    return;
                case Key.I:
                    e.Handled = true;
                    OpenMediaInfoPopup_Click(new FrameworkElement { Tag = "0" }, e);
                    return;
                case Key.J:
                    e.Handled = true;
                    OpenMediaInfoPopup_Click(new FrameworkElement { Tag = "1" }, e);
                    return;
                case Key.M:
                    e.Handled = true;
                    MessagesMenuItem_Click(sender, e);
                    return;
                case Key.P:
                    e.Handled = true;
                    OpenPreferencesPopup_Click(sender, e);
                    return;
                case Key.E:
                    e.Handled = true;
                    OpenEffectsPopup_Click(new FrameworkElement { Tag = "0" }, e);
                    return;
                case Key.B:
                    e.Handled = true;
                    _viewModel.VideoControls.AddBookmarkCommand.Execute(null);
                    return;
                case Key.T:
                    e.Handled = true;
                    await ShowJumpToTimeDialogAsync();
                    return;
                case Key.H:
                    e.Handled = true;
                    _viewModel.ToggleMinimalInterfaceCommand.Execute(null);
                    return;
                case Key.Left:
                    e.Handled = true;
                    await _viewModel.Transport.SeekDeltaCommand.ExecuteAsync(-60.0);
                    _viewModel.ShowOsd($"Seek: {_viewModel.Transport.FormattedPosition} (-60s)");
                    return;
                case Key.Right:
                    e.Handled = true;
                    await _viewModel.Transport.SeekDeltaCommand.ExecuteAsync(60.0);
                    _viewModel.ShowOsd($"Seek: {_viewModel.Transport.FormattedPosition} (+60s)");
                    return;
                case Key.Q:
                    e.Handled = true;
                    Close();
                    return;
            }
        }

        switch (e.Key)
        {
            case Key.F1:
                e.Handled = true;
                ShortcutsMenuItem_Click(sender, e);
                return;
            case Key.F11:
            case Key.F:
                e.Handled = true;
                _viewModel.Transport.ToggleFullscreenCommand.Execute(null);
                break;
            case Key.Space:
                e.Handled = true;
                if (_viewModel.Transport.PlayPauseCommand.CanExecute(null))
                {
                    await _viewModel.Transport.PlayPauseCommand.ExecuteAsync(null);
                }

                break;
            case Key.S:
                e.Handled = true;
                if (_viewModel.Transport.StopCommand.CanExecute(null))
                {
                    await _viewModel.Transport.StopCommand.ExecuteAsync(null);
                }

                break;
            case Key.E:
                e.Handled = true;
                _viewModel.VideoControls.StepFrameCommand.Execute(null);
                _viewModel.ShowOsd("Next Frame");
                break;
            case Key.Left:
                e.Handled = true;
                await _viewModel.Transport.SeekDeltaCommand.ExecuteAsync(-5.0);
                _viewModel.ShowOsd($"Seek: {_viewModel.Transport.FormattedPosition} (-5s)");
                break;
            case Key.Right:
                e.Handled = true;
                await _viewModel.Transport.SeekDeltaCommand.ExecuteAsync(5.0);
                _viewModel.ShowOsd($"Seek: {_viewModel.Transport.FormattedPosition} (+5s)");
                break;
            case Key.Up:
                e.Handled = true;
                _viewModel.Transport.AdjustVolumeCommand.Execute(0.05);
                break;
            case Key.Down:
                e.Handled = true;
                _viewModel.Transport.AdjustVolumeCommand.Execute(-0.05);
                break;
            case Key.OemOpenBrackets:
                e.Handled = true;
                _viewModel.Transport.AdjustSpeedCommand.Execute(-0.25);
                break;
            case Key.OemCloseBrackets:
                e.Handled = true;
                _viewModel.Transport.AdjustSpeedCommand.Execute(0.25);
                break;
            case Key.OemPlus:
                if (Keyboard.Modifiers == ModifierKeys.None)
                {
                    e.Handled = true;
                    _viewModel.Transport.SetSpeedCommand.Execute(1.0);
                }

                break;
            case Key.M:
                e.Handled = true;
                _viewModel.Transport.ToggleMuteCommand.Execute(null);
                break;
            case Key.Escape when _viewModel.Transport.IsFullscreen:
                e.Handled = true;
                _viewModel.Transport.ToggleFullscreenCommand.Execute(null);
                break;
            case Key.G:
                e.Handled = true;
                _viewModel.Subtitles.NudgeDelayCommand.Execute(-50.0);
                _viewModel.ShowOsd($"Subtitle Delay: {_viewModel.Subtitles.FormattedDelay}");
                break;
            case Key.H:
                e.Handled = true;
                _viewModel.Subtitles.NudgeDelayCommand.Execute(50.0);
                _viewModel.ShowOsd($"Subtitle Delay: {_viewModel.Subtitles.FormattedDelay}");
                break;
            case Key.J:
                e.Handled = true;
                _viewModel.VideoControls.NudgeAudioDelayCommand.Execute(-50.0);
                break;
            case Key.K:
                e.Handled = true;
                _viewModel.VideoControls.NudgeAudioDelayCommand.Execute(50.0);
                break;
            case Key.N:
                e.Handled = true;
                await _viewModel.Playlist.NextCommand.ExecuteAsync(null);
                break;
            case Key.P:
                e.Handled = true;
                await _viewModel.Playlist.PreviousCommand.ExecuteAsync(null);
                break;
            case Key.A:
                e.Handled = true;
                _viewModel.VideoControls.CycleAspectRatioCommand.Execute(null);
                break;
            case Key.C:
                e.Handled = true;
                _viewModel.VideoControls.CycleCropModeCommand.Execute(null);
                break;
            case Key.Z:
                e.Handled = true;
                _viewModel.VideoControls.CycleScaleModeCommand.Execute(null);
                break;
            case Key.D:
                e.Handled = true;
                _viewModel.VideoControls.CycleDeinterlaceModeCommand.Execute(null);
                break;
            case Key.B:
                e.Handled = true;
                _viewModel.VideoControls.CycleAudioTrackCommand.Execute(null);
                break;
            case Key.V:
                e.Handled = true;
                _viewModel.VideoControls.CycleSubtitleTrackCommand.Execute(null);
                break;
            case Key.L:
                e.Handled = true;
                _viewModel.Playlist.CycleRepeatCommand.Execute(null);
                break;
            case Key.R:
                e.Handled = true;
                _viewModel.Playlist.ToggleShuffleCommand.Execute(null);
                break;
            case Key.T:
                e.Handled = true;
                _viewModel.ShowOsd($"{_viewModel.Transport.FormattedPosition} / {_viewModel.Transport.FormattedDuration}");
                break;
        }
    }

    private async Task<bool> ExecuteCommandByIdAsync(string commandId, object sender, RoutedEventArgs e)
    {
        switch (commandId)
        {
            case CommandIds.OpenFile:
                await OpenMediaWithDialogAsync();
                return true;
            case CommandIds.OpenMultipleFiles:
                OpenMediaPopupTab_Click(new FrameworkElement { Tag = "0" }, e);
                return true;
            case CommandIds.OpenFolder:
                await OpenFolderWithDialogAsync();
                return true;
            case CommandIds.OpenDisc:
                OpenMediaPopupTab_Click(new FrameworkElement { Tag = "1" }, e);
                return true;
            case CommandIds.OpenNetwork:
                OpenMediaPopupTab_Click(new FrameworkElement { Tag = "2" }, e);
                return true;
            case CommandIds.OpenCapture:
                OpenMediaPopupTab_Click(new FrameworkElement { Tag = "3" }, e);
                return true;
            case CommandIds.ConvertSave:
                OpenMediaPopupTab_Click(new FrameworkElement { Tag = "4" }, e);
                return true;
            case CommandIds.OpenClipboard:
                if (Clipboard.ContainsText())
                {
                    await _viewModel.OpenFromClipboardTextAsync(Clipboard.GetText());
                }
                return true;
            case CommandIds.SavePlaylist:
                await SavePlaylistWithDialogAsync();
                return true;
            case CommandIds.Quit:
                Close();
                return true;
            case CommandIds.PlayPause:
                if (_viewModel.Transport.PlayPauseCommand.CanExecute(null))
                {
                    await _viewModel.Transport.PlayPauseCommand.ExecuteAsync(null);
                }
                return true;
            case CommandIds.Stop:
                if (_viewModel.Transport.StopCommand.CanExecute(null))
                {
                    await _viewModel.Transport.StopCommand.ExecuteAsync(null);
                }
                return true;
            case CommandIds.Next:
                await _viewModel.Playlist.NextCommand.ExecuteAsync(null);
                return true;
            case CommandIds.Previous:
                await _viewModel.Playlist.PreviousCommand.ExecuteAsync(null);
                return true;
            case CommandIds.NextFrame:
                _viewModel.VideoControls.StepFrameCommand.Execute(null);
                _viewModel.ShowOsd("Next Frame");
                return true;
            case CommandIds.Record:
                await _viewModel.RecordActiveOrDesktopCommand.ExecuteAsync(null);
                return true;
            case CommandIds.IncreaseVolume:
                _viewModel.Transport.AdjustVolumeCommand.Execute(0.05);
                return true;
            case CommandIds.DecreaseVolume:
                _viewModel.Transport.AdjustVolumeCommand.Execute(-0.05);
                return true;
            case CommandIds.Mute:
                _viewModel.Transport.ToggleMuteCommand.Execute(null);
                return true;
            case CommandIds.Fullscreen:
                _viewModel.Transport.ToggleFullscreenCommand.Execute(null);
                return true;
            case CommandIds.EscapeFullscreen:
                if (_viewModel.Transport.IsFullscreen)
                {
                    _viewModel.Transport.ToggleFullscreenCommand.Execute(null);
                    return true;
                }
                return false;
            case CommandIds.Snapshot:
                _viewModel.VideoControls.CaptureSnapshotCommand.Execute(null);
                return true;
            case CommandIds.Effects:
                OpenEffectsPopup_Click(new FrameworkElement { Tag = "0" }, e);
                return true;
            case CommandIds.MediaInformation:
                OpenMediaInfoPopup_Click(new FrameworkElement { Tag = "0" }, e);
                return true;
            case CommandIds.CodecInformation:
                OpenMediaInfoPopup_Click(new FrameworkElement { Tag = "1" }, e);
                return true;
            case CommandIds.Messages:
                MessagesMenuItem_Click(sender, e);
                return true;
            case CommandIds.Preferences:
                OpenPreferencesPopup_Click(sender, e);
                return true;
            case CommandIds.Playlist:
                _viewModel.Playlist.ToggleDrawerCommand.Execute(null);
                return true;
            case CommandIds.MinimalInterface:
                _viewModel.ToggleMinimalInterfaceCommand.Execute(null);
                return true;
            case CommandIds.About:
                AboutMenuItem_Click(sender, e);
                return true;
            case CommandIds.Shortcuts:
                ShortcutsMenuItem_Click(sender, e);
                return true;
            case CommandIds.AudioDelayMinus:
                _viewModel.VideoControls.NudgeAudioDelayCommand.Execute(-50.0);
                return true;
            case CommandIds.AudioDelayPlus:
                _viewModel.VideoControls.NudgeAudioDelayCommand.Execute(50.0);
                return true;
            case CommandIds.SubtitleDelayMinus:
                _viewModel.Subtitles.NudgeDelayCommand.Execute(-50.0);
                _viewModel.ShowOsd($"Subtitle Delay: {_viewModel.Subtitles.FormattedDelay}");
                return true;
            case CommandIds.SubtitleDelayPlus:
                _viewModel.Subtitles.NudgeDelayCommand.Execute(50.0);
                _viewModel.ShowOsd($"Subtitle Delay: {_viewModel.Subtitles.FormattedDelay}");
                return true;
            case CommandIds.ToggleSubtitles:
                _viewModel.Subtitles.IsSubtitleEnabled = !_viewModel.Subtitles.IsSubtitleEnabled;
                return true;
            case CommandIds.ToggleDeinterlace:
                _viewModel.VideoControls.ToggleDeinterlaceCommand.Execute(null);
                return true;
            case CommandIds.CycleDeinterlace:
                _viewModel.VideoControls.CycleDeinterlaceModeCommand.Execute(null);
                return true;
            case CommandIds.CycleAspectRatio:
                _viewModel.VideoControls.CycleAspectRatioCommand.Execute(null);
                return true;
            case CommandIds.CycleCrop:
                _viewModel.VideoControls.CycleCropModeCommand.Execute(null);
                return true;
            case CommandIds.CycleScale:
                _viewModel.VideoControls.CycleScaleModeCommand.Execute(null);
                return true;
            case CommandIds.CycleAudioTrack:
                _viewModel.VideoControls.CycleAudioTrackCommand.Execute(null);
                return true;
            case CommandIds.CycleSubtitleTrack:
                _viewModel.VideoControls.CycleSubtitleTrackCommand.Execute(null);
                return true;
            case CommandIds.CycleAudioDevice:
                _viewModel.VideoControls.CycleAudioDeviceCommand.Execute(null);
                return true;
            case CommandIds.Repeat:
                _viewModel.Playlist.CycleRepeatCommand.Execute(null);
                return true;
            case CommandIds.Shuffle:
                _viewModel.Playlist.ToggleShuffleCommand.Execute(null);
                return true;
            case CommandIds.ShowPosition:
                _viewModel.ShowOsd($"{_viewModel.Transport.FormattedPosition} / {_viewModel.Transport.FormattedDuration}");
                return true;
            case CommandIds.JumpToTime:
                await ShowJumpToTimeDialogAsync();
                return true;
            case CommandIds.AddBookmark:
                _viewModel.VideoControls.AddBookmarkCommand.Execute(null);
                return true;
            case CommandIds.PreviousChapter:
                _viewModel.VideoControls.PreviousChapterCommand.Execute(null);
                return true;
            case CommandIds.NextChapter:
                _viewModel.VideoControls.NextChapterCommand.Execute(null);
                return true;
            case CommandIds.Faster:
                _viewModel.Transport.AdjustSpeedCommand.Execute(0.25);
                return true;
            case CommandIds.Slower:
                _viewModel.Transport.AdjustSpeedCommand.Execute(-0.25);
                return true;
            case CommandIds.NormalSpeed:
                _viewModel.Transport.SetSpeedCommand.Execute(1.0);
                return true;
            case CommandIds.JumpLeft3:
                await _viewModel.Transport.SeekDeltaCommand.ExecuteAsync(-3.0);
                _viewModel.ShowOsd($"Seek: {_viewModel.Transport.FormattedPosition} (-3s)");
                return true;
            case CommandIds.JumpRight3:
                await _viewModel.Transport.SeekDeltaCommand.ExecuteAsync(3.0);
                _viewModel.ShowOsd($"Seek: {_viewModel.Transport.FormattedPosition} (+3s)");
                return true;
            case CommandIds.JumpLeft5:
                await _viewModel.Transport.SeekDeltaCommand.ExecuteAsync(-5.0);
                _viewModel.ShowOsd($"Seek: {_viewModel.Transport.FormattedPosition} (-5s)");
                return true;
            case CommandIds.JumpRight5:
                await _viewModel.Transport.SeekDeltaCommand.ExecuteAsync(5.0);
                _viewModel.ShowOsd($"Seek: {_viewModel.Transport.FormattedPosition} (+5s)");
                return true;
            case CommandIds.JumpLeft10:
                await _viewModel.Transport.SeekDeltaCommand.ExecuteAsync(-10.0);
                _viewModel.ShowOsd("-10s");
                return true;
            case CommandIds.JumpRight10:
                await _viewModel.Transport.SeekDeltaCommand.ExecuteAsync(10.0);
                _viewModel.ShowOsd("+10s");
                return true;
            case CommandIds.JumpLeft60:
                await _viewModel.Transport.SeekDeltaCommand.ExecuteAsync(-60.0);
                _viewModel.ShowOsd($"Seek: {_viewModel.Transport.FormattedPosition} (-60s)");
                return true;
            case CommandIds.JumpRight60:
                await _viewModel.Transport.SeekDeltaCommand.ExecuteAsync(60.0);
                _viewModel.ShowOsd($"Seek: {_viewModel.Transport.FormattedPosition} (+60s)");
                return true;
            case CommandIds.JumpLeft300:
                await _viewModel.Transport.SeekDeltaCommand.ExecuteAsync(-300.0);
                _viewModel.ShowOsd($"Seek: {_viewModel.Transport.FormattedPosition} (-5m)");
                return true;
            case CommandIds.JumpRight300:
                await _viewModel.Transport.SeekDeltaCommand.ExecuteAsync(300.0);
                _viewModel.ShowOsd($"Seek: {_viewModel.Transport.FormattedPosition} (+5m)");
                return true;
            default:
                return false;
        }
    }

    private async void QualityCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!IsLoaded || e.RemovedItems.Count == 0)
        {
            return;
        }

        if (sender is ComboBox { IsDropDownOpen: true, SelectedItem: StreamQualityOption option } ||
            (e.AddedItems.Count > 0 && e.AddedItems[0] is StreamQualityOption opt && IsKeyboardFocusWithin && (option = opt) is not null))
        {
            await _viewModel.Streaming.SwitchQualityCommand.ExecuteAsync(option);
        }
    }


}
