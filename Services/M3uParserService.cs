using System;
using System.Collections.Generic;
using System.IO;
using System.Net.Http;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using PlayerTvPC.Models;

namespace PlayerTvPC.Services
{
    public class M3uParserService : IDisposable
    {
        private static readonly HttpClient _httpClient = new HttpClient { Timeout = TimeSpan.FromSeconds(15) };
        private readonly string _cacheDir;

        private bool _disposed = false;

        public string ExtractedEpgUrl { get; private set; } = "https://iptv-epg.org/files/epg-do.xml.gz";
        // Lista nueva en cada análisis: las guías de una lista no se mezclan con las de la anterior
        public List<string> ExtractedEpgUrls { get; private set; } = new List<string>();

        public M3uParserService()
        {
            _cacheDir = Path.Combine(Common.AppPaths.DataDir, "cache");
        }

        // Una copia por dirección: sin conexión se recupera esa misma lista, no la última descargada
        internal string CacheFileFor(string url) =>
            Path.Combine(_cacheDir, $"playlist_{Common.HashHelper.GetDeterministicHash(url)}.m3u");

        public async Task<List<Channel>> LoadChannelsAsync(string? specificPath = null)
        {
            // 0. Si es una URL remota HTTP o HTTPS, descargarla
            if (!string.IsNullOrWhiteSpace(specificPath) &&
                (specificPath.StartsWith("http://", StringComparison.OrdinalIgnoreCase) ||
                 specificPath.StartsWith("https://", StringComparison.OrdinalIgnoreCase)))
            {
                string cacheFile = CacheFileFor(specificPath);
                try
                {
                    var response = await _httpClient.GetStringAsync(specificPath);
                    // Una página de error también responde 200: solo vale si es una lista
                    if (response.Contains("#EXTINF", StringComparison.OrdinalIgnoreCase))
                    {
                        try
                        {
                            Directory.CreateDirectory(_cacheDir);
                            Common.SafeFile.WriteAllText(cacheFile, response);

                        }
                        catch (Exception ex)
                        {
                            App.LogCrash("M3uParserService.CacheWrite", ex);
                        }
                        return ParseM3u(response);
                    }
                }
                catch (Exception ex)
                {
                    App.LogCrash("M3uParserService.Download", ex);
                }

                // Sin conexión o servidor caído: la última copia buena de esta misma lista
                try
                {
                    if (File.Exists(cacheFile)) return ParseM3u(await File.ReadAllTextAsync(cacheFile));
                }
                catch (Exception ex)
                {
                    App.LogCrash("M3uParserService.ReadCache", ex);
                }
            }

            // 1. Buscar la lista por defecto local iptv_Global.m3u en varias ubicaciones posibles
            string[] candidatePaths = {
                specificPath ?? string.Empty,
                Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "iptv_Global.m3u"),
                Path.Combine(Environment.CurrentDirectory, "iptv_Global.m3u"),
                Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "..", "..", "..", "iptv_Global.m3u")
            };

            foreach (var path in candidatePaths)
            {
                if (!string.IsNullOrWhiteSpace(path) && File.Exists(path))
                {
                    try
                    {
                        var content = await File.ReadAllTextAsync(path);
                        if (!string.IsNullOrWhiteSpace(content))
                        {
                            return ParseM3u(content);
                        }
                    }
                    catch (Exception ex)
                    {
                        App.LogCrash($"M3uParserService.ReadCandidate({path})", ex);
                    }
                }
            }

            // 2. Fallback embebido de alta velocidad
            return ParseM3u(GetEmbeddedIptvOrgList());
        }

        public List<Channel> ParseM3u(string m3uContent)
        {
            var channels = new List<Channel>();
            var lines = m3uContent.Split(new[] { "\r\n", "\r", "\n" }, StringSplitOptions.RemoveEmptyEntries);

            Channel? currentChannel = null;
            int channelCounter = 1;
            var epgUrls = new List<string>();

            foreach (var line in lines)
            {
                var trimmed = line.Trim();

                if (trimmed.StartsWith("#EXTM3U", StringComparison.OrdinalIgnoreCase))
                {
                    var epg = ExtractAttribute(trimmed, "url-tvg");
                    if (string.IsNullOrWhiteSpace(epg)) epg = ExtractAttribute(trimmed, "x-tvg-url");

                    if (!string.IsNullOrWhiteSpace(epg))
                    {
                        var urls = epg.Split(new[] { ',', ';' }, StringSplitOptions.RemoveEmptyEntries);
                        if (urls.Length > 0)
                        {
                            ExtractedEpgUrl = urls[0].Trim();
                            foreach (var u in urls)
                            {
                                var clean = u.Trim();
                                if (!string.IsNullOrEmpty(clean) && !epgUrls.Contains(clean, StringComparer.OrdinalIgnoreCase))
                                {
                                    epgUrls.Add(clean);
                                }
                            }
                        }
                    }
                }
                else if (trimmed.StartsWith("#EXTINF:", StringComparison.OrdinalIgnoreCase))
                {
                    currentChannel = new Channel();

                    // tvg-chno (Número de canal en el orden exacto)
                    var chno = ExtractAttribute(trimmed, "tvg-chno");
                    currentChannel.Number = !string.IsNullOrWhiteSpace(chno) ? chno : channelCounter.ToString("D2");

                    // tvg-id
                    currentChannel.TvgId = ExtractAttribute(trimmed, "tvg-id");

                    // tvg-name
                    currentChannel.TvgName = ExtractAttribute(trimmed, "tvg-name");

                    // tvg-logo
                    currentChannel.LogoUrl = ExtractAttribute(trimmed, "tvg-logo");

                    // group-title
                    var group = ExtractAttribute(trimmed, "group-title");
                    if (!string.IsNullOrWhiteSpace(group))
                    {
                        // Solo la dominicana: "República Checa" o "Republic of Korea" no se tocan
                        if (group.Contains("Rep") && group.Contains("blica") && group.Contains("ominican")) group = "República Dominicana";
                        currentChannel.GroupTitle = group;
                    }
                    else
                    {
                        currentChannel.GroupTitle = "General";
                    }

                    currentChannel.Country = ExtractAttribute(trimmed, "tvg-country");

                    // Nombre visible
                    var displayName = Common.M3uHelper.ExtractDisplayName(trimmed);
                    if (displayName.Length > 0)
                    {
                        currentChannel.Name = displayName;
                    }
                    else
                    {
                        currentChannel.Name = !string.IsNullOrEmpty(currentChannel.TvgName) ? currentChannel.TvgName : $"Canal {channelCounter}";
                    }

                    if (string.IsNullOrEmpty(currentChannel.TvgId))
                    {
                        currentChannel.TvgId = currentChannel.Name.ToLowerInvariant().Replace(" ", "");
                    }

                    currentChannel.Id = currentChannel.TvgId;

                    // Extraer http-referrer y http-user-agent de la línea EXTINF si existen
                    var refAttr = ExtractAttribute(trimmed, "http-referrer");
                    if (string.IsNullOrWhiteSpace(refAttr)) refAttr = ExtractAttribute(trimmed, "http-referer");
                    currentChannel.HttpReferrer = refAttr;

                    var uaAttr = ExtractAttribute(trimmed, "http-user-agent");
                    if (string.IsNullOrWhiteSpace(uaAttr)) uaAttr = ExtractAttribute(trimmed, "user-agent");
                    currentChannel.HttpUserAgent = uaAttr;
                }
                else if (trimmed.StartsWith("#EXTVLCOPT:", StringComparison.OrdinalIgnoreCase) && currentChannel != null)
                {
                    var opt = trimmed.Substring("#EXTVLCOPT:".Length).Trim();
                    if (opt.StartsWith("http-referrer=", StringComparison.OrdinalIgnoreCase))
                    {
                        currentChannel.HttpReferrer = opt.Substring("http-referrer=".Length).Trim();
                    }
                    else if (opt.StartsWith("http-referer=", StringComparison.OrdinalIgnoreCase))
                    {
                        currentChannel.HttpReferrer = opt.Substring("http-referer=".Length).Trim();
                    }
                    else if (opt.StartsWith("http-user-agent=", StringComparison.OrdinalIgnoreCase))
                    {
                        currentChannel.HttpUserAgent = opt.Substring("http-user-agent=".Length).Trim();
                    }
                }
                else if (!trimmed.StartsWith("#") && currentChannel != null)
                {
                    var url = trimmed;
                    int pipeIdx = url.IndexOf('|');
                    if (pipeIdx > 0)
                    {
                        var mainUrl = url.Substring(0, pipeIdx).Trim();
                        var headersPart = url.Substring(pipeIdx + 1).Trim();
                        var pairs = headersPart.Split('&');
                        foreach (var pair in pairs)
                        {
                            var kv = pair.Split(new[] { '=' }, 2);
                            if (kv.Length == 2)
                            {
                                var k = kv[0].Trim();
                                var v = kv[1].Trim();
                                if (k.Equals("Referer", StringComparison.OrdinalIgnoreCase) || k.Equals("Referrer", StringComparison.OrdinalIgnoreCase))
                                {
                                    if (string.IsNullOrWhiteSpace(currentChannel.HttpReferrer)) currentChannel.HttpReferrer = v;
                                }
                                else if (k.Equals("User-Agent", StringComparison.OrdinalIgnoreCase))
                                {
                                    if (string.IsNullOrWhiteSpace(currentChannel.HttpUserAgent)) currentChannel.HttpUserAgent = v;
                                }
                            }
                        }
                        currentChannel.StreamUrl = mainUrl;
                    }
                    else
                    {
                        currentChannel.StreamUrl = url;
                    }

                    // Detección y fallback de Headers HTTP para canales con protección de dominio / CDN
                    var sUrl = currentChannel.StreamUrl;
                    if (sUrl.Contains("wind.do", StringComparison.OrdinalIgnoreCase))
                    {
                        // WIND TVO (Color Visión, Antena 21, CDN 37) bloquea con "Región no compatible" si recibe User-Agent de navegador
                        currentChannel.HttpReferrer = string.Empty;
                        currentChannel.HttpUserAgent = string.Empty;
                    }
                    else if (sUrl.Contains("telemicro.com.do", StringComparison.OrdinalIgnoreCase))
                    {
                        if (string.IsNullOrWhiteSpace(currentChannel.HttpReferrer))
                        {
                            if (sUrl.Contains("/55/"))
                                currentChannel.HttpReferrer = "https://telemicro.com.do/players/5tv/index_pc.php";
                            else if (sUrl.Contains("digital15", StringComparison.OrdinalIgnoreCase))
                                currentChannel.HttpReferrer = "https://telemicro.com.do/players/15tv/index_pc.php";
                            else if (sUrl.Contains("telecentro", StringComparison.OrdinalIgnoreCase))
                                currentChannel.HttpReferrer = "https://telemicro.com.do/players/13tv/index_pc.php";
                            else
                                currentChannel.HttpReferrer = "https://telemicro.com.do/";
                        }
                        if (string.IsNullOrWhiteSpace(currentChannel.HttpUserAgent))
                        {
                            currentChannel.HttpUserAgent = "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/122.0.0.0 Safari/537.36";
                        }
                    }
                    else if (string.IsNullOrWhiteSpace(currentChannel.HttpReferrer))
                    {
                        if (sUrl.Contains("opencaster.com", StringComparison.OrdinalIgnoreCase))
                        {
                            currentChannel.HttpReferrer = "https://www.opencaster.com/";
                        }
                        else if (sUrl.Contains("makrodigital", StringComparison.OrdinalIgnoreCase))
                        {
                            currentChannel.HttpReferrer = "https://makrodigitaltelevision.com/";
                        }
                        else if (sUrl.Contains("nuvemplay.live", StringComparison.OrdinalIgnoreCase))
                        {
                            currentChannel.HttpReferrer = "https://nuvemplay.live/";
                        }
                        else if (sUrl.Contains("streamprolive.com", StringComparison.OrdinalIgnoreCase))
                        {
                            try
                            {
                                var uri = new Uri(sUrl);
                                currentChannel.HttpReferrer = $"https://{uri.Host}/i/cp/hls/player.html";
                            }
                            catch
                            {
                                currentChannel.HttpReferrer = "https://streamprolive.com/";
                            }
                        }
                        else if (sUrl.Contains("castr.com", StringComparison.OrdinalIgnoreCase) || sUrl.Contains("castr.io", StringComparison.OrdinalIgnoreCase))
                        {
                            currentChannel.HttpReferrer = "https://player.castr.com/";
                        }
                        else if (sUrl.Contains("vodgc.net", StringComparison.OrdinalIgnoreCase))
                        {
                            currentChannel.HttpReferrer = "https://vodgc.net/";
                        }
                        else if (sUrl.Contains("xtrematv.com", StringComparison.OrdinalIgnoreCase))
                        {
                            currentChannel.HttpReferrer = "https://xtrematv.com/";
                        }
                        else if (sUrl.Contains("tvcidadeverde.com.br", StringComparison.OrdinalIgnoreCase))
                        {
                            currentChannel.HttpReferrer = "https://www.tvcidadeverde.com.br/";
                        }
                        else if (sUrl.Contains("umsa.bo", StringComparison.OrdinalIgnoreCase))
                        {
                            currentChannel.HttpReferrer = "https://tvu.umsa.bo/";
                        }
                        else if (sUrl.Contains("upea.bo", StringComparison.OrdinalIgnoreCase))
                        {
                            currentChannel.HttpReferrer = "https://tv.upea.bo/";
                        }
                    }

                    channels.Add(currentChannel);
                    channelCounter++;
                    currentChannel = null;
                }
            }

            ExtractedEpgUrls = epgUrls;
            return channels;
        }

        private static string ExtractAttribute(string line, string attr)
        {
            return Common.M3uHelper.ExtractAttribute(line, attr);
        }

        private static string GetEmbeddedIptvOrgList()
        {
            return @"#EXTM3U url-tvg=""https://iptv-epg.org/files/epg-do.xml.gz""
#EXTINF:-1 tvg-chno=""1"" tvg-id=""A7TV.do@HD"" tvg-logo=""https://dominicanchannels.com/wp-content/uploads/IMG_1968-210x140.png"" group-title=""República Dominicana"",A7 TV HD
https://183.bozztv.com/ssh101/ssh101/a7tvjarabacoa/playlist.m3u8
#EXTINF:-1 tvg-chno=""2"" tvg-id=""MegaCineTV.do@HD"" tvg-logo=""https://www.vivalivetv.com/public/files/shows/0/1/2893-294x165-FFFFFF.jpg"" group-title=""República Dominicana"",Mega Cine TV HD
https://cnn.hostlagarto.com/megacinetv/playlist.m3u8
#EXTINF:-1 tvg-chno=""3"" tvg-id=""AhoraTV.do@SD"" tvg-logo=""https://i.imgur.com/dyJyuXc.png"" group-title=""República Dominicana"",Ahora TV HD
https://stream.haislin.com/ahoratv/index.m3u8
#EXTINF:-1 tvg-chno=""4"" tvg-id=""Canal4RD.do@SD"" tvg-logo=""https://i.imgur.com/3AqCAji.png"" group-title=""República Dominicana"",RTVD (CERTV)
https://cdn.protvradiostream.com/canal4rd-1/ngrp:canal4rd-1_all/chunklist_b4628000.m3u8
#EXTINF:-1 tvg-chno=""5"" tvg-id=""Telemicro.dr"" tvg-logo=""https://i.imgur.com/WhgySAk.png"" group-title=""República Dominicana"",Telemicro
https://live2.telemicro.com.do/live/55/playlist.m3u8
#EXTINF:-1 tvg-chno=""6"" tvg-id=""NitidaTV.do@SD"" tvg-logo=""https://i.imgur.com/z9JkxcM.png"" group-title=""República Dominicana"",Nitida TV HD
https://vs20.live.opencaster.com/bznudxxdtppv/index.m3u8
#EXTINF:-1 tvg-chno=""7"" tvg-id=""Canal7.dr"" tvg-logo=""https://i.imgur.com/zKWFgeQ.png"" group-title=""República Dominicana"",Antena Latina (Antena 7 HD)
https://hls.tvabierta.net/hls/007.m3u8
#EXTINF:-1 tvg-chno=""8"" tvg-id=""Telemax.ar"" tvg-logo=""https://i.imgur.com/QvKmjvV.png"" group-title=""República Dominicana"",Telemax HD
https://edge.essastream.com/telemax/tracks-v1a1/mono.m3u8
#EXTINF:-1 tvg-chno=""9"" tvg-id=""ColorVision.dr"" tvg-logo=""https://i.imgur.com/rkgWToA.jpg"" group-title=""República Dominicana"",Color Visión
https://cdn4.wind.do/streams/colorvision/colorvision_1080.m3u8
#EXTINF:-1 tvg-chno=""10"" tvg-id=""TeleAntillas.dr"" tvg-logo=""https://dominicanchannels.com/wp-content/uploads/teleantillas.jpg"" group-title=""República Dominicana"",Teleantillas
https://hls.tvabierta.net/hls/010.m3u8
#EXTINF:-1 tvg-chno=""11"" tvg-id=""Telesistema11.dr"" tvg-logo=""https://i.imgur.com/ZzeZKCu.png"" group-title=""República Dominicana"",Telesistema
https://hls.tvabierta.net/hls/011.m3u8
";
        }

        public void Dispose()
        {
            Dispose(true);
            GC.SuppressFinalize(this);
        }

        protected virtual void Dispose(bool disposing)
        {
            if (!_disposed)
            {
                if (disposing)
                {
                    ExtractedEpgUrls.Clear();
                }
                _disposed = true;
            }
        }
    }
}
