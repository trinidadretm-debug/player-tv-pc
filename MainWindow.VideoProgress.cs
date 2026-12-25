using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using LibVLCSharp.Shared;
using LibVLCSharp.Shared.Structures;
using Microsoft.Win32;
using PlayerTvPC.Models;
using PlayerTvPC.Services;

namespace PlayerTvPC
{
    // Continuar viendo, y menú de subtítulos y audio del reproductor de vídeo
    public partial class MainWindow
    {
        private const long ResumeRewindMs = 5000; // se retoma un poco antes, para recuperar el hilo

        // Vídeo que está abierto en el reproductor (no siempre es _currentVideo: un enlace web tarda en resolverse)
        private VideoItem? _playingVideo;
        private long _playingPositionMs;
        private long _playingLengthMs;
        private DateTime _lastProgressSave;
        private bool _subtitlesTurnedOff;

        private void TrackVideoProgress(long timeMs, long lengthMs)
        {
            if (_playingVideo == null || timeMs < 1000 || lengthMs <= 0) return;
            _playingPositionMs = timeMs;
            _playingLengthMs = lengthMs;

            // Guardado de seguridad por si la app se cierra de golpe
            if (DateTime.Now - _lastProgressSave < TimeSpan.FromSeconds(10)) return;
            _lastProgressSave = DateTime.Now;
            var (video, position, length) = (_playingVideo, timeMs, lengthMs);
            _ = Task.Run(() => _videoLibraryService.SaveProgress(video, position, length));
        }

        /// <summary>Guarda dónde se queda el vídeo abierto. Llamar antes de detenerlo o de abrir otro.</summary>
        private void FinishVideoProgress()
        {
            var video = _playingVideo;
            _playingVideo = null;
            BtnVideoFromStart.Visibility = Visibility.Collapsed;
            if (video != null && _playingPositionMs > 0)
            {
                _videoLibraryService.SaveProgress(video, _playingPositionMs, _playingLengthMs);
            }
            _playingPositionMs = 0;
        }

        private void BtnVideoFromStart_Click(object sender, RoutedEventArgs e)
        {
            if (_videoMediaPlayer != null) _videoMediaPlayer.Time = 0;
            BtnVideoFromStart.Visibility = Visibility.Collapsed;
        }

        // --- Fila "Continuar viendo" ---
        private void RefreshContinueRow()
        {
            bool isHome = _activeVideoCategory == "Todos" && !_isVideoFavFilter && !_isVideoHistoryFilter
                          && string.IsNullOrWhiteSpace(TxtVideoSearch.Text);
            var items = isHome ? _videoLibraryService.GetContinueWatching(ContinueRowColumns()) : new List<VideoItem>();
            LstVideoContinue.ItemsSource = items;
            PnlVideoContinue.Visibility = items.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        }

        // Una sola fila, alineada con las columnas de la biblioteca
        private int ContinueRowColumns() =>
            Resources["VideoCardWidth"] is double card && LstVideoFeed.ActualWidth > 0
                ? Math.Max(1, (int)(LstVideoFeed.ActualWidth / (card + 12)))
                : 4;

        private void BtnContinueRemove_Click(object sender, RoutedEventArgs e)
        {
            e.Handled = true;
            if ((sender as FrameworkElement)?.DataContext is not VideoItem video) return;
            _videoLibraryService.ClearProgress(video);
            RefreshContinueRow();
        }

        /// <summary>Mueve la selección del mando entre la fila "Continuar viendo" y la biblioteca.</summary>
        /// <returns>true si la tecla ya quedó atendida</returns>
        private bool HandleContinueRowNavigation(Key key)
        {
            if (PnlVideoContinue.Visibility != Visibility.Visible) return false;

            if (LstVideoContinue.SelectedItem is not VideoItem video)
            {
                bool entering = key == Key.Up && LstVideoFeed.SelectedIndex >= 0 && LstVideoFeed.SelectedIndex < VideoFeedColumns();
                if (!entering) return false;
                LstVideoContinue.SelectedIndex = Math.Min(LstVideoFeed.SelectedIndex, LstVideoContinue.Items.Count - 1);
                LstVideoFeed.SelectedIndex = -1;
                HighlightRemoteSelection(LstVideoContinue);
                return true;
            }

            switch (key)
            {
                case Key.Left: MoveRemoteSelection(LstVideoContinue, -1); return true;
                case Key.Right: MoveRemoteSelection(LstVideoContinue, 1); return true;
                case Key.Up: return true;
                case Key.Down:
                    int column = LstVideoContinue.SelectedIndex;
                    LstVideoContinue.SelectedIndex = -1;
                    if (LstVideoFeed.Items.Count == 0) return true;
                    LstVideoFeed.SelectedIndex = Math.Min(column, LstVideoFeed.Items.Count - 1);
                    HighlightRemoteSelection(LstVideoFeed);
                    return true;
                case Key.Enter:
                    PlayVideo(video);
                    return true;
                default:
                    return false;
            }
        }

        // --- Subtítulos y audio ---
        private void AttachSubtitleFiles(Media media, string videoPath)
        {
            uint priority = 4; // VLC activa solo el de más prioridad: el primero, en español si lo hay
            foreach (string file in SubtitleFinder.Find(videoPath))
            {
                media.AddSlave(MediaSlaveType.Subtitle, priority, new Uri(file).AbsoluteUri);
                priority = 1;
            }
        }

        /// <summary>Si se quitaron los subtítulos en un vídeo, los siguientes también empiezan sin ellos.</summary>
        private async void ApplySubtitlePreference()
        {
            if (!_subtitlesTurnedOff) return;
            var video = _playingVideo;
            await Task.Delay(500); // las pistas externas aparecen un momento después de empezar
            if (_subtitlesTurnedOff && video != null && video == _playingVideo) _videoMediaPlayer?.SetSpu(-1);
        }

        private void BtnVideoSubtitles_Click(object sender, RoutedEventArgs e) => ShowVideoTracksMenu();

        private void ShowVideoTracksMenu()
        {
            var player = _videoMediaPlayer;
            if (player == null || _playingVideo == null) return;

            ShowVideoControls();
            _videoControlsHideTimer.Stop();
            var menu = new ContextMenu { PlacementTarget = BtnVideoSubtitles, Placement = System.Windows.Controls.Primitives.PlacementMode.Top };
            menu.Closed += (s, e) => ShowVideoControls();

            menu.Items.Add(new MenuItem { Header = "SUBTÍTULOS", IsEnabled = false });
            var subtitles = player.SpuDescription.Where(t => t.Id >= 0).ToArray();
            AddTrackItem(menu, "Desactivados", player.Spu < 0, () => SelectSubtitle(player, -1));
            for (int i = 0; i < subtitles.Length; i++)
            {
                int id = subtitles[i].Id;
                AddTrackItem(menu, TrackLabel(subtitles[i], i + 1), player.Spu == id, () => SelectSubtitle(player, id));
            }
            var load = new MenuItem { Header = "Cargar un archivo..." };
            load.Click += (s, e) => LoadSubtitleFile();
            menu.Items.Add(load);

            var audio = player.AudioTrackDescription.Where(t => t.Id >= 0).ToArray();
            if (audio.Length > 0)
            {
                menu.Items.Add(new Separator());
                menu.Items.Add(new MenuItem { Header = "AUDIO", IsEnabled = false });
                for (int i = 0; i < audio.Length; i++)
                {
                    int id = audio[i].Id;
                    AddTrackItem(menu, TrackLabel(audio[i], i + 1), player.AudioTrack == id, () => player.SetAudioTrack(id));
                }
            }

            menu.IsOpen = true;
        }

        private void SelectSubtitle(LibVLCSharp.Shared.MediaPlayer player, int id)
        {
            _subtitlesTurnedOff = id < 0;
            player.SetSpu(id);
        }

        private static void AddTrackItem(ContextMenu menu, string label, bool isCurrent, Action select)
        {
            // Un "_" en el nombre no debe tomarse como atajo de teclado
            var item = new MenuItem { Header = label.Replace("_", "__"), IsCheckable = true, IsChecked = isCurrent };
            item.Click += (s, e) => select();
            menu.Items.Add(item);
        }

        private static string TrackLabel(TrackDescription track, int number) => TrackLabel(track.Name, number);

        /// <summary>"Track 2 - [Spanish]" → "Español". Sin idioma conocido, "Pista 2".</summary>
        internal static string TrackLabel(string? vlcName, int number)
        {
            string name = System.Text.RegularExpressions.Regex.Replace(vlcName ?? "", @"^(Track|Pista) \d+\s*(-\s*)?", "").Trim();
            if (name.Length == 0) return $"Pista {number}";
            foreach (var (english, spanish) in LanguageNames)
            {
                name = System.Text.RegularExpressions.Regex.Replace(name, $@"\b{english}\b", spanish, System.Text.RegularExpressions.RegexOptions.IgnoreCase);
            }
            // "Español Latino - [Español]": el idioma ya está en el nombre
            var tagged = System.Text.RegularExpressions.Regex.Match(name, @"^(.+?) - \[(.+)\]$");
            if (tagged.Success && tagged.Groups[1].Value.Contains(tagged.Groups[2].Value, StringComparison.OrdinalIgnoreCase)) name = tagged.Groups[1].Value;
            if (name.StartsWith('[') && name.EndsWith(']') && name.IndexOf(']') == name.Length - 1) name = name[1..^1];
            return name;
        }

        private static readonly (string English, string Spanish)[] LanguageNames =
        {
            ("Spanish; Castilian", "Español"), ("Spanish", "Español"), ("English", "Inglés"), ("French", "Francés"),
            ("Portuguese", "Portugués"), ("Italian", "Italiano"), ("German", "Alemán"), ("Japanese", "Japonés"),
            ("Korean", "Coreano"), ("Chinese", "Chino"), ("Russian", "Ruso")
        };

        private void LoadSubtitleFile()
        {
            var video = _playingVideo;
            if (_videoMediaPlayer == null || video == null) return;
            var dialog = new OpenFileDialog
            {
                Title = "Elegir subtítulos",
                Filter = "Subtítulos|" + string.Join(";", SubtitleFinder.Extensions.Select(x => "*" + x))
            };
            if (video.IsLocalFile) dialog.InitialDirectory = System.IO.Path.GetDirectoryName(video.VideoUrl);
            if (dialog.ShowDialog(this) != true || _playingVideo != video) return;

            _subtitlesTurnedOff = false;
            if (!_videoMediaPlayer.AddSlave(MediaSlaveType.Subtitle, new Uri(dialog.FileName).AbsoluteUri, true))
            {
                MessageBox.Show("No se pudo abrir ese archivo de subtítulos.", "Player Videos", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }
    }
}
