using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Text;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using LinhKienPCGiaSi.WindowsInstaller.App.Services;
using LinhKienPCGiaSi.WindowsInstaller.Core.Models;
using LinhKienPCGiaSi.WindowsInstaller.Core.Services;
using Microsoft.Extensions.Logging;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.Win32;
using Windows.UI;

namespace LinhKienPCGiaSi.WindowsInstaller.App.ViewModels;

public sealed partial class StandaloneAppItem : ObservableObject
{
    private readonly Action _onSelectionChanged;

    public StandaloneAppItem(BasicAppDefinition def, Action onSelectionChanged)
    {
        _onSelectionChanged = onSelectionChanged;
        WingetId = def.WingetId;
        DisplayName = def.DisplayName;
        Category = def.Category;
        DefaultSelected = def.DefaultSelected;
        IconGlyph = def.IconGlyph;
        IconBrush = ParseHexBrush(def.IconColorHex);
    }

    public string WingetId { get; }
    public string DisplayName { get; }
    public string Category { get; }
    public bool DefaultSelected { get; }
    public string IconGlyph { get; }
    public SolidColorBrush IconBrush { get; }

    internal static SolidColorBrush ParseHexBrush(string hex)
    {
        var clean = hex.TrimStart('#');
        if (clean.Length == 6 &&
            byte.TryParse(clean[0..2], System.Globalization.NumberStyles.HexNumber, null, out var r) &&
            byte.TryParse(clean[2..4], System.Globalization.NumberStyles.HexNumber, null, out var g) &&
            byte.TryParse(clean[4..6], System.Globalization.NumberStyles.HexNumber, null, out var b))
        {
            return new SolidColorBrush(Color.FromArgb(255, r, g, b));
        }

        return new SolidColorBrush(Color.FromArgb(255, 37, 99, 235));
    }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanSelect))]
    [NotifyPropertyChangedFor(nameof(CardOpacity))]
    [NotifyPropertyChangedFor(nameof(InstalledBadgeVisibility))]
    public partial bool IsAlreadyInstalled { get; set; }

    public bool CanSelect => !IsAlreadyInstalled;

    public double CardOpacity => IsAlreadyInstalled ? 0.55 : 1.0;

    public Visibility InstalledBadgeVisibility =>
        IsAlreadyInstalled ? Visibility.Visible : Visibility.Collapsed;

    [ObservableProperty]
    public partial bool IsSelected { get; set; }

    partial void OnIsSelectedChanged(bool value) => _onSelectionChanged();
}

public sealed partial class AppInstallerViewModel : ObservableObject
{
    private readonly IUiDispatcher _dispatcher;
    private readonly ICompletionNotificationService _completion;
    private readonly ILogger<AppInstallerViewModel> _logger;
    private bool _hasScannedOnce;

    public AppInstallerViewModel(
        IUiDispatcher dispatcher,
        ICompletionNotificationService completion,
        ILogger<AppInstallerViewModel> logger)
    {
        _dispatcher = dispatcher;
        _completion = completion;
        _logger = logger;

        foreach (var def in BasicAppCatalog.DefaultApps)
        {
            Apps.Add(new StandaloneAppItem(def, NotifySelectionChanged));
        }

        OfficeEditions = new OfficeEditionOption[]
        {
            new("O365ProPlusRetail", "Microsoft 365 Apps for Enterprise"),
            new("ProPlus2024Volume", "Office LTSC Professional Plus 2024"),
            new("ProPlus2021Volume", "Office LTSC Professional Plus 2021"),
            new("ProPlus2019Volume", "Office Professional Plus 2019"),
            new("ProPlusVolume", "Office Professional Plus 2016"),
        };
        SelectedOfficeEdition = OfficeEditions[2];

        OfficeApps =
        [
            new("Word", "Word", true),
            new("Excel", "Excel", true),
            new("PowerPoint", "PowerPoint", true),
            new("Outlook", "Outlook", false),
            new("Access", "Access", false),
            new("Publisher", "Publisher", false),
            new("OneNote", "OneNote", false),
            new("Teams", "Teams", false),
            new("OneDrive", "OneDrive", false),
        ];
    }

    public ObservableCollection<StandaloneAppItem> Apps { get; } = [];
    public IReadOnlyList<OfficeEditionOption> OfficeEditions { get; }
    public ObservableCollection<SelectableOfficeAppItem> OfficeApps { get; }

    [ObservableProperty]
    public partial OfficeEditionOption? SelectedOfficeEdition { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(OfficeOptionsVisibility))]
    [NotifyPropertyChangedFor(nameof(CanInstall))]
    public partial bool InstallOffice { get; set; }

    public Visibility OfficeOptionsVisibility => InstallOffice ? Visibility.Visible : Visibility.Collapsed;

    [ObservableProperty]
    public partial bool IsOfficeAlreadyInstalled { get; set; }

    public Visibility OfficeInstalledBadgeVisibility =>
        IsOfficeAlreadyInstalled ? Visibility.Visible : Visibility.Collapsed;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanInstall))]
    public partial bool EnableNetFx3 { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(NetFx3InstalledBadgeVisibility))]
    [NotifyPropertyChangedFor(nameof(CanSelectNetFx3))]
    [NotifyPropertyChangedFor(nameof(NetFx3Opacity))]
    public partial bool IsNetFx3AlreadyInstalled { get; set; }

    public bool CanSelectNetFx3 => !IsNetFx3AlreadyInstalled;
    public Visibility NetFx3InstalledBadgeVisibility => IsNetFx3AlreadyInstalled ? Visibility.Visible : Visibility.Collapsed;
    public double NetFx3Opacity => IsNetFx3AlreadyInstalled ? 0.65 : 1.0;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsNotBusy))]
    [NotifyPropertyChangedFor(nameof(BusyDimOpacity))]
    [NotifyPropertyChangedFor(nameof(CanInstall))]
    [NotifyPropertyChangedFor(nameof(ProgressVisibility))]
    public partial bool IsInstalling { get; set; }

    public bool IsNotBusy => !IsInstalling;
    public double BusyDimOpacity => IsInstalling ? 0.55 : 1.0;

    public Visibility ProgressVisibility => IsInstalling ? Visibility.Visible : Visibility.Collapsed;

    [ObservableProperty]
    public partial string StatusText { get; set; } = "Chọn các ứng dụng cần cài đặt bổ sung cho máy này.";

    [ObservableProperty]
    public partial string SelectedCountText { get; set; } = "0 ứng dụng được chọn";

    [ObservableProperty]
    public partial bool IsNotificationOpen { get; set; }

    [ObservableProperty]
    public partial string NotificationTitle { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string NotificationMessage { get; set; } = string.Empty;

    [ObservableProperty]
    public partial InfoBarSeverity NotificationSeverity { get; set; } = InfoBarSeverity.Success;

    public bool CanInstall =>
        !IsInstalling && (Apps.Any(a => a.IsSelected && !a.IsAlreadyInstalled) || InstallOffice || (EnableNetFx3 && !IsNetFx3AlreadyInstalled));

    private void NotifySelectionChanged()
    {
        var count = Apps.Count(a => a.IsSelected && !a.IsAlreadyInstalled);
        SelectedCountText = InstallOffice
            ? $"{count} ứng dụng + Office được chọn"
            : $"{count} ứng dụng được chọn";
        OnPropertyChanged(nameof(CanInstall));
    }

    partial void OnInstallOfficeChanged(bool value) => NotifySelectionChanged();

    public async Task EnsureScannedAsync()
    {
        if (_hasScannedOnce || IsInstalling)
        {
            return;
        }

        await ScanInstalledAppsCoreAsync();
    }

    [RelayCommand]
    public async Task ScanInstalledAppsAsync()
    {
        if (IsInstalling)
        {
            return;
        }

        await ScanInstalledAppsCoreAsync();
    }

    private async Task ScanInstalledAppsCoreAsync()
    {
        _hasScannedOnce = true;

        StatusText = "Đang quét các ứng dụng đã cài sẵn trên máy...";
        var (installedIds, officeInstalled, netFx3Installed) = await Task.Run(DetectInstalledApps);

        foreach (var app in Apps)
        {
            var installed = installedIds.Contains(app.WingetId);
            app.IsAlreadyInstalled = installed;
            app.IsSelected = !installed && app.DefaultSelected;
        }

        IsOfficeAlreadyInstalled = officeInstalled;
        OnPropertyChanged(nameof(OfficeInstalledBadgeVisibility));
        if (officeInstalled)
        {
            InstallOffice = false;
        }

        IsNetFx3AlreadyInstalled = netFx3Installed;
        if (netFx3Installed)
        {
            EnableNetFx3 = false;
        }

        NotifySelectionChanged();
        var alreadyCount = Apps.Count(a => a.IsAlreadyInstalled);
        StatusText = $"Đã quét xong: phát hiện {alreadyCount}/{Apps.Count} ứng dụng đã cài sẵn trên máy.";
    }

    [RelayCommand]
    private async Task InstallSelectedAsync()
    {
        if (!CanInstall)
        {
            return;
        }

        var selectedIds = Apps.Where(a => a.IsSelected && !a.IsAlreadyInstalled).Select(a => a.WingetId).ToList();
        var installOffice = InstallOffice;
        var enableNetFx3 = EnableNetFx3 && !IsNetFx3AlreadyInstalled;
        var officeEdition = SelectedOfficeEdition?.ProductId ?? "ProPlus2021Volume";
        var excludedOffice = OfficeApps.Where(o => !o.IsIncluded).Select(o => o.AppId).ToList();

        IsInstalling = true;
        IsNotificationOpen = false;

        try
        {
            var result = await Task.Run(() => RunInstallAsync(selectedIds, installOffice, enableNetFx3, officeEdition, excludedOffice));
            await ScanInstalledAppsCoreAsync();

            NotificationTitle = result.Errors == 0 ? "Cài đặt hoàn tất" : "Cài đặt hoàn tất (có cảnh báo)";
            NotificationMessage = result.Summary;
            NotificationSeverity = result.Errors == 0 ? InfoBarSeverity.Success : InfoBarSeverity.Warning;
            IsNotificationOpen = true;
            StatusText = result.Summary;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Cài đặt ứng dụng cơ bản gặp lỗi.");
            NotificationTitle = "Lỗi cài đặt";
            NotificationMessage = ex.Message;
            NotificationSeverity = InfoBarSeverity.Error;
            IsNotificationOpen = true;
            StatusText = $"Lỗi: {ex.Message}";
        }
        finally
        {
            IsInstalling = false;
        }

        if (IsNotificationOpen)
        {
            await _completion.ShowCompletionAsync(NotificationTitle, NotificationMessage, NotificationSeverity);
        }
    }

    private async Task<(int Errors, string Summary)> RunInstallAsync(
        List<string> wingetIds,
        bool installOffice,
        bool enableNetFx3,
        string officeProductId,
        List<string> excludedOfficeApps)
    {
        var wingetExe = await ResolveOrBootstrapWingetAsync();
        if (string.IsNullOrEmpty(wingetExe))
        {
            throw new InvalidOperationException("Không tìm thấy hoặc không thể tải winget (App Installer). Kiểm tra kết nối mạng.");
        }

        Post($"Đang cập nhật nguồn winget...");
        await RunProcessAsync(wingetExe, ["source", "update", "--disable-interactivity"]);

        var successCount = 0;
        var errorCount = 0;
        var viLocaleApps = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "VNGCorp.Zalo",
            "DucFabulous.UltraViewer",
            "TeamViewer.TeamViewer",
        };

        foreach (var id in wingetIds)
        {
            Post($"Đang cài đặt: {id}...");
            int exit;
            if (string.Equals(id, "UniKey.UniKey", StringComparison.OrdinalIgnoreCase))
            {
                var dir = @"C:\BoGoTiengViet\UniKey";
                Directory.CreateDirectory(dir);
                exit = await RunProcessAsync(wingetExe, ["install", "--id", id, "--exact", "--source", "winget", "--silent", "--location", dir, "--accept-package-agreements", "--accept-source-agreements"]);
                if (exit != 0)
                {
                    exit = await RunProcessAsync(wingetExe, ["install", "--id", id, "--exact", "--source", "winget", "--silent", "--accept-package-agreements", "--accept-source-agreements"]);
                }

                if (ConfigureImeApp("UniKey", dir, "UniKey*.exe"))
                {
                    exit = 0;
                }
            }
            else if (string.Equals(id, "lamquangminh.EVKey", StringComparison.OrdinalIgnoreCase))
            {
                var dir = @"C:\BoGoTiengViet\EVKey";
                Directory.CreateDirectory(dir);
                var arch = System.Runtime.InteropServices.RuntimeInformation.OSArchitecture;
                var evSubDir = arch switch
                {
                    System.Runtime.InteropServices.Architecture.Arm64 => Path.Combine(dir, "arm64"),
                    System.Runtime.InteropServices.Architecture.X64 => Path.Combine(dir, "x64"),
                    _ => Path.Combine(dir, "x86"),
                };
                var evPattern = arch == System.Runtime.InteropServices.Architecture.X86 ? "EVKey32.exe" : "EVKey*.exe";
                exit = await DownloadAndExtractEvKeyAsync(dir);
                var searchDir = Directory.Exists(evSubDir) ? evSubDir : dir;
                if (ConfigureImeApp("EVKey", searchDir, evPattern))
                {
                    exit = 0;
                }
            }
            else if (viLocaleApps.Contains(id))
            {
                exit = await RunProcessAsync(wingetExe, ["install", "--id", id, "--exact", "--source", "winget", "--silent", "--locale", "vi-VN", "--accept-package-agreements", "--accept-source-agreements"]);
                if (exit != 0)
                {
                    exit = await RunProcessAsync(wingetExe, ["install", "--id", id, "--exact", "--source", "winget", "--silent", "--accept-package-agreements", "--accept-source-agreements"]);
                }
            }
            else
            {
                exit = await RunProcessAsync(wingetExe, ["install", "--id", id, "--exact", "--source", "winget", "--silent", "--accept-package-agreements", "--accept-source-agreements"]);
            }

            if (string.Equals(id, "Google.Chrome", StringComparison.OrdinalIgnoreCase) && exit == 0)
            {
                try
                {
                    using var key = Registry.LocalMachine.CreateSubKey(@"SOFTWARE\Policies\Google\Chrome");
                    key.SetValue("ApplicationLocaleValue", "vi", RegistryValueKind.String);
                }
                catch
                {
                    // Best-effort policy.
                }
            }
            else if (string.Equals(id, "RARLab.WinRAR", StringComparison.OrdinalIgnoreCase) && exit == 0)
            {
                try
                {
                    var winRarDirs = new[]
                    {
                        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "WinRAR"),
                        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), "WinRAR"),
                    };
                    foreach (var rarDir in winRarDirs.Distinct(StringComparer.OrdinalIgnoreCase))
                    {
                        if (Directory.Exists(rarDir))
                        {
                            File.WriteAllText(Path.Combine(rarDir, "rarreg.key"), ImePresetConfig.WinRarLicenseKeyContent, new UTF8Encoding(false));
                        }
                    }
                }
                catch
                {
                    // Best-effort license copy.
                }
            }

            if (exit == 0)
            {
                successCount++;
            }
            else
            {
                errorCount++;
                _logger.LogWarning("Cài đặt {Id} qua winget trả về mã lỗi {Code}.", id, exit);
            }
        }

        if (installOffice)
        {
            Post("Đang tải Office Deployment Tool & cài đặt Microsoft Office (vui lòng đợi 5-15 phút)...");
            var odtDir = Path.Combine(Path.GetTempPath(), "LKPCGS-ODT");
            Directory.CreateDirectory(odtDir);
            await RunProcessAsync(wingetExe, ["install", "--id", "Microsoft.OfficeDeploymentTool", "--exact", "--source", "winget", "--silent", "--location", odtDir, "--accept-package-agreements", "--accept-source-agreements"]);

            var setupExe = Directory.Exists(odtDir)
                ? Directory.GetFiles(odtDir, "setup.exe", SearchOption.AllDirectories).FirstOrDefault()
                : null;
            setupExe ??= Directory.Exists(@"C:\Program Files\OfficeDeploymentTool")
                ? Directory.GetFiles(@"C:\Program Files\OfficeDeploymentTool", "setup.exe", SearchOption.AllDirectories).FirstOrDefault()
                : null;

            if (setupExe is not null)
            {
                var channel = officeProductId switch
                {
                    "ProPlus2024Volume" => "PerpetualVL2024",
                    "ProPlus2019Volume" => "PerpetualVL2019",
                    "O365ProPlusRetail" or "ProPlusRetail" => "Current",
                    _ => "PerpetualVL2021",
                };
                var excludedList = excludedOfficeApps.ToList();
                var excludeOneDrive = excludedList.Any(x => string.Equals(x, "OneDrive", StringComparison.OrdinalIgnoreCase));
                if (excludeOneDrive && !excludedList.Any(x => string.Equals(x, "Groove", StringComparison.OrdinalIgnoreCase)))
                {
                    excludedList.Add("Groove");
                }

                var excludes = string.Join("\r\n", excludedList.Select(x => $"      <ExcludeApp ID=\"{x}\" />"));
                var xml =
                    "<Configuration>\r\n" +
                    $"  <Add OfficeClientEdition=\"64\" Channel=\"{channel}\">\r\n" +
                    $"    <Product ID=\"{officeProductId}\">\r\n" +
                    "      <Language ID=\"en-us\" />\r\n" +
                    (string.IsNullOrEmpty(excludes) ? string.Empty : excludes + "\r\n") +
                    "    </Product>\r\n" +
                    "  </Add>\r\n" +
                    "  <Display Level=\"Full\" AcceptEULA=\"TRUE\" />\r\n" +
                    "</Configuration>\r\n";
                var cfgPath = Path.Combine(odtDir, "OfficeConfig.xml");
                await File.WriteAllTextAsync(cfgPath, xml);
                var officeExit = await RunProcessAsync(setupExe, ["/configure", cfgPath]);
                if (excludeOneDrive)
                {
                    await RunProcessAsync("powershell.exe", [
                        "-NoProfile", "-Command",
                        "Stop-Process -Name 'OneDrive' -Force -ErrorAction SilentlyContinue; @(\"$env:SystemRoot\\System32\\OneDriveSetup.exe\",\"$env:SystemRoot\\SysWOW64\\OneDriveSetup.exe\") | ForEach-Object { if (Test-Path $_) { Start-Process $_ -ArgumentList '/uninstall' -Wait -NoNewWindow -ErrorAction SilentlyContinue } }; Get-AppxPackage -AllUsers -Name '*OneDriveSync*' -ErrorAction SilentlyContinue | Remove-AppxPackage -AllUsers -ErrorAction SilentlyContinue"
                    ]);
                }
                if (officeExit == 0)
                {
                    successCount++;
                }
                else
                {
                    errorCount++;
                }
            }
            else
            {
                errorCount++;
            }
        }

        if (enableNetFx3)
        {
            Post("Đang bật .NET Framework 3.5 (bao gồm .NET 2.0 & 3.0)...");
            var fxExit = await RunProcessAsync("DISM.exe", [
                "/Online", "/Enable-Feature", "/FeatureName:NetFx3", "/All", "/NoRestart", "/Quiet"
            ]);
            if (fxExit is 0 or 3010)
            {
                successCount++;
            }
            else
            {
                _logger.LogWarning("Bật .NET Framework 3.5 trả về mã lỗi {Code}.", fxExit);
                errorCount++;
            }
        }

        var summary = errorCount == 0
            ? $"Đã cài đặt thành công {successCount} mục đã chọn!"
            : $"Đã cài thành công {successCount} mục, có {errorCount} mục gặp lỗi/cảnh báo.";
        return (errorCount, summary);
    }

    private void Post(string message) => _dispatcher.Post(() => StatusText = message);

    private static async Task<string?> ResolveOrBootstrapWingetAsync()
    {
        var candidate = FindWingetExe();
        if (candidate is not null)
        {
            return candidate;
        }

        await RunProcessAsync("powershell.exe", [
            "-NoProfile", "-Command",
            "try { Add-AppxPackage -RegisterByFamilyName -MainPackage 'Microsoft.DesktopAppInstaller_8wekyb3d8bbwe' -ErrorAction SilentlyContinue } catch {}"
        ]);
        await Task.Delay(2000);
        return FindWingetExe();
    }

    private static string? FindWingetExe()
    {
        var alias = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "Microsoft", "WindowsApps", "winget.exe");
        if (File.Exists(alias))
        {
            return alias;
        }

        try
        {
            var winApps = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "WindowsApps");
            if (Directory.Exists(winApps))
            {
                var found = Directory.GetDirectories(winApps, "Microsoft.DesktopAppInstaller_*")
                    .Select(d => Path.Combine(d, "winget.exe"))
                    .FirstOrDefault(File.Exists);
                if (found is not null)
                {
                    return found;
                }
            }
        }
        catch
        {
            // Access to WindowsApps may be restricted.
        }

        return null;
    }

    private static async Task<int> RunProcessAsync(string fileName, string[] args)
    {
        var psi = new ProcessStartInfo
        {
            FileName = fileName,
            UseShellExecute = false,
            CreateNoWindow = true,
        };
        foreach (var a in args)
        {
            psi.ArgumentList.Add(a);
        }

        using var proc = Process.Start(psi);
        if (proc is null)
        {
            return -1;
        }

        await proc.WaitForExitAsync();
        return proc.ExitCode;
    }

    private static async Task<int> DownloadAndExtractEvKeyAsync(string targetDir)
    {
        var tempZip = Path.Combine(Path.GetTempPath(), $"EVKey-{Guid.NewGuid():N}.zip");
        try
        {
            using var http = new HttpClient { Timeout = TimeSpan.FromMinutes(2) };
            http.DefaultRequestHeaders.UserAgent.ParseAdd("Tools-LKPCGS/1.0");
            var bytes = await http.GetByteArrayAsync("https://github.com/lamquangminh/EVKey/releases/download/Release/EVKey.zip");
            await File.WriteAllBytesAsync(tempZip, bytes);
            System.IO.Compression.ZipFile.ExtractToDirectory(tempZip, targetDir, overwriteFiles: true);
            return 0;
        }
        catch
        {
            return -1;
        }
        finally
        {
            if (File.Exists(tempZip))
            {
                try { File.Delete(tempZip); } catch { }
            }
        }
    }

    private static bool ConfigureImeApp(string appName, string targetDir, string exePattern)
    {
        try
        {
            Directory.CreateDirectory(targetDir);
            var pkgRoot = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "Microsoft", "WinGet", "Packages");
            string? foundExe = Directory.GetFiles(targetDir, exePattern, SearchOption.AllDirectories).FirstOrDefault();

            if (foundExe is null && Directory.Exists(pkgRoot))
            {
                foundExe = Directory.GetFiles(pkgRoot, exePattern, SearchOption.AllDirectories).FirstOrDefault();
                if (foundExe is not null)
                {
                    var srcDir = Path.GetDirectoryName(foundExe)!;
                    foreach (var f in Directory.GetFiles(srcDir))
                    {
                        File.Copy(f, Path.Combine(targetDir, Path.GetFileName(f)), overwrite: true);
                    }

                    foundExe = Path.Combine(targetDir, Path.GetFileName(foundExe));
                }
            }

            if (foundExe is null || !File.Exists(foundExe))
            {
                return false;
            }

            foreach (var proc in Process.GetProcessesByName(Path.GetFileNameWithoutExtension(foundExe)))
            {
                try
                {
                    proc.Kill();
                    proc.WaitForExit(2000);
                }
                catch
                {
                    // Best-effort stop before applying settings.
                }
            }

            if (string.Equals(appName, "UniKey", StringComparison.OrdinalIgnoreCase))
            {
                using var ukKey = Registry.CurrentUser.CreateSubKey(@"Software\PkLong\UniKey");
                foreach (var (name, val) in ImePresetConfig.UniKeyRegistryValues)
                {
                    ukKey.SetValue(name, val, RegistryValueKind.DWord);
                }
                ukKey.SetValue("MacroPath", Path.Combine(Path.GetDirectoryName(foundExe) ?? targetDir, "ukmacro.txt"), RegistryValueKind.String);

                using var runKey = Registry.CurrentUser.CreateSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run");
                runKey.SetValue("UniKey", foundExe, RegistryValueKind.String);
            }
            else if (string.Equals(appName, "EVKey", StringComparison.OrdinalIgnoreCase))
            {
                var exeDir = Path.GetDirectoryName(foundExe) ?? targetDir;
                var treePath = Path.Combine(exeDir, "setting.tree");
                File.WriteAllText(treePath, ImePresetConfig.EvKeySettingTreeContent, Encoding.Unicode);
            }

            using var compat = Registry.LocalMachine.CreateSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion\AppCompatFlags\Layers");
            compat.SetValue(foundExe, "~ RUNASADMIN", RegistryValueKind.String);

            _ = RunProcessAsync("schtasks.exe", ["/Create", "/TN", $"LKPCGS_{appName}", "/TR", $"\"{foundExe}\"", "/SC", "ONLOGON", "/RL", "HIGHEST", "/F"]).GetAwaiter().GetResult();

            Process.Start(new ProcessStartInfo(foundExe) { WorkingDirectory = targetDir, UseShellExecute = true });
            return true;
        }
        catch
        {
            return false;
        }
    }

    private static (HashSet<string> InstalledIds, bool OfficeInstalled, bool NetFx3Installed) DetectInstalledApps()
    {
        var installedNames = new List<string>();
        ReadUninstallDisplayNames(RegistryHive.LocalMachine, RegistryView.Registry64, installedNames);
        ReadUninstallDisplayNames(RegistryHive.LocalMachine, RegistryView.Registry32, installedNames);
        ReadUninstallDisplayNames(RegistryHive.CurrentUser, RegistryView.Default, installedNames);

        var installed = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        bool HasReg(params string[] keywords) =>
            installedNames.Any(n => keywords.Any(k => n.Contains(k, StringComparison.OrdinalIgnoreCase)));

        bool HasFile(params string[] paths) => paths.Any(File.Exists);

        var pf = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
        var pf86 = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86);
        var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);

        if (HasReg("Google Chrome") || HasFile(Path.Combine(pf, "Google", "Chrome", "Application", "chrome.exe"), Path.Combine(pf86, "Google", "Chrome", "Application", "chrome.exe")))
        {
            installed.Add("Google.Chrome");
        }

        if (HasReg("CocCoc", "Cốc Cốc") || HasFile(Path.Combine(local, "CocCoc", "Browser", "Application", "browser.exe")))
        {
            installed.Add("CocCoc.CocCoc");
        }

        if (HasReg("WinRAR") || HasFile(Path.Combine(pf, "WinRAR", "WinRAR.exe"), Path.Combine(pf86, "WinRAR", "WinRAR.exe")))
        {
            installed.Add("RARLab.WinRAR");
        }

        if (HasReg("7-Zip") || HasFile(Path.Combine(pf, "7-Zip", "7zFM.exe"), Path.Combine(pf86, "7-Zip", "7zFM.exe")))
        {
            installed.Add("7zip.7zip");
        }

        if (HasReg("UniKey") || Directory.Exists(@"C:\BoGoTiengViet\UniKey") && Directory.GetFiles(@"C:\BoGoTiengViet\UniKey", "UniKey*.exe").Length > 0)
        {
            installed.Add("UniKey.UniKey");
        }

        if (HasReg("EVKey") || Directory.Exists(@"C:\BoGoTiengViet\EVKey") && Directory.GetFiles(@"C:\BoGoTiengViet\EVKey", "EVKey*.exe").Length > 0)
        {
            installed.Add("lamquangminh.EVKey");
        }

        if (HasReg("Zalo") || HasFile(Path.Combine(local, "Programs", "Zalo", "Zalo.exe")))
        {
            installed.Add("VNGCorp.Zalo");
        }

        if (HasReg("UltraViewer") || HasFile(Path.Combine(pf86, "UltraViewer", "UltraViewer_Desktop.exe")))
        {
            installed.Add("DucFabulous.UltraViewer");
        }

        if (HasReg("TeamViewer") || HasFile(Path.Combine(pf, "TeamViewer", "TeamViewer.exe"), Path.Combine(pf86, "TeamViewer", "TeamViewer.exe")))
        {
            installed.Add("TeamViewer.TeamViewer");
        }

        if (HasReg("Foxit") || HasFile(Path.Combine(pf86, "Foxit Software", "Foxit PDF Reader", "FoxitPDFReader.exe")))
        {
            installed.Add("Foxit.FoxitReader");
        }

        if (HasReg("K-Lite"))
        {
            installed.Add("CodecGuide.K-LiteCodecPack.Standard");
        }

        if (HasReg("Visual C++ 2015") && HasReg("(x64)"))
        {
            installed.Add("Microsoft.VCRedist.2015+.x64");
        }

        if (HasReg("Visual C++ 2015") && HasReg("(x86)"))
        {
            installed.Add("Microsoft.VCRedist.2015+.x86");
        }

        if (HasReg("Windows Desktop Runtime - 8."))
        {
            installed.Add("Microsoft.DotNet.DesktopRuntime.8");
        }

        if (File.Exists(Path.Combine(Environment.SystemDirectory, "d3dx9_43.dll")))
        {
            installed.Add("Microsoft.DirectX");
        }

        var officeInstalled = HasReg("Microsoft 365", "Microsoft Office Professional", "Microsoft Office LTSC");

        var netFx3Installed = false;
        try
        {
            using var fxKey = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\NET Framework Setup\NDP\v3.5");
            netFx3Installed = fxKey?.GetValue("Install") is int inst && inst == 1;
        }
        catch
        {
            // Ignore registry read failure.
        }

        return (installed, officeInstalled, netFx3Installed);
    }

    private static void ReadUninstallDisplayNames(RegistryHive hive, RegistryView view, List<string> target)
    {
        try
        {
            using var baseKey = RegistryKey.OpenBaseKey(hive, view);
            using var uninstall = baseKey.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall");
            if (uninstall is null)
            {
                return;
            }

            foreach (var subName in uninstall.GetSubKeyNames())
            {
                using var sub = uninstall.OpenSubKey(subName);
                var name = sub?.GetValue("DisplayName") as string;
                if (!string.IsNullOrWhiteSpace(name))
                {
                    target.Add(name.Trim());
                }
            }
        }
        catch
        {
            // Ignore unreadable hive.
        }
    }
}
