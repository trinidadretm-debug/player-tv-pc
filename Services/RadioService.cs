using System;
using System.Collections.Generic;
using System.IO;
using System.Net.Http;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using PlayerTvPC.Models;

namespace PlayerTvPC.Services
{
    public class RadioService
    {
        private static readonly HttpClient _httpClient = new HttpClient { Timeout = TimeSpan.FromSeconds(15) };

        public async Task<List<RadioStation>> LoadRadioStationsAsync(string? pathOrUrl)
        {
            var stations = new List<RadioStation>();
            if (string.IsNullOrWhiteSpace(pathOrUrl)) return stations;

            try
            {
                string content = string.Empty;
                if (pathOrUrl.StartsWith("http://", StringComparison.OrdinalIgnoreCase) ||
                    pathOrUrl.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
                {
                    content = await _httpClient.GetStringAsync(pathOrUrl);
                }
                else
                {
                    string localPath = pathOrUrl;
                    if (!File.Exists(localPath))
                    {
                        var candidate = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, Path.GetFileName(pathOrUrl));
                        if (File.Exists(candidate)) localPath = candidate;
                    }
                    if (File.Exists(localPath))
                    {
                        content = await File.ReadAllTextAsync(localPath);
                    }
                }

                if (string.IsNullOrWhiteSpace(content)) return stations;

                using var reader = new StringReader(content);
                string? line;
                RadioStation? current = null;

                while ((line = reader.ReadLine()) != null)
                {
                    var trimmed = line.Trim();
                    if (string.IsNullOrWhiteSpace(trimmed)) continue;

                    if (trimmed.StartsWith("#EXTINF:", StringComparison.OrdinalIgnoreCase))
                    {
                        current = new RadioStation();

                        // 1. Logo
                        current.LogoUrl = ExtractAttribute(trimmed, "tvg-logo");

                        // 2. País
                        var countryCode = ExtractAttribute(trimmed, "tvg-country");
                        if (!string.IsNullOrWhiteSpace(countryCode))
                        {
                            current.Country = MapCountryCode(countryCode);
                        }
                        else
                        {
                            var groupTitle = ExtractAttribute(trimmed, "group-title");
                            if (!string.IsNullOrWhiteSpace(groupTitle) && IsCountry(groupTitle))
                            {
                                current.Country = groupTitle;
                            }
                            else
                            {
                                current.Country = "República Dominicana";
                            }
                        }

                        // 3. Nombre
                        var displayName = Common.M3uHelper.ExtractDisplayName(trimmed);
                        if (displayName.Length > 0)
                        {
                            current.Name = displayName;
                        }
                        else
                        {
                            var tvgName = ExtractAttribute(trimmed, "tvg-name");
                            current.Name = !string.IsNullOrWhiteSpace(tvgName) ? tvgName : "Emisora Online";
                        }

                        // 4. Género (a partir del nombre y del grupo, nunca de la URL del logo)
                        var genreAttr = ExtractAttribute(trimmed, "group-title");
                        if (string.IsNullOrWhiteSpace(genreAttr)) genreAttr = ExtractAttribute(trimmed, "tvg-genre");
                        current.Genre = DetectGenre(current.Name, genreAttr);

                        // 5. Dial (e.g. "88.1 FM", "106.1 FM", "90.1 FM")
                        var dialMatch = Regex.Match(current.Name, @"(\d{2,3}(\.\d)?\s*(FM|AM))", RegexOptions.IgnoreCase);
                        if (dialMatch.Success)
                        {
                            current.Dial = dialMatch.Value.ToUpperInvariant();
                        }

                        current.TvgId = ExtractAttribute(trimmed, "tvg-id");
                    }
                    else if (!trimmed.StartsWith("#") && current != null)
                    {
                        current.StreamUrl = trimmed;
                        stations.Add(current);
                        current = null;
                    }
                }
            }
            catch (Exception ex)
            {
                App.LogCrash("LoadRadioStationsAsync", ex);
            }

            return stations;
        }

        private static string ExtractAttribute(string line, string attr)
        {
            return Common.M3uHelper.ExtractAttribute(line, attr);
        }

        private static string MapCountryCode(string code)
        {
            var upper = code.Trim().ToUpperInvariant();
            return upper switch
            {
                "DO" => "República Dominicana",
                "CO" => "Colombia",
                "MX" => "México",
                "AR" => "Argentina",
                "ES" => "España",
                "US" => "Estados Unidos",
                "PR" => "Puerto Rico",
                "CL" => "Chile",
                "PE" => "Perú",
                "VE" => "Venezuela",
                "EC" => "Ecuador",
                "BR" => "Brasil",
                _ => upper
            };
        }

        private static bool IsCountry(string val)
        {
            var lower = val.ToLowerInvariant();
            return lower.Contains("dominic") || lower.Contains("colomb") || lower.Contains("mexic") ||
                   lower.Contains("argent") || lower.Contains("españ") || lower.Contains("estados unidos");
        }

        // Palabras clave por género. Se buscan como comienzo de palabra en el nombre y el grupo
        // (antes "fe" clasificaba "Festival" o "Diferente" como Cristiana, y se miraba también la URL del logo)
        private static readonly (string Genre, Regex Pattern)[] GenreRules =
        {
            ("Bachata", new Regex(@"\bbachat", RegexOptions.IgnoreCase | RegexOptions.Compiled)),
            ("Salsa", new Regex(@"\bsalsa", RegexOptions.IgnoreCase | RegexOptions.Compiled)),
            ("Merengue", new Regex(@"\bmerengu", RegexOptions.IgnoreCase | RegexOptions.Compiled)),
            ("Urbano", new Regex(@"\b(urban|reggaet|dembow|trap)", RegexOptions.IgnoreCase | RegexOptions.Compiled)),
            ("Romántica", new Regex(@"\b(balada|romant|románt|romance)", RegexOptions.IgnoreCase | RegexOptions.Compiled)),
            ("Rock", new Regex(@"\b(rock|metal)\b", RegexOptions.IgnoreCase | RegexOptions.Compiled)),
            ("Cristiana", new Regex(@"\b(cristian|evangel|gospel|devocional|adoraci|alabanza)", RegexOptions.IgnoreCase | RegexOptions.Compiled)),
            ("Noticias / Talk", new Regex(@"\b(noticia|news|informativ|talk)", RegexOptions.IgnoreCase | RegexOptions.Compiled)),
            ("Pop", new Regex(@"\bpop\b", RegexOptions.IgnoreCase | RegexOptions.Compiled)),
            ("Instrumental / Jazz", new Regex(@"\b(jazz|instrumental|clasica|clásica)", RegexOptions.IgnoreCase | RegexOptions.Compiled)),
            ("Tropical", new Regex(@"\btropical", RegexOptions.IgnoreCase | RegexOptions.Compiled)),
        };

        private static string DetectGenre(string name, string groupTitle)
        {
            var combined = $"{groupTitle} {name}";
            foreach (var (genre, pattern) in GenreRules)
            {
                if (pattern.IsMatch(combined)) return genre;
            }

            if (!string.IsNullOrWhiteSpace(groupTitle) && !IsCountry(groupTitle))
            {
                return groupTitle;
            }
            return "Variada / Éxitos";
        }
    }
}
