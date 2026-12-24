using System;
using System.IO;
using System.Windows;
using System.Windows.Threading;

namespace PlayerTvPC
{
    public partial class App : Application
    {
        [System.Runtime.InteropServices.DllImport("kernel32.dll")]
        private static extern bool AttachConsole(int dwProcessId);

        public const string CaptureFrameArgument = "--capture-frame";

        /// <summary>Versión de la app (sale de version.txt al compilar), para mostrarla junto al título.</summary>
        public static string VersionLabel { get; } = "  v" +(System.Reflection.Assembly.GetExecutingAssembly()
            .GetCustomAttributes(typeof(System.Reflection.AssemblyInformationalVersionAttribute), false)
            .OfType<System.Reflection.AssemblyInformationalVersionAttribute>().FirstOrDefault()?.InformationalVersion ?? "");

        protected override void OnStartup(StartupEventArgs e)
        {
            if (e.Args.Length > 0 && (e.Args[0] == "--run-tests" || e.Args[0] == "/test" || e.Args[0] == "-test"))
            {
                AttachConsole(-1);
                try
                {
                    var writer = new StreamWriter(Console.OpenStandardOutput()) { AutoFlush = true };
                    Console.SetOut(writer);
                    Console.SetError(writer);
                }
                catch { }

                // Las pruebas nunca tocan las listas ni los favoritos reales
                PlayerTvPC.Services.Common.AppPaths.DataDir = Path.Combine(Path.GetTempPath(), "PlayerTvPC_Tests_Data_" + Environment.ProcessId);
                System.Threading.SynchronizationContext.SetSynchronizationContext(null);
                int failed = Task.Run(async () => await PlayerTvPC.Tests.UnitTestRunner.RunAllTestsAsync()).GetAwaiter().GetResult();
                Environment.Exit(failed == 0 ? 0 : 1);
                return;
            }

            bool isCaptureProcess = e.Args.Length > 0 && e.Args[0] == CaptureFrameArgument;
            if (!isCaptureProcess) LogInfo("Startup", $"Player TV PC{VersionLabel}");
            try
            {
                var vlcDir = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "libvlc", Environment.Is64BitProcess ? "win-x64" : "win-x86");
                if (Directory.Exists(vlcDir))
                {
                    LibVLCSharp.Shared.Core.Initialize(vlcDir);
                }
                else
                {
                    LibVLCSharp.Shared.Core.Initialize();
                }

            }
            catch (Exception ex)
            {
                LogCrash("Core.Initialize", ex);
            }

            // Proceso auxiliar de miniaturas: captura un fotograma y termina, sin abrir ventana
            if (e.Args.Length == 4 && e.Args[0] == CaptureFrameArgument && int.TryParse(e.Args[2], out int captureSeconds))
            {
                int code = 1;
                try
                {
                    code = PlayerTvPC.Services.VideoThumbnailService.CaptureFrameToFile(e.Args[1], captureSeconds, e.Args[3]);
                }
                catch (Exception ex)
                {
                    LogCrash("CaptureFrame", ex);
                }
                Environment.Exit(code);
                return;
            }

            AppDomain.CurrentDomain.UnhandledException += (s, args) =>
            {
                LogCrash("AppDomain.UnhandledException", args.ExceptionObject as Exception);
            };

            DispatcherUnhandledException += (s, args) =>
            {
                LogCrash("DispatcherUnhandledException", args.Exception);
                args.Handled = true; // Evitar que la app se cierre
            };

            TaskScheduler.UnobservedTaskException += (s, args) =>
            {
                LogCrash("TaskScheduler.UnobservedTaskException", args.Exception);
                args.SetObserved();
            };

            base.OnStartup(e);
        }

        protected override void OnExit(ExitEventArgs e)
        {
            try
            {
                Environment.Exit(0);
            }
            catch { }
            base.OnExit(e);
        }

        private static readonly string _logPath = InitLogPath();

        private static string InitLogPath()
        {
            try
            {
                string localApp = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "PlayerTvPC");
                if (!Directory.Exists(localApp)) Directory.CreateDirectory(localApp);
                return Path.Combine(localApp, "crash.log");
            }
            catch
            {
                return Path.Combine(Path.GetTempPath(), "PlayerTvPC_crash.log");
            }
        }

        public static void LogInfo(string source, string message)
        {
            // Filtrar eventos de buffering de alta frecuencia que saturan I/O y bloquean hilos de VLC
            if (source.Contains("Buffering", StringComparison.Ordinal)) return;

            var msg = $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss.fff}] [{source}] {message}";
            _ = Task.Run(() => AppendLog(msg + Environment.NewLine));
        }

        public static void LogCrash(string source, Exception? ex)
        {
            var msg = $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss.fff}] [{source}]\n{ex?.ToString()}";
            AppendLog(msg + "\n----------------------------------------\n");
        }

        private const long MaxLogBytes = 1024 * 1024;
        private static readonly object _logLock = new();

        // Un solo escritor a la vez (si no, se perdían líneas) y con tope: al pasar de 1 MB queda como crash.old.log
        private static void AppendLog(string text)
        {
            try
            {
                lock (_logLock)
                {
                    var info = new FileInfo(_logPath);
                    if (info.Exists && info.Length > MaxLogBytes)
                    {
                        File.Move(_logPath, Path.ChangeExtension(_logPath, ".old.log"), true);
                    }
                    File.AppendAllText(_logPath, text);
                }
            }
            catch { }
        }

    }
}
