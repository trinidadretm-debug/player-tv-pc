using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading; // Necesario para SemaphoreSlim
using System.Threading.Tasks;
using PlayerTvPC.Models;

namespace PlayerTvPC.Services
{
    public class EpgManager : IDisposable
    {
        private readonly M3uParserService _m3uService;
        private readonly XmltvParserService _xmltvService;
        // Usamos SemaphoreSlim para gestionar la concurrencia de manera asíncrona (async-safe).
        private readonly SemaphoreSlim _epgSemaphore = new SemaphoreSlim(1, 1);

        public event Action? EpgUpdated;


        public EpgManager()
        {
            _m3uService = new M3uParserService();
            _xmltvService = new XmltvParserService();
        }

        // Implementación de IDisposable para liberar recursos.
        public void Dispose()
        {
            Dispose(true);
            GC.SuppressFinalize(this);
        }

        protected virtual void Dispose(bool disposing)
        {
            if (disposing)
            {
                (_m3uService as IDisposable)?.Dispose(); 
                (_xmltvService as IDisposable)?.Dispose();
                _epgSemaphore.Dispose();

                App.LogInfo("EpgManager", "Recursos liberados exitosamente.");
            }
        }

        public async Task<List<Channel>> LoadChannelsFastAsync(string? m3uUrl = null)
        {
            var channels = await _m3uService.LoadChannelsAsync(m3uUrl);

            foreach (var ch in channels)
            {
                ch.Programmes ??= new List<Programme>();
            }

            return channels;
        }

        public async Task PopulateEpgAsync(List<Channel> channels, string? epgUrl = null, bool useListEpg = true)
        {
            // Se toman ahora: mientras se espera el turno puede cargarse otra lista con otras guías
            var listEpgUrls = useListEpg ? _m3uService.ExtractedEpgUrls : new List<string>();

            await Task.Run(async () =>
            {
                try
                {
                    var epgSourcesToLoad = new List<string>();

                    if (!string.IsNullOrWhiteSpace(epgUrl))
                    {
                        epgSourcesToLoad.Add(epgUrl.Trim());
                    }

                    foreach (var url in listEpgUrls)
                    {
                        if (!string.IsNullOrWhiteSpace(url) && !epgSourcesToLoad.Contains(url.Trim(), StringComparer.OrdinalIgnoreCase))
                        {
                            epgSourcesToLoad.Add(url.Trim());
                        }
                    }

                    // --- Bloqueo Asíncrono Crítico (SemaphoreSlim) ---
                    await _epgSemaphore.WaitAsync(); // Espera a que ningún otro hilo esté procesando EPG.
                    try
                    {

                        foreach (var sourceData in epgSourcesToLoad)
                        {
                            if (string.IsNullOrWhiteSpace(sourceData)) continue;

                            await ProcessEpgSourceAsync(channels, sourceData);

                            // Mostrar cada guía en cuanto esté lista, sin esperar a las fuentes grandes
                            EpgUpdated?.Invoke();
                        }
                    }
                    finally
                    {
                        _epgSemaphore.Release(); // Libera el bloqueo cuando terminamos la carga.

                    }
                    // --------------------------------------

                    EpgUpdated?.Invoke();
                }
                catch (Exception ex)
                {
                    App.LogCrash("EpgManager.PopulateEpgAsync", ex);
                }
            });
        }

        /// <summary>
        /// Procesa una única fuente EPG y la reparte entre los canales.
        /// Debe ser llamado dentro del bloque de bloqueo asíncrono (SemaphoreSlim).
        /// </summary>
        private async Task ProcessEpgSourceAsync(List<Channel> channels, string sourceData)
        {
            if (string.IsNullOrWhiteSpace(sourceData) || channels.Count == 0) return;

            try
            {
                var epgDict = await _xmltvService.LoadEpgAsync(sourceData).ConfigureAwait(false);
                if (epgDict == null || epgDict.Count == 0) return;

                // Crear índice rápido normalizado O(1) para búsqueda instantánea
                var normalizedLookup = new Dictionary<string, List<Programme>>(StringComparer.OrdinalIgnoreCase);
                // Índice por nombre base ("DR - Telemicro HD" → "telemicro") y id XMLTV de cada lista de programas
                var baseNameLookup = new Dictionary<string, List<Programme>>(StringComparer.Ordinal);
                var epgIdOf = new Dictionary<List<Programme>, string>(ReferenceEqualityComparer.Instance);
                foreach (var kvp in epgDict)
                {
                    if (kvp.Value == null || kvp.Value.Count == 0) continue;

                    // El parser inserta primero el id del canal y después sus display-name
                    epgIdOf.TryAdd(kvp.Value, kvp.Key);

                    normalizedLookup[kvp.Key] = kvp.Value;
                    string norm = NormalizeKey(kvp.Key);
                    if (!string.IsNullOrEmpty(norm) && !normalizedLookup.ContainsKey(norm))
                    {
                        normalizedLookup[norm] = kvp.Value;
                    }

                    foreach (var variant in EpgNameVariants(kvp.Key))
                    {
                        string baseName = BaseName(variant);
                        if (!string.IsNullOrEmpty(baseName)) baseNameLookup.TryAdd(baseName, kvp.Value);
                    }
                }

                // Asignar los programas correspondientes a cada canal
                foreach (var channel in channels)
                {
                    List<Programme>? matched = null;

                    if (!string.IsNullOrWhiteSpace(channel.TvgId) && normalizedLookup.TryGetValue(channel.TvgId, out matched)) { }
                    else if (!string.IsNullOrWhiteSpace(channel.TvgName) && normalizedLookup.TryGetValue(channel.TvgName, out matched)) { }
                    else if (!string.IsNullOrWhiteSpace(channel.Name) && normalizedLookup.TryGetValue(channel.Name, out matched)) { }
                    else if (!string.IsNullOrWhiteSpace(channel.TvgId) && normalizedLookup.TryGetValue(NormalizeKey(channel.TvgId), out matched)) { }
                    else if (!string.IsNullOrWhiteSpace(channel.Name) && normalizedLookup.TryGetValue(NormalizeKey(channel.Name), out matched)) { }
                    else if (!string.IsNullOrWhiteSpace(channel.TvgId) && normalizedLookup.TryGetValue(NormalizeKey(channel.TvgId.Split('@')[0]), out matched)) { }
                    else matched = MatchByBaseName(channel, baseNameLookup, epgIdOf);

                    if (matched != null && matched.Count > 0)
                    {
                        if (channel.Programmes == null || channel.Programmes.Count == 0)
                        {
                            channel.Programmes = matched.OrderBy(p => p.StartTime).ToList();
                        }
                        else
                        {
                            // Una fuente adicional solo rellena huecos: nunca se mezclan dos parrillas en la misma franja
                            var existing = channel.Programmes;
                            var toAdd = matched
                                .Where(p => !existing.Any(e => p.StartTime < e.StopTime && e.StartTime < p.StopTime))
                                .ToList();
                            if (toAdd.Count > 0)
                            {
                                // Lista nueva: la pantalla puede estar recorriendo la actual
                                channel.Programmes = existing.Concat(toAdd).OrderBy(p => p.StartTime).ToList();
                            }
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                App.LogCrash("EpgManager.ProcessEpgSourceAsync", ex);
            }
        }

        private static string NormalizeKey(string? input)
        {
            if (string.IsNullOrEmpty(input)) return string.Empty;
            return new string(input.Trim().ToLowerInvariant().Where(char.IsLetterOrDigit).ToArray());
        }

        // Prefijo de región de los display-name de iptv-epg.org ("DR - ", "AR - ", "NCAAF - ")
        private static readonly Regex RegionPrefixRegex = new(@"^[A-Z]{2,5}\s*-\s*", RegexOptions.Compiled);
        private static readonly Regex QualityTokenRegex = new(@"\b(hd|sd|fhd|uhd|4k|720p|1080p|tv)\b", RegexOptions.IgnoreCase | RegexOptions.Compiled);
        private static readonly Regex BracketTextRegex = new(@"\(.*?\)|\[.*?\]", RegexOptions.Compiled);

        private static readonly Regex CountryPhraseRegex = new(@"\b(de\s+)?Rep[uú]blica\s+Dominicana\b", RegexOptions.IgnoreCase | RegexOptions.Compiled);
        private static readonly Regex ChannelNumberPrefixRegex = new(@"^Canal\s+(\d+\b\s*(de\s+)?)?", RegexOptions.IgnoreCase | RegexOptions.Compiled);
        private static readonly Regex ParenthesisRegex = new(@"\(([^()]*)\)", RegexOptions.Compiled);

        /// <summary>
        /// Nombres alternativos de un canal XMLTV para emparejar por nombre. Cubre los formatos
        /// "DR - Telemicro" (iptv-epg.org) y "Canal 5 de República Dominicana (Telemicro)" /
        /// "Canal 9 de Color Visión (República Dominicana)" (epgshare01).
        /// </summary>
        private static IEnumerable<string> EpgNameVariants(string key)
        {
            string name = RegionPrefixRegex.Replace(key, "");
            yield return name;

            // Solo los nombres largos de epgshare01; así "ESPN (East)" no genera un alias "East"
            if (!CountryPhraseRegex.IsMatch(name)) yield break;

            string withoutCountry = CountryPhraseRegex.Replace(name, "");
            foreach (Match m in ParenthesisRegex.Matches(withoutCountry))
            {
                yield return m.Groups[1].Value;
            }
            string main = ChannelNumberPrefixRegex.Replace(ParenthesisRegex.Replace(withoutCountry, "").Trim(), "");
            yield return main;
            // "Telesistema 11" → "Telesistema"
            yield return TrailingNumberRegex.Replace(main, "");
        }

        private static readonly Regex TrailingNumberRegex = new(@"\s+\d+\s*$", RegexOptions.Compiled);

        /// <summary>Nombre sin calidad, sufijos entre paréntesis ni la palabra "TV": "Telemax HD" → "telemax".</summary>
        private static string BaseName(string? name)
        {
            if (string.IsNullOrWhiteSpace(name)) return string.Empty;
            return NormalizeKey(QualityTokenRegex.Replace(BracketTextRegex.Replace(name, ""), ""));
        }

        /// <summary>País del id XMLTV/tvg-id ("NitidaTV.do@SD" → "do"); "dr" se trata como "do".</summary>
        private static string CountryOf(string? id)
        {
            if (string.IsNullOrWhiteSpace(id)) return string.Empty;
            string clean = id.Split('@')[0];
            int dot = clean.LastIndexOf('.');
            if (dot < 0) return string.Empty;
            string country = clean.Substring(dot + 1).ToLowerInvariant();
            return country == "dr" ? "do" : country;
        }

        /// <summary>
        /// Coincidencia por nombre base, solo entre canales del mismo país (o fuentes sin país, como Pluto TV),
        /// para no asignar p. ej. la guía de "TNT" Argentina al "TNT" de Rusia.
        /// </summary>
        private static List<Programme>? MatchByBaseName(Channel channel, Dictionary<string, List<Programme>> baseNameLookup, Dictionary<List<Programme>, string> epgIdOf)
        {
            string channelCountry = CountryOf(channel.TvgId);
            foreach (var name in new[] { channel.TvgName, channel.Name })
            {
                string baseName = BaseName(name);
                if (string.IsNullOrEmpty(baseName) || !baseNameLookup.TryGetValue(baseName, out var progs)) continue;

                string epgCountry = epgIdOf.TryGetValue(progs, out var epgId) ? CountryOf(epgId) : string.Empty;
                bool epgHasCountry = epgCountry.Length == 2 && epgCountry.All(char.IsLetter);
                if (channelCountry.Length == 0 || !epgHasCountry || channelCountry == epgCountry)
                {
                    return progs;
                }
            }
            return null;
        }
    }
}