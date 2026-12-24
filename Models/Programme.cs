using System;

namespace PlayerTvPC.Models
{
    public class Programme
    {
        public string Id { get; set; } = Guid.NewGuid().ToString();
        public string Title { get; set; } = string.Empty;
        public string Description { get; set; } = string.Empty;
        public DateTime StartTime { get; set; }
        public DateTime StopTime { get; set; }
        public string Category { get; set; } = "General";
        public string Rating { get; set; } = "ATP";
        public string? IconUrl { get; set; }

        public double DurationMinutes => (StopTime - StartTime).TotalMinutes;
        public string StartTimeStr => StartTime.ToString("HH:mm");
        public string StopTimeStr => StopTime.ToString("HH:mm");
        public string TimeRangeStr => $"{StartTimeStr} — {StopTimeStr}";

        public bool IsLiveNow(DateTime now) => now >= StartTime && now < StopTime;

        public double GetProgressPercentage(DateTime now)
        {
            if (now < StartTime) return 0;
            if (now >= StopTime) return 100;
            var total = (StopTime - StartTime).TotalSeconds;
            var elapsed = (now - StartTime).TotalSeconds;
            return Math.Clamp((elapsed / total) * 100.0, 0, 100);
        }

        public int GetRemainingMinutes(DateTime now)
        {
            if (now >= StopTime) return 0;
            var remaining = (StopTime - now).TotalMinutes;
            return Math.Max(0, (int)Math.Ceiling(remaining));
        }
    }
}
