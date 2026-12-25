using System;
using System.Collections.Generic;
using System.Linq;
using PlayerTvPC.Models;

namespace PlayerTvPC.Services
{
    /// <summary>Lista que se rellena sola a partir de lo que se escucha y de lo que hay en la biblioteca.</summary>
    public class MusicMix
    {
        public string Name { get; init; } = string.Empty;
        public string Icon { get; init; } = string.Empty;
        public string Color { get; init; } = string.Empty;
        public string Description { get; init; } = string.Empty;
        public List<MusicTrack> Tracks { get; init; } = new();
        public string CountStr => Tracks.Count == 1 ? "1 canción" : $"{Tracks.Count} canciones";
    }

    public static class MusicMixes
    {
        public const int ForgottenDays = 30;
        private const int MinTracks = 5; // con menos, la mezcla todavía no aporta nada

        public static List<MusicTrack> MostPlayed(IEnumerable<MusicTrack> tracks, IReadOnlyDictionary<string, MusicPlayStats> stats, int count) =>
            tracks.Where(t => stats.ContainsKey(t.FilePath))
                .OrderByDescending(t => stats[t.FilePath].Plays)
                .ThenByDescending(t => stats[t.FilePath].LastPlayed)
                .Take(count).ToList();

        public static List<MusicTrack> RecentlyAdded(IEnumerable<MusicTrack> tracks, IReadOnlyDictionary<string, DateTime> added, int count) =>
            tracks.Where(t => added.ContainsKey(t.FilePath))
                .OrderByDescending(t => added[t.FilePath])
                .Take(count).ToList();

        /// <summary>
        /// Canciones que gustan (favoritas, en listas o ya escuchadas) y que no suenan desde hace un mes.
        /// De las escuchadas antes de que se guardaran fechas solo se sabe que son recientes: no entran.
        /// </summary>
        public static List<MusicTrack> Forgotten(IEnumerable<MusicTrack> tracks, IReadOnlyDictionary<string, MusicPlayStats> stats,
            IEnumerable<string> recentPaths, DateTime now, int count)
        {
            var recent = new HashSet<string>(recentPaths, StringComparer.OrdinalIgnoreCase);
            var limit = now.AddDays(-ForgottenDays);
            return tracks.Where(t => stats.TryGetValue(t.FilePath, out var s)
                    ? s.LastPlayed < limit
                    : t.HasHeart && !recent.Contains(t.FilePath))
                .OrderBy(t => stats.TryGetValue(t.FilePath, out var s) ? s.LastPlayed : DateTime.MinValue)
                .Take(count).ToList();
        }

        public static List<MusicMix> Build(List<MusicTrack> tracks, IReadOnlyDictionary<string, MusicPlayStats> stats,
            IReadOnlyDictionary<string, DateTime> added, IEnumerable<string> recentPaths, DateTime now)
        {
            var mixes = new List<MusicMix>
            {
                new() { Name = "Más escuchadas", Icon = "🔥", Color = "#E11D48", Description = "Lo que más suena", Tracks = MostPlayed(tracks, stats, 50) },
                new() { Name = "Añadidas hace poco", Icon = "✨", Color = "#0D9488", Description = "Lo último que llegó a tu biblioteca", Tracks = RecentlyAdded(tracks, added, 100) },
                new() { Name = "Hace tiempo que no escuchas", Icon = "⏳", Color = "#B45309", Description = $"Te gustan y no suenan desde hace {ForgottenDays} días o más", Tracks = Forgotten(tracks, stats, recentPaths, now, 50) }
            };
            return mixes.Where(m => m.Tracks.Count >= MinTracks).ToList();
        }
    }
}
