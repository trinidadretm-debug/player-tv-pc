using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using PlayerTvPC.Models;

namespace PlayerTvPC
{
    /// <summary>Pantalla de Inicio de Música: saludo, accesos rápidos, secciones con datos reales y resultados de búsqueda.</summary>
    public partial class MainWindow
    {
        private const int HomeCarouselSize = 25;
        private const int HomeDailyTracks = 12;
        private const int MaxRecentTracks = 200;
        private const double HomeCarouselStep = 540;

        // Palabras de la búsqueda activa; null si no se está buscando
        private string[]? _musicSearchWords;
        private HashSet<MusicTrack>? _musicSearchMatches;
        private List<(MusicTrack Track, string Text)>? _musicSearchIndex;
        private List<MusicTrack>? _musicSearchIndexSource;
        private readonly object _musicSearchIndexLock = new();
        private List<string>? _recentTrackPaths;
        private readonly object _recentSaveLock = new();

        /// <summary>Saludo según la hora local.</summary>
        internal static string HomeGreeting(int hour) => hour switch
        {
            >= 5 and < 12 => "Buenos días",
            >= 12 and < 19 => "Buenas tardes",
            _ => "Buenas noches"
        };

        /// <summary>Orden aleatorio que se mantiene durante todo el día y cambia al siguiente.</summary>
        internal static List<T> DailySelection<T>(IEnumerable<T> source, int count, DateTime day)
        {
            var random = new Random(day.Year * 1000 + day.DayOfYear);
            return source.OrderBy(_ => random.Next()).Take(count).ToList();
        }

        /// <summary>Álbumes de las últimas canciones escuchadas, sin repetir y del más reciente al más antiguo.</summary>
        internal static List<MusicAlbum> RecentAlbums(IEnumerable<string> recentPaths, IEnumerable<MusicAlbum> albums, int count)
        {
            var albumOfPath = new Dictionary<string, MusicAlbum>(StringComparer.OrdinalIgnoreCase);
            foreach (var album in albums)
            {
                foreach (var track in album.Tracks) albumOfPath[track.FilePath] = album;
            }

            var result = new List<MusicAlbum>();
            foreach (var path in recentPaths)
            {
                if (albumOfPath.TryGetValue(path, out var album) && !result.Contains(album))
                {
                    result.Add(album);
                    if (result.Count == count) break;
                }
            }
            return result;
        }

        /// <summary>Muestra el Inicio normal; también se usa al salir de una búsqueda.</summary>
        private void RefreshMusicHome()
        {
            var today = DateTime.Today;
            TxtHomeGreeting.Text = HomeGreeting(DateTime.Now.Hour);
            var spanish = System.Globalization.CultureInfo.GetCultureInfo("es-ES");
            TxtHomeSummary.Text = string.Format(spanish, "{0:N0} canciones  •  {1:N0} álbumes  •  {2:N0} artistas", _allMusicTracks.Count, _allMusicAlbums.Count, _allMusicArtists.Count);

            var albumsWithCover = _allMusicAlbums.Where(a => a.HasCoverArt).ToList();
            ItemsHomeAlbumsCarrousel.ItemsSource = DailySelection(albumsWithCover.Count > 0 ? albumsWithCover : _allMusicAlbums, HomeCarouselSize, today);
            ItemsHomeArtistsCarrousel.ItemsSource = _allMusicArtists.OrderByDescending(a => a.Tracks.Count).Take(HomeCarouselSize).ToList();
            LstHomeTracks.ItemsSource = DailySelection(_allMusicTracks, HomeDailyTracks, today);

            TxtHomeAlbumsTitle.Text = "Álbumes para redescubrir";
            TxtHomeArtistsTitle.Text = "Tus artistas principales";
            TxtHomeTracksTitle.Text = "Selección de hoy";

            PnlHomeHero.Visibility = Visibility.Visible;
            PnlHomeQuick.Visibility = Visibility.Visible;
            PnlHomeSearchHeader.Visibility = Visibility.Collapsed;
            SetHomeSectionVisibility(_allMusicAlbums.Count > 0, _allMusicArtists.Count > 0, _allMusicTracks.Count > 0);
            UpdateRecentAlbums();
            RefreshMusicMixes();
            ViewMusicHome.ScrollToTop();
        }

        /// <summary>Durante una búsqueda solo se ven los resultados: nada de cabecera ni de secciones vacías.</summary>
        private void ShowMusicHomeSearchResults(string query, List<MusicTrack> tracks, List<MusicAlbum> albums, List<MusicArtist> artists)
        {
            ItemsHomeAlbumsCarrousel.ItemsSource = albums.Take(HomeCarouselSize).ToList();
            ItemsHomeArtistsCarrousel.ItemsSource = artists.Take(HomeCarouselSize).ToList();
            LstHomeTracks.ItemsSource = tracks.Take(50).ToList();

            TxtHomeAlbumsTitle.Text = "Álbumes";
            TxtHomeArtistsTitle.Text = "Artistas";
            TxtHomeTracksTitle.Text = "Canciones";
            TxtHomeSearchTitle.Text = $"Resultados para «{query}»";
            TxtHomeSearchSummary.Text = tracks.Count + albums.Count + artists.Count == 0
                ? "No se encontró nada. Prueba con otras palabras."
                : $"{tracks.Count} canciones  •  {albums.Count} álbumes  •  {artists.Count} artistas";

            PnlHomeHero.Visibility = Visibility.Collapsed;
            PnlHomeQuick.Visibility = Visibility.Collapsed;
            PnlHomeRecent.Visibility = Visibility.Collapsed;
            PnlHomeMixes.Visibility = Visibility.Collapsed;
            PnlHomeSearchHeader.Visibility = Visibility.Visible;
            SetHomeSectionVisibility(albums.Count > 0, artists.Count > 0, tracks.Count > 0);
            ViewMusicHome.ScrollToTop();
        }

        // --- Búsqueda en Favoritas, Carpetas y Álbum/Artista abierto ---
        private bool MatchesMusicSearch(MusicTrack track) => _musicSearchMatches == null || _musicSearchMatches.Contains(track);

        /// <summary>Texto normalizado de cada canción, calculado una sola vez por biblioteca: buscar solo compara cadenas.</summary>
        private List<(MusicTrack Track, string Text)> GetMusicSearchIndex(List<MusicTrack> tracks)
        {
            lock (_musicSearchIndexLock)
            {
                if (_musicSearchIndex == null || !ReferenceEquals(_musicSearchIndexSource, tracks))
                {
                    _musicSearchIndex = tracks
                        .AsParallel().AsOrdered()
                        .Select(t => (t, Services.Common.TextSearch.Fold(string.Join(" ", t.Title, t.Artist, t.Album, t.FolderName))))
                        .ToList();
                    _musicSearchIndexSource = tracks;
                }
                return _musicSearchIndex;
            }
        }

        private List<MusicTrack> FilterBySearch(IEnumerable<MusicTrack> tracks) => tracks.Where(MatchesMusicSearch).ToList();

        private void ApplyMusicSearchToSubviews()
        {
            bool searching = _musicSearchWords != null;

            if (LstFavoriteTracksView != null)
            {
                LstFavoriteTracksView.ItemsSource = searching ? FilterBySearch(_favoriteTracksList) : _favoriteTracksList;
            }

            if (LstFoldersView != null)
            {
                var selected = LstFoldersView.SelectedItem;
                var folders = searching ? _allMusicFolders.Where(f => f.Tracks.Any(MatchesMusicSearch)).ToList() : _allMusicFolders;
                LstFoldersView.ItemsSource = folders;
                if (selected is MusicFolder folder && folders.Contains(folder)) LstFoldersView.SelectedItem = folder;
                else if (folders.Count > 0) LstFoldersView.SelectedIndex = 0;
                else LstFolderTracksView.ItemsSource = null;

                if (LstFoldersView.SelectedItem is MusicFolder current) LstFolderTracksView.ItemsSource = FilterBySearch(current.Tracks);
            }

            // Un álbum abierto desde los resultados se ve completo; se filtra solo si se busca estando dentro
            if (_activeMusicView == "detail" && LstDetailTracks != null)
            {
                var tracks = CurrentDetailTracks();
                if (tracks != null) LstDetailTracks.ItemsSource = FilterBySearch(tracks);
            }
        }

        private void SetHomeSectionVisibility(bool albums, bool artists, bool tracks)
        {
            PnlHomeAlbums.Visibility = albums ? Visibility.Visible : Visibility.Collapsed;
            PnlHomeArtists.Visibility = artists ? Visibility.Visible : Visibility.Collapsed;
            var tracksVisibility = tracks ? Visibility.Visible : Visibility.Collapsed;
            PnlHomeTracksTitle.Visibility = tracksVisibility;
            PnlHomeTracksHeader.Visibility = tracksVisibility;
            LstHomeTracks.Visibility = tracksVisibility;
        }

        private void BtnHomeCarouselPrev_Click(object sender, RoutedEventArgs e) => ScrollHomeCarousel(sender, -HomeCarouselStep);
        private void BtnHomeCarouselNext_Click(object sender, RoutedEventArgs e) => ScrollHomeCarousel(sender, HomeCarouselStep);

        private static void ScrollHomeCarousel(object sender, double delta)
        {
            if ((sender as FrameworkElement)?.Tag is ScrollViewer carousel)
            {
                carousel.ScrollToHorizontalOffset(carousel.HorizontalOffset + delta);
            }
        }

        // --- Escuchado recientemente ---
        private string RecentTracksFile => Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "PlayerTvPC", "music_recent.json");

        private List<string> RecentTrackPaths
        {
            get
            {
                if (_recentTrackPaths != null) return _recentTrackPaths;
                _recentTrackPaths = new List<string>();
                try
                {
                    if (File.Exists(RecentTracksFile))
                    {
                        _recentTrackPaths = JsonSerializer.Deserialize<List<string>>(File.ReadAllText(RecentTracksFile)) ?? _recentTrackPaths;
                    }
                }
                catch (Exception ex)
                {
                    App.LogCrash("LoadRecentTracks", ex);
                }
                return _recentTrackPaths;
            }
        }

        private void UpdateRecentAlbums()
        {
            // Durante una búsqueda la sección sigue oculta
            if (PnlHomeSearchHeader.Visibility == Visibility.Visible) return;

            var recent = RecentAlbums(RecentTrackPaths, _allMusicAlbums, HomeCarouselSize);
            ItemsHomeRecentCarrousel.ItemsSource = recent;
            PnlHomeRecent.Visibility = recent.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        }

        private void RecordRecentTrack(MusicTrack track)
        {
            var paths = RecentTrackPaths;
            paths.RemoveAll(p => p.Equals(track.FilePath, StringComparison.OrdinalIgnoreCase));
            paths.Insert(0, track.FilePath);
            if (paths.Count > MaxRecentTracks) paths.RemoveRange(MaxRecentTracks, paths.Count - MaxRecentTracks);

            var snapshot = paths.ToList();
            string file = RecentTracksFile;
            _ = Task.Run(() =>
            {
                try
                {
                    lock (_recentSaveLock)
                    {
                        PlayerTvPC.Services.Common.SafeFile.WriteAllText(file, JsonSerializer.Serialize(snapshot));
                    }
                }
                catch (Exception ex)
                {
                    App.LogCrash("SaveRecentTracks", ex);
                }
            });

            if (ViewMusicHome.Visibility == Visibility.Visible) UpdateRecentAlbums();
        }
    }
}
