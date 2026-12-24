using System;
using System.Collections.Generic;
using System.IO;
using PlayerTvPC.Models;

namespace PlayerTvPC.Services
{
    public class RadioPlaylistManager : BasePlaylistManager
    {
        public RadioPlaylistManager() : base("radio_playlists.json", "RadioPlaylistManager")
        {
        }

        protected override List<PlaylistInfo> CreateDefaultPlaylists()
        {
            string defaultPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "radios_rd-logo.m3u");
            if (!File.Exists(defaultPath))
            {
                defaultPath = Path.Combine(Environment.CurrentDirectory, "radios_rd-logo.m3u");
            }

            return new List<PlaylistInfo>
            {
                new PlaylistInfo
                {
                    Name = "Radios Dominicanas e Internacionales (radios_rd-logo)",
                    PathOrUrl = defaultPath,
                    IsLocal = true,
                    IsActive = true
                }
            };
        }
    }
}
