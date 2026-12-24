using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Input;
using Microsoft.Win32;

namespace PlayerTvUninstall
{
    public partial class MainWindow : Window
    {
        private bool _isCompleted = false;

        public MainWindow()
        {
            InitializeComponent();
            MouseDown += (s, e) => { if (e.ChangedButton == MouseButton.Left) DragMove(); };
        }

        private void BtnClose_Click(object sender, RoutedEventArgs e) => Close();
        private void BtnCancel_Click(object sender, RoutedEventArgs e) => Close();

        private async void BtnAction_Click(object sender, RoutedEventArgs e)
        {
            if (_isCompleted)
            {
                Close();
                return;
            }

            PnlConfirm.Visibility = Visibility.Collapsed;
            PnlProgress.Visibility = Visibility.Visible;
            BtnCancel.Visibility = Visibility.Collapsed;
            BtnAction.IsEnabled = false;

            bool clearUserData = ChkClearUserData.IsChecked == true;
            string installDir = AppDomain.CurrentDomain.BaseDirectory.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            var pendingFiles = new List<string>();
            var pendingDirs = new List<string>();
            bool keptInstallDir = false;

            await Task.Run(() =>
            {
                try
                {
                    // 1. Cerrar procesos activos de PlayerTvPC
                    foreach (var proc in Process.GetProcessesByName("PlayerTvPC"))
                    {
                        try { proc.Kill(); proc.WaitForExit(3000); } catch { }
                    }

                    // 2. Eliminar acceso directo del Escritorio
                    string desktopLnk = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), "Player TV PC.lnk");
                    if (File.Exists(desktopLnk))
                    {
                        try { File.Delete(desktopLnk); } catch { }
                    }

                    // 3. Eliminar acceso directo del Menú Inicio
                    string startMenuDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs), "Player TV PC");
                    if (Directory.Exists(startMenuDir))
                    {
                        try { Directory.Delete(startMenuDir, true); } catch { }
                    }
                    string oldStartMenuDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.StartMenu), "Programs", "Player TV PC");
                    if (Directory.Exists(oldStartMenuDir))
                    {
                        try { Directory.Delete(oldStartMenuDir, true); } catch { }
                    }

                    // 4. Eliminar entrada en el Registro de Windows (Desinstalador)
                    try
                    {
                        using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Uninstall", true);
                        key?.DeleteSubKeyTree("PlayerTvPC", false);
                    }
                    catch { }

                    // 5. Opcional: Eliminar datos de usuario (LocalAppData y la caché de música en Roaming)
                    if (clearUserData)
                    {
                        foreach (var folder in new[] { Environment.SpecialFolder.LocalApplicationData, Environment.SpecialFolder.ApplicationData })
                        {
                            string appDataDir = Path.Combine(Environment.GetFolderPath(folder), "PlayerTvPC");
                            if (Directory.Exists(appDataDir))
                            {
                                try { Directory.Delete(appDataDir, true); } catch { }
                            }
                        }
                    }

                    // 6. Eliminar archivos de la aplicación (solo los registrados por el instalador)
                    keptInstallDir = !RemoveInstalledFiles(installDir, pendingFiles, pendingDirs);
                }
                catch { }
            });

            PnlProgress.Visibility = Visibility.Collapsed;
            PnlComplete.Visibility = Visibility.Visible;
            BtnAction.Content = "Finalizar";
            BtnAction.Background = System.Windows.Media.Brushes.DimGray;
            BtnAction.IsEnabled = true;
            _isCompleted = true;

            if (keptInstallDir)
            {
                MessageBox.Show($"No se encontró el registro de archivos instalados, así que la carpeta\n{installDir}\nno se ha eliminado para no borrar archivos ajenos.\n\nPuedes eliminarla manualmente si solo contiene Player TV PC.",
                    "Desinstalar Player TV PC", MessageBoxButton.OK, MessageBoxImage.Information);
            }

            // Programar la eliminación de los archivos bloqueados (el propio desinstalador) al cerrar.
            // "del" borra solo archivos concretos y "rd" sin /s solo quita carpetas vacías.
            Closing += (s, e) =>
            {
                if (pendingFiles.Count == 0 && pendingDirs.Count == 0) return;
                try
                {
                    // En un archivo: con todas las DLL en uso, la orden no cabe en una sola línea de cmd
                    var cmd = new StringBuilder("@echo off\r\nchcp 65001 > NUL\r\ntimeout /t 2 /nobreak > NUL\r\n");
                    foreach (var f in pendingFiles) cmd.Append($"del /f /q \"{f.Replace("%", "%%")}\"\r\n");
                    foreach (var d in pendingDirs.Distinct().OrderByDescending(d => d.Length)) cmd.Append($"rd \"{d.Replace("%", "%%")}\"\r\n");
                    cmd.Append("(goto) 2>nul & del \"%~f0\"\r\n");
                    string script = Path.Combine(Path.GetTempPath(), $"PlayerTvPC_Uninstall_{Guid.NewGuid():N}.cmd");
                    File.WriteAllText(script, cmd.ToString(), new UTF8Encoding(false));

                    Process.Start(new ProcessStartInfo
                    {
                        FileName = "cmd.exe",
                        Arguments = $"/c \"{script}\"",
                        WorkingDirectory = Path.GetTempPath(),
                        CreateNoWindow = true,
                        UseShellExecute = false,
                        WindowStyle = ProcessWindowStyle.Hidden
                    });
                }
                catch { }
            };
        }

        private const string AppFolderName = "PlayerTvPC";
        private const string ManifestFileName = "install_manifest.txt";

        /// <summary>
        /// Elimina los archivos listados en el manifiesto del instalador y las carpetas que queden vacías.
        /// Lo que no se puede borrar ahora (archivos en uso) se añade a las listas pendientes.
        /// Devuelve false si no hay manifiesto y la carpeta no es claramente propia.
        /// </summary>
        private static bool RemoveInstalledFiles(string installDir, List<string> pendingFiles, List<string> pendingDirs)
        {
            string prefix = installDir + Path.DirectorySeparatorChar;
            string manifestPath = Path.Combine(installDir, ManifestFileName);
            var files = new List<string>();

            if (File.Exists(manifestPath))
            {
                foreach (var line in File.ReadAllLines(manifestPath))
                {
                    if (string.IsNullOrWhiteSpace(line)) continue;
                    string full = Path.GetFullPath(Path.Combine(installDir, line.Trim()));
                    if (full.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) files.Add(full);
                }
            }
            else if (Path.GetFileName(installDir).Equals(AppFolderName, StringComparison.OrdinalIgnoreCase)
                     && File.Exists(Path.Combine(installDir, "PlayerTvPC.exe")))
            {
                // Instalaciones antiguas sin manifiesto: solo si es la carpeta dedicada de la app
                files.AddRange(Directory.EnumerateFiles(installDir, "*", SearchOption.AllDirectories));
            }
            else
            {
                return false;
            }

            var dirs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var file in files)
            {
                for (string? dir = Path.GetDirectoryName(file);
                     dir != null && dir.StartsWith(prefix, StringComparison.OrdinalIgnoreCase);
                     dir = Path.GetDirectoryName(dir))
                {
                    dirs.Add(dir);
                }

                try
                {
                    if (File.Exists(file))
                    {
                        File.SetAttributes(file, FileAttributes.Normal);
                        File.Delete(file);
                    }
                }
                catch
                {
                    pendingFiles.Add(file);
                }
            }

            // Carpetas más profundas primero; solo se eliminan si quedaron vacías
            foreach (var dir in dirs.OrderByDescending(d => d.Length))
            {
                try
                {
                    if (Directory.Exists(dir) && !Directory.EnumerateFileSystemEntries(dir).Any())
                        Directory.Delete(dir);
                    else if (Directory.Exists(dir))
                        pendingDirs.Add(dir);
                }
                catch { pendingDirs.Add(dir); }
            }
            pendingDirs.Add(installDir);
            return true;
        }
    }
}
