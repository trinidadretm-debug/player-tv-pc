using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using System.Xml;
using PlayerTvPC.Models;

namespace PlayerTvPC.Services
{
    public class XmltvParserService
    {
        private static readonly HttpClient _httpClient = new HttpClient { Timeout = TimeSpan.FromSeconds(60) };
        private readonly string _cacheDir;
        // El Timeout de HttpClient no cubre el cuerpo: sin este límite una descarga parada bloquearía todas las guías
        private static readonly TimeSpan DownloadLimit = TimeSpan.FromMinutes(5);

        // Enlace oficial de EPG para República Dominicana desde IPTV-org
        public const string DefaultEpgUrl = "https://iptv-org.github.io/epg/guides/do/mi.tv.epg.xml";

        public XmltvParserService()
        {
            _cacheDir = Path.Combine(Common.AppPaths.DataDir, "cache");
        }

        public async Task<Dictionary<string, List<Programme>>> LoadEpgAsync(string epgUrl = DefaultEpgUrl)
        {
            if (string.IsNullOrWhiteSpace(epgUrl))
            {
                return new Dictionary<string, List<Programme>>(StringComparer.OrdinalIgnoreCase);
            }

            string cacheFile = GetCacheFilePathForUrl(epgUrl);

            try
            {
                if (!Directory.Exists(_cacheDir))
                {
                    Directory.CreateDirectory(_cacheDir);
                }

                // Si el archivo en caché existe y tiene menos de 6 horas, usarlo directamente
                bool isCacheValid = File.Exists(cacheFile) &&
                                    (DateTime.Now - File.GetLastWriteTime(cacheFile)) < TimeSpan.FromHours(6) &&
                                    new FileInfo(cacheFile).Length > 100;

                if (!isCacheValid)
                {
                    await DownloadGuideAsync(epgUrl, cacheFile);
                }
            }
            catch (Exception ex)
            {
                App.LogInfo("XmltvParserService", $"Error descargando EPG desde {epgUrl}: {ex.Message}");
            }

            try
            {
                if (File.Exists(cacheFile) && new FileInfo(cacheFile).Length > 100)
                {
                    return ParseXmltv(cacheFile);
                }
            }
            catch (Exception ex)
            {
                App.LogCrash("XmltvParserService.Parse", ex);
            }

            // Si no hay datos reales en la fuente, retornar diccionario vacío (NUNCA datos inventados)
            return new Dictionary<string, List<Programme>>(StringComparer.OrdinalIgnoreCase);
        }

        /// <summary>Descarga a un temporal: si se corta, la última guía buena sigue en su sitio.</summary>
        private static async Task DownloadGuideAsync(string epgUrl, string cacheFile)
        {
            string temp = cacheFile + ".tmp";
            using var limit = new CancellationTokenSource(DownloadLimit);
            try
            {
                using var request = new HttpRequestMessage(HttpMethod.Get, epgUrl);
                request.Headers.Add("User-Agent", "PlayerTvPC/1.0 (Windows NT 10.0; Win64; x64)");
                using var response = await _httpClient.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, limit.Token);
                if (!response.IsSuccessStatusCode) return;

                await using (var stream = await response.Content.ReadAsStreamAsync(limit.Token))
                await using (var fileOut = File.Create(temp))
                {
                    if (epgUrl.EndsWith(".gz", StringComparison.OrdinalIgnoreCase))
                    {
                        await using var gzip = new GZipStream(stream, CompressionMode.Decompress);
                        await gzip.CopyToAsync(fileOut, limit.Token);
                    }
                    else
                    {
                        await stream.CopyToAsync(fileOut, limit.Token);
                    }
                }

                if (LooksLikeGuide(temp)) File.Move(temp, cacheFile, true);
            }
            finally
            {
                try { File.Delete(temp); } catch (IOException) { }
            }
        }

        // Algunos servidores responden 200 con una página de error
        private static bool LooksLikeGuide(string file)
        {
            using var reader = new StreamReader(file);
            var head = new char[4096];
            int read = reader.ReadBlock(head, 0, head.Length);
            return new string(head, 0, read).Contains("<tv", StringComparison.OrdinalIgnoreCase);
        }

        private string GetCacheFilePathForUrl(string url)
        {
            using var md5 = System.Security.Cryptography.MD5.Create();
            var hash = Convert.ToHexString(md5.ComputeHash(System.Text.Encoding.UTF8.GetBytes(url)));
            return Path.Combine(_cacheDir, $"epg_{hash}.xml");
        }

        public Dictionary<string, List<Programme>> ParseXmltv(string filePath)
        {
            try
            {
                using var stream = File.OpenRead(filePath);
                using var reader = new StreamReader(stream);
                return ParseXmltvReader(reader);
            }
            catch (Exception ex)
            {
                App.LogCrash("XmltvParserService.ParseXmltv", ex);
                return new Dictionary<string, List<Programme>>(StringComparer.OrdinalIgnoreCase);
            }
        }

        public Dictionary<string, List<Programme>> ParseXmltvContent(string xmlContent)
        {
            using var reader = new StringReader(xmlContent);
            return ParseXmltvReader(reader);
        }

        private Dictionary<string, List<Programme>> ParseXmltvReader(TextReader textReader)
        {
            var result = new Dictionary<string, List<Programme>>(StringComparer.OrdinalIgnoreCase);
            var channelDisplayNames = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);

            try
            {
                var settings = new XmlReaderSettings
                {
                    DtdProcessing = DtdProcessing.Ignore,
                    IgnoreWhitespace = true
                };

                using var reader = XmlReader.Create(textReader, settings);
                string currentChannelTagId = string.Empty;
                Programme? currentProg = null;
                string currentChannelId = string.Empty;
                string currentElement = string.Empty;

                while (reader.Read())
                {
                    switch (reader.NodeType)
                    {
                        case XmlNodeType.Element:
                            currentElement = reader.Name;
                            if (reader.Name == "channel")
                            {
                                currentChannelTagId = reader.GetAttribute("id") ?? string.Empty;
                                if (!string.IsNullOrEmpty(currentChannelTagId) && !channelDisplayNames.ContainsKey(currentChannelTagId))
                                {
                                    channelDisplayNames[currentChannelTagId] = new List<string>();
                                }
                            }
                            else if (reader.Name == "programme")
                            {
                                currentChannelId = reader.GetAttribute("channel") ?? string.Empty;
                                var startStr = reader.GetAttribute("start");
                                var stopStr = reader.GetAttribute("stop");

                                // Sin hora de inicio válida no se puede situar en la parrilla: se descarta
                                var start = ParseXmltvDate(startStr);
                                currentProg = start == null ? null : new Programme
                                {
                                    StartTime = start.Value,
                                    StopTime = ParseXmltvDate(stopStr) ?? default
                                };
                            }
                            else if (reader.Name == "icon" && currentProg != null)
                            {
                                currentProg.IconUrl = reader.GetAttribute("src");
                            }
                            break;

                        case XmlNodeType.Text:
                        case XmlNodeType.CDATA:
                            var val = reader.Value?.Trim() ?? string.Empty;
                            if (!string.IsNullOrEmpty(val))
                            {
                                if (currentElement == "display-name" && !string.IsNullOrEmpty(currentChannelTagId))
                                {
                                    if (channelDisplayNames.TryGetValue(currentChannelTagId, out var namesList) && !namesList.Contains(val, StringComparer.OrdinalIgnoreCase))
                                    {
                                        namesList.Add(val);
                                    }
                                }
                                else if (currentProg != null)
                                {
                                    switch (currentElement)
                                    {
                                        case "title":
                                            if (string.IsNullOrEmpty(currentProg.Title)) currentProg.Title = val;
                                            break;
                                        case "desc":
                                            if (string.IsNullOrEmpty(currentProg.Description)) currentProg.Description = val;
                                            break;
                                        case "category":
                                            currentProg.Category = val;
                                            break;
                                        case "value": // rating
                                            currentProg.Rating = val;
                                            break;
                                    }
                                }
                            }
                            break;

                        case XmlNodeType.EndElement:
                            if (reader.Name == "programme" && currentProg != null && !string.IsNullOrWhiteSpace(currentChannelId))
                            {
                                if (!result.TryGetValue(currentChannelId, out var list))
                                {
                                    list = new List<Programme>();
                                    result[currentChannelId] = list;
                                }
                                list.Add(currentProg);
                                currentProg = null;
                            }
                            else if (reader.Name == "channel")
                            {
                                currentChannelTagId = string.Empty;
                            }
                            currentElement = string.Empty;
                            break;
                    }
                }
            }
            catch (Exception ex)
            {
                App.LogCrash("XmltvParserService.ParseXmltvReader", ex);
            }

            // Fuera del try: si la guía llegó cortada, lo que sí se leyó se aprovecha igual
            foreach (var list in result.Values) CompleteStopTimes(list);

            // Indexar también por nombres para permitir búsqueda por display-name
            foreach (var kvp in channelDisplayNames)
            {
                if (result.TryGetValue(kvp.Key, out var progs))
                {
                    foreach (var name in kvp.Value)
                    {
                        if (!result.ContainsKey(name))
                        {
                            result[name] = progs;
                        }
                    }
                }
            }

            return result;
        }

        /// <summary>El fin es opcional en XMLTV: sin él, un programa dura hasta que empieza el siguiente.</summary>
        private static void CompleteStopTimes(List<Programme> programmes)
        {
            if (programmes.All(p => p.StopTime > p.StartTime)) return;

            programmes.Sort((a, b) => a.StartTime.CompareTo(b.StartTime));
            for (int i = 0; i < programmes.Count - 1; i++)
            {
                if (programmes[i].StopTime <= programmes[i].StartTime) programmes[i].StopTime = programmes[i + 1].StartTime;
            }
            programmes.RemoveAll(p => p.StopTime <= p.StartTime);
        }

        /// <returns>null si la fecha falta o no es válida (nunca una hora inventada)</returns>
        private static DateTime? ParseXmltvDate(string? dateStr)
        {
            if (string.IsNullOrWhiteSpace(dateStr)) return null;

            try
            {
                var clean = dateStr.Trim();
                var parts = clean.Split(' ');
                var timePart = parts[0];

                if (timePart.Length >= 14 &&
                    DateTime.TryParseExact(timePart.Substring(0, 14), "yyyyMMddHHmmss", CultureInfo.InvariantCulture, DateTimeStyles.None, out var dt))
                {
                    // XMLTV indica el desfase horario ("+0000", "-0500"): convertir a la hora local del equipo.
                    // Sin desfase se asume que la hora ya es local.
                    string offsetPart = parts.Length > 1 ? parts[1] : timePart.Substring(14);
                    if (TryParseXmltvOffset(offsetPart, out var offset))
                    {
                        return new DateTimeOffset(dt, offset).LocalDateTime;
                    }
                    return DateTime.SpecifyKind(dt, DateTimeKind.Local);
                }
            }
            catch (ArgumentException) { }

            return null;
        }

        private static bool TryParseXmltvOffset(string text, out TimeSpan offset)
        {
            offset = TimeSpan.Zero;
            text = text.Trim();
            if (text.Length != 5 || (text[0] != '+' && text[0] != '-')) return false;
            if (!int.TryParse(text.AsSpan(1, 2), NumberStyles.None, CultureInfo.InvariantCulture, out int hours) ||
                !int.TryParse(text.AsSpan(3, 2), NumberStyles.None, CultureInfo.InvariantCulture, out int minutes))
                return false;

            offset = new TimeSpan(hours, minutes, 0);
            if (text[0] == '-') offset = offset.Negate();
            return true;
        }
    }
}
