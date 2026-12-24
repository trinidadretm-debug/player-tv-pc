using System;
using System.Collections.Concurrent;
using System.IO;

namespace PlayerTvPC.Services.Common
{
    /// <summary>Guardado seguro de los datos del usuario: nunca deja un archivo a medias ni pisa uno que no se pudo leer.</summary>
    public static class SafeFile
    {
        private static readonly ConcurrentDictionary<string, object> Locks = new(StringComparer.OrdinalIgnoreCase);

        /// <summary>Escribe en un temporal y lo cambia de golpe; los guardados del mismo archivo van en serie.</summary>
        public static void WriteAllText(string path, string text)
        {
            lock (Locks.GetOrAdd(path, _ => new object()))
            {
                string temp = path + ".tmp";
                File.WriteAllText(temp, text);
                File.Move(temp, path, true);
            }
        }

        /// <summary>Aparta una copia de un archivo que no se pudo leer.</summary>
        /// <returns>true si la copia quedó hecha y, por tanto, ya se puede guardar encima</returns>
        public static bool KeepUnreadableCopy(string path)
        {
            try
            {
                File.Copy(path, $"{path}.ilegible-{DateTime.Now:yyyyMMdd-HHmmss}", true);
                return true;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                App.LogCrash("SafeFile.KeepUnreadableCopy", ex);
                return false;
            }
        }
    }
}
