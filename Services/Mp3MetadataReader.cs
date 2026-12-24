using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Windows.Media.Imaging;
using PlayerTvPC.Models;

namespace PlayerTvPC.Services
{
    public static class Mp3MetadataReader
    {
        private static readonly string[] CoverNames = { "cover.jpg", "cover.png", "folder.jpg", "folder.png", "front.jpg", "front.png", "albumart.jpg", "albumart.png", "album.jpg", "album.png" };

        public static MusicTrack ReadTrackMetadata(string filePath, string cacheCoverDir, IDictionary<string, string?>? folderCoverCache = null)
        {
            var track = new MusicTrack
            {
                FilePath = filePath,
                FileName = Path.GetFileName(filePath),
                DirectoryPath = Path.GetDirectoryName(filePath) ?? string.Empty,
                FolderName = Path.GetFileName(Path.GetDirectoryName(filePath)) ?? "Música"
            };

            // Intentar leer ID3v2
            byte[]? embeddedPictureBytes = null;
            bool hasId3v2 = false;
            int id3v2TotalSize = 0;

            try
            {
                using var fs = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
                if (fs.Length > 10)
                {
                    byte[] header = new byte[10];
                    fs.ReadExactly(header, 0, 10);

                    if (header[0] == 'I' && header[1] == 'D' && header[2] == '3')
                    {
                        hasId3v2 = true;
                        int majorVersion = header[3]; // 3 para ID3v2.3, 4 para ID3v2.4
                        int tagSize = ReadSynchsafeInt(header, 6);
                        id3v2TotalSize = tagSize + 10;

                        if (tagSize > 0 && tagSize < Math.Min(fs.Length, 15 * 1024 * 1024))
                        {
                            byte[] tagData = new byte[tagSize];
                            int bytesRead = fs.Read(tagData, 0, tagSize);

                            ParseId3v2Frames(tagData, bytesRead, majorVersion, track, ref embeddedPictureBytes);
                        }
                    }
                }

                // Si no tiene ID3v2 o faltan campos esenciales, intentar ID3v1
                if (!hasId3v2 || string.IsNullOrWhiteSpace(track.Title) || track.Title == "Desconocido")
                {
                    if (fs.Length > 128)
                    {
                        fs.Seek(-128, SeekOrigin.End);
                        byte[] v1 = new byte[128];
                        fs.ReadExactly(v1, 0, 128);
                        if (v1[0] == 'T' && v1[1] == 'A' && v1[2] == 'G')
                        {
                            ParseId3v1(v1, track);
                        }
                    }
                }

                // Si aún no tiene duración real detectada (por ejemplo, via TLEN), leer cabeceras de audio
                if (track.Duration <= TimeSpan.Zero)
                {
                    track.Duration = DetectAudioDuration(fs, id3v2TotalSize, fs.Length, Path.GetExtension(filePath));
                }
            }
            catch { }

            // Si aún no tiene título, deducir desde el nombre del archivo
            if (string.IsNullOrWhiteSpace(track.Title) || track.Title == "Desconocido")
            {
                DeduceFromFileName(track);
            }

            // Si aún no tiene número de pista, deducir del nombre de archivo (ej. "07 - Cancion.mp3")
            if (track.TrackNumber == 0)
            {
                ExtractTrackNumberFromFileName(track);
            }

            // Deducir artista y álbum desde las carpetas correspondientes
            DeduceFromFolderHierarchy(track);

            // Gestionar carátula
            try
            {
                if (embeddedPictureBytes != null && embeddedPictureBytes.Length > 64)
                {
                    // Validar si los primeros bytes corresponden a imagen válida (JPEG, PNG, GIF, BMP, WEBP)
                    bool isValidImage = (embeddedPictureBytes[0] == 0xFF && embeddedPictureBytes[1] == 0xD8) || // JPEG
                                        (embeddedPictureBytes[0] == 0x89 && embeddedPictureBytes[1] == 0x50) || // PNG
                                        (embeddedPictureBytes[0] == 0x47 && embeddedPictureBytes[1] == 0x49) || // GIF
                                        (embeddedPictureBytes[0] == 0x42 && embeddedPictureBytes[1] == 0x4D);   // BMP

                    if (isValidImage)
                    {
                        string safeHash = GetDeterministicHash(filePath);
                        string cachedCoverPath = Path.Combine(cacheCoverDir, $"{safeHash}.jpg");
                        if (!File.Exists(cachedCoverPath))
                        {
                            try
                            {
                                Directory.CreateDirectory(cacheCoverDir);
                                File.WriteAllBytes(cachedCoverPath, embeddedPictureBytes);
                            }
                            catch (IOException) { }
                        }
                        track.CoverArtPath = cachedCoverPath;
                    }
                }

                if (string.IsNullOrEmpty(track.CoverArtPath))
                {
                    string dir = track.DirectoryPath;
                    if (folderCoverCache != null)
                    {
                        if (!folderCoverCache.TryGetValue(dir, out var folderCover))
                        {
                            folderCover = FindFolderCover(dir);
                            folderCoverCache[dir] = folderCover;
                        }
                        track.CoverArtPath = folderCover;
                    }
                    else
                    {
                        track.CoverArtPath = FindFolderCover(dir);
                    }
                }
            }
            catch { }

            return track;
        }

        private static void ParseId3v2Frames(byte[] data, int length, int majorVersion, MusicTrack track, ref byte[]? pictureBytes)
        {
            int pos = 0;
            while (pos + 10 <= length)
            {
                if (data[pos] == 0) break; // Padding final

                string frameId = Encoding.ASCII.GetString(data, pos, 4);
                int frameSize = (majorVersion >= 4)
                    ? ReadSynchsafeInt(data, pos + 4)
                    : ReadBigEndianInt(data, pos + 4);

                pos += 10;
                if (frameSize <= 0 || pos + frameSize > length) break;

                if (frameId == "TIT2") // Título
                {
                    string val = ReadEncodedString(data, pos, frameSize);
                    if (!string.IsNullOrWhiteSpace(val)) track.Title = val.Trim();
                }
                else if (frameId == "TPE1") // Artista
                {
                    string val = ReadEncodedString(data, pos, frameSize);
                    if (!string.IsNullOrWhiteSpace(val)) track.Artist = val.Trim();
                }
                else if (frameId == "TALB") // Álbum
                {
                    string val = ReadEncodedString(data, pos, frameSize);
                    if (!string.IsNullOrWhiteSpace(val)) track.Album = val.Trim();
                }
                else if (frameId == "TYER" || frameId == "TDRC") // Año
                {
                    string val = ReadEncodedString(data, pos, frameSize);
                    if (val.Length >= 4 && int.TryParse(val.AsSpan(0, 4), out int yr)) track.Year = yr;
                }
                else if (frameId == "TRCK") // Número de pista
                {
                    string val = ReadEncodedString(data, pos, frameSize);
                    int slashIdx = val.IndexOf('/');
                    string numStr = (slashIdx > 0) ? val.Substring(0, slashIdx) : val;
                    if (int.TryParse(numStr.Trim(), out int trk)) track.TrackNumber = trk;
                }
                else if (frameId == "TCON") // Género
                {
                    string val = ReadEncodedString(data, pos, frameSize);
                    if (!string.IsNullOrWhiteSpace(val)) track.Genre = CleanGenre(val.Trim());
                }
                else if (frameId == "TLEN") // Duración en milisegundos
                {
                    string val = ReadEncodedString(data, pos, frameSize);
                    if (long.TryParse(val.Trim(), out long ms) && ms > 0)
                    {
                        track.Duration = TimeSpan.FromMilliseconds(ms);
                    }
                }
                else if (frameId == "APIC" && pictureBytes == null) // Carátula embebida
                {
                    pictureBytes = ExtractApicBytes(data, pos, frameSize);
                }

                pos += frameSize;
            }
        }

        private static byte[]? ExtractApicBytes(byte[] data, int offset, int size)
        {
            try
            {
                if (size < 4) return null;
                byte encoding = data[offset];
                int p = offset + 1;

                // MIME type (ASCII null-terminated)
                while (p < offset + size && data[p] != 0) p++;
                p++; // Saltar null terminador

                if (p >= offset + size) return null;
                byte picType = data[p]; // 3 = front cover
                p++;

                // Description (según encoding)
                if (encoding == 1 || encoding == 2)
                {
                    // UTF-16 (doble null)
                    while (p + 1 < offset + size && !(data[p] == 0 && data[p + 1] == 0)) p += 2;
                    p += 2;
                }
                else
                {
                    // Latin1 / UTF-8 (simple null)
                    while (p < offset + size && data[p] != 0) p++;
                    p++;
                }

                int imageLength = (offset + size) - p;
                if (imageLength > 32)
                {
                    byte[] img = new byte[imageLength];
                    Buffer.BlockCopy(data, p, img, 0, imageLength);
                    return img;
                }
            }
            catch { }
            return null;
        }

        private static void ParseId3v1(byte[] v1, MusicTrack track)
        {
            try
            {
                string title = Encoding.GetEncoding("latin1").GetString(v1, 3, 30).Trim('\0', ' ');
                string artist = Encoding.GetEncoding("latin1").GetString(v1, 33, 30).Trim('\0', ' ');
                string album = Encoding.GetEncoding("latin1").GetString(v1, 63, 30).Trim('\0', ' ');
                string yearStr = Encoding.GetEncoding("latin1").GetString(v1, 93, 4).Trim('\0', ' ');

                if (!string.IsNullOrWhiteSpace(title) && (string.IsNullOrWhiteSpace(track.Title) || track.Title == "Desconocido"))
                    track.Title = title;
                if (!string.IsNullOrWhiteSpace(artist) && (string.IsNullOrWhiteSpace(track.Artist) || track.Artist == "Artista Desconocido"))
                    track.Artist = artist;
                if (!string.IsNullOrWhiteSpace(album) && (string.IsNullOrWhiteSpace(track.Album) || track.Album == "Álbum Desconocido"))
                    track.Album = album;
                if (track.Year == 0 && int.TryParse(yearStr, out int yr))
                    track.Year = yr;

                // Track number en ID3v1.1 (byte 125 es 0, byte 126 es número de pista)
                if (v1[125] == 0 && v1[126] != 0 && track.TrackNumber == 0)
                {
                    track.TrackNumber = v1[126];
                }
            }
            catch { }
        }

        private static void DeduceFromFileName(MusicTrack track)
        {
            string name = Path.GetFileNameWithoutExtension(track.FileName);

            // Patrón "01 - Artista - Canción" o "Artista - Canción"
            string[] parts = name.Split('-', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            if (parts.Length == 2)
            {
                if (int.TryParse(parts[0], out int num))
                {
                    track.TrackNumber = num;
                    track.Title = parts[1];
                }
                else
                {
                    track.Artist = parts[0];
                    track.Title = parts[1];
                }
            }
            else if (parts.Length >= 3)
            {
                if (int.TryParse(parts[0], out int num))
                {
                    track.TrackNumber = num;
                    track.Artist = parts[1];
                    track.Title = parts[2];
                }
                else
                {
                    track.Artist = parts[0];
                    track.Album = parts[1];
                    track.Title = parts[2];
                }
            }
            else
            {
                track.Title = name;
            }
        }

        public static void DeduceFromFolderHierarchy(MusicTrack track)
        {
            if (string.IsNullOrWhiteSpace(track.FilePath)) return;

            try
            {
                string currentDir = Path.GetDirectoryName(track.FilePath) ?? string.Empty;
                if (string.IsNullOrWhiteSpace(currentDir)) return;

                string folderName = Path.GetFileName(currentDir);
                string parentDir = Path.GetDirectoryName(currentDir) ?? string.Empty;
                string parentFolderName = !string.IsNullOrWhiteSpace(parentDir) ? Path.GetFileName(parentDir) : string.Empty;

                bool currentIsDrive = string.IsNullOrEmpty(folderName) || currentDir.EndsWith(":\\") || currentDir.EndsWith(":/");
                bool parentIsDrive = string.IsNullOrEmpty(parentFolderName) || parentDir.EndsWith(":\\") || parentDir.EndsWith(":/");

                // Caso A: Raíz / Artista / Álbum / Pista.mp3
                if (!currentIsDrive && !parentIsDrive && !string.IsNullOrWhiteSpace(parentFolderName))
                {
                    if (IsWeakArtist(track.Artist, track.FileName, track.Title))
                    {
                        track.Artist = parentFolderName.Trim();
                    }
                    if (IsWeakAlbum(track.Album, track.FileName, track.Title))
                    {
                        track.Album = folderName.Trim();
                    }
                }
                // Caso B: Raíz / Artista o Álbum / Pista.mp3
                else if (!currentIsDrive && !string.IsNullOrWhiteSpace(folderName))
                {
                    // Si el nombre de la carpeta tiene "Artista - Álbum"
                    if (folderName.Contains(" - "))
                    {
                        var split = folderName.Split(new[] { " - " }, 2, StringSplitOptions.TrimEntries);
                        if (split.Length == 2)
                        {
                            if (IsWeakArtist(track.Artist, track.FileName, track.Title))
                                track.Artist = split[0];
                            if (IsWeakAlbum(track.Album, track.FileName, track.Title))
                                track.Album = split[1];
                            return;
                        }
                    }

                    if (IsWeakArtist(track.Artist, track.FileName, track.Title))
                    {
                        track.Artist = folderName.Trim();
                    }
                    if (IsWeakAlbum(track.Album, track.FileName, track.Title))
                    {
                        track.Album = folderName.Trim();
                    }
                }
            }
            catch { }
        }

        public static bool IsWeakArtist(string? artist, string? fileName, string? title)
        {
            if (string.IsNullOrWhiteSpace(artist)) return true;
            artist = artist.Trim();

            if (artist.Equals("Artista Desconocido", StringComparison.OrdinalIgnoreCase) ||
                artist.Equals("Desconocido", StringComparison.OrdinalIgnoreCase) ||
                artist.Equals("Unknown", StringComparison.OrdinalIgnoreCase) ||
                artist.Equals("Unknown Artist", StringComparison.OrdinalIgnoreCase) ||
                artist.Equals("Various Artists", StringComparison.OrdinalIgnoreCase) ||
                artist.Equals("Varios Artistas", StringComparison.OrdinalIgnoreCase))
                return true;

            // Si comienza con número de pista (ej. "01 Miedo", "02-Cancion", "01. Titulo")
            if (char.IsDigit(artist[0]) && artist.Length > 2)
            {
                if (artist[1] == ' ' || artist[2] == ' ' || artist[1] == '-' || artist[2] == '-' || artist[1] == '.' || artist[2] == '.')
                    return true;
            }

            // Si coincide con el nombre de archivo o el título de la canción
            if (!string.IsNullOrEmpty(fileName) && artist.Equals(Path.GetFileNameWithoutExtension(fileName), StringComparison.OrdinalIgnoreCase))
                return true;

            if (!string.IsNullOrEmpty(title) && artist.Equals(title, StringComparison.OrdinalIgnoreCase))
                return true;

            return false;
        }

        public static bool IsWeakAlbum(string? album, string? fileName, string? title)
        {
            if (string.IsNullOrWhiteSpace(album)) return true;
            album = album.Trim();

            if (album.Equals("Álbum Desconocido", StringComparison.OrdinalIgnoreCase) ||
                album.Equals("Desconocido", StringComparison.OrdinalIgnoreCase) ||
                album.Equals("Unknown", StringComparison.OrdinalIgnoreCase) ||
                album.Equals("Unknown Album", StringComparison.OrdinalIgnoreCase))
                return true;

            if (char.IsDigit(album[0]) && album.Length > 2)
            {
                if (album[1] == ' ' || album[2] == ' ' || album[1] == '-' || album[2] == '-' || album[1] == '.' || album[2] == '.')
                    return true;
            }

            if (!string.IsNullOrEmpty(fileName) && album.Equals(Path.GetFileNameWithoutExtension(fileName), StringComparison.OrdinalIgnoreCase))
                return true;

            return false;
        }

        private static string? FindFolderCover(string dir)
        {
            if (string.IsNullOrWhiteSpace(dir) || !Directory.Exists(dir)) return null;

            foreach (var name in CoverNames)
            {
                string p = Path.Combine(dir, name);
                if (File.Exists(p)) return p;
            }

            try
            {
                var files = Directory.GetFiles(dir, "*.jpg");
                if (files.Length > 0) return files[0];

                var pngs = Directory.GetFiles(dir, "*.png");
                if (pngs.Length > 0) return pngs[0];
            }
            catch { }

            return null;
        }

        private static string ReadEncodedString(byte[] data, int offset, int size)
        {
            if (size <= 1) return string.Empty;
            byte enc = data[offset];
            int textOffset = offset + 1;
            int textLen = size - 1;

            try
            {
                string s = enc switch
                {
                    1 => Encoding.Unicode.GetString(data, textOffset, textLen),
                    2 => Encoding.BigEndianUnicode.GetString(data, textOffset, textLen),
                    3 => Encoding.UTF8.GetString(data, textOffset, textLen),
                    _ => Encoding.GetEncoding("latin1").GetString(data, textOffset, textLen)
                };
                return s.Trim('\0', '\uFEFF', ' ', '\r', '\n', '\t');
            }
            catch
            {
                return Encoding.UTF8.GetString(data, textOffset, textLen).Trim('\0', '\uFEFF', ' ', '\r', '\n', '\t');
            }
        }

        private static int ReadSynchsafeInt(byte[] data, int offset)
        {
            return (data[offset] << 21) | (data[offset + 1] << 14) | (data[offset + 2] << 7) | data[offset + 3];
        }

        private static int ReadBigEndianInt(byte[] data, int offset)
        {
            return (data[offset] << 24) | (data[offset + 1] << 16) | (data[offset + 2] << 8) | data[offset + 3];
        }

        private static string CleanGenre(string genre)
        {
            // Remover códigos numéricos comunes como (17) Rock -> Rock
            if (genre.StartsWith("(") && genre.Contains(")"))
            {
                int end = genre.IndexOf(')');
                if (end + 1 < genre.Length)
                {
                    string rest = genre.Substring(end + 1).Trim();
                    if (!string.IsNullOrWhiteSpace(rest)) return rest;
                }
            }
            return genre;
        }

        public static void ExtractTrackNumberFromFileName(MusicTrack track)
        {
            try
            {
                string name = Path.GetFileNameWithoutExtension(track.FileName);
                var match = System.Text.RegularExpressions.Regex.Match(name, @"^(\d{1,3})[\s\.\-_]");
                if (match.Success && int.TryParse(match.Groups[1].Value, out int num) && num > 0)
                {
                    track.TrackNumber = num;
                }
            }
            catch { }
        }

        public static TimeSpan DetectAudioDurationFromFile(string filePath)
        {
            if (string.IsNullOrWhiteSpace(filePath) || !File.Exists(filePath)) return TimeSpan.Zero;
            try
            {
                using var fs = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
                int id3v2Size = 0;
                if (fs.Length > 10)
                {
                    byte[] header = new byte[10];
                    fs.ReadExactly(header, 0, 10);
                    if (header[0] == 'I' && header[1] == 'D' && header[2] == '3')
                    {
                        id3v2Size = ReadSynchsafeInt(header, 6) + 10;
                    }
                }
                return DetectAudioDuration(fs, id3v2Size, fs.Length, Path.GetExtension(filePath));
            }
            catch
            {
                return TimeSpan.Zero;
            }
        }

        private static readonly int[] Mpeg1Bitrates = { 0, 32, 40, 48, 56, 64, 80, 96, 112, 128, 160, 192, 224, 256, 320, 0 };
        private static readonly int[] Mpeg2Bitrates = { 0, 8, 16, 24, 32, 40, 48, 56, 64, 80, 96, 112, 128, 144, 160, 0 };
        private static readonly int[] Mpeg1SampleRates = { 44100, 48000, 32000, 0 };
        private static readonly int[] Mpeg2SampleRates = { 22050, 24000, 16000, 0 };
        private static readonly int[] Mpeg25SampleRates = { 11025, 12000, 8000, 0 };

        public static TimeSpan DetectAudioDuration(Stream stream, long id3v2EndPos, long fileLength, string ext)
        {
            try
            {
                ext = ext.ToLowerInvariant();
                if (ext == ".mp3")
                {
                    return DetectMp3Duration(stream, id3v2EndPos, fileLength);
                }
                else if (ext == ".wav")
                {
                    return DetectWavDuration(stream, fileLength);
                }
                else if (ext == ".flac")
                {
                    return DetectFlacDuration(stream);
                }
                else if (ext == ".m4a" || ext == ".aac" || ext == ".mp4")
                {
                    return DetectM4aDuration(stream, fileLength);
                }
            }
            catch { }

            return TimeSpan.Zero;
        }

        private static TimeSpan DetectMp3Duration(Stream stream, long id3v2EndPos, long fileLength)
        {
            long startPos = id3v2EndPos > 0 ? id3v2EndPos : 0;
            if (startPos >= fileLength) return TimeSpan.Zero;
            stream.Seek(startPos, SeekOrigin.Begin);

            byte[] buffer = new byte[Math.Min(65536, (int)Math.Max(1024, fileLength - startPos))];
            int bytesRead = stream.Read(buffer, 0, buffer.Length);

            for (int i = 0; i < bytesRead - 4; i++)
            {
                if (buffer[i] == 0xFF && (buffer[i + 1] & 0xE0) == 0xE0)
                {
                    byte b1 = buffer[i + 1];
                    byte b2 = buffer[i + 2];
                    byte b3 = buffer[i + 3];

                    int versionBits = (b1 >> 3) & 0x03; // 3 = MPEG1, 2 = MPEG2, 0 = MPEG2.5
                    int layerBits = (b1 >> 1) & 0x03;   // 1 = Layer III, 2 = Layer II, 3 = Layer I
                    if (versionBits == 1 || layerBits == 0) continue;

                    int bitrateIndex = (b2 >> 4) & 0x0F;
                    int sampleRateIndex = (b2 >> 2) & 0x03;
                    if (bitrateIndex == 0 || bitrateIndex == 15 || sampleRateIndex == 3) continue;

                    int sampleRate = versionBits == 3 ? Mpeg1SampleRates[sampleRateIndex] :
                                     versionBits == 2 ? Mpeg2SampleRates[sampleRateIndex] :
                                     Mpeg25SampleRates[sampleRateIndex];
                    if (sampleRate == 0) continue;

                    int bitrate = versionBits == 3 ? Mpeg1Bitrates[bitrateIndex] : Mpeg2Bitrates[bitrateIndex];
                    if (bitrate == 0) continue;

                    int channelMode = (b3 >> 6) & 0x03;
                    bool isMono = channelMode == 3;

                    // Xing / Info VBR header
                    int xingOffset = versionBits == 3 ? (isMono ? 21 : 36) : (isMono ? 13 : 21);
                    int xingPos = i + xingOffset;

                    if (xingPos + 8 <= bytesRead)
                    {
                        if ((buffer[xingPos] == 'X' && buffer[xingPos + 1] == 'i' && buffer[xingPos + 2] == 'n' && buffer[xingPos + 3] == 'g') ||
                            (buffer[xingPos] == 'I' && buffer[xingPos + 1] == 'n' && buffer[xingPos + 2] == 'f' && buffer[xingPos + 3] == 'o'))
                        {
                            int flags = (buffer[xingPos + 4] << 24) | (buffer[xingPos + 5] << 16) | (buffer[xingPos + 6] << 8) | buffer[xingPos + 7];
                            if ((flags & 0x0001) != 0 && xingPos + 12 <= bytesRead)
                            {
                                int frames = (buffer[xingPos + 8] << 24) | (buffer[xingPos + 9] << 16) | (buffer[xingPos + 10] << 8) | buffer[xingPos + 11];
                                int samplesPerFrame = (layerBits == 1 && versionBits != 3) ? 576 : 1152;
                                if (frames > 0)
                                {
                                    double sec = (double)frames * samplesPerFrame / sampleRate;
                                    if (sec > 0 && sec < 86400) return TimeSpan.FromSeconds(sec);
                                }
                            }
                        }
                    }

                    // VBRI VBR header
                    int vbriPos = i + 36;
                    if (vbriPos + 18 <= bytesRead)
                    {
                        if (buffer[vbriPos] == 'V' && buffer[vbriPos + 1] == 'B' && buffer[vbriPos + 2] == 'R' && buffer[vbriPos + 3] == 'I')
                        {
                            int frames = (buffer[vbriPos + 14] << 24) | (buffer[vbriPos + 15] << 16) | (buffer[vbriPos + 16] << 8) | buffer[vbriPos + 17];
                            if (frames > 0)
                            {
                                double sec = (double)frames * 1152.0 / sampleRate;
                                if (sec > 0 && sec < 86400) return TimeSpan.FromSeconds(sec);
                            }
                        }
                    }

                    // Fallback CBR
                    long audioBytes = fileLength - startPos - 128;
                    if (audioBytes > 0)
                    {
                        double sec = (double)audioBytes * 8.0 / (bitrate * 1000.0);
                        if (sec > 0 && sec < 86400) return TimeSpan.FromSeconds(sec);
                    }
                    break;
                }
            }

            return TimeSpan.Zero;
        }

        private static TimeSpan DetectWavDuration(Stream stream, long fileLength)
        {
            try
            {
                stream.Seek(0, SeekOrigin.Begin);
                byte[] header = new byte[64];
                int read = stream.Read(header, 0, header.Length);
                if (read >= 44 && header[0] == 'R' && header[1] == 'I' && header[2] == 'F' && header[3] == 'F'
                    && header[8] == 'W' && header[9] == 'A' && header[10] == 'V' && header[11] == 'E')
                {
                    int byteRate = BitConverter.ToInt32(header, 28);
                    if (byteRate > 0)
                    {
                        long dataSize = fileLength - 44;
                        return TimeSpan.FromSeconds((double)dataSize / byteRate);
                    }
                }
            }
            catch { }
            return TimeSpan.Zero;
        }

        private static TimeSpan DetectFlacDuration(Stream stream)
        {
            try
            {
                stream.Seek(0, SeekOrigin.Begin);
                byte[] header = new byte[38];
                int read = stream.Read(header, 0, header.Length);
                if (read >= 38 && header[0] == 'f' && header[1] == 'L' && header[2] == 'a' && header[3] == 'C')
                {
                    int sampleRate = (header[18] << 12) | (header[19] << 4) | (header[20] >> 4);
                    long totalSamples = (((long)(header[21] & 0x0F)) << 32)
                                      | (((long)header[22]) << 24)
                                      | (((long)header[23]) << 16)
                                      | (((long)header[24]) << 8)
                                      | header[25];
                    if (sampleRate > 0 && totalSamples > 0)
                    {
                        return TimeSpan.FromSeconds((double)totalSamples / sampleRate);
                    }
                }
            }
            catch { }
            return TimeSpan.Zero;
        }

        private static TimeSpan DetectM4aDuration(Stream stream, long fileLength)
        {
            try
            {
                stream.Seek(0, SeekOrigin.Begin);
                byte[] buf = new byte[Math.Min(131072, (int)fileLength)];
                int read = stream.Read(buf, 0, buf.Length);

                for (int i = 0; i < read - 32; i++)
                {
                    if (buf[i] == 'm' && buf[i + 1] == 'v' && buf[i + 2] == 'h' && buf[i + 3] == 'd')
                    {
                        int ver = buf[i + 4];
                        if (ver == 0 && i + 24 <= read)
                        {
                            int timescale = (buf[i + 16] << 24) | (buf[i + 17] << 16) | (buf[i + 18] << 8) | buf[i + 19];
                            int duration = (buf[i + 20] << 24) | (buf[i + 21] << 16) | (buf[i + 22] << 8) | buf[i + 23];
                            if (timescale > 0 && duration > 0)
                            {
                                return TimeSpan.FromSeconds((double)duration / timescale);
                            }
                        }
                    }
                }
            }
            catch { }
            return TimeSpan.Zero;
        }

        private static string GetDeterministicHash(string input)
        {
            return Common.HashHelper.GetDeterministicHash(input);
        }
    }
}
