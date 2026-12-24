using System;
using System.Globalization;
using System.Linq;
using System.Text;

namespace PlayerTvPC.Services.Common
{
    /// <summary>
    /// Búsqueda de texto compartida por los módulos: sin distinguir mayúsculas ni tildes
    /// y exigiendo que aparezcan todas las palabras ("murio amor" encuentra "Murió Nuestro Amor").
    /// </summary>
    public static class TextSearch
    {
        /// <summary>Minúsculas y sin tildes: "Acción" → "accion".</summary>
        public static string Fold(string? text)
        {
            if (string.IsNullOrEmpty(text)) return string.Empty;
            var decomposed = text.Normalize(NormalizationForm.FormD);
            var sb = new StringBuilder(decomposed.Length);
            foreach (char c in decomposed)
            {
                if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark)
                    sb.Append(char.ToLowerInvariant(c));
            }
            return sb.ToString();
        }

        /// <summary>Palabras de la consulta ya normalizadas.</summary>
        public static string[] Words(string? query) =>
            Fold(query).Split(' ', StringSplitOptions.RemoveEmptyEntries);

        /// <summary>Como Matches, para un texto ya pasado por Fold: mucho más rápido al recorrer miles de elementos.</summary>
        public static bool MatchesFolded(string[] words, string foldedText)
        {
            foreach (var word in words)
            {
                if (!foldedText.Contains(word, StringComparison.Ordinal)) return false;
            }
            return true;
        }

        /// <summary>true si todas las palabras aparecen en alguno de los campos.</summary>
        public static bool Matches(string[] words, params string?[] fields)
        {
            if (words.Length == 0) return true;
            string haystack = Fold(string.Join(" ", fields));
            return words.All(w => haystack.Contains(w, StringComparison.Ordinal));
        }
    }
}
