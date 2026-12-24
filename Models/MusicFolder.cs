using System.Collections.Generic;

namespace PlayerTvPC.Models
{
    public class MusicFolder
    {
        public string FolderPath { get; set; } = string.Empty;
        public string FolderName { get; set; } = string.Empty;
        public List<MusicTrack> Tracks { get; set; } = new();

        public int TrackCount => Tracks.Count;
        public string TrackCountStr => $"{TrackCount} {(TrackCount == 1 ? "canción" : "canciones")}";

        public override string ToString() => FolderName;
    }
}
