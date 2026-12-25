using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Threading;
using PlayerTvPC.Models;

namespace PlayerTvPC
{
    /// <summary>Control remoto USB (tipo Fire TV): flechas, OK, Volver, Inicio, Menú, multimedia y volumen; sin números ni letras.</summary>
    public partial class MainWindow
    {
        internal enum RemoteContext { Tv, Guide, Video, Music, Radio }

        private const int WM_APPCOMMAND = 0x0319;

        private Popup? _remoteMenuPopup;
        private StackPanel? _remoteMenuPanel;
        private readonly List<(string Label, Action Run)> _remoteMenuItems = new();
        private int _remoteMenuIndex;
        private ListBoxItem? _remoteHighlightedItem;

        private static readonly DropShadowEffect RemoteSelectionGlow = CreateRemoteSelectionGlow();

        private static DropShadowEffect CreateRemoteSelectionGlow()
        {
            var glow = new DropShadowEffect { Color = Color.FromRgb(0, 210, 255), BlurRadius = 16, ShadowDepth = 0, Opacity = 1 };
            glow.Freeze();
            return glow;
        }

        private RemoteContext CurrentRemoteContext =>
            _isVideoModeActive ? RemoteContext.Video :
            _isMusicModeActive ? RemoteContext.Music :
            _isRadioModeActive ? RemoteContext.Radio :
            _isGuideOpen ? RemoteContext.Guide : RemoteContext.Tv;

        /// <summary>Traduce cada botón del control a la tecla que ya entiende el modo actual.</summary>
        internal static Key MapRemoteKey(Key key, RemoteContext context)
        {
            switch (key)
            {
                case Key.BrowserBack:
                case Key.Back:
                    return Key.Escape;

                case Key.Select:
                    return Key.Enter;

                case Key.MediaPlayPause:
                case Key.Play:
                case Key.Pause:
                    return Key.Space;

                case Key.PageUp:
                    return context == RemoteContext.Tv ? Key.Up : key;

                case Key.PageDown:
                    return context == RemoteContext.Tv ? Key.Down : key;

                // Retroceder / avanzar: anterior o siguiente según el modo (canal, emisora, canción o 5 s de vídeo)
                case Key.MediaPreviousTrack:
                    return context switch
                    {
                        RemoteContext.Guide => Key.PageUp,
                        RemoteContext.Video or RemoteContext.Music => Key.Left,
                        _ => Key.Up
                    };

                case Key.MediaNextTrack:
                    return context switch
                    {
                        RemoteContext.Guide => Key.PageDown,
                        RemoteContext.Video or RemoteContext.Music => Key.Right,
                        _ => Key.Down
                    };

                default:
                    return key;
            }
        }

        private static bool IsRemoteMenuKey(Key key) => key == Key.Apps || key == Key.BrowserHome;

        private bool IsAnyModalOpen =>
            PlaylistModalGrid.Visibility == Visibility.Visible ||
            VideoUrlModalGrid?.Visibility == Visibility.Visible ||
            RadioPlaylistModalGrid?.Visibility == Visibility.Visible;

        /// <returns>true si la tecla ya quedó atendida aquí</returns>
        private bool TryHandleRemoteKey(object sender, KeyEventArgs e)
        {
            if (Keyboard.FocusedElement is TextBoxBase || Keyboard.FocusedElement is PasswordBox) return false;

            Key key = e.Key == Key.System ? e.SystemKey : e.Key;

            // Algunos controles envían Alt+Izquierda como Volver
            if (e.Key == Key.System)
            {
                if (key != Key.Left) return false;
                key = Key.BrowserBack;
            }

            if (key < Key.A || key > Key.Z)
            {
                App.LogInfo("RemoteKey", key.ToString());
            }

            if (_remoteMenuPopup?.IsOpen == true)
            {
                HandleRemoteMenuKey(MapRemoteKey(key, RemoteContext.Radio));
                e.Handled = true;
                return true;
            }

            if (IsRemoteMenuKey(key))
            {
                if (!IsAnyModalOpen) OpenRemoteMenu();
                e.Handled = true;
                return true;
            }

            Key target = MapRemoteKey(key, CurrentRemoteContext);
            if (target == e.Key) return false;

            var args = new KeyEventArgs(e.KeyboardDevice, e.InputSource, e.Timestamp, target) { RoutedEvent = e.RoutedEvent };
            Window_PreviewKeyDown(sender, args);
            e.Handled = args.Handled;
            return true;
        }

        // Teclas como retroceder y avanzar pueden llegar solo como WM_APPCOMMAND, sin pulsación de tecla
        private IntPtr RemoteAppCommandHook(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            if (msg != WM_APPCOMMAND) return IntPtr.Zero;

            int command = (int)((lParam.ToInt64() >> 16) & 0xFFF);
            Key key = command switch
            {
                1 => Key.BrowserBack,
                7 => Key.BrowserHome,
                11 => Key.MediaNextTrack,
                12 => Key.MediaPreviousTrack,
                14 or 46 or 47 => Key.MediaPlayPause,
                49 => Key.MediaNextTrack,
                50 => Key.MediaPreviousTrack,
                _ => Key.None
            };
            if (key == Key.None) return IntPtr.Zero;

            var source = PresentationSource.FromVisual(this);
            if (source == null) return IntPtr.Zero;

            App.LogInfo("RemoteKey", $"APPCOMMAND {command}");
            var args = new KeyEventArgs(Keyboard.PrimaryDevice, source, Environment.TickCount, key) { RoutedEvent = Keyboard.PreviewKeyDownEvent };
            Window_PreviewKeyDown(this, args);
            handled = true;
            return (IntPtr)1;
        }

        // --- Listas de vídeos y música ---
        private static void ScrollListItemIntoView(ListBox list)
        {
            if (list.SelectedItem != null) list.ScrollIntoView(list.SelectedItem);
        }

        private void HighlightRemoteSelection(ListBox list)
        {
            if (_remoteHighlightedItem != null) _remoteHighlightedItem.Effect = null;
            ScrollListItemIntoView(list);
            list.UpdateLayout();
            _remoteHighlightedItem = list.ItemContainerGenerator.ContainerFromIndex(list.SelectedIndex) as ListBoxItem;
            if (_remoteHighlightedItem != null) _remoteHighlightedItem.Effect = RemoteSelectionGlow;
        }

        private void MoveRemoteSelection(ListBox list, int delta)
        {
            if (list.Items.Count == 0) return;
            list.SelectedIndex = list.SelectedIndex < 0 ? 0 : Math.Clamp(list.SelectedIndex + delta, 0, list.Items.Count - 1);
            HighlightRemoteSelection(list);
        }

        private bool HandleVideoRemoteNavigation(Key key)
        {
            if (VideoWatchPanel.Visibility == Visibility.Visible)
            {
                if (key != Key.Enter) return false;
                ToggleVideoFullscreen();
                return true;
            }

            if (LstVideoFeed == null) return false;
            if (HandleContinueRowNavigation(key)) return true;

            switch (key)
            {
                case Key.Left: MoveRemoteSelection(LstVideoFeed, -1); return true;
                case Key.Right: MoveRemoteSelection(LstVideoFeed, 1); return true;
                case Key.Up: MoveRemoteSelection(LstVideoFeed, -VideoFeedColumns()); return true;
                case Key.Down: MoveRemoteSelection(LstVideoFeed, VideoFeedColumns()); return true;
                case Key.Enter:
                    if (LstVideoFeed.SelectedItem is VideoItem video)
                    {
                        StopHoverPreview();
                        PlayVideo(video);
                    }
                    else
                    {
                        MoveRemoteSelection(LstVideoFeed, 0);
                    }
                    return true;
                default:
                    return false;
            }
        }

        private int VideoFeedColumns()
        {
            var first = LstVideoFeed.ItemContainerGenerator.ContainerFromIndex(0) as FrameworkElement;
            if (first == null || first.ActualWidth <= 0) return 1;
            double itemWidth = first.ActualWidth + first.Margin.Left + first.Margin.Right;
            return Math.Max(1, (int)(LstVideoFeed.ActualWidth / itemWidth));
        }

        private ListBox? ActiveMusicTrackList()
        {
            if (ViewMusicFavorites?.Visibility == Visibility.Visible) return LstFavoriteTracksView;
            if (ViewMusicTracks?.Visibility == Visibility.Visible) return LstAllTracksView;
            if (ViewMusicFolders?.Visibility == Visibility.Visible) return LstFolderTracksView;
            if (ViewMusicDetail?.Visibility == Visibility.Visible) return LstDetailTracks;
            if (ViewMusicHome?.Visibility == Visibility.Visible) return LstHomeTracks;
            return null;
        }

        private bool HandleMusicRemoteNavigation(Key key)
        {
            if (_activeMusicView == "queue") return HandleQueueRemoteNavigation(key);

            // Volver (Esc) en un álbum o artista recorre el mismo camino que el botón de la pantalla
            if (key == Key.Escape && _activeMusicView == "detail")
            {
                BtnMusicBackFromDetail_Click(this, new RoutedEventArgs());
                return true;
            }

            var list = ActiveMusicTrackList();
            if (list == null) return false;

            switch (key)
            {
                case Key.Up: MoveRemoteSelection(list, -1); return true;
                case Key.Down: MoveRemoteSelection(list, 1); return true;
                case Key.Enter:
                    if (list.SelectedItem is MusicTrack track) PlayOrToggleTrack(track, list);
                    else MoveRemoteSelection(list, 0);
                    return true;
                default:
                    return false;
            }
        }

        // --- Menú del control remoto ---
        // Popup: tiene ventana propia, así que se ve encima del vídeo y de cualquier modo
        private void EnsureRemoteMenu()
        {
            if (_remoteMenuPopup != null) return;

            _remoteMenuPanel = new StackPanel { Margin = new Thickness(12) };
            _remoteMenuPopup = new Popup
            {
                AllowsTransparency = true,
                StaysOpen = true,
                Placement = PlacementMode.Center,
                PlacementTarget = this,
                Child = new Border
                {
                    Width = 380,
                    Background = CreateFrozenBrush(235, 10, 13, 21),
                    BorderBrush = CyanStaticBrush,
                    BorderThickness = new Thickness(1),
                    CornerRadius = new CornerRadius(12),
                    Child = _remoteMenuPanel
                }
            };
        }

        private void OpenRemoteMenu()
        {
            EnsureRemoteMenu();
            BuildRemoteMenuItems();
            _remoteMenuIndex = 0;
            RenderRemoteMenu();
            _remoteMenuPopup!.IsOpen = true;
        }

        private void CloseRemoteMenu()
        {
            if (_remoteMenuPopup != null) _remoteMenuPopup.IsOpen = false;
            RestoreKeyboardFocus();
        }

        private void BuildRemoteMenuItems()
        {
            _remoteMenuItems.Clear();

            if (_isMusicModeActive)
            {
                if (_currentMusicTrack != null)
                {
                    _remoteMenuItems.Add(("💿 Ir al álbum que suena", GoToCurrentTrackAlbum));
                }
                if (ActiveMusicTrackList()?.SelectedItem is MusicTrack selected)
                {
                    _remoteMenuItems.Add(("＋ Añadir la elegida a la cola", () => EnqueueTracks(new[] { selected }, next: false)));
                }
                _remoteMenuItems.Add(("📑 Música: ver la cola", () => { if (_activeMusicView != "queue") ToggleMusicQueueView(); }));
                _remoteMenuItems.Add(("🏠 Música: inicio", () => SwitchMusicView("home")));
                _remoteMenuItems.Add(("🎵 Música: canciones", () => SwitchMusicView("tracks")));
                _remoteMenuItems.Add(("📁 Música: carpetas", () => SwitchMusicView("folders")));
                _remoteMenuItems.Add(("♥ Música: favoritas", () => SwitchMusicView("favorites")));
                _remoteMenuItems.Add(("🔀 Música: aleatorio", ToggleMusicShuffle));
                _remoteMenuItems.Add(("♡ Música: marcar la actual", () => ToggleTrackFavorite(_currentMusicTrack)));
            }
            else if (_isVideoModeActive)
            {
                if (VideoWatchPanel.Visibility == Visibility.Visible)
                {
                    _remoteMenuItems.Add(("⭐ Vídeo: guardar / quitar", () => BtnWatchFavorite_Click(this, new RoutedEventArgs())));
                }
                else
                {
                    _remoteMenuItems.Add(("⭐ Vídeos: favoritos", () => BtnFilterVideoFavs_Click(this, new RoutedEventArgs())));
                    _remoteMenuItems.Add(("🕒 Vídeos: historial", () => BtnFilterVideoHistory_Click(this, new RoutedEventArgs())));
                }
            }
            else if (!_isRadioModeActive && _tunedChannel != null)
            {
                _remoteMenuItems.Add(("⭐ Canal: marcar favorito", () => _favoritesManager.ToggleFavorite(_tunedChannel)));
                _remoteMenuItems.Add(("🖼 Canal: formato de imagen", () => { CycleScaleMode(); ShowOsd(); }));
            }

            _remoteMenuItems.Add(("📺 Televisión", ReturnToTv));
            _remoteMenuItems.Add(("📋 Guía EPG", () => { ReturnToTv(); RunAfterModeChange(() => { if (!_isGuideOpen) OpenEpg(); }); }));
            _remoteMenuItems.Add(("☰ Lista de canales", () =>
            {
                ReturnToTv();
                RunAfterModeChange(() => { if (QuickChannelDrawer.Visibility != Visibility.Visible) ToggleQuickDrawer(); });
            }));
            _remoteMenuItems.Add(("📻 Radio", OpenRadioMode));
            _remoteMenuItems.Add(("🎶 Música", OpenMusicMode));
            _remoteMenuItems.Add(("🎬 Vídeos", OpenVideoMode));
        }

        private void ReturnToTv()
        {
            if (_isVideoModeActive) CloseVideoMode();
            else if (_isMusicModeActive) CloseMusicMode();
            else if (_isRadioModeActive) CloseRadioMode();
            else if (_isGuideOpen) CloseEpg();
        }

        private void RunAfterModeChange(Action action) => Dispatcher.InvokeAsync(action, DispatcherPriority.Background);

        private void RenderRemoteMenu()
        {
            if (_remoteMenuPanel == null) return;
            _remoteMenuPanel.Children.Clear();

            for (int i = 0; i < _remoteMenuItems.Count; i++)
            {
                bool selected = i == _remoteMenuIndex;
                int index = i;
                var row = new Border
                {
                    Padding = new Thickness(14, 10, 14, 10),
                    Margin = new Thickness(0, 2, 0, 2),
                    CornerRadius = new CornerRadius(8),
                    Cursor = Cursors.Hand,
                    Background = selected ? DrawerRowTunedBrush : Brushes.Transparent,
                    BorderBrush = selected ? CyanStaticBrush : Brushes.Transparent,
                    BorderThickness = new Thickness(1),
                    Child = new TextBlock
                    {
                        Text = _remoteMenuItems[i].Label,
                        Foreground = Brushes.White,
                        FontSize = 16,
                        FontWeight = selected ? FontWeights.Bold : FontWeights.Normal
                    }
                };
                row.MouseLeftButtonUp += (_, _) =>
                {
                    _remoteMenuIndex = index;
                    RunRemoteMenuSelection();
                };
                _remoteMenuPanel.Children.Add(row);
            }
        }

        private void HandleRemoteMenuKey(Key key)
        {
            switch (key)
            {
                case Key.Up:
                    _remoteMenuIndex = (_remoteMenuIndex - 1 + _remoteMenuItems.Count) % _remoteMenuItems.Count;
                    RenderRemoteMenu();
                    break;
                case Key.Down:
                    _remoteMenuIndex = (_remoteMenuIndex + 1) % _remoteMenuItems.Count;
                    RenderRemoteMenu();
                    break;
                case Key.Enter:
                    RunRemoteMenuSelection();
                    break;
                case Key.Escape:
                case Key.Apps:
                case Key.BrowserHome:
                    CloseRemoteMenu();
                    break;
            }
        }

        private void RunRemoteMenuSelection()
        {
            var action = _remoteMenuItems[_remoteMenuIndex].Run;
            CloseRemoteMenu();
            QuickChannelDrawer.Visibility = Visibility.Collapsed;
            action();
        }
    }
}
