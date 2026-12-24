using System;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace PlayerTvPC
{
    /// <summary>Panel de la emisora: estado real de la señal y disco de vinilo que gira mientras suena.</summary>
    public partial class MainWindow
    {
        internal enum RadioSignal { Idle, Connecting, Online, Paused, Offline }

        private const double RadioDiscSecondsPerTurn = 9;

        private RadioSignal _radioSignal = RadioSignal.Idle;

        /// <summary>El badge se actualiza solo desde los eventos del reproductor: refleja si la URL responde de verdad.</summary>
        private void SetRadioSignal(RadioSignal signal)
        {
            _radioSignal = signal;

            (string badge, string header, Color color) = signal switch
            {
                RadioSignal.Online => ("● EN LÍNEA", "AHORA SUENA", Color.FromRgb(0, 255, 102)),
                RadioSignal.Connecting => ("◌ CONECTANDO", "CONECTANDO", Color.FromRgb(255, 190, 11)),
                RadioSignal.Paused => ("❚❚ EN PAUSA", "EN PAUSA", Color.FromRgb(200, 208, 220)),
                RadioSignal.Offline => ("● FUERA DE LÍNEA", "SIN SEÑAL", Color.FromRgb(255, 77, 77)),
                _ => ("○ DETENIDA", "DETENIDA", Color.FromRgb(200, 208, 220))
            };

            TxtRadioSignal.Text = badge;
            TxtRadioSignal.Foreground = new SolidColorBrush(color);
            BorderRadioSignal.Background = new SolidColorBrush(Color.FromArgb(38, color.R, color.G, color.B));
            BorderRadioSignal.BorderBrush = new SolidColorBrush(Color.FromArgb(128, color.R, color.G, color.B));
            TxtRadioTrackHeader.Text = header;
            BorderRadioTrackAccent.Background = new SolidColorBrush(color);

            // Disco solo mientras suena; en pausa vuelve el cuadro del logo
            ShowRadioDisc(signal == RadioSignal.Online);
            SpinRadioDisc(signal == RadioSignal.Online);
        }

        private void ShowRadioDisc(bool show)
        {
            var fade = TimeSpan.FromMilliseconds(320);
            RadioLogoCard.BeginAnimation(OpacityProperty, new DoubleAnimation(show ? 0 : 1, fade));

            if (show) RadioDisc.Visibility = Visibility.Visible;
            var discFade = new DoubleAnimation(show ? 1 : 0, fade);
            if (!show)
            {
                discFade.Completed += (_, _) =>
                {
                    if (_radioSignal != RadioSignal.Online)
                        RadioDisc.Visibility = Visibility.Collapsed;
                };
            }
            RadioDisc.BeginAnimation(OpacityProperty, discFade);
        }

        private void SpinRadioDisc(bool spin)
        {
            // Se conserva el ángulo actual para que el disco no salte al parar o reanudar
            double angle = RadioDiscRotation.Angle % 360;
            RadioDiscRotation.BeginAnimation(RotateTransform.AngleProperty, null);
            RadioDiscRotation.Angle = angle;

            if (!spin) return;

            RadioDiscRotation.BeginAnimation(RotateTransform.AngleProperty, new DoubleAnimation(angle, angle + 360, TimeSpan.FromSeconds(RadioDiscSecondsPerTurn))
            {
                RepeatBehavior = RepeatBehavior.Forever
            });
        }

        /// <summary>Sin ICY, VLC usa como título el nombre del archivo de la URL ("stream", "index.m3u8"...): eso no es una canción.</summary>
        internal static bool IsUsefulRadioMetadata(string? value)
        {
            if (string.IsNullOrWhiteSpace(value)) return false;

            string text = value.Trim();
            if (text.Contains("://", StringComparison.Ordinal)) return false;

            // Restos como ";" o "-" que dejan algunas URL de Shoutcast
            bool hasLetterOrDigit = false;
            foreach (char c in text) hasLetterOrDigit |= char.IsLetterOrDigit(c);
            if (!hasLetterOrDigit) return false;

            string[] generic = { "stream", "live", "radio", "unknown", "index", "playlist", "listen", "icecast", "shoutcast", "-" };
            foreach (var word in generic)
            {
                if (text.Equals(word, StringComparison.OrdinalIgnoreCase)) return false;
            }

            string[] fileEndings = { ".m3u8", ".m3u", ".mp3", ".aac", ".ogg", ".opus", ".pls", ".ts" };
            foreach (var ending in fileEndings)
            {
                if (text.EndsWith(ending, StringComparison.OrdinalIgnoreCase)) return false;
            }

            return true;
        }
    }
}
