using System;

namespace PlayerTvPC.Services.Common
{
    /// <summary>
    /// Utilidades de hashing determinista compartidas para evitar duplicación
    /// y asegurar nombres consistentes de caché en disco a través de reinicios del proceso.
    /// </summary>
    public static class HashHelper
    {
        public static string GetDeterministicHash(string text)
        {
            if (string.IsNullOrEmpty(text)) return "00000000";
            unchecked
            {
                uint hash = 2166136261;
                foreach (char c in text.ToLowerInvariant())
                {
                    hash ^= c;
                    hash *= 16777619;
                }
                return hash.ToString("x8");
            }
        }
    }
}
