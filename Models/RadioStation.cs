using System;
using System.ComponentModel;
using System.Runtime.CompilerServices;

namespace PlayerTvPC.Models
{
    public class RadioStation : INotifyPropertyChanged
    {
        public string Id { get; set; } = Guid.NewGuid().ToString("N");
        public string Name { get; set; } = string.Empty;
        public string StreamUrl { get; set; } = string.Empty;
        public string LogoUrl { get; set; } = string.Empty;
        public string Country { get; set; } = "República Dominicana";
        public string Genre { get; set; } = "General";
        public string Dial { get; set; } = string.Empty;
        public string TvgId { get; set; } = string.Empty;

        public bool HasDial => !string.IsNullOrWhiteSpace(Dial);
        public bool HasLogo => !string.IsNullOrWhiteSpace(LogoUrl);

        private bool _isTuned = false;
        public bool IsTuned
        {
            get => _isTuned;
            set
            {
                if (_isTuned != value)
                {
                    _isTuned = value;
                    OnPropertyChanged();
                }
            }
        }

        public event PropertyChangedEventHandler? PropertyChanged;
        protected void OnPropertyChanged([CallerMemberName] string? name = null)
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
        }

        public override string ToString() => Name;
    }
}
