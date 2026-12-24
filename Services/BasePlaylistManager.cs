using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using PlayerTvPC.Models;

namespace PlayerTvPC.Services
{
    /// <summary>
    /// Componente común base para la gestión de listas de reproducción (TV, Radio, etc.)
    /// Aplica el principio DRY unificando persistencia, selección activa y operaciones CRUD.
    /// </summary>
    public abstract class BasePlaylistManager
    {
        protected readonly string ConfigPath;
        protected readonly string ServiceName;
        // Si el archivo existe pero no se pudo leer ni apartar, no se guarda encima para no perder las listas
        private bool _canSave = true;
        public List<PlaylistInfo> Playlists { get; protected set; } = new List<PlaylistInfo>();

        protected BasePlaylistManager(string configFileName, string serviceName)
        {
            ServiceName = serviceName;
            var configDir = Common.AppPaths.DataDir;
            if (!Directory.Exists(configDir))
            {
                try { Directory.CreateDirectory(configDir); } catch { }
            }
            ConfigPath = Path.Combine(configDir, configFileName);
            Load();
        }

        protected abstract List<PlaylistInfo> CreateDefaultPlaylists();

        public virtual void Load()
        {
            try
            {
                if (File.Exists(ConfigPath))
                {
                    var json = File.ReadAllText(ConfigPath);
                    var list = JsonSerializer.Deserialize<List<PlaylistInfo>>(json);
                    if (list != null && list.Count > 0)
                    {
                        Playlists = list;
                        // Asegurar que al menos una lista esté activa
                        if (!Playlists.Any(p => p.IsActive))
                        {
                            Playlists[0].IsActive = true;
                        }
                        return;
                    }
                }
            }
            catch (Exception ex)
            {
                App.LogCrash($"{ServiceName}.Load", ex);
                _canSave = Common.SafeFile.KeepUnreadableCopy(ConfigPath);
            }

            Playlists = CreateDefaultPlaylists();
            Save();
        }

        public virtual void Save()
        {
            if (!_canSave) return;
            try
            {
                var options = new JsonSerializerOptions { WriteIndented = true };
                var json = JsonSerializer.Serialize(Playlists, options);
                Common.SafeFile.WriteAllText(ConfigPath, json);
            }
            catch (Exception ex)
            {
                App.LogCrash($"{ServiceName}.Save", ex);
            }
        }

        public PlaylistInfo? GetActivePlaylist()
        {
            return Playlists.FirstOrDefault(p => p.IsActive) ?? Playlists.FirstOrDefault();
        }

        public void SetActive(string playlistId)
        {
            foreach (var p in Playlists)
            {
                p.IsActive = (p.Id == playlistId);
            }
            Save();
        }

        public void Add(PlaylistInfo playlist)
        {
            Playlists.Add(playlist);
            Save();
        }

        public void Update(PlaylistInfo playlist)
        {
            var existing = Playlists.FirstOrDefault(p => p.Id == playlist.Id);
            if (existing != null)
            {
                existing.Name = playlist.Name;
                existing.PathOrUrl = playlist.PathOrUrl;
                existing.IsLocal = playlist.IsLocal;
                existing.EpgUrl = playlist.EpgUrl;
                existing.UseListEpg = playlist.UseListEpg;
                Save();
            }
        }

        public bool Delete(string playlistId)
        {
            var target = Playlists.FirstOrDefault(p => p.Id == playlistId);
            if (target != null && Playlists.Count > 1) // No permitir borrar si es la única lista
            {
                bool wasActive = target.IsActive;
                Playlists.Remove(target);
                if (wasActive && Playlists.Count > 0)
                {
                    Playlists[0].IsActive = true;
                }
                Save();
                return true;
            }
            return false;
        }

        public bool Remove(string playlistId) => Delete(playlistId);
    }
}
