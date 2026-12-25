using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using PlayerTvPC.Models;
using PlayerTvPC.Services;

namespace PlayerTvPC
{
    /// <summary>Listas de favoritos de música: menú del corazón, barra lateral y vista de cada lista.</summary>
    public partial class MainWindow
    {
        private MusicPlaylistStore? _playlistStore;

        private MusicPlaylistStore PlaylistStore => _playlistStore ??= new MusicPlaylistStore(Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "PlayerTvPC", "music_playlists.json"));

        /// <summary>Marca las canciones que están en alguna lista y dibuja la barra lateral.</summary>
        private void InitMusicPlaylists()
        {
            var inLists = new HashSet<string>(PlaylistStore.Playlists.SelectMany(p => p.TrackPaths), StringComparer.OrdinalIgnoreCase);
            foreach (var track in _allMusicTracks)
            {
                track.IsInPlaylist = inLists.Contains(track.FilePath);
            }
            RenderPlaylistSidebar();
        }

        private List<MusicTrack> TracksOfPlaylist(MusicPlaylist playlist)
        {
            var byPath = new Dictionary<string, MusicTrack>(StringComparer.OrdinalIgnoreCase);
            foreach (var track in _allMusicTracks) byPath[track.FilePath] = track;

            // Una canción cuyo archivo ya no está en la biblioteca se conserva en la lista, pero no se muestra
            return playlist.TrackPaths.Where(byPath.ContainsKey).Select(p => byPath[p]).ToList();
        }

        private List<MusicTrack>? CurrentDetailTracks() => _currentDetailContext switch
        {
            MusicAlbum album => album.Tracks,
            MusicArtist artist => artist.Tracks,
            MusicPlaylist playlist => TracksOfPlaylist(playlist),
            Services.MusicMix mix => mix.Tracks,
            _ => null
        };

        // --- Menú del corazón ---
        private void ShowTrackListsMenu(MusicTrack track, UIElement placementTarget)
        {
            var menu = new ContextMenu { PlacementTarget = placementTarget, Placement = PlacementMode.Bottom };
            AddTrackListsItems(menu, track);
            menu.IsOpen = true;
        }

        private void AddTrackListsItems(ContextMenu menu, MusicTrack track)
        {
            var favorites = new MenuItem { Header = "♥ Canciones favoritas", IsChecked = track.IsFavorite };
            favorites.Click += (_, _) => ToggleTrackFavorite(track);
            menu.Items.Add(favorites);

            foreach (var playlist in PlaylistStore.Playlists)
            {
                var captured = playlist;
                var header = new StackPanel { Orientation = Orientation.Horizontal };
                header.Children.Add(new TextBlock { Text = "♥", Foreground = HeartBrush(playlist), Margin = new Thickness(0, 0, 6, 0) });
                header.Children.Add(new TextBlock { Text = playlist.Name });
                var item = new MenuItem { Header = header, IsChecked = PlaylistStore.Contains(playlist, track.FilePath) };
                item.Click += (_, _) => TogglePlaylistTrack(captured, track);
                menu.Items.Add(item);
            }

            menu.Items.Add(new Separator());

            var create = new MenuItem { Header = "＋ Nueva lista..." };
            create.Click += (_, _) =>
            {
                var playlist = CreatePlaylistWithPrompt();
                if (playlist != null) TogglePlaylistTrack(playlist, track);
            };
            menu.Items.Add(create);
        }

        private void TogglePlaylistTrack(MusicPlaylist playlist, MusicTrack track)
        {
            PlaylistStore.Toggle(playlist, track.FilePath);
            track.IsInPlaylist = PlaylistStore.IsInAnyPlaylist(track.FilePath);
            UpdatePlayerHeart();
            RenderPlaylistSidebar();
            if (_activeMusicView == "detail" && _currentDetailContext == playlist) RefreshPlaylistDetail(playlist);
        }

        private void UpdatePlayerHeart()
        {
            if (_currentMusicTrack == null) return;
            TxtMusicFavIcon.Text = _currentMusicTrack.FavIcon;
            TxtMusicFavIcon.Foreground = _currentMusicTrack.HasHeart ? CreateFrozenBrush(255, 29, 185, 84) : (SolidColorBrush)Application.Current.FindResource("TextMutedBrush");
        }

        // --- Crear, renombrar y eliminar ---
        private MusicPlaylist? CreatePlaylistWithPrompt()
        {
            string? name = PromptPlaylistName("Nueva lista", string.Empty);
            if (name == null) return null;

            var playlist = PlaylistStore.Create(name);
            if (playlist == null)
            {
                MessageBox.Show(this, $"Ya existe una lista llamada \"{name.Trim()}\".", "Player Music", MessageBoxButton.OK, MessageBoxImage.Information);
                return null;
            }
            RenderPlaylistSidebar();
            return playlist;
        }

        private void RenamePlaylist(MusicPlaylist playlist)
        {
            string? name = PromptPlaylistName("Renombrar lista", playlist.Name);
            if (name == null) return;

            if (!PlaylistStore.Rename(playlist, name))
            {
                MessageBox.Show(this, $"Ya existe una lista llamada \"{name.Trim()}\".", "Player Music", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }
            RenderPlaylistSidebar();
            if (_activeMusicView == "detail" && _currentDetailContext == playlist) RefreshPlaylistDetail(playlist);
        }

        private void DeletePlaylist(MusicPlaylist playlist)
        {
            var answer = MessageBox.Show(this,
                $"¿Eliminar la lista \"{playlist.Name}\"?\nLas canciones no se borran de tu biblioteca.",
                "Player Music", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No);
            if (answer != MessageBoxResult.Yes) return;

            bool wasOpen = _activeMusicView == "detail" && _currentDetailContext == playlist;
            PlaylistStore.Delete(playlist);
            InitMusicPlaylists();
            UpdatePlayerHeart();
            if (wasOpen) SwitchMusicView(_previousMusicView ?? "home");
        }

        /// <returns>El nombre escrito; null si se canceló o está vacío.</returns>
        private string? PromptPlaylistName(string title, string current)
        {
            var box = new TextBox
            {
                Text = current,
                FontSize = 14,
                Padding = new Thickness(8, 6, 8, 6),
                Background = CreateFrozenBrush(255, 26, 34, 51),
                Foreground = Brushes.White,
                CaretBrush = Brushes.White,
                BorderBrush = CreateFrozenBrush(255, 29, 185, 84),
                Margin = new Thickness(0, 0, 0, 14)
            };
            var ok = new Button { Content = "Aceptar", IsDefault = true, Width = 90, Height = 30, Margin = new Thickness(0, 0, 8, 0) };
            var cancel = new Button { Content = "Cancelar", IsCancel = true, Width = 90, Height = 30 };
            var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
            buttons.Children.Add(ok);
            buttons.Children.Add(cancel);

            var panel = new StackPanel { Margin = new Thickness(16) };
            panel.Children.Add(box);
            panel.Children.Add(buttons);

            var dialog = new Window
            {
                Title = title,
                Owner = this,
                Width = 380,
                SizeToContent = SizeToContent.Height,
                ResizeMode = ResizeMode.NoResize,
                WindowStartupLocation = WindowStartupLocation.CenterOwner,
                ShowInTaskbar = false,
                Background = CreateFrozenBrush(255, 13, 17, 27),
                Content = panel
            };
            ok.Click += (_, _) => dialog.DialogResult = true;
            dialog.Loaded += (_, _) =>
            {
                box.Focus();
                box.SelectAll();
            };

            return dialog.ShowDialog() == true && !string.IsNullOrWhiteSpace(box.Text) ? box.Text : null;
        }

        private static Brush HeartBrush(MusicPlaylist playlist)
        {
            try
            {
                var color = (Color)ColorConverter.ConvertFromString(playlist.Color);
                return CreateFrozenBrush(color.A, color.R, color.G, color.B);
            }
            catch (FormatException)
            {
                return Brushes.White;
            }
        }

        // --- Barra lateral ---
        private void BtnNewMusicPlaylist_Click(object sender, RoutedEventArgs e)
        {
            var playlist = CreatePlaylistWithPrompt();
            if (playlist != null) ShowPlaylistDetail(playlist);
        }

        private void RenderPlaylistSidebar()
        {
            if (PnlMusicPlaylists == null) return;
            PnlMusicPlaylists.Children.Clear();

            foreach (var playlist in PlaylistStore.Playlists)
            {
                var captured = playlist;
                var icon = new Border
                {
                    Width = 24,
                    Height = 24,
                    CornerRadius = new CornerRadius(6),
                    Margin = new Thickness(0, 0, 8, 0),
                    Background = CreateFrozenBrush(26, 255, 255, 255),
                    Child = new TextBlock { Text = "♥", Foreground = HeartBrush(playlist), FontSize = 15, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center }
                };
                var name = new TextBlock
                {
                    Text = $"{playlist.Name} ({playlist.TrackPaths.Count})",
                    FontSize = 12,
                    FontWeight = FontWeights.SemiBold,
                    VerticalAlignment = VerticalAlignment.Center,
                    TextTrimming = TextTrimming.CharacterEllipsis,
                    MaxWidth = 150,
                    Foreground = Brushes.White
                };
                var content = new StackPanel { Orientation = Orientation.Horizontal };
                content.Children.Add(icon);
                content.Children.Add(name);

                var button = new Button
                {
                    Content = content,
                    Tag = playlist,
                    ToolTip = playlist.Name,
                    Margin = new Thickness(0, 0, 0, 4),
                    Padding = new Thickness(6, 4, 6, 4),
                    HorizontalContentAlignment = HorizontalAlignment.Left,
                    Cursor = Cursors.Hand,
                    BorderThickness = new Thickness(1)
                };
                bool active = _activeMusicView == "detail" && _currentDetailContext == playlist;
                HighlightNavButton(button, active);
                name.Foreground = Brushes.White;
                button.Click += (_, _) => ShowPlaylistDetail(captured);

                var menu = new ContextMenu();
                var rename = new MenuItem { Header = "Renombrar..." };
                rename.Click += (_, _) => RenamePlaylist(captured);
                var delete = new MenuItem { Header = "Eliminar lista" };
                delete.Click += (_, _) => DeletePlaylist(captured);
                menu.Items.Add(rename);
                menu.Items.Add(delete);
                button.ContextMenu = menu;

                PnlMusicPlaylists.Children.Add(button);
            }
        }

        // --- Vista de la lista ---
        private void ShowPlaylistDetail(MusicPlaylist playlist)
        {
            _albumParentArtist = null;
            TxtMusicBackFromDetail.Text = "Volver a la Biblioteca";
            _currentDetailContext = playlist;
            TxtDetailBadge.Text = "LISTA";
            if (PnlArtistAlbumsSection != null) PnlArtistAlbumsSection.Visibility = Visibility.Collapsed;

            SwitchMusicView("detail");
            RefreshPlaylistDetail(playlist);
            RenderPlaylistSidebar();
        }

        private void RefreshPlaylistDetail(MusicPlaylist playlist)
        {
            var tracks = TracksOfPlaylist(playlist);
            for (int i = 0; i < tracks.Count; i++) tracks[i].DisplayIndex = i + 1;

            TxtDetailTitle.Text = playlist.Name;
            TxtDetailSubtitle.Text = tracks.Count == 1 ? "1 canción" : $"{tracks.Count} canciones";
            ImgDetailBigCover.Source = MusicThumbnailCache.GetThumbnail(tracks.FirstOrDefault(t => !string.IsNullOrEmpty(t.CoverArtPath))?.CoverArtPath, 300);
            LstDetailTracks.ItemsSource = tracks;
        }
    }
}
