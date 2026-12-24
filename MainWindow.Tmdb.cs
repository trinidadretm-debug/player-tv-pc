using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using PlayerTvPC.Models;
using PlayerTvPC.Services;

namespace PlayerTvPC
{
    /// <summary>Ficha de TMDB debajo del reproductor para las películas locales.</summary>
    public partial class MainWindow
    {
        private async Task LoadMovieInfoAsync(VideoItem video)
        {
            PnlWatchMovieInfo.Visibility = Visibility.Collapsed;
            if (!video.IsLocalFile) return;

            var movie = await TmdbService.GetMovieAsync(video.Title, video.VideoUrl);

            // Pudo cambiarse de vídeo mientras llegaba la respuesta
            if (movie == null || _currentVideo != video) return;
            ShowMovieInfo(movie);
        }

        internal static string MovieMetaLine(TmdbMovie movie)
        {
            var parts = new List<string>();
            if (movie.Year.Length > 0) parts.Add(movie.Year);
            if (movie.RuntimeMinutes > 0)
            {
                parts.Add(movie.RuntimeMinutes >= 60
                    ? $"{movie.RuntimeMinutes / 60} h {movie.RuntimeMinutes % 60} min"
                    : $"{movie.RuntimeMinutes} min");
            }
            if (movie.Genres.Count > 0) parts.Add(string.Join(", ", movie.Genres));
            if (movie.Rating > 0) parts.Add($"★ {movie.Rating.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture)}");
            return string.Join("  •  ", parts);
        }

        private void ShowMovieInfo(TmdbMovie movie)
        {
            TxtMovieTitle.Text = movie.Title;
            bool showOriginal = movie.OriginalTitle.Length > 0 && !movie.OriginalTitle.Equals(movie.Title, StringComparison.OrdinalIgnoreCase);
            TxtMovieOriginalTitle.Text = showOriginal ? movie.OriginalTitle : "";
            TxtMovieOriginalTitle.Visibility = showOriginal ? Visibility.Visible : Visibility.Collapsed;

            TxtMovieMeta.Text = MovieMetaLine(movie);
            TxtMovieOverview.Text = movie.Overview.Length > 0 ? movie.Overview : "Sin sinopsis disponible en español.";

            TxtMovieDirector.Text = movie.Director.Length > 0 ? $"Dirección: {movie.Director}" : "";
            TxtMovieDirector.Visibility = movie.Director.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
            TxtMovieCast.Text = movie.Cast.Count > 0 ? $"Reparto: {string.Join(", ", movie.Cast)}" : "";
            TxtMovieCast.Visibility = movie.Cast.Count > 0 ? Visibility.Visible : Visibility.Collapsed;

            Common.ChannelLogo.Load(ImgMoviePoster, movie.PosterUrl);
            BorderMoviePoster.Visibility = movie.PosterUrl.Length > 0 ? Visibility.Visible : Visibility.Collapsed;

            PnlWatchMovieInfo.Visibility = Visibility.Visible;
        }
    }
}
