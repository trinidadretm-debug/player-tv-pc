using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace PlayerTvPC.Services
{
    /// <summary>Datos reales de un vídeo web obtenidos con yt-dlp.</summary>
    public sealed class WebVideoInfo
    {
        public string Title { get; init; } = "";
        public string Uploader { get; init; } = "";
        public string ThumbnailUrl { get; init; } = "";
        public double DurationSeconds { get; init; }
        public bool IsLive { get; init; }
        /// <summary>Enlace del vídeo y, si va por separado, el del audio (caducan en unas horas).</summary>
        public List<string> StreamUrls { get; init; } = new();
    }

    /// <summary>
    /// Convierte enlaces de páginas (YouTube, Vimeo, Facebook, TikTok...) en enlaces reproducibles por VLC
    /// usando yt-dlp. El extractor de YouTube incluido en VLC 3 está desfasado y ya no funciona.
    /// Los enlaces directos a archivos o listas HLS (.mp4, .m3u8...) no necesitan resolverse.
    /// </summary>
    public static class WebVideoResolver
    {
        public const string DownloadUrl = "https://github.com/yt-dlp/yt-dlp/releases/latest/download/yt-dlp.exe";

        private static readonly string ToolsDir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "PlayerTvPC", "tools");

        public static string ToolPath => Path.Combine(ToolsDir, "yt-dlp.exe");

        public static bool IsToolInstalled => File.Exists(ToolPath);

        private static readonly string[] DirectMediaExtensions =
        {
            ".mp4", ".mkv", ".webm", ".mov", ".avi", ".m4v", ".ts", ".flv", ".wmv", ".mpg", ".mpeg", ".m3u8", ".mpd", ".mp3", ".aac", ".ogg"
        };

        /// <summary>true si el enlace es una página web que hay que resolver (no un archivo multimedia directo).</summary>
        public static bool NeedsResolving(string url)
        {
            if (!Uri.TryCreate(url, UriKind.Absolute, out var uri)) return false;
            if (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps) return false;
            string path = uri.AbsolutePath.ToLowerInvariant();
            return !DirectMediaExtensions.Any(ext => path.EndsWith(ext, StringComparison.Ordinal) || path.Contains(ext + "/", StringComparison.Ordinal));
        }

        /// <summary>Descarga yt-dlp.exe del repositorio oficial (unos 18 MB).</summary>
        public static async Task DownloadToolAsync(IProgress<string>? progress = null, CancellationToken ct = default)
        {
            Directory.CreateDirectory(ToolsDir);
            string tmp = ToolPath + ".download";

            using var http = new HttpClient { Timeout = TimeSpan.FromMinutes(5) };
            http.DefaultRequestHeaders.UserAgent.ParseAdd("PlayerTvPC/1.1");
            using var response = await http.GetAsync(DownloadUrl, HttpCompletionOption.ResponseHeadersRead, ct);
            response.EnsureSuccessStatusCode();

            long? total = response.Content.Headers.ContentLength;
            await using (var input = await response.Content.ReadAsStreamAsync(ct))
            await using (var output = File.Create(tmp))
            {
                var buffer = new byte[81920];
                long done = 0;
                int read;
                while ((read = await input.ReadAsync(buffer, ct)) > 0)
                {
                    await output.WriteAsync(buffer.AsMemory(0, read), ct);
                    done += read;
                    if (total > 0) progress?.Report($"Descargando yt-dlp... {done * 100 / total}%");
                }
            }

            File.Move(tmp, ToolPath, overwrite: true);
        }

        /// <summary>
        /// Obtiene título, canal, miniatura, duración y enlaces reproducibles.
        /// Si falla y yt-dlp tiene más de 2 días, lo actualiza (YouTube cambia a menudo) y reintenta una vez.
        /// </summary>
        public static async Task<WebVideoInfo> ResolveAsync(string url, CancellationToken ct = default)
        {
            if (!IsToolInstalled) throw new InvalidOperationException("yt-dlp no está instalado.");

            var (ok, info, error) = await RunResolveAsync(url, ct);
            if (ok) return info!;

            if (DateTime.Now - File.GetLastWriteTime(ToolPath) > TimeSpan.FromDays(2))
            {
                await RunToolAsync(new[] { "-U" }, TimeSpan.FromMinutes(2), ct);
                (ok, info, error) = await RunResolveAsync(url, ct);
                if (ok) return info!;
            }

            throw new InvalidOperationException(error);
        }

        private static async Task<(bool ok, WebVideoInfo? info, string error)> RunResolveAsync(string url, CancellationToken ct)
        {
            // Hasta 1080p sin AV1 (más ligero de decodificar); vídeo y audio por separado o un único archivo
            var args = new List<string>
            {
                "--no-playlist", "--no-warnings", "--encoding", "utf-8",
                "-f", "bv*[height<=1080][vcodec!^=av01]+ba/b[height<=1080]/b",
                "-O", "%(title)s", "-O", "%(uploader)s", "-O", "%(thumbnail)s",
                "-O", "%(duration)s", "-O", "%(is_live)s", "-O", "%(urls)s",
                url
            };

            var (exitCode, stdout, stderr) = await RunToolAsync(args, TimeSpan.FromSeconds(60), ct);
            var lines = stdout.Split('\n').Select(l => l.TrimEnd('\r')).ToList();

            if (exitCode != 0 || lines.Count < 6)
            {
                string reason = stderr.Split('\n').Select(l => l.Trim()).LastOrDefault(l => l.StartsWith("ERROR", StringComparison.OrdinalIgnoreCase))
                                ?? stderr.Trim();
                return (false, null, string.IsNullOrWhiteSpace(reason) ? "yt-dlp no pudo obtener el vídeo." : reason);
            }

            static string Clean(string s) => s == "NA" ? "" : s.Trim();
            var streams = lines.Skip(5).Where(l => l.StartsWith("http", StringComparison.OrdinalIgnoreCase)).ToList();
            if (streams.Count == 0) return (false, null, "yt-dlp no devolvió ningún enlace reproducible.");

            return (true, new WebVideoInfo
            {
                Title = Clean(lines[0]),
                Uploader = Clean(lines[1]),
                ThumbnailUrl = Clean(lines[2]),
                DurationSeconds = double.TryParse(Clean(lines[3]), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var d) ? d : 0,
                IsLive = Clean(lines[4]).Equals("True", StringComparison.OrdinalIgnoreCase),
                StreamUrls = streams
            }, "");
        }

        private static async Task<(int exitCode, string stdout, string stderr)> RunToolAsync(IEnumerable<string> args, TimeSpan timeout, CancellationToken ct)
        {
            var psi = new ProcessStartInfo
            {
                FileName = ToolPath,
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                StandardOutputEncoding = Encoding.UTF8,
                StandardErrorEncoding = Encoding.UTF8
            };
            foreach (var a in args) psi.ArgumentList.Add(a);

            using var process = Process.Start(psi) ?? throw new InvalidOperationException("No se pudo iniciar yt-dlp.");
            var stdoutTask = process.StandardOutput.ReadToEndAsync(ct);
            var stderrTask = process.StandardError.ReadToEndAsync(ct);

            using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeoutCts.CancelAfter(timeout);
            try
            {
                await process.WaitForExitAsync(timeoutCts.Token);
            }
            catch (OperationCanceledException)
            {
                try { process.Kill(entireProcessTree: true); } catch { }
                if (ct.IsCancellationRequested) throw;
                return (-1, "", "yt-dlp tardó demasiado en responder.");
            }

            return (process.ExitCode, await stdoutTask, await stderrTask);
        }
    }
}
