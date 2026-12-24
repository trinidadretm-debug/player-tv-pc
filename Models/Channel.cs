using System;
using System.Collections.Generic;
using System.Linq;

namespace PlayerTvPC.Models
{
    public class Channel
    {
        public string Id { get; set; } = string.Empty;
        public string Number { get; set; } = "01";
        public string Name { get; set; } = string.Empty;
        public string TvgId { get; set; } = string.Empty;
        public string TvgName { get; set; } = string.Empty;
        public string LogoUrl { get; set; } = string.Empty;
        public string GroupTitle { get; set; } = "General";
        public string Country { get; set; } = string.Empty;
        public string StreamUrl { get; set; } = string.Empty;
        public string HttpReferrer { get; set; } = string.Empty;
        public string HttpUserAgent { get; set; } = string.Empty;
        public string Resolution { get; set; } = string.Empty;
        public string TechBadge { get; set; } = string.Empty;
        public string AudioBadge { get; set; } = string.Empty;

        public List<Programme> Programmes { get; set; } = new List<Programme>();

        public Programme? GetCurrentProgramme(DateTime now)
        {
            return Programmes.FirstOrDefault(p => p.IsLiveNow(now));
        }

        public Programme? GetNextProgramme(DateTime now)
        {
            return Programmes.FirstOrDefault(p => p.StartTime > now);
        }
    }
}
