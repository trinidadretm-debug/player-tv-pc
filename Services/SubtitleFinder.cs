using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace PlayerTvPC.Services
{
    /// <summary>Busca los archivos de subtítulos que acompañan a un vídeo.</summary>
    public static class SubtitleFinder
    {
        public static readonly string[] Extensions = { ".srt", ".ass", ".ssa", ".vtt", ".sub" };
        private static readonly string[] Folders = { "", "Subs", "Subtitles", "Subtitulos", "Subtítulos" };

        /// <summary>
        /// "Película.srt" y "Película.es.srt", junto al vídeo o en su carpeta de subtítulos. Los de español van primero.
        /// </summary>
        public static List<string> Find(string videoPath)
        {
            string? dir = Path.GetDirectoryName(videoPath);
            string name = Path.GetFileNameWithoutExtension(videoPath);
            if (string.IsNullOrEmpty(dir) || name.Length == 0) return new();

            var found = new List<string>();
            foreach (string folder in Folders)
            {
                try
                {
                    string path = Path.Combine(dir, folder);
                    if (!Directory.Exists(path)) continue;
                    found.AddRange(Directory.EnumerateFiles(path).Where(f => BelongsTo(name, f)));
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    App.LogInfo("SubtitleFinder", ex.Message);
                }
            }

            return found.Distinct(StringComparer.OrdinalIgnoreCase)
                .OrderBy(f => IsSpanish(name, f) ? 0 : 1)
                .ThenBy(f => f, StringComparer.OrdinalIgnoreCase)
                .ToList();
        }

        private static bool BelongsTo(string videoName, string file)
        {
            if (!Extensions.Contains(Path.GetExtension(file), StringComparer.OrdinalIgnoreCase)) return false;
            string name = Path.GetFileNameWithoutExtension(file);
            // Tras el nombre solo vale un separador: "Saga 1" no es de "Saga 10"
            return name.StartsWith(videoName, StringComparison.OrdinalIgnoreCase)
                && (name.Length == videoName.Length || name[videoName.Length] is '.' or '_' or '-' or ' ' or '[' or '(');
        }

        private static bool IsSpanish(string videoName, string file)
        {
            string suffix = Path.GetFileNameWithoutExtension(file).Substring(videoName.Length);
            return suffix.Split('.', '_', '-', ' ', '[', ']', '(', ')')
                .Any(w => w.ToLowerInvariant() is "es" or "spa" or "esp" or "lat" or "spanish" or "español" or "espanol" or "castellano" or "latino");
        }
    }
}
