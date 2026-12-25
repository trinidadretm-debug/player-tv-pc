using System;
using System.Collections.Generic;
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
    /// <summary>Fila de la vista de la cola.</summary>
    public class MusicQueueRow
    {
        public MusicTrack Track { get; init; } = null!;
        /// <summary>Posición en la cola del usuario, o en la lista que suena si IsUpNext es falso.</summary>
        public int Index { get; init; }
        public bool IsUpNext { get; init; }
        /// <summary>Título de la sección; solo lo lleva su primera fila.</summary>
        public string? Section { get; init; }
        public Visibility SectionVisibility => Section != null ? Visibility.Visible : Visibility.Collapsed;
        public Visibility MoveVisibility => IsUpNext ? Visibility.Visible : Visibility.Collapsed;
        public Visibility PromoteVisibility => IsUpNext ? Visibility.Collapsed : Visibility.Visible;
    }

    /// <summary>
    /// Cola de reproducción: lo que añade el usuario suena antes de seguir con el álbum o lista actual,
    /// y no se pierde al elegir otra lista.
    /// </summary>
    public partial class MainWindow
    {
        private const int QueueContextRows = 100;
        private readonly List<MusicTrack> _upNext = new();
        private bool _playingFromUpNext;
        private string _viewBeforeQueue = "home";

        /// <summary>Quita una posición del orden aleatorio y recoloca las siguientes.</summary>
        internal static int RemoveFromShuffle(List<int> order, int pos, int queueIndex)
        {
            int at = order.IndexOf(queueIndex);
            if (at < 0) return pos;
            order.RemoveAt(at);
            for (int i = 0; i < order.Count; i++) if (order[i] > queueIndex) order[i]--;
            return at < pos ? pos - 1 : pos;
        }

        private bool PlayNextFromUpNext()
        {
            if (_upNext.Count == 0) return false;
            var track = _upNext[0];
            _upNext.RemoveAt(0);
            PlayMusicTrack(track, fromUpNext: true);
            return true;
        }

        private void EnqueueTracks(IReadOnlyList<MusicTrack> tracks, bool next)
        {
            if (tracks.Count == 0) return;
            _upNext.InsertRange(next ? 0 : _upNext.Count, tracks);
            // Sin nada sonando todavía, la cola arranca sola
            if (_currentMusicTrack == null) PlayNextFromUpNext();
            RefreshMusicQueue();
        }

        // --- Vista ---
        private void BtnMusicQueue_Click(object sender, RoutedEventArgs e) => ToggleMusicQueueView();

        private void ToggleMusicQueueView()
        {
            if (_activeMusicView == "queue")
            {
                CloseMusicQueueView();
                return;
            }
            _viewBeforeQueue = _activeMusicView;
            SwitchMusicView("queue");
        }

        private void CloseMusicQueueView()
        {
            // El detalle abierto conserva su contenido: basta con volver a mostrarlo
            SwitchMusicView(_viewBeforeQueue);
        }

        private void RefreshMusicQueue()
        {
            TxtMusicQueueBadge.Text = _upNext.Count > 99 ? "99+" : _upNext.Count.ToString();
            MusicQueueBadge.Visibility = _upNext.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
            if (_activeMusicView != "queue") return;

            PnlQueueNow.DataContext = _currentMusicTrack;
            PnlQueueNow.Visibility = _currentMusicTrack != null ? Visibility.Visible : Visibility.Collapsed;

            var rows = new List<MusicQueueRow>();
            for (int i = 0; i < _upNext.Count; i++)
            {
                rows.Add(new MusicQueueRow { Track = _upNext[i], Index = i, IsUpNext = true, Section = i == 0 ? "En tu cola" : null });
            }

            var following = UpcomingContextIndexes();
            for (int i = 0; i < Math.Min(following.Count, QueueContextRows); i++)
            {
                string? section = i > 0 ? null
                    : following.Count > QueueContextRows ? $"Después (las primeras {QueueContextRows} de {following.Count})"
                    : "Después";
                rows.Add(new MusicQueueRow { Track = _currentMusicQueue[following[i]], Index = following[i], Section = section });
            }

            int selected = LstMusicQueue.SelectedIndex;
            LstMusicQueue.ItemsSource = rows;
            if (selected >= 0 && rows.Count > 0) LstMusicQueue.SelectedIndex = Math.Min(selected, rows.Count - 1);
            TxtQueueEmpty.Visibility = rows.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
            BtnQueueClear.Visibility = _upNext.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        }

        /// <summary>Lo que queda de la lista actual, en el orden en que va a sonar.</summary>
        private List<int> UpcomingContextIndexes()
        {
            if (_isMusicShuffle && _currentMusicQueue.Count > 1)
            {
                EnsureShuffleOrder();
                return _shuffleOrder.Skip(_shufflePos + 1).ToList();
            }
            int first = _currentQueueIndex + 1;
            return first < _currentMusicQueue.Count ? Enumerable.Range(first, _currentMusicQueue.Count - first).ToList() : new List<int>();
        }

        // --- Acciones de cada fila ---
        private void PlayQueueRow(MusicQueueRow row)
        {
            if (row.IsUpNext)
            {
                if (row.Index >= _upNext.Count) return;
                _upNext.RemoveAt(row.Index);
                PlayMusicTrack(row.Track, fromUpNext: true);
                return;
            }
            if (row.Index >= _currentMusicQueue.Count) return;
            _currentQueueIndex = row.Index;
            if (_isMusicShuffle && _currentMusicQueue.Count > 1) _shufflePos = Math.Max(0, _shuffleOrder.IndexOf(row.Index));
            PlayMusicTrack(row.Track);
        }

        private void RemoveQueueRow(MusicQueueRow row)
        {
            if (row.IsUpNext)
            {
                if (row.Index < _upNext.Count) _upNext.RemoveAt(row.Index);
            }
            else if (row.Index < _currentMusicQueue.Count)
            {
                if (_isMusicShuffle && _currentMusicQueue.Count > 1) _shufflePos = RemoveFromShuffle(_shuffleOrder, _shufflePos, row.Index);
                _currentMusicQueue.RemoveAt(row.Index);
                if (row.Index < _currentQueueIndex) _currentQueueIndex--;
            }
            RefreshMusicQueue();
        }

        private void MoveUpNext(int index, int delta)
        {
            int target = index + delta;
            if (index >= _upNext.Count || target < 0 || target >= _upNext.Count) return;
            (_upNext[index], _upNext[target]) = (_upNext[target], _upNext[index]);
            RefreshMusicQueue();
        }

        private static MusicQueueRow? QueueRowOf(object sender) => (sender as FrameworkElement)?.DataContext as MusicQueueRow;

        private void QueueRow_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
        {
            if (e.OriginalSource is DependencyObject source && FindVisualParent<Button>(source) != null) return;
            if (QueueRowOf(sender) is { } row) PlayQueueRow(row);
        }

        private void BtnQueueUp_Click(object sender, RoutedEventArgs e) { if (QueueRowOf(sender) is { } row) MoveUpNext(row.Index, -1); }
        private void BtnQueueDown_Click(object sender, RoutedEventArgs e) { if (QueueRowOf(sender) is { } row) MoveUpNext(row.Index, 1); }
        private void BtnQueueRemove_Click(object sender, RoutedEventArgs e) { if (QueueRowOf(sender) is { } row) RemoveQueueRow(row); }

        private void BtnQueuePromote_Click(object sender, RoutedEventArgs e)
        {
            if (QueueRowOf(sender) is not { } row) return;
            RemoveQueueRow(row);
            EnqueueTracks(new[] { row.Track }, next: true);
        }

        private void BtnQueueClear_Click(object sender, RoutedEventArgs e)
        {
            _upNext.Clear();
            RefreshMusicQueue();
        }

        private void BtnQueueBack_Click(object sender, RoutedEventArgs e) => CloseMusicQueueView();

        private void BtnDetailEnqueue_Click(object sender, RoutedEventArgs e)
        {
            var tracks = CurrentDetailTracks();
            if (tracks != null) EnqueueTracks(tracks.ToList(), next: false);
        }

        // --- Clic derecho en cualquier canción, álbum, artista, carpeta o mezcla ---
        private void MusicMasterLayer_PreviewMouseRightButtonUp(object sender, MouseButtonEventArgs e)
        {
            object? item = null;
            for (var node = e.OriginalSource as DependencyObject; node != null && item == null; node = ParentOf(node))
            {
                // La lista de listas de la barra lateral tiene su propio menú
                if (node is FrameworkElement { ContextMenu: not null } or TextBox) return;
                item = (node as FrameworkElement)?.DataContext is { } data and (MusicTrack or MusicAlbum or MusicArtist or MusicFolder or MusicMix or MusicQueueRow) ? data : null;
            }

            var single = item as MusicTrack ?? (item as MusicQueueRow)?.Track;
            List<MusicTrack>? tracks = item switch
            {
                MusicAlbum album => album.Tracks,
                MusicArtist artist => artist.Tracks,
                MusicFolder folder => folder.Tracks,
                MusicMix mix => mix.Tracks,
                _ => single != null ? new List<MusicTrack> { single } : null
            };
            if (tracks == null || tracks.Count == 0) return;

            var menu = new ContextMenu { PlacementTarget = MusicMasterLayer, Placement = PlacementMode.MousePoint };
            AddQueueMenuItems(menu, tracks.ToList());
            if (single != null)
            {
                menu.Items.Add(new Separator());
                AddTrackListsItems(menu, single);
            }
            menu.IsOpen = true;
            e.Handled = true;
        }

        private static DependencyObject? ParentOf(DependencyObject node) =>
            node is Visual ? VisualTreeHelper.GetParent(node) : LogicalTreeHelper.GetParent(node);

        private void AddQueueMenuItems(ContextMenu menu, List<MusicTrack> tracks)
        {
            string count = tracks.Count > 1 ? $" ({tracks.Count} canciones)" : string.Empty;
            var next = new MenuItem { Header = "⏭ Reproducir a continuación" + count };
            next.Click += (_, _) => EnqueueTracks(tracks, next: true);
            var last = new MenuItem { Header = "＋ Añadir a la cola" + count };
            last.Click += (_, _) => EnqueueTracks(tracks, next: false);
            menu.Items.Add(next);
            menu.Items.Add(last);
        }

        // --- Mando ---
        private bool HandleQueueRemoteNavigation(Key key)
        {
            switch (key)
            {
                case Key.Escape: CloseMusicQueueView(); return true;
                case Key.Up: MoveRemoteSelection(LstMusicQueue, -1); return true;
                case Key.Down: MoveRemoteSelection(LstMusicQueue, 1); return true;
                case Key.Enter:
                    if (LstMusicQueue.SelectedItem is MusicQueueRow row) PlayQueueRow(row);
                    else MoveRemoteSelection(LstMusicQueue, 0);
                    return true;
                case Key.Delete:
                    if (LstMusicQueue.SelectedItem is MusicQueueRow selected) RemoveQueueRow(selected);
                    return true;
                default: return false;
            }
        }
    }
}
