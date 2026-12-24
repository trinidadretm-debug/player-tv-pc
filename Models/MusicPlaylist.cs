using System;
using System.Collections.Generic;

namespace PlayerTvPC.Models
{
    /// <summary>Lista de favoritos creada por el usuario; guarda las rutas de sus canciones.</summary>
    public class MusicPlaylist
    {
        public string Id { get; set; } = Guid.NewGuid().ToString("N");
        public string Name { get; set; } = string.Empty;
        /// <summary>Color del corazón de la lista, en formato #RRGGBB.</summary>
        public string Color { get; set; } = string.Empty;
        public List<string> TrackPaths { get; set; } = new();
    }
}
