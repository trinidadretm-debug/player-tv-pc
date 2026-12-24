using System;

namespace PlayerTvPC.Services.Common
{
    /// <summary>
    /// Componente común para el análisis y extracción de atributos en listas M3U/M3U8.
    /// Centraliza la lógica de parseo de directivas #EXTINF y parámetros asociados.
    /// </summary>
    public static class M3uHelper
    {
        public static string ExtractAttribute(string line, string attr)
        {
            if (string.IsNullOrWhiteSpace(line) || string.IsNullOrWhiteSpace(attr)) return string.Empty;
            int idx = line.IndexOf(attr, StringComparison.OrdinalIgnoreCase);
            if (idx < 0) return string.Empty;
            int eq = line.IndexOf('=', idx);
            if (eq < 0 || eq > idx + attr.Length + 4) return string.Empty;
            int q1 = line.IndexOf('"', eq);
            if (q1 < 0) return string.Empty;
            int q2 = line.IndexOf('"', q1 + 1);
            if (q2 < 0) return string.Empty;
            return line.Substring(q1 + 1, q2 - q1 - 1).Trim();
        }

        /// <summary>
        /// Nombre visible de una línea #EXTINF: lo que sigue a la primera coma fuera de comillas, porque el propio
        /// nombre puede llevar comas ("Noticias, Deportes y Más"). Cadena vacía si la línea no trae nombre.
        /// </summary>
        public static string ExtractDisplayName(string line)
        {
            if (string.IsNullOrEmpty(line)) return string.Empty;
            bool inQuotes = false;
            for (int i = 0; i < line.Length; i++)
            {
                if (line[i] == '"') inQuotes = !inQuotes;
                else if (line[i] == ',' && !inQuotes) return line.Substring(i + 1).Trim();
            }

            // Comillas sin cerrar: la última coma es la mejor pista
            int last = line.LastIndexOf(',');
            return last >= 0 ? line.Substring(last + 1).Trim() : string.Empty;
        }
    }
}
