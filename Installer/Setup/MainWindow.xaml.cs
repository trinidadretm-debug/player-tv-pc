using System;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Input;
using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace PlayerTvSetup
{
    public partial class MainWindow : Window
    {
        private bool _isFinished = false;
        private string _targetDirectory = "";

        public MainWindow()
        {
            InitializeComponent();
            MouseDown += (s, e) => { if (e.ChangedButton == MouseButton.Left) DragMove(); };
            TxtSetupVersion.Text = $"INSTALADOR OFICIAL • VERSIÓN {ProductVersion}";

            // Ruta de instalación predeterminada en AppData\Local\Programs (estándar moderno sin UAC requerido)
            string defaultPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "PlayerTvPC");
            TxtInstallPath.Text = defaultPath;
        }

        // Sale de version.txt al compilar: el instalador y la app siempre tienen el mismo número
        private static string ProductVersion =>
            Assembly.GetExecutingAssembly().GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? "";

        private void BtnMinimize_Click(object sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;
        private void BtnClose_Click(object sender, RoutedEventArgs e) => Close();
        private void BtnCancel_Click(object sender, RoutedEventArgs e) => Close();

        private void BtnBrowse_Click(object sender, RoutedEventArgs e)
        {
            var dlg = new OpenFolderDialog
            {
                Title = "Seleccionar carpeta para instalar Player TV PC",
                InitialDirectory = Directory.Exists(TxtInstallPath.Text) ? TxtInstallPath.Text : Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData)
            };

            if (dlg.ShowDialog() == true)
            {
                TxtInstallPath.Text = EnsureAppSubfolder(dlg.FolderName);
            }
        }

        public const string AppFolderName = "PlayerTvPC";
        public const string ManifestFileName = "install_manifest.txt";

        // Instalar siempre en una carpeta propia: el desinstalador elimina su contenido,
        // por lo que nunca debe apuntar a una carpeta compartida (D:\, Escritorio, etc.)
        private static string EnsureAppSubfolder(string path)
        {
            string full = Path.GetFullPath(path.Trim()).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            if (!Path.GetFileName(full).Equals(AppFolderName, StringComparison.OrdinalIgnoreCase))
            {
                full = Path.Combine(full, AppFolderName);
            }
            return full;
        }

        private async void BtnPrimary_Click(object sender, RoutedEventArgs e)
        {
            if (_isFinished)
            {
                if (ChkLaunchApp.IsChecked == true)
                {
                    string exePath = Path.Combine(_targetDirectory, "PlayerTvPC.exe");
                    if (File.Exists(exePath))
                    {
                        Process.Start(new ProcessStartInfo
                        {
                            FileName = exePath,
                            WorkingDirectory = _targetDirectory,
                            UseShellExecute = true
                        });
                    }
                }
                Close();
                return;
            }

            try
            {
                _targetDirectory = string.IsNullOrWhiteSpace(TxtInstallPath.Text) ? "" : EnsureAppSubfolder(TxtInstallPath.Text);
            }
            catch
            {
                _targetDirectory = "";
            }
            if (string.IsNullOrWhiteSpace(_targetDirectory))
            {
                MessageBox.Show("Por favor selecciona una ruta de instalación válida.", "Player TV PC", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }
            TxtInstallPath.Text = _targetDirectory;
            string targetPrefix = _targetDirectory + Path.DirectorySeparatorChar;

            // Cambiar a vista de progreso
            PnlStepOptions.Visibility = Visibility.Collapsed;
            PnlStepProgress.Visibility = Visibility.Visible;
            BtnCancel.IsEnabled = false;
            BtnPrimary.IsEnabled = false;
            BtnClose.IsEnabled = false;

            bool makeDesktopShortcut = ChkDesktopShortcut.IsChecked == true;
            bool makeStartMenuShortcut = ChkStartMenuShortcut.IsChecked == true;

            bool installSucceeded = false;
            long installedBytes = 0;

            await Task.Run(() =>
            {
                try
                {
                    // 1. Cerrar cualquier instancia previa de PlayerTvPC rápidamente
                    try
                    {
                        foreach (var p in Process.GetProcessesByName("PlayerTvPC"))
                        {
                            try
                            {
                                p.Kill(entireProcessTree: true);
                                p.WaitForExit(3000);
                            }
                            catch { }
                        }
                        System.Threading.Thread.Sleep(300);
                    }
                    catch { }

                    // 2. Crear carpeta destino
                    Directory.CreateDirectory(_targetDirectory);

                    // Lo que instaló la versión anterior, para retirar después lo que ya no se usa
                    string manifestPath = Path.Combine(_targetDirectory, ManifestFileName);
                    string[] previousFiles = File.Exists(manifestPath) ? File.ReadAllLines(manifestPath) : Array.Empty<string>();

                    // 3. Extraer payload embebido con buffer de alta velocidad
                    var asm = Assembly.GetExecutingAssembly();
                    string? resName = asm.GetManifestResourceNames()
                        .FirstOrDefault(n => n.EndsWith("pkg_payload.zip", StringComparison.OrdinalIgnoreCase) || n.EndsWith("payload.zip", StringComparison.OrdinalIgnoreCase) || n.EndsWith("app_payload.zip", StringComparison.OrdinalIgnoreCase));
                    if (resName == null)
                    {
                        throw new FileNotFoundException("No se encontró el paquete de instalación embebido.");
                    }

                    using (var resStream = asm.GetManifestResourceStream(resName))
                    {
                        if (resStream == null) throw new InvalidOperationException("No se pudo leer el flujo del paquete.");
                        using var bufferedStream = new BufferedStream(resStream, 2 * 1024 * 1024);
                        using var archive = new ZipArchive(bufferedStream, ZipArchiveMode.Read);

                        int totalEntries = archive.Entries.Count;
                        int currentEntry = 0;
                        int lastPct = -1;
                        var createdDirs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                        var installedFiles = new List<string>();
                        var failedFiles = new List<string>();

                        foreach (var entry in archive.Entries)
                        {
                            currentEntry++;
                            string rel = entry.FullName.Replace('/', Path.DirectorySeparatorChar).Replace('\\', Path.DirectorySeparatorChar);
                            string destinationPath = Path.GetFullPath(Path.Combine(_targetDirectory, rel));

                            // Asegurar que no escape del directorio objetivo
                            if (!destinationPath.StartsWith(targetPrefix, StringComparison.OrdinalIgnoreCase))
                                continue;

                            if (entry.FullName.EndsWith("/") || entry.FullName.EndsWith("\\"))
                            {
                                if (createdDirs.Add(destinationPath)) Directory.CreateDirectory(destinationPath);
                                continue;
                            }

                            string? parentDir = Path.GetDirectoryName(destinationPath);
                            if (!string.IsNullOrEmpty(parentDir) && createdDirs.Add(parentDir))
                            {
                                Directory.CreateDirectory(parentDir);
                            }

                            // Actualizar interfaz únicamente cuando cambia el porcentaje (máximo 85 actualizaciones en total)
                            int pct = (int)((currentEntry * 85.0) / totalEntries);
                            if (pct != lastPct)
                            {
                                lastPct = pct;
                                string entryName = entry.Name;
                                Dispatcher.BeginInvoke(new Action(() =>
                                {
                                    PrgBar.Value = pct;
                                    TxtPercent.Text = $"{pct}%";
                                    TxtFileName.Text = entryName;
                                }));
                            }

                            // Extracción directa con reintentos para evitar bloqueos por antivirus o procesos
                            bool extracted = false;
                            for (int attempt = 0; attempt < 5 && !extracted; attempt++)
                            {
                                try
                                {
                                    entry.ExtractToFile(destinationPath, overwrite: true);
                                    extracted = true;
                                }
                                catch
                                {
                                    if (attempt < 4)
                                    {
                                        System.Threading.Thread.Sleep(100);
                                        try
                                        {
                                            if (File.Exists(destinationPath))
                                            {
                                                File.SetAttributes(destinationPath, FileAttributes.Normal);
                                                File.Delete(destinationPath);
                                            }
                                        }
                                        catch { }
                                    }
                                    else
                                    {
                                        try
                                        {
                                            using var entryStream = entry.Open();
                                            using var outStream = new FileStream(destinationPath, FileMode.Create, FileAccess.Write, FileShare.ReadWrite);
                                            entryStream.CopyTo(outStream);
                                            extracted = true;
                                        }
                                        catch { }
                                    }
                                }
                            }

                            if (extracted) installedFiles.Add(destinationPath.Substring(targetPrefix.Length));
                            else failedFiles.Add(rel);
                        }

                        // Manifiesto con los archivos instalados: el desinstalador solo elimina lo que aparece aquí
                        installedFiles.Add(ManifestFileName);
                        var current = new HashSet<string>(installedFiles.Concat(failedFiles), StringComparer.OrdinalIgnoreCase);
                        foreach (var old in previousFiles.Select(f => f.Trim()).Where(f => f.Length > 0 && !current.Contains(f)))
                        {
                            string oldPath = Path.GetFullPath(Path.Combine(_targetDirectory, old));
                            if (!oldPath.StartsWith(targetPrefix, StringComparison.OrdinalIgnoreCase) || !File.Exists(oldPath)) continue;
                            try { File.Delete(oldPath); }
                            catch { installedFiles.Add(old); } // sigue en uso: que lo quite el desinstalador
                        }
                        File.WriteAllLines(manifestPath, installedFiles);
                        installedBytes = installedFiles.Select(f => new FileInfo(Path.Combine(_targetDirectory, f))).Where(f => f.Exists).Sum(f => f.Length);

                        if (failedFiles.Count > 0)
                        {
                            throw new IOException($"No se pudieron extraer {failedFiles.Count} archivo(s), por ejemplo:\n" +
                                string.Join("\n", failedFiles.Take(5)) +
                                "\n\nCierra Player TV PC y revisa el antivirus antes de reintentar.");
                        }
                    }

                    // 4. Crear Accesos Directos (85% -> 95%)
                    Dispatcher.Invoke(() =>
                    {
                        PrgBar.Value = 90;
                        TxtPercent.Text = "90%";
                        TxtFileName.Text = "Configurando accesos directos...";
                    });

                    string mainExe = Path.Combine(_targetDirectory, "PlayerTvPC.exe");
                    string uninstallExe = Path.Combine(_targetDirectory, "Uninstall.exe");
                    string iconFile = Path.Combine(_targetDirectory, "Assets", "app_icon.ico");
                    if (!File.Exists(iconFile)) iconFile = mainExe;

                    try
                    {
                        if (makeDesktopShortcut)
                        {
                            string desktopLnk = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), "Player TV PC.lnk");
                            CreateShortcut(desktopLnk, mainExe, iconFile, "Reproductor Multimedia Player TV PC");
                        }

                        if (makeStartMenuShortcut)
                        {
                            string startMenuFolder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs), "Player TV PC");
                            Directory.CreateDirectory(startMenuFolder);

                            CreateShortcut(Path.Combine(startMenuFolder, "Player TV PC.lnk"), mainExe, iconFile, "Reproductor Multimedia Player TV PC");
                            if (File.Exists(uninstallExe))
                            {
                                CreateShortcut(Path.Combine(startMenuFolder, "Desinstalar Player TV PC.lnk"), uninstallExe, uninstallExe, "Desinstalar Player TV PC");
                            }
                        }
                    }
                    catch { }

                    // 5. Registrar en Panel de Control / Configuración de Windows (95% -> 100%)
                    Dispatcher.Invoke(() =>
                    {
                        PrgBar.Value = 98;
                        TxtPercent.Text = "98%";
                        TxtFileName.Text = "Registrando en Windows...";
                    });

                    try
                    {
                        using var uninstKey = Registry.CurrentUser.CreateSubKey(@"Software\Microsoft\Windows\CurrentVersion\Uninstall\PlayerTvPC");
                        if (uninstKey != null)
                        {
                            uninstKey.SetValue("DisplayName", "Player TV PC");
                            uninstKey.SetValue("DisplayVersion", ProductVersion);
                            uninstKey.SetValue("Publisher", "Player TV");
                            uninstKey.SetValue("DisplayIcon", iconFile);
                            uninstKey.SetValue("InstallLocation", _targetDirectory);
                            uninstKey.SetValue("UninstallString", $"\"{uninstallExe}\"");
                            // El desinstalador siempre muestra su ventana: no se anuncia como silencioso
                            uninstKey.DeleteValue("QuietUninstallString", throwOnMissingValue: false);
                            uninstKey.SetValue("EstimatedSize", (int)(installedBytes / 1024), RegistryValueKind.DWord);
                            uninstKey.SetValue("NoModify", 1, RegistryValueKind.DWord);
                            uninstKey.SetValue("NoRepair", 1, RegistryValueKind.DWord);
                        }
                    }
                    catch { }

                    Dispatcher.Invoke(() =>
                    {
                        PrgBar.Value = 100;
                        TxtPercent.Text = "100%";
                    });

                    installSucceeded = true;
                }
                catch (Exception ex)
                {
                    Dispatcher.Invoke(() =>
                    {
                        MessageBox.Show($"Ocurrió un error durante la instalación:\n{ex.Message}", "Error de Instalación", MessageBoxButton.OK, MessageBoxImage.Error);
                    });
                }
            });

            if (!installSucceeded)
            {
                PnlStepProgress.Visibility = Visibility.Collapsed;
                PnlStepOptions.Visibility = Visibility.Visible;
                BtnCancel.IsEnabled = true;
                BtnPrimary.IsEnabled = true;
                BtnPrimary.Content = "Reintentar Instalación";
                BtnClose.IsEnabled = true;
                return;
            }

            // Cambiar a vista de finalización
            PnlStepProgress.Visibility = Visibility.Collapsed;
            PnlStepFinished.Visibility = Visibility.Visible;

            BtnCancel.Visibility = Visibility.Collapsed;
            BtnClose.IsEnabled = true;
            BtnPrimary.IsEnabled = true;
            BtnPrimary.Content = "Finalizar";
            _isFinished = true;
        }

        [DllImport("shell32.dll", CharSet = CharSet.Auto, SetLastError = true)]
        private static extern void SHChangeNotify(int wEventId, int uFlags, IntPtr dwItem1, IntPtr dwItem2);

        private void CreateShortcut(string shortcutPath, string targetPath, string iconPath, string description)
        {
            try
            {
                if (File.Exists(shortcutPath))
                {
                    try { File.Delete(shortcutPath); } catch { }
                }

                Type? shellType = Type.GetTypeFromProgID("WScript.Shell");
                if (shellType != null)
                {
                    dynamic shell = Activator.CreateInstance(shellType)!;
                    dynamic shortcut = shell.CreateShortcut(shortcutPath);
                    shortcut.TargetPath = targetPath;
                    shortcut.WorkingDirectory = Path.GetDirectoryName(targetPath);
                    shortcut.WindowStyle = 1;
                    shortcut.Description = description;
                    if (!string.IsNullOrEmpty(iconPath) && File.Exists(iconPath))
                    {
                        shortcut.IconLocation = $"{iconPath},0";
                    }
                    shortcut.Save();
                }

                // Notificar al shell de Windows (SHCNE_ASSOCCHANGED = 0x08000000, SHCNF_FLUSH = 0x1000) para refrescar el icono
                SHChangeNotify(0x08000000, 0x1000, IntPtr.Zero, IntPtr.Zero);
            }
            catch { }
        }
    }
}
