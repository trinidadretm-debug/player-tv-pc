using System;

namespace PlayerTvPC.Models
{
    public class PlaylistInfo
    {
        public string Id { get; set; } = Guid.NewGuid().ToString();
        public string Name { get; set; } = string.Empty;
        public string PathOrUrl { get; set; } = string.Empty;
        public bool IsLocal { get; set; } = true;
        public string? EpgUrl { get; set; }
        public bool UseListEpg { get; set; } = true;
        public bool IsActive { get; set; } = false;
        public DateTime AddedAt { get; set; } = DateTime.Now;
    }
}
