using System;
using System.IO;

namespace PlayerTvPC.Services.Common
{
    public static class AppPaths
    {
        /// <summary>Carpeta de datos del usuario. Las pruebas la cambian por una temporal para no tocar los datos reales.</summary>
        public static string DataDir { get; set; } = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "PlayerTvPC");
    }
}
