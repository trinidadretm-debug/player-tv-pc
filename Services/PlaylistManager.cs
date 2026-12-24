using System;
using System.Collections.Generic;
using System.IO;
using PlayerTvPC.Models;

namespace PlayerTvPC.Services
{
    public class PlaylistManager : BasePlaylistManager
    {
        public PlaylistManager() : base("playlists.json", "PlaylistManager")
        {
        }

        protected override List<PlaylistInfo> CreateDefaultPlaylists()
        {
            string defaultPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "iptv_Global.m3u");
            if (!File.Exists(defaultPath))
            {
                defaultPath = Path.Combine(Environment.CurrentDirectory, "iptv_Global.m3u");
            }

            return new List<PlaylistInfo>
            {
                new PlaylistInfo
                {
                    Name = "iptv_Global",
                    PathOrUrl = defaultPath,
                    IsLocal = true,
                    EpgUrl = "https://iptv-epg.org/files/epg-do.xml.gz",
                    IsActive = true
                }
            };
        }
    }
}
