using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using PlayerTvPC.Models;

namespace PlayerTvPC.Services
{
    public class FavoritesManager
    {
        private readonly string _filePath;
        private readonly HashSet<string> _favoriteIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        private bool _canSave = true;

        public event Action? FavoritesChanged;

        public FavoritesManager()
        {
            string configDir;
            try
            {
                configDir = Common.AppPaths.DataDir;
                if (!Directory.Exists(configDir))
                {
                    Directory.CreateDirectory(configDir);
                }
            }
            catch
            {
                configDir = AppDomain.CurrentDomain.BaseDirectory;
            }

            _filePath = Path.Combine(configDir, "favorites.json");
            Load();
        }

        public void Load()
        {
            try
            {
                if (File.Exists(_filePath))
                {
                    var json = File.ReadAllText(_filePath);
                    var list = JsonSerializer.Deserialize<List<string>>(json);
                    if (list != null)
                    {
                        _favoriteIds.Clear();
                        foreach (var id in list)
                        {
                            if (!string.IsNullOrWhiteSpace(id))
                            {
                                _favoriteIds.Add(id.Trim());
                            }
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                App.LogCrash("FavoritesManager.Load", ex);
                _canSave = Common.SafeFile.KeepUnreadableCopy(_filePath);
            }
        }

        public void Save()
        {
            if (!_canSave) return;
            try
            {
                var list = new List<string>(_favoriteIds);
                var json = JsonSerializer.Serialize(list);
                Common.SafeFile.WriteAllText(_filePath, json);
            }
            catch (Exception ex)
            {
                App.LogCrash("FavoritesManager.Save", ex);
            }
        }

        private IEnumerable<string> GetChannelIdentifiers(Channel channel)
        {
            if (channel == null) yield break;

            if (!string.IsNullOrWhiteSpace(channel.TvgId))
                yield return channel.TvgId.Trim();

            if (!string.IsNullOrWhiteSpace(channel.Id))
                yield return channel.Id.Trim();

            if (!string.IsNullOrWhiteSpace(channel.Name))
                yield return channel.Name.Trim();

            if (!string.IsNullOrWhiteSpace(channel.TvgName))
                yield return channel.TvgName.Trim();

            if (!string.IsNullOrWhiteSpace(channel.StreamUrl))
                yield return channel.StreamUrl.Trim();
        }

        public bool IsFavorite(Channel channel)
        {
            if (channel == null) return false;

            foreach (var id in GetChannelIdentifiers(channel))
            {
                if (_favoriteIds.Contains(id))
                    return true;
            }
            return false;
        }

        public bool ToggleFavorite(Channel channel)
        {
            if (channel == null) return false;

            bool wasFavorite = IsFavorite(channel);
            var identifiers = new List<string>(GetChannelIdentifiers(channel));

            if (wasFavorite)
            {
                // Quitar todos los posibles identificadores del canal para evitar inconsistencias
                foreach (var id in identifiers)
                {
                    _favoriteIds.Remove(id);
                }
            }
            else
            {
                // Guardar los identificadores principales (TvgId o Name o Id)
                // Se guardan TvgId y Name para asegurar persistencia cruzada entre listas
                if (!string.IsNullOrWhiteSpace(channel.TvgId))
                    _favoriteIds.Add(channel.TvgId.Trim());

                if (!string.IsNullOrWhiteSpace(channel.Name))
                    _favoriteIds.Add(channel.Name.Trim());

                if (!string.IsNullOrWhiteSpace(channel.Id))
                    _favoriteIds.Add(channel.Id.Trim());
            }

            Save();
            FavoritesChanged?.Invoke();
            return !wasFavorite;
        }

        public int Count => _favoriteIds.Count;
    }
}
