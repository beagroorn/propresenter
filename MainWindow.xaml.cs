using System.Collections.ObjectModel;
using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Controls.Primitives;
using System.Runtime.InteropServices;
using LibVLCSharp.Shared;
using LibVLCSharp.WPF;
using PropresenterNext.Models;
using PropresenterNext.Services;
using PropresenterNext.Windows;
using Screen = System.Windows.Forms.Screen;
using WpfBrushes = System.Windows.Media.Brushes;
using WpfButton = System.Windows.Controls.Button;
using WpfDataObject = System.Windows.DataObject;
using WpfDragEventArgs = System.Windows.DragEventArgs;
using WpfDragDropEffects = System.Windows.DragDropEffects;
using WpfImage = System.Windows.Controls.Image;
using WpfListBox = System.Windows.Controls.ListBox;
using WpfMouseEventArgs = System.Windows.Input.MouseEventArgs;
using WpfOpenFileDialog = Microsoft.Win32.OpenFileDialog;
using WpfPoint = System.Windows.Point;
using WpfColor = System.Windows.Media.Color;
using VlcMedia = LibVLCSharp.Shared.Media;
using VlcMediaPlayer = LibVLCSharp.Shared.MediaPlayer;

namespace PropresenterNext;

public partial class MainWindow : Window
{
    private const string MediaDragFormat = "PropresenterNext.MediaId";
    private const string MediaIndexDragFormat = "PropresenterNext.MediaIndex";
    private const string PlaylistIndexDragFormat = "PropresenterNext.PlaylistIndex";
    private const string PlaylistSourceNameDragFormat = "PropresenterNext.PlaylistSourceName";
    private const string PlaylistSelectorIndexDragFormat = "PropresenterNext.PlaylistSelectorIndex";
    private const string SlidePresentationDragFormat = "PropresenterNext.SlidePresentationId";
    private const string SlideIndexDragFormat = "PropresenterNext.SlideIndex";
    private readonly AppState _state = new();
    private readonly AppStateStore _stateStore = new();
    private readonly MediaImportService _importService = new();
    private readonly YoutubeDownloadService _youtubeDownloadService = new();
    private readonly BibleService _bibleService = new();
    private readonly RemoteControlService _remoteControl;
    private readonly OutputWindow?[] _outputs = new OutputWindow?[2];
    private readonly List<string> _screenLabels = new();
    private readonly LibVLC _previewLibVlc;
    private readonly LibVLC _musicLibVlc;
    private readonly VlcMediaPlayer[] _previewPlayers = new VlcMediaPlayer[2];
    private readonly VlcMedia?[] _previewMedia = new VlcMedia?[2];
    private readonly VlcMediaPlayer _musicPlayer;
    private VlcMedia? _musicMedia;
    private readonly System.Windows.Threading.DispatcherTimer _musicTimer = new();
    private MediaItem? _musicItem;
    private string _loadedMusicPath = "";
    private bool _seekingMusic;
    private readonly System.Windows.Threading.DispatcherTimer _previewTimer = new();
    private MediaItem? _previewItem;
    private bool _seekingPreview;
    private bool _syncingSelection;
    private readonly bool[] _outputActive = new bool[2];
    private int _selectedScreenIndex1;
    private int _selectedScreenIndex2;
    private WpfPoint? _libraryDragStart;
    private MediaItem? _libraryDragItem;
    private int _libraryDragIndex = -1;
    private bool _suppressLibraryClick;
    private WpfPoint? _playlistDragStart;
    private int _playlistDragIndex = -1;
    private WpfPoint? _playlistSelectorDragStart;
    private int _playlistSelectorDragIndex = -1;
    private WpfPoint? _slideDragStart;
    private MediaItem? _slideDragPresentation;
    private int _slideDragIndex = -1;
    private MediaItem? _selectedSlidePresentation;
    private int _selectedSlideIndex = -1;
    private bool _suppressSlideClick;
    private MediaItem? _currentItem;
    private BibleLibrary? _bibleLibrary;
    private bool _bibleMode;
    private double _bibleFontSize = 68;
    private double _bibleReferenceFontSize = 42;
    private double _eventIconScale = 1.0;
    private double _bibleTextBoxX = 150;
    private double _bibleTextBoxY = 130;
    private double _bibleTextBoxWidth = 1620;
    private double _bibleTextBoxHeight = 830;
    private double _bibleReferenceBoxX = 1180;
    private double _bibleReferenceBoxY = 840;
    private double _bibleReferenceBoxWidth = 590;
    private double _bibleReferenceBoxHeight = 120;
    private string _bibleBackgroundColor = "#000000";
    private string _bibleBackgroundImagePath = "";
    private bool _bibleUnderlayEnabled;
    private string _bibleUnderlayColor = "#80000000";
    private string _bibleTextColor = "#FFFFFF";
    private string _bibleReferenceColor = "#93C5FD";
    private bool _bibleReferenceUnderlayEnabled;
    private string _bibleReferenceUnderlayColor = "#80000000";
    private double _bibleUnderlayCornerRadius;
    private double _bibleReferenceUnderlayCornerRadius;
    private string _bibleTextFontFamily = "Segoe UI";
    private string _bibleReferenceFontFamily = "Segoe UI";
    private string _bibleTextAlignment = "Center";
    private string _bibleReferenceAlignment = "Right";
    private bool _bibleAllCaps;
    private Popup? _dragPreviewPopup;
    private Popup? _insertLinePopup;

    public MainWindow(Action<string, double?>? startupProgress = null)
    {
        startupProgress?.Invoke("Loading interface...", 10);
        InitializeComponent();
        startupProgress?.Invoke("Starting media engine...", 25);
        Core.Initialize();
        _previewLibVlc = new LibVLC("--no-video-title-show", "--no-audio");
        _musicLibVlc = new LibVLC("--no-video-title-show", "--aout=directsound");
        for (var i = 0; i < _previewPlayers.Length; i++)
        {
            _previewPlayers[i] = new VlcMediaPlayer(_previewLibVlc)
            {
                Mute = true,
                Volume = 0
            };
        }
        _musicPlayer = new VlcMediaPlayer(_musicLibVlc)
        {
            Mute = false,
            Volume = 100
        };
        _remoteControl = new RemoteControlService(5050, CreateRemoteState, HandleRemoteCommand, ResolveRemoteImagePath);
        _previewTimer.Interval = TimeSpan.FromMilliseconds(250);
        _previewTimer.Tick += (_, _) => UpdatePreviewProgress();
        _musicTimer.Interval = TimeSpan.FromMilliseconds(250);
        _musicTimer.Tick += (_, _) => UpdateMusicProgress();
        startupProgress?.Invoke("Loading saved media and playlists...", 50);
        _stateStore.Load(_state);
        _bibleFontSize = Math.Clamp(_stateStore.BibleFontSize, 36, 220);
        _bibleReferenceFontSize = Math.Clamp(_stateStore.BibleReferenceFontSize, 20, 140);
        _eventIconScale = Math.Clamp(_stateStore.EventIconScale, 0.75, 1.6);
        _bibleTextBoxX = Math.Clamp(_stateStore.BibleTextBoxX, 0, 1800);
        _bibleTextBoxY = Math.Clamp(_stateStore.BibleTextBoxY, 0, 980);
        _bibleTextBoxWidth = Math.Clamp(_stateStore.BibleTextBoxWidth, 300, 1920);
        _bibleTextBoxHeight = Math.Clamp(_stateStore.BibleTextBoxHeight, 180, 1080);
        _bibleReferenceBoxX = Math.Clamp(_stateStore.BibleReferenceBoxX, 0, 1800);
        _bibleReferenceBoxY = Math.Clamp(_stateStore.BibleReferenceBoxY, 0, 980);
        _bibleReferenceBoxWidth = Math.Clamp(_stateStore.BibleReferenceBoxWidth, 200, 1920);
        _bibleReferenceBoxHeight = Math.Clamp(_stateStore.BibleReferenceBoxHeight, 80, 1080);
        _bibleBackgroundColor = NormalizeColorText(_stateStore.BibleBackgroundColor, "#000000");
        _bibleBackgroundImagePath = _stateStore.BibleBackgroundImagePath;
        _bibleUnderlayEnabled = _stateStore.BibleUnderlayEnabled;
        _bibleUnderlayColor = NormalizeColorText(_stateStore.BibleUnderlayColor, "#80000000");
        _bibleTextColor = NormalizeColorText(_stateStore.BibleTextColor, "#FFFFFF");
        _bibleReferenceColor = NormalizeColorText(_stateStore.BibleReferenceColor, "#93C5FD");
        _bibleReferenceUnderlayEnabled = _stateStore.BibleReferenceUnderlayEnabled;
        _bibleReferenceUnderlayColor = NormalizeColorText(_stateStore.BibleReferenceUnderlayColor, "#80000000");
        _bibleUnderlayCornerRadius = Math.Clamp(_stateStore.BibleUnderlayCornerRadius, 0, 120);
        _bibleReferenceUnderlayCornerRadius = Math.Clamp(_stateStore.BibleReferenceUnderlayCornerRadius, 0, 120);
        _bibleTextFontFamily = _stateStore.BibleTextFontFamily;
        _bibleReferenceFontFamily = _stateStore.BibleReferenceFontFamily;
        _bibleTextAlignment = _stateStore.BibleTextAlignment;
        _bibleReferenceAlignment = _stateStore.BibleReferenceAlignment;
        _bibleAllCaps = _stateStore.BibleAllCaps;
        EventIconSizeSlider.Value = _eventIconScale;
        ApplyEventIconScale();
        PlaylistSelector.ItemsSource = _state.Playlists;
        LibraryList.ItemsSource = _state.MediaLibrary;
        MusicList.ItemsSource = _state.MusicLibrary;
        startupProgress?.Invoke("Preparing Bible and controls...", 70);
        InitializeBibleMode();
        ConfigureMenusAndKeys();
        AddHandler(Keyboard.PreviewKeyDownEvent, new System.Windows.Input.KeyEventHandler(MainWindow_PreviewKeyDown), true);
        startupProgress?.Invoke("Detecting screens...", 85);
        RefreshScreens();
        SetAllPreviews(null, false);
        UpdateOutputActiveButtons();
        if (_screenLabels.Count > 0)
        {
            _selectedScreenIndex1 = Math.Clamp(_stateStore.SelectedScreenIndex, 0, _screenLabels.Count - 1);
            _selectedScreenIndex2 = Math.Clamp(_stateStore.SelectedScreenIndex2, 0, _screenLabels.Count - 1);
        }
        SetActivePlaylist(_state.ActivePlaylist);
        StartRemoteControl();
        Closing += (_, _) => ShutdownOutputs();
        Closed += (_, _) =>
        {
            _remoteControl.Dispose();
            DisposePreviewPlayback();
        };
        startupProgress?.Invoke("Ready.", 100);
    }

    private void RefreshScreens()
    {
        var previousScreen1 = _selectedScreenIndex1;
        var previousScreen2 = _selectedScreenIndex2;
        _screenLabels.Clear();
        var index = 1;
        foreach (var screen in Screen.AllScreens)
        {
            var primary = screen.Primary ? " primary" : "";
            var label = $"Screen {index}: {screen.Bounds.Width}x{screen.Bounds.Height}{primary}";
            _screenLabels.Add(label);
            index++;
        }

        if (_screenLabels.Count > 0)
        {
            _selectedScreenIndex1 = Math.Clamp(previousScreen1, 0, _screenLabels.Count - 1);
            _selectedScreenIndex2 = Math.Clamp(previousScreen2, 0, _screenLabels.Count - 1);
        }
    }

    private void SetActivePlaylist(Playlist playlist)
    {
        _state.ActivePlaylist = playlist;
        PlaylistList.ItemsSource = playlist.Items;
        EventList.ItemsSource = playlist.Items;
        PlaylistSelector.SelectedItem = playlist;
    }

    private void StartRemoteControl()
    {
        try
        {
            _remoteControl.Start();
            Title = $"Propresenter Next - Remote: {_remoteControl.LocalUrl}";
        }
        catch (Exception ex)
        {
            Title = "Propresenter Next - Remote unavailable";
            System.Diagnostics.Debug.WriteLine(ex);
        }
    }

    private async void ImportButton_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new WpfOpenFileDialog
        {
            Multiselect = true,
            Filter = "Media and presentations|*.jpg;*.jpeg;*.png;*.bmp;*.gif;*.webp;*.mp4;*.mov;*.mkv;*.avi;*.wmv;*.webm;*.mp3;*.wav;*.m4a;*.aac;*.flac;*.pptx;*.ppsx;*.ppt;*.pps;*.pdf|All files|*.*"
        };

        if (dialog.ShowDialog(this) != true) return;

        ImportButton.IsEnabled = false;
        var progressWindow = new OperationProgressWindow("Importing files")
        {
            Owner = this,
            WindowStartupLocation = WindowStartupLocation.CenterOwner
        };
        progressWindow.Show();
        await System.Windows.Threading.Dispatcher.Yield(System.Windows.Threading.DispatcherPriority.Background);

        var presentations = _state.EnsurePlaylist("Presentations");
        try
        {
            for (var i = 0; i < dialog.FileNames.Length; i++)
            {
                var path = dialog.FileNames[i];
                var basePercent = (double)i / dialog.FileNames.Length * 100;
                progressWindow.UpdateProgress($"Importing {Path.GetFileName(path)} ({i + 1}/{dialog.FileNames.Length})...", basePercent);
                await System.Windows.Threading.Dispatcher.Yield(System.Windows.Threading.DispatcherPriority.Background);

                AddImportedItem(path, presentations);

                var donePercent = (double)(i + 1) / dialog.FileNames.Length * 100;
                progressWindow.UpdateProgress($"Imported {Path.GetFileName(path)} ({i + 1}/{dialog.FileNames.Length})", donePercent);
                await System.Windows.Threading.Dispatcher.Yield(System.Windows.Threading.DispatcherPriority.Background);
            }
            SaveState();
        }
        finally
        {
            progressWindow.Close();
            ImportButton.IsEnabled = true;
        }
    }

    private async void YoutubeButton_Click(object sender, RoutedEventArgs e)
    {
        var downloadWindow = new YoutubeDownloadWindow(_state.YoutubeFavorites)
        {
            Owner = this
        };
        if (downloadWindow.ShowDialog() != true)
        {
            SaveState();
            return;
        }

        SaveState();
        var url = downloadWindow.SelectedUrl;
        if (string.IsNullOrWhiteSpace(url)) return;

        YoutubeButton.IsEnabled = false;
        using var cts = new CancellationTokenSource();
        var progressWindow = new YoutubeProgressWindow
        {
            Owner = this
        };
        progressWindow.CancelRequested += (_, _) => cts.Cancel();

        var progress = new Progress<YoutubeDownloadProgress>(update => progressWindow.UpdateProgress(update));
        progressWindow.Show();

        try
        {
            var path = await _youtubeDownloadService.DownloadAsync(url, progress, cts.Token, downloadWindow.SelectedFavoriteName);
            progressWindow.UpdateProgress("Importing downloaded video...", 95);
            await System.Windows.Threading.Dispatcher.Yield(System.Windows.Threading.DispatcherPriority.Background);
            AddImportedItem(path, _state.EnsurePlaylist("Presentations"));
            SaveState();
            progressWindow.UpdateProgress("Done.", 100);
            LibraryList.SelectedItem = _state.MediaLibrary.FirstOrDefault(item => string.Equals(item.Path, path, StringComparison.OrdinalIgnoreCase));
        }
        catch (OperationCanceledException)
        {
            System.Windows.MessageBox.Show(this, "Download canceled.", "YouTube", MessageBoxButton.OK, MessageBoxImage.Information);
        }
        catch (Exception ex)
        {
            System.Windows.MessageBox.Show(this, $"YouTube download error:\n{ex.Message}", "YouTube", MessageBoxButton.OK, MessageBoxImage.Error);
        }
        finally
        {
            progressWindow.Close();
            YoutubeButton.IsEnabled = true;
        }
    }

    private void AddImportedItem(string path, Playlist? presentations = null)
    {
        var item = _importService.CreateItem(path);
        if (item.Kind == MediaKind.Presentation)
        {
            (presentations ?? _state.EnsurePlaylist("Presentations")).Items.Add(item);
        }
        else if (item.Kind == MediaKind.Audio)
        {
            _state.MusicLibrary.Add(item);
        }
        else
        {
            _state.MediaLibrary.Add(item);
        }
    }

    private void OpenOutputButton_Click(object sender, RoutedEventArgs e)
    {
        EnsureActiveOutputWindows();
        if (AnyOutputActive) ShowCurrentLive();
    }

    private void SettingsButton_Click(object sender, RoutedEventArgs e)
    {
        RefreshScreens();
        var window = new SettingsWindow(_screenLabels, _selectedScreenIndex1, _selectedScreenIndex2)
        {
            Owner = this
        };

        if (window.ShowDialog() != true) return;
        _selectedScreenIndex1 = window.SelectedScreenIndex1;
        _selectedScreenIndex2 = window.SelectedScreenIndex2;
        RestartActiveOutputs();
        SaveState();
    }

    private void RemoteButton_Click(object sender, RoutedEventArgs e)
    {
        var window = new RemoteInfoWindow(_remoteControl.LocalUrl)
        {
            Owner = this
        };
        window.ShowDialog();
    }

    private void Output1ActiveButton_Click(object sender, RoutedEventArgs e)
    {
        ToggleOutput(0);
    }

    private void Output2ActiveButton_Click(object sender, RoutedEventArgs e)
    {
        ToggleOutput(1);
    }

    private bool AnyOutputActive => _outputActive.Any(active => active);

    private void ToggleOutput(int slot)
    {
        if (_outputActive[slot])
        {
            DeactivateOutput(slot);
        }
        else
        {
            ActivateOutput(slot);
        }
    }

    private void ActivateOutput(int slot)
    {
        _outputActive[slot] = true;
        EnsureOutputWindow(slot);
        ShowOutputSlot(slot);
        ConfigureOutputAudio();
        UpdateOutputActiveButtons();
    }

    private void DeactivateOutput(int slot)
    {
        _outputActive[slot] = false;
        var output = _outputs[slot];
        _outputs[slot] = null;
        output?.Close();
        ConfigureOutputAudio();
        UpdateOutputActiveButtons();
    }

    private void ShutdownOutputs()
    {
        for (var slot = 0; slot < _outputs.Length; slot++)
        {
            _outputActive[slot] = false;
            var output = _outputs[slot];
            _outputs[slot] = null;
            try
            {
                output?.Close();
            }
            catch
            {
                // The app is closing; output cleanup should never block shutdown.
            }
        }
    }

    private void EnsureActiveOutputWindows()
    {
        for (var slot = 0; slot < _outputActive.Length; slot++)
        {
            if (_outputActive[slot]) EnsureOutputWindow(slot);
        }
    }

    private void EnsureOutputWindow(int slot)
    {
        var screens = Screen.AllScreens;
        if (screens.Length == 0) return;
        if (_outputs[slot] is not null)
        {
            return;
        }

        var screenIndex = slot == 0 ? _selectedScreenIndex1 : _selectedScreenIndex2;
        screenIndex = Math.Clamp(screenIndex, 0, screens.Length - 1);

        var output = new OutputWindow(screens[screenIndex]);
        _outputs[slot] = output;
        output.NavigationRequested += delta => Dispatcher.Invoke(() => NavigateLiveByKeyboard(delta));
        ConfigureOutputAudio();
        output.Closed += (_, _) =>
        {
            if (ReferenceEquals(_outputs[slot], output)) _outputs[slot] = null;
            _outputActive[slot] = false;
            ConfigureOutputAudio();
            UpdateOutputActiveButtons();
        };
        output.Show();
        Activate();
    }

    private void UpdateOutputActiveButtons()
    {
        Output1ActiveButton.Background = _outputActive[0] ? WpfBrushes.LimeGreen : WpfBrushes.IndianRed;
        Output2ActiveButton.Background = _outputActive[1] ? WpfBrushes.LimeGreen : WpfBrushes.IndianRed;
        Output1ActiveButton.ToolTip = _outputActive[0] ? "Output 1 active" : "Output 1 inactive";
        Output2ActiveButton.ToolTip = _outputActive[1] ? "Output 2 active" : "Output 2 inactive";
    }

    private void RestartActiveOutputs()
    {
        for (var slot = 0; slot < _outputs.Length; slot++)
        {
            if (!_outputActive[slot]) continue;
            _outputs[slot]?.Close();
            _outputs[slot] = null;
            _outputActive[slot] = true;
            EnsureOutputWindow(slot);
            ShowOutputSlot(slot);
        }
        UpdateOutputActiveButtons();
    }

    private void ClearButton_Click(object sender, RoutedEventArgs e)
    {
        ClearLiveOnly();
        LibraryList.SelectedIndex = -1;
        PlaylistList.SelectedIndex = -1;
        EventList.SelectedIndex = -1;
        SaveState();
    }

    private void TitleBar_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ClickCount == 2)
        {
            ToggleMainWindowState();
            return;
        }

        try { DragMove(); } catch { }
    }

    private void MinimizeButton_Click(object sender, RoutedEventArgs e)
    {
        WindowState = WindowState.Minimized;
    }

    private void MaximizeButton_Click(object sender, RoutedEventArgs e)
    {
        ToggleMainWindowState();
    }

    private void CloseWindowButton_Click(object sender, RoutedEventArgs e)
    {
        Close();
    }

    private void ToggleMainWindowState()
    {
        WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
    }

    private void InitializeBibleMode()
    {
        try
        {
            _bibleLibrary = _bibleService.LoadDefaultBible();
            BibleBookSelector.ItemsSource = _bibleLibrary.Books;
            if (_bibleLibrary.Books.Count > 0)
            {
                BibleBookSelector.SelectedIndex = 0;
            }
        }
        catch
        {
            BibleBookSelector.ItemsSource = Array.Empty<BibleBook>();
            BibleVerseList.ItemsSource = Array.Empty<BibleVerse>();
        }
    }

    private void BibleModeButton_Click(object sender, RoutedEventArgs e)
    {
        _bibleMode = !_bibleMode;
        EventList.Visibility = _bibleMode ? Visibility.Collapsed : Visibility.Visible;
        BiblePanel.Visibility = _bibleMode ? Visibility.Visible : Visibility.Collapsed;
        BibleModeButton.Background = _bibleMode
            ? new SolidColorBrush(WpfColor.FromRgb(37, 99, 235))
            : new SolidColorBrush(WpfColor.FromRgb(48, 48, 48));

        if (_bibleMode && _bibleLibrary is null)
        {
            InitializeBibleMode();
        }
    }

    private void BibleBookSelector_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (BibleBookSelector.SelectedItem is not BibleBook book) return;
        BibleChapterSelector.ItemsSource = book.Chapters;
        if (book.Chapters.Count > 0)
        {
            BibleChapterSelector.SelectedIndex = 0;
        }
    }

    private void BibleChapterSelector_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        UpdateBibleVerseSlides();
    }

    private void BiblePrevChapterButton_Click(object sender, RoutedEventArgs e)
    {
        MoveBibleChapter(-1);
    }

    private void BibleNextChapterButton_Click(object sender, RoutedEventArgs e)
    {
        MoveBibleChapter(1);
    }

    private void MoveBibleChapter(int delta)
    {
        if (BibleBookSelector.SelectedItem is not BibleBook book || BibleChapterSelector.SelectedItem is not BibleChapter chapter) return;

        var chapterIndex = book.Chapters.IndexOf(chapter);
        var nextChapterIndex = chapterIndex + delta;
        if (nextChapterIndex >= 0 && nextChapterIndex < book.Chapters.Count)
        {
            BibleChapterSelector.SelectedIndex = nextChapterIndex;
            return;
        }

        if (_bibleLibrary is null) return;
        var bookIndex = _bibleLibrary.Books.IndexOf(book);
        var nextBookIndex = bookIndex + delta;
        if (nextBookIndex < 0 || nextBookIndex >= _bibleLibrary.Books.Count) return;

        BibleBookSelector.SelectedIndex = nextBookIndex;
        if (BibleBookSelector.SelectedItem is BibleBook nextBook && nextBook.Chapters.Count > 0)
        {
            BibleChapterSelector.SelectedIndex = delta > 0 ? 0 : nextBook.Chapters.Count - 1;
        }
    }

    private void BibleVerseButton_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as WpfButton)?.Tag is BibleVerse verse)
        {
            BibleVerseList.SelectedItem = BibleVerseList.Items.OfType<BibleVerseSlide>().FirstOrDefault(slide => ReferenceEquals(slide.Verse, verse));
            PresentBibleVerse(verse);
        }
    }

    private void BibleSlideSettingsButton_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            var window = new BibleSlideSettingsWindow(new BibleSlideSettings
            {
                TextBoxX = _bibleTextBoxX,
                TextBoxY = _bibleTextBoxY,
                TextBoxWidth = _bibleTextBoxWidth,
                TextBoxHeight = _bibleTextBoxHeight,
                ReferenceBoxX = _bibleReferenceBoxX,
                ReferenceBoxY = _bibleReferenceBoxY,
                ReferenceBoxWidth = _bibleReferenceBoxWidth,
                ReferenceBoxHeight = _bibleReferenceBoxHeight,
                TextFontSize = _bibleFontSize,
                ReferenceFontSize = _bibleReferenceFontSize,
                BackgroundColor = _bibleBackgroundColor,
                BackgroundImagePath = _bibleBackgroundImagePath,
                UnderlayEnabled = _bibleUnderlayEnabled,
                UnderlayColor = _bibleUnderlayColor,
                TextColor = _bibleTextColor,
                ReferenceColor = _bibleReferenceColor,
                ReferenceUnderlayEnabled = _bibleReferenceUnderlayEnabled,
                ReferenceUnderlayColor = _bibleReferenceUnderlayColor,
                UnderlayCornerRadius = _bibleUnderlayCornerRadius,
                ReferenceUnderlayCornerRadius = _bibleReferenceUnderlayCornerRadius,
                TextFontFamily = _bibleTextFontFamily,
                ReferenceFontFamily = _bibleReferenceFontFamily,
                TextAlignment = _bibleTextAlignment,
                ReferenceAlignment = _bibleReferenceAlignment,
                AllCaps = _bibleAllCaps
            })
            {
                Owner = this
            };

            if (window.ShowDialog() != true) return;
            var settings = window.ResultSettings;
            _bibleTextBoxX = Math.Clamp(settings.TextBoxX, 0, 1800);
            _bibleTextBoxY = Math.Clamp(settings.TextBoxY, 0, 980);
            _bibleTextBoxWidth = Math.Clamp(settings.TextBoxWidth, 300, 1920);
            _bibleTextBoxHeight = Math.Clamp(settings.TextBoxHeight, 180, 1080);
            _bibleReferenceBoxX = Math.Clamp(settings.ReferenceBoxX, 0, 1800);
            _bibleReferenceBoxY = Math.Clamp(settings.ReferenceBoxY, 0, 980);
            _bibleReferenceBoxWidth = Math.Clamp(settings.ReferenceBoxWidth, 200, 1920);
            _bibleReferenceBoxHeight = Math.Clamp(settings.ReferenceBoxHeight, 80, 1080);
            _bibleFontSize = Math.Clamp(settings.TextFontSize, 36, 220);
            _bibleReferenceFontSize = Math.Clamp(settings.ReferenceFontSize, 20, 140);
            _bibleBackgroundColor = NormalizeColorText(settings.BackgroundColor, "#000000");
            _bibleBackgroundImagePath = settings.BackgroundImagePath;
            _bibleUnderlayEnabled = settings.UnderlayEnabled;
            _bibleUnderlayColor = NormalizeColorText(settings.UnderlayColor, "#80000000");
            _bibleTextColor = NormalizeColorText(settings.TextColor, "#FFFFFF");
            _bibleReferenceColor = NormalizeColorText(settings.ReferenceColor, "#93C5FD");
            _bibleReferenceUnderlayEnabled = settings.ReferenceUnderlayEnabled;
            _bibleReferenceUnderlayColor = NormalizeColorText(settings.ReferenceUnderlayColor, "#80000000");
            _bibleUnderlayCornerRadius = Math.Clamp(settings.UnderlayCornerRadius, 0, 120);
            _bibleReferenceUnderlayCornerRadius = Math.Clamp(settings.ReferenceUnderlayCornerRadius, 0, 120);
            _bibleTextFontFamily = string.IsNullOrWhiteSpace(settings.TextFontFamily) ? "Segoe UI" : settings.TextFontFamily;
            _bibleReferenceFontFamily = string.IsNullOrWhiteSpace(settings.ReferenceFontFamily) ? "Segoe UI" : settings.ReferenceFontFamily;
            _bibleTextAlignment = settings.TextAlignment;
            _bibleReferenceAlignment = settings.ReferenceAlignment;
            _bibleAllCaps = settings.AllCaps;
            SaveState();
            RefreshBibleSlideRender();
        }
        catch (Exception ex)
        {
            _bibleBackgroundImagePath = "";
            SaveState();
            System.Windows.MessageBox.Show(this, $"Не вдалося відкрити налаштування біблійного слайду:\n{ex}", "Bible slide settings", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void RefreshBibleSlideRender()
    {
        UpdateBibleVerseSlides();
        if (_bibleMode && BibleVerseList.SelectedItem is BibleVerseSlide slide && _currentItem?.Title == slide.Reference)
        {
            PresentBibleVerse(slide.Verse);
        }
    }

    private void EventIconSizeSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (!IsInitialized) return;
        _eventIconScale = Math.Clamp(e.NewValue, 0.75, 1.6);
        ApplyEventIconScale();
        SaveState();
    }

    private void ApplyEventIconScale()
    {
        var transform = new ScaleTransform(_eventIconScale, _eventIconScale);
        EventList.LayoutTransform = transform;
        BibleVerseList.LayoutTransform = new ScaleTransform(_eventIconScale, _eventIconScale);
    }

    private void UpdateBibleVerseSlides()
    {
        if (BibleChapterSelector.SelectedItem is not BibleChapter chapter)
        {
            BibleVerseList.ItemsSource = Array.Empty<BibleVerseSlide>();
            return;
        }

        var selectedReference = (BibleVerseList.SelectedItem as BibleVerseSlide)?.Reference;
        var slides = chapter.Verses
            .Select(verse => new BibleVerseSlide { Verse = verse, PreviewPath = RenderBibleVerseSlide(verse) })
            .ToList();
        BibleVerseList.ItemsSource = slides;
        if (!string.IsNullOrWhiteSpace(selectedReference))
        {
            BibleVerseList.SelectedItem = slides.FirstOrDefault(slide => slide.Reference == selectedReference);
        }
    }

    private void AddPlaylistButton_Click(object sender, RoutedEventArgs e)
    {
        var name = PromptForPlaylistName();
        if (string.IsNullOrWhiteSpace(name)) return;
        SetActivePlaylist(_state.EnsurePlaylist(name.Trim()));
        SaveState();
    }

    private static string PromptForPlaylistName()
    {
        return Microsoft.VisualBasic.Interaction.InputBox("Playlist name", "New playlist", "New Playlist");
    }

    private void PlaylistSelector_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (PlaylistSelector.SelectedItem is Playlist playlist)
        {
            SetActivePlaylist(playlist);
            SaveState();
        }
    }

    private void PlaylistSelector_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        var container = FindAncestor<ListBoxItem>((DependencyObject)e.OriginalSource);
        _playlistSelectorDragStart = e.GetPosition(PlaylistSelector);
        _playlistSelectorDragIndex = container is null ? -1 : PlaylistSelector.ItemContainerGenerator.IndexFromContainer(container);
    }

    private void PlaylistSelector_PreviewMouseMove(object sender, WpfMouseEventArgs e)
    {
        if (e.LeftButton != MouseButtonState.Pressed || _playlistSelectorDragStart is null || _playlistSelectorDragIndex < 0) return;

        var position = e.GetPosition(PlaylistSelector);
        var dx = Math.Abs(position.X - _playlistSelectorDragStart.Value.X);
        var dy = Math.Abs(position.Y - _playlistSelectorDragStart.Value.Y);
        if (dx < SystemParameters.MinimumHorizontalDragDistance && dy < SystemParameters.MinimumVerticalDragDistance) return;

        var playlist = _state.Playlists[_playlistSelectorDragIndex];
        var data = new WpfDataObject();
        data.SetData(PlaylistSelectorIndexDragFormat, _playlistSelectorDragIndex);
        try
        {
            DragDrop.DoDragDrop(PlaylistSelector, data, WpfDragDropEffects.Move);
        }
        finally
        {
            HideInsertLine();
            _playlistSelectorDragStart = null;
            _playlistSelectorDragIndex = -1;
            PlaylistSelector.SelectedItem = playlist;
        }
    }

    private void PlaylistSelector_DragOver(object sender, WpfDragEventArgs e)
    {
        if (e.Data.GetDataPresent(PlaylistSelectorIndexDragFormat))
        {
            e.Effects = WpfDragDropEffects.Move;
            ShowInsertLine(PlaylistSelector, GetDropIndex(PlaylistSelector, e.GetPosition(PlaylistSelector)));
            e.Handled = true;
            return;
        }

        if (e.Data.GetDataPresent(PlaylistIndexDragFormat))
        {
            var playlist = GetPlaylistAtPoint(e.GetPosition(PlaylistSelector));
            if (playlist is not null && !ReferenceEquals(playlist, _state.ActivePlaylist))
            {
                SetActivePlaylist(playlist);
            }

            e.Effects = WpfDragDropEffects.Move;
            HideInsertLine();
            e.Handled = true;
            return;
        }

        e.Effects = WpfDragDropEffects.None;
        e.Handled = true;
    }

    private void PlaylistSelector_Drop(object sender, WpfDragEventArgs e)
    {
        if (e.Data.GetDataPresent(PlaylistSelectorIndexDragFormat))
        {
            var fromIndex = (int)e.Data.GetData(PlaylistSelectorIndexDragFormat);
            var toIndex = GetDropIndex(PlaylistSelector, e.GetPosition(PlaylistSelector));
            MovePlaylist(fromIndex, toIndex);
        }

        HideInsertLine();
        e.Handled = true;
    }

    private void PlaylistList_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_syncingSelection) return;
        if (PlaylistList.SelectedIndex < 0) return;

        _syncingSelection = true;
        EventList.SelectedIndex = PlaylistList.SelectedIndex;
        _syncingSelection = false;
        BringEventIndexIntoView(PlaylistList.SelectedIndex);
    }

    private void EventList_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_syncingSelection) return;
        if (EventList.SelectedIndex < 0) return;

        _syncingSelection = true;
        PlaylistList.SelectedIndex = EventList.SelectedIndex;
        _syncingSelection = false;

        if (EventList.SelectedItem is MediaItem item) Present(item);
    }

    private void LibraryList_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        // Selection is used for drag/drop and delete. Live output happens on completed click.
    }

    private void MusicList_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (MusicList.SelectedItem is MediaItem item)
        {
            _musicItem = item;
            StartMusic(item);
        }
    }

    private void ConfigureMenusAndKeys()
    {
        var removeFromPlaylist = new MenuItem { Header = "Delete from playlist" };
        removeFromPlaylist.Click += (_, _) => RemoveSelectedPlaylistItem();
        PlaylistList.ContextMenu = new ContextMenu();
        PlaylistList.ContextMenu.Items.Add(removeFromPlaylist);

        var removeFromEvent = new MenuItem { Header = "Delete from playlist" };
        removeFromEvent.Click += (_, _) => RemoveSelectedPlaylistItem();
        EventList.ContextMenu = new ContextMenu();
        EventList.ContextMenu.Items.Add(removeFromEvent);

        var removeFromLibrary = new MenuItem { Header = "Delete from media library" };
        removeFromLibrary.Click += (_, _) => RemoveSelectedLibraryItem();
        LibraryList.ContextMenu = new ContextMenu();
        LibraryList.ContextMenu.Items.Add(removeFromLibrary);

        PlaylistList.PreviewMouseRightButtonDown += SelectItemOnRightClick;
        EventList.PreviewMouseRightButtonDown += SelectItemOnRightClick;
        LibraryList.PreviewMouseRightButtonDown += SelectItemOnRightClick;
        EventList.AddHandler(WpfButton.ClickEvent, new RoutedEventHandler(EventSlideButton_Click));

        PlaylistList.PreviewKeyDown += (_, e) =>
        {
            if (e.Key != Key.Delete) return;
            RemoveSelectedPlaylistItem();
            e.Handled = true;
        };
        EventList.PreviewKeyDown += (_, e) =>
        {
            if (e.Key != Key.Delete) return;
            if (_selectedSlidePresentation is not null && _selectedSlideIndex >= 0)
            {
                RemoveSelectedSlide();
            }
            else
            {
                RemoveSelectedPlaylistItem();
            }
            e.Handled = true;
        };
        LibraryList.PreviewKeyDown += (_, e) =>
        {
            if (e.Key != Key.Delete) return;
            RemoveSelectedLibraryItem();
            e.Handled = true;
        };
    }

    private void EventSlideButton_Click(object sender, RoutedEventArgs e)
    {
        if (_suppressSlideClick)
        {
            _suppressSlideClick = false;
            e.Handled = true;
            return;
        }

        var button = FindAncestor<WpfButton>(e.OriginalSource as DependencyObject);
        if (button?.Tag is not string slidePath || !File.Exists(slidePath)) return;

        var presentation = FindAncestor<ItemsControl>(button)?.Tag as MediaItem;
        var slideIndex = button.DataContext is SlidePreview slide ? slide.Number - 1 : -1;
        if (presentation is not null && slideIndex >= 0)
        {
            PresentPresentationSlide(presentation, slideIndex);
        }
        else
        {
            PresentSlide(slidePath);
        }
        e.Handled = true;
    }

    private void MainWindow_PreviewKeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (IsKeyboardFocusEditing()) return;

        var delta = e.Key switch
        {
            Key.Space or Key.Right or Key.Down or Key.PageDown => 1,
            Key.Left or Key.Up or Key.PageUp => -1,
            _ => 0
        };

        if (delta == 0) return;
        if (NavigateLiveByKeyboard(delta))
        {
            e.Handled = true;
        }
    }

    private bool NavigateLiveByKeyboard(int delta)
    {
        return _bibleMode ? NavigateBibleVerse(delta) : NavigatePresentationSlide(delta);
    }

    private bool NavigatePresentationSlide(int delta)
    {
        if (!TryGetCurrentPresentationContext(out var presentation, out var currentIndex)) return false;
        var nextIndex = currentIndex + delta;
        if (nextIndex < 0 || nextIndex >= presentation.Slides.Count) return false;

        PresentPresentationSlide(presentation, nextIndex);
        var playlistIndex = _state.ActivePlaylist.Items.IndexOf(presentation);
        if (playlistIndex >= 0)
        {
            _syncingSelection = true;
            PlaylistList.SelectedIndex = playlistIndex;
            EventList.SelectedIndex = playlistIndex;
            _syncingSelection = false;
            BringEventIndexIntoView(playlistIndex);
        }
        return true;
    }

    private bool TryGetCurrentPresentationContext(out MediaItem presentation, out int slideIndex)
    {
        if (_selectedSlidePresentation is { Slides.Count: > 0 } selected &&
            _selectedSlideIndex >= 0 &&
            _selectedSlideIndex < selected.Slides.Count)
        {
            presentation = selected;
            slideIndex = _selectedSlideIndex;
            return true;
        }

        if (EventList.SelectedItem is MediaItem { Kind: MediaKind.Presentation, Slides.Count: > 0 } selectedEvent)
        {
            presentation = selectedEvent;
            slideIndex = 0;
            return true;
        }

        if (_currentItem is { Kind: MediaKind.Presentation, Slides.Count: > 0 } currentPresentation)
        {
            presentation = currentPresentation;
            slideIndex = 0;
            return true;
        }

        if (_currentItem is not null)
        {
            foreach (var item in _state.ActivePlaylist.Items)
            {
                if (item.Kind != MediaKind.Presentation) continue;
                var index = item.Slides
                    .Select((path, i) => new { path, i })
                    .FirstOrDefault(slide => string.Equals(slide.path, _currentItem.Path, StringComparison.OrdinalIgnoreCase))
                    ?.i ?? -1;
                if (index < 0) continue;

                presentation = item;
                slideIndex = index;
                return true;
            }
        }

        presentation = null!;
        slideIndex = -1;
        return false;
    }

    private bool NavigateBibleVerse(int delta)
    {
        if (BibleVerseList.Items.Count == 0) return false;
        var nextIndex = BibleVerseList.SelectedIndex < 0 ? 0 : BibleVerseList.SelectedIndex + delta;
        if (nextIndex < 0 || nextIndex >= BibleVerseList.Items.Count) return false;
        if (BibleVerseList.Items[nextIndex] is not BibleVerseSlide slide) return false;

        BibleVerseList.SelectedIndex = nextIndex;
        BibleVerseList.ScrollIntoView(slide);
        PresentBibleVerse(slide.Verse);
        return true;
    }

    private static bool IsKeyboardFocusEditing()
    {
        var focused = Keyboard.FocusedElement as DependencyObject;
        return FindAncestor<System.Windows.Controls.TextBox>(focused) is not null ||
               FindAncestor<System.Windows.Controls.ComboBox>(focused) is not null ||
               FindAncestor<Slider>(focused) is not null;
    }

    private void SlidePreview_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (sender is not WpfButton button) return;
        _slideDragStart = e.GetPosition(button);
        _slideDragPresentation = FindAncestor<ItemsControl>(button)?.Tag as MediaItem;
        _slideDragIndex = button.DataContext is SlidePreview slide ? slide.Number - 1 : -1;
        _selectedSlidePresentation = _slideDragPresentation;
        _selectedSlideIndex = _slideDragIndex;
        _suppressSlideClick = false;
    }

    private void SlidePreview_PreviewMouseRightButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (sender is not WpfButton button) return;
        _selectedSlidePresentation = FindAncestor<ItemsControl>(button)?.Tag as MediaItem;
        _selectedSlideIndex = button.DataContext is SlidePreview slide ? slide.Number - 1 : -1;
    }

    private void DeleteSlideMenuItem_Click(object sender, RoutedEventArgs e)
    {
        RemoveSelectedSlide();
    }

    private void RemoveSelectedSlide()
    {
        if (_selectedSlidePresentation is null) return;
        if (_selectedSlideIndex < 0 || _selectedSlideIndex >= _selectedSlidePresentation.Slides.Count) return;

        var removed = _selectedSlidePresentation.Slides[_selectedSlideIndex];
        _selectedSlidePresentation.Slides.RemoveAt(_selectedSlideIndex);
        _selectedSlidePresentation.ThumbnailPath = _selectedSlidePresentation.Slides.FirstOrDefault() ?? "";
        if (_currentItem?.Path == removed) ClearLiveOnly();
        _selectedSlideIndex = -1;
        SaveState();
        EventList.Items.Refresh();
        PlaylistList.Items.Refresh();
    }

    private void SlidePreview_PreviewMouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        _slideDragStart = null;
        _slideDragPresentation = null;
        _slideDragIndex = -1;
    }

    private void SlidePreview_PreviewMouseMove(object sender, WpfMouseEventArgs e)
    {
        if (sender is not WpfButton button) return;
        if (e.LeftButton != MouseButtonState.Pressed || _slideDragStart is null || _slideDragPresentation is null || _slideDragIndex < 0) return;

        var position = e.GetPosition(button);
        var dx = Math.Abs(position.X - _slideDragStart.Value.X);
        var dy = Math.Abs(position.Y - _slideDragStart.Value.Y);
        if (dx < SystemParameters.MinimumHorizontalDragDistance && dy < SystemParameters.MinimumVerticalDragDistance) return;

        var slidePath = _slideDragPresentation.Slides[_slideDragIndex];
        var data = new WpfDataObject();
        data.SetData(SlidePresentationDragFormat, _slideDragPresentation.Id.ToString());
        data.SetData(SlideIndexDragFormat, _slideDragIndex);
        _suppressSlideClick = true;

        try
        {
            ShowDragPreview(CreateSlideDragPreviewItem(slidePath, _slideDragIndex));
            DragDrop.DoDragDrop(button, data, WpfDragDropEffects.Move);
        }
        finally
        {
            HideDragPreview();
            HideInsertLine();
            _slideDragStart = null;
            _slideDragPresentation = null;
            _slideDragIndex = -1;
            Dispatcher.BeginInvoke(new Action(() => _suppressSlideClick = false), System.Windows.Threading.DispatcherPriority.Background);
        }
    }

    private void PresentationSlides_DragOver(object sender, WpfDragEventArgs e)
    {
        if (!TryGetPresentationSlidesTarget(sender, out var slidesControl, out var presentation))
        {
            e.Effects = WpfDragDropEffects.None;
            e.Handled = true;
            return;
        }

        var acceptsSlide = e.Data.GetDataPresent(SlidePresentationDragFormat) && e.Data.GetDataPresent(SlideIndexDragFormat);
        var acceptsMedia = e.Data.GetDataPresent(MediaDragFormat) && GetDraggedMedia(e) is { Kind: MediaKind.Image or MediaKind.Video };
        e.Effects = acceptsSlide ? WpfDragDropEffects.Move : acceptsMedia ? WpfDragDropEffects.Copy : WpfDragDropEffects.None;

        if (e.Effects != WpfDragDropEffects.None)
        {
            ShowSlideInsertLine(slidesControl, GetSlideDropIndex(slidesControl, e.GetPosition(slidesControl)), presentation.Slides.Count);
            MoveDragPreviewToCursor();
        }

        e.Handled = true;
    }

    private void PresentationSlides_DragLeave(object sender, WpfDragEventArgs e)
    {
        HideInsertLine();
        e.Handled = true;
    }

    private void PresentationSlides_Drop(object sender, WpfDragEventArgs e)
    {
        if (!TryGetPresentationSlidesTarget(sender, out var slidesControl, out var presentation)) return;

        var index = GetSlideDropIndex(slidesControl, e.GetPosition(slidesControl));
        if (index < 0 || index > presentation.Slides.Count) index = presentation.Slides.Count;

        if (e.Data.GetDataPresent(SlidePresentationDragFormat) && e.Data.GetDataPresent(SlideIndexDragFormat))
        {
            var sourceIdText = e.Data.GetData(SlidePresentationDragFormat) as string;
            if (Guid.TryParse(sourceIdText, out var sourceId) && sourceId == presentation.Id)
            {
                MovePresentationSlide(presentation, (int)e.Data.GetData(SlideIndexDragFormat), index);
            }
        }
        else if (GetDraggedMedia(e) is { Kind: MediaKind.Image or MediaKind.Video } media)
        {
            presentation.Slides.Insert(index, media.Path);
            if (string.IsNullOrWhiteSpace(presentation.ThumbnailPath))
            {
                presentation.ThumbnailPath = media.Path;
            }
            SaveState();
            EventList.Items.Refresh();
        }

        HideInsertLine();
        HideDragPreview();
        e.Handled = true;
    }

    private static bool TryGetPresentationSlidesTarget(object sender, out ItemsControl slidesControl, out MediaItem presentation)
    {
        var foundSlidesControl = sender as ItemsControl ?? FindVisualChild<ItemsControl>(sender as DependencyObject);
        var foundPresentation = (sender as FrameworkElement)?.Tag as MediaItem ?? foundSlidesControl?.Tag as MediaItem;
        if (foundSlidesControl is null || foundPresentation is null)
        {
            slidesControl = null!;
            presentation = null!;
            return false;
        }

        slidesControl = foundSlidesControl;
        presentation = foundPresentation;
        return true;
    }

    private bool TryGetPresentationTargetAtPoint(WpfPoint eventListPoint, out ItemsControl slidesControl, out MediaItem presentation)
    {
        for (var i = 0; i < EventList.Items.Count; i++)
        {
            if (EventList.ItemContainerGenerator.ContainerFromIndex(i) is not ListBoxItem container) continue;
            if (container.DataContext is not MediaItem { Kind: MediaKind.Presentation } item) continue;

            var topLeft = container.TranslatePoint(new WpfPoint(0, 0), EventList);
            var bounds = new Rect(topLeft.X, topLeft.Y, container.ActualWidth, container.ActualHeight);
            if (!bounds.Contains(eventListPoint)) continue;

            var foundSlidesControl = FindVisualChild<ItemsControl>(container);
            if (foundSlidesControl is null) break;
            slidesControl = foundSlidesControl;
            presentation = item;
            return true;
        }

        slidesControl = null!;
        presentation = null!;
        return false;
    }

    private static void SelectItemOnRightClick(object sender, MouseButtonEventArgs e)
    {
        if (sender is not WpfListBox list) return;
        var item = FindAncestor<ListBoxItem>((DependencyObject)e.OriginalSource);
        if (item is null) return;
        list.SelectedItem = item.DataContext;
    }

    private void RemoveSelectedPlaylistItem()
    {
        var index = EventList.IsKeyboardFocusWithin && EventList.SelectedIndex >= 0
            ? EventList.SelectedIndex
            : PlaylistList.SelectedIndex;
        if (index < 0 || index >= _state.ActivePlaylist.Items.Count) return;

        var removed = _state.ActivePlaylist.Items[index];
        _state.ActivePlaylist.Items.RemoveAt(index);
        if (_currentItem?.Id == removed.Id)
        {
            ClearLiveOnly();
        }
        SaveState();
    }

    private void RemoveSelectedLibraryItem()
    {
        if (LibraryList.SelectedItem is not MediaItem item) return;
        _state.MediaLibrary.Remove(item);
        if (_currentItem?.Id == item.Id)
        {
            ClearLiveOnly();
        }
        SaveState();
    }

    private void ClearLiveOnly()
    {
        _currentItem = null;
        _selectedSlidePresentation = null;
        _selectedSlideIndex = -1;
        NowPlaying.Text = "Nothing live";
        SetAllPreviews(null, false);
        foreach (var output in _outputs) output?.Clear();
        RefreshActiveHighlights();
    }

    private void Present(MediaItem item)
    {
        if (item.Kind is not MediaKind.Presentation && _selectedSlidePresentation is not null)
        {
            var currentSlidePath = _selectedSlideIndex >= 0 && _selectedSlideIndex < _selectedSlidePresentation.Slides.Count
                ? _selectedSlidePresentation.Slides[_selectedSlideIndex]
                : "";
            if (!string.Equals(currentSlidePath, item.Path, StringComparison.OrdinalIgnoreCase))
            {
                _selectedSlidePresentation = null;
                _selectedSlideIndex = -1;
            }
        }

        _currentItem = item;
        NowPlaying.Text = item.Title;
        SetAllPreviews(item, AnyOutputActive);
        if (AnyOutputActive) ShowCurrentLive();
        RefreshActiveHighlights();
    }

    private void PresentSlide(string slidePath, bool preserveSlideSelection = false)
    {
        if (!preserveSlideSelection)
        {
            _selectedSlidePresentation = null;
            _selectedSlideIndex = -1;
        }

        var existing = _state.MediaLibrary.FirstOrDefault(media => string.Equals(media.Path, slidePath, StringComparison.OrdinalIgnoreCase));
        var kind = existing?.Kind ?? GetMediaKindFromPath(slidePath);
        var item = new MediaItem
        {
            Title = Path.GetFileName(slidePath),
            Path = slidePath,
            Kind = kind,
            ThumbnailPath = existing?.ThumbnailPath ?? (kind == MediaKind.Image ? slidePath : "")
        };
        item.Slides.Add(slidePath);
        Present(item);
    }

    private void PresentPresentationSlide(MediaItem presentation, int slideIndex)
    {
        if (slideIndex < 0 || slideIndex >= presentation.Slides.Count) return;
        _selectedSlidePresentation = presentation;
        _selectedSlideIndex = slideIndex;
        PresentSlide(presentation.Slides[slideIndex], true);
    }

    private void PresentBibleVerse(BibleVerse verse)
    {
        var slidePath = RenderBibleVerseSlide(verse);
        var item = new MediaItem
        {
            Title = verse.Reference,
            Path = slidePath,
            Kind = MediaKind.Image,
            ThumbnailPath = slidePath
        };
        item.Slides.Add(slidePath);
        Present(item);
    }

    private string RenderBibleVerseSlide(BibleVerse verse)
    {
        var cacheDir = Path.Combine(AppContext.BaseDirectory, "cache", "bible");
        Directory.CreateDirectory(cacheDir);

        var key = $"{verse.Reference}|{verse.Text}|{_bibleFontSize:0}|{_bibleReferenceFontSize:0}|{_bibleTextBoxX:0}|{_bibleTextBoxY:0}|{_bibleTextBoxWidth:0}|{_bibleTextBoxHeight:0}|{_bibleReferenceBoxX:0}|{_bibleReferenceBoxY:0}|{_bibleReferenceBoxWidth:0}|{_bibleReferenceBoxHeight:0}|{_bibleBackgroundColor}|{_bibleBackgroundImagePath}|{_bibleUnderlayEnabled}|{_bibleUnderlayColor}|{_bibleTextColor}|{_bibleReferenceColor}|{_bibleReferenceUnderlayEnabled}|{_bibleReferenceUnderlayColor}|{_bibleUnderlayCornerRadius:0}|{_bibleReferenceUnderlayCornerRadius:0}|{_bibleTextFontFamily}|{_bibleReferenceFontFamily}|{_bibleTextAlignment}|{_bibleReferenceAlignment}|{_bibleAllCaps}";
        var hash = Convert.ToHexString(SHA1.HashData(Encoding.UTF8.GetBytes(key))).ToLowerInvariant();
        var slidePath = Path.Combine(cacheDir, $"{hash}.png");
        if (File.Exists(slidePath)) return slidePath;

        var root = new Grid
        {
            Width = 1920,
            Height = 1080,
            Background = CreateBibleBackgroundBrush()
        };

        var text = new TextBlock
        {
            Text = _bibleAllCaps ? verse.Text.ToUpperInvariant() : verse.Text,
            TextWrapping = TextWrapping.Wrap,
            FontFamily = new System.Windows.Media.FontFamily(_bibleTextFontFamily),
            FontSize = FitFontSize(_bibleAllCaps ? verse.Text.ToUpperInvariant() : verse.Text, _bibleTextFontFamily, _bibleFontSize, _bibleTextBoxWidth - 96, _bibleTextBoxHeight - 96, FontWeights.SemiBold),
            FontWeight = FontWeights.SemiBold,
            Foreground = CreateBrush(_bibleTextColor, "#FFFFFF"),
            TextAlignment = ParseTextAlignment(_bibleTextAlignment),
            VerticalAlignment = VerticalAlignment.Center,
            LineHeight = FitFontSize(_bibleAllCaps ? verse.Text.ToUpperInvariant() : verse.Text, _bibleTextFontFamily, _bibleFontSize, _bibleTextBoxWidth - 96, _bibleTextBoxHeight - 96, FontWeights.SemiBold) * 1.18
        };

        var reference = new TextBlock
        {
            Text = _bibleAllCaps ? verse.Reference.ToUpperInvariant() : verse.Reference,
            FontFamily = new System.Windows.Media.FontFamily(_bibleReferenceFontFamily),
            FontSize = FitFontSize(_bibleAllCaps ? verse.Reference.ToUpperInvariant() : verse.Reference, _bibleReferenceFontFamily, _bibleReferenceFontSize, _bibleReferenceBoxWidth - 72, _bibleReferenceBoxHeight - 48, FontWeights.Bold),
            FontWeight = FontWeights.Bold,
            Foreground = CreateBrush(_bibleReferenceColor, "#93C5FD"),
            TextAlignment = ParseTextAlignment(_bibleReferenceAlignment),
            VerticalAlignment = VerticalAlignment.Center
        };

        root.Children.Add(CreateBibleTextZone(_bibleTextBoxX, _bibleTextBoxY, _bibleTextBoxWidth, _bibleTextBoxHeight, text,
            _bibleUnderlayEnabled ? CreateBrush(_bibleUnderlayColor, "#80000000") : WpfBrushes.Transparent,
            _bibleUnderlayCornerRadius, ParseHorizontalAlignment(_bibleTextAlignment)));
        root.Children.Add(CreateBibleTextZone(_bibleReferenceBoxX, _bibleReferenceBoxY, _bibleReferenceBoxWidth, _bibleReferenceBoxHeight, reference,
            _bibleReferenceUnderlayEnabled ? CreateBrush(_bibleReferenceUnderlayColor, "#80000000") : WpfBrushes.Transparent,
            _bibleReferenceUnderlayCornerRadius, ParseHorizontalAlignment(_bibleReferenceAlignment)));

        root.Measure(new System.Windows.Size(1920, 1080));
        root.Arrange(new Rect(0, 0, 1920, 1080));
        root.UpdateLayout();

        var bitmap = new RenderTargetBitmap(1920, 1080, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(root);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));

        using var stream = File.Create(slidePath);
        encoder.Save(stream);
        return slidePath;
    }

    private static Border CreateBibleTextZone(double x, double y, double width, double height, TextBlock content, System.Windows.Media.Brush background, double cornerRadius, System.Windows.HorizontalAlignment alignment)
    {
        var contentBorder = new Border
        {
            Background = background,
            CornerRadius = new CornerRadius(cornerRadius),
            Padding = new Thickness(24, 14, 24, 14),
            HorizontalAlignment = alignment,
            VerticalAlignment = VerticalAlignment.Center,
            MaxWidth = Math.Max(80, width - 48),
            MaxHeight = Math.Max(50, height - 48),
            Child = content
        };

        return new Border
        {
            Width = width,
            Height = height,
            Margin = new Thickness(x, y, 0, 0),
            Padding = new Thickness(24),
            Background = WpfBrushes.Transparent,
            HorizontalAlignment = System.Windows.HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Top,
            Child = contentBorder
        };
    }

    private static double FitFontSize(string text, string fontFamily, double maxFontSize, double maxWidth, double maxHeight, FontWeight weight)
    {
        var size = Math.Clamp(maxFontSize, 12, 260);
        while (size > 10)
        {
            var block = new TextBlock
            {
                Text = text,
                FontFamily = new System.Windows.Media.FontFamily(fontFamily),
                FontSize = size,
                FontWeight = weight,
                TextWrapping = TextWrapping.Wrap,
                LineHeight = size * 1.18,
                MaxWidth = Math.Max(50, maxWidth)
            };
            block.Measure(new System.Windows.Size(Math.Max(50, maxWidth), double.PositiveInfinity));
            if (block.DesiredSize.Width <= maxWidth && block.DesiredSize.Height <= maxHeight) return size;
            size -= 2;
        }

        return size;
    }

    private static TextAlignment ParseTextAlignment(string? value) => value switch
    {
        "Left" => TextAlignment.Left,
        "Right" => TextAlignment.Right,
        _ => TextAlignment.Center
    };

    private static System.Windows.HorizontalAlignment ParseHorizontalAlignment(string? value) => value switch
    {
        "Left" => System.Windows.HorizontalAlignment.Left,
        "Right" => System.Windows.HorizontalAlignment.Right,
        _ => System.Windows.HorizontalAlignment.Center
    };

    private System.Windows.Media.Brush CreateBibleBackgroundBrush()
    {
        if (!string.IsNullOrWhiteSpace(_bibleBackgroundImagePath) && File.Exists(_bibleBackgroundImagePath))
        {
            try
            {
                var image = new BitmapImage();
                image.BeginInit();
                image.CacheOption = BitmapCacheOption.OnLoad;
                image.UriSource = new Uri(_bibleBackgroundImagePath);
                image.EndInit();
                image.Freeze();
                return new ImageBrush(image)
                {
                    Stretch = Stretch.UniformToFill,
                    AlignmentX = AlignmentX.Center,
                    AlignmentY = AlignmentY.Center
                };
            }
            catch
            {
                // Fall back to solid color when the selected image cannot be loaded.
            }
        }

        return CreateBrush(_bibleBackgroundColor, "#000000");
    }

    private static System.Windows.Media.Brush CreateBrush(string value, string fallback)
    {
        var normalized = NormalizeColorText(value, fallback);
        try
        {
            var brush = (System.Windows.Media.Brush?)new BrushConverter().ConvertFromString(normalized);
            if (brush is not null)
            {
                brush.Freeze();
                return brush;
            }
        }
        catch
        {
            // Invalid colors should quietly use the fallback.
        }

        return (System.Windows.Media.Brush)new BrushConverter().ConvertFromString(fallback)!;
    }

    private static string NormalizeColorText(string? value, string fallback)
    {
        if (string.IsNullOrWhiteSpace(value)) return fallback;
        var text = value.Trim();
        if (text.StartsWith("#", StringComparison.Ordinal)) return text;
        if (text.Length is 6 or 8 && text.All(IsHexDigit)) return "#" + text;
        return text;
    }

    private static bool IsHexDigit(char value) =>
        value is >= '0' and <= '9' or >= 'a' and <= 'f' or >= 'A' and <= 'F';

    private MediaItem CreateSlideDragPreviewItem(string slidePath, int slideIndex)
    {
        var existing = _state.MediaLibrary.FirstOrDefault(media => string.Equals(media.Path, slidePath, StringComparison.OrdinalIgnoreCase));
        var kind = existing?.Kind ?? GetMediaKindFromPath(slidePath);
        return new MediaItem
        {
            Title = kind == MediaKind.Video ? Path.GetFileName(slidePath) : $"Slide {slideIndex + 1}",
            Path = slidePath,
            Kind = kind,
            ThumbnailPath = existing?.ThumbnailPath ?? (kind == MediaKind.Image ? slidePath : "")
        };
    }

    private static MediaKind GetMediaKindFromPath(string path)
    {
        var ext = Path.GetExtension(path);
        if (string.Equals(ext, ".mp4", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(ext, ".mov", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(ext, ".mkv", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(ext, ".avi", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(ext, ".wmv", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(ext, ".webm", StringComparison.OrdinalIgnoreCase))
        {
            return MediaKind.Video;
        }

        return MediaKind.Image;
    }

    private void ShowCurrentLive()
    {
        if (_currentItem is null)
        {
            return;
        }

        EnsureActiveOutputWindows();
        for (var slot = 0; slot < _outputs.Length; slot++) ShowOutputSlot(slot);
    }

    private void ShowOutputSlot(int slot)
    {
        if (!_outputActive[slot] || _currentItem is null || _outputs[slot] is null) return;
        _outputs[slot]!.ShowItem(_currentItem, GetCurrentPreviewTimeMs());
        ConfigureOutputAudio();
    }

    private void ConfigureOutputAudio()
    {
        var audibleSlot = -1;
        for (var slot = 0; slot < _outputs.Length; slot++)
        {
            if (_outputActive[slot] && _outputs[slot] is not null)
            {
                audibleSlot = slot;
                break;
            }
        }

        for (var slot = 0; slot < _outputs.Length; slot++)
        {
            _outputs[slot]?.SetMuted(slot != audibleSlot);
        }
    }

    private long GetCurrentPreviewTimeMs()
    {
        return _currentItem?.Kind == MediaKind.Video ? Math.Max(0, _previewPlayers[0].Time) : 0;
    }

    private void LibraryList_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        _libraryDragStart = e.GetPosition(LibraryList);
        var container = FindAncestor<ListBoxItem>((DependencyObject)e.OriginalSource);
        _libraryDragItem = container?.DataContext as MediaItem;
        _libraryDragIndex = container is null ? -1 : LibraryList.ItemContainerGenerator.IndexFromContainer(container);
        _suppressLibraryClick = false;
    }

    private void LibraryList_PreviewMouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        var item = FindAncestor<ListBoxItem>((DependencyObject)e.OriginalSource)?.DataContext as MediaItem;
        if (item is not null && _libraryDragStart is not null && !_suppressLibraryClick)
        {
            Present(item);
        }
        _suppressLibraryClick = false;
        _libraryDragStart = null;
        _libraryDragItem = null;
        _libraryDragIndex = -1;
    }

    private void LibraryList_PreviewMouseMove(object sender, WpfMouseEventArgs e)
    {
        if (e.LeftButton != MouseButtonState.Pressed || _libraryDragStart is null || _libraryDragItem is null) return;

        var position = e.GetPosition(LibraryList);
        var dx = Math.Abs(position.X - _libraryDragStart.Value.X);
        var dy = Math.Abs(position.Y - _libraryDragStart.Value.Y);
        if (dx < SystemParameters.MinimumHorizontalDragDistance && dy < SystemParameters.MinimumVerticalDragDistance) return;

        var data = new WpfDataObject();
        data.SetData(MediaDragFormat, _libraryDragItem.Id.ToString());
        if (_libraryDragIndex >= 0) data.SetData(MediaIndexDragFormat, _libraryDragIndex);
        _suppressLibraryClick = true;
        try
        {
            ShowDragPreview(_libraryDragItem);
            DragDrop.DoDragDrop(LibraryList, data, WpfDragDropEffects.Copy | WpfDragDropEffects.Move);
        }
        finally
        {
            HideDragPreview();
            HideInsertLine();
            _libraryDragStart = null;
            _libraryDragItem = null;
            _libraryDragIndex = -1;
        }
    }

    private void PlaylistDropTarget_DragOver(object sender, WpfDragEventArgs e)
    {
        if (sender == EventList && TryGetPresentationTargetAtPoint(e.GetPosition(EventList), out var slidesControl, out var presentation))
        {
            var acceptsSlide = e.Data.GetDataPresent(SlidePresentationDragFormat) && e.Data.GetDataPresent(SlideIndexDragFormat);
            var acceptsMedia = e.Data.GetDataPresent(MediaDragFormat) && GetDraggedMedia(e) is { Kind: MediaKind.Image or MediaKind.Video };
            e.Effects = acceptsSlide ? WpfDragDropEffects.Move : acceptsMedia ? WpfDragDropEffects.Copy : WpfDragDropEffects.None;
            if (e.Effects != WpfDragDropEffects.None)
            {
                ShowSlideInsertLine(slidesControl, GetSlideDropIndex(slidesControl, EventList.TranslatePoint(e.GetPosition(EventList), slidesControl)), presentation.Slides.Count);
                MoveDragPreviewToCursor();
            }
            e.Handled = true;
            return;
        }

        var isMedia = e.Data.GetDataPresent(MediaDragFormat);
        var isPlaylistItem = e.Data.GetDataPresent(PlaylistIndexDragFormat);
        e.Effects = isPlaylistItem ? WpfDragDropEffects.Move : isMedia ? WpfDragDropEffects.Copy : WpfDragDropEffects.None;
        if (e.Effects != WpfDragDropEffects.None && sender is WpfListBox list)
        {
            ShowInsertLine(list, GetDropIndex(list, e.GetPosition(list)));
            MoveDragPreviewToCursor();
        }
        e.Handled = true;
    }

    private void PlaylistDropTarget_DragLeave(object sender, WpfDragEventArgs e)
    {
        HideInsertLine();
        e.Handled = true;
    }

    private void PlaylistDropTarget_Drop(object sender, WpfDragEventArgs e)
    {
        if (sender == EventList && TryGetPresentationTargetAtPoint(e.GetPosition(EventList), out var slidesControl, out _))
        {
            PresentationSlides_Drop(slidesControl, e);
            return;
        }

        if (e.Data.GetDataPresent(PlaylistIndexDragFormat))
        {
            var fromIndex = (int)e.Data.GetData(PlaylistIndexDragFormat);
            var toIndex = sender is WpfListBox dropList ? GetDropIndex(dropList, e.GetPosition(dropList)) : _state.ActivePlaylist.Items.Count;
            var sourceName = e.Data.GetData(PlaylistSourceNameDragFormat) as string ?? _state.ActivePlaylist.Name;
            MovePlaylistItem(sourceName, fromIndex, _state.ActivePlaylist, toIndex);
            HideInsertLine();
            HideDragPreview();
            e.Handled = true;
            return;
        }

        if (!e.Data.GetDataPresent(MediaDragFormat)) return;
        var idText = e.Data.GetData(MediaDragFormat) as string;
        if (!Guid.TryParse(idText, out var id)) return;

        var item = _state.MediaLibrary.FirstOrDefault(media => media.Id == id);
        if (item is null) return;

        var index = sender is WpfListBox list ? GetDropIndex(list, e.GetPosition(list)) : _state.ActivePlaylist.Items.Count;
        if (index < 0 || index > _state.ActivePlaylist.Items.Count) index = _state.ActivePlaylist.Items.Count;
        _state.ActivePlaylist.Items.Insert(index, item);
        PlaylistList.SelectedIndex = index;
        EventList.ScrollIntoView(item);
        SaveState();
        HideInsertLine();
        HideDragPreview();
        e.Handled = true;
    }

    private void LibraryDropTarget_DragOver(object sender, WpfDragEventArgs e)
    {
        if (!e.Data.GetDataPresent(MediaIndexDragFormat))
        {
            e.Effects = WpfDragDropEffects.None;
            e.Handled = true;
            return;
        }

        e.Effects = WpfDragDropEffects.Move;
        ShowFlowInsertLine(LibraryList, GetFlowDropIndex(LibraryList, e.GetPosition(LibraryList)));
        MoveDragPreviewToCursor();
        e.Handled = true;
    }

    private void LibraryDropTarget_Drop(object sender, WpfDragEventArgs e)
    {
        if (!e.Data.GetDataPresent(MediaIndexDragFormat)) return;
        var fromIndex = (int)e.Data.GetData(MediaIndexDragFormat);
        var toIndex = GetFlowDropIndex(LibraryList, e.GetPosition(LibraryList));
        MoveMediaItem(fromIndex, toIndex);
        HideInsertLine();
        HideDragPreview();
        e.Handled = true;
    }

    private void PlaylistItemDragSource_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (FindAncestor<WpfButton>(e.OriginalSource as DependencyObject)?.DataContext is SlidePreview) return;
        if (sender is not WpfListBox list) return;
        var container = FindAncestor<ListBoxItem>((DependencyObject)e.OriginalSource);
        _playlistDragStart = e.GetPosition(list);
        _playlistDragIndex = container is null ? -1 : list.ItemContainerGenerator.IndexFromContainer(container);
    }

    private void PlaylistItemDragSource_PreviewMouseMove(object sender, WpfMouseEventArgs e)
    {
        if (FindAncestor<WpfButton>(e.OriginalSource as DependencyObject)?.DataContext is SlidePreview) return;
        if (sender is not WpfListBox list) return;
        if (e.LeftButton != MouseButtonState.Pressed || _playlistDragStart is null || _playlistDragIndex < 0) return;

        var position = e.GetPosition(list);
        var dx = Math.Abs(position.X - _playlistDragStart.Value.X);
        var dy = Math.Abs(position.Y - _playlistDragStart.Value.Y);
        if (dx < SystemParameters.MinimumHorizontalDragDistance && dy < SystemParameters.MinimumVerticalDragDistance) return;

        var item = _state.ActivePlaylist.Items[_playlistDragIndex];
        var data = new WpfDataObject();
        data.SetData(PlaylistIndexDragFormat, _playlistDragIndex);
        data.SetData(PlaylistSourceNameDragFormat, _state.ActivePlaylist.Name);
        try
        {
            ShowDragPreview(item);
            DragDrop.DoDragDrop(list, data, WpfDragDropEffects.Move);
        }
        finally
        {
            HideDragPreview();
            HideInsertLine();
            _playlistDragStart = null;
            _playlistDragIndex = -1;
        }
    }

    private MediaItem? GetDraggedMedia(WpfDragEventArgs e)
    {
        if (!e.Data.GetDataPresent(MediaDragFormat)) return null;
        var idText = e.Data.GetData(MediaDragFormat) as string;
        return Guid.TryParse(idText, out var id)
            ? _state.MediaLibrary.FirstOrDefault(media => media.Id == id)
            : null;
    }

    private Playlist? GetPlaylistAtPoint(WpfPoint point)
    {
        var element = PlaylistSelector.InputHitTest(point) as DependencyObject;
        var container = FindAncestor<ListBoxItem>(element);
        return container?.DataContext as Playlist;
    }

    private int GetDropIndex(WpfListBox list, WpfPoint point)
    {
        var element = list.InputHitTest(point) as DependencyObject;
        var container = FindAncestor<ListBoxItem>(element);
        if (container is null) return list.Items.Count;

        var index = list.ItemContainerGenerator.IndexFromContainer(container);
        var itemPoint = Mouse.GetPosition(container);
        if (itemPoint.Y > container.ActualHeight / 2) index++;
        return index;
    }

    private int GetSlideDropIndex(ItemsControl slidesControl, WpfPoint point)
    {
        var rowIndex = GetSlideDropIndexFromLayout(slidesControl, point);
        if (rowIndex >= 0) return rowIndex;

        var element = slidesControl.InputHitTest(point) as DependencyObject;
        var button = FindAncestor<WpfButton>(element);
        var presenter = FindAncestor<ContentPresenter>(element);
        if (button is null && presenter is not null)
        {
            button = FindVisualChild<WpfButton>(presenter);
        }

        var context = button?.DataContext ?? presenter?.Content;
        if (context is not SlidePreview slide) return slidesControl.Items.Count;

        var index = slide.Number - 1;
        var target = button as FrameworkElement ?? presenter as FrameworkElement;
        if (target is not null)
        {
            var itemPoint = slidesControl.TranslatePoint(point, target);
            if (itemPoint.X > target.ActualWidth / 2) index++;
        }
        return index;
    }

    private int GetSlideDropIndexFromLayout(ItemsControl slidesControl, WpfPoint point)
    {
        var items = new List<(int Index, Rect Bounds)>();
        for (var i = 0; i < slidesControl.Items.Count; i++)
        {
            if (slidesControl.ItemContainerGenerator.ContainerFromIndex(i) is not ContentPresenter presenter) continue;
            var origin = presenter.TranslatePoint(new WpfPoint(0, 0), slidesControl);
            items.Add((i, new Rect(origin.X, origin.Y, presenter.ActualWidth, presenter.ActualHeight)));
        }

        if (items.Count == 0) return -1;

        var row = items
            .Where(item => point.Y >= item.Bounds.Top - 4 && point.Y <= item.Bounds.Bottom + 4)
            .OrderBy(item => item.Bounds.Left)
            .ToList();

        if (row.Count == 0)
        {
            var nearestCenterY = items
                .OrderBy(item => Math.Abs(point.Y - (item.Bounds.Top + item.Bounds.Height / 2)))
                .First()
                .Bounds.Top;
            row = items
                .Where(item => Math.Abs(item.Bounds.Top - nearestCenterY) < 8)
                .OrderBy(item => item.Bounds.Left)
                .ToList();
        }

        foreach (var item in row)
        {
            if (point.X < item.Bounds.Left + item.Bounds.Width / 2) return item.Index;
        }

        return row[^1].Index + 1;
    }

    private int GetFlowDropIndex(WpfListBox list, WpfPoint point)
    {
        var element = list.InputHitTest(point) as DependencyObject;
        var container = FindAncestor<ListBoxItem>(element);
        if (container is null) return list.Items.Count;

        var index = list.ItemContainerGenerator.IndexFromContainer(container);
        var itemPoint = Mouse.GetPosition(container);
        if (itemPoint.X > container.ActualWidth / 2) index++;
        return index;
    }

    private void MoveMediaItem(int fromIndex, int toIndex)
    {
        if (fromIndex < 0 || fromIndex >= _state.MediaLibrary.Count) return;
        if (toIndex < 0) toIndex = 0;
        if (toIndex > _state.MediaLibrary.Count) toIndex = _state.MediaLibrary.Count;
        if (toIndex > fromIndex) toIndex--;
        if (toIndex == fromIndex) return;

        var item = _state.MediaLibrary[fromIndex];
        _state.MediaLibrary.RemoveAt(fromIndex);
        _state.MediaLibrary.Insert(toIndex, item);
        LibraryList.SelectedItem = item;
        SaveState();
    }

    private void MovePlaylistItem(string sourcePlaylistName, int fromIndex, Playlist targetPlaylist, int toIndex)
    {
        var sourcePlaylist = _state.Playlists.FirstOrDefault(p => p.Name == sourcePlaylistName) ?? _state.ActivePlaylist;
        var sourceItems = sourcePlaylist.Items;
        var targetItems = targetPlaylist.Items;
        if (fromIndex < 0 || fromIndex >= sourceItems.Count) return;
        if (toIndex < 0) toIndex = 0;
        if (toIndex > targetItems.Count) toIndex = targetItems.Count;
        if (ReferenceEquals(sourcePlaylist, targetPlaylist) && toIndex > fromIndex) toIndex--;
        if (ReferenceEquals(sourcePlaylist, targetPlaylist) && toIndex == fromIndex) return;

        var item = sourceItems[fromIndex];
        sourceItems.RemoveAt(fromIndex);
        if (toIndex > targetItems.Count) toIndex = targetItems.Count;
        targetItems.Insert(toIndex, item);
        SetActivePlaylist(targetPlaylist);
        PlaylistList.SelectedIndex = toIndex;
        EventList.SelectedIndex = toIndex;
        BringEventIndexIntoView(toIndex);
        SaveState();
    }

    private void MovePlaylist(int fromIndex, int toIndex)
    {
        if (fromIndex < 0 || fromIndex >= _state.Playlists.Count) return;
        if (toIndex < 0) toIndex = 0;
        if (toIndex > _state.Playlists.Count) toIndex = _state.Playlists.Count;
        if (toIndex > fromIndex) toIndex--;
        if (toIndex == fromIndex) return;

        var active = _state.ActivePlaylist;
        var playlist = _state.Playlists[fromIndex];
        _state.Playlists.RemoveAt(fromIndex);
        _state.Playlists.Insert(toIndex, playlist);
        SetActivePlaylist(active);
        SaveState();
    }

    private void MovePresentationSlide(MediaItem presentation, int fromIndex, int toIndex)
    {
        if (fromIndex < 0 || fromIndex >= presentation.Slides.Count) return;
        if (toIndex < 0) toIndex = 0;
        if (toIndex > presentation.Slides.Count) toIndex = presentation.Slides.Count;
        if (toIndex > fromIndex) toIndex--;
        if (toIndex == fromIndex) return;

        var slide = presentation.Slides[fromIndex];
        presentation.Slides.RemoveAt(fromIndex);
        presentation.Slides.Insert(toIndex, slide);
        if (presentation.Slides.Count > 0)
        {
            presentation.ThumbnailPath = presentation.Slides[0];
        }
        SaveState();
        EventList.Items.Refresh();
        PlaylistList.Items.Refresh();
    }

    private void BringEventIndexIntoView(int index)
    {
        if (index < 0 || index >= EventList.Items.Count) return;
        var item = EventList.Items[index];
        EventList.ScrollIntoView(item);
        EventList.Dispatcher.BeginInvoke(new Action(() =>
        {
            EventList.ScrollIntoView(item);
            if (EventList.ItemContainerGenerator.ContainerFromIndex(index) is ListBoxItem container)
            {
                container.BringIntoView();
            }
        }), System.Windows.Threading.DispatcherPriority.ContextIdle);
    }

    private static T? FindAncestor<T>(DependencyObject? start) where T : DependencyObject
    {
        var current = start;
        while (current is not null and not T)
        {
            current = VisualTreeHelper.GetParent(current);
        }
        return current as T;
    }

    private static T? FindVisualChild<T>(DependencyObject? start) where T : DependencyObject
    {
        if (start is null) return null;
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(start); i++)
        {
            var child = VisualTreeHelper.GetChild(start, i);
            if (child is T typed) return typed;
            var nested = FindVisualChild<T>(child);
            if (nested is not null) return nested;
        }
        return null;
    }

    private static IEnumerable<T> FindVisualChildren<T>(DependencyObject? start) where T : DependencyObject
    {
        if (start is null) yield break;
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(start); i++)
        {
            var child = VisualTreeHelper.GetChild(start, i);
            if (child is T typed) yield return typed;
            foreach (var nested in FindVisualChildren<T>(child))
            {
                yield return nested;
            }
        }
    }

    private void ShowDragPreview(MediaItem item)
    {
        HideDragPreview();
        var panel = new Border
        {
            Width = 150,
            Height = 58,
            Background = new SolidColorBrush(WpfColor.FromArgb(235, 24, 24, 24)),
            BorderBrush = WpfBrushes.DeepSkyBlue,
            BorderThickness = new Thickness(1),
            Padding = new Thickness(4),
            IsHitTestVisible = false
        };
        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(54) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        var previewPath = GetSafeImagePreviewPath(item);
        if (!string.IsNullOrWhiteSpace(previewPath))
        {
            try
            {
                var bitmap = new BitmapImage();
                bitmap.BeginInit();
                bitmap.CacheOption = BitmapCacheOption.OnLoad;
                bitmap.UriSource = new Uri(previewPath);
                bitmap.EndInit();
                bitmap.Freeze();

                var image = new WpfImage
                {
                    Source = bitmap,
                    Stretch = Stretch.Uniform
                };
                grid.Children.Add(image);
            }
            catch
            {
                // Some video files have no generated thumbnail. Drag should still continue.
            }
        }

        var title = new TextBlock
        {
            Text = item.Title,
            FontSize = 11,
            FontWeight = FontWeights.SemiBold,
            Foreground = WpfBrushes.White,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(7, 0, 0, 0)
        };
        Grid.SetColumn(title, 1);
        grid.Children.Add(title);
        panel.Child = grid;

        _dragPreviewPopup = new Popup
        {
            AllowsTransparency = true,
            Placement = PlacementMode.Absolute,
            IsHitTestVisible = false,
            Child = panel,
            IsOpen = true
        };
        MoveDragPreviewToCursor();
    }

    private static string GetSafeImagePreviewPath(MediaItem item)
    {
        if (!string.IsNullOrWhiteSpace(item.ThumbnailPath) && File.Exists(item.ThumbnailPath) && IsImageFile(item.ThumbnailPath))
        {
            return item.ThumbnailPath;
        }

        if (item.Kind == MediaKind.Image && File.Exists(item.Path) && IsImageFile(item.Path))
        {
            return item.Path;
        }

        return "";
    }

    private static bool IsImageFile(string path)
    {
        var ext = Path.GetExtension(path);
        return string.Equals(ext, ".jpg", StringComparison.OrdinalIgnoreCase) ||
               string.Equals(ext, ".jpeg", StringComparison.OrdinalIgnoreCase) ||
               string.Equals(ext, ".png", StringComparison.OrdinalIgnoreCase) ||
               string.Equals(ext, ".bmp", StringComparison.OrdinalIgnoreCase) ||
               string.Equals(ext, ".gif", StringComparison.OrdinalIgnoreCase) ||
               string.Equals(ext, ".webp", StringComparison.OrdinalIgnoreCase);
    }

    private void MoveDragPreviewToCursor()
    {
        if (_dragPreviewPopup is null) return;
        if (GetCursorPos(out var point))
        {
            _dragPreviewPopup.HorizontalOffset = point.X + 14;
            _dragPreviewPopup.VerticalOffset = point.Y + 16;
        }
    }

    private void HideDragPreview()
    {
        if (_dragPreviewPopup is null) return;
        _dragPreviewPopup.IsOpen = false;
        _dragPreviewPopup = null;
    }

    private void ShowInsertLine(WpfListBox list, int index)
    {
        if (_insertLinePopup?.Child is not Border line)
        {
            line = new Border
            {
                Height = 4,
                Background = WpfBrushes.DeepSkyBlue,
                IsHitTestVisible = false
            };
            _insertLinePopup = new Popup
            {
                AllowsTransparency = true,
                Placement = PlacementMode.Absolute,
                IsHitTestVisible = false,
                Child = line
            };
        }

        line.Height = 4;
        line.Width = Math.Max(60, list.ActualWidth - 12);
        var screenPoint = list.PointToScreen(new WpfPoint(6, 8));

        if (list.Items.Count > 0)
        {
            if (index < list.Items.Count && list.ItemContainerGenerator.ContainerFromIndex(index) is ListBoxItem before)
            {
                screenPoint = before.PointToScreen(new WpfPoint(0, -2));
            }
            else if (list.ItemContainerGenerator.ContainerFromIndex(list.Items.Count - 1) is ListBoxItem last)
            {
                screenPoint = last.PointToScreen(new WpfPoint(0, last.ActualHeight + 2));
            }
        }

        _insertLinePopup.HorizontalOffset = screenPoint.X + 4;
        _insertLinePopup.VerticalOffset = screenPoint.Y;
        _insertLinePopup.IsOpen = true;
    }

    private void ShowFlowInsertLine(WpfListBox list, int index)
    {
        if (_insertLinePopup?.Child is not Border line)
        {
            line = new Border
            {
                Width = 4,
                Background = WpfBrushes.DeepSkyBlue,
                IsHitTestVisible = false
            };
            _insertLinePopup = new Popup
            {
                AllowsTransparency = true,
                Placement = PlacementMode.Absolute,
                IsHitTestVisible = false,
                Child = line
            };
        }

        line.Width = 4;
        line.Height = 64;
        var screenPoint = list.PointToScreen(new WpfPoint(8, 8));
        var height = 64.0;

        if (list.Items.Count > 0)
        {
            if (index < list.Items.Count && list.ItemContainerGenerator.ContainerFromIndex(index) is ListBoxItem before)
            {
                screenPoint = before.PointToScreen(new WpfPoint(-2, 0));
                height = before.ActualHeight;
            }
            else if (list.ItemContainerGenerator.ContainerFromIndex(list.Items.Count - 1) is ListBoxItem last)
            {
                screenPoint = last.PointToScreen(new WpfPoint(last.ActualWidth + 2, 0));
                height = last.ActualHeight;
            }
        }

        line.Height = Math.Max(40, height);
        _insertLinePopup.HorizontalOffset = screenPoint.X;
        _insertLinePopup.VerticalOffset = screenPoint.Y;
        _insertLinePopup.IsOpen = true;
    }

    private void ShowSlideInsertLine(ItemsControl slidesControl, int index, int slideCount)
    {
        if (_insertLinePopup?.Child is not Border line)
        {
            line = new Border
            {
                Width = 4,
                Background = WpfBrushes.DeepSkyBlue,
                IsHitTestVisible = false
            };
            _insertLinePopup = new Popup
            {
                AllowsTransparency = true,
                Placement = PlacementMode.Absolute,
                IsHitTestVisible = false,
                Child = line
            };
        }

        line.Width = 4;
        line.Height = 102;
        var screenPoint = slidesControl.PointToScreen(new WpfPoint(0, 0));
        var height = 102.0;

        if (slideCount > 0)
        {
            if (index < slideCount && slidesControl.ItemContainerGenerator.ContainerFromIndex(index) is ContentPresenter before)
            {
                screenPoint = before.PointToScreen(new WpfPoint(-2, 0));
                height = before.ActualHeight;
            }
            else if (slidesControl.ItemContainerGenerator.ContainerFromIndex(slideCount - 1) is ContentPresenter last)
            {
                screenPoint = last.PointToScreen(new WpfPoint(last.ActualWidth + 2, 0));
                height = last.ActualHeight;
            }
        }

        line.Height = Math.Max(90, height);
        _insertLinePopup.HorizontalOffset = screenPoint.X;
        _insertLinePopup.VerticalOffset = screenPoint.Y;
        _insertLinePopup.IsOpen = true;
    }

    private void HideInsertLine()
    {
        if (_insertLinePopup is null) return;
        _insertLinePopup.IsOpen = false;
    }

    private void SaveState()
    {
        _stateStore.Save(_state, _selectedScreenIndex1, _selectedScreenIndex2, _bibleFontSize, _bibleReferenceFontSize, _eventIconScale,
            _bibleTextBoxX, _bibleTextBoxY, _bibleTextBoxWidth, _bibleTextBoxHeight,
            _bibleReferenceBoxX, _bibleReferenceBoxY, _bibleReferenceBoxWidth, _bibleReferenceBoxHeight,
            _bibleBackgroundColor, _bibleBackgroundImagePath, _bibleUnderlayEnabled, _bibleUnderlayColor,
            _bibleTextColor, _bibleReferenceColor, _bibleReferenceUnderlayEnabled, _bibleReferenceUnderlayColor,
            _bibleUnderlayCornerRadius, _bibleReferenceUnderlayCornerRadius, _bibleTextFontFamily, _bibleReferenceFontFamily,
            _bibleTextAlignment, _bibleReferenceAlignment, _bibleAllCaps);
    }

    private RemoteState CreateRemoteState()
    {
        if (!Dispatcher.CheckAccess()) return Dispatcher.Invoke(CreateRemoteState);

        return new RemoteState(
            _remoteControl.LocalUrl,
            _currentItem?.Title ?? "",
            _state.ActivePlaylist.Name,
            (_selectedSlidePresentation?.Id ?? _currentItem?.Id)?.ToString() ?? "",
            _selectedSlidePresentation is not null ? _selectedSlideIndex : -1,
            _bibleMode ? BibleVerseList.SelectedIndex : -1,
            CreateRemoteVideoPlaybackState(),
            CreateRemoteMusicPlaybackState(),
            _state.Playlists.Select(playlist => new RemotePlaylistItem(playlist.Name, ReferenceEquals(playlist, _state.ActivePlaylist), playlist.Items.Count)).ToList(),
            _state.ActivePlaylist.Items.Select(ToRemoteMediaItem).ToList(),
            BibleVerseList.Items.OfType<BibleVerseSlide>()
                .Select((slide, index) => new RemoteMediaItem(index.ToString(), slide.Reference, "bible", $"/api/thumb?type=bible&index={index}", Array.Empty<RemoteSlideItem>()))
                .ToList(),
            _bibleLibrary?.Books.Select((book, index) => new RemoteBibleBookItem(index, book.Name, ReferenceEquals(BibleBookSelector.SelectedItem, book))).ToList() ?? new List<RemoteBibleBookItem>(),
            (BibleBookSelector.SelectedItem as BibleBook)?.Chapters.Select((chapter, index) => new RemoteBibleChapterItem(index, chapter.Number, ReferenceEquals(BibleChapterSelector.SelectedItem, chapter))).ToList() ?? new List<RemoteBibleChapterItem>(),
            _state.MediaLibrary.Select(ToRemoteMediaItem).ToList(),
            _state.MusicLibrary.Select(ToRemoteMediaItem).ToList());
    }

    private RemotePlaybackState CreateRemoteVideoPlaybackState()
    {
        var hasVideo = _previewItem?.Kind == MediaKind.Video;
        var length = hasVideo ? Math.Max(0, _previewPlayers[0].Length) : 0;
        var time = hasVideo ? Math.Clamp(_previewPlayers[0].Time, 0, length > 0 ? length : long.MaxValue) : 0;
        return new RemotePlaybackState(hasVideo, hasVideo && _previewPlayers[0].IsPlaying, time, length, _previewItem?.Title ?? "");
    }

    private RemotePlaybackState CreateRemoteMusicPlaybackState()
    {
        var hasMusic = _musicItem is not null;
        var length = hasMusic ? Math.Max(0, _musicPlayer.Length) : 0;
        var time = hasMusic ? Math.Clamp(_musicPlayer.Time, 0, length > 0 ? length : long.MaxValue) : 0;
        return new RemotePlaybackState(hasMusic, hasMusic && _musicPlayer.IsPlaying, time, length, _musicItem?.Title ?? "");
    }

    private static RemoteMediaItem ToRemoteMediaItem(MediaItem item) =>
        new(
            item.Id.ToString(),
            item.Title,
            item.KindLabel,
            $"/api/thumb?type=media&id={item.Id}",
            item.Kind == MediaKind.Presentation
                ? item.Slides.Select((_, index) => new RemoteSlideItem(index, index + 1, $"/api/thumb?type=slide&id={item.Id}&index={index}")).ToList()
                : Array.Empty<RemoteSlideItem>());

    private bool HandleRemoteCommand(string command, Dictionary<string, string> parameters)
    {
        if (!Dispatcher.CheckAccess()) return Dispatcher.Invoke(() => HandleRemoteCommand(command, parameters));

        switch (command)
        {
            case "next":
                return NavigateLiveByKeyboard(1);
            case "prev":
                return NavigateLiveByKeyboard(-1);
            case "clear":
                ClearLiveOnly();
                return true;
            case "video":
                PreviewPlayPauseButton_Click(PreviewPlayPauseButton, new RoutedEventArgs());
                return true;
            case "videoStop":
                return RemoteStopVideo();
            case "videoSeek":
                return RemoteSeekVideo(parameters);
            case "music":
                MusicPlayButton_Click(MusicPlayButton, new RoutedEventArgs());
                return true;
            case "musicStop":
                MusicStopButton_Click(MusicStopButton, new RoutedEventArgs());
                return true;
            case "musicSeek":
                return RemoteSeekMusic(parameters);
            case "present":
                return RemotePresent(parameters);
            case "slide":
                return RemotePresentSlide(parameters);
            case "playlist":
                return RemoteSelectPlaylist(parameters);
            case "mediaItem":
                return RemotePresentMediaItem(parameters);
            case "bibleVerse":
                return RemotePresentBibleVerse(parameters);
            case "bibleBook":
                return RemoteSelectBibleBook(parameters);
            case "bibleChapter":
                return RemoteSelectBibleChapter(parameters);
            case "musicItem":
                return RemoteStartMusic(parameters);
            default:
                return false;
        }
    }

    private bool RemotePresent(Dictionary<string, string> parameters)
    {
        if (!TryGetRemoteMedia(parameters, _state.ActivePlaylist.Items, out var item)) return false;
        var index = _state.ActivePlaylist.Items.IndexOf(item);
        if (index >= 0)
        {
            _syncingSelection = true;
            PlaylistList.SelectedIndex = index;
            EventList.SelectedIndex = index;
            _syncingSelection = false;
            BringEventIndexIntoView(index);
        }

        if (item.Kind == MediaKind.Presentation && item.Slides.Count > 0)
        {
            PresentPresentationSlide(item, 0);
        }
        else
        {
            Present(item);
        }

        return true;
    }

    private bool RemoteSelectPlaylist(Dictionary<string, string> parameters)
    {
        Playlist? playlist = null;
        if (parameters.TryGetValue("index", out var indexText) && int.TryParse(indexText, out var index))
        {
            if (index >= 0 && index < _state.Playlists.Count) playlist = _state.Playlists[index];
        }
        else if (parameters.TryGetValue("name", out var name))
        {
            playlist = _state.Playlists.FirstOrDefault(p => string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase));
        }

        if (playlist is null) return false;
        SetActivePlaylist(playlist);
        SaveState();
        return true;
    }

    private bool RemotePresentMediaItem(Dictionary<string, string> parameters)
    {
        if (!TryGetRemoteMedia(parameters, _state.MediaLibrary, out var item)) return false;
        LibraryList.SelectedItem = item;
        Present(item);
        return true;
    }

    private bool RemotePresentBibleVerse(Dictionary<string, string> parameters)
    {
        if (!parameters.TryGetValue("index", out var indexText) || !int.TryParse(indexText, out var index)) return false;
        if (index < 0 || index >= BibleVerseList.Items.Count) return false;
        if (BibleVerseList.Items[index] is not BibleVerseSlide slide) return false;
        BibleVerseList.SelectedIndex = index;
        BibleVerseList.ScrollIntoView(slide);
        PresentBibleVerse(slide.Verse);
        return true;
    }

    private bool RemoteSelectBibleBook(Dictionary<string, string> parameters)
    {
        if (!parameters.TryGetValue("index", out var indexText) || !int.TryParse(indexText, out var index)) return false;
        if (_bibleLibrary is null || index < 0 || index >= _bibleLibrary.Books.Count) return false;
        BibleBookSelector.SelectedIndex = index;
        return true;
    }

    private bool RemoteSelectBibleChapter(Dictionary<string, string> parameters)
    {
        if (!parameters.TryGetValue("index", out var indexText) || !int.TryParse(indexText, out var index)) return false;
        if (BibleBookSelector.SelectedItem is not BibleBook book || index < 0 || index >= book.Chapters.Count) return false;
        BibleChapterSelector.SelectedIndex = index;
        return true;
    }

    private bool RemotePresentSlide(Dictionary<string, string> parameters)
    {
        if (!TryGetRemoteMedia(parameters, _state.ActivePlaylist.Items, out var item)) return false;
        if (item.Kind != MediaKind.Presentation || !parameters.TryGetValue("index", out var indexText) || !int.TryParse(indexText, out var index)) return false;
        if (index < 0 || index >= item.Slides.Count) return false;

        PresentPresentationSlide(item, index);
        var playlistIndex = _state.ActivePlaylist.Items.IndexOf(item);
        if (playlistIndex >= 0)
        {
            _syncingSelection = true;
            PlaylistList.SelectedIndex = playlistIndex;
            EventList.SelectedIndex = playlistIndex;
            _syncingSelection = false;
            BringEventIndexIntoView(playlistIndex);
        }

        return true;
    }

    private bool RemoteStartMusic(Dictionary<string, string> parameters)
    {
        if (!TryGetRemoteMedia(parameters, _state.MusicLibrary, out var item)) return false;
        MusicList.SelectedItem = item;
        StartMusic(item);
        return true;
    }

    private bool RemoteStopVideo()
    {
        if (_previewItem?.Kind != MediaKind.Video) return false;
        ClearLiveOnly();
        return true;
    }

    private bool RemoteSeekVideo(Dictionary<string, string> parameters)
    {
        if (_previewItem?.Kind != MediaKind.Video || _previewPlayers[0].Length <= 0) return false;
        if (!TryGetRemoteRatio(parameters, out var ratio)) return false;

        var time = (long)(_previewPlayers[0].Length * ratio);
        foreach (var player in _previewPlayers) player.Time = time;
        foreach (var output in _outputs) output?.SetPlaybackTime(time);
        UpdatePreviewProgress();
        return true;
    }

    private bool RemoteSeekMusic(Dictionary<string, string> parameters)
    {
        if (_musicItem is null || _musicPlayer.Length <= 0) return false;
        if (!TryGetRemoteRatio(parameters, out var ratio)) return false;

        _musicPlayer.Time = (long)(_musicPlayer.Length * ratio);
        UpdateMusicProgress();
        return true;
    }

    private static bool TryGetRemoteRatio(Dictionary<string, string> parameters, out double ratio)
    {
        ratio = 0;
        if (!parameters.TryGetValue("value", out var raw)) return false;
        if (!double.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out ratio)) return false;
        ratio = Math.Clamp(ratio, 0, 1);
        return true;
    }

    private static bool TryGetRemoteMedia(Dictionary<string, string> parameters, IEnumerable<MediaItem> source, out MediaItem item)
    {
        item = null!;
        if (!parameters.TryGetValue("id", out var idText) || !Guid.TryParse(idText, out var id)) return false;
        item = source.FirstOrDefault(media => media.Id == id)!;
        return item is not null;
    }

    private string? ResolveRemoteImagePath(Dictionary<string, string> parameters)
    {
        if (!Dispatcher.CheckAccess()) return Dispatcher.Invoke(() => ResolveRemoteImagePath(parameters));
        if (!parameters.TryGetValue("type", out var type)) return null;

        if (string.Equals(type, "bible", StringComparison.OrdinalIgnoreCase))
        {
            if (!parameters.TryGetValue("index", out var indexText) || !int.TryParse(indexText, out var index)) return null;
            return index >= 0 && index < BibleVerseList.Items.Count && BibleVerseList.Items[index] is BibleVerseSlide slide
                ? slide.PreviewPath
                : null;
        }

        if (!parameters.TryGetValue("id", out var idText) || !Guid.TryParse(idText, out var id)) return null;
        var item = _state.ActivePlaylist.Items
            .Concat(_state.MediaLibrary)
            .Concat(_state.MusicLibrary)
            .FirstOrDefault(media => media.Id == id);
        if (item is null) return null;

        if (string.Equals(type, "slide", StringComparison.OrdinalIgnoreCase))
        {
            if (!parameters.TryGetValue("index", out var indexText) || !int.TryParse(indexText, out var index)) return null;
            if (index < 0 || index >= item.Slides.Count) return null;
            var slidePath = item.Slides[index];
            return File.Exists(slidePath) ? slidePath : null;
        }

        var path = !string.IsNullOrWhiteSpace(item.ThumbnailPath) ? item.ThumbnailPath : item.Path;
        return File.Exists(path) ? path : null;
    }

    private void RefreshActiveHighlights()
    {
        Dispatcher.BeginInvoke(new Action(() =>
        {
            var activePath = _selectedSlidePresentation is not null &&
                             _selectedSlideIndex >= 0 &&
                             _selectedSlideIndex < _selectedSlidePresentation.Slides.Count
                ? _selectedSlidePresentation.Slides[_selectedSlideIndex]
                : _currentItem?.Path ?? "";
            var activeMediaId = _selectedSlidePresentation?.Id ?? _currentItem?.Id;

            foreach (var button in FindVisualChildren<WpfButton>(EventList))
            {
                if (button.DataContext is not SlidePreview) continue;
                var isActive = button.Tag is string path &&
                               !string.IsNullOrWhiteSpace(activePath) &&
                               string.Equals(path, activePath, StringComparison.OrdinalIgnoreCase);
                button.Background = new SolidColorBrush(isActive ? WpfColor.FromRgb(90, 47, 18) : WpfColor.FromRgb(24, 24, 24));
                button.BorderBrush = new SolidColorBrush(isActive ? WpfColor.FromRgb(201, 119, 36) : WpfColor.FromRgb(74, 74, 74));
                button.BorderThickness = isActive ? new Thickness(2) : new Thickness(1);
            }

            foreach (var border in FindVisualChildren<Border>(this))
            {
                if (border.Tag as string != "ActiveMediaCard") continue;
                var item = border.DataContext as MediaItem;
                var isActive = item is not null &&
                               ((activeMediaId.HasValue && item.Id == activeMediaId.Value) ||
                                (!string.IsNullOrWhiteSpace(activePath) && string.Equals(item.Path, activePath, StringComparison.OrdinalIgnoreCase)));
                border.Background = new SolidColorBrush(isActive ? WpfColor.FromRgb(90, 47, 18) : WpfColor.FromRgb(24, 24, 24));
                border.BorderBrush = new SolidColorBrush(isActive ? WpfColor.FromRgb(201, 119, 36) : WpfColor.FromRgb(74, 74, 74));
                border.BorderThickness = isActive ? new Thickness(2) : new Thickness(1);
            }
        }), System.Windows.Threading.DispatcherPriority.Background);
    }

    [DllImport("user32.dll")]
    private static extern bool GetCursorPos(out NativePoint point);

    [StructLayout(LayoutKind.Sequential)]
    private struct NativePoint
    {
        public int X;
        public int Y;
    }

    private void SetAllPreviews(MediaItem? item, bool live)
    {
        if (item?.Kind != MediaKind.Video)
        {
            StopPreviewPlayback();
            _previewItem = null;
        }
        PreviewHost1.Children.Clear();
        PreviewHost2.Children.Clear();
        RenderPreview(PreviewHost1, item, 0);
        RenderPreview(PreviewHost2, item, 1);
        PreviewPlayPauseButton.IsEnabled = item?.Kind == MediaKind.Video;
        PreviewProgressSlider.IsEnabled = item?.Kind == MediaKind.Video;
    }

    private void RenderPreview(Grid host, MediaItem? item, int previewSlot)
    {
        if (item is null)
        {
            host.Children.Add(new TextBlock
            {
                Text = "Waiting for media",
                Foreground = WpfBrushes.DarkGray,
                FontSize = 15,
                FontWeight = FontWeights.SemiBold,
                HorizontalAlignment = System.Windows.HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            });
            return;
        }

        if (item.Kind == MediaKind.Image || item.Kind == MediaKind.Presentation)
        {
            var path = item.Kind == MediaKind.Presentation && item.Slides.Count > 0 ? item.Slides[0] : item.Path;
            if (File.Exists(path))
            {
                host.Children.Add(new WpfImage
                {
                    Stretch = Stretch.Uniform,
                    Source = new BitmapImage(new Uri(path))
                });
                return;
            }
        }

        if (item.Kind == MediaKind.Video && File.Exists(item.Path))
        {
            var videoView = new VideoView
            {
                MediaPlayer = _previewPlayers[previewSlot],
                HorizontalAlignment = System.Windows.HorizontalAlignment.Stretch,
                VerticalAlignment = VerticalAlignment.Stretch
            };
            host.Children.Add(videoView);
            if (_previewItem is null || !string.Equals(_previewItem.Path, item.Path, StringComparison.OrdinalIgnoreCase))
            {
                StartPreviewPlayback(item);
            }
            return;
        }

        host.Children.Add(new TextBlock
        {
            Text = $"{item.Kind}: {item.Title}",
            Foreground = WpfBrushes.White,
            FontSize = 14,
            FontWeight = FontWeights.SemiBold,
            HorizontalAlignment = System.Windows.HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            TextAlignment = TextAlignment.Center
        });
    }

    private void StopPreviewPlayback()
    {
        foreach (var player in _previewPlayers)
        {
            if (player.IsPlaying) player.Stop();
        }
        for (var i = 0; i < _previewMedia.Length; i++)
        {
            _previewMedia[i]?.Dispose();
            _previewMedia[i] = null;
        }
        _previewTimer.Stop();
        PreviewProgressSlider.Value = 0;
        PreviewTimeText.Text = "0:00";
        PreviewPlayPauseButton.Content = "▶";
    }

    private void StartPreviewPlayback(MediaItem item)
    {
        StopPreviewPlayback();
        for (var i = 0; i < _previewPlayers.Length; i++)
        {
            var media = new VlcMedia(_previewLibVlc, new Uri(item.Path));
            _previewMedia[i] = media;
            _previewPlayers[i].Play(media);
            _previewPlayers[i].Mute = true;
            _previewPlayers[i].Volume = 0;
        }
        _previewItem = item;
        _previewTimer.Start();
        PreviewPlayPauseButton.Content = "⏸";
        Dispatcher.BeginInvoke(new Action(() => SyncPreviewPlayers()), System.Windows.Threading.DispatcherPriority.Background);
    }

    private void PreviewPlayPauseButton_Click(object sender, RoutedEventArgs e)
    {
        if (_previewItem?.Kind != MediaKind.Video) return;
        if (_previewPlayers[0].IsPlaying)
        {
            foreach (var player in _previewPlayers) player.Pause();
        }
        else
        {
            foreach (var player in _previewPlayers) player.Play();
        }
        foreach (var output in _outputs) output?.SetPaused(!_previewPlayers[0].IsPlaying);
        PreviewPlayPauseButton.Content = _previewPlayers[0].IsPlaying ? "⏸" : "▶";
    }

    private void PreviewProgressSlider_PreviewMouseDown(object sender, MouseButtonEventArgs e)
    {
        _seekingPreview = true;
    }

    private void PreviewProgressSlider_PreviewMouseUp(object sender, MouseButtonEventArgs e)
    {
        SeekPreviewToSlider();
        _seekingPreview = false;
    }

    private void PreviewProgressSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_seekingPreview) UpdatePreviewTimeTextFromSlider();
    }

    private void MusicPlayButton_Click(object sender, RoutedEventArgs e)
    {
        if (_musicItem is null && MusicList.SelectedItem is MediaItem selected) _musicItem = selected;
        if (_musicItem is null) return;

        if (_musicMedia is null || !string.Equals(_musicItem.Path, _loadedMusicPath, StringComparison.OrdinalIgnoreCase))
        {
            StartMusic(_musicItem);
            return;
        }

        if (_musicPlayer.IsPlaying)
        {
            _musicPlayer.Pause();
        }
        else
        {
            _musicPlayer.Play();
        }
        MusicPlayButton.Content = _musicPlayer.IsPlaying ? "⏸" : "▶";
    }

    private void MusicStopButton_Click(object sender, RoutedEventArgs e)
    {
        StopMusic();
    }

    private void MusicProgressSlider_PreviewMouseDown(object sender, MouseButtonEventArgs e)
    {
        _seekingMusic = true;
    }

    private void MusicProgressSlider_PreviewMouseUp(object sender, MouseButtonEventArgs e)
    {
        if (_musicPlayer.Length > 0)
        {
            _musicPlayer.Time = (long)(_musicPlayer.Length * (MusicProgressSlider.Value / MusicProgressSlider.Maximum));
        }
        _seekingMusic = false;
    }

    private void MusicProgressSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_seekingMusic && _musicPlayer.Length > 0)
        {
            var time = (long)(_musicPlayer.Length * (MusicProgressSlider.Value / MusicProgressSlider.Maximum));
            MusicTimeText.Text = $"{FormatTime(time)} / {FormatTime(_musicPlayer.Length)}";
        }
    }

    private void StartMusic(MediaItem item)
    {
        StopMusic();
        _musicItem = item;
        _loadedMusicPath = item.Path;
        _musicMedia = new VlcMedia(_musicLibVlc, new Uri(item.Path));
        _musicPlayer.Play(_musicMedia);
        _musicPlayer.Mute = false;
        _musicPlayer.Volume = 100;
        _musicTimer.Start();
        MusicPlayButton.Content = "⏸";
    }

    private void StopMusic()
    {
        if (_musicPlayer.IsPlaying) _musicPlayer.Stop();
        _musicMedia?.Dispose();
        _musicMedia = null;
        _loadedMusicPath = "";
        _musicTimer.Stop();
        MusicProgressSlider.Value = 0;
        MusicTimeText.Text = "0:00";
        MusicPlayButton.Content = "▶";
    }

    private void UpdateMusicProgress()
    {
        if (_musicPlayer.Length <= 0) return;
        if (!_seekingMusic)
        {
            MusicProgressSlider.Value = Math.Clamp((double)_musicPlayer.Time / _musicPlayer.Length * MusicProgressSlider.Maximum, 0, MusicProgressSlider.Maximum);
            MusicTimeText.Text = $"{FormatTime(_musicPlayer.Time)} / {FormatTime(_musicPlayer.Length)}";
        }

        if (!_musicPlayer.IsPlaying && _musicPlayer.Time >= _musicPlayer.Length - 300)
        {
            if (MusicLoopCheckBox.IsChecked == true && _musicItem is not null)
            {
                StartMusic(_musicItem);
            }
            else
            {
                MusicPlayButton.Content = "▶";
            }
        }
        else
        {
            MusicPlayButton.Content = _musicPlayer.IsPlaying ? "⏸" : "▶";
        }
    }

    private void SeekPreviewToSlider()
    {
        if (_previewItem?.Kind != MediaKind.Video || _previewPlayers[0].Length <= 0) return;
        var time = (long)(_previewPlayers[0].Length * (PreviewProgressSlider.Value / PreviewProgressSlider.Maximum));
        foreach (var player in _previewPlayers) player.Time = time;
        foreach (var output in _outputs) output?.SetPlaybackTime(time);
    }

    private void UpdatePreviewProgress()
    {
        if (_previewItem?.Kind != MediaKind.Video || _previewPlayers[0].Length <= 0)
        {
            return;
        }

        if (!_seekingPreview)
        {
            SyncPreviewPlayers();
            SyncOutputPlayers();
            PreviewProgressSlider.Value = Math.Clamp((double)_previewPlayers[0].Time / _previewPlayers[0].Length * PreviewProgressSlider.Maximum, 0, PreviewProgressSlider.Maximum);
            PreviewTimeText.Text = $"{FormatTime(_previewPlayers[0].Time)} / {FormatTime(_previewPlayers[0].Length)}";
        }

        PreviewPlayPauseButton.Content = _previewPlayers[0].IsPlaying ? "⏸" : "▶";
    }

    private void UpdatePreviewTimeTextFromSlider()
    {
        if (_previewPlayers[0].Length <= 0) return;
        var time = (long)(_previewPlayers[0].Length * (PreviewProgressSlider.Value / PreviewProgressSlider.Maximum));
        PreviewTimeText.Text = $"{FormatTime(time)} / {FormatTime(_previewPlayers[0].Length)}";
    }

    private void SyncPreviewPlayers()
    {
        var masterTime = _previewPlayers[0].Time;
        for (var i = 1; i < _previewPlayers.Length; i++)
        {
            if (_previewPlayers[0].IsPlaying && !_previewPlayers[i].IsPlaying)
            {
                _previewPlayers[i].Play();
            }
            else if (!_previewPlayers[0].IsPlaying && _previewPlayers[i].IsPlaying)
            {
                _previewPlayers[i].Pause();
            }

            if (Math.Abs(_previewPlayers[i].Time - masterTime) > 700)
            {
                _previewPlayers[i].Time = masterTime;
            }
        }
    }

    private void SyncOutputPlayers()
    {
        if (_currentItem?.Kind != MediaKind.Video) return;

        var masterTime = _previewPlayers[0].Time;
        foreach (var output in _outputs)
        {
            if (output is null) continue;
            if (Math.Abs(output.PlaybackTime - masterTime) > 900)
            {
                output.SetPlaybackTime(masterTime);
            }

            output.SetPaused(!_previewPlayers[0].IsPlaying);
        }

        ConfigureOutputAudio();
    }

    private static string FormatTime(long milliseconds)
    {
        var time = TimeSpan.FromMilliseconds(Math.Max(0, milliseconds));
        return time.TotalHours >= 1 ? time.ToString(@"h\:mm\:ss") : time.ToString(@"m\:ss");
    }

    private void DisposePreviewPlayback()
    {
        StopMusic();
        _musicPlayer.Dispose();
        _musicLibVlc.Dispose();
        StopPreviewPlayback();
        foreach (var player in _previewPlayers) player.Dispose();
        _previewLibVlc.Dispose();
    }
}

