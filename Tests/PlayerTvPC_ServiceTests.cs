using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using NUnit.Framework;
using PlayerTvPC.Models;
using PlayerTvPC.Services;

namespace PlayerTvPC.Tests
{
    [TestFixture]
    public class M3uParserServiceTests
    {
        [Test]
        public void ParseM3u_ValidM3uContent_ExtractsChannelsAndEpgUrlCorrectly()
        {
            var parser = new M3uParserService();
            string m3uContent = @"#EXTM3U url-tvg=""https://example.com/epg.xml.gz""
#EXTINF:-1 tvg-id=""teleantillas.do"" tvg-name=""Teleantillas 2"" tvg-logo=""https://example.com/logo2.png"" group-title=""República Dominicana"",Teleantillas HD
https://stream.example.com/live/ch2.m3u8
#EXTINF:-1 tvg-id=""colorvision.do"" tvg-name=""Color Vision 9"" tvg-logo=""https://example.com/logo9.png"" group-title=""Nacionales"",Color Visión 9
https://stream.example.com/live/ch9.m3u8|Referer=https://colorvision.com.do/&User-Agent=Mozilla/5.0";

            var channels = parser.ParseM3u(m3uContent);

            Assert.That(channels, Is.Not.Null);
            Assert.That(channels.Count, Is.EqualTo(2));

            // Canal 1
            var ch1 = channels[0];
            Assert.That(ch1.Name, Is.EqualTo("Teleantillas HD"));
            Assert.That(ch1.TvgId, Is.EqualTo("teleantillas.do"));
            Assert.That(ch1.TvgName, Is.EqualTo("Teleantillas 2"));
            Assert.That(ch1.LogoUrl, Is.EqualTo("https://example.com/logo2.png"));
            Assert.That(ch1.GroupTitle, Is.EqualTo("República Dominicana"));
            Assert.That(ch1.StreamUrl, Is.EqualTo("https://stream.example.com/live/ch2.m3u8"));

            // Canal 2 con Headers
            var ch2 = channels[1];
            Assert.That(ch2.Name, Is.EqualTo("Color Visión 9"));
            Assert.That(ch2.StreamUrl, Is.EqualTo("https://stream.example.com/live/ch9.m3u8"));
            Assert.That(ch2.HttpReferrer, Is.EqualTo("https://colorvision.com.do/"));
            Assert.That(ch2.HttpUserAgent, Is.EqualTo("Mozilla/5.0"));

            // EPG extraído del encabezado EXTM3U
            Assert.That(parser.ExtractedEpgUrl, Is.EqualTo("https://example.com/epg.xml.gz"));
        }

        [Test]
        public void ParseM3u_MalformedOrEmptyLines_HandlesGracefullyWithoutCrash()
        {
            var parser = new M3uParserService();
            string m3uContent = @"
#EXTM3U
# Linea de comentario invalida
#EXTINF:-1,Canal Sin Metadata
https://stream.example.com/live/unknown.m3u8

";

            var channels = parser.ParseM3u(m3uContent);

            Assert.That(channels, Is.Not.Null);
            Assert.That(channels.Count, Is.EqualTo(1));
            Assert.That(channels[0].Name, Is.EqualTo("Canal Sin Metadata"));
            Assert.That(channels[0].StreamUrl, Is.EqualTo("https://stream.example.com/live/unknown.m3u8"));
        }
    }

    [TestFixture]
    public class XmltvParserServiceTests
    {
        [Test]
        public void ParseXmltvContent_ValidXml_ExtractsProgrammesAndDisplayNames()
        {
            var parser = new XmltvParserService();
            string xmlContent = @"<?xml version=""1.0"" encoding=""UTF-8""?>
<tv>
  <channel id=""teleantillas.do"">
    <display-name>Teleantillas Canal 2</display-name>
  </channel>
  <programme start=""20260925120000 +0000"" stop=""20260925130000 +0000"" channel=""teleantillas.do"">
    <title>Noticiero Estelar</title>
    <desc>Resumen de noticias nacionales e internacionales.</desc>
    <category>Noticias</category>
  </programme>
  <programme start=""20260925130000 +0000"" stop=""20260925143000 +0000"" channel=""teleantillas.do"">
    <title>Cine de la Tarde</title>
    <desc>Película familiar.</desc>
    <category>Película</category>
  </programme>
</tv>";

            var dict = parser.ParseXmltvContent(xmlContent);

            Assert.That(dict, Is.Not.Null);
            Assert.That(dict.ContainsKey("teleantillas.do"), Is.True);

            var progs = dict["teleantillas.do"];
            Assert.That(progs.Count, Is.EqualTo(2));

            // Programa 1
            Assert.That(progs[0].Title, Is.EqualTo("Noticiero Estelar"));
            Assert.That(progs[0].Category, Is.EqualTo("Noticias"));
            Assert.That(progs[0].Description, Contains.Substring("noticias nacionales"));
            // "+0000" es UTC: debe convertirse a la hora local del equipo
            Assert.That(progs[0].StartTime, Is.EqualTo(new DateTimeOffset(2026, 9, 25, 12, 0, 0, TimeSpan.Zero).LocalDateTime));

            // Programa 2
            Assert.That(progs[1].Title, Is.EqualTo("Cine de la Tarde"));

            // Verificación de indexación por display-name
            Assert.That(dict.ContainsKey("Teleantillas Canal 2"), Is.True);
            Assert.That(dict["Teleantillas Canal 2"].Count, Is.EqualTo(2));
        }
    }

    [TestFixture]
    public class FavoritesManagerTests
    {
        [Test]
        public void ToggleFavorite_TogglesChannelStateCorrectly()
        {
            var favManager = new FavoritesManager();
            var channel = new Channel
            {
                Id = "test_ch_1",
                TvgId = "canal1.do",
                Name = "Canal 1 HD"
            };

            // Asegurarse de que empiece no favorito
            if (favManager.IsFavorite(channel))
            {
                favManager.ToggleFavorite(channel);
            }
            Assert.That(favManager.IsFavorite(channel), Is.False);

            // Act: Marcar como favorito
            bool newState = favManager.ToggleFavorite(channel);
            Assert.That(newState, Is.True);
            Assert.That(favManager.IsFavorite(channel), Is.True);

            // Verificar que se reconozca también si cambia el Id pero conserva Name o TvgId
            var variantChannel = new Channel
            {
                Id = "another_guid_999",
                TvgId = "canal1.do",
                Name = "Canal 1 HD"
            };
            Assert.That(favManager.IsFavorite(variantChannel), Is.True);

            // Act: Desmarcar como favorito
            bool toggledBack = favManager.ToggleFavorite(channel);
            Assert.That(toggledBack, Is.False);
            Assert.That(favManager.IsFavorite(channel), Is.False);
            Assert.That(favManager.IsFavorite(variantChannel), Is.False);
        }
    }

    [TestFixture]
    public class TmdbTests
    {
        [Test]
        public void ParseFileTitle_SeparatesNameYearAndJunk()
        {
            Assert.That(PlayerTvPC.Services.TmdbService.ParseFileTitle("13 fantasmas (2001)"), Is.EqualTo(("13 fantasmas", (string?)"2001")));
            Assert.That(PlayerTvPC.Services.TmdbService.ParseFileTitle("Huye, conejo, huye (2024)"), Is.EqualTo(("Huye, conejo, huye", (string?)"2024")));
            Assert.That(PlayerTvPC.Services.TmdbService.ParseFileTitle("Terminator.2.1991.1080p.BluRay.x264"), Is.EqualTo(("Terminator 2", (string?)"1991")));
            Assert.That(PlayerTvPC.Services.TmdbService.ParseFileTitle("2012 (2009)"), Is.EqualTo(("2012", (string?)"2009")));
            Assert.That(PlayerTvPC.Services.TmdbService.ParseFileTitle("Sin año"), Is.EqualTo(("Sin año", (string?)null)));
            Assert.That(PlayerTvPC.Services.TmdbService.ParseFileTitle("La serie S01E02"), Is.Null);
        }

        [Test]
        public void MovieMetaLine_JoinsAvailableData()
        {
            var movie = new PlayerTvPC.Services.TmdbMovie { Year = "2001", RuntimeMinutes = 91, Rating = 6.34, Genres = new List<string> { "Terror" } };
            Assert.That(MainWindow.MovieMetaLine(movie), Is.EqualTo("2001  •  1 h 31 min  •  Terror  •  ★ 6.3"));
        }
    }

    [TestFixture]
    public class VideoThumbnailTests
    {
        [Test]
        public void VideoCardWidthFor_FillsTheRowWithoutGap()
        {
            foreach (double available in new[] { 700.0, 1290.0, 2500.0 })
            {
                double card = MainWindow.VideoCardWidthFor(available);
                int columns = (int)(available / (card + 12));
                Assert.That(card, Is.GreaterThanOrEqualTo(300));
                Assert.That(available - columns * (card + 12), Is.LessThan(columns + 1), "no debe sobrar espacio");
            }
            Assert.That(MainWindow.VideoCardWidthFor(200), Is.EqualTo(188), "ventana estrecha: una sola columna");
        }

        [Test]
        public void AverageBrightness_TellsBlackFromImage()
        {
            var black = new byte[64 * 4];
            var white = new byte[64 * 4];
            for (int i = 0; i < white.Length; i++) white[i] = 255;
            Assert.That(PlayerTvPC.Services.VideoThumbnailService.AverageBrightness(black), Is.LessThan(1));
            Assert.That(PlayerTvPC.Services.VideoThumbnailService.AverageBrightness(white), Is.GreaterThan(250));
        }

        [Test]
        public void WebThumbnailCandidates_UsesSavedImageThenYouTube()
        {
            string saved = "https://i.ytimg.com/vi/p2Rch6WvPJE/maxresdefault.jpg";
            string fallback = "https://i.ytimg.com/vi/p2Rch6WvPJE/hqdefault.jpg";

            Assert.That(PlayerTvPC.Services.VideoThumbnailService.WebThumbnailCandidates(saved, "https://youtu.be/p2Rch6WvPJE?si=abc"), Is.EqualTo(new[] { saved, fallback }));
            Assert.That(PlayerTvPC.Services.VideoThumbnailService.WebThumbnailCandidates("", "https://www.youtube.com/watch?list=RD1&v=p2Rch6WvPJE&start_radio=1"), Is.EqualTo(new[] { fallback }));
            Assert.That(PlayerTvPC.Services.VideoThumbnailService.WebThumbnailCandidates("", "https://example.com/video.mp4"), Is.Empty);
        }
    }

    [TestFixture]
    public class MusicMixesTests
    {
        private static MusicTrack Track(string path, bool favorite = false) => new() { FilePath = path, Title = path, IsFavorite = favorite };
        private static readonly DateTime Now = new(2026, 12, 25);

        [Test]
        public void MostPlayed_OrdersByPlaysAndSkipsUnplayed()
        {
            var stats = new Dictionary<string, PlayerTvPC.Services.MusicPlayStats>(StringComparer.OrdinalIgnoreCase)
            {
                ["a"] = new() { Plays = 2, LastPlayed = Now }, ["b"] = new() { Plays = 9, LastPlayed = Now }
            };
            var result = PlayerTvPC.Services.MusicMixes.MostPlayed(new[] { Track("a"), Track("B"), Track("c") }, stats, 50);
            Assert.That(string.Join("", result.Select(t => t.FilePath)), Is.EqualTo("Ba"));
        }

        [Test]
        public void Forgotten_NeedsAHeartOrAnOldPlay()
        {
            var stats = new Dictionary<string, PlayerTvPC.Services.MusicPlayStats>
            {
                ["vieja"] = new() { Plays = 1, LastPlayed = Now.AddDays(-40) },
                ["ayer"] = new() { Plays = 5, LastPlayed = Now.AddDays(-1) }
            };
            var tracks = new[] { Track("vieja"), Track("ayer", true), Track("favorita", true), Track("reciente", true), Track("otra") };
            var result = PlayerTvPC.Services.MusicMixes.Forgotten(tracks, stats, new[] { "reciente" }, Now, 50);
            Assert.That(string.Join("|", result.Select(t => t.FilePath)), Is.EqualTo("favorita|vieja"));
        }

        [Test]
        public void Build_HidesMixesWithTooFewSongs()
        {
            var tracks = Enumerable.Range(0, 6).Select(i => Track("t" + i)).ToList();
            var added = tracks.ToDictionary(t => t.FilePath, t => Now.AddDays(-int.Parse(t.FilePath[1..])));
            var mixes = PlayerTvPC.Services.MusicMixes.Build(tracks, new Dictionary<string, PlayerTvPC.Services.MusicPlayStats>(), added, Array.Empty<string>(), Now);
            Assert.That(string.Join("|", mixes.Select(m => m.Name)), Is.EqualTo("Añadidas hace poco"));
            Assert.That(mixes[0].Tracks[0].FilePath, Is.EqualTo("t0"));
        }

        [Test]
        public void Stats_AndAddedDates_PersistAcrossRestarts()
        {
            string dir = Path.Combine(Path.GetTempPath(), "ptv_mix_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            try
            {
                string file = Path.Combine(dir, "stats.json");
                var store = new PlayerTvPC.Services.MusicStatsStore(file);
                store.AddPlay("X", Now).Wait();
                store.AddPlay("x", Now).Wait();
                Assert.That(new PlayerTvPC.Services.MusicStatsStore(file).Snapshot()["x"].Plays, Is.EqualTo(2));

                string song = Path.Combine(dir, "a.mp3"), cache = Path.Combine(dir, "added.json");
                File.WriteAllText(song, "");
                var first = new PlayerTvPC.Services.MusicAddedDates(cache).Resolve(new[] { song, Path.Combine(dir, "falta.mp3") });
                Assert.That(first.Count, Is.EqualTo(1));
                File.SetCreationTime(song, new DateTime(2001, 1, 1));
                Assert.That(new PlayerTvPC.Services.MusicAddedDates(cache).Resolve(new[] { song })[song], Is.EqualTo(first[song]), "la fecha guardada no se vuelve a leer");
            }
            finally { Directory.Delete(dir, true); }
        }

        [Test]
        public void RemoveFromShuffle_KeepsCurrentSongAndShiftsIndexes()
        {
            var order = new List<int> { 2, 0, 3, 1 };
            Assert.That(MainWindow.RemoveFromShuffle(order, 1, 3), Is.EqualTo(1));
            Assert.That(string.Join(",", order), Is.EqualTo("2,0,1"));
            Assert.That(MainWindow.RemoveFromShuffle(order, 1, 2), Is.EqualTo(0));
            Assert.That(string.Join(",", order), Is.EqualTo("0,1"));
        }
    }

    [TestFixture]
    public class MusicPlaylistStoreTests
    {
        private static string TempFile() => Path.Combine(Path.GetTempPath(), "PlayerTvPC_Tests_" + Guid.NewGuid().ToString("N") + ".json");

        [Test]
        public void Playlists_PersistAcrossRestartsAndToggleTracks()
        {
            string file = TempFile();
            try
            {
                var store = new PlayerTvPC.Services.MusicPlaylistStore(file);
                var gym = store.Create("  Gimnasio ");
                Assert.That(gym!.Name, Is.EqualTo("Gimnasio"));
                Assert.That(store.Toggle(gym, @"F:\a.mp3"), Is.True);
                store.Toggle(gym, @"F:\b.mp3");
                Assert.That(store.Toggle(gym, @"f:\B.MP3"), Is.False, "misma ruta sin distinguir mayúsculas");

                var reloaded = new PlayerTvPC.Services.MusicPlaylistStore(file);
                Assert.That(reloaded.Playlists.Single().Name, Is.EqualTo("Gimnasio"));
                Assert.That(reloaded.Playlists.Single().TrackPaths, Is.EqualTo(new[] { @"F:\a.mp3" }));
                Assert.That(reloaded.IsInAnyPlaylist(@"F:\A.mp3"), Is.True);
            }
            finally { File.Delete(file); }
        }

        [Test]
        public void Colors_AreDifferentAndOldListsGetOne()
        {
            string file = TempFile();
            try
            {
                File.WriteAllText(file, "[{\"Id\":\"a\",\"Name\":\"Antigua\",\"TrackPaths\":[]},{\"Id\":\"b\",\"Name\":\"Otra\",\"TrackPaths\":[]}]");

                var store = new PlayerTvPC.Services.MusicPlaylistStore(file);
                store.Create("Nueva");
                var colors = store.Playlists.Select(p => p.Color).ToList();

                Assert.That(colors.All(c => c.StartsWith("#")), Is.True);
                Assert.That(colors.Distinct().Count(), Is.EqualTo(3));
                Assert.That(new PlayerTvPC.Services.MusicPlaylistStore(file).Playlists.Select(p => p.Color), Is.EqualTo(colors), "el color no cambia al reiniciar");
            }
            finally { File.Delete(file); }
        }

        [Test]
        public void Names_MustBeUniqueAndNotEmpty()
        {
            string file = TempFile();
            try
            {
                var store = new PlayerTvPC.Services.MusicPlaylistStore(file);
                var a = store.Create("Viaje")!;
                var b = store.Create("Fiesta")!;
                Assert.That(store.Create("viaje"), Is.Null);
                Assert.That(store.Create("   "), Is.Null);
                Assert.That(store.Rename(b, "VIAJE"), Is.False);
                Assert.That(store.Rename(a, "viaje"), Is.True, "puede cambiar solo las mayúsculas");
                store.Delete(b);
                Assert.That(new PlayerTvPC.Services.MusicPlaylistStore(file).Playlists.Count, Is.EqualTo(1));
            }
            finally { File.Delete(file); }
        }

        [Test]
        public void UnreadableFile_IsNotOverwritten()
        {
            string file = TempFile();
            try
            {
                File.WriteAllText(file, "{ esto no es json");
                var store = new PlayerTvPC.Services.MusicPlaylistStore(file);
                store.Create("Nueva");
                Assert.That(File.ReadAllText(file), Is.EqualTo("{ esto no es json"));
            }
            finally { File.Delete(file); }
        }
    }

    [TestFixture]
    public class MusicHomeTests
    {
        [Test]
        public void HomeGreeting_DependsOnHour()
        {
            Assert.That(MainWindow.HomeGreeting(8), Is.EqualTo("Buenos días"));
            Assert.That(MainWindow.HomeGreeting(15), Is.EqualTo("Buenas tardes"));
            Assert.That(MainWindow.HomeGreeting(23), Is.EqualTo("Buenas noches"));
            Assert.That(MainWindow.HomeGreeting(2), Is.EqualTo("Buenas noches"));
        }

        [Test]
        public void DailySelection_IsStableDuringTheDayAndChangesTheNext()
        {
            var items = Enumerable.Range(0, 500).ToList();
            var day = new DateTime(2026, 10, 30);

            var first = MainWindow.DailySelection(items, 12, day);

            Assert.That(first.Count, Is.EqualTo(12));
            Assert.That(MainWindow.DailySelection(items, 12, day), Is.EqualTo(first));
            Assert.That(MainWindow.DailySelection(items, 12, day.AddDays(1)), Is.Not.EqualTo(first));
        }

        [Test]
        public void RecentAlbums_KeepsOrderWithoutRepeatsAndIgnoresMissingFiles()
        {
            var a = new MusicAlbum { Title = "A", Tracks = new List<MusicTrack> { new MusicTrack { FilePath = @"F:\a1.mp3" }, new MusicTrack { FilePath = @"F:\a2.mp3" } } };
            var b = new MusicAlbum { Title = "B", Tracks = new List<MusicTrack> { new MusicTrack { FilePath = @"F:\b1.mp3" } } };

            var recent = MainWindow.RecentAlbums(new[] { @"F:\b1.mp3", @"F:\borrado.mp3", @"F:\a2.mp3", @"F:\a1.mp3" }, new[] { a, b }, 10);

            Assert.That(recent, Is.EqualTo(new[] { b, a }));
        }
    }

    [TestFixture]
    public class MusicArtistNamesTests
    {
        [Test]
        public void ResolvePrimaryArtists_UnifiesCollaborationsAndSpellings()
        {
            var raw = new[]
            {
                "Camilo Sesto", "Camilo Sesto", "﻿Camilo Sesto\0Alaska", "﻿Camilo Sesto\0La Casa Azul",
                "El Alfa El Jefe x Farina", "EL ALFA EL JEFE x BULIN 47", "El Alfa El Jefe", "El Alfa El Jefe",
                "Yuri;Mijares", "Yuri", "Rubén Blades", "Rubén Blades", "Ruben Blades",
                "Juan Luis Guerra", "Juan Luis Guerra", "Juan Luis Guerra & 4:40",
                "Wisin", "Wisin & Yandel", "Wisin & Yandel", "Wisin & Yandel"
            };

            var result = PlayerTvPC.Services.MusicArtistNames.ResolvePrimaryArtists(raw);

            Assert.That(result["﻿Camilo Sesto\0Alaska"], Is.EqualTo("Camilo Sesto"));
            Assert.That(result["﻿Camilo Sesto\0La Casa Azul"], Is.EqualTo("Camilo Sesto"));
            Assert.That(result["EL ALFA EL JEFE x BULIN 47"], Is.EqualTo("El Alfa El Jefe"));
            Assert.That(result["Yuri;Mijares"], Is.EqualTo("Yuri"));
            Assert.That(result["Ruben Blades"], Is.EqualTo("Rubén Blades"));
            Assert.That(result["Juan Luis Guerra & 4:40"], Is.EqualTo("Juan Luis Guerra"));
            Assert.That(result["Wisin & Yandel"], Is.EqualTo("Wisin & Yandel"), "un dúo no se parte");
        }

        [Test]
        public void CleanForDisplay_ShowsAllPerformersSeparated()
        {
            Assert.That(PlayerTvPC.Services.MusicArtistNames.CleanForDisplay("﻿Camilo Sesto\0Alaska\0"), Is.EqualTo("Camilo Sesto, Alaska"));
        }
    }

    [TestFixture]
    public class RadioMetadataTests
    {
        [Test]
        public void IsUsefulRadioMetadata_RejectsFileNamesAndKeepsSongs()
        {
            Assert.That(MainWindow.IsUsefulRadioMetadata("stream"), Is.False);
            Assert.That(MainWindow.IsUsefulRadioMetadata("index.m3u8"), Is.False);
            Assert.That(MainWindow.IsUsefulRadioMetadata("https://radio.example/live"), Is.False);
            Assert.That(MainWindow.IsUsefulRadioMetadata("  "), Is.False);
            Assert.That(MainWindow.IsUsefulRadioMetadata(";"), Is.False);
            Assert.That(MainWindow.IsUsefulRadioMetadata("Juan Luis Guerra - Ojalá que llueva café"), Is.True);
        }
    }

    [TestFixture]
    public class ChannelLogoTests
    {
        [Test]
        public void TryPlaceDarkLogoOnWhite_OnlyChangesDarkTransparentLogos()
        {
            // Mitad negro opaco, mitad transparente: va sobre blanco
            var dark = new byte[] { 0, 0, 0, 255, 0, 0, 0, 0 };
            Assert.That(PlayerTvPC.Common.ChannelLogo.TryPlaceDarkLogoOnWhite(dark), Is.True);
            Assert.That(dark, Is.EqualTo(new byte[] { 0, 0, 0, 255, 255, 255, 255, 255 }));

            // Logo claro o sin transparencia: no se toca
            var light = new byte[] { 0, 0, 220, 255, 0, 0, 0, 0 };
            Assert.That(PlayerTvPC.Common.ChannelLogo.TryPlaceDarkLogoOnWhite(light), Is.False);
            var solid = new byte[] { 0, 0, 0, 255, 0, 0, 0, 255 };
            Assert.That(PlayerTvPC.Common.ChannelLogo.TryPlaceDarkLogoOnWhite(solid), Is.False);
        }

        [Test]
        public void FindContentBounds_AlsoCutsWhiteMargins()
        {
            var pixels = new byte[4 * 4 * 4];
            for (int i = 0; i < pixels.Length; i++) pixels[i] = 255;
            int center = (1 * 4 + 2) * 4;
            pixels[center] = pixels[center + 1] = pixels[center + 2] = 0;

            Assert.That(PlayerTvPC.Common.ChannelLogo.FindContentBounds(pixels, 4, 4), Is.EqualTo(new System.Windows.Int32Rect(2, 1, 1, 1)));
        }

        [Test]
        public void NormalizeLogoUrl_ConvertsWikimediaSvgAndLeavesTheRest()
        {
            Assert.That(PlayerTvPC.Common.ChannelLogo.NormalizeLogoUrl("https://upload.wikimedia.org/wikipedia/commons/f/ff/2024_Disney_Channel_text_logo.svg"),
                Is.EqualTo("https://upload.wikimedia.org/wikipedia/commons/thumb/f/ff/2024_Disney_Channel_text_logo.svg/500px-2024_Disney_Channel_text_logo.svg.png"));

            string png = "https://upload.wikimedia.org/wikipedia/commons/f/ff/Logo.png";
            Assert.That(PlayerTvPC.Common.ChannelLogo.NormalizeLogoUrl(png), Is.EqualTo(png));
            string otherSvg = "https://www.fishtv.com/logo.svg";
            Assert.That(PlayerTvPC.Common.ChannelLogo.NormalizeLogoUrl(otherSvg), Is.EqualTo(otherSvg));
        }

        [Test]
        public void FindContentBounds_IgnoresTransparentMargins()
        {
            var pixels = new byte[4 * 4 * 4];
            pixels[(1 * 4 + 1) * 4 + 3] = 255;
            pixels[(2 * 4 + 2) * 4 + 3] = 255;

            var bounds = PlayerTvPC.Common.ChannelLogo.FindContentBounds(pixels, 4, 4);

            Assert.That(bounds, Is.EqualTo(new System.Windows.Int32Rect(1, 1, 2, 2)));
            Assert.That(PlayerTvPC.Common.ChannelLogo.FindContentBounds(new byte[4 * 4 * 4], 4, 4), Is.Null);
        }

        [Test]
        public void Trim_CropsTransparentLogoAndKeepsSolidOne()
        {
            var transparent = new byte[4 * 4 * 4];
            transparent[(1 * 4 + 1) * 4 + 3] = 255;
            var logo = System.Windows.Media.Imaging.BitmapSource.Create(4, 4, 96, 96, System.Windows.Media.PixelFormats.Bgra32, null, transparent, 16);
            var trimmed = PlayerTvPC.Common.ChannelLogo.Trim(logo);
            Assert.That(trimmed!.PixelWidth, Is.EqualTo(1));
            Assert.That(trimmed.PixelHeight, Is.EqualTo(1));

            var solidPixels = new byte[4 * 4 * 4];
            for (int i = 3; i < solidPixels.Length; i += 4) solidPixels[i] = 255;
            var solid = System.Windows.Media.Imaging.BitmapSource.Create(4, 4, 96, 96, System.Windows.Media.PixelFormats.Bgra32, null, solidPixels, 16);
            Assert.That(PlayerTvPC.Common.ChannelLogo.Trim(solid)!.PixelWidth, Is.EqualTo(4));
        }
    }

    [TestFixture]
    public class RemoteKeyMappingTests
    {
        [Test]
        public void MapRemoteKey_TranslatesButtonsForEachMode()
        {
            Assert.That(MainWindow.MapRemoteKey(System.Windows.Input.Key.BrowserBack, MainWindow.RemoteContext.Video), Is.EqualTo(System.Windows.Input.Key.Escape));
            Assert.That(MainWindow.MapRemoteKey(System.Windows.Input.Key.MediaPlayPause, MainWindow.RemoteContext.Music), Is.EqualTo(System.Windows.Input.Key.Space));
            Assert.That(MainWindow.MapRemoteKey(System.Windows.Input.Key.PageDown, MainWindow.RemoteContext.Tv), Is.EqualTo(System.Windows.Input.Key.Down));
            Assert.That(MainWindow.MapRemoteKey(System.Windows.Input.Key.PageDown, MainWindow.RemoteContext.Guide), Is.EqualTo(System.Windows.Input.Key.PageDown));
            Assert.That(MainWindow.MapRemoteKey(System.Windows.Input.Key.MediaNextTrack, MainWindow.RemoteContext.Tv), Is.EqualTo(System.Windows.Input.Key.Down));
            Assert.That(MainWindow.MapRemoteKey(System.Windows.Input.Key.MediaNextTrack, MainWindow.RemoteContext.Video), Is.EqualTo(System.Windows.Input.Key.Right));
            Assert.That(MainWindow.MapRemoteKey(System.Windows.Input.Key.MediaPreviousTrack, MainWindow.RemoteContext.Guide), Is.EqualTo(System.Windows.Input.Key.PageUp));
            Assert.That(MainWindow.MapRemoteKey(System.Windows.Input.Key.Enter, MainWindow.RemoteContext.Tv), Is.EqualTo(System.Windows.Input.Key.Enter));
        }
    }

    [TestFixture]
    public class VideoLibraryServiceTests
    {
        [Test]
        public void GetFilteredVideos_FiltersByQueryAndCategoryAccurately()
        {
            // Carpeta temporal: el test nunca debe escribir en la biblioteca real del usuario
            string tempDir = Path.Combine(Path.GetTempPath(), "PlayerTvPC_Tests_" + Guid.NewGuid().ToString("N"));
            try
            {
                RunVideoFilterAssertions(new VideoLibraryService(tempDir));
            }
            finally
            {
                // Los guardados son asíncronos: esperar un momento antes de limpiar
                System.Threading.Thread.Sleep(300);
                try { Directory.Delete(tempDir, true); } catch { }
            }
        }

        [Test]
        public void GetFilteredVideos_SearchIgnoresAccentsAndMatchesAllWords()
        {
            string tempDir = Path.Combine(Path.GetTempPath(), "PlayerTvPC_Tests_" + Guid.NewGuid().ToString("N"));
            try
            {
                var service = new VideoLibraryService(tempDir);
                service.AddCustomVideo(new VideoItem { Title = "13 fantasmas (2001)", ChannelTitle = "Terror", VideoUrl = @"X:\Peliculas\Terror\13 fantasmas (2001).mkv" });
                service.AddCustomVideo(new VideoItem { Title = "Acción extrema", ChannelTitle = "Acción", VideoUrl = @"X:\Peliculas\Accion\Accion extrema.mkv" });

                Assert.That(service.GetFilteredVideos("fantasmas 2001", "Todos", false, false).Select(v => v.Title), Is.EqualTo(new[] { "13 fantasmas (2001)" }));
                Assert.That(service.GetFilteredVideos("accion", "Todos", false, false).Count, Is.EqualTo(1));
                Assert.That(service.GetFilteredVideos("", "Terror", false, false).Count, Is.EqualTo(1));
                Assert.That(service.GetFilteredVideos("fantasmas 1999", "Todos", false, false), Is.Empty);
            }
            finally
            {
                System.Threading.Thread.Sleep(300);
                try { Directory.Delete(tempDir, true); } catch { }
            }
        }

        [Test]
        public async System.Threading.Tasks.Task Favorites_SurviveRestartAndDriveLetterChange()
        {
            string tempDir = Path.Combine(Path.GetTempPath(), "PlayerTvPC_Tests_" + Guid.NewGuid().ToString("N"));
            try
            {
                string uncPath = @"\\SERVIDOR\recurso\Pelis\Terror\Diabolica.mkv";
                string drivePath = @"X:\Pelis\Terror\Diabolica.mkv";

                var first = new VideoLibraryService(tempDir);
                await first.LoadLibraryAsync();
                var video = new VideoItem { Id = "local_viejo", Title = "Diabolica", VideoUrl = uncPath, IsLocalFile = true };
                first.AddCustomVideo(video);
                first.ToggleFavorite(video);
                System.Threading.Thread.Sleep(300);

                // Mismo archivo, ahora visto desde la unidad de red: el favorito debe conservarse
                File.WriteAllText(Path.Combine(tempDir, "custom_videos.json"), System.Text.Json.JsonSerializer.Serialize(new[]
                {
                    new VideoItem { Id = "local_nuevo", Title = "Diabolica", VideoUrl = drivePath, IsLocalFile = true }
                }));

                var second = new VideoLibraryService(tempDir);
                await second.LoadLibraryAsync();
                var favorites = second.GetFilteredVideos("", "Todos", favoritesOnly: true, historyOnly: false);
                Assert.That(favorites.Select(v => v.VideoUrl), Is.EqualTo(new[] { drivePath }));

                // Quitarlo elimina también la clave guardada con la ruta antigua
                second.ToggleFavorite(favorites[0]);
                System.Threading.Thread.Sleep(300);
                var third = new VideoLibraryService(tempDir);
                await third.LoadLibraryAsync();
                Assert.That(third.GetFilteredVideos("", "Todos", favoritesOnly: true, historyOnly: false), Is.Empty);
            }
            finally
            {
                System.Threading.Thread.Sleep(300);
                try { Directory.Delete(tempDir, true); } catch { }
            }
        }

        [Test]
        public async System.Threading.Tasks.Task Favorites_ToggleFromHistoryCopyUpdatesLibrary()
        {
            string tempDir = Path.Combine(Path.GetTempPath(), "PlayerTvPC_Tests_" + Guid.NewGuid().ToString("N"));
            try
            {
                string url = @"X:\Pelis\a.mkv";
                Directory.CreateDirectory(tempDir);
                File.WriteAllText(Path.Combine(tempDir, "custom_videos.json"), System.Text.Json.JsonSerializer.Serialize(new[] { new VideoItem { Id = "a", Title = "A", VideoUrl = url, IsLocalFile = true } }));
                File.WriteAllText(Path.Combine(tempDir, "videos_history.json"), System.Text.Json.JsonSerializer.Serialize(new[] { new VideoItem { Id = "a", Title = "A", VideoUrl = url, IsLocalFile = true, IsFavorite = true } }));

                var service = new VideoLibraryService(tempDir);
                await service.LoadLibraryAsync();

                var historyCopy = service.GetFilteredVideos("", "Todos", false, historyOnly: true).Single();
                Assert.That(historyCopy.IsFavorite, Is.False, "la marca desfasada del historial no debe prevalecer");

                service.ToggleFavorite(historyCopy);
                Assert.That(service.GetFilteredVideos("", "Todos", favoritesOnly: true, historyOnly: false).Count, Is.EqualTo(1));
            }
            finally
            {
                System.Threading.Thread.Sleep(300);
                try { Directory.Delete(tempDir, true); } catch { }
            }
        }

        private static void RunVideoFilterAssertions(VideoLibraryService service)
        {
            var v1 = new VideoItem { Id = "v1", Title = "Aventura en el Caribe", Category = "Viajes", VideoUrl = "http://test.com/v1.mp4", IsFavorite = true };
            var v2 = new VideoItem { Id = "v2", Title = "Curso de Programación C#", Category = "Tecnología", VideoUrl = "http://test.com/v2.mp4", IsFavorite = false };
            var v3 = new VideoItem { Id = "v3", Title = "Documental Fauna Marina", Category = "Naturaleza", VideoUrl = "http://test.com/v3.mp4", IsFavorite = true };

            service.AddCustomVideo(v1);
            service.AddCustomVideo(v2);
            service.AddCustomVideo(v3);

            // 1. Filtrado por texto (Query)
            var queryResult = service.GetFilteredVideos("Caribe", "Todos", favoritesOnly: false, historyOnly: false);
            Assert.That(queryResult.Count, Is.EqualTo(1));
            Assert.That(queryResult[0].Title, Is.EqualTo("Aventura en el Caribe"));

            // 2. Filtrado por categoría
            var catResult = service.GetFilteredVideos("", "Tecnología", favoritesOnly: false, historyOnly: false);
            Assert.That(catResult.Any(v => v.Title == "Curso de Programación C#"), Is.True);
            Assert.That(catResult.Any(v => v.Title == "Aventura en el Caribe"), Is.False);

            // 3. Filtrado por solo favoritos
            var favResult = service.GetFilteredVideos("", "Todos", favoritesOnly: true, historyOnly: false);
            Assert.That(favResult.All(v => v.IsFavorite), Is.True);
            Assert.That(favResult.Any(v => v.Id == "v2"), Is.False);
        }
    }

    [TestFixture]
    public class RadioServiceTests
    {
        [Test]
        public async Task LoadRadioStationsAsync_ExtractsDialAndMetadata()
        {
            var radioService = new RadioService();
            string m3uData = @"#EXTM3U
#EXTINF:-1 tvg-id=""z101"" tvg-name=""Z101 Digital"" tvg-logo=""https://example.com/z101.png"" tvg-country=""DO"" group-title=""Noticias"",Z 101.3 FM Santo Domingo
https://stream.example.com/z101.mp3
#EXTINF:-1 tvg-id=""disco94"" tvg-name=""Disco 89"" tvg-logo=""https://example.com/disco89.png"" group-title=""Música"",Disco 89.1 FM
https://stream.example.com/disco89.mp3";

            string tempFile = Path.Combine(Path.GetTempPath(), $"test_radios_{Guid.NewGuid():N}.m3u");
            try
            {
                await File.WriteAllTextAsync(tempFile, m3uData);
                var stations = await radioService.LoadRadioStationsAsync(tempFile);

                Assert.That(stations, Is.Not.Null);
                Assert.That(stations.Count, Is.EqualTo(2));

                var s1 = stations[0];
                Assert.That(s1.Name, Is.EqualTo("Z 101.3 FM Santo Domingo"));
                Assert.That(s1.Dial, Is.EqualTo("101.3 FM"));
                Assert.That(s1.Country, Is.EqualTo("República Dominicana"));
                Assert.That(s1.Genre, Contains.Substring("Noticias").Or.Contains("General"));

                var s2 = stations[1];
                Assert.That(s2.Dial, Is.EqualTo("89.1 FM"));
            }
            finally
            {
                if (File.Exists(tempFile)) File.Delete(tempFile);
            }
        }
    }

    [TestFixture]
    public class Mp3MetadataReaderTests
    {
        [Test]
        public void ExtractTrackNumberFromFileName_ParsesVariousFormatsCorrectly()
        {
            var t1 = new MusicTrack { FileName = "05 - Bohemian Rhapsody.mp3" };
            Mp3MetadataReader.ExtractTrackNumberFromFileName(t1);
            Assert.That(t1.TrackNumber, Is.EqualTo(5));

            var t2 = new MusicTrack { FileName = "12. Hotel California.mp3" };
            Mp3MetadataReader.ExtractTrackNumberFromFileName(t2);
            Assert.That(t2.TrackNumber, Is.EqualTo(12));

            var t3 = new MusicTrack { FileName = "08 Billie Jean.mp3" };
            Mp3MetadataReader.ExtractTrackNumberFromFileName(t3);
            Assert.That(t3.TrackNumber, Is.EqualTo(8));

            var t4 = new MusicTrack { FileName = "Cancion Sin Numero.mp3" };
            Mp3MetadataReader.ExtractTrackNumberFromFileName(t4);
            Assert.That(t4.TrackNumber, Is.EqualTo(0));
        }

        [Test]
        public void GetDeterministicHash_ReturnsConsistentHashAcrossExecutions()
        {
            string path1 = @"C:\Music\Artist\Album\01 - Track.mp3";
            string path2 = @"c:\music\artist\album\01 - track.mp3"; // Caso insensible a mayúsculas

            // Invocamos el método privado GetDeterministicHash mediante reflexión
            var method = typeof(Mp3MetadataReader).GetMethod("GetDeterministicHash", BindingFlags.NonPublic | BindingFlags.Static);
            Assert.That(method, Is.Not.Null, "GetDeterministicHash debe existir");

            string hash1 = (string)method!.Invoke(null, new object[] { path1 })!;
            string hash2 = (string)method!.Invoke(null, new object[] { path2 })!;

            Assert.That(hash1, Is.Not.Null.And.Not.Empty);
            Assert.That(hash1, Is.EqualTo(hash2), "El hash determinista debe ser insensible a mayúsculas/minúsculas y consistente.");
        }
    }

    [TestFixture]
    public class EpgManagerTests
    {
        [Test]
        public async Task PopulateEpgAsync_PopulatesProgrammesConcurrentlyWithoutDeadlock()
        {
            using var epgManager = new EpgManager();
            var channels = new List<Channel>
            {
                new Channel { Id = "ch1", TvgId = "canal1.do", Name = "Canal 1" },
                new Channel { Id = "ch2", TvgId = "canal2.do", Name = "Canal 2" }
            };

            // Simulación de llamadas concurrentes que no causan bloqueos ni excepciones
            var task1 = epgManager.PopulateEpgAsync(channels, null, useListEpg: false);
            var task2 = epgManager.PopulateEpgAsync(channels, null, useListEpg: false);

            await Task.WhenAll(task1, task2);

            Assert.That(channels[0].Programmes, Is.Not.Null);
            Assert.That(channels[1].Programmes, Is.Not.Null);
        }
    }

    [TestFixture]
    public class PlaylistManagerTests
    {
        [Test]
        public void PlaylistManager_AddAndUpdateAndSetActive_OperatesCorrectly()
        {
            var pm = new PlaylistManager();
            Assert.That(pm.Playlists, Is.Not.Null);
            Assert.That(pm.Playlists.Count, Is.GreaterThanOrEqualTo(1));

            var testPl = new PlaylistInfo
            {
                Id = Guid.NewGuid().ToString("N"),
                Name = "Test Playlist Unit Test",
                PathOrUrl = "https://example.com/test.m3u",
                IsActive = false
            };

            pm.Add(testPl);
            Assert.That(pm.Playlists.Any(p => p.Id == testPl.Id), Is.True);

            pm.SetActive(testPl.Id);
            Assert.That(pm.GetActivePlaylist()?.Id, Is.EqualTo(testPl.Id));

            testPl.Name = "Updated Name";
            pm.Update(testPl);
            var updated = pm.Playlists.First(p => p.Id == testPl.Id);
            Assert.That(updated.Name, Is.EqualTo("Updated Name"));

            pm.Delete(testPl.Id);
            Assert.That(pm.Playlists.Any(p => p.Id == testPl.Id), Is.False);
        }

        [Test]
        public void RadioPlaylistManager_InheritsBaseAndManagesRadios()
        {
            var rpm = new RadioPlaylistManager();
            Assert.That(rpm.Playlists, Is.Not.Null);
            Assert.That(rpm.Playlists.Count, Is.GreaterThanOrEqualTo(1));
            Assert.That(rpm.GetActivePlaylist(), Is.Not.Null);
        }
    }

    [TestFixture]
    public class LruCacheTests
    {
        [Test]
        public void LruCache_EvictsOldestItemWhenCapacityExceeded()
        {
            var cache = new Services.Common.LruCache<string, string>(3);
            cache.Set("A", "Alpha");
            cache.Set("B", "Beta");
            cache.Set("C", "Gamma");

            Assert.That(cache.Count, Is.EqualTo(3));
            Assert.That(cache.TryGet("A", out var aVal), Is.True);
            Assert.That(aVal, Is.EqualTo("Alpha"));

            // Adding a 4th item should evict "B" because "A" was just accessed and "C" was added more recently
            cache.Set("D", "Delta");

            Assert.That(cache.Count, Is.EqualTo(3));
            Assert.That(cache.TryGet("B", out _), Is.False); // Evicted
            Assert.That(cache.TryGet("A", out _), Is.True);  // Preserved
            Assert.That(cache.TryGet("C", out _), Is.True);  // Preserved
            Assert.That(cache.TryGet("D", out _), Is.True);  // Preserved
        }

        [Test]
        public void LruCache_GetOrAdd_ComputesAndStoresValue()
        {
            var cache = new Services.Common.LruCache<int, string>(2);
            int factoryCalls = 0;

            string val1 = cache.GetOrAdd(1, k => { factoryCalls++; return $"Item_{k}"; });
            string val2 = cache.GetOrAdd(1, k => { factoryCalls++; return $"Item_{k}"; });

            Assert.That(val1, Is.EqualTo("Item_1"));
            Assert.That(val2, Is.EqualTo("Item_1"));
            Assert.That(factoryCalls, Is.EqualTo(1));
            Assert.That(cache.Count, Is.EqualTo(1));
        }

        [Test]
        public void LruCache_ThreadSafety_ConcurrentWritesAndReadsDoNotThrow()
        {
            var cache = new Services.Common.LruCache<int, int>(50);
            Parallel.For(0, 1000, i =>
            {
                int key = i % 100;
                cache.Set(key, i);
                cache.TryGet(key, out _);
            });

            Assert.That(cache.Count, Is.LessThanOrEqualTo(50));
        }
    }

    [TestFixture]
    public class Audit113Tests
    {
        private static string NewTempDir()
        {
            string dir = Path.Combine(Path.GetTempPath(), "PlayerTvPC_Tests_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            return dir;
        }

        [Test]
        public void SafeFile_ConcurrentWrites_NeverFailAndLeaveNoTemp()
        {
            string dir = NewTempDir();
            try
            {
                string file = Path.Combine(dir, "datos.json");
                Parallel.For(0, 200, i => Services.Common.SafeFile.WriteAllText(file, new string((char)('a' + i % 20), 5000)));
                string text = File.ReadAllText(file);
                Assert.That(text.Length, Is.EqualTo(5000));
                Assert.That(text.Distinct().Count(), Is.EqualTo(1));
                Assert.That(Directory.GetFiles(dir).Length, Is.EqualTo(1));
            }
            finally { Directory.Delete(dir, true); }
        }

        [Test]
        public void Favorites_UnreadableFile_IsKeptBeforeSaving()
        {
            string dir = NewTempDir();
            string previous = Services.Common.AppPaths.DataDir;
            try
            {
                Services.Common.AppPaths.DataDir = dir;
                File.WriteAllText(Path.Combine(dir, "favorites.json"), "{ roto");
                new FavoritesManager().ToggleFavorite(new Channel { Id = "a", Name = "A", TvgId = "a" });
                var copies = Directory.GetFiles(dir, "favorites.json.ilegible-*");
                Assert.That(copies.Length, Is.EqualTo(1));
                Assert.That(File.ReadAllText(copies[0]), Is.EqualTo("{ roto"));
            }
            finally
            {
                Services.Common.AppPaths.DataDir = previous;
                Directory.Delete(dir, true);
            }
        }

        [Test]
        public void ExtractDisplayName_KeepsCommasOfTheName()
        {
            Assert.That(Services.Common.M3uHelper.ExtractDisplayName("#EXTINF:-1 group-title=\"A, B\",Noticias, Deportes y Más"), Is.EqualTo("Noticias, Deportes y Más"));
            Assert.That(Services.Common.M3uHelper.ExtractDisplayName("#EXTINF:-1,Canal"), Is.EqualTo("Canal"));
            Assert.That(Services.Common.M3uHelper.ExtractDisplayName("#EXTINF:-1 tvg-id=\"roto,Canal"), Is.EqualTo("Canal"));
        }

        [Test]
        public void ParseM3u_EpgUrlsDoNotAccumulateBetweenLists()
        {
            var parser = new M3uParserService();
            parser.ParseM3u("#EXTM3U url-tvg=\"https://a.example/1.xml\"\n#EXTINF:-1,A\nhttps://a.example/a.m3u8");
            parser.ParseM3u("#EXTM3U url-tvg=\"https://b.example/2.xml\"\n#EXTINF:-1,B\nhttps://b.example/b.m3u8");
            Assert.That(string.Join("|", parser.ExtractedEpgUrls), Is.EqualTo("https://b.example/2.xml"));
        }

        [Test]
        public void Xmltv_InvalidOrMissingTimes_AreNotInvented()
        {
            var dict = new XmltvParserService().ParseXmltvContent(@"<tv>
<programme start=""20260925120000 +0000"" channel=""x""><title>Sin fin</title></programme>
<programme start=""20260925130000 +0000"" stop=""20260925140000 +0000"" channel=""x""><title>Normal</title></programme>
<programme start=""basura"" stop=""20260925150000 +0000"" channel=""x""><title>Roto</title></programme>
<programme start=""20260925160000 +0000"" channel=""x""><title>Último sin fin</title></programme>
</tv>");
            var list = dict["x"];
            Assert.That(string.Join("|", list.Select(p => p.Title)), Is.EqualTo("Sin fin|Normal"));
            Assert.That(list[0].StopTime, Is.EqualTo(list[1].StartTime));
        }

        [Test]
        public void Xmltv_TruncatedGuide_KeepsWhatWasRead()
        {
            var dict = new XmltvParserService().ParseXmltvContent(@"<tv><channel id=""x""><display-name>Canal X</display-name></channel>
<programme start=""20260925120000 +0000"" channel=""x""><title>A</title></programme>
<programme start=""20260925130000 +0000"" stop=""20260925140000 +0000"" channel=""x""><title>B</title></programme>
<programme start=""202609251");
            Assert.That(string.Join("|", dict["Canal X"].Select(p => p.Title)), Is.EqualTo("A|B"));
        }

        [Test]
        public void Channel_CurrentAndNext_IgnoreFinishedProgrammes()
        {
            var now = new DateTime(2026, 9, 25, 12, 0, 0);
            var past = new Programme { Title = "Ayer", StartTime = now.AddHours(-5), StopTime = now.AddHours(-4) };
            var next = new Programme { Title = "Luego", StartTime = now.AddHours(1), StopTime = now.AddHours(2) };
            var channel = new Channel { Programmes = new List<Programme> { past, next } };
            Assert.That(channel.GetCurrentProgramme(now), Is.Null);
            Assert.That(channel.GetNextProgramme(now)?.Title, Is.EqualTo("Luego"));
        }

        [Test]
        public void FindChannelIndex_DistinguishesChannelsWithTheSameTvgId()
        {
            var list = Enumerable.Range(0, 3).Select(i => new Channel { Id = "igual", Name = "Canal", StreamUrl = "http://x/" + i }).ToList();
            Assert.That(MainWindow.FindChannelIndex(list, list[2]), Is.EqualTo(2));
            Assert.That(MainWindow.FindChannelIndex(list, new Channel { Id = "igual", Name = "Canal", StreamUrl = "http://x/1" }), Is.EqualTo(1));
            Assert.That(MainWindow.FindChannelIndex(list, null), Is.EqualTo(-1));
        }

        [Test]
        public void Countries_AcronymsOnlyMatchWholeWords()
        {
            Assert.That(MainWindow.GetPriorityOrder("República Dominicana"), Is.EqualTo(1));
            Assert.That(MainWindow.GetPriorityOrder("Canales RD"), Is.EqualTo(1));
            Assert.That(MainWindow.GetPriorityOrder("Cape Verde"), Is.EqualTo(100));
            Assert.That(MainWindow.GetPriorityOrder("Jordan"), Is.EqualTo(100));
            Assert.That(MainWindow.GetCountryFlag("Ukraine"), Is.Not.EqualTo(MainWindow.GetCountryFlag("UK")));
        }

        [Test]
        public void Durations_LongerThanADay_KeepAllHours()
        {
            Assert.That(MainWindow.FormatVideoTime(25L * 3600 * 1000 + 61000), Is.EqualTo("25:01:01"));
            Assert.That(MainWindow.FormatVideoTime(61000), Is.EqualTo("01:01"));
            Assert.That(VideoLibraryService.FormatDuration(TimeSpan.FromSeconds(25 * 3600 + 61)), Is.EqualTo("25:01:01"));
            Assert.That(VideoLibraryService.FormatDuration(TimeSpan.FromSeconds(61)), Is.EqualTo("1:01"));
        }
    }

    [TestFixture]
    public class VideoProgressTests
    {
        private static void InTempDir(Action<string> test)
        {
            string dir = Path.Combine(Path.GetTempPath(), "PlayerTvPC_Tests_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            try { test(dir); }
            finally { Directory.Delete(dir, true); }
        }

        [Test]
        public void Progress_SurvivesRestartAndDriveLetterChange() => InTempDir(dir =>
        {
            string file = Path.Combine(dir, "p.json");
            new VideoProgressStore(file).Set(@"X:\Pelis\a.mkv", 600_000, 6_000_000);
            Assert.That(new VideoProgressStore(file).Get(@"Y:\Pelis\a.mkv")?.PositionMs, Is.EqualTo(600_000));
        });

        [Test]
        public void Progress_OnlyKeepsWhatIsHalfWatched() => InTempDir(dir =>
        {
            var store = new VideoProgressStore(Path.Combine(dir, "p.json"));
            Assert.That(store.Set("a", 10_000, 6_000_000), Is.Null, "recién empezado");
            Assert.That(store.Set("a", 60_000, 90_000), Is.Null, "clip corto");
            Assert.That(store.Set("a", 600_000, 6_000_000), Is.Not.Null);
            Assert.That(store.Set("a", 5_900_000, 6_000_000), Is.Null, "terminado");
            Assert.That(store.Get("a"), Is.Null);
        });

        [Test]
        public void Progress_MostRecentFirstAndWithoutRepeats() => InTempDir(dir =>
        {
            var store = new VideoProgressStore(Path.Combine(dir, "p.json"));
            foreach (string url in new[] { "a", "b", "a" })
            {
                store.Set(url, 600_000, 6_000_000);
                System.Threading.Thread.Sleep(20);
            }
            Assert.That(string.Join("|", store.Recent().Select(p => p.VideoUrl)), Is.EqualTo("a|b"));
        });

        [Test]
        public void Subtitles_FindsOnlyTheOnesOfTheVideoSpanishFirst() => InTempDir(dir =>
        {
            Directory.CreateDirectory(Path.Combine(dir, "Subs"));
            foreach (string f in new[] { "Saga 1.en.srt", "Saga 1.es.srt", "Saga 10.srt", "Saga 1.txt", @"Subs\Saga 1.ass" })
                File.WriteAllText(Path.Combine(dir, f), "");
            var names = SubtitleFinder.Find(Path.Combine(dir, "Saga 1.mkv")).Select(Path.GetFileName).ToList();
            Assert.That(names[0], Is.EqualTo("Saga 1.es.srt"));
            Assert.That(string.Join("|", names.OrderBy(n => n)), Is.EqualTo("Saga 1.ass|Saga 1.en.srt|Saga 1.es.srt"));
        });

        [Test]
        public void TrackLabel_IsReadable()
        {
            Assert.That(MainWindow.TrackLabel("Track 2 - [Spanish]", 2), Is.EqualTo("Español"));
            Assert.That(MainWindow.TrackLabel("Latino - [Spanish]", 1), Is.EqualTo("Latino - [Español]"));
            Assert.That(MainWindow.TrackLabel("Español Latino - [Spanish]", 1), Is.EqualTo("Español Latino"));
            Assert.That(MainWindow.TrackLabel("Track 1", 1), Is.EqualTo("Pista 1"));
        }

        [Test]
        public void RemainingText_DependsOnWhatIsLeft()
        {
            var video = new VideoItem();
            video.SetProgress(600_000, 6_000_000);
            Assert.That(video.RemainingStr, Is.EqualTo("Quedan 1 h 30 min"));
            video.SetProgress(0, 0);
            Assert.That(video.RemainingStr, Is.EqualTo(""));
        }
    }
}
