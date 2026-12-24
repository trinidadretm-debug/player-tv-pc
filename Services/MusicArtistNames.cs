using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace PlayerTvPC.Services
{
    /// <summary>
    /// Une en un solo artista todas sus entradas: colaboraciones ("Camilo Sesto␀Alaska", "El Alfa x Farina")
    /// y variantes de escritura ("Rubén Blades" / "Ruben Blades"). La canción sigue mostrando a todos sus intérpretes.
    /// </summary>
    public static class MusicArtistNames
    {
        // Separan siempre a dos intérpretes
        private static readonly Regex StrongSeparator = new(
            @"\0|;|\s/\s|\s\(?(?:feat\.?|ft\.?|featuring)\s|\sx\s|\s❌\s|\sa\s+d[uú]o\s+con\s",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        // Pueden ser parte del nombre ("Wisin & Yandel", "Earth, Wind & Fire"): solo se separan si el primero ya es artista
        private static readonly Regex SoftSeparator = new(
            @"\s&\s|,\s*|\sy\s|\scon\s|\svs\.?\s",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        /// <summary>Quita marcas invisibles de las etiquetas; los varios intérpretes quedan separados por comas para mostrarlos.</summary>
        public static string CleanForDisplay(string? raw)
        {
            if (string.IsNullOrEmpty(raw)) return string.Empty;
            var parts = raw.Replace("﻿", string.Empty)
                .Split(new[] { '\0', ';' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            return string.Join(", ", parts);
        }

        /// <summary>Clave de comparación: sin tildes, mayúsculas ni signos.</summary>
        public static string Key(string? name)
        {
            if (string.IsNullOrEmpty(name)) return string.Empty;
            var sb = new StringBuilder(name.Length);
            foreach (char c in name.Normalize(NormalizationForm.FormD))
            {
                if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark && char.IsLetterOrDigit(c))
                {
                    sb.Append(char.ToLowerInvariant(c));
                }
            }
            return sb.ToString();
        }

        private static string FirstByStrongSeparator(string? raw)
        {
            string text = (raw ?? string.Empty).Replace("﻿", string.Empty).Trim();
            var match = StrongSeparator.Match(text);
            // Sin texto delante del separador no hay primer intérprete
            while (match.Success && text.Substring(0, match.Index).Trim().Length == 0)
            {
                text = text.Substring(match.Index + match.Length).Trim();
                match = StrongSeparator.Match(text);
            }
            return (match.Success ? text.Substring(0, match.Index) : text).Trim();
        }

        /// <summary>Para cada nombre tal como viene en las etiquetas, el artista principal con su escritura más frecuente.</summary>
        public static Dictionary<string, string> ResolvePrimaryArtists(IEnumerable<string> rawArtists)
        {
            var rawCounts = rawArtists.GroupBy(a => a ?? string.Empty).ToDictionary(g => g.Key, g => g.Count());

            var firstOfRaw = rawCounts.Keys.ToDictionary(raw => raw, FirstByStrongSeparator);
            var tracksByKey = new Dictionary<string, int>();
            foreach (var pair in firstOfRaw)
            {
                string key = Key(pair.Value);
                tracksByKey[key] = tracksByKey.GetValueOrDefault(key) + rawCounts[pair.Key];
            }

            // Resolver los separadores dudosos usando lo que ya se sabe de la biblioteca
            var primaryOfRaw = new Dictionary<string, string>();
            var spellings = new Dictionary<string, Dictionary<string, int>>();
            foreach (var pair in firstOfRaw)
            {
                string name = SplitBySoftSeparator(pair.Value, tracksByKey);
                primaryOfRaw[pair.Key] = name;

                string key = Key(name);
                if (!spellings.TryGetValue(key, out var forms)) spellings[key] = forms = new Dictionary<string, int>();
                forms[name] = forms.GetValueOrDefault(name) + rawCounts[pair.Key];
            }

            var bestSpelling = spellings.ToDictionary(
                s => s.Key,
                s => s.Value.OrderByDescending(f => f.Value).ThenBy(f => f.Key, StringComparer.Ordinal).First().Key);

            return primaryOfRaw.ToDictionary(p => p.Key, p => bestSpelling[Key(p.Value)]);
        }

        private static string SplitBySoftSeparator(string name, Dictionary<string, int> tracksByKey)
        {
            int ownTracks = tracksByKey.GetValueOrDefault(Key(name));
            foreach (Match match in SoftSeparator.Matches(name))
            {
                string left = name.Substring(0, match.Index).Trim();
                // "Wisin & Yandel" no se parte aunque exista "Wisin": el dúo tiene más canciones
                if (left.Length > 0 && tracksByKey.GetValueOrDefault(Key(left)) > ownTracks) return left;
            }
            return name;
        }
    }
}
