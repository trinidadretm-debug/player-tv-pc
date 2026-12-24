using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

namespace PlayerTvPC.Services
{
    /// <summary>Ficha de una película obtenida de TMDB.</summary>
    public class TmdbMovie
    {
        public string Title { get; set; } = "";
        public string OriginalTitle { get; set; } = "";
        public string Overview { get; set; } = "";
        public string Year { get; set; } = "";
        public int RuntimeMinutes { get; set; }
        public double Rating { get; set; }
        public List<string> Genres { get; set; } = new();
        public string Director { get; set; } = "";
        public List<string> Cast { get; set; } = new();
        public string PosterUrl { get; set; } = "";
    }

    /// <summary>Busca en TMDB por el nombre del archivo y guarda el resultado en disco.</summary>
    public static class TmdbService
    {
        private const string ApiBase = "https://api.themoviedb.org/3";
        private const string Language = "es-MX";
        private const string PosterBase = "https://image.tmdb.org/t/p/w342";
        private const int MaxCastNames = 6;

        private static readonly HttpClient Client = new() { Timeout = TimeSpan.FromSeconds(12) };
        private static readonly string DataDir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "PlayerTvPC");
        private static readonly string CacheDir = Path.Combine(DataDir, "cache", "tmdb");

        private static readonly Regex YearRegex = new(@"[\(\[\s\.](19\d{2}|20\d{2})[\)\]\s\.]?", RegexOptions.Compiled);
        private static readonly Regex JunkRegex = new(
            @"\b(1080p|720p|2160p|4k|uhd|hdrip|brrip|bluray|blu-ray|web-?dl|webrip|dvdrip|hdtv|x264|x265|h264|h265|hevc|aac|dts|latino|castellano|español|espanol|dual|subtitulado)\b.*$",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);
        private static readonly Regex EpisodeRegex = new(@"\b[sS]\d{1,2}[eE]\d{1,3}\b|\b\d{1,2}x\d{2}\b", RegexOptions.Compiled);

        /// <summary>La clave se guarda solo en este PC, nunca en el programa ni en el instalador.</summary>
        private static string? ReadApiKey()
        {
            try
            {
                string file = Path.Combine(DataDir, "tmdb_api_key.txt");
                if (!File.Exists(file)) return null;
                string key = File.ReadAllText(file).Trim();
                return key.Length > 0 ? key : null;
            }
            catch (IOException)
            {
                return null;
            }
        }

        /// <summary>"13 fantasmas (2001)" → ("13 fantasmas", "2001"). Null si parece un capítulo de serie.</summary>
        public static (string Title, string? Year)? ParseFileTitle(string? fileTitle)
        {
            if (string.IsNullOrWhiteSpace(fileTitle) || EpisodeRegex.IsMatch(fileTitle)) return null;

            string text = fileTitle.Trim();
            if (!text.Contains(' ')) text = text.Replace('.', ' ').Replace('_', ' ');

            string? year = null;
            // Se toma el último año: en "2001 Odisea del espacio (1968)" el del título no cuenta
            var years = YearRegex.Matches(text + " ");
            if (years.Count > 0)
            {
                var last = years[years.Count - 1];
                year = last.Groups[1].Value;
                text = text.Substring(0, last.Index);
            }

            text = JunkRegex.Replace(text, "").Trim(' ', '-', '_', '.', '(', ')', '[', ']');
            if (text.Length == 0) return null;
            return (text, year);
        }

        private static string Compact(string text) => new(Common.TextSearch.Fold(text).Where(char.IsLetterOrDigit).ToArray());

        /// <returns>La ficha; null si no hay clave, no hay conexión o no se encontró con seguridad.</returns>
        public static async Task<TmdbMovie?> GetMovieAsync(string fileTitle, string cacheKey)
        {
            var parsed = ParseFileTitle(fileTitle);
            string? apiKey = ReadApiKey();
            if (parsed == null) return null;

            string cacheFile = Path.Combine(CacheDir, Common.HashHelper.GetDeterministicHash(cacheKey) + ".json");
            try
            {
                if (File.Exists(cacheFile))
                {
                    var cached = JsonSerializer.Deserialize<TmdbMovie>(await File.ReadAllTextAsync(cacheFile));
                    if (cached != null) return cached;
                }
            }
            catch (Exception ex) when (ex is IOException or JsonException)
            {
                // Se vuelve a pedir a TMDB
            }

            if (apiKey == null) return null;

            try
            {
                int? id = await FindMovieIdAsync(apiKey, parsed.Value.Title, parsed.Value.Year);
                if (id == null) return null;

                var movie = await LoadDetailsAsync(apiKey, id.Value);
                Directory.CreateDirectory(CacheDir);
                await File.WriteAllTextAsync(cacheFile, JsonSerializer.Serialize(movie));
                return movie;
            }
            catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException or IOException or KeyNotFoundException or InvalidOperationException)
            {
                // Solo el tipo de error: la URL lleva la clave y no debe quedar en el registro
                App.LogInfo("TmdbService", $"No se pudo consultar TMDB: {ex.GetType().Name}");
                return null;
            }
        }

        private static string Url(string apiKey, string path, string query) =>
            $"{ApiBase}{path}?api_key={Uri.EscapeDataString(apiKey)}&language={Language}{query}";

        private static async Task<int?> FindMovieIdAsync(string apiKey, string title, string? year)
        {
            string query = "&query=" + Uri.EscapeDataString(title);
            if (year != null)
            {
                using var withYear = JsonDocument.Parse(await Client.GetStringAsync(Url(apiKey, "/search/movie", query + "&year=" + year)));
                var results = withYear.RootElement.GetProperty("results");
                // Nombre y año juntos bastan para fiarse del primer resultado
                if (results.GetArrayLength() > 0) return results[0].GetProperty("id").GetInt32();
            }

            // Sin año (o sin resultado con él) solo se acepta si el título coincide de verdad
            using var doc = JsonDocument.Parse(await Client.GetStringAsync(Url(apiKey, "/search/movie", query)));
            string wanted = Compact(title);
            foreach (var result in doc.RootElement.GetProperty("results").EnumerateArray())
            {
                string name = result.TryGetProperty("title", out var t) ? t.GetString() ?? "" : "";
                string original = result.TryGetProperty("original_title", out var o) ? o.GetString() ?? "" : "";
                if (Compact(name) == wanted || Compact(original) == wanted) return result.GetProperty("id").GetInt32();
            }
            return null;
        }

        private static async Task<TmdbMovie> LoadDetailsAsync(string apiKey, int id)
        {
            using var doc = JsonDocument.Parse(await Client.GetStringAsync(Url(apiKey, $"/movie/{id}", "&append_to_response=credits")));
            var root = doc.RootElement;
            string Text(string name) => root.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() ?? "" : "";

            string release = Text("release_date");
            var movie = new TmdbMovie
            {
                Title = Text("title"),
                OriginalTitle = Text("original_title"),
                Overview = Text("overview"),
                Year = release.Length >= 4 ? release.Substring(0, 4) : "",
                RuntimeMinutes = root.TryGetProperty("runtime", out var runtime) && runtime.ValueKind == JsonValueKind.Number ? runtime.GetInt32() : 0,
                Rating = root.TryGetProperty("vote_average", out var rating) && rating.ValueKind == JsonValueKind.Number ? rating.GetDouble() : 0,
                PosterUrl = Text("poster_path").Length > 0 ? PosterBase + Text("poster_path") : ""
            };

            foreach (var genre in root.GetProperty("genres").EnumerateArray())
            {
                movie.Genres.Add(genre.GetProperty("name").GetString() ?? "");
            }

            if (root.TryGetProperty("credits", out var credits))
            {
                movie.Cast = credits.GetProperty("cast").EnumerateArray().Take(MaxCastNames)
                    .Select(c => c.GetProperty("name").GetString() ?? "").ToList();
                movie.Director = string.Join(", ", credits.GetProperty("crew").EnumerateArray()
                    .Where(c => c.GetProperty("job").GetString() == "Director")
                    .Select(c => c.GetProperty("name").GetString() ?? ""));
            }
            return movie;
        }
    }
}
