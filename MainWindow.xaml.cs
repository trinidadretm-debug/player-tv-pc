using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Threading;
using PlayerTvPC.Models;
using PlayerTvPC.Services;
using LibVLCSharp.Shared;
using LibVLCSharp.WPF;
using MediaPlayer = LibVLCSharp.Shared.MediaPlayer;

namespace PlayerTvPC
{
    public partial class MainWindow : Window
    {
        [System.Runtime.InteropServices.DllImport("dwmapi.dll")]
        private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int attrValue, int attrSize);

        [System.Runtime.InteropServices.DllImport("user32.dll")]
        private static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);

        [System.Runtime.InteropServices.DllImport("user32.dll")]
        private static extern bool EnableWindow(IntPtr hWnd, bool bEnable);

        private delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);

        [System.Runtime.InteropServices.DllImport("user32.dll")]
        private static extern bool EnumChildWindows(IntPtr hWndParent, EnumWindowsProc lpEnumFunc, IntPtr lParam);

        [System.Runtime.InteropServices.DllImport("user32.dll")]
        private static extern bool EnumThreadWindows(uint dwThreadId, EnumWindowsProc lpfn, IntPtr lParam);

        [System.Runtime.InteropServices.DllImport("kernel32.dll")]
        private static extern uint GetCurrentThreadId();

        [System.Runtime.InteropServices.DllImport("user32.dll", SetLastError = true, CharSet = System.Runtime.InteropServices.CharSet.Auto)]
        private static extern int GetWindowText(IntPtr hWnd, System.Text.StringBuilder lpString, int nMaxCount);

        [System.Runtime.InteropServices.DllImport("user32.dll", SetLastError = true, CharSet = System.Runtime.InteropServices.CharSet.Auto)]
        private static extern int GetClassName(IntPtr hWnd, System.Text.StringBuilder lpClassName, int nMaxCount);

        [System.Runtime.InteropServices.DllImport("user32.dll", EntryPoint = "GetWindowLong")]
        private static extern int GetWindowLong32(IntPtr hWnd, int nIndex);

        [System.Runtime.InteropServices.DllImport("user32.dll", EntryPoint = "GetWindowLongPtr")]
        private static extern IntPtr GetWindowLongPtr64(IntPtr hWnd, int nIndex);

        private static int GetWindowLong(IntPtr hWnd, int nIndex)
        {
            if (IntPtr.Size == 8)
                return (int)GetWindowLongPtr64(hWnd, nIndex).ToInt64();
            else
                return GetWindowLong32(hWnd, nIndex);
        }

        [System.Runtime.InteropServices.DllImport("user32.dll", EntryPoint = "SetWindowLong")]
        private static extern int SetWindowLong32(IntPtr hWnd, int nIndex, int dwNewLong);

        [System.Runtime.InteropServices.DllImport("user32.dll", EntryPoint = "SetWindowLongPtr")]
        private static extern IntPtr SetWindowLongPtr64(IntPtr hWnd, int nIndex, IntPtr dwNewLong);

        private static int SetWindowLong(IntPtr hWnd, int nIndex, int dwNewLong)
        {
            if (IntPtr.Size == 8)
                return (int)SetWindowLongPtr64(hWnd, nIndex, new IntPtr(dwNewLong)).ToInt64();
            else
                return SetWindowLong32(hWnd, nIndex, dwNewLong);
        }

        [System.Runtime.InteropServices.DllImport("user32.dll")]
        private static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter, int X, int Y, int cx, int cy, uint uFlags);

        [System.Runtime.InteropServices.DllImport("user32.dll", EntryPoint = "SetClassLongPtr")]
        private static extern IntPtr SetClassLongPtr64(IntPtr hWnd, int nIndex, IntPtr dwNewLong);

        [System.Runtime.InteropServices.DllImport("user32.dll", EntryPoint = "SetClassLong")]
        private static extern int SetClassLong32(IntPtr hWnd, int nIndex, int dwNewLong);

        private static IntPtr SetClassLongPtr(IntPtr hWnd, int nIndex, IntPtr dwNewLong)
        {
            if (IntPtr.Size == 8)
                return SetClassLongPtr64(hWnd, nIndex, dwNewLong);
            else
                return new IntPtr(SetClassLong32(hWnd, nIndex, dwNewLong.ToInt32()));
        }

        [System.Runtime.InteropServices.DllImport("gdi32.dll")]
        private static extern IntPtr CreateSolidBrush(int crColor);

        [System.Runtime.InteropServices.DllImport("gdi32.dll")]
        private static extern IntPtr CreateRoundRectRgn(int x1, int y1, int x2, int y2, int cx, int cy);

        [System.Runtime.InteropServices.DllImport("user32.dll")]
        private static extern int SetWindowRgn(IntPtr hWnd, IntPtr hRgn, bool bRedraw);

        [System.Runtime.InteropServices.DllImport("user32.dll")]
        private static extern IntPtr MonitorFromWindow(IntPtr handle, uint flags);

        [System.Runtime.InteropServices.DllImport("user32.dll", SetLastError = true, CharSet = System.Runtime.InteropServices.CharSet.Auto)]
        [return: System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.Bool)]
        private static extern bool GetMonitorInfo(IntPtr hMonitor, [System.Runtime.InteropServices.In, System.Runtime.InteropServices.Out] MONITORINFO lpmi);

        [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
        private struct POINT
        {
            public int x;
            public int y;
        }

        [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
        private struct MINMAXINFO
        {
            public POINT ptReserved;
            public POINT ptMaxSize;
            public POINT ptMaxPosition;
            public POINT ptMinTrackSize;
            public POINT ptMaxTrackSize;
        }

        [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
        private struct RECT
        {
            public int Left;
            public int Top;
            public int Right;
            public int Bottom;
        }

        [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential, CharSet = System.Runtime.InteropServices.CharSet.Auto)]
        private class MONITORINFO
        {
            public int cbSize = System.Runtime.InteropServices.Marshal.SizeOf(typeof(MONITORINFO));
            public RECT rcMonitor = new RECT();
            public RECT rcWork = new RECT();
            public int dwFlags = 0;
        }

        private const int GCLP_HBRBACKGROUND = -10;
        private const int WM_ERASEBKGND = 0x0014;
        private const int WM_GETMINMAXINFO = 0x0024;
        private const uint MONITOR_DEFAULTTONEAREST = 0x00000002;

        private const int SW_HIDE = 0;
        private const int SW_SHOW = 5;
        private const int GWL_EXSTYLE = -20;
        private const int WS_EX_TRANSPARENT = 0x00000020;
        private const uint SWP_NOSIZE = 0x0001;
        private const uint SWP_NOMOVE = 0x0002;
        private const uint SWP_NOZORDER = 0x0004;
        private const uint SWP_NOACTIVATE = 0x0010;
        private const uint SWP_HIDEWINDOW = 0x0080;
        private const uint SWP_SHOWWINDOW = 0x0040;

        private object? _savedPlayerOverlayContent;

        private void SetVlcOverlayVisible(bool visible)
        {
            try
            {
                var mainHwnd = new System.Windows.Interop.WindowInteropHelper(this).Handle;

                // 1. A nivel de WPF: Gestionar todas las ventanas secundarias creadas por LibVLCSharp
                foreach (Window win in System.Windows.Application.Current.Windows)
                {
                    if (win != this)
                    {
                        try
                        {
                            if (visible)
                            {
                                win.Visibility = Visibility.Visible;
                            }
                            else
                            {
                                win.Visibility = Visibility.Collapsed;
                                win.Hide();
                            }
                        }
                        catch { }
                    }
                }

                // 2. A nivel de Win32: Desactivar / Restaurar las ventanas del hilo que corresponden al overlay de LibVLC
                uint threadId = GetCurrentThreadId();
                EnumThreadWindows(threadId, (hWnd, lParam) =>
                {
                    if (hWnd != mainHwnd)
                    {
                        var sbTitle = new System.Text.StringBuilder(256);
                        GetWindowText(hWnd, sbTitle, 256);
                        string title = sbTitle.ToString();

                        var sbClass = new System.Text.StringBuilder(256);
                        GetClassName(hWnd, sbClass, 256);
                        string className = sbClass.ToString();

                        bool isVlcWindow = title.Contains("LibVLC", StringComparison.OrdinalIgnoreCase) ||
                                           className.Contains("VLC", StringComparison.OrdinalIgnoreCase);

                        if (isVlcWindow)
                        {
                            if (visible)
                            {
                                int exStyle = GetWindowLong(hWnd, GWL_EXSTYLE);
                                SetWindowLong(hWnd, GWL_EXSTYLE, exStyle & ~WS_EX_TRANSPARENT);
                                EnableWindow(hWnd, true);
                                ShowWindow(hWnd, SW_SHOW);
                            }
                            else
                            {
                                int exStyle = GetWindowLong(hWnd, GWL_EXSTYLE);
                                SetWindowLong(hWnd, GWL_EXSTYLE, exStyle | WS_EX_TRANSPARENT);
                                ShowWindow(hWnd, SW_HIDE);
                                EnableWindow(hWnd, false);
                                SetWindowPos(hWnd, IntPtr.Zero, -10000, -10000, 0, 0, SWP_NOZORDER | SWP_NOACTIVATE | SWP_HIDEWINDOW);
                            }
                        }
                    }
                    return true;
                }, IntPtr.Zero);
            }
            catch (Exception ex)
            {
                App.LogCrash("SetVlcOverlayVisible", ex);
            }
        }

        private void HideAllChildHwnds()
        {
            try
            {
                SetVlcOverlayVisible(false);
                var mainHwnd = new System.Windows.Interop.WindowInteropHelper(this).Handle;
                if (mainHwnd != IntPtr.Zero)
                {
                    EnumChildWindows(mainHwnd, (child, l) =>
                    {
                        ShowWindow(child, SW_HIDE);
                        EnableWindow(child, false);
                        return true;
                    }, IntPtr.Zero);
                }
            }
            catch { }
        }

        private void ShowAllChildHwnds()
        {
            try
            {
                var mainHwnd = new System.Windows.Interop.WindowInteropHelper(this).Handle;
                if (mainHwnd != IntPtr.Zero)
                {
                    EnumChildWindows(mainHwnd, (child, l) =>
                    {
                        ShowWindow(child, SW_SHOW);
                        EnableWindow(child, true);
                        return true;
                    }, IntPtr.Zero);
                }
                SetVlcOverlayVisible(true);
            }
            catch { }
        }

        private const int DWMWA_WINDOW_CORNER_PREFERENCE = 33;
        private const int DWMWCP_DONOTROUND = 1;
        private const int DWMWCP_ROUND = 2;

        private const double MinuteWidth = 4.5;
        private const double ChannelRowHeight = 64.0;
        private const int PastMinutes = 0;
        private const int FutureMinutes = 480;

        // Pinceles congelados (Frozen Brushes) en memoria GPU para rendimiento máximo de renderizado
        private static readonly SolidColorBrush SideRowBorderBrush = CreateFrozenBrush(255, 26, 36, 54);
        private static readonly SolidColorBrush SideRowFocusedBrush = CreateFrozenBrush(255, 14, 38, 66);
        private static readonly SolidColorBrush CellBorderBrush = CreateFrozenBrush(255, 30, 41, 59);
        private static readonly SolidColorBrush CellLiveBorderBrush = CreateFrozenBrush(255, 0, 210, 255);
        // Lista rápida sobre el vídeo: translúcida para que no tape la imagen
        private static readonly SolidColorBrush DrawerRowBrush = CreateFrozenBrush(64, 10, 13, 21);
        private static readonly SolidColorBrush DrawerRowBorderBrush = CreateFrozenBrush(38, 255, 255, 255);
        private static readonly SolidColorBrush DrawerRowTunedBrush = CreateFrozenBrush(102, 0, 110, 170);
        private static readonly SolidColorBrush CellLiveFillBrush = CreateFrozenBrush(120, 0, 102, 255);
        private static readonly SolidColorBrush CellFocusedBorderBrush = CreateFrozenBrush(255, 0, 210, 255);
        private static readonly SolidColorBrush CellFocusedBgBrush = CreateFrozenBrush(255, 14, 46, 77);
        private static readonly SolidColorBrush StarActiveBrush = CreateFrozenBrush(255, 255, 190, 11);
        private static readonly SolidColorBrush StarInactiveBrush = CreateFrozenBrush(120, 255, 255, 255);
        private static readonly SolidColorBrush BgCardStaticBrush = CreateFrozenBrush(255, 17, 24, 39);
        private static readonly SolidColorBrush CyanStaticBrush = CreateFrozenBrush(255, 0, 210, 255);
        private static readonly SolidColorBrush GreenStaticBrush = CreateFrozenBrush(255, 0, 245, 155);
        private static readonly SolidColorBrush TextSecondaryStaticBrush = CreateFrozenBrush(210, 255, 255, 255);
        private static readonly SolidColorBrush TextMutedStaticBrush = CreateFrozenBrush(140, 255, 255, 255);
        private static readonly System.Globalization.CultureInfo _esCulture = new System.Globalization.CultureInfo("es-ES");

        // Estilos Neón para Hora RD (Blanco Neón, AM Amarillo Neón, PM Azul Neón)
        private static readonly SolidColorBrush NeonYellowBrush = CreateFrozenBrush(255, 255, 230, 0);
        private static readonly SolidColorBrush NeonYellowBgBrush = CreateFrozenBrush(38, 255, 230, 0);
        private static readonly SolidColorBrush NeonYellowBorderBrush = CreateFrozenBrush(120, 255, 230, 0);

        private static readonly SolidColorBrush NeonBlueBrush = CreateFrozenBrush(255, 0, 210, 255);
        private static readonly SolidColorBrush NeonBlueBgBrush = CreateFrozenBrush(38, 0, 210, 255);
        private static readonly SolidColorBrush NeonBlueBorderBrush = CreateFrozenBrush(120, 0, 210, 255);

        private static readonly DropShadowEffect NeonYellowGlow = CreateFrozenGlow(Color.FromRgb(255, 230, 0), 8, 0.95);
        private static readonly DropShadowEffect NeonBlueGlow = CreateFrozenGlow(Color.FromRgb(0, 210, 255), 8, 0.95);

        private static DropShadowEffect CreateFrozenGlow(Color color, double blur, double opacity)
        {
            var effect = new DropShadowEffect
            {
                Color = color,
                BlurRadius = blur,
                ShadowDepth = 0,
                Opacity = opacity
            };
            effect.Freeze();
            return effect;
        }

        private static void ApplyAmPmNeonStyle(TextBlock txtBlock, Border border, bool isAm)
        {
            if (isAm)
            {
                txtBlock.Text = "AM";
                txtBlock.Foreground = NeonYellowBrush;
                txtBlock.Effect = NeonYellowGlow;
                border.Background = NeonYellowBgBrush;
                border.BorderBrush = NeonYellowBorderBrush;
            }
            else
            {
                txtBlock.Text = "PM";
                txtBlock.Foreground = NeonBlueBrush;
                txtBlock.Effect = NeonBlueGlow;
                border.Background = NeonBlueBgBrush;
                border.BorderBrush = NeonBlueBorderBrush;
            }
        }

        // Efecto glow congelado reutilizable (sin reasignar shaders unmanaged en cada tecla)
        private static readonly DropShadowEffect SharedCellGlowEffect = new DropShadowEffect
        {
            Color = Color.FromRgb(0, 210, 255),
            BlurRadius = 12,
            ShadowDepth = 0,
            Opacity = 0.85
        };

        // Caché en memoria RAM de logos de canales LRU (capacidad 500) para 0 descargas redundantes y 0 fugas de RAM
        private static readonly Services.Common.LruCache<string, ImageSource?> ImageMemoryCache = new Services.Common.LruCache<string, ImageSource?>(500, StringComparer.OrdinalIgnoreCase);

        // Brushes congelados reutilizables para el visualizador LED a 60 FPS (cero GC allocations por segundo)
        private static readonly SolidColorBrush EqPlayingBrush = new Func<SolidColorBrush>(() => { var b = new SolidColorBrush(Color.FromRgb(255, 42, 109)); b.Freeze(); return b; })();
        private static readonly SolidColorBrush EqPausedBrush = new Func<SolidColorBrush>(() => { var b = new SolidColorBrush(Color.FromRgb(255, 180, 0)); b.Freeze(); return b; })();
        private int _lastReportedLiveSec = -1;

        private readonly EpgManager _epgManager;
        private readonly PlaylistManager _playlistManager;
        private readonly FavoritesManager _favoritesManager;
        private readonly DispatcherTimer _clockTimer;
        private readonly DispatcherTimer _previewDebounceTimer;
        private readonly DispatcherTimer _osdTimer;
        private readonly DispatcherTimer _epgRefreshTimer;

        private List<Channel> _allChannels = new List<Channel>();
        private List<Channel> _filteredChannels = new List<Channel>();
        private string _activeCategory = "ALL";
        private string _searchFilter = "";
        private DispatcherTimer? _epgSearchDebounceTimer;

        // Paginación fluida: 50 canales por vista (renderiza en menos de 5ms a 60 FPS estables)
        private const int PageSize = 50;
        private int _currentPage = 1;
        private int TotalPages => Math.Max(1, (int)Math.Ceiling((double)_filteredChannels.Count / PageSize));
        private List<Channel> _currentPageChannels = new List<Channel>();
        private List<Channel> CurrentPageChannels => _currentPageChannels;

        private void InvalidatePageCache()
        {
            _currentPageChannels = _filteredChannels.Skip((_currentPage - 1) * PageSize).Take(PageSize).ToList();
        }

        private int _focusedChannelIndex = 0;
        private int _focusedProgramIndex = 0;
        private Channel? _tunedChannel = null;
        private DateTime _timelineBaseTime;
        private bool _isGuideOpen = true;

        // Gestión de playlists y Drawer
        private PlaylistInfo? _editingPlaylist = null;
        private bool _isDrawerFavFilter = false;
        private Equalizer? _tvEqualizer;
        private int _tvVolume = 100; // Volumen estándar de PC (0-100%)

        // Módulo de Radio FM y Online
        private readonly RadioService _radioService = new RadioService();
        private readonly RadioPlaylistManager _radioPlaylistManager = new RadioPlaylistManager();
        private AudioVisualizerService? _audioVisualizer;
        private readonly DispatcherTimer _visualizerTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(16) };
        private MediaPlayer? _radioMediaPlayer;
        private Equalizer? _radioEqualizer;
        private Media? _activeRadioMedia;
        private string? _activeRadioStreamUrl = null;
        private readonly DispatcherTimer _radioDebounceTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(160) };
        private RadioStation? _pendingRadioStation = null;
        private CancellationTokenSource? _radioPlaybackCts;
        private readonly SemaphoreSlim _radioPlaybackLock = new SemaphoreSlim(1, 1);
        private List<RadioStation> _allRadioStations = new List<RadioStation>();
        private List<RadioStation> _filteredRadioStations = new List<RadioStation>();
        private RadioStation? _currentRadioStation = null;
        private bool _isRadioModeActive = false;
        private bool _isRadioPlaying = false;
        private int _radioVolume = 100;
        private int _currentEqThemeIndex = 0;
        private readonly System.Windows.Shapes.Rectangle[] _eqBars = new System.Windows.Shapes.Rectangle[88];
        private DateTime? _radioStreamStartTime = null;

        // ====================================================================
        // MÓDULO DE MÚSICA MP3 ESTILO SPOTIFY (BIBLIOTECA LOCAL & REPRODUCTOR)
        // ====================================================================
        private readonly MusicLibraryService _musicLibraryService = new MusicLibraryService();
        private MediaPlayer? _musicMediaPlayer;
        private Equalizer? _musicEqualizer;
        private int _musicVolume = 100;
        private Media? _activeMusicMedia;
        private bool _isMusicModeActive = false;
        private bool _isMusicPlaying = false;
        private bool _isMusicSeeking = false;
        private bool _isMusicShuffle = false;
        private int _musicRepeatMode = 0; // 0 = normal/off, 1 = repeat all, 2 = repeat one
        private MusicTrack? _currentMusicTrack = null;
        private List<MusicTrack> _currentMusicQueue = new List<MusicTrack>();
        private int _currentQueueIndex = -1;
        private readonly Random _musicRnd = new Random();
        // Orden aleatorio de la cola actual: cada canción suena una vez por vuelta y "Anterior" retrocede en ese orden
        private List<int> _shuffleOrder = new List<int>();
        private int _shufflePos = -1;
        private List<MusicTrack>? _shuffleSourceQueue;
        // Errores seguidos al reproducir (archivo dañado o inexistente) para no saltar en bucle infinito
        private int _musicConsecutiveFailures = 0;
        private List<MusicTrack> _allMusicTracks = new List<MusicTrack>();
        private List<MusicAlbum> _allMusicAlbums = new List<MusicAlbum>();
        private readonly ObservableCollection<MusicAlbum> _visibleAlbums = new ObservableCollection<MusicAlbum>();
        private List<MusicAlbum> _currentAlbumSource = new List<MusicAlbum>();
        private int _albumsLoadedCount = 0;
        private List<MusicArtist> _allMusicArtists = new List<MusicArtist>();
        private readonly ObservableCollection<MusicArtist> _visibleArtists = new ObservableCollection<MusicArtist>();
        private List<MusicArtist> _currentArtistSource = new List<MusicArtist>();
        private int _artistsLoadedCount = 0;
        private List<MusicFolder> _allMusicFolders = new List<MusicFolder>();
        private string _activeMusicView = "home";
        private string? _previousMusicView = "home";
        private object? _currentDetailContext = null;
        // Artista desde el que se abrió el álbum actual; null si se abrió desde la biblioteca
        private MusicArtist? _albumParentArtist = null;
        private readonly HashSet<string> _favoriteTrackPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private readonly ObservableCollection<MusicTrack> _favoriteTracksList = new ObservableCollection<MusicTrack>();

        // ====================================================================
        // MÓDULO DE VÍDEOS (ESTILO YOUTUBE - INDEPENDIENTE)
        // ====================================================================
        private readonly VideoLibraryService _videoLibraryService = new VideoLibraryService();
        private MediaPlayer? _videoMediaPlayer;
        private LibVLCSharp.WPF.VideoView? _videoView;
        private Equalizer? _videoEqualizer;
        private Media? _activeVideoMedia;
        private VideoItem? _currentVideo = null;
        private bool _isVideoModeActive = false;
        private bool _isVideoPlaying = false;
        private bool _isVideoSeeking = false;
        private bool _isVideoFullscreen = false;
        private WindowState _prevVideoWindowState = WindowState.Normal;
        private string _activeVideoCategory = "Todos";
        private bool _isVideoFavFilter = false;
        private bool _isVideoHistoryFilter = false;
        private readonly DispatcherTimer _videoControlsHideTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(3) };
        private readonly DispatcherTimer _videoProgressTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) };
        private readonly DispatcherTimer _videoSearchDebounceTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(450) };
        private readonly ObservableCollection<VideoItem> _pagedVideoFeed = new();
        private List<VideoItem> _currentFilteredVideos = new();
        private int _videoSearchQueryId = 0;
        private int _videoVolume = 100;
        private readonly float[] _videoSpeeds = new[] { 0.5f, 0.75f, 1.0f, 1.25f, 1.5f, 2.0f };
        private int _currentVideoSpeedIndex = 2; // 1.0x
        private bool _isVideoAutoplay = true;
        private bool _isVideoCinemaMode = false;
        private bool _videoDurationSaved = false;
        private bool _isVideoScanning = false;
        private string _videoChipsSignature = "";
        private int _currentVideoScaleOption = 0; // 0 = Llenar todo el cuadro (Sin bordes negros), 1 = 16:9, 2 = Original



        // Motor LibVLC unificado (0 congelamientos, 0 crashes Direct3D, 0 HWND destruidos)
        private LibVLC? _libVLC;
        private MediaPlayer? _mediaPlayer;
        private string? _currentStreamUrl;
        private CancellationTokenSource? _playbackCts;
        private readonly SemaphoreSlim _playbackLock = new SemaphoreSlim(1, 1);
        private Media? _activeMedia;

        // Modos de aspecto y formato de pantalla (Auto Llenar, UltraWide 21:9, 16:9, Original)
        public enum VideoScaleMode
        {
            AutoFill,
            UltraWide21x9,
            Wide16x9,
            Original
        }

        private VideoScaleMode _currentScaleMode = VideoScaleMode.AutoFill;

        private void ApplyVideoAspectRatio()
        {
            if (_mediaPlayer == null) return;

            try
            {
                switch (_currentScaleMode)
                {
                    case VideoScaleMode.AutoFill:
                        double w = MainPlayer.ActualWidth;
                        double h = MainPlayer.ActualHeight;
                        if (w > 50 && h > 50)
                        {
                            int iw = (int)Math.Round(w);
                            int ih = (int)Math.Round(h);
                            _mediaPlayer.AspectRatio = $"{iw}:{ih}";
                        }
                        else
                        {
                            _mediaPlayer.AspectRatio = "16:9";
                        }
                        break;

                    case VideoScaleMode.UltraWide21x9:
                        _mediaPlayer.AspectRatio = "21:9";
                        break;

                    case VideoScaleMode.Wide16x9:
                        _mediaPlayer.AspectRatio = "16:9";
                        break;

                    case VideoScaleMode.Original:
                    default:
                        _mediaPlayer.AspectRatio = null;
                        break;
                }
            }
            catch (Exception ex)
            {
                App.LogInfo("ApplyVideoAspectRatio", $"Error: {ex.Message}");
            }

            UpdateScaleModeVisuals();
        }

        private void CycleScaleMode()
        {
            _currentScaleMode = _currentScaleMode switch
            {
                VideoScaleMode.AutoFill => VideoScaleMode.UltraWide21x9,
                VideoScaleMode.UltraWide21x9 => VideoScaleMode.Wide16x9,
                VideoScaleMode.Wide16x9 => VideoScaleMode.Original,
                _ => VideoScaleMode.AutoFill
            };

            ApplyVideoAspectRatio();
        }

        private void UpdateScaleModeVisuals()
        {
            string label = _currentScaleMode switch
            {
                VideoScaleMode.AutoFill => "Auto Llenar",
                VideoScaleMode.UltraWide21x9 => "21:9 UltraWide",
                VideoScaleMode.Wide16x9 => "16:9 Panorámico",
                VideoScaleMode.Original => "Original",
                _ => "Auto Llenar"
            };

            if (TxtScaleModeOsd != null) TxtScaleModeOsd.Text = label;
            if (TxtScaleModePreview != null) TxtScaleModePreview.Text = label;
        }

        // Caché de celdas para la página activa
        private readonly Dictionary<string, Border> _cellMap = new Dictionary<string, Border>();
        private Border? _lastFocusedCell = null;
        private Border? _lastFocusedSideRow = null;

        static MainWindow()
        {
            try
            {
                SharedCellGlowEffect.Freeze();
            }
            catch { }
        }

        private static SolidColorBrush CreateFrozenBrush(byte a, byte r, byte g, byte b)
        {
            var brush = new SolidColorBrush(Color.FromArgb(a, r, g, b));
            brush.Freeze();
            return brush;
        }

        public MainWindow()
        {
            InitializeComponent();
            UpdateVideoCardSize(0);

            _epgManager = new EpgManager();
            _playlistManager = new PlaylistManager();
            _favoritesManager = new FavoritesManager();

            _epgManager.EpgUpdated += OnEpgUpdated;

            _favoritesManager.FavoritesChanged += () =>
            {
                Dispatcher.InvokeAsync(() =>
                {
                    UpdateFavoriteVisuals();
                    if (_activeCategory == "FAV")
                    {
                        // Marcar o quitar un favorito no debe cambiar el canal que se está viendo
                        ApplyCategoryFilterInternal("FAV", tune: false);
                    }
                    if (QuickChannelDrawer.Visibility == Visibility.Visible)
                    {
                        PopulateQuickDrawer();
                    }
                });
            };

            // Reloj en tiempo real (1 tick por segundo)
            _clockTimer = new DispatcherTimer(DispatcherPriority.Background)
            {
                Interval = TimeSpan.FromSeconds(1)
            };
            _clockTimer.Tick += ClockTimer_Tick;

            // Debounce para cambio de preview (evita congelamiento por spam de streams de red)
            _previewDebounceTimer = new DispatcherTimer
            {
                Interval = TimeSpan.FromMilliseconds(350)
            };
            _previewDebounceTimer.Tick += PreviewDebounceTimer_Tick;

            // OSD Timer: auto-oculta el menú OSD en modo TV tras 4 segundos
            _osdTimer = new DispatcherTimer
            {
                Interval = TimeSpan.FromSeconds(4)
            };
            _osdTimer.Tick += (s, e) =>
            {
                OsdBannerBorder.Visibility = Visibility.Collapsed;
                _osdTimer.Stop();
            };

            // Refresco periódico de la guía EPG cada 6 horas
            _epgRefreshTimer = new DispatcherTimer
            {
                Interval = TimeSpan.FromHours(6)
            };
            _epgRefreshTimer.Tick += EpgRefreshTimer_Tick;
            _epgRefreshTimer.Start();
        }

        private async void Window_Loaded(object sender, RoutedEventArgs e)
        {
            try
            {
                // Inicialización del motor VLC con parámetros de latencia baja y hardware decoding
                try
                {
                    _libVLC = new LibVLC(
                        "--no-video-title-show",
                        "--network-caching=1500",
                        "--live-caching=1000",
                        "--avcodec-hw=any",
                        "--no-sub-autodetect-file",
                        "--no-stats",
                        "--audio-replay-gain-mode=none",
                        "--audio-filter=normvol",
                        "--norm-max-level=1.75",
                        "--gain=1.35",
                        "--quiet"
                    );
                }
                catch (Exception exVlc)
                {
                    App.LogCrash("LibVLC_Init_Fallback", exVlc);
                    _libVLC = new LibVLC();
                }

                _mediaPlayer = new MediaPlayer(_libVLC);
                EnsureTvEqualizer();
                _mediaPlayer.Mute = false;
                _mediaPlayer.Volume = Math.Clamp((int)Math.Round(_tvVolume * 1.25), 0, 150);

                _mediaPlayer.Opening += (s, ev) => App.LogInfo("VLC_Opening", "Opening stream...");
                _mediaPlayer.Buffering += (s, ev) => App.LogInfo("VLC_Buffering", $"{ev.Cache}%");
                _mediaPlayer.Playing += (s, ev) =>
                {
                    App.LogInfo("VLC_Playing", $"Playing! HWND={_mediaPlayer.Hwnd}");
                    Dispatcher.InvokeAsync(() =>
                    {
                        ApplyVideoAspectRatio();
                        EnsureTvEqualizer();
                        ReapplyVolumeWhenAudioStarts(_mediaPlayer, () => _tvVolume);
                    });
                };
                _mediaPlayer.EncounteredError += (s, ev) => App.LogInfo("VLC_Error", "EncounteredError");
                _mediaPlayer.Stopped += (s, ev) => App.LogInfo("VLC_Stopped", "Stopped");

                _libVLC.Log += (s, ev) =>
                {
                    if (ev.Level >= LogLevel.Warning)
                    {
                        App.LogInfo("LibVLC", $"[{ev.Level}] {ev.Module}: {ev.Message}");
                    }
                };

                MainPlayer.MediaPlayer = _mediaPlayer;
                MainPlayer.ApplyTemplate();
                ApplyViewMode();
                ApplyVideoAspectRatio();
            }
            catch (Exception ex)
            {
                App.LogCrash("LibVLC_Init", ex);
            }

            ApplyWindows11RoundedCorners();
            StateChanged += MainWindow_StateChanged;

            // Ajustar altura y ancho automáticamente para que NUNCA se corte el reproductor inferior en pantallas de laptops / monitores 720p/768p
            try
            {
                var workArea = SystemParameters.WorkArea;
                if (Height > workArea.Height - 10)
                {
                    Height = Math.Max(MinHeight, workArea.Height - 24);
                    Top = workArea.Top + 10;
                }
                if (Width > workArea.Width - 10)
                {
                    Width = Math.Max(MinWidth, workArea.Width - 24);
                    Left = workArea.Left + 10;
                }
            }
            catch { }

            var now = DateTime.Now;
            var baseHour = new DateTime(now.Year, now.Month, now.Day, now.Hour, 0, 0);
            _timelineBaseTime = baseHour;

            _clockTimer.Start();
            UpdateClock();

            // Cargar canales inmediatamente sin bloquear la UI
            var activePl = _playlistManager.GetActivePlaylist();
            await LoadDataAsync(activePl);

            // Inicializar Módulo de Radio FM y Online
            InitRadioModule();

            // Inicializar Módulo de Música MP3 Estilo Spotify
            InitMusicModule();

            // Pre-calentar catálogo de vídeos en segundo plano para apertura instantánea (0 ms)
            _ = Task.Run(async () =>
            {
                try
                {
                    await _videoLibraryService.LoadLibraryAsync();
                }
                catch { }
            });
        }

        private void MainPlayer_Loaded(object sender, RoutedEventArgs e)
        {
            if (_mediaPlayer != null)
            {
                MainPlayer.MediaPlayer = _mediaPlayer;
                App.LogInfo("MainPlayer_Loaded", $"Attached. Hwnd: {_mediaPlayer.Hwnd}, Size: {MainPlayer.ActualWidth}x{MainPlayer.ActualHeight}");
            }
        }

        // Si se cambia de lista mientras otra carga, solo cuenta la última pedida
        private int _tvLoadId = 0;
        private int _radioLoadId = 0;

        private async Task LoadDataAsync(PlaylistInfo? playlist = null)
        {
            int loadId = ++_tvLoadId;
            try
            {
                var activePl = playlist ?? _playlistManager.GetActivePlaylist();
                string? m3u = activePl?.PathOrUrl;
                string? epg = activePl?.EpgUrl;
                bool useListEpg = activePl?.UseListEpg ?? true;

                // 1. CARGA ULTRARRÁPIDA (<50ms): Analiza los canales y muestra la interfaz de inmediato
                var channels = await _epgManager.LoadChannelsFastAsync(m3u);
                if (loadId != _tvLoadId) return;
                _allChannels = channels;

                // Si la lista contiene "República Dominicana", seleccionarla como categoría inicial por defecto
                var domRepCat = _allChannels.FirstOrDefault(c => c.GroupTitle.Contains("Dominicana", StringComparison.OrdinalIgnoreCase))?.GroupTitle;
                _activeCategory = domRepCat ?? "ALL";

                BuildCategoryFilter();
                ApplyCategoryFilterInternal(_activeCategory);

                // 2. DISPARAR CARGA DE EPG EN SEGUNDO PLANO (sin congelar la ventana ni el reproductor)
                _ = _epgManager.PopulateEpgAsync(_allChannels, epg, useListEpg);
            }
            catch (Exception ex)
            {
                App.LogCrash("LoadDataAsync", ex);
            }
        }

        private void OnEpgUpdated()
        {
            Dispatcher.InvokeAsync(() =>
            {
                try
                {
                    var pageChannels = CurrentPageChannels;
                    // El foco apuntaba a la parrilla anterior (o a ninguna): si ese programa ya terminó, pasa al que está en emisión
                    if (_focusedChannelIndex >= 0 && _focusedChannelIndex < pageChannels.Count)
                    {
                        var programmes = pageChannels[_focusedChannelIndex].Programmes;
                        if (programmes != null && (_focusedProgramIndex < 0 || _focusedProgramIndex >= programmes.Count
                            || programmes[_focusedProgramIndex].StopTime <= DateTime.Now))
                        {
                            _focusedProgramIndex = GetLiveProgramIndex(_focusedChannelIndex);
                        }
                    }
                    RenderGrid();
                    if (_focusedChannelIndex >= 0 && _focusedChannelIndex < pageChannels.Count)
                    {
                        var ch = pageChannels[_focusedChannelIndex];
                        var prog = (ch.Programmes != null && ch.Programmes.Count > _focusedProgramIndex) ? ch.Programmes[_focusedProgramIndex] : ch.GetCurrentProgramme(DateTime.Now);
                        UpdateInfoPanel(ch, prog);
                    }
                }
                catch { }
            }, DispatcherPriority.Background);
        }

        private void EpgRefreshTimer_Tick(object? sender, EventArgs e)
        {
            App.LogInfo("EpgRefreshTimer", "Disparando actualización automática de EPG (ciclo de cada 6 horas)...");
            var activePl = _playlistManager.GetActivePlaylist();
            string? epg = activePl?.EpgUrl;
            bool useListEpg = activePl?.UseListEpg ?? true;
            _ = _epgManager.PopulateEpgAsync(_allChannels, epg, useListEpg);
        }

        protected override void OnSourceInitialized(EventArgs e)
        {
            base.OnSourceInitialized(e);
            ApplyWindows11RoundedCorners();

            try
            {
                var hwnd = new System.Windows.Interop.WindowInteropHelper(this).Handle;
                if (hwnd != IntPtr.Zero)
                {
                    var source = System.Windows.Interop.HwndSource.FromHwnd(hwnd);
                    source?.AddHook(WndProc);
                    source?.AddHook(RemoteAppCommandHook);

                    // Establecer brocha nativa Win32 a #07090E (0x000E0907) para eliminar destellos blancos
                    IntPtr darkBrush = CreateSolidBrush(0x000E0907);
                    if (darkBrush != IntPtr.Zero)
                    {
                        SetClassLongPtr(hwnd, GCLP_HBRBACKGROUND, darkBrush);
                    }
                }
            }
            catch { }
        }

        private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            if (msg == WM_ERASEBKGND)
            {
                handled = true;
                return (IntPtr)1;
            }
            if (msg == WM_GETMINMAXINFO)
            {
                WmGetMinMaxInfo(hwnd, lParam);
                handled = true;
                return IntPtr.Zero;
            }
            return IntPtr.Zero;
        }

        private static void WmGetMinMaxInfo(IntPtr hwnd, IntPtr lParam)
        {
            try
            {
                var mmi = (MINMAXINFO)System.Runtime.InteropServices.Marshal.PtrToStructure(lParam, typeof(MINMAXINFO))!;
                IntPtr monitor = MonitorFromWindow(hwnd, MONITOR_DEFAULTTONEAREST);
                if (monitor != IntPtr.Zero)
                {
                    var mi = new MONITORINFO();
                    if (GetMonitorInfo(monitor, mi))
                    {
                        RECT rcWorkArea = mi.rcWork;
                        RECT rcMonitorArea = mi.rcMonitor;

                        mmi.ptMaxPosition.x = Math.Abs(rcWorkArea.Left - rcMonitorArea.Left);
                        mmi.ptMaxPosition.y = Math.Abs(rcWorkArea.Top - rcMonitorArea.Top);
                        mmi.ptMaxSize.x = Math.Abs(rcWorkArea.Right - rcWorkArea.Left);
                        mmi.ptMaxSize.y = Math.Abs(rcWorkArea.Bottom - rcWorkArea.Top);
                    }
                }
                System.Runtime.InteropServices.Marshal.StructureToPtr(mmi, lParam, true);
            }
            catch { }
        }

        private void ApplyWindows11RoundedCorners()
        {
            try
            {
                var hwnd = new System.Windows.Interop.WindowInteropHelper(this).Handle;
                if (hwnd != IntPtr.Zero)
                {
                    int preference = DWMWCP_ROUND;
                    DwmSetWindowAttribute(hwnd, DWMWA_WINDOW_CORNER_PREFERENCE, ref preference, sizeof(int));
                }
            }
            catch { }
        }

        private void MainWindow_StateChanged(object? sender, EventArgs e)
        {
            if (WindowState == WindowState.Maximized)
            {
                RootWindowBorder.CornerRadius = new CornerRadius(0);
                RootWindowBorder.BorderThickness = new Thickness(0);
                try
                {
                    var hwnd = new System.Windows.Interop.WindowInteropHelper(this).Handle;
                    if (hwnd != IntPtr.Zero)
                    {
                        int preference = DWMWCP_DONOTROUND;
                        DwmSetWindowAttribute(hwnd, DWMWA_WINDOW_CORNER_PREFERENCE, ref preference, sizeof(int));
                    }
                }
                catch { }
            }
            else
            {
                RootWindowBorder.CornerRadius = new CornerRadius(14);
                RootWindowBorder.BorderThickness = new Thickness(1);
                ApplyWindows11RoundedCorners();
            }

        }

        protected override void OnRenderSizeChanged(SizeChangedInfo sizeInfo)
        {
            base.OnRenderSizeChanged(sizeInfo);
        }

        protected override void OnLocationChanged(EventArgs e)
        {
            base.OnLocationChanged(e);
        }

        private void ClockTimer_Tick(object? sender, EventArgs e)
        {
            UpdateClock();
        }

        private void UpdateClock()
        {
            var now = DateTime.Now;
            bool isAm = now.Hour < 12;
            string time12 = now.ToString("hh:mm:ss");

            TxtDigitalClockTime.Text = time12;
            ApplyAmPmNeonStyle(TxtHeaderAmPm, BorderHeaderAmPm, isAm);
            TxtDigitalClockDate.Text = now.ToString("ddd dd MMM", _esCulture).ToUpperInvariant();

            if (_isRadioModeActive)
            {
                TxtRadioDigitalClockTime.Text = time12;
                ApplyAmPmNeonStyle(TxtRadioHeaderAmPm, BorderRadioHeaderAmPm, isAm);
            }
            else if (_isMusicModeActive)
            {
                TxtMusicClockTime.Text = time12;
                TxtMusicHeaderAmPm.Text = isAm ? "AM" : "PM";
            }


            // Mover el indicador vertical rojo AHORA
            var diffMin = (now - _timelineBaseTime).TotalMinutes;
            if (diffMin >= 0)
            {
                var x = diffMin * MinuteWidth;
                Canvas.SetLeft(NowLineIndicator, x);
                NowLineIndicator.Visibility = Visibility.Visible;
            }
            else
            {
                NowLineIndicator.Visibility = Visibility.Collapsed;
            }

            // Si cambió la hora del reloj, actualizar base para que el evento en vivo siga pegado al inicio
            if (now.Hour != _timelineBaseTime.Hour || now.Date != _timelineBaseTime.Date)
            {
                _timelineBaseTime = new DateTime(now.Year, now.Month, now.Day, now.Hour, 0, 0);
                RenderTimelineHeader();
                RenderGrid();
                JumpToNow();
            }

            // Actualizar barra de progreso del programa actual en el panel de info
            var pageChannels = CurrentPageChannels;
            if (_focusedChannelIndex >= 0 && _focusedChannelIndex < pageChannels.Count)
            {
                var channel = pageChannels[_focusedChannelIndex];
                var liveProg = channel.Programmes?.FirstOrDefault(p => p.IsLiveNow(now));
                if (liveProg != null)
                {
                    var pct = liveProg.GetProgressPercentage(now);
                    var rem = liveProg.GetRemainingMinutes(now);
                    PbNowProgress.Value = pct;
                    TxtNowPercent.Text = $"{(int)pct}% transcurrido";
                    TxtNowRemaining.Text = $"Restan {rem} min";
                }
                else
                {
                    PbNowProgress.Value = 0;
                    TxtNowPercent.Text = "";
                    TxtNowRemaining.Text = "";
                }
            }

            // Actualizar reloj y barra de progreso OSD si está visible
            if (OsdBannerBorder.Visibility == Visibility.Visible && _tunedChannel != null)
            {
                TxtOsdClockTime.Text = time12;
                ApplyAmPmNeonStyle(TxtOsdAmPm, BorderOsdAmPm, isAm);
                var live = _tunedChannel.GetCurrentProgramme(now);
                if (live != null)
                {
                    PbOsdProgress.Value = live.GetProgressPercentage(now);
                    TxtOsdRemaining.Text = $"Restan {live.GetRemainingMinutes(now)} min";
                }
            }
        }

        public class CategoryDropdownItem
        {
            public string Key { get; set; } = "";
            public string Label { get; set; } = "";
            public int Count { get; set; }
            public override string ToString() => Label;
        }

        // Las siglas solo cuentan como palabra suelta: "rd" también está en "Cape Verde" y "uk" en "Ukraine"
        private static bool HasWord(string lower, string word) =>
            System.Text.RegularExpressions.Regex.IsMatch(lower, $@"\b{word}\b");

        /// <summary>
        /// Posición de un canal en una lista. El tvg-id y el nombre se repiten entre canales distintos, así que
        /// solo se usan si no aparece ese mismo canal ni su dirección. -1 si no está.
        /// </summary>
        internal static int FindChannelIndex(List<Channel> list, Channel? channel)
        {
            if (channel == null) return -1;
            int index = list.IndexOf(channel);
            if (index < 0) index = list.FindIndex(c => c.StreamUrl == channel.StreamUrl);
            if (index < 0) index = list.FindIndex(c => c.Id == channel.Id || c.Name == channel.Name);
            return index;
        }

        internal static int GetPriorityOrder(string groupName)
        {
            var lower = groupName.ToLowerInvariant();
            if (lower.Contains("dominican") || HasWord(lower, "rd") || lower.Contains("rep. dom") || lower.Contains("rep dom")) return 1;
            if (lower.Contains("colomb")) return 2;
            if (lower.Contains("argentin")) return 3;
            if (lower.Contains("mexic") || lower.Contains("méxic")) return 4;
            if (lower.Contains("españ") || lower.Contains("espan") || lower.Contains("spain")) return 5;
            if (lower.Contains("estados unidos") || HasWord(lower, "usa") || lower.Contains("eeuu") || lower.Contains("united states")) return 6;
            return 100;
        }

        internal static string GetCountryFlag(string name)
        {
            var lower = name.ToLowerInvariant();
            if (lower.Contains("dominican") || HasWord(lower, "rd")) return "🇩🇴";
            if (lower.Contains("colomb")) return "🇨🇴";
            if (lower.Contains("argentin")) return "🇦🇷";
            if (lower.Contains("mexic") || lower.Contains("méxic")) return "🇲🇽";
            if (lower.Contains("españ") || lower.Contains("espan") || lower.Contains("spain")) return "🇪🇸";
            if (lower.Contains("estados unidos") || HasWord(lower, "usa") || lower.Contains("eeuu") || lower.Contains("united states")) return "🇺🇸";
            if (lower.Contains("brasil") || lower.Contains("brazil")) return "🇧🇷";
            if (lower.Contains("chile")) return "🇨🇱";
            if (lower.Contains("peru") || lower.Contains("perú")) return "🇵🇪";
            if (lower.Contains("venezuela")) return "🇻🇪";
            if (lower.Contains("uruguay")) return "🇺🇾";
            if (lower.Contains("paraguay")) return "🇵🇾";
            if (lower.Contains("ecuador")) return "🇪🇨";
            if (lower.Contains("bolivia")) return "🇧🇴";
            if (lower.Contains("puerto rico")) return "🇵🇷";
            if (lower.Contains("cuba")) return "🇨🇺";
            if (lower.Contains("panam")) return "🇵🇦";
            if (lower.Contains("costa rica")) return "🇨🇷";
            if (lower.Contains("guatemala")) return "🇬🇹";
            if (lower.Contains("honduras")) return "🇭🇳";
            if (lower.Contains("salvador")) return "🇸🇻";
            if (lower.Contains("nicaragua")) return "🇳🇮";
            if (lower.Contains("canada") || lower.Contains("canadá")) return "🇨🇦";
            if (lower.Contains("italia") || lower.Contains("italy")) return "🇮🇹";
            if (lower.Contains("francia") || lower.Contains("france")) return "🇫🇷";
            if (lower.Contains("alemania") || lower.Contains("germany")) return "🇩🇪";
            if (lower.Contains("reino unido") || HasWord(lower, "uk") || lower.Contains("united kingdom")) return "🇬🇧";
            if (lower.Contains("portugal")) return "🇵🇹";
            if (lower.Contains("russia") || lower.Contains("rusia")) return "🇷🇺";
            if (lower.Contains("china")) return "🇨🇳";
            if (lower.Contains("japan") || lower.Contains("japón")) return "🇯🇵";
            if (HasWord(lower, "india")) return "🇮🇳";
            return "📺";
        }

        private bool _isUpdatingCategoryCombo = false;

        private void BuildCategoryFilter()
        {
            if (CmbCategories == null) return;

            _isUpdatingCategoryCombo = true;
            try
            {
                var items = new List<CategoryDropdownItem>();

                // Opción para ver todo
                items.Add(new CategoryDropdownItem
                {
                    Key = "ALL",
                    Label = $"🌐 Todos los canales ({_allChannels.Count:N0})",
                    Count = _allChannels.Count
                });

                // Agrupación con orden estricto de países prioritarios y luego el resto
                var grouped = _allChannels
                    .GroupBy(c => c.GroupTitle)
                    .Where(g => !string.IsNullOrWhiteSpace(g.Key))
                    .Select(g => new
                    {
                        Key = g.Key,
                        Count = g.Count(),
                        Order = GetPriorityOrder(g.Key),
                        Flag = GetCountryFlag(g.Key)
                    })
                    .OrderBy(g => g.Order)
                    .ThenBy(g => g.Key)
                    .ToList();

                foreach (var g in grouped)
                {
                    items.Add(new CategoryDropdownItem
                    {
                        Key = g.Key,
                        Label = $"{g.Flag} {g.Key} ({g.Count})",
                        Count = g.Count
                    });
                }

                CmbCategories.ItemsSource = items;
                UpdateCategoryDropdownSelection();
            }
            finally
            {
                _isUpdatingCategoryCombo = false;
            }
        }

        private void UpdateCategoryDropdownSelection()
        {
            if (CmbCategories == null || CmbCategories.ItemsSource == null) return;

            _isUpdatingCategoryCombo = true;
            try
            {
                if (_activeCategory == "FAV")
                {
                    CmbCategories.SelectedIndex = -1;
                }
                else
                {
                    if (CmbCategories.ItemsSource is List<CategoryDropdownItem> items)
                    {
                        var match = items.FirstOrDefault(i => i.Key.Equals(_activeCategory, StringComparison.OrdinalIgnoreCase))
                                    ?? items.FirstOrDefault(i => i.Key == "ALL");
                        CmbCategories.SelectedItem = match;
                    }
                }
            }
            finally
            {
                _isUpdatingCategoryCombo = false;
            }

            UpdateFavoriteVisuals();
        }

        private void BtnHeaderFavorites_Click(object sender, RoutedEventArgs e)
        {
            if (_activeCategory == "FAV")
            {
                if (CmbCategories?.SelectedItem is CategoryDropdownItem item && item.Key != "FAV")
                {
                    ApplyCategoryFilter(item.Key);
                }
                else
                {
                    var defaultItem = CmbCategories?.Items.OfType<CategoryDropdownItem>().FirstOrDefault(i => GetPriorityOrder(i.Key) == 1)
                                      ?? CmbCategories?.Items.OfType<CategoryDropdownItem>().FirstOrDefault();
                    ApplyCategoryFilter(defaultItem?.Key ?? "ALL");
                }
            }
            else
            {
                ApplyCategoryFilter("FAV");
            }
        }

        private void CmbCategories_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_isUpdatingCategoryCombo) return;
            if (CmbCategories.SelectedItem is CategoryDropdownItem item)
            {
                ApplyCategoryFilter(item.Key);
            }
        }

        private void ApplyCategoryFilter(string cat)
        {
            _activeCategory = cat;
            ApplyCategoryFilterInternal(cat);
        }

        private void ApplyCategoryFilterInternal(string cat, bool tune = true)
        {
            _currentPage = 1;
            UpdateCategoryDropdownSelection();

            if (cat == "ALL")
            {
                _filteredChannels = new List<Channel>(_allChannels);
            }
            else if (cat == "FAV")
            {
                _filteredChannels = _allChannels.Where(c => _favoritesManager.IsFavorite(c)).ToList();
            }
            else
            {
                _filteredChannels = _allChannels.Where(c => c.GroupTitle.Equals(cat, StringComparison.OrdinalIgnoreCase) || c.GroupTitle.Contains(cat, StringComparison.OrdinalIgnoreCase)).ToList();
                if (_filteredChannels.Count == 0) _filteredChannels = new List<Channel>(_allChannels);
            }

            // Filtro dinámico en vivo por texto de búsqueda
            if (!string.IsNullOrWhiteSpace(_searchFilter))
            {
                // Se busca en toda la lista, no solo en la categoría activa; en Favoritos, solo entre los favoritos
                var words = PlayerTvPC.Services.Common.TextSearch.Words(_searchFilter);
                _filteredChannels = (cat == "FAV" ? _filteredChannels : _allChannels)
                    .Where(c => PlayerTvPC.Services.Common.TextSearch.Matches(words, c.Name, c.TvgName, c.GroupTitle))
                    .ToList();
            }

            _focusedChannelIndex = 0;
            InvalidatePageCache();
            RenderTimelineHeader();
            RenderGrid();
            UpdatePagingUI();

            var pageChannels = CurrentPageChannels;
            if (pageChannels.Count > 0)
            {
                FocusProgram(0, GetLiveProgramIndex(0), false);
                // Mientras se escribe en el buscador no se cambia de canal con cada letra
                if (tune && string.IsNullOrWhiteSpace(_searchFilter)) TuneChannel(pageChannels[0], false);
            }

            Dispatcher.InvokeAsync(() => JumpToNow(), DispatcherPriority.Loaded);
        }

        private void TxtEpgSearch_TextChanged(object sender, TextChangedEventArgs e)
        {
            _searchFilter = TxtEpgSearch.Text.Trim();
            BtnClearEpgSearch.Visibility = string.IsNullOrEmpty(_searchFilter) ? Visibility.Collapsed : Visibility.Visible;
            _currentPage = 1;

            // Redibujar la guía con cada letra es lo que la vuelve lenta: se espera a una pausa al escribir
            if (_epgSearchDebounceTimer == null)
            {
                _epgSearchDebounceTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(200) };
                _epgSearchDebounceTimer.Tick += (_, _) =>
                {
                    _epgSearchDebounceTimer.Stop();
                    ApplyCategoryFilterInternal(_activeCategory);
                };
            }
            _epgSearchDebounceTimer.Stop();
            _epgSearchDebounceTimer.Start();
        }

        private void BtnClearEpgSearch_Click(object sender, RoutedEventArgs e)
        {
            TxtEpgSearch.Text = string.Empty;
        }

        private void BtnBackToTv_Click(object sender, RoutedEventArgs e)
        {
            CloseEpg();
        }

        private void BtnTuneFullScreen_Click(object sender, RoutedEventArgs e)
        {
            var pageChannels = CurrentPageChannels;
            Channel? ch = (_focusedChannelIndex >= 0 && _focusedChannelIndex < pageChannels.Count)
                ? pageChannels[_focusedChannelIndex]
                : _tunedChannel;

            if (ch != null)
            {
                _tunedChannel = ch;
                TxtStatusChannelName.Text = ch.Name;
            }
            CloseEpg();
        }

        private void UpdatePagingUI()
        {
            int total = _filteredChannels.Count;
            int start = (total == 0) ? 0 : ((_currentPage - 1) * PageSize) + 1;
            int end = Math.Min(total, _currentPage * PageSize);

            TxtPagingInfo.Text = $"{start} - {end} de {total:N0}";
            BtnPrevPage.IsEnabled = (_currentPage > 1);
            BtnNextPage.IsEnabled = (_currentPage < TotalPages);
            PagingPanel.Visibility = (total > PageSize) ? Visibility.Visible : Visibility.Collapsed;
        }

        private void BtnPrevPage_Click(object sender, RoutedEventArgs e)
        {
            if (_currentPage > 1)
            {
                _currentPage--;
                _focusedChannelIndex = 0;
                InvalidatePageCache();
                RenderGrid();
                FocusProgram(0, GetLiveProgramIndex(0), true);
            }
        }

        private void BtnNextPage_Click(object sender, RoutedEventArgs e)
        {
            if (_currentPage < TotalPages)
            {
                _currentPage++;
                _focusedChannelIndex = 0;
                InvalidatePageCache();
                RenderGrid();
                FocusProgram(0, GetLiveProgramIndex(0), true);
            }
        }

        private void RenderTimelineHeader()
        {
            TimelineHeaderCanvas.Children.Clear();
            var totalMinutes = FutureMinutes;
            var totalSlots = totalMinutes / 30;

            for (int i = 0; i < totalSlots; i++)
            {
                var time = _timelineBaseTime.AddMinutes(i * 30);
                var x = i * 30 * MinuteWidth;

                var tb = new TextBlock
                {
                    Text = time.ToString("HH:mm"),
                    Foreground = TextSecondaryStaticBrush,
                    FontWeight = FontWeights.Bold,
                    FontSize = 11,
                    Margin = new Thickness(6, 11, 0, 0)
                };

                var line = new Line
                {
                    X1 = x,
                    Y1 = 0,
                    X2 = x,
                    Y2 = 40,
                    Stroke = CellBorderBrush,
                    StrokeThickness = 1
                };

                Canvas.SetLeft(tb, x);
                TimelineHeaderCanvas.Children.Add(line);
                TimelineHeaderCanvas.Children.Add(tb);
            }

            var totalWidth = totalMinutes * MinuteWidth;
            TimelineHeaderCanvas.Width = totalWidth;
            TimelineContentGrid.Width = totalWidth;
        }

        private void RenderGrid()
        {
            ChannelsStack.Children.Clear();
            ProgramRowsCanvas.Children.Clear();
            _cellMap.Clear();
            _lastFocusedCell = null;
            _lastFocusedSideRow = null;

            UpdatePagingUI();

            // Re-añadir el indicador de AHORA en el Canvas
            ProgramRowsCanvas.Children.Add(NowLineIndicator);

            var now = DateTime.Now;
            var pageChannels = CurrentPageChannels;
            double totalHeight = Math.Max(400, pageChannels.Count * ChannelRowHeight);
            ProgramRowsCanvas.Height = totalHeight;
            NowLineIndicator.Height = totalHeight;

            if (pageChannels.Count == 0)
            {
                var emptySideNotice = new Border
                {
                    Padding = new Thickness(12, 24, 12, 12),
                    Child = new TextBlock
                    {
                        Text = _activeCategory == "FAV" ? "★ No tienes canales favoritos guardados.\nPresiona [F] o haz clic en la estrella para añadir." : "No se encontraron canales.",
                        Foreground = TextMutedStaticBrush,
                        FontSize = 11,
                        TextWrapping = TextWrapping.Wrap,
                        TextAlignment = TextAlignment.Center
                    }
                };
                ChannelsStack.Children.Add(emptySideNotice);
                return;
            }

            for (int chIdx = 0; chIdx < pageChannels.Count; chIdx++)
            {
                var channel = pageChannels[chIdx];
                double y = chIdx * ChannelRowHeight;

                // 1. Fila de Canal en Sidebar
                var sideRow = new Border
                {
                    Height = ChannelRowHeight,
                    Background = Brushes.Transparent,
                    BorderBrush = SideRowBorderBrush,
                    BorderThickness = new Thickness(0, 0, 0, 1),
                    Padding = new Thickness(8, 0, 8, 0),
                    Cursor = Cursors.Hand,
                    Tag = chIdx,
                    Name = $"SideRow_{chIdx}"
                };

                var sideGrid = new Grid();
                sideGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(28) });
                sideGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(84) });
                sideGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                sideGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(26) });

                var txtNum = new TextBlock
                {
                    Text = channel.Number,
                    Foreground = CyanStaticBrush,
                    FontWeight = FontWeights.Bold,
                    FontSize = 11,
                    VerticalAlignment = VerticalAlignment.Center
                };
                Grid.SetColumn(txtNum, 0);

                var imgLogo = new Image
                {
                    Width = 78,
                    Height = 52,
                    Stretch = Stretch.Uniform,
                    VerticalAlignment = VerticalAlignment.Center,
                    HorizontalAlignment = HorizontalAlignment.Left
                };
                RenderOptions.SetBitmapScalingMode(imgLogo, BitmapScalingMode.HighQuality);
                Common.ChannelLogo.Load(imgLogo, channel.LogoUrl);
                Grid.SetColumn(imgLogo, 1);

                var infoStack = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(4, 0, 2, 0) };
                var txtName = new TextBlock
                {
                    Text = channel.Name,
                    Foreground = Brushes.White,
                    FontWeight = FontWeights.Bold,
                    FontSize = 11,
                    TextTrimming = TextTrimming.CharacterEllipsis
                };
                var txtCat = new TextBlock
                {
                    Text = channel.GroupTitle,
                    Foreground = TextMutedStaticBrush,
                    FontSize = 9
                };
                infoStack.Children.Add(txtName);
                infoStack.Children.Add(txtCat);
                Grid.SetColumn(infoStack, 2);

                // Estrella de favorito
                bool isFav = _favoritesManager.IsFavorite(channel);
                var btnFav = new Button
                {
                    Content = isFav ? "★" : "☆",
                    Foreground = isFav ? StarActiveBrush : StarInactiveBrush,
                    Background = Brushes.Transparent,
                    BorderThickness = new Thickness(0),
                    FontSize = 14,
                    Cursor = Cursors.Hand,
                    VerticalAlignment = VerticalAlignment.Center,
                    HorizontalAlignment = HorizontalAlignment.Center
                };
                var capturedChannel = channel;
                btnFav.Click += (s, ev) =>
                {
                    ev.Handled = true;
                    _favoritesManager.ToggleFavorite(capturedChannel);
                };
                Grid.SetColumn(btnFav, 3);

                sideGrid.Children.Add(txtNum);
                sideGrid.Children.Add(imgLogo);
                sideGrid.Children.Add(infoStack);
                sideGrid.Children.Add(btnFav);
                sideRow.Child = sideGrid;

                int capturedChIdx = chIdx;
                sideRow.MouseDown += (s, e) =>
                {
                    if (e.OriginalSource is DependencyObject dep)
                    {
                        var parent = dep;
                        while (parent != null && parent != sideRow)
                        {
                            if (parent is Button) return; // Si se presionó el botón de favoritos, ignorar selección de fila
                            parent = VisualTreeHelper.GetParent(parent);
                        }
                    }
                    FocusProgram(capturedChIdx, GetLiveProgramIndex(capturedChIdx), true);
                    TuneChannel(capturedChannel, true);
                };

                ChannelsStack.Children.Add(sideRow);

                // 2. Fila de Programación en Canvas Timeline
                if (channel.Programmes == null || channel.Programmes.Count == 0)
                {
                    // Si el canal no tiene EPG, mostrar celda limpia pegada a la lista
                    var totalTimelineWidth = FutureMinutes * MinuteWidth;
                    var emptyBorder = new Border
                    {
                        Width = Math.Max(220, totalTimelineWidth - 10),
                        Height = ChannelRowHeight - 10,
                        Background = new SolidColorBrush(Color.FromArgb(10, 255, 255, 255)),
                        BorderBrush = new SolidColorBrush(Color.FromArgb(18, 255, 255, 255)),
                        BorderThickness = new Thickness(1),
                        CornerRadius = new CornerRadius(7),
                        Padding = new Thickness(14, 0, 0, 0),
                        Cursor = Cursors.Hand,
                        Tag = new Tuple<int, int>(chIdx, 0)
                    };

                    var emptyText = new TextBlock
                    {
                        Text = "— Sin información de programación disponible —",
                        Foreground = new SolidColorBrush(Color.FromArgb(80, 255, 255, 255)),
                        FontStyle = FontStyles.Italic,
                        FontSize = 11,
                        VerticalAlignment = VerticalAlignment.Center,
                        HorizontalAlignment = HorizontalAlignment.Left
                    };
                    emptyBorder.Child = emptyText;

                    emptyBorder.MouseDown += (s, e) =>
                    {
                        FocusProgram(capturedChIdx, 0, true);
                        TuneChannel(capturedChannel, true);
                    };

                    Canvas.SetLeft(emptyBorder, 0);
                    Canvas.SetTop(emptyBorder, y + 5);
                    ProgramRowsCanvas.Children.Add(emptyBorder);
                    _cellMap[$"{chIdx}_0"] = emptyBorder;
                }
                else
                {
                    for (int pIdx = 0; pIdx < channel.Programmes.Count; pIdx++)
                    {
                        var prog = channel.Programmes[pIdx];

                        // Omitir programas pasados que ya concluyeron antes de la hora base actual
                        if (prog.StopTime <= _timelineBaseTime)
                        {
                            continue;
                        }

                        double leftX;
                        double widthPx;

                        if (prog.StartTime < _timelineBaseTime)
                        {
                            // El programa inició antes, pero sigue EN VIVO actualmente:
                            // Siempre pegado inmediatamente a la izquierda junto a la lista (leftX = 0)
                            leftX = 0;
                            var visibleMin = (prog.StopTime - _timelineBaseTime).TotalMinutes;
                            widthPx = Math.Max(80, visibleMin * MinuteWidth);
                        }
                        else
                        {
                            // Programa que inicia a partir de la hora base
                            var diffMin = (prog.StartTime - _timelineBaseTime).TotalMinutes;
                            leftX = Math.Max(0, diffMin * MinuteWidth);
                            widthPx = Math.Max(80, prog.DurationMinutes * MinuteWidth);
                        }

                        var isLive = prog.IsLiveNow(now);

                        var cellBorder = new Border
                        {
                            Width = widthPx - 4,
                            Height = ChannelRowHeight - 10,
                            Background = BgCardStaticBrush,
                            BorderBrush = isLive ? CellLiveBorderBrush : CellBorderBrush,
                            BorderThickness = new Thickness(1),
                            CornerRadius = new CornerRadius(7),
                            Padding = new Thickness(8, 5, 8, 5),
                            Cursor = Cursors.Hand,
                            Tag = new Tuple<int, int>(chIdx, pIdx),
                            ClipToBounds = true
                        };

                        var cellGrid = new Grid();

                        if (isLive)
                        {
                            var pct = prog.GetProgressPercentage(now);
                            var liveProgFill = new Border
                            {
                                Background = CellLiveFillBrush,
                                HorizontalAlignment = HorizontalAlignment.Left,
                                Width = (widthPx - 4) * (pct / 100.0)
                            };
                            cellGrid.Children.Add(liveProgFill);
                        }

                        var textStack = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
                        var pTitle = new TextBlock
                        {
                            Text = prog.Title,
                            Foreground = Brushes.White,
                            FontWeight = FontWeights.SemiBold,
                            FontSize = 12,
                            TextTrimming = TextTrimming.CharacterEllipsis
                        };

                        var pTime = new TextBlock
                        {
                            Text = isLive ? $"● EN VIVO • {prog.TimeRangeStr}" : $"{prog.TimeRangeStr} • {prog.Category}",
                            Foreground = isLive ? GreenStaticBrush : TextSecondaryStaticBrush,
                            FontSize = 10,
                            Margin = new Thickness(0, 2, 0, 0)
                        };

                        textStack.Children.Add(pTitle);
                        textStack.Children.Add(pTime);
                        cellGrid.Children.Add(textStack);
                        cellBorder.Child = cellGrid;

                        int capturedPIdx = pIdx;
                        cellBorder.MouseDown += (s, e) =>
                        {
                            FocusProgram(capturedChIdx, capturedPIdx, true);
                            TuneChannel(capturedChannel, true);
                        };

                        Canvas.SetLeft(cellBorder, leftX);
                        Canvas.SetTop(cellBorder, y + 5);
                        ProgramRowsCanvas.Children.Add(cellBorder);

                        _cellMap[$"{chIdx}_{pIdx}"] = cellBorder;
                    }
                }
            }
        }

        private int GetLiveProgramIndex(int chIdx)
        {
            var pageChannels = CurrentPageChannels;
            if (chIdx < 0 || chIdx >= pageChannels.Count) return 0;
            var channel = pageChannels[chIdx];
            if (channel.Programmes == null || channel.Programmes.Count == 0) return 0;
            var now = DateTime.Now;
            var idx = channel.Programmes.FindIndex(p => p.IsLiveNow(now));
            return idx >= 0 ? idx : 0;
        }

        private void FocusProgram(int chIdx, int pIdx, bool scrollIntoView)
        {
            var pageChannels = CurrentPageChannels;
            if (pageChannels.Count == 0) return;

            _focusedChannelIndex = Math.Clamp(chIdx, 0, pageChannels.Count - 1);
            var channel = pageChannels[_focusedChannelIndex];
            Programme? prog = null;

            if (channel.Programmes != null && channel.Programmes.Count > 0)
            {
                _focusedProgramIndex = Math.Clamp(pIdx, 0, channel.Programmes.Count - 1);
                prog = channel.Programmes[_focusedProgramIndex];
            }
            else
            {
                _focusedProgramIndex = 0;
            }

            // 1. Quitar resplandor del elemento previo
            if (_lastFocusedCell != null)
            {
                _lastFocusedCell.BorderThickness = new Thickness(1);
                _lastFocusedCell.BorderBrush = CellBorderBrush;
                _lastFocusedCell.Background = BgCardStaticBrush;
                _lastFocusedCell.Effect = null;
            }

            // Aplicar resplandor al nuevo elemento enfocado
            var key = $"{_focusedChannelIndex}_{_focusedProgramIndex}";
            if (_cellMap.TryGetValue(key, out var newCell))
            {
                newCell.BorderThickness = new Thickness(2);
                newCell.BorderBrush = CellFocusedBorderBrush;
                newCell.Background = CellFocusedBgBrush;
                newCell.Effect = SharedCellGlowEffect;
                _lastFocusedCell = newCell;

                if (scrollIntoView)
                {
                    double targetY = _focusedChannelIndex * ChannelRowHeight;
                    if (targetY < ChannelsScrollViewer.VerticalOffset || targetY > ChannelsScrollViewer.VerticalOffset + ChannelsScrollViewer.ViewportHeight - ChannelRowHeight)
                    {
                        double targetOffset = Math.Max(0, targetY - (ChannelsScrollViewer.ViewportHeight / 2));
                        ChannelsScrollViewer.ScrollToVerticalOffset(targetOffset);
                        TimelineScrollViewer.ScrollToVerticalOffset(targetOffset);
                    }

                    double cellLeft = Canvas.GetLeft(newCell);
                    double cellWidth = newCell.Width;
                    if (cellLeft < TimelineScrollViewer.HorizontalOffset || cellLeft + cellWidth > TimelineScrollViewer.HorizontalOffset + TimelineScrollViewer.ViewportWidth)
                    {
                        TimelineScrollViewer.ScrollToHorizontalOffset(Math.Max(0, cellLeft - (TimelineScrollViewer.ViewportWidth / 2)));
                    }
                }
            }

            // 2. Destacar fila del canal en el sidebar
            if (_lastFocusedSideRow != null)
            {
                _lastFocusedSideRow.Background = Brushes.Transparent;
                _lastFocusedSideRow.BorderBrush = SideRowBorderBrush;
            }

            if (_focusedChannelIndex >= 0 && _focusedChannelIndex < ChannelsStack.Children.Count)
            {
                if (ChannelsStack.Children[_focusedChannelIndex] is Border curSideRow)
                {
                    curSideRow.Background = SideRowFocusedBrush;
                    curSideRow.BorderBrush = CyanStaticBrush;
                    _lastFocusedSideRow = curSideRow;
                }
            }

            // 3. Actualizar información detallada
            UpdateInfoPanel(channel, prog);

            // 4. Actualizar vista previa con debounce
            _previewDebounceTimer.Stop();
            _previewDebounceTimer.Start();
        }

        private void PreviewDebounceTimer_Tick(object? sender, EventArgs e)
        {
            _previewDebounceTimer.Stop();
            if (!_isGuideOpen) return;
            var pageChannels = CurrentPageChannels;
            if (_focusedChannelIndex >= 0 && _focusedChannelIndex < pageChannels.Count)
            {
                UpdatePreview(pageChannels[_focusedChannelIndex]);
            }
        }

        private void UpdatePreview(Channel channel)
        {
            if (!_isGuideOpen || _mediaPlayer == null || _libVLC == null) return;
            PlayStream(channel.StreamUrl, channel.HttpReferrer, channel.HttpUserAgent);
        }

        private bool IsOtherModuleActive => _isRadioModeActive || _isMusicModeActive || _isVideoModeActive;

        /// <summary>
        /// Para la TV sin congelar la ventana al entrar en otro módulo. Espera su turno con PlayStream y no hace nada
        /// si entretanto ya se volvió a la TV (antes podía parar el canal recién sintonizado).
        /// </summary>
        private void StopTvInBackground()
        {
            _previewDebounceTimer.Stop();
            _playbackCts?.Cancel();
            _currentStreamUrl = null;

            _ = Task.Run(async () =>
            {
                await _playbackLock.WaitAsync();
                try
                {
                    if (IsOtherModuleActive) _mediaPlayer?.Stop();
                }
                catch (Exception ex)
                {
                    App.LogCrash("StopTvInBackground", ex);
                }
                finally
                {
                    _playbackLock.Release();
                }
            });
        }

        private void PlayStream(string? streamUrl, string? referrer = null, string? userAgent = null)
        {
            if (string.IsNullOrWhiteSpace(streamUrl)) return;
            // Con Radio, Música o Vídeo abiertos la TV no suena; al volver se sintoniza el canal elegido
            if (IsOtherModuleActive) return;
            if (_currentStreamUrl == streamUrl && 
                (_mediaPlayer?.IsPlaying == true || 
                 _mediaPlayer?.State == VLCState.Opening || 
                 _mediaPlayer?.State == VLCState.Buffering))
            {
                return;
            }
            _currentStreamUrl = streamUrl;

            _playbackCts?.Cancel();
            _playbackCts?.Dispose();
            _playbackCts = new CancellationTokenSource();
            var token = _playbackCts.Token;

            App.LogInfo("PlayStream", $"Queued stream: {streamUrl} (Referrer: {referrer})");

            Task.Run(async () =>
            {
                try
                {
                    await _playbackLock.WaitAsync(token);
                    try
                    {
                        if (token.IsCancellationRequested || _libVLC == null || _mediaPlayer == null) return;

                        // Detener la reproducción anterior de inmediato para liberar decodificador nativo y socket
                        try { _mediaPlayer.Stop(); } catch { }

                        App.LogInfo("PlayStream", $"Starting playback. Hwnd: {_mediaPlayer.Hwnd}");

                        var newMedia = new Media(_libVLC, streamUrl, FromType.FromLocation);
                        // Caching optimizado para TV en vivo rápida: reduce la latencia de sintonización de 2.5s a < 0.6s
                        newMedia.AddOption(":network-caching=500");
                        newMedia.AddOption(":live-caching=500");
                        newMedia.AddOption(":clock-jitter=0");
                        newMedia.AddOption(":clock-synchro=0");
                        newMedia.AddOption(":no-sub-autodetect-file");
                        newMedia.AddOption(":audio-filter=normvol");
                        newMedia.AddOption(":norm-max-level=2.5");
                        newMedia.AddOption(":gain=2.0");

                        // WIND TVO (Color Visión Ch 9, Antena 21 Ch 21, CDN 37) bloquea con mensaje "Región no compatible"
                        // si detecta User-Agent de navegador web. Usar cliente nativo de VLC sin cabeceras web artificiales.
                        if (streamUrl.Contains("wind.do", StringComparison.OrdinalIgnoreCase))
                        {
                            referrer = null;
                            userAgent = null;
                        }

                        // Headers HTTP esenciales para canales protegidos (Telemicro Ch 5, Digital 15 Ch 15, Telecentro Ch 13, etc.)
                        if (!string.IsNullOrWhiteSpace(referrer))
                        {
                            var refVal = referrer.Trim();
                            newMedia.AddOption($":http-referrer={refVal}");
                            newMedia.AddOption($":http-referer={refVal}");
                            try
                            {
                                var refUri = new Uri(refVal);
                                var origin = $"{refUri.Scheme}://{refUri.Authority}";
                                newMedia.AddOption($":http-origin={origin}");
                            }
                            catch { }
                        }
                        if (!string.IsNullOrWhiteSpace(userAgent))
                        {
                            var uaVal = userAgent.Trim();
                            newMedia.AddOption($":http-user-agent={uaVal}");
                        }

                        var oldMedia = _activeMedia;
                        _activeMedia = newMedia;

                        EnsureTvEqualizer();
                        _mediaPlayer.Mute = false;
                        _mediaPlayer.Volume = Math.Clamp((int)Math.Round(_tvVolume * 1.25), 0, 150);
                        _mediaPlayer.Play(newMedia);

                        if (oldMedia != null)
                        {
                            _ = Task.Run(async () => { await Task.Delay(1000); try { oldMedia.Dispose(); } catch { } });
                        }
                    }
                    finally
                    {
                        _playbackLock.Release();
                    }
                }
                catch (OperationCanceledException)
                {
                    App.LogInfo("PlayStream", "Playback cancelled by newer request.");
                }
                catch (Exception ex)
                {
                    App.LogCrash("PlayStream", ex);
                }
            }, token);
        }

        private void UpdateInfoPanel(Channel channel, Programme? selectedProg)
        {
            TxtChannelNumber.Text = $"CH {channel.Number}";
            TxtChannelName.Text = channel.Name;
            TxtChannelCountry.Text = channel.Country;
            TxtChannelCountrySeparator.Visibility = string.IsNullOrEmpty(channel.Country) ? Visibility.Collapsed : Visibility.Visible;
            TxtChannelCategory.Text = channel.GroupTitle;
            Common.ChannelLogo.Load(ImgChannelLogo, channel.LogoUrl);

            // Actualizar estrella de favorito en panel superior
            bool isFav = _favoritesManager.IsFavorite(channel);
            BtnFavoriteChannel.Content = isFav ? "★" : "☆";
            BtnFavoriteChannel.Foreground = isFav ? StarActiveBrush : StarInactiveBrush;

            var now = DateTime.Now;
            var liveProg = channel.GetCurrentProgramme(now);
            var nextProg = channel.GetNextProgramme(now);

            // Bloque AHORA
            if (liveProg != null)
            {
                TxtNowTime.Text = liveProg.TimeRangeStr;
                TxtNowTitle.Text = liveProg.Title;

                var pct = liveProg.GetProgressPercentage(now);
                var rem = liveProg.GetRemainingMinutes(now);
                PbNowProgress.Value = pct;
                TxtNowPercent.Text = $"{(int)pct}% transcurrido";
                TxtNowRemaining.Text = $"Restan {rem} min";
            }
            else
            {
                TxtNowTime.Text = "--:-- — --:--";
                TxtNowTitle.Text = channel.Name;
                PbNowProgress.Value = 0;
                TxtNowPercent.Text = "";
                TxtNowRemaining.Text = "Sin EPG";
            }

            // Sinopsis del programa enfocado
            if (selectedProg != null)
            {
                TxtSynopsis.Text = !string.IsNullOrEmpty(selectedProg.Description)
                    ? selectedProg.Description
                    : (liveProg?.Description ?? "Emisión en directo por streaming.");

                TxtRating.Text = string.IsNullOrEmpty(selectedProg.Rating) ? "TV" : selectedProg.Rating;
                TxtSelectedCategory.Text = string.IsNullOrEmpty(selectedProg.Category) ? channel.GroupTitle : selectedProg.Category;
                TxtSelectedDuration.Text = selectedProg.DurationMinutes > 0 ? $"{(int)selectedProg.DurationMinutes} min" : "--";
            }
            else
            {
                TxtSynopsis.Text = "Este canal no cuenta con información de guía de programación (EPG).";
                TxtRating.Text = "--";
                TxtSelectedCategory.Text = !string.IsNullOrEmpty(channel.GroupTitle) ? channel.GroupTitle : "En Vivo";
                TxtSelectedDuration.Text = "--";
            }

            // Bloque SIGUIENTE
            if (nextProg != null)
            {
                TxtNextTime.Text = nextProg.TimeRangeStr;
                TxtNextTitle.Text = nextProg.Title;
                TxtNextSynopsis.Text = !string.IsNullOrEmpty(nextProg.Description) ? nextProg.Description : "Programación habitual de la emisora.";
            }
            else
            {
                TxtNextTime.Text = "--:-- — --:--";
                TxtNextTitle.Text = "Sin programación registrada";
                TxtNextSynopsis.Text = "No hay datos de programación futura para este canal.";
            }
        }

        private void TuneChannel(Channel channel, bool fromUserAction)
        {
            if (channel == null) return;
            _tunedChannel = channel;
            TxtStatusChannelName.Text = channel.Name;

            _previewDebounceTimer.Stop();
            PlayStream(channel.StreamUrl, channel.HttpReferrer, channel.HttpUserAgent);

            if (!_isGuideOpen)
            {
                ShowOsd();
            }
            else
            {
                var liveProg = channel.GetCurrentProgramme(DateTime.Now);
                UpdateInfoPanel(channel, liveProg);
            }
        }

        private void ApplyViewMode()
        {
            if (_isGuideOpen)
            {
                // === MODO GUÍA EPG ===
                RowHeader.Height = GridLength.Auto;
                RowUpper.Height = new GridLength(290);
                ColPreview.Width = new GridLength(400);
                ColSplitter.Width = new GridLength(12);
                ColHeroInfo.Width = new GridLength(1, GridUnitType.Star);
                HeroInfoBorder.Visibility = Visibility.Visible;
                RowTimeline.Height = new GridLength(1, GridUnitType.Star);
                RowFooter.Height = GridLength.Auto;

                EpgMasterLayer.Margin = new Thickness(16, 12, 16, 12);
                UpperSectionGrid.Margin = new Thickness(0, 0, 0, 10);
                PreviewContainerBorder.Padding = new Thickness(10);
                PreviewContainerBorder.BorderThickness = new Thickness(1);
                PreviewContainerBorder.CornerRadius = new CornerRadius(14);
                PlayerBorder.CornerRadius = new CornerRadius(10);
                PlayerBorder.BorderThickness = new Thickness(1);

                PanelPreviewControls.Visibility = Visibility.Visible;
                OsdBannerBorder.Visibility = Visibility.Collapsed;
                QuickChannelDrawer.Visibility = Visibility.Collapsed;
            }
            else
            {
                // === MODO TV PANTALLA COMPLETA ===
                RowHeader.Height = new GridLength(0);
                RowUpper.Height = new GridLength(1, GridUnitType.Star);
                ColPreview.Width = new GridLength(1, GridUnitType.Star);
                ColSplitter.Width = new GridLength(0);
                ColHeroInfo.Width = new GridLength(0);
                HeroInfoBorder.Visibility = Visibility.Collapsed;
                RowTimeline.Height = new GridLength(0);
                RowFooter.Height = new GridLength(0);

                EpgMasterLayer.Margin = new Thickness(0);
                // Sin este margen inferior el vídeo llega hasta el borde de la ventana
                UpperSectionGrid.Margin = new Thickness(0);
                PreviewContainerBorder.Padding = new Thickness(0);
                PreviewContainerBorder.BorderThickness = new Thickness(0);
                PreviewContainerBorder.CornerRadius = new CornerRadius(0);
                PlayerBorder.CornerRadius = new CornerRadius(0);
                PlayerBorder.BorderThickness = new Thickness(0);

                PanelPreviewControls.Visibility = Visibility.Collapsed;
            }

            Dispatcher.InvokeAsync(ApplyVideoAspectRatio, DispatcherPriority.Loaded);
        }

        private void JumpToNow()
        {
            TimelineScrollViewer.ScrollToHorizontalOffset(0);
        }

        private void RestoreKeyboardFocus()
        {
            Dispatcher.InvokeAsync(() =>
            {
                try
                {
                    Mouse.Capture(null);
                    this.Activate();
                    this.Focus();
                    System.Windows.Input.Keyboard.Focus(this);
                }
                catch { }
            });
        }

        private void CloseEpg()
        {
            if (!_isGuideOpen) return;
            _isGuideOpen = false;

            _previewDebounceTimer.Stop();

            QuickChannelDrawer.Visibility = Visibility.Collapsed;
            PlaylistModalGrid.Visibility = Visibility.Collapsed;

            ApplyViewMode();
            ShowOsd();
            RestoreKeyboardFocus();

            var streamUrl = _tunedChannel?.StreamUrl;
            if (!string.IsNullOrEmpty(streamUrl) && _currentStreamUrl != streamUrl)
            {
                PlayStream(streamUrl, _tunedChannel?.HttpReferrer, _tunedChannel?.HttpUserAgent);
            }
        }

        private void OpenEpg()
        {
            if (_isGuideOpen) return;
            _isGuideOpen = true;

            _osdTimer.Stop();
            OsdBannerBorder.Visibility = Visibility.Collapsed;
            QuickChannelDrawer.Visibility = Visibility.Collapsed;
            PlaylistModalGrid.Visibility = Visibility.Collapsed;

            ApplyViewMode();

            RenderGrid();
            JumpToNow();
            RestoreKeyboardFocus();

            var pageChannels = CurrentPageChannels;
            Channel? chToPreview = (_focusedChannelIndex >= 0 && _focusedChannelIndex < pageChannels.Count)
                ? pageChannels[_focusedChannelIndex]
                : _tunedChannel ?? pageChannels.FirstOrDefault();

            if (chToPreview != null)
            {
                UpdateInfoPanel(chToPreview, chToPreview.GetCurrentProgramme(DateTime.Now));
                if (_currentStreamUrl != chToPreview.StreamUrl)
                {
                    PlayStream(chToPreview.StreamUrl, chToPreview.HttpReferrer, chToPreview.HttpUserAgent);
                }
            }
        }

        private void ToggleEpg()
        {
            if (_isGuideOpen) CloseEpg();
            else OpenEpg();
        }

        private void ToggleFullScreen()
        {
            WindowState = (WindowState == WindowState.Maximized) ? WindowState.Normal : WindowState.Maximized;
        }

        // --- Menú OSD Smart TV (Pantalla Completa) ---
        private void ShowOsd()
        {
            if (_isRadioModeActive || _isMusicModeActive || _isVideoModeActive || _tunedChannel == null) return;

            var now = DateTime.Now;
            var liveProg = _tunedChannel.GetCurrentProgramme(now);
            var nextProg = _tunedChannel.GetNextProgramme(now);

            TxtOsdChannelNumber.Text = _tunedChannel.Number;
            TxtOsdChannelName.Text = _tunedChannel.Name;
            TxtOsdCategory.Text = _tunedChannel.GroupTitle;
            TxtOsdClockTime.Text = now.ToString("hh:mm:ss");
            ApplyAmPmNeonStyle(TxtOsdAmPm, BorderOsdAmPm, now.Hour < 12);
            Common.ChannelLogo.Load(ImgOsdChannelLogo, _tunedChannel.LogoUrl);

            // Badges técnicos dinámicos
            if (!string.IsNullOrWhiteSpace(_tunedChannel.TechBadge))
            {
                TxtOsdTechBadge.Text = _tunedChannel.TechBadge;
                BorderOsdTech.Visibility = Visibility.Visible;
            }
            else
            {
                BorderOsdTech.Visibility = Visibility.Collapsed;
            }

            if (!string.IsNullOrWhiteSpace(_tunedChannel.AudioBadge))
            {
                TxtOsdAudioBadge.Text = _tunedChannel.AudioBadge;
                BorderOsdAudio.Visibility = Visibility.Visible;
            }
            else
            {
                BorderOsdAudio.Visibility = Visibility.Collapsed;
            }

            if (liveProg != null)
            {
                TxtOsdNowTime.Text = liveProg.TimeRangeStr;
                TxtOsdNowTitle.Text = liveProg.Title;
                var rem = liveProg.GetRemainingMinutes(now);
                TxtOsdRemaining.Text = $"Restan {rem} min";
                PbOsdProgress.Value = liveProg.GetProgressPercentage(now);
            }
            else
            {
                TxtOsdNowTime.Text = "--:-- — --:--";
                TxtOsdNowTitle.Text = _tunedChannel.Name;
                TxtOsdRemaining.Text = "Sin EPG";
                PbOsdProgress.Value = 0;
            }

            if (nextProg != null)
            {
                TxtOsdNextTitle.Text = $"{nextProg.Title} ({nextProg.StartTime:HH:mm})";
            }
            else
            {
                TxtOsdNextTitle.Text = "Sin programación registrada";
            }

            OsdBannerBorder.Visibility = Visibility.Visible;
            _osdTimer.Stop();
            _osdTimer.Start();
        }

        private void Window_MouseMove(object sender, MouseEventArgs e)
        {
            if (_isRadioModeActive || _isMusicModeActive || _isVideoModeActive) return;
            if (!_isGuideOpen)
            {
                var pos = e.GetPosition(this);
                // Si el cursor se acerca al borde izquierdo (<= 40px) y el drawer está cerrado, abrirlo suavemente
                if (pos.X <= 40 && QuickChannelDrawer.Visibility != Visibility.Visible)
                {
                    PopulateQuickDrawer();
                    QuickChannelDrawer.Visibility = Visibility.Visible;
                }

                if (OsdBannerBorder.Visibility != Visibility.Visible)
                {
                    ShowOsd();
                }
                else
                {
                    // Si ya está visible, solo refrescar el timer de auto-ocultado para no recrear controles
                    _osdTimer.Stop();
                    _osdTimer.Start();
                }
            }
        }

        // --- Drawer Lateral Translúcido de Canales ---
        private void ToggleQuickDrawer()
        {
            if (QuickChannelDrawer.Visibility == Visibility.Visible)
            {
                QuickChannelDrawer.Visibility = Visibility.Collapsed;
                RestoreKeyboardFocus();
            }
            else
            {
                PopulateQuickDrawer();
                QuickChannelDrawer.Visibility = Visibility.Visible;
                RestoreKeyboardFocus();
            }
        }

        private void BtnCloseDrawer_Click(object sender, RoutedEventArgs e)
        {
            QuickChannelDrawer.Visibility = Visibility.Collapsed;
            RestoreKeyboardFocus();
        }

        private void BtnOpenDrawerOsd_MouseDown(object sender, MouseButtonEventArgs e)
        {
            e.Handled = true;
            Mouse.Capture(null);
            ToggleQuickDrawer();
        }

        private void BtnDrawerTabAll_Click(object sender, RoutedEventArgs e)
        {
            _isDrawerFavFilter = false;
            BtnDrawerTabAll.Background = DrawerRowTunedBrush;
            BtnDrawerTabAll.BorderBrush = CyanStaticBrush;
            BtnDrawerTabFav.Background = DrawerRowBrush;
            BtnDrawerTabFav.BorderBrush = DrawerRowBorderBrush;
            PopulateQuickDrawer();
        }

        private void BtnDrawerTabFav_Click(object sender, RoutedEventArgs e)
        {
            _isDrawerFavFilter = true;
            BtnDrawerTabFav.Background = DrawerRowTunedBrush;
            BtnDrawerTabFav.BorderBrush = StarActiveBrush;
            BtnDrawerTabAll.Background = DrawerRowBrush;
            BtnDrawerTabAll.BorderBrush = DrawerRowBorderBrush;
            PopulateQuickDrawer();
        }

        public class DrawerChannelItem
        {
            public Channel Channel { get; set; } = null!;
            public string Number => Channel?.Number ?? "";
            public string Name => Channel?.Name ?? "";
            public string? LogoUrl => Channel?.LogoUrl;
            public string ProgramTitle { get; set; } = "";
            public bool IsTuned { get; set; }
            public bool IsFavorite { get; set; }

            public Brush BackgroundBrush => IsTuned ? DrawerRowTunedBrush : DrawerRowBrush;
            public Brush BorderBrush => IsTuned ? CyanStaticBrush : DrawerRowBorderBrush;

            public string StarIcon => IsFavorite ? "★" : "☆";
            public Brush StarBrush => IsFavorite ? StarActiveBrush : StarInactiveBrush;
        }

        private void PopulateQuickDrawer()
        {
            var list = _isDrawerFavFilter
                ? _allChannels.Where(c => _favoritesManager.IsFavorite(c)).ToList()
                : _filteredChannels.ToList();

            if (list.Count == 0)
            {
                TxtDrawerEmptyNotice.Text = _isDrawerFavFilter ? "No hay canales en Favoritos.\nPresiona [F] para agregar." : "No hay canales disponibles.";
                TxtDrawerEmptyNotice.Visibility = Visibility.Visible;
                LstDrawerChannels.ItemsSource = null;
                return;
            }

            TxtDrawerEmptyNotice.Visibility = Visibility.Collapsed;
            var now = DateTime.Now;
            int tunedIndex = FindChannelIndex(list, _tunedChannel);

            var items = new List<DrawerChannelItem>(list.Count);
            for (int i = 0; i < list.Count; i++)
            {
                var ch = list[i];

                var liveProg = ch.GetCurrentProgramme(now);
                items.Add(new DrawerChannelItem
                {
                    Channel = ch,
                    ProgramTitle = liveProg?.Title ?? ch.GroupTitle,
                    IsTuned = i == tunedIndex,
                    IsFavorite = _favoritesManager.IsFavorite(ch)
                });
            }

            LstDrawerChannels.ItemsSource = items;

            // Mantener el canal sintonizado a la vista
            if (_tunedChannel != null)
            {
                var activeItem = items.FirstOrDefault(x => x.IsTuned);
                if (activeItem != null)
                {
                    LstDrawerChannels.ScrollIntoView(activeItem);
                }
            }
        }

        // Recorre los canales que muestra el drawer (respeta la pestaña Todos/Favoritos)
        private void MoveDrawerChannel(int delta)
        {
            if (LstDrawerChannels.ItemsSource is not List<DrawerChannelItem> items || items.Count == 0) return;

            int curIdx = items.FindIndex(x => x.IsTuned);
            int nextIdx = curIdx < 0
                ? (delta > 0 ? 0 : items.Count - 1)
                : (curIdx + delta + items.Count) % items.Count;

            TuneChannel(items[nextIdx].Channel, false);
            ShowOsd();
            PopulateQuickDrawer();
        }

        private void DrawerChannelRow_MouseDown(object sender, MouseButtonEventArgs e)
        {
            if (sender is FrameworkElement fe && fe.DataContext is DrawerChannelItem item)
            {
                e.Handled = true;
                TuneChannel(item.Channel, true);
                if (!_isGuideOpen)
                {
                    ShowOsd();
                }
                PopulateQuickDrawer();
                // Seguir navegando con las flechas después de elegir con el ratón
                RestoreKeyboardFocus();
            }
        }

        private void BtnDrawerStar_Click(object sender, RoutedEventArgs e)
        {
            if (sender is FrameworkElement fe && fe.DataContext is DrawerChannelItem item)
            {
                e.Handled = true;
                _favoritesManager.ToggleFavorite(item.Channel);
                PopulateQuickDrawer();
            }
        }

        // --- Módulo Emergente de Configuración de Listas ---
        private void BtnOpenPlaylistsModal_Click(object sender, RoutedEventArgs e)
        {
            _editingPlaylist = null;
            TxtModalListName.Text = "";
            TxtModalListPath.Text = "";
            TxtModalEpgUrl.Text = "";
            ChkModalUseListEpg.IsChecked = true;
            RbSourceLocal.IsChecked = true;
            BtnBrowseLocalFile.IsEnabled = true;

            PopulateSavedPlaylists();
            PlaylistModalGrid.Visibility = Visibility.Visible;
        }

        private void BtnClosePlaylistModal_Click(object sender, RoutedEventArgs e)
        {
            PlaylistModalGrid.Visibility = Visibility.Collapsed;
            RestoreKeyboardFocus();
        }

        private void RbSource_Changed(object sender, RoutedEventArgs e)
        {
            if (BtnBrowseLocalFile != null)
            {
                BtnBrowseLocalFile.IsEnabled = (RbSourceLocal.IsChecked == true);
            }
        }

        private void BtnBrowseLocalFile_Click(object sender, RoutedEventArgs e)
        {
            var dlg = new Microsoft.Win32.OpenFileDialog
            {
                Filter = "Listas IPTV M3U (*.m3u;*.m3u8)|*.m3u;*.m3u8|Todos los archivos (*.*)|*.*",
                Title = "Seleccionar lista IPTV local"
            };

            if (dlg.ShowDialog() == true)
            {
                TxtModalListPath.Text = dlg.FileName;
                if (string.IsNullOrWhiteSpace(TxtModalListName.Text))
                {
                    TxtModalListName.Text = System.IO.Path.GetFileNameWithoutExtension(dlg.FileName);
                }
            }
        }

        private void PopulateSavedPlaylists()
        {
            SavedPlaylistsStack.Children.Clear();

            foreach (var pl in _playlistManager.Playlists)
            {
                var border = new Border
                {
                    Background = pl.IsActive ? SideRowFocusedBrush : CellBorderBrush,
                    BorderBrush = pl.IsActive ? CyanStaticBrush : CellBorderBrush,
                    BorderThickness = new Thickness(1),
                    CornerRadius = new CornerRadius(8),
                    Padding = new Thickness(12, 8, 12, 8),
                    Margin = new Thickness(0, 0, 0, 8)
                };

                var grid = new Grid();
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(140) });

                var infoStack = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
                var headerStack = new StackPanel { Orientation = Orientation.Horizontal };
                var txtName = new TextBlock
                {
                    Text = pl.Name,
                    Foreground = Brushes.White,
                    FontWeight = FontWeights.Bold,
                    FontSize = 13,
                    Margin = new Thickness(0, 0, 8, 0)
                };
                headerStack.Children.Add(txtName);

                if (pl.IsActive)
                {
                    var badgeActive = new Border
                    {
                        Background = CellLiveFillBrush,
                        CornerRadius = new CornerRadius(4),
                        Padding = new Thickness(6, 2, 6, 2),
                        Margin = new Thickness(0, 0, 6, 0)
                    };
                    badgeActive.Child = new TextBlock
                    {
                        Text = "ACTIVA",
                        Foreground = GreenStaticBrush,
                        FontWeight = FontWeights.Bold,
                        FontSize = 10
                    };
                    headerStack.Children.Add(badgeActive);
                }

                var badgeType = new Border
                {
                    Background = CellBorderBrush,
                    CornerRadius = new CornerRadius(4),
                    Padding = new Thickness(6, 2, 6, 2)
                };
                badgeType.Child = new TextBlock
                {
                    Text = pl.IsLocal ? "LOCAL" : "URL",
                    Foreground = TextSecondaryStaticBrush,
                    FontWeight = FontWeights.SemiBold,
                    FontSize = 10
                };
                headerStack.Children.Add(badgeType);

                var txtPath = new TextBlock
                {
                    Text = pl.PathOrUrl,
                    Foreground = TextMutedStaticBrush,
                    FontSize = 11,
                    TextTrimming = TextTrimming.CharacterEllipsis,
                    Margin = new Thickness(0, 3, 0, 0)
                };

                infoStack.Children.Add(headerStack);
                infoStack.Children.Add(txtPath);
                Grid.SetColumn(infoStack, 0);

                var btnStack = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Right };

                var capturedPl = pl;
                if (!pl.IsActive)
                {
                    var btnActivate = new Button
                    {
                        Content = "▶ Activar",
                        Padding = new Thickness(8, 3, 8, 3),
                        Margin = new Thickness(0, 0, 4, 0),
                        Background = SideRowFocusedBrush,
                        BorderBrush = CyanStaticBrush,
                        Foreground = Brushes.White,
                        FontWeight = FontWeights.SemiBold,
                        FontSize = 11,
                        Cursor = Cursors.Hand
                    };
                    btnActivate.Click += async (s, e) =>
                    {
                        _playlistManager.SetActive(capturedPl.Id);
                        PlaylistModalGrid.Visibility = Visibility.Collapsed;
                        await LoadDataAsync(capturedPl);
                    };
                    btnStack.Children.Add(btnActivate);
                }

                var btnEdit = new Button
                {
                    Content = "✏",
                    Padding = new Thickness(6, 3, 6, 3),
                    Margin = new Thickness(0, 0, 4, 0),
                    Background = CellBorderBrush,
                    BorderBrush = CellBorderBrush,
                    Foreground = Brushes.White,
                    FontSize = 11,
                    Cursor = Cursors.Hand,
                    ToolTip = "Editar lista"
                };
                btnEdit.Click += (s, e) =>
                {
                    _editingPlaylist = capturedPl;
                    TxtModalListName.Text = capturedPl.Name;
                    TxtModalListPath.Text = capturedPl.PathOrUrl;
                    TxtModalEpgUrl.Text = capturedPl.EpgUrl ?? "";
                    ChkModalUseListEpg.IsChecked = capturedPl.UseListEpg;
                    if (capturedPl.IsLocal) RbSourceLocal.IsChecked = true;
                    else RbSourceUrl.IsChecked = true;
                };
                btnStack.Children.Add(btnEdit);

                if (_playlistManager.Playlists.Count > 1)
                {
                    var btnDelete = new Button
                    {
                        Content = "🗑",
                        Padding = new Thickness(6, 3, 6, 3),
                        Background = new SolidColorBrush(Color.FromArgb(40, 255, 51, 75)),
                        BorderBrush = (Brush)FindResource("AccentRedLiveBrush"),
                        Foreground = Brushes.White,
                        FontSize = 11,
                        Cursor = Cursors.Hand,
                        ToolTip = "Eliminar lista"
                    };
                    btnDelete.Click += async (s, e) =>
                    {
                        var res = MessageBox.Show($"¿Eliminar la lista '{capturedPl.Name}'?", "Confirmar eliminación", MessageBoxButton.YesNo, MessageBoxImage.Question);
                        if (res == MessageBoxResult.Yes)
                        {
                            bool wasActive = capturedPl.IsActive;
                            _playlistManager.Delete(capturedPl.Id);
                            PopulateSavedPlaylists();
                            if (wasActive)
                            {
                                var newActive = _playlistManager.GetActivePlaylist();
                                await LoadDataAsync(newActive);
                            }
                        }
                    };
                    btnStack.Children.Add(btnDelete);
                }

                Grid.SetColumn(btnStack, 1);
                grid.Children.Add(infoStack);
                grid.Children.Add(btnStack);

                border.Child = grid;
                SavedPlaylistsStack.Children.Add(border);
            }
        }

        private async void BtnSaveAndLoadPlaylist_Click(object sender, RoutedEventArgs e)
        {
            var name = TxtModalListName.Text?.Trim();
            var path = TxtModalListPath.Text?.Trim();
            var epg = TxtModalEpgUrl.Text?.Trim();
            bool isLocal = (RbSourceLocal.IsChecked == true);
            bool useListEpg = (ChkModalUseListEpg.IsChecked == true);

            if (string.IsNullOrWhiteSpace(name))
            {
                MessageBox.Show("Por favor ingresa un nombre para la lista.", "Dato requerido", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            if (string.IsNullOrWhiteSpace(path))
            {
                MessageBox.Show("Por favor especifica la ruta del archivo o URL de la lista.", "Dato requerido", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            if (isLocal && !System.IO.File.Exists(path))
            {
                MessageBox.Show("El archivo local seleccionado no existe. Verifica la ruta.", "Archivo no encontrado", MessageBoxButton.OK, MessageBoxImage.Error);
                return;
            }

            PlaylistInfo targetPlaylist;
            if (_editingPlaylist != null)
            {
                _editingPlaylist.Name = name;
                _editingPlaylist.PathOrUrl = path;
                _editingPlaylist.IsLocal = isLocal;
                _editingPlaylist.EpgUrl = string.IsNullOrWhiteSpace(epg) ? null : epg;
                _editingPlaylist.UseListEpg = useListEpg;
                _playlistManager.Update(_editingPlaylist);
                _playlistManager.SetActive(_editingPlaylist.Id);
                targetPlaylist = _editingPlaylist;
            }
            else
            {
                targetPlaylist = new PlaylistInfo
                {
                    Name = name,
                    PathOrUrl = path,
                    IsLocal = isLocal,
                    EpgUrl = string.IsNullOrWhiteSpace(epg) ? null : epg,
                    UseListEpg = useListEpg,
                    IsActive = true
                };
                _playlistManager.Add(targetPlaylist);
                _playlistManager.SetActive(targetPlaylist.Id);
            }

            PlaylistModalGrid.Visibility = Visibility.Collapsed;
            await LoadDataAsync(targetPlaylist);
        }

        // --- Favoritos ---
        private void BtnFavoriteChannel_Click(object sender, RoutedEventArgs e)
        {
            var pageChannels = CurrentPageChannels;
            Channel? channel = null;

            if (_isGuideOpen && _focusedChannelIndex >= 0 && _focusedChannelIndex < pageChannels.Count)
            {
                channel = pageChannels[_focusedChannelIndex];
            }
            else
            {
                channel = _tunedChannel ?? ((_focusedChannelIndex >= 0 && _focusedChannelIndex < pageChannels.Count) ? pageChannels[_focusedChannelIndex] : pageChannels.FirstOrDefault());
            }

            if (channel != null)
            {
                _favoritesManager.ToggleFavorite(channel);
            }
        }

        private void UpdateFavoriteVisuals()
        {
            var pageChannels = CurrentPageChannels;
            Channel? activeChannel = null;

            if (_isGuideOpen && _focusedChannelIndex >= 0 && _focusedChannelIndex < pageChannels.Count)
            {
                activeChannel = pageChannels[_focusedChannelIndex];
            }
            else
            {
                activeChannel = _tunedChannel ?? ((_focusedChannelIndex >= 0 && _focusedChannelIndex < pageChannels.Count) ? pageChannels[_focusedChannelIndex] : pageChannels.FirstOrDefault());
            }

            if (activeChannel != null)
            {
                bool isFav = _favoritesManager.IsFavorite(activeChannel);
                BtnFavoriteChannel.Content = isFav ? "★" : "☆";
                BtnFavoriteChannel.Foreground = isFav ? StarActiveBrush : StarInactiveBrush;
            }

            // Actualizar solo las estrellas del sidebar sin reconstruir toda la grilla
            for (int i = 0; i < ChannelsStack.Children.Count && i < pageChannels.Count; i++)
            {
                if (ChannelsStack.Children[i] is Border sideRow && sideRow.Child is Grid grid)
                {
                    if (grid.Children.Count > 3 && grid.Children[3] is Button btnFav)
                    {
                        bool fav = _favoritesManager.IsFavorite(pageChannels[i]);
                        btnFav.Content = fav ? "★" : "☆";
                        btnFav.Foreground = fav ? StarActiveBrush : StarInactiveBrush;
                    }
                }
            }

            // Actualizar botón de Favoritos independiente en la barra superior (fuera del dropdown)
            if (BtnHeaderFavorites != null)
            {
                bool isFavActive = (_activeCategory == "FAV");
                BtnHeaderFavorites.Background = isFavActive ? CreateFrozenBrush(50, 255, 190, 11) : CreateFrozenBrush(26, 255, 255, 255);
                BtnHeaderFavorites.BorderBrush = isFavActive ? StarActiveBrush : CreateFrozenBrush(51, 255, 255, 255);
                BtnHeaderFavorites.Foreground = isFavActive ? Brushes.White : TextSecondaryStaticBrush;
                if (TxtHeaderFavLabel != null)
                {
                    int favCount = _allChannels.Count(c => _favoritesManager.IsFavorite(c));
                    TxtHeaderFavLabel.Text = favCount > 0 ? $"Favoritos ({favCount})" : "Favoritos";
                }
            }
        }

        // --- Controles de Ventana ---
        private void Header_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (e.OriginalSource is DependencyObject dep)
            {
                var parent = dep;
                while (parent != null && parent != sender)
                {
                    if (parent is Button || parent is CheckBox || parent is TextBox) return;
                    parent = VisualTreeHelper.GetParent(parent);
                }
            }

            if (e.ClickCount == 2)
            {
                ToggleFullScreen();
            }
            else if (e.ButtonState == MouseButtonState.Pressed)
            {
                if (WindowState == WindowState.Normal)
                {
                    DragMove();
                }
            }
        }

        private void BtnMinimize_Click(object sender, RoutedEventArgs e)
        {
            WindowState = WindowState.Minimized;
        }

        private void BtnMaximize_Click(object sender, RoutedEventArgs e)
        {
            ToggleFullScreen();
        }

        private void BtnClose_Click(object sender, RoutedEventArgs e)
        {
            Close();
        }

        /// <summary>
        /// VLC descarta el volumen fijado antes de crear la salida de audio y Windows aplica el último nivel
        /// de la sesión (por eso a veces sonaba bajo hasta tocar el control). Se reaplica al empezar a sonar
        /// y otra vez poco después, cuando la salida de audio ya está estable.
        /// Debe llamarse desde el hilo de la interfaz (nunca dentro de un callback de LibVLC).
        /// </summary>
        private void ReapplyVolumeWhenAudioStarts(MediaPlayer? player, Func<int> getVolumePercent)
        {
            if (player == null) return;

            void Apply()
            {
                try
                {
                    // Solo el nivel: el silencio (Mute) que haya puesto el usuario se respeta
                    player.Volume = Math.Clamp((int)Math.Round(getVolumePercent() * 1.25), 0, 150);
                }
                catch { }
            }

            Apply();
            _ = Dispatcher.InvokeAsync(async () =>
            {
                await Task.Delay(400);
                Apply();
            });
        }

        // --- Teclado en las ventanas superpuestas de LibVLC ---
        // VideoView muestra su contenido (OSD, lista de canales, controles de vídeo) en una ventana propia.
        // Tras un clic ahí, el teclado va a esa ventana: se escucha en la ventana entera (no en un
        // elemento interior, que puede desaparecer al reconstruir la lista) y se reenvía al manejador global.
        private readonly HashSet<Window> _keyForwardedOverlayWindows = new();

        private void HookOverlayWindowKeys(object sender)
        {
            if (sender is not DependencyObject d) return;
            var overlayWindow = Window.GetWindow(d);
            if (overlayWindow == null || overlayWindow == this || !_keyForwardedOverlayWindows.Add(overlayWindow)) return;

            overlayWindow.PreviewKeyDown += Window_PreviewKeyDown;
            (PresentationSource.FromVisual(overlayWindow) as System.Windows.Interop.HwndSource)?.AddHook(RemoteAppCommandHook);
            overlayWindow.Closed += (_, _) => _keyForwardedOverlayWindows.Remove(overlayWindow);
            App.LogInfo("OverlayKeys", $"Teclado conectado a la ventana superpuesta {overlayWindow.GetType().Name} ({(sender as FrameworkElement)?.Name})");
        }

        private void VlcOverlay_Loaded(object sender, RoutedEventArgs e) => HookOverlayWindowKeys(sender);

        // Por si la ventana superpuesta se creó después de Loaded: comprobarlo también al primer clic
        private void VlcOverlay_PreviewMouseDown(object sender, MouseButtonEventArgs e) => HookOverlayWindowKeys(sender);

        // --- Navegación por Teclado y Control Remoto (Tunneling PreviewKeyDown) ---
        private void Window_PreviewKeyDown(object sender, KeyEventArgs e)
        {
            if (TryHandleRemoteKey(sender, e)) return;

            // Si el buscador tiene el foco del teclado, permitir escribir texto con normalidad
            // (IsFocused puede quedar en true aunque el teclado esté en la ventana superpuesta de VLC)
            if (TxtEpgSearch.IsKeyboardFocused)
            {
                if (e.Key == Key.Escape)
                {
                    TxtEpgSearch.Text = string.Empty;
                    RestoreKeyboardFocus();
                    e.Handled = true;
                    return;
                }
                if (e.Key == Key.Enter || e.Key == Key.Down)
                {
                    RestoreKeyboardFocus();
                    e.Handled = true;
                    return;
                }
                return;
            }

            // Atajo global Ctrl+F para enfocar el buscador
            if ((Keyboard.Modifiers & ModifierKeys.Control) == ModifierKeys.Control && e.Key == Key.F)
            {
                TxtEpgSearch.Focus();
                TxtEpgSearch.SelectAll();
                e.Handled = true;
                return;
            }

            // Si el modal de playlists de radio está abierto, cerrarlo con Escape
            if (RadioPlaylistModalGrid != null && RadioPlaylistModalGrid.Visibility == Visibility.Visible)
            {
                if (e.Key == Key.Escape)
                {
                    RadioPlaylistModalGrid.Visibility = Visibility.Collapsed;
                    LstRadioStations?.Focus();
                    e.Handled = true;
                }
                return;
            }

            // Si el modal de URL de vídeo está abierto, cerrarlo con Escape
            if (VideoUrlModalGrid != null && VideoUrlModalGrid.Visibility == Visibility.Visible)
            {
                if (e.Key == Key.Escape)
                {
                    VideoUrlModalGrid.Visibility = Visibility.Collapsed;
                    e.Handled = true;
                }
                return;
            }

            // Si estamos en Modo Vídeos (YouTube) activo:
            if (_isVideoModeActive)
            {
                if (TxtVideoSearch != null && (TxtVideoSearch.IsKeyboardFocused || TxtVideoSearch.IsFocused))
                {
                    if (e.Key == Key.Escape)
                    {
                        TxtVideoSearch.Text = "";
                        _videoSearchDebounceTimer.Stop();
                        RefreshVideoFeed();
                        LstVideoFeed?.Focus();
                        e.Handled = true;
                        return;
                    }
                    if (e.Key == Key.Enter)
                    {
                        _videoSearchDebounceTimer.Stop();
                        RefreshVideoFeed();
                        e.Handled = true;
                        return;
                    }
                    if (e.Key == Key.Down)
                    {
                        LstVideoFeed?.Focus();
                        e.Handled = true;
                        return;
                    }
                    return;
                }

                if (e.Key == Key.Escape)
                {
                    if (_isVideoFullscreen)
                    {
                        SetVideoFullscreen(false);
                    }
                    else if (VideoWatchPanel.Visibility == Visibility.Visible)
                    {
                        CloseWatchPage();
                    }
                    else
                    {
                        CloseVideoMode();
                    }
                    e.Handled = true;
                    return;
                }

                if (e.Key == Key.V)
                {
                    CloseVideoMode();
                    e.Handled = true;
                    return;
                }

                if (HandleVideoRemoteNavigation(e.Key))
                {
                    e.Handled = true;
                    return;
                }

                if (e.Key == Key.Space || e.Key == Key.K)
                {
                    ToggleVideoPlayPause();
                    e.Handled = true;
                    return;
                }

                if (e.Key == Key.Left || e.Key == Key.J)
                {
                    SeekVideoRelative(-5000);
                    e.Handled = true;
                    return;
                }

                if (e.Key == Key.Right || e.Key == Key.L)
                {
                    SeekVideoRelative(5000);
                    e.Handled = true;
                    return;
                }

                if (e.Key == Key.Up)
                {
                    AdjustVideoVolume(5);
                    e.Handled = true;
                    return;
                }

                if (e.Key == Key.Down)
                {
                    AdjustVideoVolume(-5);
                    e.Handled = true;
                    return;
                }

                if (e.Key == Key.M)
                {
                    ToggleVideoMute();
                    e.Handled = true;
                    return;
                }

                if (e.Key == Key.C && VideoWatchPanel.Visibility == Visibility.Visible)
                {
                    ShowVideoTracksMenu();
                    e.Handled = true;
                    return;
                }

                if (e.Key == Key.F || e.Key == Key.F11)
                {
                    ToggleVideoFullscreen();
                    e.Handled = true;
                    return;
                }

                return;
            }

            // Si estamos en Modo Música activo:
            if (_isMusicModeActive)
            {
                if (TxtMusicSearch != null && (TxtMusicSearch.IsKeyboardFocused || TxtMusicSearch.IsFocused))
                {
                    if (e.Key == Key.Escape)
                    {
                        TxtMusicSearch.Text = "";
                        LstHomeTracks?.Focus();
                        e.Handled = true;
                        return;
                    }
                    if (e.Key == Key.Enter || e.Key == Key.Down)
                    {
                        LstHomeTracks?.Focus();
                        e.Handled = true;
                        return;
                    }
                    return;
                }

                if (HandleMusicRemoteNavigation(e.Key))
                {
                    e.Handled = true;
                    return;
                }

                if (e.Key == Key.U || e.Key == Key.Escape)
                {
                    CloseMusicMode();
                    e.Handled = true;
                    return;
                }
                if (e.Key == Key.Space)
                {
                    ToggleMusicPlayPause();
                    e.Handled = true;
                    return;
                }
                if (e.Key == Key.Left)
                {
                    PlayPreviousMusicTrack();
                    e.Handled = true;
                    return;
                }
                if (e.Key == Key.Right)
                {
                    PlayNextMusicTrack();
                    e.Handled = true;
                    return;
                }
                if (e.Key == Key.M)
                {
                    ToggleMusicMute();
                    e.Handled = true;
                    return;
                }
                if (e.Key == Key.S)
                {
                    ToggleMusicShuffle();
                    e.Handled = true;
                    return;
                }
                if (e.Key == Key.Subtract || e.Key == Key.OemMinus)
                {
                    if (SliderMusicVolume != null)
                        SliderMusicVolume.Value = Math.Max(0, SliderMusicVolume.Value - 5);
                    e.Handled = true;
                    return;
                }
                if (e.Key == Key.Add || e.Key == Key.OemPlus)
                {
                    if (SliderMusicVolume != null)
                        SliderMusicVolume.Value = Math.Min(100, SliderMusicVolume.Value + 5);
                    e.Handled = true;
                    return;
                }
                if (e.Key == Key.F11 || e.Key == Key.F)
                {
                    ToggleFullScreen();
                    e.Handled = true;
                    return;
                }
                return;
            }

            // Si estamos en Modo Radio activo:
            if (_isRadioModeActive)

            {
                // Si el usuario está en el campo de búsqueda de emisoras
                if (TxtRadioSearch != null && (TxtRadioSearch.IsKeyboardFocused || TxtRadioSearch.IsFocused))
                {
                    if (e.Key == Key.Escape)
                    {
                        TxtRadioSearch.Text = "";
                        LstRadioStations?.Focus();
                        e.Handled = true;
                        return;
                    }
                    if (e.Key == Key.Down || e.Key == Key.Enter)
                    {
                        LstRadioStations?.Focus();
                        e.Handled = true;
                        return;
                    }
                    return; // Permitir escribir caracteres y espacio libremente en el buscador
                }

                if (e.Key == Key.R || e.Key == Key.Escape)
                {
                    CloseRadioMode();
                    e.Handled = true;
                    return;
                }
                if (e.Key == Key.Space)
                {
                    ToggleRadioPlayPause();
                    e.Handled = true;
                    return;
                }
                if (e.Key == Key.Enter)
                {
                    if (LstRadioStations?.SelectedItem is RadioStation selectedSt)
                    {
                        SelectAndTuneRadioStation(selectedSt, immediate: true);
                    }
                    e.Handled = true;
                    return;
                }
                if (e.Key == Key.M)
                {
                    ToggleRadioMute();
                    e.Handled = true;
                    return;
                }
                if (e.Key == Key.Left || e.Key == Key.Subtract || e.Key == Key.OemMinus)
                {
                    if (SliderRadioVolume != null)
                        SliderRadioVolume.Value = Math.Max(0, SliderRadioVolume.Value - 5);
                    e.Handled = true;
                    return;
                }
                if (e.Key == Key.Right || e.Key == Key.Add || e.Key == Key.OemPlus)
                {
                    if (SliderRadioVolume != null)
                        SliderRadioVolume.Value = Math.Min(100, SliderRadioVolume.Value + 5);
                    e.Handled = true;
                    return;
                }
                if (e.Key == Key.C)
                {
                    BtnOpenRadioPlaylistsModal_Click(this, new RoutedEventArgs());
                    e.Handled = true;
                    return;
                }
                if (e.Key == Key.T)
                {
                    if (CmbEqColorThemes != null && CmbEqColorThemes.Items.Count > 0)
                    {
                        int nextTheme = (CmbEqColorThemes.SelectedIndex + 1) % CmbEqColorThemes.Items.Count;
                        CmbEqColorThemes.SelectedIndex = nextTheme;
                    }
                    e.Handled = true;
                    return;
                }
                if (e.Key == Key.Up)
                {
                    SelectPreviousRadioStation();
                    e.Handled = true;
                    return;
                }
                if (e.Key == Key.Down)
                {
                    SelectNextRadioStation();
                    e.Handled = true;
                    return;
                }
                if (e.Key == Key.PageUp)
                {
                    SelectPreviousPageRadioStation();
                    e.Handled = true;
                    return;
                }
                if (e.Key == Key.PageDown)
                {
                    SelectNextPageRadioStation();
                    e.Handled = true;
                    return;
                }
                if (e.Key == Key.Home)
                {
                    if (_filteredRadioStations.Count > 0)
                    {
                        var firstStation = _filteredRadioStations[0];
                        LstRadioStations.SelectedIndex = 0;
                        try { LstRadioStations.ScrollIntoView(firstStation); } catch { }
                        SelectAndTuneRadioStation(firstStation, immediate: false);
                    }
                    e.Handled = true;
                    return;
                }
                if (e.Key == Key.End)
                {
                    if (_filteredRadioStations.Count > 0)
                    {
                        int lastIdx = _filteredRadioStations.Count - 1;
                        var lastStation = _filteredRadioStations[lastIdx];
                        LstRadioStations.SelectedIndex = lastIdx;
                        try { LstRadioStations.ScrollIntoView(lastStation); } catch { }
                        SelectAndTuneRadioStation(lastStation, immediate: false);
                    }
                    e.Handled = true;
                    return;
                }
                return;
            }

            // Atajo global 'R' para alternar a Modo Radio
            if (e.Key == Key.R)
            {
                OpenRadioMode();
                e.Handled = true;
                return;
            }

            // Atajo global 'U' para alternar a Modo Música
            if (e.Key == Key.U)
            {
                OpenMusicMode();
                e.Handled = true;
                return;
            }

            // Atajo global 'V' para alternar a Modo Vídeos (YouTube)
            if (e.Key == Key.V)
            {
                OpenVideoMode();
                e.Handled = true;
                return;
            }


            // Si el modal de playlists está abierto, cerrarlo con Escape
            if (PlaylistModalGrid.Visibility == Visibility.Visible)
            {
                if (e.Key == Key.Escape)
                {
                    PlaylistModalGrid.Visibility = Visibility.Collapsed;
                    RestoreKeyboardFocus();
                    e.Handled = true;
                }
                return;
            }

            // Si el Drawer lateral (Menú OSD de canales rápidos) está abierto:
            if (QuickChannelDrawer.Visibility == Visibility.Visible)
            {
                if (e.Key == Key.G)
                {
                    QuickChannelDrawer.Visibility = Visibility.Collapsed;
                    OpenEpg();
                    e.Handled = true;
                    return;
                }

                if (e.Key == Key.Escape || e.Key == Key.L || e.Key == Key.Left)
                {
                    QuickChannelDrawer.Visibility = Visibility.Collapsed;
                    RestoreKeyboardFocus();
                    e.Handled = true;
                    return;
                }

                if (e.Key == Key.Up || e.Key == Key.Down)
                {
                    MoveDrawerChannel(e.Key == Key.Up ? -1 : 1);
                    e.Handled = true;
                    return;
                }

                if (e.Key == Key.Enter)
                {
                    QuickChannelDrawer.Visibility = Visibility.Collapsed;
                    RestoreKeyboardFocus();
                    e.Handled = true;
                    return;
                }

                return;
            }

            // Atajo global para abrir gestión de listas M3U
            if (e.Key == Key.C)
            {
                BtnOpenPlaylistsModal_Click(this, new RoutedEventArgs());
                e.Handled = true;
                return;
            }

            // Modo TV / Pantalla Completa (Guía EPG Oculta)
            if (!_isGuideOpen)
            {
                switch (e.Key)
                {
                    case Key.G:
                    case Key.Escape:
                    case Key.Enter:
                        OpenEpg();
                        e.Handled = true;
                        break;

                    case Key.L:
                    case Key.Left:
                        ToggleQuickDrawer();
                        e.Handled = true;
                        break;

                    case Key.Up:
                        if (_filteredChannels.Count > 0)
                        {
                            int curIdx = FindChannelIndex(_filteredChannels, _tunedChannel);
                            int prevIdx = (curIdx <= 0) ? _filteredChannels.Count - 1 : curIdx - 1;
                            TuneChannel(_filteredChannels[prevIdx], true);
                            ShowOsd();
                        }
                        e.Handled = true;
                        break;

                    case Key.Down:
                        if (_filteredChannels.Count > 0)
                        {
                            int curIdx = FindChannelIndex(_filteredChannels, _tunedChannel);
                            int nextIdx = (curIdx >= _filteredChannels.Count - 1) ? 0 : curIdx + 1;
                            TuneChannel(_filteredChannels[nextIdx], true);
                            ShowOsd();
                        }
                        e.Handled = true;
                        break;

                    case Key.F:
                        if (_tunedChannel != null)
                        {
                            _favoritesManager.ToggleFavorite(_tunedChannel);
                            ShowOsd();
                        }
                        e.Handled = true;
                        break;

                    case Key.VolumeMute:
                    case Key.M:
                        TogglePreviewMute();
                        e.Handled = true;
                        break;

                    case Key.VolumeUp:
                    case Key.Add:
                    case Key.OemPlus:
                        AdjustTvVolume(5);
                        e.Handled = true;
                        break;

                    case Key.VolumeDown:
                    case Key.Subtract:
                    case Key.OemMinus:
                        AdjustTvVolume(-5);
                        e.Handled = true;
                        break;

                    case Key.A:
                        CycleScaleMode();
                        ShowOsd();
                        e.Handled = true;
                        break;
                }
                return;
            }

            var pageChannels = CurrentPageChannels;

            // Modo Guía EPG Abierta
            switch (e.Key)
            {
                case Key.Up:
                    if (_focusedChannelIndex > 0)
                    {
                        FocusProgram(_focusedChannelIndex - 1, FindClosestProgramIndex(_focusedChannelIndex - 1), true);
                    }
                    else if (_currentPage > 1)
                    {
                        _currentPage--;
                        InvalidatePageCache();
                        RenderGrid();
                        FocusProgram(PageSize - 1, FindClosestProgramIndex(PageSize - 1), true);
                    }
                    e.Handled = true;
                    break;

                case Key.Down:
                    if (_focusedChannelIndex < pageChannels.Count - 1)
                    {
                        FocusProgram(_focusedChannelIndex + 1, FindClosestProgramIndex(_focusedChannelIndex + 1), true);
                    }
                    else if (_currentPage < TotalPages)
                    {
                        _currentPage++;
                        InvalidatePageCache();
                        RenderGrid();
                        FocusProgram(0, FindClosestProgramIndex(0), true);
                    }
                    e.Handled = true;
                    break;

                case Key.Left:
                    if (_focusedProgramIndex > 0)
                    {
                        FocusProgram(_focusedChannelIndex, _focusedProgramIndex - 1, true);
                    }
                    e.Handled = true;
                    break;

                case Key.Right:
                    if (_focusedChannelIndex < pageChannels.Count)
                    {
                        var curCh = pageChannels[_focusedChannelIndex];
                        if (curCh.Programmes != null && curCh.Programmes.Count > 0 && _focusedProgramIndex < curCh.Programmes.Count - 1)
                        {
                            FocusProgram(_focusedChannelIndex, _focusedProgramIndex + 1, true);
                        }
                    }
                    e.Handled = true;
                    break;

                case Key.Enter:
                    if (_focusedChannelIndex >= 0 && _focusedChannelIndex < pageChannels.Count)
                    {
                        TuneChannel(pageChannels[_focusedChannelIndex], true);
                    }
                    e.Handled = true;
                    break;

                case Key.F:
                    if (_focusedChannelIndex >= 0 && _focusedChannelIndex < pageChannels.Count)
                    {
                        _favoritesManager.ToggleFavorite(pageChannels[_focusedChannelIndex]);
                    }
                    e.Handled = true;
                    break;

                case Key.L:
                    ToggleQuickDrawer();
                    e.Handled = true;
                    break;

                case Key.PageUp:
                    BtnPrevPage_Click(this, new RoutedEventArgs());
                    e.Handled = true;
                    break;

                case Key.PageDown:
                    BtnNextPage_Click(this, new RoutedEventArgs());
                    e.Handled = true;
                    break;

                case Key.R:
                    if (!_isRadioModeActive) OpenRadioMode();
                    else CloseRadioMode();
                    e.Handled = true;
                    break;

                case Key.U:
                    if (!_isMusicModeActive) OpenMusicMode();
                    else CloseMusicMode();
                    e.Handled = true;
                    break;


                case Key.Escape:
                case Key.G:
                    if (_isRadioModeActive)
                    {
                        CloseRadioMode();
                        e.Handled = true;
                    }
                    else
                    {
                        ToggleEpg();
                        e.Handled = true;
                    }
                    break;

                case Key.M:
                    if (_isRadioModeActive) ToggleRadioMute();
                    else TogglePreviewMute();
                    e.Handled = true;
                    break;

                case Key.Space:
                    if (_isRadioModeActive) ToggleRadioPlayPause();
                    else TogglePreviewPlayPause();
                    e.Handled = true;
                    break;

                case Key.C:
                    if (_isRadioModeActive)
                    {
                        BtnOpenRadioPlaylistsModal_Click(this, new RoutedEventArgs());
                        e.Handled = true;
                    }
                    break;

                case Key.H:
                    if (!_isRadioModeActive)
                    {
                        FocusProgram(_focusedChannelIndex, GetLiveProgramIndex(_focusedChannelIndex), true);
                        JumpToNow();
                        e.Handled = true;
                    }
                    break;

                case Key.A:
                    if (!_isRadioModeActive)
                    {
                        CycleScaleMode();
                        e.Handled = true;
                    }
                    break;
            }
        }

        private int FindClosestProgramIndex(int targetChIdx)
        {
            var pageChannels = CurrentPageChannels;
            if (targetChIdx < 0 || targetChIdx >= pageChannels.Count) return 0;
            if (_focusedChannelIndex < 0 || _focusedChannelIndex >= pageChannels.Count) return 0;

            var curChannel = pageChannels[_focusedChannelIndex];
            var targetChannel = pageChannels[targetChIdx];
            if (curChannel.Programmes.Count == 0 || targetChannel.Programmes.Count == 0) return 0;

            var curProg = curChannel.Programmes[Math.Clamp(_focusedProgramIndex, 0, curChannel.Programmes.Count - 1)];
            var curMid = curProg.StartTime.AddMinutes(curProg.DurationMinutes / 2);

            int closestIdx = 0;
            double minDiff = double.MaxValue;

            for (int i = 0; i < targetChannel.Programmes.Count; i++)
            {
                var p = targetChannel.Programmes[i];
                var pMid = p.StartTime.AddMinutes(p.DurationMinutes / 2);
                var diff = Math.Abs((pMid - curMid).TotalMinutes);
                if (diff < minDiff)
                {
                    minDiff = diff;
                    closestIdx = i;
                }
            }

            return closestIdx;
        }

        private void TimelineScrollViewer_ScrollChanged(object sender, ScrollChangedEventArgs e)
        {
            if (e.VerticalChange != 0 && Math.Abs(ChannelsScrollViewer.VerticalOffset - TimelineScrollViewer.VerticalOffset) > 0.5)
            {
                ChannelsScrollViewer.ScrollToVerticalOffset(TimelineScrollViewer.VerticalOffset);
            }
        }

        private void ChannelsScrollViewer_ScrollChanged(object sender, ScrollChangedEventArgs e)
        {
            // Si la columna de canales se desplaza (p. ej. al traer un canal a la vista), la parrilla la acompaña
            if (e.VerticalChange != 0 && Math.Abs(TimelineScrollViewer.VerticalOffset - ChannelsScrollViewer.VerticalOffset) > 0.5)
            {
                TimelineScrollViewer.ScrollToVerticalOffset(ChannelsScrollViewer.VerticalOffset);
            }
        }

        private void ChannelsScrollViewer_PreviewMouseWheel(object sender, MouseWheelEventArgs e)
        {
            // La rueda sobre canales o programas mueve la parrilla completa (canales + programas a la vez)
            e.Handled = true;

            // Al llegar al final de la página la lista continúa con la siguiente: la rueda recorre todos los canales
            bool atBottom = TimelineScrollViewer.VerticalOffset >= TimelineScrollViewer.ScrollableHeight - 0.5;
            bool atTop = TimelineScrollViewer.VerticalOffset <= 0.5;
            if (e.Delta < 0 && atBottom && _currentPage < TotalPages)
            {
                ContinueOnAdjacentPage(1);
            }
            else if (e.Delta > 0 && atTop && _currentPage > 1)
            {
                ContinueOnAdjacentPage(-1);
            }
            else
            {
                TimelineScrollViewer.ScrollToVerticalOffset(TimelineScrollViewer.VerticalOffset - e.Delta);
            }
        }

        private void ContinueOnAdjacentPage(int delta)
        {
            _currentPage += delta;
            InvalidatePageCache();
            RenderGrid();

            // Hacia abajo se entra por el primer canal; hacia arriba, por el último
            int row = delta > 0 ? 0 : Math.Max(0, CurrentPageChannels.Count - 1);
            FocusProgram(row, GetLiveProgramIndex(row), false);
            double offset = row * ChannelRowHeight;
            ChannelsScrollViewer.ScrollToVerticalOffset(offset);
            TimelineScrollViewer.ScrollToVerticalOffset(offset);
        }

        private void EnsureTvEqualizer()
        {
            try
            {
                if (_mediaPlayer == null) return;
                if (_tvEqualizer == null)
                {
                    _tvEqualizer = new Equalizer();
                }
                // Preamp balanceado (+9.5 dB) para sonido alto, nítido y natural sin saturación ni clipping
                _tvEqualizer.SetPreamp(9.5f);
                _mediaPlayer.SetEqualizer(_tvEqualizer);
            }
            catch (Exception ex)
            {
                App.LogCrash("EnsureTvEqualizer", ex);
            }
        }

        private void AdjustTvVolume(int delta)
        {
            if (_mediaPlayer == null) return;
            _tvVolume = Math.Clamp(_tvVolume + delta, 0, 150);
            _mediaPlayer.Mute = false;
            _mediaPlayer.Volume = Math.Clamp((int)Math.Round(_tvVolume * 1.25), 0, 150);
            BtnMute.Content = "🔊";
            TxtOsdAudioBadge.Text = _tvVolume > 100 ? $"🔊 {_tvVolume}% (Boost)" : $"🔊 {_tvVolume}%";
            BorderOsdAudio.Visibility = Visibility.Visible;
            if (!_isGuideOpen)
            {
                ShowOsd();
            }
        }

        private void MainPlayer_PreviewMouseWheel(object sender, MouseWheelEventArgs e)
        {
            // Sobre la lista de canales la rueda desplaza la lista; en el resto del vídeo cambia el volumen
            if (QuickChannelDrawer.Visibility == Visibility.Visible && QuickChannelDrawer.IsMouseOver) return;

            if (!_isRadioModeActive && !_isMusicModeActive && !_isVideoModeActive)
            {
                int delta = (e.Delta > 0) ? 5 : -5;
                AdjustTvVolume(delta);
                e.Handled = true;
            }
        }

        private void TogglePreviewMute()
        {
            if (_mediaPlayer != null)
            {
                _mediaPlayer.Mute = !_mediaPlayer.Mute;
                BtnMute.Content = _mediaPlayer.Mute ? "🔇" : "🔊";
                if (_mediaPlayer.Mute)
                {
                    TxtOsdAudioBadge.Text = "🔇 SILENCIO";
                    BorderOsdAudio.Visibility = Visibility.Visible;
                }
                else
                {
                    TxtOsdAudioBadge.Text = _tvVolume > 100 ? $"🔊 {_tvVolume}% (Boost)" : $"🔊 {_tvVolume}%";
                    BorderOsdAudio.Visibility = Visibility.Visible;
                }
                if (!_isGuideOpen) ShowOsd();
            }
        }

        private void TogglePreviewPlayPause()
        {
            if (_mediaPlayer != null)
            {
                if (_mediaPlayer.IsPlaying)
                {
                    _mediaPlayer.Pause();
                    BtnPlayPause.Content = "▶";
                }
                else
                {
                    _mediaPlayer.Play();
                    BtnPlayPause.Content = "⏸";
                }
            }
        }

        private void BtnMute_Click(object sender, RoutedEventArgs e) => TogglePreviewMute();
        private void BtnPlayPause_Click(object sender, RoutedEventArgs e) => TogglePreviewPlayPause();
        private void BtnOpenGuideHint_MouseDown(object sender, MouseButtonEventArgs e)
        {
            e.Handled = true;
            Mouse.Capture(null);
            OpenEpg();
        }

        private void BtnScaleMode_Click(object sender, RoutedEventArgs e)
        {
            CycleScaleMode();
        }

        private void BtnScaleModeOsd_MouseDown(object sender, MouseButtonEventArgs e)
        {
            e.Handled = true;
            Mouse.Capture(null);
            CycleScaleMode();
            _osdTimer.Stop();
            _osdTimer.Start();
        }

        private void MainPlayer_SizeChanged(object sender, SizeChangedEventArgs e)
        {
            if (_currentScaleMode == VideoScaleMode.AutoFill)
            {
                ApplyVideoAspectRatio();
            }
        }


        private void BackgroundOverlay_MouseMove(object sender, MouseEventArgs e)
        {
            Window_MouseMove(sender, e);
        }

        private bool _isClosedCleanly = false;
        protected override void OnClosed(EventArgs e)
        {
            if (_isClosedCleanly) return;
            _isClosedCleanly = true;
            try
            {
                FinishVideoProgress();
                _visualizerTimer.Stop();
                try { _audioVisualizer?.Dispose(); } catch { }
                _audioVisualizer = null;

                _playbackCts?.Cancel();

                if (_mediaPlayer != null)
                {
                    try { _mediaPlayer.Stop(); } catch { }
                    try { _mediaPlayer.Dispose(); } catch { }
                    _mediaPlayer = null;
                }
                try { _tvEqualizer?.Dispose(); } catch { }
                _tvEqualizer = null;

                if (_radioMediaPlayer != null)
                {
                    try { _radioMediaPlayer.Stop(); } catch { }
                    try { _radioMediaPlayer.Dispose(); } catch { }
                    _radioMediaPlayer = null;
                }
                try { _radioEqualizer?.Dispose(); } catch { }
                _radioEqualizer = null;

                if (_musicMediaPlayer != null)
                {
                    try { _musicMediaPlayer.Stop(); } catch { }
                    try { _musicMediaPlayer.Dispose(); } catch { }
                    _musicMediaPlayer = null;
                }
                try { _musicEqualizer?.Dispose(); } catch { }
                _musicEqualizer = null;

                try { _activeMedia?.Dispose(); } catch { }
                _activeMedia = null;

                try { _activeRadioMedia?.Dispose(); } catch { }
                _activeRadioMedia = null;

                try { _activeMusicMedia?.Dispose(); } catch { }
                _activeMusicMedia = null;

                _videoProgressTimer?.Stop();
                _videoControlsHideTimer?.Stop();
                if (_videoMediaPlayer != null)
                {
                    try { _videoMediaPlayer.Stop(); } catch { }
                    try { _videoMediaPlayer.Dispose(); } catch { }
                    _videoMediaPlayer = null;
                }
                try { _videoEqualizer?.Dispose(); } catch { }
                _videoEqualizer = null;
                try { _activeVideoMedia?.Dispose(); } catch { }
                _activeVideoMedia = null;


                try { _libVLC?.Dispose(); } catch { }
                _libVLC = null;
            }
            catch { }
            base.OnClosed(e);
            Environment.Exit(0);
        }

        private static void LoadSafeImage(Image img, string? url)
        {
            if (string.IsNullOrWhiteSpace(url))
            {
                img.Source = null;
                return;
            }

            // Consultar en caché de memoria para retorno en 0 milisegundos
            if (ImageMemoryCache.TryGet(url, out var cachedSource))
            {
                img.Source = cachedSource;
                return;
            }

            try
            {
                var bmp = new BitmapImage();
                bmp.BeginInit();
                bmp.UriSource = new Uri(url);
                bmp.DecodePixelWidth = 48; // Decodificar miniatura a 48px para ahorrar 99% RAM y evitar micro-cortes
                bmp.CreateOptions = BitmapCreateOptions.IgnoreColorProfile;
                // Carga asíncrona: el hilo UI no se bloquea descargando la imagen de red
                bmp.CacheOption = BitmapCacheOption.OnDemand;
                bmp.EndInit();

                // Registrar callback para cachear cuando termine la descarga asíncrona
                if (bmp.IsDownloading)
                {
                    var capturedUrl = url;
                    bmp.DownloadCompleted += (s, e) =>
                    {
                        try
                        {
                            if (s is BitmapImage downloaded)
                            {
                                downloaded.Freeze(); // Inmutable para Direct3D GPU
                                ImageMemoryCache.Set(capturedUrl, downloaded);
                            }
                        }
                        catch { }
                    };
                    bmp.DownloadFailed += (s, e) =>
                    {
                        ImageMemoryCache.Set(capturedUrl, null);
                    };
                }
                else
                {
                    bmp.Freeze();
                    ImageMemoryCache.Set(url, bmp);
                }

                img.Source = bmp;
            }
            catch
            {
                ImageMemoryCache.Set(url, null);
                img.Source = null;
            }
        }

        #region MÓDULO DE RADIO FM & ONLINE CON ECUALIZADOR MONTAÑA

        private void EnsureRadioEqualizer()
        {
            try
            {
                if (_radioMediaPlayer == null) return;
                if (_radioEqualizer == null)
                {
                    _radioEqualizer = new Equalizer();
                }
                // Preamp balanceado (+9.5 dB) para sonido alto, natural y claro en radio online y FM
                _radioEqualizer.SetPreamp(9.5f);
                _radioMediaPlayer.SetEqualizer(_radioEqualizer);
            }
            catch (Exception ex)
            {
                App.LogCrash("EnsureRadioEqualizer", ex);
            }
        }

        private void InitRadioModule()
        {
            try
            {
                _audioVisualizer = new AudioVisualizerService(88);
                _visualizerTimer.Tick += VisualizerTimer_Tick;
                _radioDebounceTimer.Tick += RadioDebounceTimer_Tick;

                if (_libVLC != null)
                {
                    _radioMediaPlayer = new MediaPlayer(_libVLC);
                    EnsureRadioEqualizer();
                    _radioMediaPlayer.Mute = false;
                    _radioMediaPlayer.Volume = Math.Clamp((int)Math.Round(100 * 1.25), 0, 150);
                    // El estado mostrado sale de los eventos reales del reproductor: "en directo" solo cuando hay audio
                    _radioMediaPlayer.Playing += (s, ev) =>
                    {
                        Dispatcher.InvokeAsync(() =>
                        {
                            _isRadioPlaying = true;
                            _radioStreamStartTime ??= DateTime.Now;
                            TxtRadioStatusLabel.Text = "Transmitiendo en directo";
                            TxtRadioPlayPauseIcon.Text = "⏸";
                            SetRadioSignal(RadioSignal.Online);
                            // Si la señal vuelve tarde, no dejar el aviso de error mientras ya suena
                            if (TxtRadioTrackMetadata.Text.StartsWith("Conectando", StringComparison.Ordinal) ||
                                TxtRadioTrackMetadata.Text.StartsWith("La emisora", StringComparison.Ordinal) ||
                                TxtRadioTrackMetadata.Text.StartsWith("Señal no", StringComparison.Ordinal))
                                TxtRadioTrackMetadata.Text = "Transmisión en directo";
                            EnsureRadioEqualizer();
                            ReapplyVolumeWhenAudioStarts(_radioMediaPlayer, () => _radioVolume);
                        });
                    };
                    _radioMediaPlayer.EndReached += (s, ev) =>
                    {
                        Dispatcher.InvokeAsync(() =>
                        {
                            _isRadioPlaying = false;
                            _radioStreamStartTime = null;
                            _activeRadioStreamUrl = null;
                            TxtRadioStatusLabel.Text = "Transmisión finalizada";
                            SetRadioSignal(RadioSignal.Offline);
                            TxtRadioTrackMetadata.Text = "La emisora cortó la señal. Pulsa ▶ para reconectar.";
                            TxtRadioPlayPauseIcon.Text = "▶";
                        });
                    };
                    _radioMediaPlayer.Stopped += (s, ev) =>
                    {
                        Dispatcher.InvokeAsync(() =>
                        {
                            _isRadioPlaying = false;
                            TxtRadioStatusLabel.Text = "Detenido";
                            TxtRadioPlayPauseIcon.Text = "▶";
                            // Al cambiar de emisora también llega Stopped: no debe tapar "conectando" ni "fuera de línea"
                            if (_radioSignal == RadioSignal.Online || _radioSignal == RadioSignal.Paused)
                                SetRadioSignal(RadioSignal.Idle);
                        });
                    };
                    _radioMediaPlayer.EncounteredError += (s, ev) =>
                    {
                        Dispatcher.InvokeAsync(() =>
                        {
                            _isRadioPlaying = false;
                            _radioStreamStartTime = null;
                            _activeRadioStreamUrl = null;
                            TxtRadioStatusLabel.Text = "Error al conectar señal";
                            SetRadioSignal(RadioSignal.Offline);
                            TxtRadioTrackMetadata.Text = "Señal no disponible temporalmente.";
                            TxtRadioPlayPauseIcon.Text = "▶";
                        });
                    };
                }

                SetupEqualizerBars();
                InitRadioColorThemes();

                // Pre-cargar emisoras en background para entrada instantánea al modo radio
                _ = PreloadRadioStationsAsync();
            }
            catch (Exception ex)
            {
                App.LogCrash("InitRadioModule", ex);
            }
        }

        private async Task PreloadRadioStationsAsync()
        {
            try
            {
                var activePl = _radioPlaylistManager.GetActivePlaylist();
                string? path = activePl?.PathOrUrl;
                if (string.IsNullOrWhiteSpace(path)) return;

                // Parsear el M3U en background thread (no bloquea la UI)
                _allRadioStations = await Task.Run(() => _radioService.LoadRadioStationsAsync(path));
            }
            catch (Exception ex)
            {
                App.LogCrash("PreloadRadioStationsAsync", ex);
            }
        }

        private void InitRadioColorThemes()
        {
            CmbEqColorThemes.Items.Clear();
            CmbEqColorThemes.Items.Add("🟢🟡🔴 Tricolor Clásico");
            CmbEqColorThemes.Items.Add("🔵🔷🟣 Cyberpunk Neón");
            CmbEqColorThemes.Items.Add("🔴🟠🟡 Fuego Solar");
            CmbEqColorThemes.Items.Add("🔵🌊🍃 Océano Esmeralda");
            CmbEqColorThemes.Items.Add("🌲🟩⚡ Matrix Neón");
            CmbEqColorThemes.Items.Add("🟣💖✨ Sunset Synthwave");
            CmbEqColorThemes.SelectedIndex = 0;
        }

        private void CmbEqColorThemes_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            _currentEqThemeIndex = CmbEqColorThemes.SelectedIndex;
            if (_currentEqThemeIndex < 0) _currentEqThemeIndex = 0;

            string[] themeNames = {
                "Tricolor Clásico",
                "Cyberpunk Neón",
                "Fuego Solar",
                "Océano Esmeralda",
                "Matrix Neón",
                "Sunset Synthwave"
            };

            TxtEqCurrentThemeName.Text = themeNames[_currentEqThemeIndex];
            ApplyActiveEqBrushToBars();
        }

        private static readonly DrawingBrush _ledSegmentMask = CreateLedSegmentMask();

        private static DrawingBrush CreateLedSegmentMask()
        {
            var brush = new DrawingBrush
            {
                Viewport = new Rect(0, 0, 100, 3.0), // Período vertical fino de 3.0px
                ViewportUnits = BrushMappingMode.Absolute,
                TileMode = TileMode.Tile
            };

            var group = new DrawingGroup();
            // Microbloque LED visible de 2.0px con separación oscura de 1.0px (idéntico a la imagen)
            group.Children.Add(new GeometryDrawing(Brushes.White, null, new RectangleGeometry(new Rect(0, 0, 100, 2.0))));
            brush.Drawing = group;
            brush.Freeze();
            return brush;
        }

        private LinearGradientBrush GetActiveEqBrush()
        {
            var brush = new LinearGradientBrush
            {
                StartPoint = new Point(0, 1), // Abajo
                EndPoint = new Point(0, 0)   // Arriba
            };

            switch (_currentEqThemeIndex)
            {
                case 1: // Cyberpunk Neón (Azul ➔ Cian ➔ Magenta)
                    brush.GradientStops.Add(new GradientStop(Color.FromRgb(0, 85, 255), 0.0));
                    brush.GradientStops.Add(new GradientStop(Color.FromRgb(0, 85, 255), 0.38));
                    brush.GradientStops.Add(new GradientStop(Color.FromRgb(0, 245, 255), 0.44));
                    brush.GradientStops.Add(new GradientStop(Color.FromRgb(0, 245, 255), 0.72));
                    brush.GradientStops.Add(new GradientStop(Color.FromRgb(255, 0, 127), 0.78));
                    brush.GradientStops.Add(new GradientStop(Color.FromRgb(255, 0, 127), 1.0));
                    break;
                case 2: // Fuego Solar (Rojo oscuro ➔ Naranja fuego ➔ Oro solar)
                    brush.GradientStops.Add(new GradientStop(Color.FromRgb(213, 0, 0), 0.0));
                    brush.GradientStops.Add(new GradientStop(Color.FromRgb(213, 0, 0), 0.38));
                    brush.GradientStops.Add(new GradientStop(Color.FromRgb(255, 109, 0), 0.44));
                    brush.GradientStops.Add(new GradientStop(Color.FromRgb(255, 109, 0), 0.72));
                    brush.GradientStops.Add(new GradientStop(Color.FromRgb(255, 214, 0), 0.78));
                    brush.GradientStops.Add(new GradientStop(Color.FromRgb(255, 214, 0), 1.0));
                    break;
                case 3: // Océano Esmeralda (Azul marino ➔ Turquesa ➔ Menta)
                    brush.GradientStops.Add(new GradientStop(Color.FromRgb(0, 51, 102), 0.0));
                    brush.GradientStops.Add(new GradientStop(Color.FromRgb(0, 51, 102), 0.38));
                    brush.GradientStops.Add(new GradientStop(Color.FromRgb(0, 180, 216), 0.44));
                    brush.GradientStops.Add(new GradientStop(Color.FromRgb(0, 180, 216), 0.72));
                    brush.GradientStops.Add(new GradientStop(Color.FromRgb(0, 245, 212), 0.78));
                    brush.GradientStops.Add(new GradientStop(Color.FromRgb(0, 245, 212), 1.0));
                    break;
                case 4: // Matrix Neón (Verde oscuro ➔ Lima ➔ Esmeralda)
                    brush.GradientStops.Add(new GradientStop(Color.FromRgb(0, 77, 32), 0.0));
                    brush.GradientStops.Add(new GradientStop(Color.FromRgb(0, 77, 32), 0.38));
                    brush.GradientStops.Add(new GradientStop(Color.FromRgb(0, 230, 118), 0.44));
                    brush.GradientStops.Add(new GradientStop(Color.FromRgb(0, 230, 118), 0.72));
                    brush.GradientStops.Add(new GradientStop(Color.FromRgb(118, 255, 3), 0.78));
                    brush.GradientStops.Add(new GradientStop(Color.FromRgb(118, 255, 3), 1.0));
                    break;
                case 5: // Sunset Synthwave (Púrpura ➔ Rosa ➔ Melocotón)
                    brush.GradientStops.Add(new GradientStop(Color.FromRgb(74, 0, 224), 0.0));
                    brush.GradientStops.Add(new GradientStop(Color.FromRgb(74, 0, 224), 0.38));
                    brush.GradientStops.Add(new GradientStop(Color.FromRgb(255, 0, 127), 0.44));
                    brush.GradientStops.Add(new GradientStop(Color.FromRgb(255, 0, 127), 0.72));
                    brush.GradientStops.Add(new GradientStop(Color.FromRgb(255, 160, 122), 0.78));
                    brush.GradientStops.Add(new GradientStop(Color.FromRgb(255, 160, 122), 1.0));
                    break;
                case 0: // Tricolor Clásico (Verde abajo ➔ Amarillo medio ➔ Rojo arriba en bloques nítidos)
                default:
                    brush.GradientStops.Add(new GradientStop(Color.FromRgb(0, 230, 118), 0.0));   // #00E676 Verde base
                    brush.GradientStops.Add(new GradientStop(Color.FromRgb(0, 230, 118), 0.38));  // Verde hasta 38%
                    brush.GradientStops.Add(new GradientStop(Color.FromRgb(255, 214, 0), 0.44));  // #FFD600 Amarillo
                    brush.GradientStops.Add(new GradientStop(Color.FromRgb(255, 214, 0), 0.72));  // Amarillo hasta 72%
                    brush.GradientStops.Add(new GradientStop(Color.FromRgb(255, 23, 68), 0.78));  // #FF1744 Rojo picos
                    brush.GradientStops.Add(new GradientStop(Color.FromRgb(255, 23, 68), 1.0));   // Rojo hasta el tope
                    break;
            }

            brush.Freeze();
            return brush;
        }

        private void ApplyActiveEqBrushToBars()
        {
            var brush = GetActiveEqBrush();
            for (int i = 0; i < _eqBars.Length; i++)
            {
                if (_eqBars[i] != null)
                {
                    _eqBars[i].Fill = brush;
                }
            }
        }

        private void SetupEqualizerBars()
        {
            MountainEqualizerGrid.Children.Clear();
            var brush = GetActiveEqBrush();
            int activeCutoff = (int)(88 * 0.58); // Primeros 58% iluminados al 100%, restantes al 38%

            for (int i = 0; i < 88; i++)
            {
                var rect = new System.Windows.Shapes.Rectangle
                {
                    VerticalAlignment = VerticalAlignment.Bottom,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    Width = 3.2,
                    Height = 3,
                    RadiusX = 0.5,
                    RadiusY = 0.5,
                    Fill = brush,
                    OpacityMask = _ledSegmentMask,
                    Opacity = (i <= activeCutoff) ? 1.0 : 0.38
                };
                _eqBars[i] = rect;
                MountainEqualizerGrid.Children.Add(rect);
            }
        }

        private void VisualizerTimer_Tick(object? sender, EventArgs e)
        {
            if (!_isRadioModeActive || _audioVisualizer == null) return;

            var heights = _audioVisualizer.UpdateSpectrum(_isRadioPlaying);
            if (heights != null)
            {
                int len = Math.Min(heights.Length, _eqBars.Length);
                for (int i = 0; i < len; i++)
                {
                    if (_eqBars[i] != null)
                    {
                        // Altura máxima de 95px (aproximadamente 32 micro-bloques LED finos)
                        double h = Math.Clamp(heights[i] * 95.0, 3.0, 95.0);
                        _eqBars[i].Height = h;
                    }
                }
            }

            // Actualizar cronómetro y estado de reproducción en vivo con cero allocations
            if (_isRadioPlaying)
            {
                if (_radioStreamStartTime == null)
                    _radioStreamStartTime = DateTime.Now;

                var elapsed = DateTime.Now - _radioStreamStartTime.Value;
                int totalSec = (int)elapsed.TotalSeconds;
                if (totalSec != _lastReportedLiveSec)
                {
                    _lastReportedLiveSec = totalSec;
                    if (TxtEqLiveTime != null)
                    {
                        TxtEqLiveTime.Text = $"{(int)elapsed.TotalMinutes:D2}:{elapsed.Seconds:D2}";
                    }
                }

                if (DotEqLive != null && DotEqLive.Fill != EqPlayingBrush)
                {
                    DotEqLive.Fill = EqPlayingBrush;
                    TxtEqPlayingStatus.Text = "REPRODUCIENDO";
                    TxtEqPlayingStatus.Foreground = EqPlayingBrush;
                }
            }
            else
            {
                // Distinguir "conectando" de "en pausa" según el estado real del reproductor
                var state = _radioMediaPlayer?.State;
                string label = state == VLCState.Opening || state == VLCState.Buffering ? "CONECTANDO" : "EN PAUSA";
                if (DotEqLive != null && (DotEqLive.Fill != EqPausedBrush || TxtEqPlayingStatus.Text != label))
                {
                    DotEqLive.Fill = EqPausedBrush;
                    TxtEqPlayingStatus.Text = label;
                    TxtEqPlayingStatus.Foreground = EqPausedBrush;
                }
            }
        }

        private void BtnOpenRadioMode_Click(object sender, RoutedEventArgs e)
        {
            OpenRadioMode();
        }

        private void BtnBackToTvFromRadio_Click(object sender, RoutedEventArgs e)
        {
            CloseRadioMode();
        }

        private async void OpenRadioMode()
        {
            try
            {
                if (_isRadioModeActive) return;
                if (_isVideoModeActive) CloseVideoMode(returnToTv: false);
                if (_isMusicModeActive) CloseMusicMode(returnToTv: false);
                _isRadioModeActive = true;

                // 1. Detener OSD y remover temporalmente el contenido de MainPlayer para que LibVLC destruya/oculte su ForegroundWindow
                _osdTimer.Stop();
                OsdBannerBorder.Visibility = Visibility.Collapsed;
                QuickChannelDrawer.Visibility = Visibility.Collapsed;

                if (_savedPlayerOverlayContent == null && MainPlayer != null && MainPlayer.Content != null)
                {
                    _savedPlayerOverlayContent = MainPlayer.Content;
                    MainPlayer.Content = null;
                }

                // Ocultar y neutralizar de forma garantizada cualquier ventana nativa flotante de LibVLC (Airspace fix)
                SetVlcOverlayVisible(false);

                if (MainPlayer != null) MainPlayer.Visibility = Visibility.Collapsed;
                if (PlayerBorder != null) PlayerBorder.Visibility = Visibility.Collapsed;
                if (_mediaPlayer != null && _mediaPlayer.Hwnd != IntPtr.Zero)
                {
                    try
                    {
                        ShowWindow(_mediaPlayer.Hwnd, SW_HIDE);
                        EnableWindow(_mediaPlayer.Hwnd, false);
                    }
                    catch { }
                }
                EpgMasterLayer.Visibility = Visibility.Collapsed;
                RadioMasterLayer.Visibility = Visibility.Visible;

                // 2. Iniciar temporizador del visualizador montaña
                _visualizerTimer.Start();

                // 3. Parar la TV en background (no bloquear la UI)
                StopTvInBackground();

                // 4. Cargar emisoras
                if (_allRadioStations.Count == 0)
                {
                    // No hay emisoras pre-cargadas: cargar desde cero
                    TxtRadioStatusLabel.Text = "Cargando emisoras...";
                    await Dispatcher.InvokeAsync(() => { }, System.Windows.Threading.DispatcherPriority.Render);
                    await LoadRadioStationsAsync();
                }
                else if (_filteredRadioStations.Count == 0)
                {
                    // Emisoras pre-cargadas pero filtros no construidos (primera entrada): construir filtros y renderizar
                    BuildRadioCountryAndGenreFilters();
                    ApplyRadioFilters();
                    if (_filteredRadioStations.Count > 0)
                    {
                        SelectAndTuneRadioStation(_filteredRadioStations[0], immediate: true);
                    }
                }
                else if (_currentRadioStation != null)
                {
                    // Re-entrada: ya todo está listo, solo sintonizar la emisora actual
                    SelectAndTuneRadioStation(_currentRadioStation, immediate: true);
                }

                // Asegurar que el overlay permanezca oculto y enfocar la lista para navegación inmediata
                _ = Dispatcher.InvokeAsync(() =>
                {
                    SetVlcOverlayVisible(false);
                    LstRadioStations?.Focus();
                }, System.Windows.Threading.DispatcherPriority.Loaded);
            }
            catch (Exception ex)
            {
                App.LogCrash("OpenRadioMode", ex);
            }
        }

        private void CloseRadioMode(bool returnToTv = true)
        {
            if (!_isRadioModeActive) return;
            _isRadioModeActive = false;

            // 1. Parar radio, temporizadores y cancelaciones pendientes
            _radioDebounceTimer.Stop();
            _radioPlaybackCts?.Cancel();
            try { _radioMediaPlayer?.Stop(); } catch { }
            _isRadioPlaying = false;
            _visualizerTimer.Stop();

            // Resetear barras a 4px
            for (int i = 0; i < _eqBars.Length; i++)
            {
                if (_eqBars[i] != null) _eqBars[i].Height = 4;
            }

            // 2. Ocultar radio y restaurar TV solo si se solicita volver a TV
            RadioMasterLayer.Visibility = Visibility.Collapsed;

            if (returnToTv)
            {
                if (PlayerBorder != null) PlayerBorder.Visibility = Visibility.Visible;
                if (MainPlayer != null)
                {
                    if (_savedPlayerOverlayContent != null)
                    {
                        MainPlayer.Content = _savedPlayerOverlayContent;
                        _savedPlayerOverlayContent = null;
                    }
                    MainPlayer.Visibility = Visibility.Visible;
                }
                if (_mediaPlayer != null && _mediaPlayer.Hwnd != IntPtr.Zero)
                {
                    try
                    {
                        ShowWindow(_mediaPlayer.Hwnd, SW_SHOW);
                        EnableWindow(_mediaPlayer.Hwnd, true);
                    }
                    catch { }
                }
                SetVlcOverlayVisible(true);
                EpgMasterLayer.Visibility = Visibility.Visible;
                ApplyViewMode();

                // 3. Reanudar canal de televisión seleccionado
                if (_tunedChannel != null)
                {
                    PlayStream(_tunedChannel.StreamUrl, _tunedChannel.HttpReferrer, _tunedChannel.HttpUserAgent);
                }
            }
        }

        private async Task LoadRadioStationsAsync()
        {
            int loadId = ++_radioLoadId;
            try
            {
                var activePl = _radioPlaylistManager.GetActivePlaylist();
                string? path = activePl?.PathOrUrl;
                var stations = await _radioService.LoadRadioStationsAsync(path);
                if (loadId != _radioLoadId) return;
                _allRadioStations = stations;

                BuildRadioCountryAndGenreFilters();
                ApplyRadioFilters();

                // Sintonizar automáticamente la primera emisora (salvo que ya se haya salido de la radio)
                if (_isRadioModeActive && _filteredRadioStations.Count > 0)
                {
                    SelectAndTuneRadioStation(_filteredRadioStations[0], immediate: true);
                }
            }
            catch (Exception ex)
            {
                App.LogCrash("LoadRadioStationsAsync", ex);
            }
        }

        private void BuildRadioCountryAndGenreFilters()
        {
            // Países
            CmbRadioCountries.Items.Clear();
            CmbRadioCountries.Items.Add("🌎 Todos los Países");

            var countries = _allRadioStations
                .Select(s => s.Country)
                .Where(c => !string.IsNullOrWhiteSpace(c))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .OrderBy(c => c)
                .ToList();

            var dom = countries.FirstOrDefault(c => c.Contains("Dominic", StringComparison.OrdinalIgnoreCase));
            if (dom != null)
            {
                countries.Remove(dom);
                countries.Insert(0, dom);
            }

            foreach (var c in countries)
            {
                string flag = c.Contains("Dominic") ? "🇩🇴" : "🌐";
                CmbRadioCountries.Items.Add($"{flag} {c}");
            }
            CmbRadioCountries.SelectedIndex = 0;

            // Géneros
            CmbRadioGenres.Items.Clear();
            CmbRadioGenres.Items.Add("🎵 Todos los Géneros");

            var genres = _allRadioStations
                .Select(s => s.Genre)
                .Where(g => !string.IsNullOrWhiteSpace(g))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .OrderBy(g => g)
                .ToList();

            foreach (var g in genres)
            {
                CmbRadioGenres.Items.Add(g);
            }
            CmbRadioGenres.SelectedIndex = 0;
        }

        private void BtnRadioFilters_Click(object sender, RoutedEventArgs e)
        {
            RadioFiltersPopup.IsOpen = true;
        }

        private void CmbRadioCountries_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            ApplyRadioFilters();
        }

        private void CmbRadioGenres_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            ApplyRadioFilters();
        }

        private void TxtRadioSearch_TextChanged(object sender, TextChangedEventArgs e)
        {
            BtnClearRadioSearch.Visibility = string.IsNullOrEmpty(TxtRadioSearch.Text) ? Visibility.Collapsed : Visibility.Visible;
            ApplyRadioFilters();
        }

        private void BtnClearRadioSearch_Click(object sender, RoutedEventArgs e)
        {
            TxtRadioSearch.Text = string.Empty;
        }

        private void ApplyRadioFilters()
        {
            var query = TxtRadioSearch.Text?.Trim() ?? string.Empty;
            string selCountry = CmbRadioCountries.SelectedItem?.ToString() ?? string.Empty;
            string selGenre = CmbRadioGenres.SelectedItem?.ToString() ?? string.Empty;

            var result = _allRadioStations.AsEnumerable();

            if (!string.IsNullOrWhiteSpace(selCountry) && !selCountry.Contains("Todos"))
            {
                string cleanCountry = selCountry.Replace("🇩🇴", "").Replace("🌐", "").Trim();
                result = result.Where(s => s.Country.Contains(cleanCountry, StringComparison.OrdinalIgnoreCase));
            }

            if (!string.IsNullOrWhiteSpace(selGenre) && !selGenre.Contains("Todos"))
            {
                result = result.Where(s => s.Genre.Equals(selGenre, StringComparison.OrdinalIgnoreCase));
            }

            if (!string.IsNullOrWhiteSpace(query))
            {
                // Sin distinguir tildes; todas las palabras ("cristiana 90" encuentra emisoras cristianas del 90.x)
                var words = PlayerTvPC.Services.Common.TextSearch.Words(query);
                result = result.Where(s => PlayerTvPC.Services.Common.TextSearch.Matches(words, s.Name, s.Genre, s.Dial, s.Country));
            }

            _filteredRadioStations = result.ToList();
            TxtRadioStationsCount.Text = $"{_filteredRadioStations.Count} emisoras";

            // El botón avisa de cuántos filtros hay activos, porque ya no se ven en la barra
            int activeFilters = (CmbRadioCountries.SelectedIndex > 0 ? 1 : 0) + (CmbRadioGenres.SelectedIndex > 0 ? 1 : 0);
            TxtRadioFiltersLabel.Text = activeFilters > 0 ? $"🌎 Filtros ({activeFilters}) ▾" : "🌎 Filtros ▾";

            RenderRadioStationsList();
        }

        private void RenderRadioStationsList()
        {
            if (LstRadioStations == null || _filteredRadioStations == null) return;

            _suppressRadioSelectionChanged = true;
            try
            {
                // Solo reasignar si la fuente realmente cambió (evitar destruir/recrear contenedores)
                if (LstRadioStations.ItemsSource != _filteredRadioStations)
                {
                    LstRadioStations.ItemsSource = _filteredRadioStations;
                }

                if (_currentRadioStation != null && _filteredRadioStations.Contains(_currentRadioStation))
                {
                    LstRadioStations.SelectedItem = _currentRadioStation;
                    try { LstRadioStations.ScrollIntoView(_currentRadioStation); } catch { }
                }
            }
            finally
            {
                _suppressRadioSelectionChanged = false;
            }
        }

        private static readonly ConcurrentDictionary<string, BitmapSource> _radioLogoCache = new();
        private static readonly HttpClient _radioLogoHttpClient = new(new SocketsHttpHandler
        {
            PooledConnectionLifetime = TimeSpan.FromMinutes(5),
            AutomaticDecompression = System.Net.DecompressionMethods.All
        })
        {
            Timeout = TimeSpan.FromSeconds(6),
            DefaultRequestHeaders = { { "User-Agent", "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/120.0.0.0 Safari/537.36" } }
        };

        private bool _suppressRadioSelectionChanged;

        private void RadioStationCard_MouseClick(object sender, MouseButtonEventArgs e)
        {
            try
            {
                RadioStation? station = null;
                if (sender is FrameworkElement fe && fe.DataContext is RadioStation s1)
                {
                    station = s1;
                }
                else if (e.OriginalSource is FrameworkElement orig)
                {
                    station = orig.DataContext as RadioStation;
                    if (station == null)
                    {
                        var parentFe = FindVisualParent<FrameworkElement>(orig);
                        station = parentFe?.DataContext as RadioStation;
                    }
                }

                if (station != null)
                {
                    SelectAndTuneRadioStation(station, immediate: true, scrollIntoView: false);
                    LstRadioStations?.Focus();
                    e.Handled = true;
                }
            }
            catch (Exception ex)
            {
                App.LogCrash("RadioStationCard_MouseClick", ex);
            }
        }

        private void LstRadioStations_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            // Evitar re-entrancia: SelectAndTuneRadioStation establece SelectedItem internamente
            if (_suppressRadioSelectionChanged) return;

            if (LstRadioStations?.SelectedItem is RadioStation station && station != _currentRadioStation)
            {
                SelectAndTuneRadioStation(station, immediate: true, scrollIntoView: false);
            }
        }

        private void TuneRadioStation(RadioStation station)
        {
            SelectAndTuneRadioStation(station, immediate: true, scrollIntoView: true);
        }

        private void RadioDebounceTimer_Tick(object? sender, EventArgs e)
        {
            _radioDebounceTimer.Stop();
            if (_pendingRadioStation != null)
            {
                ExecuteTuneRadioStation(_pendingRadioStation);
            }
        }

        private void LoadStationLogoAsync(string? logoUrl)
        {
            if (string.IsNullOrWhiteSpace(logoUrl))
            {
                ImgRadioBigLogo.Source = null;
                if (ImgRadioBigLogoBg != null) ImgRadioBigLogoBg.Source = null;
                if (TxtRadioBigLogoFallback != null) TxtRadioBigLogoFallback.Visibility = Visibility.Visible;
                return;
            }

            // Si ya está en caché de memoria, asignarlo instantáneamente (0 ms)
            if (_radioLogoCache.TryGetValue(logoUrl, out var cached))
            {
                ImgRadioBigLogo.Source = cached;
                if (ImgRadioBigLogoBg != null) ImgRadioBigLogoBg.Source = cached;
                if (TxtRadioBigLogoFallback != null) TxtRadioBigLogoFallback.Visibility = Visibility.Collapsed;
                return;
            }

            var stationUrl = logoUrl;
            Task.Run(async () =>
            {
                BitmapSource? finalBmp = null;

                // 1. Descarga con HttpClient y User-Agent de navegador para evitar errores 403 Forbidden
                try
                {
                    var data = await _radioLogoHttpClient.GetByteArrayAsync(stationUrl);
                    if (data != null && data.Length > 0)
                    {
                        using var ms = new MemoryStream(data);
                        var bmp = new BitmapImage();
                        bmp.BeginInit();
                        bmp.StreamSource = ms;
                        bmp.CacheOption = BitmapCacheOption.OnLoad;
                        bmp.CreateOptions = BitmapCreateOptions.IgnoreColorProfile;
                        bmp.EndInit();
                        bmp.Freeze();
                        finalBmp = bmp;
                    }
                }
                catch { }

                // 2. Fallback a descarga nativa WPF en segundo plano si HttpClient no pudo resolver
                if (finalBmp == null)
                {
                    try
                    {
                        var bmp = new BitmapImage();
                        bmp.BeginInit();
                        bmp.UriSource = new Uri(stationUrl);
                        bmp.CacheOption = BitmapCacheOption.OnLoad;
                        bmp.CreateOptions = BitmapCreateOptions.IgnoreColorProfile;
                        bmp.EndInit();
                        bmp.Freeze();
                        finalBmp = bmp;
                    }
                    catch { }
                }

                if (finalBmp != null)
                {
                    finalBmp = Common.ChannelLogo.PrepareLogo(finalBmp);
                }

                if (finalBmp != null)
                {
                    _radioLogoCache[stationUrl] = finalBmp;
                }

                _ = Dispatcher.InvokeAsync(() =>
                {
                    if (_currentRadioStation?.LogoUrl == stationUrl)
                    {
                        if (finalBmp != null)
                        {
                            ImgRadioBigLogo.Source = finalBmp;
                            if (ImgRadioBigLogoBg != null) ImgRadioBigLogoBg.Source = finalBmp;
                            if (TxtRadioBigLogoFallback != null) TxtRadioBigLogoFallback.Visibility = Visibility.Collapsed;
                        }
                        else
                        {
                            try
                            {
                                var fallbackBmp = new BitmapImage(new Uri(stationUrl));
                                ImgRadioBigLogo.Source = fallbackBmp;
                                if (ImgRadioBigLogoBg != null) ImgRadioBigLogoBg.Source = fallbackBmp;
                                if (TxtRadioBigLogoFallback != null) TxtRadioBigLogoFallback.Visibility = Visibility.Collapsed;
                            }
                            catch
                            {
                                ImgRadioBigLogo.Source = null;
                                if (ImgRadioBigLogoBg != null) ImgRadioBigLogoBg.Source = null;
                                if (TxtRadioBigLogoFallback != null) TxtRadioBigLogoFallback.Visibility = Visibility.Visible;
                            }
                        }
                    }
                });
            });
        }

        private void SelectAndTuneRadioStation(RadioStation station, bool immediate, bool scrollIntoView = false)
        {
            if (station == null) return;
            Mouse.Capture(null);

            // 1. Actualización visual reactiva instantánea
            if (_currentRadioStation != null && _currentRadioStation != station)
            {
                _currentRadioStation.IsTuned = false;
            }
            _currentRadioStation = station;
            _currentRadioStation.IsTuned = true;

            int idx = _filteredRadioStations.IndexOf(station);
            if (LstRadioStations != null)
            {
                _suppressRadioSelectionChanged = true;
                try
                {
                    if (LstRadioStations.SelectedItem != station)
                    {
                        LstRadioStations.SelectedItem = station;
                    }
                    if (idx >= 0 && LstRadioStations.SelectedIndex != idx)
                    {
                        LstRadioStations.SelectedIndex = idx;
                    }
                }
                finally
                {
                    _suppressRadioSelectionChanged = false;
                }
            }
            if (scrollIntoView)
            {
                try { LstRadioStations?.ScrollIntoView(station); } catch { }
            }

            TxtRadioCurrentName.Text = station.Name;
            TxtRadioCurrentDial.Text = !string.IsNullOrEmpty(station.Dial) ? station.Dial : "FM / STREAM";
            TxtRadioCurrentCountry.Text = station.Country;
            TxtRadioCurrentGenre.Text = $"Género: {station.Genre}";
            TxtRadioTrackMetadata.Text = "Conectando con la señal en directo...";
            TxtRadioStatusLabel.Text = "Sintonizando...";
            SetRadioSignal(RadioSignal.Connecting);

            // Cargar logo de forma asíncrona garantizada y eliminando bordes negros
            LoadStationLogoAsync(station.LogoUrl);

            _pendingRadioStation = station;

            if (immediate)
            {
                _radioDebounceTimer.Stop();
                ExecuteTuneRadioStation(station);
            }
            else
            {
                // Reiniciar debounce para no saturar LibVLC con pulsaciones rápidas de teclado
                _radioDebounceTimer.Stop();
                _radioDebounceTimer.Start();
            }
        }

        private void ExecuteTuneRadioStation(RadioStation station)
        {
            if (station == null || string.IsNullOrWhiteSpace(station.StreamUrl)) return;
            if (_libVLC == null || _radioMediaPlayer == null) return;

            // Si ya está reproduciendo la misma señal, no reiniciar innecesariamente
            if (_activeRadioStreamUrl == station.StreamUrl &&
                (_radioMediaPlayer.IsPlaying ||
                 _radioMediaPlayer.State == VLCState.Opening ||
                 _radioMediaPlayer.State == VLCState.Buffering))
            {
                return;
            }

            _activeRadioStreamUrl = station.StreamUrl;

            // Cancelar solicitudes previas en segundo plano
            _radioPlaybackCts?.Cancel();
            _radioPlaybackCts?.Dispose();
            _radioPlaybackCts = new CancellationTokenSource();
            var token = _radioPlaybackCts.Token;

            Task.Run(async () =>
            {
                try
                {
                    await _radioPlaybackLock.WaitAsync(token);
                    try
                    {
                        if (token.IsCancellationRequested || _libVLC == null || _radioMediaPlayer == null) return;

                        // Detener cualquier reproducción previa o socket colgado
                        try { _radioMediaPlayer.Stop(); } catch { }

                        var newMedia = new Media(_libVLC, station.StreamUrl, FromType.FromLocation);
                        // User-Agent obligatorio para servidores Zeno.fm / Shoutcast / Icecast (evita 401 Unauthorized)
                        newMedia.AddOption(":http-user-agent=Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/120.0.0.0 Safari/537.36");
                        // Timeouts cortos para señales caídas (evita que LibVLC se quede congelado 30 segundos)
                        newMedia.AddOption(":ipv4-timeout=2500");
                        newMedia.AddOption(":tcp-timeout=2500");
                        newMedia.AddOption(":http-timeout=2500");
                        newMedia.AddOption(":network-caching=1200");
                        newMedia.AddOption(":live-caching=800");
                        newMedia.AddOption(":no-video");

                        newMedia.MetaChanged += (s, ev) =>
                        {
                            Dispatcher.InvokeAsync(() =>
                            {
                                try
                                {
                                    var nowPlaying = newMedia.Meta(MetadataType.NowPlaying);
                                    var title = newMedia.Meta(MetadataType.Title);
                                    var artist = newMedia.Meta(MetadataType.Artist);

                                    if (IsUsefulRadioMetadata(nowPlaying))
                                    {
                                        TxtRadioTrackMetadata.Text = nowPlaying;
                                    }
                                    else if (IsUsefulRadioMetadata(artist) && IsUsefulRadioMetadata(title))
                                    {
                                        TxtRadioTrackMetadata.Text = $"{artist} — {title}";
                                    }
                                    else if (IsUsefulRadioMetadata(title))
                                    {
                                        TxtRadioTrackMetadata.Text = title;
                                    }
                                }
                                catch { }
                            });
                        };

                        var oldMedia = _activeRadioMedia;
                        _activeRadioMedia = newMedia;

                        EnsureRadioEqualizer();
                        _radioMediaPlayer.Mute = false;
                        _radioMediaPlayer.Volume = Math.Clamp((int)Math.Round(_radioVolume * 1.25), 0, 150);
                        // Aún no hay audio: el evento Playing confirmará la conexión
                        _isRadioPlaying = false;
                        _radioStreamStartTime = null;
                        _radioMediaPlayer.Play(newMedia);

                        _ = Dispatcher.InvokeAsync(() =>
                        {
                            TxtRadioPlayPauseIcon.Text = "⏸";
                            TxtRadioStatusLabel.Text = "Conectando...";
                            if (_radioSignal != RadioSignal.Online) SetRadioSignal(RadioSignal.Connecting);
                            if (TxtEqTotalTime != null)
                            {
                                TxtEqTotalTime.Text = !string.IsNullOrWhiteSpace(station.Dial) ? station.Dial : "EN VIVO";
                            }
                        });

                        // Si la emisora no responde en 12 s, decirlo en lugar de quedarse "conectando" indefinidamente
                        _ = Task.Run(async () =>
                        {
                            await Task.Delay(12000);
                            _ = Dispatcher.InvokeAsync(() =>
                            {
                                if (_activeRadioMedia == newMedia && !_isRadioPlaying && _radioMediaPlayer?.State != VLCState.Paused)
                                {
                                    TxtRadioStatusLabel.Text = "Sin respuesta";
                                    SetRadioSignal(RadioSignal.Offline);
                                    TxtRadioTrackMetadata.Text = "La emisora no responde. Prueba otra o pulsa ▶ para reintentar.";
                                    TxtRadioPlayPauseIcon.Text = "▶";
                                    _activeRadioStreamUrl = null;
                                }
                            });
                        });

                        // Liberación segura y diferida del media anterior (evita que LibVLC falle de forma nativa)
                        if (oldMedia != null)
                        {
                            _ = Task.Run(async () =>
                            {
                                await Task.Delay(2000);
                                try { oldMedia.Dispose(); } catch { }
                            });
                        }
                    }
                    finally
                    {
                        _radioPlaybackLock.Release();
                    }
                }
                catch (OperationCanceledException)
                {
                    // Cancelado limpiamente por nueva emisora elegida
                }
                catch (Exception ex)
                {
                    App.LogCrash("ExecuteTuneRadioStation", ex);
                }
            }, token);
        }

        private void SelectPreviousRadioStation(bool immediate = false)
        {
            if (_filteredRadioStations.Count == 0 || LstRadioStations == null) return;
            Mouse.Capture(null);
            int curIdx = -1;
            if (_currentRadioStation != null)
            {
                curIdx = _filteredRadioStations.FindIndex(s => s.StreamUrl == _currentRadioStation.StreamUrl);
                if (curIdx < 0) curIdx = _filteredRadioStations.FindIndex(s => s.Id == _currentRadioStation.Id);
            }
            if (curIdx < 0)
            {
                curIdx = LstRadioStations.SelectedIndex;
            }
            int prevIdx = (curIdx <= 0) ? _filteredRadioStations.Count - 1 : curIdx - 1;
            var prevStation = _filteredRadioStations[prevIdx];
            LstRadioStations.SelectedIndex = prevIdx;
            try { LstRadioStations.ScrollIntoView(prevStation); } catch { }
            SelectAndTuneRadioStation(prevStation, immediate, scrollIntoView: true);
            LstRadioStations.Focus();
        }

        private void SelectNextRadioStation(bool immediate = false)
        {
            if (_filteredRadioStations.Count == 0 || LstRadioStations == null) return;
            Mouse.Capture(null);
            int curIdx = -1;
            if (_currentRadioStation != null)
            {
                curIdx = _filteredRadioStations.FindIndex(s => s.StreamUrl == _currentRadioStation.StreamUrl);
                if (curIdx < 0) curIdx = _filteredRadioStations.FindIndex(s => s.Id == _currentRadioStation.Id);
            }
            if (curIdx < 0)
            {
                curIdx = LstRadioStations.SelectedIndex;
            }
            int nextIdx = (curIdx >= _filteredRadioStations.Count - 1) ? 0 : curIdx + 1;
            var nextStation = _filteredRadioStations[nextIdx];
            LstRadioStations.SelectedIndex = nextIdx;
            try { LstRadioStations.ScrollIntoView(nextStation); } catch { }
            SelectAndTuneRadioStation(nextStation, immediate, scrollIntoView: true);
            LstRadioStations.Focus();
        }

        private void SelectPreviousPageRadioStation(bool immediate = false)
        {
            if (_filteredRadioStations.Count == 0 || LstRadioStations == null) return;
            Mouse.Capture(null);
            int curIdx = LstRadioStations.SelectedIndex;
            if (curIdx < 0) curIdx = 0;
            int prevIdx = Math.Max(0, curIdx - 10);
            var prevStation = _filteredRadioStations[prevIdx];
            LstRadioStations.SelectedIndex = prevIdx;
            try { LstRadioStations.ScrollIntoView(prevStation); } catch { }
            SelectAndTuneRadioStation(prevStation, immediate, scrollIntoView: true);
            LstRadioStations.Focus();
        }

        private void SelectNextPageRadioStation(bool immediate = false)
        {
            if (_filteredRadioStations.Count == 0 || LstRadioStations == null) return;
            Mouse.Capture(null);
            int curIdx = LstRadioStations.SelectedIndex;
            if (curIdx < 0) curIdx = 0;
            int nextIdx = Math.Min(_filteredRadioStations.Count - 1, curIdx + 10);
            var nextStation = _filteredRadioStations[nextIdx];
            LstRadioStations.SelectedIndex = nextIdx;
            try { LstRadioStations.ScrollIntoView(nextStation); } catch { }
            SelectAndTuneRadioStation(nextStation, immediate, scrollIntoView: true);
            LstRadioStations.Focus();
        }

        private void BtnRadioPrevStation_Click(object sender, RoutedEventArgs e)
        {
            SelectPreviousRadioStation(immediate: true);
        }

        private void BtnRadioNextStation_Click(object sender, RoutedEventArgs e)
        {
            SelectNextRadioStation(immediate: true);
        }

        private void LstRadioStations_PreviewMouseWheel(object sender, MouseWheelEventArgs e)
        {
            if (LstRadioStations == null) return;
            var sv = FindVisualChild<ScrollViewer>(LstRadioStations);
            if (sv != null)
            {
                if (e.Delta > 0)
                {
                    // Rueda arriba -> retroceder / subir en la lista (descendente hacia el dial menor)
                    sv.ScrollToVerticalOffset(Math.Max(0, sv.VerticalOffset - 3));
                }
                else if (e.Delta < 0)
                {
                    // Rueda abajo -> avanzar / bajar en la lista (ascendente hacia el dial mayor)
                    sv.ScrollToVerticalOffset(Math.Min(sv.ScrollableHeight, sv.VerticalOffset + 3));
                }
                e.Handled = true;
            }
        }

        private void RadioPlayer_MouseWheel(object sender, MouseWheelEventArgs e)
        {
            if (e.Delta > 0)
            {
                // Rueda hacia arriba sobre el reproductor -> Emisora anterior
                SelectPreviousRadioStation(immediate: true);
                e.Handled = true;
            }
            else if (e.Delta < 0)
            {
                // Rueda hacia abajo sobre el reproductor -> Emisora siguiente
                SelectNextRadioStation(immediate: true);
                e.Handled = true;
            }
        }

        private static T? FindVisualChild<T>(DependencyObject parent) where T : DependencyObject
        {
            if (parent == null) return null;
            int count = VisualTreeHelper.GetChildrenCount(parent);
            for (int i = 0; i < count; i++)
            {
                var child = VisualTreeHelper.GetChild(parent, i);
                if (child is T typedChild) return typedChild;
                var descendant = FindVisualChild<T>(child);
                if (descendant != null) return descendant;
            }
            return null;
        }

        private static T? FindVisualParent<T>(DependencyObject? child) where T : DependencyObject
        {
            while (child != null)
            {
                if (child is T typedParent) return typedParent;
                child = VisualTreeHelper.GetParent(child);
            }
            return null;
        }

        private void BtnRadioPlayPause_Click(object sender, RoutedEventArgs e)
        {
            ToggleRadioPlayPause();
        }

        private void ToggleRadioPlayPause()
        {
            if (_radioMediaPlayer == null) return;

            if (_isRadioPlaying)
            {
                _radioMediaPlayer.Pause();
                _isRadioPlaying = false;
                TxtRadioPlayPauseIcon.Text = "▶";
                TxtRadioStatusLabel.Text = "En pausa";
                SetRadioSignal(RadioSignal.Paused);
            }
            else
            {
                if (_radioMediaPlayer.State == VLCState.Paused)
                {
                    _radioMediaPlayer.Play();
                }
                else if (_currentRadioStation != null)
                {
                    SelectAndTuneRadioStation(_currentRadioStation, immediate: true);
                }
                // El estado "en directo" lo pondrá el evento Playing cuando vuelva el audio
                TxtRadioPlayPauseIcon.Text = "⏸";
                TxtRadioStatusLabel.Text = "Conectando...";
                SetRadioSignal(RadioSignal.Connecting);
            }
        }

        private void BtnRadioMute_Click(object sender, RoutedEventArgs e)
        {
            ToggleRadioMute();
        }

        private void ToggleRadioMute()
        {
            if (_radioMediaPlayer == null) return;
            _radioMediaPlayer.Mute = !_radioMediaPlayer.Mute;
            BtnRadioMute.Content = _radioMediaPlayer.Mute ? "🔇" : "🔊";
        }

        private void SliderRadioVolume_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
        {
            _radioVolume = (int)e.NewValue;
            if (TxtRadioVolumePercent != null)
                TxtRadioVolumePercent.Text = $"{_radioVolume}%";

            if (_radioMediaPlayer != null)
            {
                _radioMediaPlayer.Volume = Math.Clamp((int)Math.Round(_radioVolume * 1.25), 0, 150);
            }
        }

        private void BtnOpenRadioPlaylistsModal_Click(object sender, RoutedEventArgs e)
        {
            TxtRadioModalListName.Text = "";
            TxtRadioModalListPath.Text = "";
            RbRadioSourceLocal.IsChecked = true;
            RenderSavedRadioPlaylists();
            RadioPlaylistModalGrid.Visibility = Visibility.Visible;
        }

        private void BtnCloseRadioPlaylistModal_Click(object sender, RoutedEventArgs e)
        {
            RadioPlaylistModalGrid.Visibility = Visibility.Collapsed;
        }

        private void RbRadioSource_Changed(object sender, RoutedEventArgs e)
        {
            if (BtnBrowseRadioLocalFile != null)
            {
                BtnBrowseRadioLocalFile.IsEnabled = (RbRadioSourceLocal.IsChecked == true);
            }
        }

        private void BtnBrowseRadioLocalFile_Click(object sender, RoutedEventArgs e)
        {
            var dialog = new Microsoft.Win32.OpenFileDialog
            {
                Title = "Seleccionar lista de radio M3U",
                Filter = "Listas de Radio (*.m3u;*.m3u8)|*.m3u;*.m3u8|Todos los archivos (*.*)|*.*"
            };

            if (dialog.ShowDialog() == true)
            {
                TxtRadioModalListPath.Text = dialog.FileName;
                if (string.IsNullOrWhiteSpace(TxtRadioModalListName.Text))
                {
                    TxtRadioModalListName.Text = System.IO.Path.GetFileNameWithoutExtension(dialog.FileName);
                }
            }
        }

        private async void BtnSaveAndLoadRadioPlaylist_Click(object sender, RoutedEventArgs e)
        {
            string name = TxtRadioModalListName.Text.Trim();
            string path = TxtRadioModalListPath.Text.Trim();

            if (string.IsNullOrWhiteSpace(name) || string.IsNullOrWhiteSpace(path))
            {
                MessageBox.Show("Por favor ingresa un nombre y una ruta o URL para la lista de radio.", "Campo requerido", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            bool isLocal = (RbRadioSourceLocal.IsChecked == true);
            var newPl = new PlaylistInfo
            {
                Name = name,
                PathOrUrl = path,
                IsLocal = isLocal,
                IsActive = true
            };

            _radioPlaylistManager.Add(newPl);
            _radioPlaylistManager.SetActive(newPl.Id);

            RadioPlaylistModalGrid.Visibility = Visibility.Collapsed;

            await LoadRadioStationsAsync();
        }

        private void RenderSavedRadioPlaylists()
        {
            SavedRadioPlaylistsStack.Children.Clear();

            foreach (var pl in _radioPlaylistManager.Playlists)
            {
                var card = new Border
                {
                    Background = pl.IsActive ? CreateFrozenBrush(255, 14, 46, 77) : CreateFrozenBrush(255, 15, 23, 42),
                    BorderBrush = pl.IsActive ? CreateFrozenBrush(255, 0, 229, 255) : CreateFrozenBrush(255, 30, 41, 59),
                    BorderThickness = new Thickness(1),
                    CornerRadius = new CornerRadius(8),
                    Margin = new Thickness(0, 0, 0, 8),
                    Padding = new Thickness(12, 8, 12, 8)
                };

                var grid = new Grid();
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

                var infoStack = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
                var titleStack = new StackPanel { Orientation = Orientation.Horizontal };
                titleStack.Children.Add(new TextBlock
                {
                    Text = pl.Name,
                    Foreground = Brushes.White,
                    FontWeight = FontWeights.Bold,
                    FontSize = 13
                });

                if (pl.IsActive)
                {
                    var activeBadge = new Border
                    {
                        Background = CreateFrozenBrush(255, 0, 229, 255),
                        CornerRadius = new CornerRadius(3),
                        Padding = new Thickness(6, 1, 6, 1),
                        Margin = new Thickness(8, 0, 0, 0)
                    };
                    activeBadge.Child = new TextBlock { Text = "ACTIVA", Foreground = Brushes.Black, FontSize = 9, FontWeight = FontWeights.ExtraBold };
                    titleStack.Children.Add(activeBadge);
                }
                infoStack.Children.Add(titleStack);

                infoStack.Children.Add(new TextBlock
                {
                    Text = pl.PathOrUrl,
                    Foreground = CreateFrozenBrush(140, 255, 255, 255),
                    FontSize = 11,
                    TextTrimming = TextTrimming.CharacterEllipsis,
                    Margin = new Thickness(0, 2, 0, 0)
                });

                Grid.SetColumn(infoStack, 0);
                grid.Children.Add(infoStack);

                var btnStack = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
                if (!pl.IsActive)
                {
                    var btnActivate = new Button
                    {
                        Content = "Sintonizar",
                        Padding = new Thickness(10, 4, 10, 4),
                        Margin = new Thickness(0, 0, 8, 0),
                        Background = CreateFrozenBrush(38, 0, 229, 255),
                        BorderBrush = CreateFrozenBrush(255, 0, 229, 255),
                        Foreground = Brushes.White,
                        FontWeight = FontWeights.Bold,
                        FontSize = 11,
                        Cursor = Cursors.Hand
                    };
                    var capturedId = pl.Id;
                    btnActivate.Click += async (s, e) =>
                    {
                        _radioPlaylistManager.SetActive(capturedId);
                        RenderSavedRadioPlaylists();
                        RadioPlaylistModalGrid.Visibility = Visibility.Collapsed;
                        await LoadRadioStationsAsync();
                    };
                    btnStack.Children.Add(btnActivate);
                }

                if (_radioPlaylistManager.Playlists.Count > 1)
                {
                    var btnDelete = new Button
                    {
                        Content = "🗑",
                        Width = 28,
                        Height = 28,
                        Style = (Style)FindResource("CircleBtnStyle"),
                        Foreground = CreateFrozenBrush(255, 255, 23, 68),
                        ToolTip = "Eliminar lista de radio"
                    };
                    var capturedDelId = pl.Id;
                    btnDelete.Click += (s, e) =>
                    {
                        if (MessageBox.Show("¿Deseas eliminar esta lista de radio?", "Confirmar", MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes)
                        {
                            _radioPlaylistManager.Remove(capturedDelId);
                            RenderSavedRadioPlaylists();
                        }
                    };
                    btnStack.Children.Add(btnDelete);
                }

                Grid.SetColumn(btnStack, 1);
                grid.Children.Add(btnStack);

                card.Child = grid;
                SavedRadioPlaylistsStack.Children.Add(card);
            }
        }

        #endregion

        #region MÓDULO DE MÚSICA MP3 ESTILO SPOTIFY

        private DispatcherTimer? _musicSearchDebounceTimer;
        private CancellationTokenSource? _musicSearchCts;

        private void EnsureMusicEqualizer()
        {
            try
            {
                if (_musicMediaPlayer == null) return;
                if (_musicEqualizer == null)
                {
                    _musicEqualizer = new Equalizer();
                }
                // Preamp balanceado (+9.5 dB) para música con gran presencia, bajos definidos y voces naturales
                _musicEqualizer.SetPreamp(9.5f);
                _musicMediaPlayer.SetEqualizer(_musicEqualizer);
            }
            catch (Exception ex)
            {
                App.LogCrash("EnsureMusicEqualizer", ex);
            }
        }

        private void InitMusicModule()
        {
            try
            {
                LoadMusicFavorites();
                _musicSearchDebounceTimer = new DispatcherTimer
                {
                    Interval = TimeSpan.FromMilliseconds(150)
                };
                _musicSearchDebounceTimer.Tick += (s, e) =>
                {
                    _musicSearchDebounceTimer.Stop();
                    ExecuteMusicSearch();
                };

                if (_libVLC != null)
                {
                    _musicMediaPlayer = new MediaPlayer(_libVLC);
                    _musicMediaPlayer.Mute = false;
                    EnsureMusicEqualizer();

                    int initVol = SliderMusicVolume != null ? (int)SliderMusicVolume.Value : 100;
                    _musicMediaPlayer.Volume = Math.Clamp((int)Math.Round(initVol * 1.25), 0, 150);
                    _musicMediaPlayer.Playing += (s, ev) =>
                    {
                        Dispatcher.InvokeAsync(() =>
                        {
                            _isMusicPlaying = true;
                            _musicConsecutiveFailures = 0;
                            if (_currentMusicTrack != null)
                            {
                                _currentMusicTrack.IsActive = true;
                                _currentMusicTrack.IsPlaying = true;
                            }
                            TxtMusicPlayPauseIcon.Text = "⏸";
                            EnsureMusicEqualizer();
                            ReapplyVolumeWhenAudioStarts(_musicMediaPlayer, () => _musicVolume);
                        });
                    };
                    _musicMediaPlayer.EncounteredError += (s, ev) =>
                    {
                        Dispatcher.InvokeAsync(() =>
                        {
                            if (_currentMusicTrack != null)
                            {
                                _currentMusicTrack.IsPlaying = false;
                                TxtPlayerTrackTitle.Text = $"No se pudo reproducir: {_currentMusicTrack.Title}";
                                App.LogInfo("Music", $"Error al reproducir {_currentMusicTrack.FilePath}");
                            }
                            SkipAfterMusicFailure();
                        });
                    };
                    _musicMediaPlayer.Paused += (s, ev) =>
                    {
                        Dispatcher.InvokeAsync(() =>
                        {
                            _isMusicPlaying = false;
                            if (_currentMusicTrack != null)
                            {
                                _currentMusicTrack.IsPlaying = false;
                            }
                            TxtMusicPlayPauseIcon.Text = "▶";
                        });
                    };
                    _musicMediaPlayer.Stopped += (s, ev) =>
                    {
                        Dispatcher.InvokeAsync(() =>
                        {
                            _isMusicPlaying = false;
                            if (_currentMusicTrack != null)
                            {
                                _currentMusicTrack.IsPlaying = false;
                                _currentMusicTrack.IsActive = false;
                            }
                            TxtMusicPlayPauseIcon.Text = "▶";
                        });
                    };
                    _musicMediaPlayer.EndReached += (s, ev) =>
                    {
                        Dispatcher.InvokeAsync(() =>
                        {
                            OnMusicTrackEnded();
                        });
                    };
                    _musicMediaPlayer.TimeChanged += (s, ev) =>
                    {
                        Dispatcher.InvokeAsync(() =>
                        {
                            if (_isMusicSeeking) return;
                            long currentTimeMs = ev.Time;
                            long totalTimeMs = _musicMediaPlayer?.Length ?? 0;
                            if (totalTimeMs > 0)
                            {
                                if (_currentMusicTrack != null && _currentMusicTrack.Duration <= TimeSpan.Zero)
                                {
                                    _currentMusicTrack.Duration = TimeSpan.FromMilliseconds(totalTimeMs);
                                }
                                double ratio = (double)currentTimeMs / totalTimeMs;
                                SliderMusicProgress.Value = Math.Clamp(ratio * SliderMusicProgress.Maximum, 0, SliderMusicProgress.Maximum);
                                TrackMusicPlay(currentTimeMs, totalTimeMs);
                                TxtMusicTimeCurrent.Text = FormatVideoTime(currentTimeMs);
                                TxtMusicTimeTotal.Text = FormatVideoTime(totalTimeMs);
                            }
                        });
                    };
                }
            }
            catch (Exception ex)
            {
                App.LogCrash("InitMusicModule", ex);
            }
        }

        private void BtnOpenMusicMode_Click(object sender, RoutedEventArgs e)
        {
            OpenMusicMode();
        }

        private void BtnBackToTvFromMusic_Click(object sender, RoutedEventArgs e)
        {
            CloseMusicMode();
        }

        private void BtnRadioFromMusic_Click(object sender, RoutedEventArgs e)
        {
            CloseMusicMode(returnToTv: false);
            OpenRadioMode();
        }

        private async void OpenMusicMode()
        {
            try
            {
                if (_isMusicModeActive) return;
                if (_isVideoModeActive) CloseVideoMode(returnToTv: false);
                if (_isRadioModeActive) CloseRadioMode(returnToTv: false);
                _isMusicModeActive = true;

                // 1. Detener OSD y remover temporalmente el contenido de MainPlayer para que LibVLC destruya/oculte su ForegroundWindow
                _osdTimer.Stop();
                OsdBannerBorder.Visibility = Visibility.Collapsed;
                QuickChannelDrawer.Visibility = Visibility.Collapsed;

                if (_savedPlayerOverlayContent == null && MainPlayer != null && MainPlayer.Content != null)
                {
                    _savedPlayerOverlayContent = MainPlayer.Content;
                    MainPlayer.Content = null;
                }

                // Ocultar y neutralizar de forma garantizada cualquier ventana nativa flotante de LibVLC (Airspace fix)
                SetVlcOverlayVisible(false);

                if (MainPlayer != null) MainPlayer.Visibility = Visibility.Collapsed;
                if (PlayerBorder != null) PlayerBorder.Visibility = Visibility.Collapsed;
                if (_mediaPlayer != null && _mediaPlayer.Hwnd != IntPtr.Zero)
                {
                    try
                    {
                        ShowWindow(_mediaPlayer.Hwnd, SW_HIDE);
                        EnableWindow(_mediaPlayer.Hwnd, false);
                    }
                    catch { }
                }

                EpgMasterLayer.Visibility = Visibility.Collapsed;
                RadioMasterLayer.Visibility = Visibility.Collapsed;
                MusicMasterLayer.Visibility = Visibility.Visible;

                // 2. Parar la TV en background
                StopTvInBackground();

                // 3. Cargar biblioteca de forma asíncrona no bloqueante
                if (_allMusicTracks.Count == 0)
                {
                    _ = LoadMusicLibraryAsync();
                }

                _ = Dispatcher.InvokeAsync(() =>
                {
                    SetVlcOverlayVisible(false);
                }, System.Windows.Threading.DispatcherPriority.Loaded);
            }
            catch (Exception ex)
            {
                App.LogCrash("OpenMusicMode", ex);
            }
        }

        private void CloseMusicMode(bool returnToTv = true)
        {
            try
            {
                if (!_isMusicModeActive) return;
                _isMusicModeActive = false;

                // 1. Parar música
                try { _musicMediaPlayer?.Stop(); } catch { }
                _isMusicPlaying = false;
                TxtMusicPlayPauseIcon.Text = "▶";

                // 2. Ocultar música y restaurar TV solo si se solicita volver a TV
                MusicMasterLayer.Visibility = Visibility.Collapsed;

                if (returnToTv)
                {
                    if (PlayerBorder != null) PlayerBorder.Visibility = Visibility.Visible;
                    if (MainPlayer != null)
                    {
                        if (_savedPlayerOverlayContent != null)
                        {
                            MainPlayer.Content = _savedPlayerOverlayContent;
                            _savedPlayerOverlayContent = null;
                        }
                        MainPlayer.Visibility = Visibility.Visible;
                    }
                    if (_mediaPlayer != null && _mediaPlayer.Hwnd != IntPtr.Zero)
                    {
                        try
                        {
                            ShowWindow(_mediaPlayer.Hwnd, SW_SHOW);
                            EnableWindow(_mediaPlayer.Hwnd, true);
                        }
                        catch { }
                    }
                    SetVlcOverlayVisible(true);
                    EpgMasterLayer.Visibility = Visibility.Visible;
                    ApplyViewMode();

                    // 3. Reanudar canal de TV
                    if (_tunedChannel != null)
                    {
                        PlayStream(_tunedChannel.StreamUrl, _tunedChannel.HttpReferrer, _tunedChannel.HttpUserAgent);
                    }
                }
            }
            catch (Exception ex)
            {
                App.LogCrash("CloseMusicMode", ex);
            }
        }

        private async Task LoadMusicLibraryAsync()
        {
            try
            {
                BorderMusicStatus.Visibility = Visibility.Visible;
                TxtMusicStatusPill.Text = "Cargando...";
                await _musicLibraryService.LoadLibraryAsync();
                ApplyLoadedMusicLibrary();
            }
            catch (Exception ex)
            {
                App.LogCrash("LoadMusicLibraryAsync", ex);
                TxtMusicStatusPill.Text = "0 canciones";
            }
        }

        private async Task ScanMusicLibraryAsync(string? folderPath = null)
        {
            try
            {
                BorderMusicStatus.Visibility = Visibility.Visible;
                TxtMusicStatusPill.Text = "Escaneando...";
                var progress = new Progress<string>(msg =>
                {
                    TxtMusicStatusPill.Text = msg;
                });
                await _musicLibraryService.ScanMusicLibraryAsync(folderPath, progress);
                ApplyLoadedMusicLibrary();
            }
            catch (Exception ex)
            {
                App.LogCrash("ScanMusicLibraryAsync", ex);
                TxtMusicStatusPill.Text = "Error escaneando";
            }
        }

        private void BtnSelectMusicDrive_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                var drives = DriveInfo.GetDrives().Where(d => d.IsReady).ToList();
                var menu = new ContextMenu
                {
                    Background = CreateFrozenBrush(255, 12, 16, 26),
                    BorderBrush = CreateFrozenBrush(255, 29, 185, 84),
                    BorderThickness = new Thickness(1),
                    Padding = new Thickness(4)
                };

                var headerItem = new MenuItem
                {
                    Header = "💽 UNIDADES DE DISCO DISPONIBLES",
                    IsEnabled = false,
                    FontWeight = FontWeights.ExtraBold,
                    Foreground = CreateFrozenBrush(255, 29, 185, 84),
                    FontSize = 11,
                    Margin = new Thickness(4, 4, 4, 4)
                };
                menu.Items.Add(headerItem);
                menu.Items.Add(new Separator { Background = CreateFrozenBrush(50, 255, 255, 255) });

                foreach (var d in drives)
                {
                    string label = string.IsNullOrWhiteSpace(d.VolumeLabel) ? "Disco Local" : d.VolumeLabel;
                    double freeGb = d.AvailableFreeSpace / (1024.0 * 1024.0 * 1024.0);
                    double totalGb = d.TotalSize / (1024.0 * 1024.0 * 1024.0);
                    string driveTypeIcon = d.DriveType == DriveType.Removable ? "💾" : "💽";

                    var item = new MenuItem
                    {
                        Header = $"{driveTypeIcon}  {label} ({d.Name.TrimEnd('\\')}) — {freeGb:F0} GB libres / {totalGb:F0} GB",
                        Foreground = Brushes.White,
                        FontWeight = FontWeights.Bold,
                        FontSize = 12,
                        Padding = new Thickness(8, 6, 8, 6),
                        Cursor = Cursors.Hand
                    };

                    string drivePath = d.RootDirectory.FullName;
                    item.Click += async (s, args) =>
                    {
                        await ScanMusicLibraryAsync(drivePath);
                    };
                    menu.Items.Add(item);
                }

                menu.Items.Add(new Separator { Background = CreateFrozenBrush(50, 255, 255, 255) });
                var folderOption = new MenuItem
                {
                    Header = "📁 Seleccionar Carpeta Específica...",
                    Foreground = CreateFrozenBrush(255, 200, 200, 200),
                    FontSize = 11,
                    Padding = new Thickness(8, 5, 8, 5),
                    Cursor = Cursors.Hand
                };
                folderOption.Click += (s, args) => BtnSelectMusicFolder_Click(sender, e);
                menu.Items.Add(folderOption);

                var rescanOption = new MenuItem
                {
                    Header = "🔄 Re-escanear la carpeta actual",
                    Foreground = CreateFrozenBrush(255, 200, 200, 200),
                    FontSize = 11,
                    Padding = new Thickness(8, 5, 8, 5),
                    Cursor = Cursors.Hand
                };
                rescanOption.Click += (s, args) => BtnRescanMusic_Click(sender, e);
                menu.Items.Add(rescanOption);

                menu.PlacementTarget = BtnSelectMusicDrive;
                menu.Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom;
                menu.IsOpen = true;
            }
            catch (Exception ex)
            {
                App.LogCrash("BtnSelectMusicDrive_Click", ex);
            }
        }

        private static ScrollViewer? GetScrollViewer(DependencyObject dep)
        {
            if (dep is ScrollViewer sv) return sv;
            if (VisualTreeHelper.GetChildrenCount(dep) > 0)
            {
                var child = VisualTreeHelper.GetChild(dep, 0);
                if (child is ScrollViewer csv) return csv;
                if (child != null && VisualTreeHelper.GetChildrenCount(child) > 0)
                {
                    if (VisualTreeHelper.GetChild(child, 0) is ScrollViewer ccsv) return ccsv;
                }
            }
            return FindVisualChild<ScrollViewer>(dep);
        }

        private void MusicList_PreviewMouseWheel(object sender, MouseWheelEventArgs e)
        {
            if (sender is DependencyObject d)
            {
                var sv = GetScrollViewer(d);
                if (sv != null)
                {
                    double notches = Math.Max(1.0, Math.Abs(e.Delta) / 120.0);

                    bool isItemScroll = sv.CanContentScroll && 
                                        sv.ViewportHeight > 0 && 
                                        sv.ViewportHeight <= 30 && 
                                        VirtualizingPanel.GetScrollUnit(d) == ScrollUnit.Item;

                    double step;
                    if (isItemScroll)
                    {
                        step = 4.0 * notches;
                    }
                    else if (ReferenceEquals(sv, ScrollAllAlbums) || ReferenceEquals(sv, ScrollAllArtists))
                    {
                        // Cuadrícula de álbumes y artistas (266px por fila): 1 fila completa fluida por giro
                        step = 280.0 * notches;
                    }
                    else if (ReferenceEquals(sv, ViewMusicHome))
                    {
                        step = 220.0 * notches;
                    }
                    else
                    {
                        // Pistas de música (~42px por fila): ~4 pistas por giro
                        step = 180.0 * notches;
                    }

                    if (e.Delta > 0)
                    {
                        sv.ScrollToVerticalOffset(Math.Max(0, sv.VerticalOffset - step));
                    }
                    else if (e.Delta < 0)
                    {
                        sv.ScrollToVerticalOffset(Math.Min(sv.ScrollableHeight, sv.VerticalOffset + step));
                    }
                    e.Handled = true;
                }
            }
        }

        private void NestedMusicList_PreviewMouseWheel(object sender, MouseWheelEventArgs e)
        {
            if (sender is DependencyObject d)
            {
                var parentSv = ViewMusicHome ?? FindVisualParent<ScrollViewer>(d);
                if (parentSv != null)
                {
                    double notches = Math.Max(1.0, Math.Abs(e.Delta) / 120.0);
                    double step = 200.0 * notches;

                    if (e.Delta > 0)
                    {
                        parentSv.ScrollToVerticalOffset(Math.Max(0, parentSv.VerticalOffset - step));
                    }
                    else if (e.Delta < 0)
                    {
                        parentSv.ScrollToVerticalOffset(Math.Min(parentSv.ScrollableHeight, parentSv.VerticalOffset + step));
                    }
                    e.Handled = true;
                }
            }
        }

        private void HorizontalCarrousel_PreviewMouseWheel(object sender, MouseWheelEventArgs e)
        {
            if (sender is ScrollViewer sv)
            {
                double notches = Math.Max(1.0, Math.Abs(e.Delta) / 120.0);
                // Cada tarjeta de álbum mide ~174px (160 + margen 14).
                // 220px por muesca proporciona un desplazamiento horizontal rápido y fluido (~1.25 álbumes por giro).
                double step = 220.0 * notches;

                if (e.Delta < 0)
                {
                    // Rueda hacia abajo: deslizar hacia la derecha (avanzar álbumes)
                    if (sv.HorizontalOffset < sv.ScrollableWidth - 0.5)
                    {
                        sv.ScrollToHorizontalOffset(Math.Min(sv.ScrollableWidth, sv.HorizontalOffset + step));
                        e.Handled = true;
                    }
                    else if (ViewMusicHome != null)
                    {
                        // Si ya llegó al final de los álbumes, permitir continuar scroll vertical de la página de Inicio
                        ViewMusicHome.ScrollToVerticalOffset(Math.Min(ViewMusicHome.ScrollableHeight, ViewMusicHome.VerticalOffset + (180.0 * notches)));
                        e.Handled = true;
                    }
                }
                else if (e.Delta > 0)
                {
                    // Rueda hacia arriba: deslizar hacia la izquierda (retroceder álbumes)
                    if (sv.HorizontalOffset > 0.5)
                    {
                        sv.ScrollToHorizontalOffset(Math.Max(0, sv.HorizontalOffset - step));
                        e.Handled = true;
                    }
                    else if (ViewMusicHome != null)
                    {
                        // Si ya llegó al inicio de los álbumes, permitir continuar scroll vertical hacia arriba
                        ViewMusicHome.ScrollToVerticalOffset(Math.Max(0, ViewMusicHome.VerticalOffset - (180.0 * notches)));
                        e.Handled = true;
                    }
                }
            }
        }

        private void ApplyLoadedMusicLibrary()
        {
            try
            {
                _allMusicTracks = _musicLibraryService.AllTracks ?? new();
                _allMusicAlbums = _musicLibraryService.Albums ?? new();
                _allMusicArtists = _musicLibraryService.Artists ?? new();
                _allMusicFolders = _musicLibraryService.Folders ?? new();

                for (int i = 0; i < _allMusicTracks.Count; i++)
                {
                    _allMusicTracks[i].DisplayIndex = i + 1;
                }

                TxtMusicCurrentFolderDisplay.Text = _musicLibraryService.ActiveMusicFolder;
                TxtMusicCurrentFolderDisplay.ToolTip = _musicLibraryService.ActiveMusicFolder;
                TxtMusicStatusPill.Text = $"{_allMusicTracks.Count} canciones";
                // Con la biblioteca lista, el total ya se ve en la barra lateral: el aviso solo sale mientras carga o escanea
                BorderMusicStatus.Visibility = _allMusicTracks.Count > 0 ? Visibility.Collapsed : Visibility.Visible;
                TxtMusicTotalTracksCount.Text = _allMusicTracks.Count.ToString();
                TxtMusicTotalAlbumsCount.Text = _allMusicAlbums.Count.ToString();
                TxtMusicTotalArtistsCount.Text = _allMusicArtists.Count.ToString();

                // Rellenar la pantalla de Inicio
                RefreshMusicHome();

                // Rellenar vistas completas
                ResetAlbumGrid(_allMusicAlbums);
                ResetArtistGrid(_allMusicArtists);
                LstAllTracksView.ItemsSource = _allMusicTracks;
                LstFoldersView.ItemsSource = _allMusicFolders;
                UpdateAlbumsEmptyState();
                UpdateArtistsEmptyState();

                // Enriquecer fotos y metadatos de artistas automáticamente desde proveedor en línea
                ArtistMetadataOnlineService.Instance.QueueArtistEnrichment(_allMusicArtists);

                LoadMusicFavorites();
                SyncFavoritesState();
                InitMusicPlaylists();
                RefreshMusicMixes();
                _ = LoadMusicAddedDatesAsync();
                if (LstFavoriteTracksView != null)
                {
                    LstFavoriteTracksView.ItemsSource = _favoriteTracksList;
                }

                if (_allMusicFolders.Count > 0)
                {
                    LstFoldersView.SelectedIndex = 0;
                }
            }
            catch (Exception ex)
            {
                App.LogCrash("ApplyLoadedMusicLibrary", ex);
            }
        }


        private void SwitchMusicView(string targetView)
        {
            if (targetView is not ("detail" or "queue"))
            {
                _previousMusicView = targetView;
            }
            _activeMusicView = targetView;

            ViewMusicHome.Visibility = targetView == "home" ? Visibility.Visible : Visibility.Collapsed;
            if (targetView == "home")
            {
                UpdateRecentAlbums();
                RefreshMusicMixes();
            }
            ViewMusicQueue.Visibility = targetView == "queue" ? Visibility.Visible : Visibility.Collapsed;
            if (targetView == "queue") RefreshMusicQueue();
            ViewMusicAlbums.Visibility = targetView == "albums" ? Visibility.Visible : Visibility.Collapsed;
            ViewMusicArtists.Visibility = targetView == "artists" ? Visibility.Visible : Visibility.Collapsed;
            ViewMusicTracks.Visibility = targetView == "tracks" ? Visibility.Visible : Visibility.Collapsed;
            ViewMusicFolders.Visibility = targetView == "folders" ? Visibility.Visible : Visibility.Collapsed;
            ViewMusicDetail.Visibility = targetView == "detail" ? Visibility.Visible : Visibility.Collapsed;
            if (ViewMusicFavorites != null)
            {
                ViewMusicFavorites.Visibility = targetView == "favorites" ? Visibility.Visible : Visibility.Collapsed;
                if (targetView == "favorites")
                {
                    SyncFavoritesState();
                    if (_musicSearchWords != null) ApplyMusicSearchToSubviews();
                }
            }

            // Con una búsqueda activa, las cuadrículas conservan sus resultados
            if (targetView == "albums")
            {
                if (_musicSearchWords == null && (_currentAlbumSource != _allMusicAlbums || _visibleAlbums.Count == 0))
                {
                    ResetAlbumGrid(_allMusicAlbums);
                }
                UpdateAlbumsEmptyState();
            }
            if (targetView == "artists")
            {
                if (_musicSearchWords == null && (_currentArtistSource != _allMusicArtists || _visibleArtists.Count == 0))
                {
                    ResetArtistGrid(_allMusicArtists);
                }
                UpdateArtistsEmptyState();
            }

            HighlightNavButton(BtnNavMusicHome, targetView == "home");
            HighlightNavButton(BtnNavMusicAlbums, targetView == "albums");
            HighlightNavButton(BtnNavMusicArtists, targetView == "artists");
            HighlightNavButton(BtnNavMusicTracks, targetView == "tracks");
            HighlightNavButton(BtnNavMusicFolders, targetView == "folders");
            HighlightNavButton(BtnNavMusicFavorites, targetView == "favorites");
            if (targetView != "detail") RenderPlaylistSidebar();
        }

        private string GetMusicFavoritesFilePath()
        {
            string appData = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "PlayerTvPC");
            if (!Directory.Exists(appData)) Directory.CreateDirectory(appData);
            return System.IO.Path.Combine(appData, "music_favorites.json");
        }

        private bool _canSaveMusicFavorites = true;

        private void LoadMusicFavorites()
        {
            try
            {
                string path = GetMusicFavoritesFilePath();
                _favoriteTrackPaths.Clear();
                if (File.Exists(path))
                {
                    string json = File.ReadAllText(path);
                    var list = System.Text.Json.JsonSerializer.Deserialize<List<string>>(json);
                    if (list != null)
                    {
                        foreach (var item in list)
                        {
                            if (!string.IsNullOrWhiteSpace(item))
                                _favoriteTrackPaths.Add(item);
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                App.LogCrash("LoadMusicFavorites", ex);
                _canSaveMusicFavorites = PlayerTvPC.Services.Common.SafeFile.KeepUnreadableCopy(GetMusicFavoritesFilePath());
            }
        }

        private void SaveMusicFavorites()
        {
            if (!_canSaveMusicFavorites) return;
            try
            {
                string path = GetMusicFavoritesFilePath();
                string json = System.Text.Json.JsonSerializer.Serialize(_favoriteTrackPaths.ToList(), new System.Text.Json.JsonSerializerOptions { WriteIndented = true });
                PlayerTvPC.Services.Common.SafeFile.WriteAllText(path, json);
            }
            catch (Exception ex)
            {
                App.LogCrash("SaveMusicFavorites", ex);
            }
        }

        private void SyncFavoritesState()
        {
            try
            {
                _favoriteTracksList.Clear();
                foreach (var track in _allMusicTracks)
                {
                    track.IsFavorite = _favoriteTrackPaths.Contains(track.FilePath);
                    if (track.IsFavorite)
                    {
                        _favoriteTracksList.Add(track);
                    }
                }
                for (int i = 0; i < _favoriteTracksList.Count; i++)
                {
                    _favoriteTracksList[i].DisplayIndex = i + 1;
                }

                if (TxtFavoritesSubtitle != null)
                {
                    TxtFavoritesSubtitle.Text = _favoriteTracksList.Count == 1 ? "1 canción guardada" : $"{_favoriteTracksList.Count} canciones guardadas";
                }
                if (PnlNoFavoritesNotice != null)
                {
                    PnlNoFavoritesNotice.Visibility = _favoriteTracksList.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
                }
                if (LstFavoriteTracksView != null)
                {
                    LstFavoriteTracksView.Visibility = _favoriteTracksList.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
                }

                if (_currentMusicTrack != null)
                {
                    TxtMusicFavIcon.Text = _currentMusicTrack.FavIcon;
                    TxtMusicFavIcon.Foreground = _currentMusicTrack.HasHeart ? CreateFrozenBrush(255, 29, 185, 84) : (SolidColorBrush)Application.Current.FindResource("TextMutedBrush");
                }
            }
            catch (Exception ex)
            {
                App.LogCrash("SyncFavoritesState", ex);
            }
        }

        private void ToggleTrackFavorite(MusicTrack? track)
        {
            if (track == null || string.IsNullOrWhiteSpace(track.FilePath)) return;
            try
            {
                if (_favoriteTrackPaths.Contains(track.FilePath))
                {
                    _favoriteTrackPaths.Remove(track.FilePath);
                    track.IsFavorite = false;
                    _favoriteTracksList.Remove(track);
                }
                else
                {
                    _favoriteTrackPaths.Add(track.FilePath);
                    track.IsFavorite = true;
                    if (!_favoriteTracksList.Contains(track))
                    {
                        _favoriteTracksList.Add(track);
                    }
                }

                SaveMusicFavorites();

                if (TxtFavoritesSubtitle != null)
                {
                    TxtFavoritesSubtitle.Text = _favoriteTracksList.Count == 1 ? "1 canción guardada" : $"{_favoriteTracksList.Count} canciones guardadas";
                }
                if (PnlNoFavoritesNotice != null)
                {
                    PnlNoFavoritesNotice.Visibility = _favoriteTracksList.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
                }
                if (LstFavoriteTracksView != null)
                {
                    LstFavoriteTracksView.Visibility = _favoriteTracksList.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
                }

                if (_currentMusicTrack != null && string.Equals(_currentMusicTrack.FilePath, track.FilePath, StringComparison.OrdinalIgnoreCase))
                {
                    TxtMusicFavIcon.Text = track.FavIcon;
                    TxtMusicFavIcon.Foreground = track.HasHeart ? CreateFrozenBrush(255, 29, 185, 84) : (SolidColorBrush)Application.Current.FindResource("TextMutedBrush");
                }
            }
            catch (Exception ex)
            {
                App.LogCrash("ToggleTrackFavorite", ex);
            }
        }

        private void BtnTrackFav_Click(object sender, RoutedEventArgs e)
        {
            if (sender is Button btn && btn.Tag is MusicTrack track)
            {
                ShowTrackListsMenu(track, btn);
            }
        }

        private void BtnFavoritesPlayAll_Click(object sender, RoutedEventArgs e)
        {
            if (_favoriteTracksList.Count > 0)
            {
                _currentMusicQueue = _favoriteTracksList.ToList();
                _currentQueueIndex = 0;
                PlayMusicTrack(_favoriteTracksList[0]);
            }
        }

        private void BtnFavoritesShuffle_Click(object sender, RoutedEventArgs e)
        {
            if (_favoriteTracksList.Count > 0)
            {
                _currentMusicQueue = _favoriteTracksList.OrderBy(_ => _musicRnd.Next()).ToList();
                _currentQueueIndex = 0;
                PlayMusicTrack(_currentMusicQueue[0]);
            }
        }

        private void ResetAlbumGrid(List<MusicAlbum>? source = null)
        {
            _currentAlbumSource = source ?? _allMusicAlbums;
            _visibleAlbums.Clear();
            _albumsLoadedCount = 0;
            LoadMoreAlbums();
            if (LstAllAlbumsView != null && LstAllAlbumsView.ItemsSource != _visibleAlbums)
            {
                LstAllAlbumsView.ItemsSource = _visibleAlbums;
            }
            UpdateAlbumsEmptyState();
        }

        private void LoadMoreAlbums()
        {
            if (_currentAlbumSource == null || _albumsLoadedCount >= _currentAlbumSource.Count) return;
            int countToTake = Math.Min(40, _currentAlbumSource.Count - _albumsLoadedCount);
            for (int i = 0; i < countToTake; i++)
            {
                _visibleAlbums.Add(_currentAlbumSource[_albumsLoadedCount + i]);
            }
            _albumsLoadedCount += countToTake;
        }

        private bool _isLoadingAlbums = false;
        private void ScrollAllAlbums_ScrollChanged(object sender, ScrollChangedEventArgs e)
        {
            if (_isLoadingAlbums) return;
            if (ViewMusicAlbums.Visibility != Visibility.Visible || e.ExtentHeight <= 0) return;

            if (e.VerticalOffset + e.ViewportHeight >= e.ExtentHeight - 350)
            {
                try
                {
                    _isLoadingAlbums = true;
                    LoadMoreAlbums();
                }
                finally
                {
                    _isLoadingAlbums = false;
                }
            }
        }

        private void UpdateAlbumsEmptyState()
        {
            bool hasAlbums = _currentAlbumSource != null && _currentAlbumSource.Count > 0;
            if (PnlNoAlbumsNotice != null)
            {
                PnlNoAlbumsNotice.Visibility = hasAlbums ? Visibility.Collapsed : Visibility.Visible;
            }
            if (LstAllAlbumsView != null)
            {
                LstAllAlbumsView.Visibility = hasAlbums ? Visibility.Visible : Visibility.Collapsed;
            }
            if (TxtAlbumsCountSubtitle != null)
            {
                TxtAlbumsCountSubtitle.Text = !hasAlbums ? "0 álbumes encontrados"
                    : _musicSearchWords != null ? $"{_currentAlbumSource?.Count ?? 0} álbumes encontrados"
                    : $"{_currentAlbumSource?.Count ?? 0} álbumes en tu biblioteca";
            }
        }

        private void ResetArtistGrid(List<MusicArtist>? source = null)
        {
            _currentArtistSource = source ?? _allMusicArtists;
            _visibleArtists.Clear();
            _artistsLoadedCount = 0;
            LoadMoreArtists();
            if (LstAllArtistsView != null && LstAllArtistsView.ItemsSource != _visibleArtists)
            {
                LstAllArtistsView.ItemsSource = _visibleArtists;
            }
            UpdateArtistsEmptyState();
        }

        private void LoadMoreArtists()
        {
            if (_currentArtistSource == null || _artistsLoadedCount >= _currentArtistSource.Count) return;
            int countToTake = Math.Min(40, _currentArtistSource.Count - _artistsLoadedCount);
            for (int i = 0; i < countToTake; i++)
            {
                _visibleArtists.Add(_currentArtistSource[_artistsLoadedCount + i]);
            }
            _artistsLoadedCount += countToTake;
        }

        private bool _isLoadingArtists = false;
        private void ScrollAllArtists_ScrollChanged(object sender, ScrollChangedEventArgs e)
        {
            if (_isLoadingArtists) return;
            if (ViewMusicArtists.Visibility != Visibility.Visible || e.ExtentHeight <= 0) return;

            if (e.VerticalOffset + e.ViewportHeight >= e.ExtentHeight - 350)
            {
                try
                {
                    _isLoadingArtists = true;
                    LoadMoreArtists();
                }
                finally
                {
                    _isLoadingArtists = false;
                }
            }
        }

        private void UpdateArtistsEmptyState()
        {
            bool hasArtists = _currentArtistSource != null && _currentArtistSource.Count > 0;
            int count = _currentArtistSource?.Count ?? _allMusicArtists.Count;
            if (PnlNoArtistsNotice != null)
            {
                PnlNoArtistsNotice.Visibility = hasArtists ? Visibility.Collapsed : Visibility.Visible;
            }
            if (LstAllArtistsView != null)
            {
                LstAllArtistsView.Visibility = hasArtists ? Visibility.Visible : Visibility.Collapsed;
            }
            if (TxtArtistsCountSubtitle != null)
            {
                TxtArtistsCountSubtitle.Text = !hasArtists ? "0 artistas encontrados"
                    : _musicSearchWords != null ? $"{count} {(count == 1 ? "artista encontrado" : "artistas encontrados")}"
                    : $"{count} {(count == 1 ? "artista" : "artistas")} en tu biblioteca";
            }
        }

        private void BtnMusicFavTrack_Click(object sender, RoutedEventArgs e)
        {
            if (_currentMusicTrack != null)
            {
                ShowTrackListsMenu(_currentMusicTrack, BtnMusicFavTrack);
            }
        }

        private static void HighlightNavButton(Button btn, bool isActive)
        {
            if (btn == null) return;
            if (isActive)
            {
                btn.Background = CreateFrozenBrush(38, 29, 185, 84); // #261DB954
                btn.BorderBrush = CreateFrozenBrush(255, 29, 185, 84); // #1DB954
                if (btn.Content is StackPanel sp && sp.Children.Count > 1 && sp.Children[1] is TextBlock tb)
                {
                    tb.Foreground = Brushes.White;
                }
            }
            else
            {
                btn.Background = CreateFrozenBrush(20, 255, 255, 255); // #14FFFFFF
                btn.BorderBrush = CreateFrozenBrush(37, 255, 255, 255); // #25FFFFFF
                if (btn.Content is StackPanel sp && sp.Children.Count > 1 && sp.Children[1] is TextBlock tb)
                {
                    tb.Foreground = (SolidColorBrush)Application.Current.FindResource("TextSecondaryBrush");
                }
            }
        }

        private void BtnNavMusicHome_Click(object sender, RoutedEventArgs e) => SwitchMusicView("home");
        private void BtnNavMusicAlbums_Click(object sender, RoutedEventArgs e) => SwitchMusicView("albums");
        private void BtnNavMusicArtists_Click(object sender, RoutedEventArgs e) => SwitchMusicView("artists");
        private void BtnNavMusicTracks_Click(object sender, RoutedEventArgs e) => SwitchMusicView("tracks");
        private void BtnNavMusicFolders_Click(object sender, RoutedEventArgs e) => SwitchMusicView("folders");
        private void BtnNavMusicFavorites_Click(object sender, RoutedEventArgs e) => SwitchMusicView("favorites");

        private async void BtnSelectMusicFolder_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                string initDir = (!string.IsNullOrWhiteSpace(_musicLibraryService.ActiveMusicFolder) && Directory.Exists(_musicLibraryService.ActiveMusicFolder))
                    ? _musicLibraryService.ActiveMusicFolder
                    : Environment.GetFolderPath(Environment.SpecialFolder.MyMusic);

                var dialog = new Microsoft.Win32.OpenFolderDialog
                {
                    Title = "Seleccionar Carpeta o Unidad de Música MP3",
                    InitialDirectory = Directory.Exists(initDir) ? initDir : "C:\\",
                    Multiselect = false
                };

                bool? res = dialog.ShowDialog(this);
                if (res == true)
                {
                    string selectedFolder = dialog.FolderName?.Trim() ?? string.Empty;
                    if (selectedFolder.Length == 2 && selectedFolder[1] == ':')
                    {
                        selectedFolder += "\\";
                    }
                    if (!string.IsNullOrWhiteSpace(selectedFolder) && Directory.Exists(selectedFolder))
                    {
                        await ScanMusicLibraryAsync(selectedFolder);
                    }
                }
            }
            catch (Exception ex)
            {
                App.LogCrash("BtnSelectMusicFolder_Click", ex);
            }
        }

        private async void BtnRescanMusic_Click(object sender, RoutedEventArgs e)
        {
            await ScanMusicLibraryAsync(_musicLibraryService.ActiveMusicFolder);
        }


        private void BorderMusicSearch_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            TxtMusicSearch?.Focus();
            if (TxtMusicSearch != null)
            {
                TxtMusicSearch.CaretIndex = TxtMusicSearch.Text.Length;
            }
        }

        private void TxtMusicSearch_TextChanged(object sender, TextChangedEventArgs e)
        {
            string query = TxtMusicSearch.Text.Trim();
            if (string.IsNullOrEmpty(query))
            {
                _musicSearchDebounceTimer?.Stop();
                _musicSearchCts?.Cancel();
                BtnClearMusicSearch.Visibility = Visibility.Collapsed;
                _musicSearchWords = null;
                _musicSearchMatches = null;
                RestoreMusicViewsAfterSearch();
                return;
            }

            BtnClearMusicSearch.Visibility = Visibility.Visible;
            _musicSearchDebounceTimer?.Stop();
            _musicSearchDebounceTimer?.Start();
        }

        private void RestoreMusicViewsAfterSearch()
        {
            // Restablecer la pantalla de Inicio inmediatamente (ligera, 25-30 items)
            RefreshMusicHome();

            // Restablecer las vistas completas de forma no bloqueante en prioridad Background
            _ = Dispatcher.InvokeAsync(() =>
            {
                ResetAlbumGrid(_allMusicAlbums);
                ResetArtistGrid(_allMusicAlbums != null ? _allMusicArtists : null);
                LstAllTracksView.ItemsSource = _allMusicTracks;
                if (LstFavoriteTracksView != null)
                {
                    LstFavoriteTracksView.ItemsSource = _favoriteTracksList;
                }
                ApplyMusicSearchToSubviews();
            }, System.Windows.Threading.DispatcherPriority.Background);
        }

        private async void ExecuteMusicSearch()
        {
            string query = TxtMusicSearch.Text.Trim();
            if (string.IsNullOrEmpty(query)) return;

            _musicSearchCts?.Cancel();
            var cts = new CancellationTokenSource();
            _musicSearchCts = cts;
            var token = cts.Token;

            try
            {
                var tracksSource = _allMusicTracks;
                var albumsSource = _allMusicAlbums;
                var artistsSource = _allMusicArtists;
                // Sin distinguir tildes y con todas las palabras: "murio amor" encuentra "Murió Nuestro Amor"
                var words = PlayerTvPC.Services.Common.TextSearch.Words(query);

                // Filtrar en segundo plano sobre el índice ya normalizado: una sola pasada por toda la biblioteca
                var results = await Task.Run(() =>
                {
                    token.ThrowIfCancellationRequested();

                    const int maxTracks = 250;
                    const int maxAlbums = 80;
                    const int maxArtists = 60;

                    var index = GetMusicSearchIndex(tracksSource);
                    var matched = new HashSet<MusicTrack>();
                    var matchingTracks = new List<MusicTrack>(Math.Min(maxTracks, 100));
                    foreach (var (t, text) in index)
                    {
                        if (token.IsCancellationRequested) break;
                        if (PlayerTvPC.Services.Common.TextSearch.MatchesFolded(words, text))
                        {
                            matched.Add(t);
                            if (matchingTracks.Count < maxTracks) matchingTracks.Add(t);
                        }
                    }
                    bool TrackMatches(MusicTrack t) => matched.Contains(t);

                    token.ThrowIfCancellationRequested();

                    var matchingAlbums = new List<MusicAlbum>(Math.Min(maxAlbums, 50));
                    foreach (var a in albumsSource)
                    {
                        if (token.IsCancellationRequested) break;
                        if (PlayerTvPC.Services.Common.TextSearch.Matches(words, a.Title, a.Artist))
                        {
                            matchingAlbums.Add(a);
                            if (matchingAlbums.Count >= maxAlbums) break;
                        }
                    }

                    // Después, los álbumes que contienen una canción encontrada
                    foreach (var a in albumsSource)
                    {
                        if (token.IsCancellationRequested || matchingAlbums.Count >= maxAlbums) break;
                        if (!matchingAlbums.Contains(a) && a.Tracks.Any(TrackMatches)) matchingAlbums.Add(a);
                    }

                    token.ThrowIfCancellationRequested();

                    var matchingArtists = new List<MusicArtist>(Math.Min(maxArtists, 40));
                    foreach (var ar in artistsSource)
                    {
                        if (token.IsCancellationRequested) break;
                        if (PlayerTvPC.Services.Common.TextSearch.Matches(words, ar.Name))
                        {
                            matchingArtists.Add(ar);
                            if (matchingArtists.Count >= maxArtists) break;
                        }
                    }

                    // Después, los artistas que tienen una canción encontrada
                    foreach (var ar in artistsSource)
                    {
                        if (token.IsCancellationRequested || matchingArtists.Count >= maxArtists) break;
                        if (!matchingArtists.Contains(ar) && ar.Tracks.Any(TrackMatches)) matchingArtists.Add(ar);
                    }

                    return (matchingTracks, matchingAlbums, matchingArtists, matched);
                }, token);

                if (token.IsCancellationRequested) return;
                if (TxtMusicSearch.Text.Trim() != query) return;

                _musicSearchWords = words;
                _musicSearchMatches = results.matched;

                // Mostrar los resultados en Inicio
                ShowMusicHomeSearchResults(query, results.matchingTracks, results.matchingAlbums, results.matchingArtists);

                // Actualizar listas y cuadrículas de álbumes y artistas
                ResetAlbumGrid(results.matchingAlbums);
                ResetArtistGrid(results.matchingArtists);
                LstAllTracksView.ItemsSource = results.matchingTracks;
                ApplyMusicSearchToSubviews();
            }
            catch (OperationCanceledException)
            {
                // Búsqueda cancelada por una más reciente del usuario
            }
            catch (Exception ex)
            {
                App.LogCrash("ExecuteMusicSearch", ex);
            }
        }

        private void BtnClearMusicSearch_Click(object sender, RoutedEventArgs e)
        {
            TxtMusicSearch.Text = string.Empty;
        }

        private void AlbumCard_Click(object sender, MouseButtonEventArgs e)
        {
            if (sender is FrameworkElement fe && fe.DataContext is MusicAlbum album)
            {
                ShowAlbumDetail(album);
            }
        }

        private void AlbumPlayButton_Click(object sender, RoutedEventArgs e)
        {
            e.Handled = true;
            if (sender is FrameworkElement fe && fe.DataContext is MusicAlbum album && album.Tracks.Count > 0)
            {
                _currentMusicQueue = new List<MusicTrack>(album.Tracks);
                _currentQueueIndex = 0;
                PlayMusicTrack(_currentMusicQueue[0]);
            }
        }

        private void ArtistPlayButton_Click(object sender, RoutedEventArgs e)
        {
            e.Handled = true;
            if (sender is FrameworkElement fe && fe.DataContext is MusicArtist artist && artist.Tracks.Count > 0)
            {
                _currentMusicQueue = new List<MusicTrack>(artist.Tracks);
                _currentQueueIndex = 0;
                PlayMusicTrack(_currentMusicQueue[0]);
            }
        }

        private void ArtistCard_Click(object sender, MouseButtonEventArgs e)
        {
            if (sender is FrameworkElement fe && fe.DataContext is MusicArtist artist)
            {
                ShowArtistDetail(artist);
            }
        }

        private void AlbumRow_MouseDoubleClick(object sender, MouseButtonEventArgs e)
        {
            if (sender is ListBox lb && lb.SelectedItem is MusicAlbum album)
            {
                ShowAlbumDetail(album);
            }
        }

        private void ArtistRow_MouseDoubleClick(object sender, MouseButtonEventArgs e)
        {
            if (sender is ListBox lb && lb.SelectedItem is MusicArtist artist)
            {
                ShowArtistDetail(artist);
            }
        }

        private void ShowAlbumDetail(MusicAlbum album)
        {
            _albumParentArtist = _activeMusicView == "detail" ? _currentDetailContext as MusicArtist : null;
            TxtMusicBackFromDetail.Text = _albumParentArtist != null ? $"Volver a {_albumParentArtist.Name}" : "Volver a la Biblioteca";
            _currentDetailContext = album;
            TxtDetailBadge.Text = "ÁLBUM";
            TxtDetailTitle.Text = album.Title;
            TxtDetailSubtitle.Text = album.Subtitle;
            ImgDetailBigCover.Source = MusicThumbnailCache.GetThumbnail(album.CoverArtPath, 300);
            for (int i = 0; i < album.Tracks.Count; i++)
            {
                album.Tracks[i].DisplayIndex = i + 1;
            }
            LstDetailTracks.ItemsSource = album.Tracks;

            if (PnlArtistAlbumsSection != null)
            {
                PnlArtistAlbumsSection.Visibility = Visibility.Collapsed;
            }

            SwitchMusicView("detail");
        }

        private void ShowArtistDetail(MusicArtist artist)
        {
            _albumParentArtist = null;
            TxtMusicBackFromDetail.Text = "Volver a la Biblioteca";
            _currentDetailContext = artist;
            TxtDetailBadge.Text = "ARTISTA";
            TxtDetailTitle.Text = artist.Name;
            TxtDetailSubtitle.Text = $"{artist.Albums.Count} álbumes • {artist.Tracks.Count} canciones";
            ImgDetailBigCover.Source = MusicThumbnailCache.GetThumbnail(artist.CoverArtPath, 300);
            for (int i = 0; i < artist.Tracks.Count; i++)
            {
                artist.Tracks[i].DisplayIndex = i + 1;
            }
            LstDetailTracks.ItemsSource = artist.Tracks;

            // Si aún no tiene foto de artista local, intentar obtenerla del proveedor en línea con prioridad
            if (string.IsNullOrEmpty(artist.CoverArtPath) || !File.Exists(artist.CoverArtPath))
            {
                _ = Task.Run(async () =>
                {
                    string? onlineCover = await ArtistMetadataOnlineService.Instance.FetchAndCacheArtistImageAsync(artist.Name);
                    if (!string.IsNullOrEmpty(onlineCover))
                    {
                        artist.CoverArtPath = onlineCover;
                        Dispatcher.Invoke(() =>
                        {
                            if (_currentDetailContext == artist)
                            {
                                ImgDetailBigCover.Source = MusicThumbnailCache.GetThumbnail(onlineCover, 300);
                            }
                        });
                    }
                });
            }

            if (PnlArtistAlbumsSection != null && ItemsArtistAlbums != null)
            {
                if (artist.Albums.Count > 0)
                {
                    PnlArtistAlbumsSection.Visibility = Visibility.Visible;
                    ItemsArtistAlbums.ItemsSource = artist.Albums;
                    if (TxtArtistAlbumsCount != null)
                    {
                        TxtArtistAlbumsCount.Text = $"{artist.Albums.Count} {(artist.Albums.Count == 1 ? "álbum" : "álbumes")}";
                    }
                }
                else
                {
                    PnlArtistAlbumsSection.Visibility = Visibility.Collapsed;
                }
            }

            SwitchMusicView("detail");
        }

        private void PlayerNowPlaying_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
        {
            GoToCurrentTrackAlbum();
        }

        /// <summary>Abre el álbum de la canción que suena; "Volver" lleva después a su artista.</summary>
        private void GoToCurrentTrackAlbum()
        {
            if (_currentMusicTrack == null) return;

            var album = _allMusicAlbums.FirstOrDefault(a => a.Tracks.Contains(_currentMusicTrack));
            if (album == null) return;

            ShowAlbumDetail(album);

            string artistKey = Services.MusicArtistNames.Key(album.Artist);
            _albumParentArtist = _allMusicArtists.FirstOrDefault(a => Services.MusicArtistNames.Key(a.Name) == artistKey);
            TxtMusicBackFromDetail.Text = _albumParentArtist != null ? $"Volver a {_albumParentArtist.Name}" : "Volver a la Biblioteca";
        }

        private void BtnMusicBackFromDetail_Click(object sender, RoutedEventArgs e)
        {
            // Del álbum se vuelve a su artista, para poder elegir otro de sus álbumes
            if (_albumParentArtist != null)
            {
                ShowArtistDetail(_albumParentArtist);
                return;
            }
            SwitchMusicView(_previousMusicView ?? "home");
        }

        private void BtnDetailPlayAll_Click(object sender, RoutedEventArgs e)
        {
            var tracks = CurrentDetailTracks();
            if (tracks != null && tracks.Count > 0)
            {
                _currentMusicQueue = new List<MusicTrack>(tracks);
                _currentQueueIndex = 0;
                PlayMusicTrack(_currentMusicQueue[0]);
            }
        }

        private void BtnDetailShuffle_Click(object sender, RoutedEventArgs e)
        {
            var tracks = CurrentDetailTracks();

            if (tracks != null && tracks.Count > 0)
            {
                _currentMusicQueue = tracks.OrderBy(_ => _musicRnd.Next()).ToList();
                _currentQueueIndex = 0;
                PlayMusicTrack(_currentMusicQueue[0]);
            }
        }

        private void BtnPlayAllShuffle_Click(object sender, RoutedEventArgs e)
        {
            if (_allMusicTracks.Count == 0) return;
            _currentMusicQueue = _allMusicTracks.OrderBy(_ => _musicRnd.Next()).ToList();
            _currentQueueIndex = 0;
            PlayMusicTrack(_currentMusicQueue[0]);
        }

        private void TrackRow_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
        {
            // Evitar reproducir si el clic se originó en un botón hijo (ej. corazón de favorito)
            if (e.OriginalSource is DependencyObject dep)
            {
                var btn = FindVisualParent<Button>(dep);
                if (btn != null) return;
            }

            MusicTrack? track = null;
            if (sender is FrameworkElement fe && fe.DataContext is MusicTrack t)
            {
                track = t;
            }
            else if (sender is ListBox lb && lb.SelectedItem is MusicTrack selectedTrack)
            {
                track = selectedTrack;
            }

            if (track != null)
            {
                PlayOrToggleTrack(track, sender);
            }
        }

        private void PlayOrToggleTrack(MusicTrack track, object? senderContext)
        {
            if (_currentMusicTrack == track)
            {
                // Alternar reproducir / pausar si ya es la pista activa
                ToggleMusicPlayPause();
            }
            else
            {
                // Iniciar la nueva pista y actualizar la cola
                if (senderContext is FrameworkElement fe)
                {
                    var lb = FindVisualParent<ListBox>(fe);
                    if (lb != null && lb.ItemsSource is IEnumerable<MusicTrack> items)
                    {
                        _currentMusicQueue = items.ToList();
                        _currentQueueIndex = _currentMusicQueue.IndexOf(track);
                        if (_currentQueueIndex < 0) _currentQueueIndex = 0;
                    }
                    else
                    {
                        _currentMusicQueue = new List<MusicTrack> { track };
                        _currentQueueIndex = 0;
                    }
                }
                else
                {
                    _currentMusicQueue = new List<MusicTrack> { track };
                    _currentQueueIndex = 0;
                }

                PlayMusicTrack(track);
            }
        }

        private void TrackRow_MouseDoubleClick(object sender, MouseButtonEventArgs e)
        {
            if (sender is ListBox lb && lb.SelectedItem is MusicTrack track)
            {
                PlayOrToggleTrack(track, sender);
            }
        }

        private void LstFoldersView_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (LstFoldersView.SelectedItem is MusicFolder folder)
            {
                for (int i = 0; i < folder.Tracks.Count; i++)
                {
                    folder.Tracks[i].DisplayIndex = i + 1;
                }
                LstFolderTracksView.ItemsSource = FilterBySearch(folder.Tracks);
            }
        }

        private void PlayMusicTrack(MusicTrack? track, bool fromUpNext = false)
        {
            if (track == null || _libVLC == null || _musicMediaPlayer == null) return;
            _playingFromUpNext = fromUpNext;
            _musicPlayStartTicks = Environment.TickCount64;
            _musicPlayCounted = false;
            if (!File.Exists(track.FilePath))
            {
                TxtPlayerTrackTitle.Text = "Archivo no encontrado";
                TxtPlayerTrackArtist.Text = track.FilePath;
                SkipAfterMusicFailure();
                return;
            }

            RecordRecentTrack(track);

            if (_currentMusicTrack != null && _currentMusicTrack != track)
            {
                _currentMusicTrack.IsPlaying = false;
                _currentMusicTrack.IsActive = false;
            }

            _currentMusicTrack = track;
            RefreshMusicQueue();
            _currentMusicTrack.IsActive = true;
            _currentMusicTrack.IsPlaying = true;
            TxtPlayerTrackTitle.Text = track.Title;
            TxtPlayerTrackArtist.Text = $"{track.Artist} — {track.Album}";
            ImgPlayerMiniCover.Source = MusicThumbnailCache.GetThumbnail(track.CoverArtPath, 64);
            if (TxtMusicFavIcon != null)
            {
                TxtMusicFavIcon.Text = track.FavIcon;
                TxtMusicFavIcon.Foreground = track.HasHeart ? CreateFrozenBrush(255, 29, 185, 84) : (SolidColorBrush)Application.Current.FindResource("TextMutedBrush");
            }

            try
            {
                _activeMusicMedia?.Dispose();
                _activeMusicMedia = new Media(_libVLC, track.FilePath, FromType.FromPath);
                _activeMusicMedia.AddOption(":audio-replay-gain-mode=none");

                EnsureMusicEqualizer();

                int currentVol = SliderMusicVolume != null ? (int)SliderMusicVolume.Value : 100;
                _musicMediaPlayer.Volume = Math.Clamp((int)Math.Round(currentVol * 1.25), 0, 150);

                _musicMediaPlayer.Play(_activeMusicMedia);
                _isMusicPlaying = true;
                TxtMusicPlayPauseIcon.Text = "⏸";
            }
            catch (Exception ex)
            {
                App.LogCrash("PlayMusicTrack", ex);
            }
        }

        private void BtnMusicPlayPause_Click(object sender, RoutedEventArgs e)
        {
            ToggleMusicPlayPause();
        }

        private void ToggleMusicPlayPause()
        {
            if (_musicMediaPlayer == null) return;
            if (_musicMediaPlayer.IsPlaying || _isMusicPlaying)
            {
                _musicMediaPlayer.Pause();
                _isMusicPlaying = false;
                if (_currentMusicTrack != null)
                {
                    _currentMusicTrack.IsPlaying = false;
                }
                TxtMusicPlayPauseIcon.Text = "▶";
            }
            else
            {
                if (_currentMusicTrack == null && _allMusicTracks.Count > 0)
                {
                    _currentMusicQueue = new List<MusicTrack>(_allMusicTracks);
                    _currentQueueIndex = 0;
                    PlayMusicTrack(_currentMusicQueue[0]);
                }
                else
                {
                    if (_currentMusicTrack != null && _musicMediaPlayer.State is (VLCState.Ended or VLCState.Error))
                    {
                        // VLC no reanuda un medio terminado: se sigue con la cola o se abre de nuevo
                        if (!PlayNextFromUpNext()) PlayMusicTrack(_currentMusicTrack, _playingFromUpNext);
                        return;
                    }
                    _musicMediaPlayer.Play();
                    _isMusicPlaying = true;
                    if (_currentMusicTrack != null)
                    {
                        _currentMusicTrack.IsActive = true;
                        _currentMusicTrack.IsPlaying = true;
                    }
                    TxtMusicPlayPauseIcon.Text = "⏸";
                }
            }
        }

        private void BtnMusicPrev_Click(object sender, RoutedEventArgs e)
        {
            PlayPreviousMusicTrack();
        }

        private void PlayPreviousMusicTrack()
        {
            if (_currentMusicQueue.Count == 0) return;
            if (_musicMediaPlayer != null && _musicMediaPlayer.Time > 3000)
            {
                _musicMediaPlayer.Time = 0;
                return;
            }

            // Desde una canción de la cola se vuelve a la de la lista que sonaba antes
            if (_playingFromUpNext && _currentQueueIndex >= 0 && _currentQueueIndex < _currentMusicQueue.Count)
            {
                PlayMusicTrack(_currentMusicQueue[_currentQueueIndex]);
                return;
            }

            if (_isMusicShuffle && _currentMusicQueue.Count > 1)
            {
                EnsureShuffleOrder();
                if (_shufflePos > 0) _shufflePos--;
                _currentQueueIndex = _shuffleOrder[_shufflePos];
                PlayMusicTrack(_currentMusicQueue[_currentQueueIndex]);
                return;
            }

            _currentQueueIndex--;
            if (_currentQueueIndex < 0)
            {
                _currentQueueIndex = _musicRepeatMode == 1 ? _currentMusicQueue.Count - 1 : 0;
            }

            if (_currentQueueIndex >= 0 && _currentQueueIndex < _currentMusicQueue.Count)
            {
                PlayMusicTrack(_currentMusicQueue[_currentQueueIndex]);
            }
        }

        private void BtnMusicNext_Click(object sender, RoutedEventArgs e)
        {
            PlayNextMusicTrack();
        }

        /// <returns>false si la cola terminó y no hay siguiente</returns>
        private bool PlayNextMusicTrack()
        {
            if (PlayNextFromUpNext()) return true;
            if (_currentMusicQueue.Count == 0) return false;

            if (_isMusicShuffle && _currentMusicQueue.Count > 1)
            {
                EnsureShuffleOrder();
                if (_shufflePos + 1 >= _shuffleOrder.Count)
                {
                    // Vuelta completa: con "repetir todo" se baraja de nuevo; si no, termina como en modo normal
                    if (_musicRepeatMode != 1) return false;
                    BuildShuffleOrder(startIndex: -1);
                }
                else
                {
                    _shufflePos++;
                }
                _currentQueueIndex = _shuffleOrder[_shufflePos];
            }
            else
            {
                // El índice solo avanza si hay siguiente: pulsar "siguiente" en la última no lo saca de la cola
                if (_currentQueueIndex + 1 < _currentMusicQueue.Count) _currentQueueIndex++;
                else if (_musicRepeatMode == 1) _currentQueueIndex = 0;
                else return false;
            }

            PlayMusicTrack(_currentMusicQueue[Math.Max(0, _currentQueueIndex)]);
            return true;
        }

        /// <summary>
        /// Tras un archivo inexistente o que no se puede reproducir, pasar a la siguiente canción
        /// (sin bucle infinito si fallan todas).
        /// </summary>
        private void SkipAfterMusicFailure()
        {
            _musicConsecutiveFailures++;
            _isMusicPlaying = false;
            TxtMusicPlayPauseIcon.Text = "▶";
            int pending = _currentMusicQueue.Count + _upNext.Count;
            if (pending <= 1 || _musicConsecutiveFailures >= Math.Min(pending, 20)) return;

            var trackAtFailure = _currentMusicTrack;
            var queueAtFailure = _currentMusicQueue;
            int indexAtFailure = _currentQueueIndex;
            _ = Dispatcher.InvokeAsync(async () =>
            {
                await Task.Delay(1200); // dejar ver el aviso un momento
                // Si entretanto se eligió otra canción, no se le salta por encima
                if (_currentMusicTrack != trackAtFailure || _currentQueueIndex != indexAtFailure
                    || !ReferenceEquals(_currentMusicQueue, queueAtFailure)) return;
                PlayNextMusicTrack();
            });
        }

        private void OnMusicTrackEnded()
        {
            if (_musicRepeatMode == 2 && _currentMusicTrack != null)
            {
                PlayMusicTrack(_currentMusicTrack, _playingFromUpNext);
            }
            else if (!PlayNextMusicTrack())
            {
                // Fin de la cola: dejar el botón listo para volver a reproducir
                _isMusicPlaying = false;
                if (_currentMusicTrack != null) _currentMusicTrack.IsPlaying = false;
                TxtMusicPlayPauseIcon.Text = "▶";
            }
        }

        private void BtnMusicShuffle_Click(object sender, RoutedEventArgs e)
        {
            ToggleMusicShuffle();
        }

        /// <summary>Rehace el orden aleatorio si la cola cambió (otra lista, álbum o carpeta).</summary>
        private void EnsureShuffleOrder()
        {
            if (!ReferenceEquals(_shuffleSourceQueue, _currentMusicQueue) || _shuffleOrder.Count != _currentMusicQueue.Count)
            {
                BuildShuffleOrder(_currentQueueIndex);
            }
        }

        /// <summary>Permutación aleatoria de la cola; la canción actual (si hay) queda primera.</summary>
        private void BuildShuffleOrder(int startIndex)
        {
            _shuffleSourceQueue = _currentMusicQueue;
            var rest = Enumerable.Range(0, _currentMusicQueue.Count).Where(i => i != startIndex).OrderBy(_ => _musicRnd.Next());
            _shuffleOrder = startIndex >= 0 && startIndex < _currentMusicQueue.Count
                ? new[] { startIndex }.Concat(rest).ToList()
                : rest.ToList();
            _shufflePos = 0;
        }

        private void ToggleMusicShuffle()
        {
            _isMusicShuffle = !_isMusicShuffle;
            _shuffleSourceQueue = null; // el orden se rehace desde la canción actual
            RefreshMusicQueue();
            TxtMusicShuffleIcon.Foreground = _isMusicShuffle
                ? new SolidColorBrush(Color.FromRgb(0x1D, 0xB9, 0x54))
                : (SolidColorBrush)FindResource("TextMutedBrush");
        }

        private void BtnMusicRepeat_Click(object sender, RoutedEventArgs e)
        {
            _musicRepeatMode = (_musicRepeatMode + 1) % 3;
            switch (_musicRepeatMode)
            {
                case 0:
                    TxtMusicRepeatIcon.Text = "🔁";
                    TxtMusicRepeatIcon.Foreground = (SolidColorBrush)FindResource("TextMutedBrush");
                    break;
                case 1:
                    TxtMusicRepeatIcon.Text = "🔁";
                    TxtMusicRepeatIcon.Foreground = new SolidColorBrush(Color.FromRgb(0x1D, 0xB9, 0x54));
                    break;
                case 2:
                    TxtMusicRepeatIcon.Text = "🔂";
                    TxtMusicRepeatIcon.Foreground = new SolidColorBrush(Color.FromRgb(0x1D, 0xB9, 0x54));
                    break;
            }
        }

        private void SliderMusicProgress_PreviewMouseDown(object sender, MouseButtonEventArgs e)
        {
            _isMusicSeeking = true;
        }

        private void SliderMusicProgress_PreviewMouseUp(object sender, MouseButtonEventArgs e)
        {
            _isMusicSeeking = false;
            if (_musicMediaPlayer != null && _musicMediaPlayer.Length > 0)
            {
                float pos = (float)(SliderMusicProgress.Value / SliderMusicProgress.Maximum);
                if (pos < 0) pos = 0;
                if (pos > 1) pos = 1;
                _musicMediaPlayer.Position = pos;
            }
        }

        private void SliderMusicProgress_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
        {
            if (_isMusicSeeking && _musicMediaPlayer != null && _musicMediaPlayer.Length > 0)
            {
                long targetTimeMs = (long)((SliderMusicProgress.Value / SliderMusicProgress.Maximum) * _musicMediaPlayer.Length);
                TxtMusicTimeCurrent.Text = FormatVideoTime(targetTimeMs);
            }
        }

        private void BtnMusicMute_Click(object sender, RoutedEventArgs e)
        {
            ToggleMusicMute();
        }

        private void ToggleMusicMute()
        {
            if (_musicMediaPlayer == null) return;
            _musicMediaPlayer.Mute = !_musicMediaPlayer.Mute;
            TxtMusicMuteIcon.Text = _musicMediaPlayer.Mute ? "🔇" : "🔊";
        }

        private void SliderMusicVolume_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
        {
            _musicVolume = (int)SliderMusicVolume.Value;
            if (_musicMediaPlayer != null)
            {
                _musicMediaPlayer.Volume = Math.Clamp((int)Math.Round(_musicVolume * 1.25), 0, 150);
            }
            if (TxtMusicVolumePercent != null)
            {
                TxtMusicVolumePercent.Text = $"{_musicVolume}%";
            }
        }

        private static BitmapSource? CreateSafeBitmapImage(string? path)
        {
            return MusicThumbnailCache.GetThumbnail(path, 300);
        }

        #endregion

        #region Módulo de Vídeos (Estilo YouTube - Independiente)

        private bool _isVideoInitialized = false;
        private readonly DispatcherTimer _hoverPreviewDebounceTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(220) };
        private readonly DispatcherTimer _hoverPreviewScrubTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(80) };
        private FrameworkElement? _currentHoveredElement;
        private VideoItem? _currentHoveredVideo;
        private TimeSpan _hoverPreviewLoopStart = TimeSpan.Zero;
        private TimeSpan _hoverPreviewLoopEnd = TimeSpan.FromSeconds(5);

        private void InitVideoModule()
        {
            if (_isVideoInitialized) return;
            _isVideoInitialized = true;

            if (LstVideoFeed != null && LstVideoFeed.ItemsSource != _pagedVideoFeed)
            {
                LstVideoFeed.ItemsSource = _pagedVideoFeed;
            }

            _hoverPreviewDebounceTimer.Tick += (s, e) =>
            {
                _hoverPreviewDebounceTimer.Stop();
                if (_currentHoveredElement == null || _currentHoveredVideo == null) return;
                if (!_currentHoveredElement.IsMouseOver) return;
                StartHoverPreview(_currentHoveredElement, _currentHoveredVideo);
            };

            _hoverPreviewScrubTimer.Tick += (s, e) =>
            {
                try
                {
                    if (HoverPreviewMedia != null && HoverPreviewMedia.NaturalDuration.HasTimeSpan && HoverPreviewMedia.NaturalDuration.TimeSpan.TotalSeconds > 0)
                    {
                        var cur = HoverPreviewMedia.Position;
                        if (cur >= _hoverPreviewLoopEnd || cur < _hoverPreviewLoopStart)
                        {
                            // Reiniciar al inicio del bucle corto repetitivo
                            HoverPreviewMedia.Position = _hoverPreviewLoopStart;
                            cur = _hoverPreviewLoopStart;
                        }

                        double loopLen = (_hoverPreviewLoopEnd - _hoverPreviewLoopStart).TotalSeconds;
                        if (loopLen > 0 && HoverPreviewProgressBar != null)
                        {
                            double progress = ((cur - _hoverPreviewLoopStart).TotalSeconds / loopLen) * 100.0;
                            HoverPreviewProgressBar.Value = Math.Clamp(progress, 0, 100);
                        }
                    }
                }
                catch { }
            };

            _videoSearchDebounceTimer.Tick += (s, e) =>
            {
                _videoSearchDebounceTimer.Stop();
                RefreshVideoFeed();
            };

            _videoControlsHideTimer.Tick += (s, e) =>
            {
                _videoControlsHideTimer.Stop();
                if (_isVideoPlaying)
                {
                    if (BorderVideoTopBar != null) BorderVideoTopBar.Visibility = Visibility.Collapsed;
                    if (BorderVideoBottomBar != null) BorderVideoBottomBar.Visibility = Visibility.Collapsed;
                    if (_isVideoFullscreen)
                    {
                        Mouse.OverrideCursor = Cursors.None;
                    }
                }
            };

            _videoProgressTimer.Tick += VideoProgressTimer_Tick;

            _videoLibraryService.LibraryChanged += () =>
            {
                Dispatcher.InvokeAsync(RefreshVideoFeed);
            };

            if (_libVLC != null)
            {
                _videoMediaPlayer = new MediaPlayer(_libVLC);
                _videoMediaPlayer.Mute = false;
                _videoMediaPlayer.Volume = Math.Clamp((int)Math.Round(_videoVolume * 1.25), 0, 150);
                EnsureVideoEqualizer();

                _videoMediaPlayer.Playing += (s, ev) =>
                {
                    Dispatcher.InvokeAsync(() =>
                    {
                        _isVideoPlaying = true;
                        ReapplyVolumeWhenAudioStarts(_videoMediaPlayer, () => _videoVolume);
                        if (TxtVideoPlayPauseIcon != null) TxtVideoPlayPauseIcon.Text = "⏸";
                        if (BorderVideoPlayIndicator != null) BorderVideoPlayIndicator.Visibility = Visibility.Collapsed;
                        ApplyVideoFill();
                        ApplyVideoRoundedCorners();
                        EnsureVideoEqualizer();
                        ApplySubtitlePreference();
                    });
                };

                _videoMediaPlayer.Paused += (s, ev) =>
                {
                    Dispatcher.InvokeAsync(() =>
                    {
                        _isVideoPlaying = false;
                        if (TxtVideoPlayPauseIcon != null) TxtVideoPlayPauseIcon.Text = "▶";
                        if (BorderVideoPlayIndicator != null)
                        {
                            TxtVideoPlayIndicatorIcon.Text = "⏸";
                            BorderVideoPlayIndicator.Visibility = Visibility.Visible;
                        }
                        ShowVideoControls();
                    });
                };

                _videoMediaPlayer.Stopped += (s, ev) =>
                {
                    Dispatcher.InvokeAsync(() =>
                    {
                        _isVideoPlaying = false;
                        if (TxtVideoPlayPauseIcon != null) TxtVideoPlayPauseIcon.Text = "▶";
                    });
                };

                _videoMediaPlayer.EndReached += (s, ev) =>
                {
                    Dispatcher.InvokeAsync(() =>
                    {
                        _isVideoPlaying = false;
                        if (TxtVideoPlayPauseIcon != null) TxtVideoPlayPauseIcon.Text = "▶";
                        if (_playingVideo != null)
                        {
                            _videoLibraryService.ClearProgress(_playingVideo);
                            _playingVideo = null; // terminado: ya no hay nada que continuar
                        }
                        // Auto-reproducir siguiente vídeo si autoplay está activo
                        if (_currentVideo != null && _isVideoAutoplay && LstRelatedVideos != null && LstRelatedVideos.Items.Count > 0)
                        {
                            if (LstRelatedVideos.Items[0] is VideoItem nextVideo)
                            {
                                PlayVideo(nextVideo);
                            }
                        }
                    });
                };
            }
        }

        private void EnsureVideoView()
        {
            if (_videoView == null && _videoMediaPlayer != null)
            {
                _videoView = new LibVLCSharp.WPF.VideoView
                {
                    HorizontalAlignment = HorizontalAlignment.Stretch,
                    VerticalAlignment = VerticalAlignment.Stretch
                };
                _videoView.MediaPlayer = _videoMediaPlayer;

                if (VideoControlsOverlay != null)
                {
                    if (VideoControlsOverlay.Parent is Panel p)
                    {
                        p.Children.Remove(VideoControlsOverlay);
                    }
                    else if (VideoControlsOverlay.Parent is ContentControl cc)
                    {
                        cc.Content = null;
                    }
                    _videoView.Content = VideoControlsOverlay;
                }

                VideoPlayerHost.Content = _videoView;
            }
        }

        private void EnsureVideoEqualizer()
        {
            try
            {
                if (_videoMediaPlayer == null) return;
                if (_videoEqualizer == null)
                {
                    _videoEqualizer = new Equalizer();
                }
                // Preamp balanceado (+9.5 dB) para sonido alto, nítido y potente en videos sin distorsión
                _videoEqualizer.SetPreamp(9.5f);
                _videoMediaPlayer.SetEqualizer(_videoEqualizer);
            }
            catch (Exception ex)
            {
                App.LogCrash("EnsureVideoEqualizer", ex);
            }
        }

        private void OpenVideoMode()
        {
            try
            {
                if (_isVideoModeActive) return;

                // Si Radio o Música están activos, cerrarlos sin restaurar la TV
                if (_isRadioModeActive) CloseRadioMode(returnToTv: false);
                if (_isMusicModeActive) CloseMusicMode(returnToTv: false);
                _isVideoModeActive = true;

                // 1. Detener OSD y temporizadores de TV inmediatamente
                _osdTimer.Stop();
                OsdBannerBorder.Visibility = Visibility.Collapsed;
                QuickChannelDrawer.Visibility = Visibility.Collapsed;

                if (_savedPlayerOverlayContent == null && MainPlayer != null && MainPlayer.Content != null)
                {
                    _savedPlayerOverlayContent = MainPlayer.Content;
                    MainPlayer.Content = null;
                }

                // Desactivar y ocultar el HWND de LibVLC (Airspace fix)
                SetVlcOverlayVisible(false);

                if (MainPlayer != null) MainPlayer.Visibility = Visibility.Collapsed;
                if (PlayerBorder != null) PlayerBorder.Visibility = Visibility.Collapsed;
                if (_mediaPlayer != null && _mediaPlayer.Hwnd != IntPtr.Zero)
                {
                    try
                    {
                        ShowWindow(_mediaPlayer.Hwnd, SW_HIDE);
                        EnableWindow(_mediaPlayer.Hwnd, false);
                    }
                    catch { }
                }

                // 2. Transición visual instantánea (0 ms): Colapsar TV y mostrar módulo de vídeos
                EpgMasterLayer.Visibility = Visibility.Collapsed;
                RadioMasterLayer.Visibility = Visibility.Collapsed;
                MusicMasterLayer.Visibility = Visibility.Collapsed;
                VideoMasterLayer.Visibility = Visibility.Visible;

                // 3. Detener stream de televisión en segundo plano sin congelar la UI
                StopTvInBackground();

                // 4. Inicializar módulo de vídeo e inyectar el feed inmediatamente
                InitVideoModule();
                RefreshVideoFeed();

                // Garantizar que la biblioteca esté cargada y refrescada sin bloquear el hilo UI
                _ = Task.Run(async () =>
                {
                    await _videoLibraryService.LoadLibraryAsync();
                    await Dispatcher.InvokeAsync(() =>
                    {
                        if (_isVideoModeActive)
                        {
                            RefreshVideoFeed();
                            SetVlcOverlayVisible(false);
                            RestoreKeyboardFocus();
                        }
                    });
                });

                _ = Dispatcher.InvokeAsync(() =>
                {
                    SetVlcOverlayVisible(false);
                    RestoreKeyboardFocus();
                }, System.Windows.Threading.DispatcherPriority.Loaded);
            }
            catch (Exception ex)
            {
                App.LogCrash("OpenVideoMode", ex);
            }
        }

        private void CloseVideoMode(bool returnToTv = true)
        {
            try
            {
                if (!_isVideoModeActive) return;
                _isVideoModeActive = false;
                FinishVideoProgress();
                _currentVideo = null; // un enlace que aún se esté resolviendo no debe empezar a sonar después
                StopHoverPreview();

                if (_isVideoFullscreen)
                {
                    SetVideoFullscreen(false);
                }

                // Parar vídeo
                _videoProgressTimer.Stop();
                _videoControlsHideTimer.Stop();
                try { _videoMediaPlayer?.Stop(); } catch { }
                _isVideoPlaying = false;

                if (_videoView != null)
                {
                    _videoView.Content = null;
                    VideoPlayerHost.Content = null;
                    try { _videoView.Dispose(); } catch { }
                    _videoView = null;
                }

                if (VideoControlsOverlay != null && VideoControlsOverlay.Parent == null && VideoPlayerContainerGrid != null)
                {
                    VideoPlayerContainerGrid.Children.Add(VideoControlsOverlay);
                }

                VideoMasterLayer.Visibility = Visibility.Collapsed;
                VideoWatchPanel.Visibility = Visibility.Collapsed;
                VideoFeedPanel.Visibility = Visibility.Visible;

                if (returnToTv)
                {
                    if (PlayerBorder != null) PlayerBorder.Visibility = Visibility.Visible;
                    if (MainPlayer != null)
                    {
                        if (_savedPlayerOverlayContent != null)
                        {
                            MainPlayer.Content = _savedPlayerOverlayContent;
                            _savedPlayerOverlayContent = null;
                        }
                        MainPlayer.Visibility = Visibility.Visible;
                    }
                    if (_mediaPlayer != null && _mediaPlayer.Hwnd != IntPtr.Zero)
                    {
                        try
                        {
                            ShowWindow(_mediaPlayer.Hwnd, SW_SHOW);
                            EnableWindow(_mediaPlayer.Hwnd, true);
                        }
                        catch { }
                    }
                    SetVlcOverlayVisible(true);
                    EpgMasterLayer.Visibility = Visibility.Visible;
                    ApplyViewMode();

                    var streamUrl = _tunedChannel?.StreamUrl;
                    if (!string.IsNullOrEmpty(streamUrl))
                    {
                        PlayStream(streamUrl, _tunedChannel?.HttpReferrer, _tunedChannel?.HttpUserAgent);
                    }

                    RestoreKeyboardFocus();
                }
            }
            catch (Exception ex)
            {
                App.LogCrash("CloseVideoMode", ex);
            }
        }

        private void BtnOpenVideoMode_Click(object sender, RoutedEventArgs e)
        {
            OpenVideoMode();
        }

        private void BtnBackToTvFromVideo_Click(object sender, RoutedEventArgs e)
        {
            CloseVideoMode();
        }

        private void RefreshVideoFeed()
        {
            if (LstVideoFeed == null) return;

            StopHoverPreview();
            string query = TxtVideoSearch?.Text?.Trim() ?? "";
            string category = _activeVideoCategory;
            bool favs = _isVideoFavFilter;
            bool history = _isVideoHistoryFilter;
            int qId = ++_videoSearchQueryId;

            Task.Run(() =>
            {
                var list = _videoLibraryService.GetFilteredVideos(query, category, favs, history);
                if (qId != _videoSearchQueryId) return;

                var groups = _videoLibraryService.GetLibraryGroups();

                Dispatcher.InvokeAsync(() =>
                {
                    if (qId != _videoSearchQueryId || LstVideoFeed == null) return;

                    BuildVideoCategoryChips(groups);
                    RefreshContinueRow();
                    _currentFilteredVideos = list;

                    if (LstVideoFeed.ItemsSource != _pagedVideoFeed)
                    {
                        LstVideoFeed.ItemsSource = _pagedVideoFeed;
                    }

                    _pagedVideoFeed.Clear();
                    int initialCount = Math.Min(36, list.Count);
                    for (int i = 0; i < initialCount; i++)
                    {
                        _pagedVideoFeed.Add(list[i]);
                    }

                    if (BorderVideoEmptyNotice != null)
                    {
                        BorderVideoEmptyNotice.Visibility = (list.Count == 0) ? Visibility.Visible : Visibility.Collapsed;
                    }

                    VideoFeedScrollViewer?.ScrollToTop();
                }, DispatcherPriority.Normal);
            });
        }

        /// <summary>Chips de filtro generados desde la biblioteca real: una por carpeta (o "Enlaces web"), con su número de vídeos.</summary>
        private void BuildVideoCategoryChips(List<(string Name, int Count)> groups)
        {
            if (VideoCategoryChipsPanel == null) return;

            // Si la carpeta activa ya no existe (vídeos quitados), volver a "Todos"
            if (_activeVideoCategory != "Todos" && !groups.Any(g => g.Name.Equals(_activeVideoCategory, StringComparison.OrdinalIgnoreCase)))
            {
                _activeVideoCategory = "Todos";
            }

            string signature = string.Join("|", groups.Select(g => $"{g.Name}:{g.Count}")) + "#" + _activeVideoCategory;
            if (signature == _videoChipsSignature) return;
            _videoChipsSignature = signature;

            while (VideoCategoryChipsPanel.Children.Count > 1)
            {
                VideoCategoryChipsPanel.Children.RemoveAt(VideoCategoryChipsPanel.Children.Count - 1);
            }

            foreach (var (name, count) in groups)
            {
                VideoCategoryChipsPanel.Children.Add(new Button
                {
                    Content = $"{name} ({count})",
                    Tag = name,
                    Margin = new Thickness(0, 0, 8, 0),
                    Padding = new Thickness(14, 4, 14, 4),
                    FontSize = 12,
                    Cursor = Cursors.Hand
                });
                ((Button)VideoCategoryChipsPanel.Children[^1]).Click += ChipVideoCategory_Click;
            }

            foreach (var child in VideoCategoryChipsPanel.Children)
            {
                if (child is Button b)
                {
                    bool isCur = (b.Tag as string ?? "").Equals(_activeVideoCategory, StringComparison.OrdinalIgnoreCase);
                    b.Background = isCur ? Brushes.White : new SolidColorBrush(Color.FromRgb(39, 39, 39));
                    b.Foreground = isCur ? new SolidColorBrush(Color.FromRgb(15, 15, 15)) : Brushes.White;
                    b.FontWeight = isCur ? FontWeights.Bold : FontWeights.SemiBold;
                }
            }
        }

        private void LoadMoreVideosToFeed()
        {
            if (_currentFilteredVideos == null || _pagedVideoFeed == null) return;
            if (_pagedVideoFeed.Count >= _currentFilteredVideos.Count) return;

            int toAdd = Math.Min(24, _currentFilteredVideos.Count - _pagedVideoFeed.Count);
            int start = _pagedVideoFeed.Count;
            for (int i = 0; i < toAdd; i++)
            {
                _pagedVideoFeed.Add(_currentFilteredVideos[start + i]);
            }
        }

        private void ChipVideoCategory_Click(object sender, RoutedEventArgs e)
        {
            if (sender is Button btn && btn.Tag is string cat)
            {
                _activeVideoCategory = cat;
                _videoChipsSignature = "";
                _isVideoFavFilter = false;
                _isVideoHistoryFilter = false;

                if (BtnFilterVideoFavs != null) BtnFilterVideoFavs.Background = new SolidColorBrush(Color.FromArgb(34, 255, 255, 255));
                if (BtnFilterVideoHistory != null) BtnFilterVideoHistory.Background = new SolidColorBrush(Color.FromArgb(34, 255, 255, 255));

                // Estilo botones chips
                if (VideoCategoryChipsPanel != null)
                {
                    foreach (var child in VideoCategoryChipsPanel.Children)
                    {
                        if (child is Button b)
                        {
                            bool isCur = b == btn;
                            b.Background = isCur ? Brushes.White : new SolidColorBrush(Color.FromRgb(39, 39, 39));
                            b.Foreground = isCur ? new SolidColorBrush(Color.FromRgb(15, 15, 15)) : Brushes.White;
                            b.FontWeight = isCur ? FontWeights.Bold : FontWeights.SemiBold;
                        }
                    }
                }

                RefreshVideoFeed();
            }
        }

        private void TxtVideoSearch_TextChanged(object sender, TextChangedEventArgs e)
        {
            string txt = TxtVideoSearch.Text;
            if (TxtVideoSearchPlaceholder != null)
            {
                TxtVideoSearchPlaceholder.Visibility = string.IsNullOrEmpty(txt) ? Visibility.Visible : Visibility.Collapsed;
            }
            if (BtnClearVideoSearch != null)
            {
                BtnClearVideoSearch.Visibility = string.IsNullOrEmpty(txt) ? Visibility.Collapsed : Visibility.Visible;
            }

            _videoSearchDebounceTimer.Stop();
            _videoSearchDebounceTimer.Start();
        }

        private void TxtVideoSearch_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Enter)
            {
                _videoSearchDebounceTimer.Stop();
                RefreshVideoFeed();
                e.Handled = true;
            }
            else if (e.Key == Key.Escape)
            {
                _videoSearchDebounceTimer.Stop();
                TxtVideoSearch.Text = "";
                RefreshVideoFeed();
                LstVideoFeed?.Focus();
                e.Handled = true;
            }
        }

        private void BtnClearVideoSearch_Click(object sender, RoutedEventArgs e)
        {
            _videoSearchDebounceTimer.Stop();
            TxtVideoSearch.Text = "";
            TxtVideoSearch.Focus();
            RefreshVideoFeed();
        }

        private void BtnFilterVideoFavs_Click(object sender, RoutedEventArgs e)
        {
            _isVideoFavFilter = !_isVideoFavFilter;
            _isVideoHistoryFilter = false;
            BtnFilterVideoFavs.Background = _isVideoFavFilter ? new SolidColorBrush(Color.FromArgb(80, 255, 190, 11)) : new SolidColorBrush(Color.FromArgb(34, 255, 255, 255));
            if (BtnFilterVideoHistory != null) BtnFilterVideoHistory.Background = new SolidColorBrush(Color.FromArgb(34, 255, 255, 255));
            RefreshVideoFeed();
        }

        private void BtnFilterVideoHistory_Click(object sender, RoutedEventArgs e)
        {
            _isVideoHistoryFilter = !_isVideoHistoryFilter;
            _isVideoFavFilter = false;
            BtnFilterVideoHistory.Background = _isVideoHistoryFilter ? new SolidColorBrush(Color.FromArgb(80, 255, 0, 51)) : new SolidColorBrush(Color.FromArgb(34, 255, 255, 255));
            if (BtnFilterVideoFavs != null) BtnFilterVideoFavs.Background = new SolidColorBrush(Color.FromArgb(34, 255, 255, 255));
            RefreshVideoFeed();
        }

        private void VideoCard_MouseDown(object sender, MouseButtonEventArgs e)
        {
            StopHoverPreview();
            if (sender is FrameworkElement fe && fe.DataContext is VideoItem video)
            {
                PlayVideo(video);
            }
        }

        private void VideoRelatedRow_MouseDown(object sender, MouseButtonEventArgs e)
        {
            StopHoverPreview();
            if (sender is FrameworkElement fe && fe.DataContext is VideoItem video)
            {
                PlayVideo(video);
            }
        }

        private void VideoThumbnail_MouseEnter(object sender, MouseEventArgs e)
        {
            if (sender is FrameworkElement fe && fe.DataContext is VideoItem video)
            {
                _hoverPreviewDebounceTimer.Stop();
                _currentHoveredElement = fe;
                _currentHoveredVideo = video;
                _hoverPreviewDebounceTimer.Start();
            }
        }

        private void VideoThumbnail_MouseLeave(object sender, MouseEventArgs e)
        {
            _hoverPreviewDebounceTimer.Stop();
            StopHoverPreview();
        }

        private void VideoFeedScrollViewer_ScrollChanged(object sender, ScrollChangedEventArgs e)
        {
            if (Math.Abs(e.VerticalChange) > 1 || Math.Abs(e.HorizontalChange) > 1)
            {
                StopHoverPreview();
            }

            // Paginación infinita fluida conforme se hace scroll
            if (e.VerticalOffset + e.ViewportHeight >= e.ExtentHeight - 350)
            {
                LoadMoreVideosToFeed();
            }
        }

        private void StartHoverPreview(FrameworkElement target, VideoItem video)
        {
            if (target == null || video == null || string.IsNullOrWhiteSpace(video.VideoUrl)) return;
            if (HoverVideoPreviewPopup == null || HoverPreviewMedia == null || VideoMasterGridRow2 == null) return;

            try
            {
                if (!target.IsLoaded || !target.IsVisible) return;

                // Calcular posición de la miniatura relativa al Grid contenedor principal
                Point pos = target.TranslatePoint(new Point(0, 0), VideoMasterGridRow2);
                HoverVideoPreviewPopup.Width = target.ActualWidth;
                HoverVideoPreviewPopup.Height = target.ActualHeight;
                HoverVideoPreviewPopup.Margin = new Thickness(pos.X, pos.Y, 0, 0);

                if (HoverPreviewProgressBar != null) HoverPreviewProgressBar.Value = 0;

                // Configurar cámara rápida sin audio estilo YouTube (2.5x speed)
                HoverPreviewMedia.SpeedRatio = 2.5;
                HoverPreviewMedia.IsMuted = true;

                // Bucle corto por defecto de 5 segundos
                _hoverPreviewLoopStart = TimeSpan.Zero;
                _hoverPreviewLoopEnd = TimeSpan.FromSeconds(5);

                if (File.Exists(video.VideoUrl))
                {
                    HoverPreviewMedia.Source = new Uri(video.VideoUrl);
                    HoverVideoPreviewPopup.Visibility = Visibility.Visible;
                    HoverPreviewMedia.Play();
                    _hoverPreviewScrubTimer.Start();
                }
                else if (Uri.TryCreate(video.VideoUrl, UriKind.Absolute, out var uri) &&
                         (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps) &&
                         !video.VideoUrl.Contains("youtube.com", StringComparison.OrdinalIgnoreCase) &&
                         !video.VideoUrl.Contains("youtu.be", StringComparison.OrdinalIgnoreCase))
                {
                    HoverPreviewMedia.Source = uri;
                    HoverVideoPreviewPopup.Visibility = Visibility.Visible;
                    HoverPreviewMedia.Play();
                    _hoverPreviewScrubTimer.Start();
                }
            }
            catch
            {
                StopHoverPreview();
            }
        }

        private void StopHoverPreview()
        {
            try
            {
                _hoverPreviewDebounceTimer.Stop();
                _hoverPreviewScrubTimer.Stop();

                if (HoverVideoPreviewPopup != null)
                {
                    HoverVideoPreviewPopup.Visibility = Visibility.Collapsed;
                }
                if (HoverPreviewMedia != null)
                {
                    HoverPreviewMedia.Stop();
                    HoverPreviewMedia.Source = null;
                }
                if (HoverPreviewProgressBar != null)
                {
                    HoverPreviewProgressBar.Value = 0;
                }
            }
            catch { }

            _currentHoveredElement = null;
            _currentHoveredVideo = null;
        }

        private void HoverPreviewMedia_MediaOpened(object sender, RoutedEventArgs e)
        {
            try
            {
                if (HoverPreviewMedia == null) return;
                HoverPreviewMedia.SpeedRatio = 2.5; // Cámara rápida estilo YouTube
                HoverPreviewMedia.IsMuted = true;   // Sin audio

                if (HoverPreviewMedia.NaturalDuration.HasTimeSpan)
                {
                    var total = HoverPreviewMedia.NaturalDuration.TimeSpan;
                    // Bucle corto repetitivo de 5 segundos
                    double startSec = total.TotalSeconds > 20 ? Math.Min(total.TotalSeconds * 0.1, 15) : 0;
                    _hoverPreviewLoopStart = TimeSpan.FromSeconds(startSec);
                    double durationSec = Math.Min(5.0, Math.Max(2.0, total.TotalSeconds - startSec));
                    _hoverPreviewLoopEnd = _hoverPreviewLoopStart + TimeSpan.FromSeconds(durationSec);

                    HoverPreviewMedia.Position = _hoverPreviewLoopStart;
                }
            }
            catch { }
        }

        private void HoverPreviewMedia_MediaEnded(object sender, RoutedEventArgs e)
        {
            try
            {
                if (HoverPreviewMedia != null)
                {
                    HoverPreviewMedia.Position = _hoverPreviewLoopStart;
                    HoverPreviewMedia.Play();
                }
            }
            catch { }
        }

        private void HoverPreviewMedia_MediaFailed(object sender, ExceptionRoutedEventArgs e)
        {
            StopHoverPreview();
        }

        private void BtnVideoStar_Click(object sender, RoutedEventArgs e)
        {
            if (sender is FrameworkElement fe && fe.DataContext is VideoItem video)
            {
                e.Handled = true;
                _videoLibraryService.ToggleFavorite(video);
                // Solo hace falta recargar la lista si se está viendo el filtro de favoritos
                if (_isVideoFavFilter) RefreshVideoFeed();
            }
        }

        // --- Menú contextual de las tarjetas de vídeo ---
        private static VideoItem? VideoFromMenu(object sender) =>
            (sender as FrameworkElement)?.DataContext as VideoItem;

        private void MenuVideoPlay_Click(object sender, RoutedEventArgs e)
        {
            if (VideoFromMenu(sender) is VideoItem v) PlayVideo(v);
        }

        private void MenuVideoOpenFolder_Click(object sender, RoutedEventArgs e)
        {
            if (VideoFromMenu(sender) is VideoItem v) OpenVideoLocation(v);
        }

        private void MenuVideoCopyPath_Click(object sender, RoutedEventArgs e)
        {
            if (VideoFromMenu(sender) is VideoItem v) CopyVideoPath(v);
        }

        private void MenuVideoRemove_Click(object sender, RoutedEventArgs e)
        {
            if (VideoFromMenu(sender) is VideoItem v)
            {
                _videoLibraryService.RemoveVideo(v);
            }
        }

        private void BtnWatchOpenFolder_Click(object sender, RoutedEventArgs e)
        {
            if (_currentVideo != null) OpenVideoLocation(_currentVideo);
        }

        private static void OpenVideoLocation(VideoItem video)
        {
            if (!video.IsLocalFile) return;
            try
            {
                if (File.Exists(video.VideoUrl))
                {
                    System.Diagnostics.Process.Start("explorer.exe", $"/select,\"{video.VideoUrl}\"");
                }
                else
                {
                    MessageBox.Show($"No se encuentra el archivo:\n{video.VideoUrl}\n\nEs posible que la unidad esté desconectada o que el archivo se haya movido.",
                        "Player Videos", MessageBoxButton.OK, MessageBoxImage.Warning);
                }
            }
            catch (Exception ex)
            {
                App.LogCrash("OpenVideoLocation", ex);
            }
        }

        private static void CopyVideoPath(VideoItem video)
        {
            if (string.IsNullOrWhiteSpace(video.VideoUrl)) return;
            try
            {
                Clipboard.SetText(video.VideoUrl);
                MessageBox.Show(video.IsLocalFile ? "Ruta del archivo copiada al portapapeles." : "Enlace del vídeo copiado al portapapeles.",
                    "Player Videos", MessageBoxButton.OK, MessageBoxImage.Information);
            }
            catch { }
        }

        private void PlayVideo(VideoItem video)
        {
            if (video == null || string.IsNullOrWhiteSpace(video.VideoUrl)) return;
            StopHoverPreview();
            InitVideoModule();

            if (video.IsLocalFile && !File.Exists(video.VideoUrl))
            {
                MessageBox.Show($"No se encuentra el archivo:\n{video.VideoUrl}\n\nEs posible que la unidad esté desconectada o que el archivo se haya movido.\nPuedes quitarlo de la biblioteca con clic derecho sobre la tarjeta.",
                    "Player Videos", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            FinishVideoProgress(); // el que estaba abierto se queda donde iba
            _currentVideo = video;
            _videoDurationSaved = false;
            _videoLibraryService.AddToHistory(video);

            // Cambiar a la vista Watch
            VideoFeedPanel.Visibility = Visibility.Collapsed;
            VideoWatchPanel.Visibility = Visibility.Visible;
            UpdatePlayerBoxProportions();

            // Actualizar datos en pantalla
            TxtWatchTitle.Text = video.Title;
            TxtOverlayVideoTitle.Text = video.Title;
            TxtWatchChannelName.Text = video.ChannelTitle;
            TxtWatchSourceKind.Text = video.IsLocalFile ? "Carpeta local" : "Enlace web";
            LoadSafeImage(ImgWatchChannelAvatar, video.ChannelAvatarUrl);
            TxtWatchStats.Text = string.Join(" • ", new[] { video.ViewsStr, video.PublishedAtStr }.Where(s => !string.IsNullOrWhiteSpace(s)));
            TxtWatchCategoryBadge.Text = video.Category;
            TxtWatchDescription.Text = video.Description;
            _ = LoadMovieInfoAsync(video);
            TxtWatchCopyLabel.Text = video.IsLocalFile ? "📋 Copiar ruta" : "📋 Copiar enlace";
            BtnWatchOpenFolder.Visibility = video.IsLocalFile ? Visibility.Visible : Visibility.Collapsed;

            TxtWatchFavIcon.Text = video.StarIcon;
            TxtWatchFavText.Text = video.IsFavorite ? "Guardado" : "Guardar";

            // Siguientes vídeos: continuación de la misma carpeta (series/sagas) y luego el resto de la biblioteca
            LstRelatedVideos.ItemsSource = _videoLibraryService.GetRelatedVideos(video, 20);

            // Iniciar reproducción
            // Páginas web (YouTube, Vimeo...): primero obtener el enlace real con yt-dlp
            if (!video.IsLocalFile && WebVideoResolver.NeedsResolving(video.VideoUrl))
            {
                _ = ResolveAndPlayWebVideoAsync(video);
            }
            else
            {
                StartVideoMedia(video.VideoUrl, null, video.IsLocalFile);
            }
        }

        /// <summary>Resuelve un enlace web con yt-dlp, completa su ficha (título, miniatura, duración) y lo reproduce.</summary>
        private async Task ResolveAndPlayWebVideoAsync(VideoItem video)
        {
            try
            {
                EnsureVideoView();
                try { _videoMediaPlayer?.Stop(); } catch { }
            }
            catch { }
            TxtVideoTimeDisplay.Text = "Obteniendo vídeo...";
            ShowVideoControls();

            if (!await EnsureWebVideoToolAsync())
            {
                TxtVideoTimeDisplay.Text = "Sin yt-dlp no se pueden reproducir enlaces web";
                return;
            }

            try
            {
                var info = await WebVideoResolver.ResolveAsync(video.VideoUrl);
                _videoLibraryService.UpdateWebVideoInfo(video, info);
                if (_currentVideo != video) return; // el usuario ya eligió otro vídeo

                TxtWatchTitle.Text = video.Title;
                TxtOverlayVideoTitle.Text = video.Title;
                TxtWatchDescription.Text = video.Description;
                StartVideoMedia(info.StreamUrls[0], info.StreamUrls.Count > 1 ? info.StreamUrls[1] : null, isLocal: false);
            }
            catch (Exception ex)
            {
                App.LogInfo("WebVideo", $"No se pudo resolver {video.VideoUrl}: {ex.Message}");
                if (_currentVideo == video)
                {
                    TxtVideoTimeDisplay.Text = "No se pudo reproducir el enlace";
                    MessageBox.Show($"No se pudo reproducir este enlace.\n\n{ex.Message}", "Player Videos", MessageBoxButton.OK, MessageBoxImage.Warning);
                }
            }
        }

        /// <summary>
        /// yt-dlp es necesario para YouTube y otras webs. Si falta, se ofrece descargarlo del repositorio oficial.
        /// </summary>
        private async Task<bool> EnsureWebVideoToolAsync()
        {
            if (WebVideoResolver.IsToolInstalled) return true;

            var answer = MessageBox.Show(
                "Para reproducir vídeos de YouTube y otras webs, Player TV PC necesita la herramienta gratuita yt-dlp " +
                "(unos 18 MB, desde su repositorio oficial en github.com/yt-dlp).\n\n¿Descargarla ahora?",
                "Player Videos", MessageBoxButton.YesNo, MessageBoxImage.Question);
            if (answer != MessageBoxResult.Yes) return false;

            try
            {
                var progress = new Progress<string>(msg => TxtVideoTimeDisplay.Text = msg);
                await WebVideoResolver.DownloadToolAsync(progress);
                return true;
            }
            catch (Exception ex)
            {
                App.LogCrash("DownloadYtDlp", ex);
                MessageBox.Show($"No se pudo descargar yt-dlp.\n\n{ex.Message}", "Player Videos", MessageBoxButton.OK, MessageBoxImage.Warning);
                return false;
            }
        }

        /// <param name="audioUrl">Pista de audio separada (YouTube sirve vídeo y audio por separado en alta calidad)</param>
        private void StartVideoMedia(string url, string? audioUrl, bool isLocal)
        {
            try
            {
                EnsureVideoView();
                try { _videoMediaPlayer?.Stop(); } catch { }
                _activeVideoMedia?.Dispose();

                if (_libVLC == null) return;
                var media = new Media(_libVLC, url, isLocal ? FromType.FromPath : FromType.FromLocation);
                media.AddOption(":network-caching=600");
                media.AddOption(":live-caching=600");
                media.AddOption(":clock-jitter=0");

                _playingVideo = _currentVideo;
                var progress = _playingVideo == null ? null : _videoLibraryService.GetProgress(_playingVideo);
                if (progress != null)
                {
                    long startMs = Math.Max(0, progress.PositionMs - ResumeRewindMs);
                    media.AddOption(FormattableString.Invariant($":start-time={startMs / 1000.0:0.###}"));
                }
                BtnVideoFromStart.Visibility = progress != null ? Visibility.Visible : Visibility.Collapsed;
                if (isLocal) AttachSubtitleFiles(media, url);

                if (!string.IsNullOrWhiteSpace(audioUrl))
                {
                    media.AddOption($":input-slave={audioUrl}");
                }
                _activeVideoMedia = media;

                EnsureVideoEqualizer();
                if (_videoMediaPlayer != null)
                {
                    _videoMediaPlayer.Mute = false;
                    _videoMediaPlayer.Volume = Math.Clamp((int)Math.Round(_videoVolume * 1.25), 0, 150);
                    _videoMediaPlayer.Play(media);
                }

                if (TxtVideoPlayPauseIcon != null) TxtVideoPlayPauseIcon.Text = "⏸";
                ApplyVideoFill();
                ApplyVideoRoundedCorners();

                SliderVideoSeek.Value = 0;
                TxtVideoTimeDisplay.Text = "0:00 / 0:00";
                _videoProgressTimer.Start();
                ShowVideoControls();
            }
            catch (Exception ex)
            {
                App.LogCrash("StartVideoMedia", ex);
            }
        }

        private void CloseWatchPage()
        {
            FinishVideoProgress();
            _currentVideo = null; // un enlace que aún se esté resolviendo no debe empezar a sonar después
            if (_isVideoFullscreen)
            {
                SetVideoFullscreen(false);
            }

            try { _videoMediaPlayer?.Stop(); } catch { }
            _isVideoPlaying = false;
            _videoProgressTimer.Stop();
            _videoControlsHideTimer.Stop();

            if (_videoView != null)
            {
                _videoView.Content = null;
                VideoPlayerHost.Content = null;
                try { _videoView.Dispose(); } catch { }
                _videoView = null;
            }

            if (VideoControlsOverlay != null && VideoControlsOverlay.Parent == null && VideoPlayerContainerGrid != null)
            {
                VideoPlayerContainerGrid.Children.Add(VideoControlsOverlay);
            }

            VideoWatchPanel.Visibility = Visibility.Collapsed;
            VideoFeedPanel.Visibility = Visibility.Visible;
            RefreshContinueRow();
            RestoreKeyboardFocus();
        }

        private void BtnCloseWatchPage_Click(object sender, RoutedEventArgs e)
        {
            if (_isVideoFullscreen)
            {
                SetVideoFullscreen(false);
            }
            else
            {
                CloseWatchPage();
            }
        }

        private void ToggleVideoPlayPause()
        {
            if (_videoMediaPlayer == null) return;
            if (_videoMediaPlayer.IsPlaying)
            {
                _videoMediaPlayer.Pause();
            }
            else
            {
                // VLC no reanuda un vídeo terminado: se abre de nuevo, desde el principio
                if (_videoMediaPlayer.State == VLCState.Ended && _currentVideo != null) PlayVideo(_currentVideo);
                else _videoMediaPlayer.Play();
            }
        }

        private void BtnVideoPlayPause_Click(object sender, RoutedEventArgs e)
        {
            ToggleVideoPlayPause();
        }

        private void VideoPlayer_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (e.ClickCount == 2)
            {
                ToggleVideoFullscreen();
                e.Handled = true;
                return;
            }
            ToggleVideoPlayPause();
            e.Handled = true;
        }

        private void ShowVideoControls()
        {
            if (BorderVideoTopBar != null) BorderVideoTopBar.Visibility = Visibility.Visible;
            if (BorderVideoBottomBar != null) BorderVideoBottomBar.Visibility = Visibility.Visible;
            Mouse.OverrideCursor = null;

            _videoControlsHideTimer.Stop();
            if (_isVideoPlaying)
            {
                _videoControlsHideTimer.Start();
            }
        }

        private void HideVideoControlsImmediate()
        {
            _videoControlsHideTimer.Stop();
            if (BorderVideoTopBar != null) BorderVideoTopBar.Visibility = Visibility.Collapsed;
            if (BorderVideoBottomBar != null) BorderVideoBottomBar.Visibility = Visibility.Collapsed;
            if (_isVideoFullscreen)
            {
                Mouse.OverrideCursor = Cursors.None;
            }
        }

        private void VideoControlsOverlay_MouseEnter(object sender, MouseEventArgs e)
        {
            ShowVideoControls();
        }

        private void VideoControlsOverlay_MouseMove(object sender, MouseEventArgs e)
        {
            ShowVideoControls();
        }

        private void VideoControlsOverlay_MouseLeave(object sender, MouseEventArgs e)
        {
            HideVideoControlsImmediate();
        }

        private void BottomBar_MouseEnter(object sender, MouseEventArgs e)
        {
            _videoControlsHideTimer.Stop();
        }

        private void BottomBar_MouseLeave(object sender, MouseEventArgs e)
        {
            if (_isVideoPlaying)
            {
                _videoControlsHideTimer.Start();
            }
        }

        private void UpdatePlayerBoxProportions()
        {
            if (_isVideoFullscreen || VideoWatchPanel.Visibility != Visibility.Visible) return;
            try
            {
                double panelWidth = VideoWatchPanel.ActualWidth;
                double panelHeight = VideoWatchPanel.ActualHeight > 200 ? VideoWatchPanel.ActualHeight : ActualHeight - 120;

                // En pantallas grandes / maximizadas:
                // El espacio sobrante agranda el listado lateral de recomendados estilo YouTube
                // y el cuadro del reproductor conserva más altura y proporción ("más cuadrado", sin achatarse)
                if (_isVideoCinemaMode)
                {
                    // Modo Cine: la barra lateral permanece oculta
                }
                else if (panelWidth >= 1600)
                {
                    double sidebarWidth = Math.Clamp(panelWidth * 0.32, 480, 620);
                    ColVideoWatchSidebar.Width = new GridLength(sidebarWidth);
                }
                else if (panelWidth >= 1250)
                {
                    double sidebarWidth = Math.Clamp(panelWidth * 0.30, 420, 520);
                    ColVideoWatchSidebar.Width = new GridLength(sidebarWidth);
                }
                else if (panelWidth >= 950)
                {
                    ColVideoWatchSidebar.Width = new GridLength(390);
                }
                else
                {
                    ColVideoWatchSidebar.Width = new GridLength(340);
                }

                double colWidth = GridVideoPlayerColumn.ActualWidth;
                if (colWidth <= 100)
                {
                    double sideWidth = ColVideoWatchSidebar.Width.IsAbsolute ? ColVideoWatchSidebar.Width.Value : 400;
                    colWidth = Math.Max(200, panelWidth - sideWidth);
                }

                double availableWidth = colWidth - 32; // margen 16 a cada lado
                if (availableWidth > 200)
                {
                    // Relación exacta 16:9 de YouTube (altura = ancho * 9 / 16)
                    double idealHeight = Math.Round(availableWidth * (9.0 / 16.0));
                    
                    // Permitir mayor altura en pantalla grande para que el cuadro del vídeo tenga cuerpo y no se vea achatado
                    double maxHeight = Math.Max(320, panelHeight - 140);
                    double finalHeight = Math.Clamp(idealHeight, 260, maxHeight);

                    RowPlayerBox.Height = new GridLength(finalHeight);
                }
            }
            catch { }
        }

        private void GridVideoPlayerColumn_SizeChanged(object sender, SizeChangedEventArgs e)
        {
            UpdatePlayerBoxProportions();
            ApplyVideoFill();
            ApplyVideoRoundedCorners();
        }

        private void VideoWatchPanel_SizeChanged(object sender, SizeChangedEventArgs e)
        {
            UpdatePlayerBoxProportions();
            ApplyVideoFill();
            ApplyVideoRoundedCorners();
        }

        private void VideoPlayerContainer_SizeChanged(object sender, SizeChangedEventArgs e)
        {
            ApplyVideoFill();
            ApplyVideoRoundedCorners();
        }

        private void ApplyVideoFill()
        {
            if (_videoMediaPlayer == null) return;
            try
            {
                if (_currentVideoScaleOption == 0) // Proporción Natural / Original (Ajuste Perfecto Sin Deformar, Estilo YouTube)
                {
                    _videoMediaPlayer.AspectRatio = null;
                    _videoMediaPlayer.Scale = 0;
                }
                else if (_currentVideoScaleOption == 1) // 16:9 Panorámico
                {
                    _videoMediaPlayer.AspectRatio = "16:9";
                    _videoMediaPlayer.Scale = 0;
                }
                else // Llenar todo el contenedor
                {
                    double w = VideoPlayerContainer.ActualWidth;
                    double h = VideoPlayerContainer.ActualHeight;
                    if (w > 50 && h > 50)
                    {
                        int iw = (int)Math.Round(w);
                        int ih = (int)Math.Round(h);
                        _videoMediaPlayer.AspectRatio = $"{iw}:{ih}";
                        _videoMediaPlayer.Scale = 0;
                    }
                    else
                    {
                        _videoMediaPlayer.AspectRatio = null;
                        _videoMediaPlayer.Scale = 0;
                    }
                }
            }
            catch (Exception ex)
            {
                App.LogInfo("ApplyVideoFill", ex.Message);
            }
        }

        private void ApplyVideoRoundedCorners()
        {
            try
            {
                if (_videoMediaPlayer == null) return;
                IntPtr hwnd = _videoMediaPlayer.Hwnd;
                if (hwnd == IntPtr.Zero) return;

                if (_isVideoFullscreen)
                {
                    SetWindowRgn(hwnd, IntPtr.Zero, true);
                }
                else
                {
                    int w = (int)Math.Round(VideoPlayerContainer.ActualWidth);
                    int h = (int)Math.Round(VideoPlayerContainer.ActualHeight);
                    if (w > 50 && h > 50)
                    {
                        IntPtr rgn = CreateRoundRectRgn(0, 0, w + 1, h + 1, 32, 32);
                        if (rgn != IntPtr.Zero)
                        {
                            SetWindowRgn(hwnd, rgn, true);
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                App.LogInfo("ApplyVideoRoundedCorners", ex.Message);
            }
        }

        private void ToggleVideoFullscreen()
        {
            SetVideoFullscreen(!_isVideoFullscreen);
        }

        private void SetVideoFullscreen(bool fullscreen)
        {
            if (_isVideoFullscreen == fullscreen) return;
            _isVideoFullscreen = fullscreen;

            if (_isVideoFullscreen)
            {
                _prevVideoWindowState = WindowState;
                WindowState = WindowState.Maximized;

                RowVideoHeader.Height = new GridLength(0);
                RowVideoChips.Height = new GridLength(0);

                SetVideoSidebarVisible(false);

                RowPlayerInfo.Height = new GridLength(0);
                if (VideoInfoScrollViewer != null) VideoInfoScrollViewer.Visibility = Visibility.Collapsed;

                RowPlayerBox.Height = new GridLength(1, GridUnitType.Star);

                VideoPlayerContainer.Margin = new Thickness(0);
                VideoPlayerContainer.CornerRadius = new CornerRadius(0);

                if (TxtVideoFullscreenIcon != null)
                {
                    TxtVideoFullscreenIcon.Text = "🗗";
                }
                if (BtnVideoFullscreen != null)
                {
                    BtnVideoFullscreen.ToolTip = "Salir de Pantalla Completa (ESC / F / Doble clic)";
                }
            }
            else
            {
                Mouse.OverrideCursor = null;

                RowVideoHeader.Height = GridLength.Auto;
                RowVideoChips.Height = GridLength.Auto;

                SetVideoSidebarVisible(!_isVideoCinemaMode);

                RowPlayerInfo.Height = new GridLength(1, GridUnitType.Star);
                if (VideoInfoScrollViewer != null) VideoInfoScrollViewer.Visibility = Visibility.Visible;

                UpdatePlayerBoxProportions();

                VideoPlayerContainer.Margin = new Thickness(16, 8, 16, 8);
                VideoPlayerContainer.CornerRadius = new CornerRadius(16);

                if (TxtVideoFullscreenIcon != null)
                {
                    TxtVideoFullscreenIcon.Text = "⛶";
                }
                if (BtnVideoFullscreen != null)
                {
                    BtnVideoFullscreen.ToolTip = "Pantalla Completa (F / Doble clic)";
                }

                if (_prevVideoWindowState != WindowState.Maximized)
                {
                    WindowState = _prevVideoWindowState;
                }
            }

            ApplyVideoFill();
            ApplyVideoRoundedCorners();
            ShowVideoControls();
        }

        private void VideoProgressTimer_Tick(object? sender, EventArgs e)
        {
            if (_isVideoSeeking || _videoMediaPlayer == null) return;

            long time = _videoMediaPlayer.Time;
            long length = _videoMediaPlayer.Length;

            if (length > 0)
            {
                TrackVideoProgress(time, length);

                // Guardar la duración real del vídeo la primera vez que el reproductor la conoce
                if (!_videoDurationSaved && _currentVideo != null)
                {
                    _videoDurationSaved = true;
                    _videoLibraryService.UpdateDuration(_currentVideo, length);
                }

                double pct = (double)time / length * 100.0;
                SliderVideoSeek.Value = Math.Clamp(pct, 0, 100);
                TxtVideoTimeDisplay.Text = $"{FormatVideoTime(time)} / {FormatVideoTime(length)}";
            }
        }

        internal static string FormatVideoTime(long ms)
        {
            var ts = TimeSpan.FromMilliseconds(Math.Max(0, ms));
            return ts.TotalHours >= 1 ? $"{(int)ts.TotalHours:00}:{ts:mm\\:ss}" : ts.ToString(@"mm\:ss");
        }

        private void SliderVideoSeek_PreviewMouseDown(object sender, MouseButtonEventArgs e)
        {
            _isVideoSeeking = true;
        }

        private void SliderVideoSeek_PreviewMouseUp(object sender, MouseButtonEventArgs e)
        {
            _isVideoSeeking = false;
            ApplyVideoSeek();
        }

        private void SliderVideoSeek_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
        {
            if (_isVideoSeeking)
            {
                ApplyVideoSeek();
            }
        }

        private void ApplyVideoSeek()
        {
            if (_videoMediaPlayer == null || _videoMediaPlayer.Length <= 0) return;
            float pos = (float)(SliderVideoSeek.Value / 100.0);
            _videoMediaPlayer.Position = Math.Clamp(pos, 0f, 1f);
        }

        private void SeekVideoRelative(long msDelta)
        {
            if (_videoMediaPlayer == null || _videoMediaPlayer.Length <= 0) return;
            long target = Math.Clamp(_videoMediaPlayer.Time + msDelta, 0, _videoMediaPlayer.Length);
            _videoMediaPlayer.Time = target;
        }

        private void ToggleVideoMute()
        {
            if (_videoMediaPlayer == null) return;
            _videoMediaPlayer.Mute = !_videoMediaPlayer.Mute;
            if (TxtVideoMuteIcon != null)
            {
                TxtVideoMuteIcon.Text = _videoMediaPlayer.Mute ? "🔇" : "🔊";
            }
        }

        private void BtnVideoMute_Click(object sender, RoutedEventArgs e)
        {
            ToggleVideoMute();
        }

        private void SliderVideoVolume_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
        {
            _videoVolume = (int)SliderVideoVolume.Value;
            if (_videoMediaPlayer != null)
            {
                _videoMediaPlayer.Mute = false;
                _videoMediaPlayer.Volume = Math.Clamp((int)Math.Round(_videoVolume * 1.25), 0, 150);
            }
            if (TxtVideoMuteIcon != null) TxtVideoMuteIcon.Text = "🔊";
        }

        private void AdjustVideoVolume(int delta)
        {
            if (SliderVideoVolume == null) return;
            SliderVideoVolume.Value = Math.Clamp(SliderVideoVolume.Value + delta, 0, 100);
        }

        private void VideoPlayer_MouseWheel(object sender, MouseWheelEventArgs e)
        {
            if (_isVideoModeActive && _videoMediaPlayer != null)
            {
                int delta = (e.Delta > 0) ? 5 : -5;
                AdjustVideoVolume(delta);
                e.Handled = true;
            }
        }

        private void BtnVideoNext_Click(object sender, RoutedEventArgs e)
        {
            if (LstRelatedVideos != null && LstRelatedVideos.Items.Count > 0)
            {
                if (LstRelatedVideos.Items[0] is VideoItem nextVideo)
                {
                    PlayVideo(nextVideo);
                }
            }
        }

        private void BtnVideoAutoplay_Click(object sender, RoutedEventArgs e)
        {
            _isVideoAutoplay = !_isVideoAutoplay;
            if (BorderAutoplayThumb != null && BorderAutoplayTrack != null)
            {
                BorderAutoplayThumb.HorizontalAlignment = _isVideoAutoplay ? HorizontalAlignment.Right : HorizontalAlignment.Left;
                BorderAutoplayTrack.Background = _isVideoAutoplay
                    ? new SolidColorBrush(Color.FromArgb(77, 255, 255, 255))
                    : new SolidColorBrush(Color.FromArgb(30, 255, 255, 255));
            }
            if (BtnVideoAutoplay != null)
            {
                BtnVideoAutoplay.ToolTip = _isVideoAutoplay ? "Reproducción automática (activada)" : "Reproducción automática (desactivada)";
            }
        }

        private void BtnVideoSettings_Click(object sender, RoutedEventArgs e)
        {
            _currentVideoSpeedIndex = (_currentVideoSpeedIndex + 1) % _videoSpeeds.Length;
            float speed = _videoSpeeds[_currentVideoSpeedIndex];
            _videoMediaPlayer?.SetRate(speed);
            if (BtnVideoSettings != null)
            {
                BtnVideoSettings.ToolTip = $"Velocidad: {speed:0.##}x (clic para cambiar)";
            }
        }

        private void BtnVideoScaleMode_Click(object sender, RoutedEventArgs e)
        {
            _currentVideoScaleOption = (_currentVideoScaleOption + 1) % 3;
            ApplyVideoFill();
            if (BtnVideoScaleMode != null)
            {
                string desc = _currentVideoScaleOption switch
                {
                    0 => "Proporción Original (Ajuste Perfecto Sin Deformar)",
                    1 => "16:9 Panorámico",
                    _ => "Estirar a Todo el Contenedor"
                };
                BtnVideoScaleMode.ToolTip = $"Ajuste de Vídeo: {desc}";
            }
        }

        private void BtnVideoMiniPlayer_Click(object sender, RoutedEventArgs e)
        {
            // Modo Cine: ocultar la barra lateral y dar todo el ancho al reproductor
            _isVideoCinemaMode = !_isVideoCinemaMode;
            SetVideoSidebarVisible(!_isVideoCinemaMode);
            if (BtnVideoMiniPlayer != null)
            {
                BtnVideoMiniPlayer.ToolTip = _isVideoCinemaMode ? "Salir de Modo Cine (mostrar barra lateral)" : "Modo Cine (ocultar barra lateral)";
            }
            UpdatePlayerBoxProportions();
            ApplyVideoFill();
            ApplyVideoRoundedCorners();
        }

        private void SetVideoSidebarVisible(bool visible)
        {
            // MinWidth debe ser 0: con MinWidth > 0 la columna seguía ocupando espacio vacío al "ocultarla"
            ColVideoWatchSidebar.MinWidth = 0;
            ColVideoWatchSidebar.MaxWidth = visible ? 640 : 0;
            ColVideoWatchSidebar.Width = new GridLength(visible ? 440 : 0);
            if (VideoWatchSidebarBorder != null) VideoWatchSidebarBorder.Visibility = visible ? Visibility.Visible : Visibility.Collapsed;
        }

        private void BtnVideoFullscreen_Click(object sender, RoutedEventArgs e)
        {
            ToggleVideoFullscreen();
        }

        private void BtnWatchLike_Click(object sender, RoutedEventArgs e)
        {
            if (_currentVideo != null)
            {
                if (!_currentVideo.IsLiked)
                {
                    _currentVideo.Likes++;
                    _currentVideo.IsLiked = true;
                }
                else
                {
                    _currentVideo.Likes = Math.Max(0, _currentVideo.Likes - 1);
                    _currentVideo.IsLiked = false;
                }
                TxtWatchLike.Text = _currentVideo.LikeButtonText;
            }
        }

        private void BtnWatchFavorite_Click(object sender, RoutedEventArgs e)
        {
            if (_currentVideo != null)
            {
                _videoLibraryService.ToggleFavorite(_currentVideo);
                TxtWatchFavIcon.Text = _currentVideo.StarIcon;
                TxtWatchFavText.Text = _currentVideo.IsFavorite ? "Guardado" : "Guardar";
            }
        }

        private void BtnWatchCopyUrl_Click(object sender, RoutedEventArgs e)
        {
            if (_currentVideo != null) CopyVideoPath(_currentVideo);
        }

        private const double VideoCardMinWidth = 300;
        private const double VideoCardMargin = 12;
        private const double VideoCardListInset = 8;

        /// <summary>Ancho de tarjeta para llenar la fila sin dejar hueco a la derecha.</summary>
        internal static double VideoCardWidthFor(double availableWidth)
        {
            int columns = Math.Max(1, (int)(availableWidth / (VideoCardMinWidth + VideoCardMargin)));
            return Math.Floor(availableWidth / columns - VideoCardMargin);
        }

        private void LstVideoFeed_SizeChanged(object sender, SizeChangedEventArgs e)
        {
            // La lista reserva unos píxeles propios: sin este margen, la última columna no cabe y baja de fila
            UpdateVideoCardSize(e.NewSize.Width - VideoCardListInset);
        }

        private void UpdateVideoCardSize(double availableWidth)
        {
            double width = availableWidth > 0 ? VideoCardWidthFor(availableWidth) : 315;
            if (Resources["VideoCardWidth"] is double current && current == width) return;
            Resources["VideoCardWidth"] = width;
            Resources["VideoCardThumbHeight"] = Math.Round(width * 9 / 16);
        }

        private void BtnVideoAddMenu_Click(object sender, RoutedEventArgs e)
        {
            var menu = new ContextMenu { PlacementTarget = BtnVideoAddMenu, Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom };

            var scan = new MenuItem { Header = "📁 Escanear carpeta o disco..." };
            scan.Click += (s, args) => BtnScanFolderVideos_Click(sender, e);
            menu.Items.Add(scan);

            var files = new MenuItem { Header = "🎬 Abrir archivo(s)..." };
            files.Click += (s, args) => BtnOpenLocalVideo_Click(sender, e);
            menu.Items.Add(files);

            var url = new MenuItem { Header = "🔗 Pegar enlace (URL)..." };
            url.Click += (s, args) => BtnAddVideoUrl_Click(sender, e);
            menu.Items.Add(url);

            menu.IsOpen = true;
        }

        private void BtnAddVideoUrl_Click(object sender, RoutedEventArgs e)
        {
            TxtModalVideoUrl.Text = "";
            TxtModalVideoTitle.Text = "";
            VideoUrlModalGrid.Visibility = Visibility.Visible;
            TxtModalVideoUrl.Focus();
        }

        private void BtnCloseVideoUrlModal_Click(object sender, RoutedEventArgs e)
        {
            VideoUrlModalGrid.Visibility = Visibility.Collapsed;
        }

        private void BtnConfirmPlayVideoUrl_Click(object sender, RoutedEventArgs e)
        {
            var newVideo = CreateWebVideoFromModal();
            if (newVideo == null) return;

            _videoLibraryService.AddCustomVideo(newVideo);
            VideoUrlModalGrid.Visibility = Visibility.Collapsed;
            PlayVideo(newVideo);
        }

        private async void BtnAddVideoUrlToLibrary_Click(object sender, RoutedEventArgs e)
        {
            var newVideo = CreateWebVideoFromModal();
            if (newVideo == null) return;

            _videoLibraryService.AddCustomVideo(newVideo);
            VideoUrlModalGrid.Visibility = Visibility.Collapsed;

            // Completar título, miniatura y duración en segundo plano
            if (WebVideoResolver.NeedsResolving(newVideo.VideoUrl) && await EnsureWebVideoToolAsync())
            {
                try
                {
                    var info = await WebVideoResolver.ResolveAsync(newVideo.VideoUrl);
                    _videoLibraryService.UpdateWebVideoInfo(newVideo, info);
                }
                catch (Exception ex)
                {
                    App.LogInfo("WebVideo", $"No se pudo obtener la información de {newVideo.VideoUrl}: {ex.Message}");
                    MessageBox.Show($"El enlace se agregó a la biblioteca, pero no se pudo obtener su información:\n\n{ex.Message}",
                        "Player Videos", MessageBoxButton.OK, MessageBoxImage.Warning);
                }
            }
        }

        /// <summary>Valida el enlace del diálogo y crea su ficha (el título real se obtiene después con yt-dlp).</summary>
        private VideoItem? CreateWebVideoFromModal()
        {
            string url = TxtModalVideoUrl.Text.Trim();
            if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) || (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
            {
                MessageBox.Show("Pega un enlace válido que empiece por http:// o https://", "Player Videos", MessageBoxButton.OK, MessageBoxImage.Warning);
                return null;
            }

            string customTitle = TxtModalVideoTitle.Text.Trim();
            return new VideoItem
            {
                Id = "custom_" + Guid.NewGuid().ToString("N"),
                // Sin título propio se usa el enlace hasta que yt-dlp devuelva el real
                Title = string.IsNullOrWhiteSpace(customTitle) ? url : customTitle,
                Description = $"Enlace: {url}",
                VideoUrl = url,
                ThumbnailUrl = "",
                ChannelTitle = "Enlaces web",
                ChannelAvatarUrl = "",
                DurationStr = "Online",
                ViewsStr = uri.Host.Replace("www.", ""),
                Category = "Enlaces web",
                PublishedAtStr = DateTime.Now.ToString("dd/MM/yyyy"),
                ResolutionBadge = "Web"
            };
        }

        private void BtnOpenLocalVideo_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                var dlg = new Microsoft.Win32.OpenFileDialog
                {
                    Title = "Seleccionar Archivos de Vídeo",
                    Filter = "Archivos de Vídeo (*.mp4;*.mkv;*.avi;*.mov;*.webm;*.ts;*.flv;*.wmv;*.m4v)|*.mp4;*.mkv;*.avi;*.mov;*.webm;*.ts;*.flv;*.wmv;*.m4v|Todos los archivos (*.*)|*.*",
                    Multiselect = true
                };

                if (dlg.ShowDialog() == true && dlg.FileNames.Length > 0)
                {
                    int count = 0;
                    VideoItem? firstItem = null;
                    foreach (var file in dlg.FileNames)
                    {
                        var item = VideoLibraryService.CreateLocalVideoItem(file);
                        _videoLibraryService.AddCustomVideo(item);
                        if (firstItem == null) firstItem = item;
                        count++;
                    }

                    RefreshVideoFeed();

                    if (count == 1 && firstItem != null)
                    {
                        PlayVideo(firstItem);
                    }
                    else
                    {
                        MessageBox.Show($"Se agregaron {count} vídeos a la biblioteca.", "Vídeos Agregados", MessageBoxButton.OK, MessageBoxImage.Information);
                    }
                }
            }
            catch (Exception ex)
            {
                App.LogCrash("BtnOpenLocalVideo", ex);
            }
        }

        private async void BtnScanFolderVideos_Click(object sender, RoutedEventArgs e)
        {
            // Evitar dos escaneos simultáneos sobre la misma biblioteca
            if (_isVideoScanning)
            {
                MessageBox.Show("Ya hay un escaneo en curso. Espera a que termine.", "Escaneo de Vídeos", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            try
            {
                var dialog = new Microsoft.Win32.OpenFolderDialog
                {
                    Title = "Seleccionar carpeta o disco local para escanear vídeos",
                    Multiselect = false
                };

                if (dialog.ShowDialog() == true && !string.IsNullOrWhiteSpace(dialog.FolderName))
                {
                    string folder = dialog.FolderName;
                    if (BorderVideoScanStatus != null) BorderVideoScanStatus.Visibility = Visibility.Visible;
                    if (TxtVideoScanStatus != null) TxtVideoScanStatus.Text = $"Escaneando '{folder}' en busca de vídeos...";

                    var progress = new Progress<int>(count =>
                    {
                        if (TxtVideoScanStatus != null)
                        {
                            TxtVideoScanStatus.Text = $"Escaneando '{folder}'... {count} vídeos encontrados";
                        }
                    });

                    int added;
                    _isVideoScanning = true;
                    try
                    {
                        added = await _videoLibraryService.ScanFolderOrDriveAsync(folder, progress);
                    }
                    finally
                    {
                        _isVideoScanning = false;
                    }
                    if (BorderVideoScanStatus != null) BorderVideoScanStatus.Visibility = Visibility.Collapsed;
                    RefreshVideoFeed();

                    if (added > 0)
                    {
                        MessageBox.Show($"Escaneo finalizado con éxito.\nSe agregaron {added} nuevos vídeos a la biblioteca desde:\n{folder}", "Escaneo de Vídeos", MessageBoxButton.OK, MessageBoxImage.Information);
                    }
                    else
                    {
                        MessageBox.Show($"Escaneo completado.\nTodos los vídeos de esta carpeta ya se encontraban en la biblioteca.\nNo se requirió añadir nuevos archivos.", "Escaneo de Vídeos", MessageBoxButton.OK, MessageBoxImage.Information);
                    }
                }
            }
            catch (Exception ex)
            {
                App.LogCrash("BtnScanFolderVideos_Click", ex);
                if (BorderVideoScanStatus != null) BorderVideoScanStatus.Visibility = Visibility.Collapsed;
            }
        }

        #endregion
    }
}

