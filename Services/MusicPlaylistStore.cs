using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using PlayerTvPC.Models;

namespace PlayerTvPC.Services
{
    /// <summary>Listas de favoritos de música guardadas en disco.</summary>
    public class MusicPlaylistStore
    {
        private readonly string _filePath;
        // Si el archivo existe pero no se pudo leer, no se guarda encima para no perder las listas
        private bool _canSave = true;

        // Colores bien distintos entre sí y legibles sobre el fondo oscuro
        internal static readonly string[] HeartColors =
        {
            "#FF4D6D", "#FF8C42", "#FFD23F", "#7BE041", "#1DD3B0", "#38BDF8",
            "#6C8CFF", "#B26BFF", "#FF5FD2", "#F5F5DC", "#C08A5A", "#9AA5B1"
        };

        public List<MusicPlaylist> Playlists { get; private set; } = new();

        public MusicPlaylistStore(string filePath)
        {
            _filePath = filePath;
            Load();
            AssignMissingColors();
        }

        /// <summary>El primer color que ninguna lista usa; con todos ocupados, se vuelve a empezar.</summary>
        private string NextHeartColor()
        {
            var used = Playlists.Select(p => p.Color).ToList();
            var free = HeartColors.FirstOrDefault(c => !used.Contains(c, StringComparer.OrdinalIgnoreCase));
            return free ?? HeartColors[Playlists.Count % HeartColors.Length];
        }

        // Las listas creadas antes de existir los colores reciben el suyo una sola vez
        private void AssignMissingColors()
        {
            var pending = Playlists.Where(p => string.IsNullOrEmpty(p.Color)).ToList();
            foreach (var playlist in pending) playlist.Color = NextHeartColor();
            if (pending.Count > 0) Save();
        }

        private void Load()
        {
            try
            {
                if (File.Exists(_filePath))
                {
                    Playlists = JsonSerializer.Deserialize<List<MusicPlaylist>>(File.ReadAllText(_filePath)) ?? new List<MusicPlaylist>();
                }
            }
            catch (Exception ex)
            {
                _canSave = false;
                App.LogCrash("MusicPlaylistStore.Load", ex);
            }
        }

        private void Save()
        {
            if (!_canSave) return;
            try
            {
                Common.SafeFile.WriteAllText(_filePath, JsonSerializer.Serialize(Playlists, new JsonSerializerOptions { WriteIndented = true }));
            }
            catch (Exception ex)
            {
                App.LogCrash("MusicPlaylistStore.Save", ex);
            }
        }

        private bool NameIsAvailable(string name, MusicPlaylist? except = null) =>
            name.Length > 0 && !Playlists.Any(p => p != except && p.Name.Equals(name, StringComparison.CurrentCultureIgnoreCase));

        /// <returns>La lista nueva; null si el nombre está vacío o ya existe.</returns>
        public MusicPlaylist? Create(string? name)
        {
            string clean = name?.Trim() ?? string.Empty;
            if (!NameIsAvailable(clean)) return null;

            var playlist = new MusicPlaylist { Name = clean, Color = NextHeartColor() };
            Playlists.Add(playlist);
            Save();
            return playlist;
        }

        /// <returns>false si el nombre está vacío o ya existe.</returns>
        public bool Rename(MusicPlaylist playlist, string? name)
        {
            string clean = name?.Trim() ?? string.Empty;
            if (!NameIsAvailable(clean, playlist)) return false;

            playlist.Name = clean;
            Save();
            return true;
        }

        public void Delete(MusicPlaylist playlist)
        {
            Playlists.Remove(playlist);
            Save();
        }

        public bool Contains(MusicPlaylist playlist, string path) =>
            playlist.TrackPaths.Contains(path, StringComparer.OrdinalIgnoreCase);

        public bool IsInAnyPlaylist(string path) => Playlists.Any(p => Contains(p, path));

        /// <returns>true si la canción quedó dentro de la lista.</returns>
        public bool Toggle(MusicPlaylist playlist, string path)
        {
            bool add = !Contains(playlist, path);
            if (add) playlist.TrackPaths.Add(path);
            else playlist.TrackPaths.RemoveAll(p => p.Equals(path, StringComparison.OrdinalIgnoreCase));
            Save();
            return add;
        }
    }
}
