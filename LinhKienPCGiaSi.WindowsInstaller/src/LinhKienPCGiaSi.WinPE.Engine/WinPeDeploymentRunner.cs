using System.Diagnostics;
using LinhKienPCGiaSi.WindowsInstaller.Core.Enums;
using LinhKienPCGiaSi.WindowsInstaller.Core.Interfaces;
using LinhKienPCGiaSi.WindowsInstaller.Core.Models;
using LinhKienPCGiaSi.WindowsInstaller.Core.Services;
using LinhKienPCGiaSi.WindowsInstaller.Infrastructure.Storage;
using Microsoft.Win32;

namespace LinhKienPCGiaSi.WinPE.Engine;

/// <summary>
/// Standalone WinPE deployment orchestrator:
/// 1. Loads Intel RST/VMD &amp; AMD RAID drivers via drvload.
/// 2. Matches the exact target disk &amp; partitions using invariant hardware fingerprints.
/// 3. Runs DiskPart to cleanly recreate EFI/MSR/Windows partitions while preserving Data.
/// 4. Applies the Windows image via DISM, injects storage drivers into the new OS, writes BCDboot, and reboots.
/// </summary>
public sealed class WinPeDeploymentRunner(
    IDeploymentPlanService planService,
    IHardwareService hardwareService)
{
    public static bool IsRunningInWinPe()
    {
        try
        {
            using var key = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\MiniNT");
            return key is not null;
        }
        catch
        {
            return false;
        }
    }

    public async Task<int> RunAsync(string planFilePath, bool execute, CancellationToken cancellationToken = default)
    {
        Console.WriteLine("=================================================================");
        Console.WriteLine("  Linh Kien PC Gia Si - WinPE Deployment Engine");
        Console.WriteLine("=================================================================");

        var plan = await planService.LoadPlanAsync(planFilePath, cancellationToken);
        if (plan is null)
        {
            Console.Error.WriteLine($"[ERROR] Khong tim thay hoac khong doc duoc tep kich ban: {planFilePath}");
            return 1;
        }

        var planDir = Path.GetDirectoryName(Path.GetFullPath(planFilePath)) ?? AppContext.BaseDirectory;
        var driverDir = Path.Combine(planDir, plan.Drivers.RelativeDriverFolder);
        return await RunPlanDirectAsync(plan, driverDir, execute, autoReboot: true, cancellationToken);
    }

    public async Task<int> RunPlanDirectAsync(
        DeploymentPlan plan,
        string? driverDir,
        bool execute,
        bool autoReboot = true,
        CancellationToken cancellationToken = default)
    {
        if (execute && !IsRunningInWinPe())
        {
            Console.Error.WriteLine("[BLOCKED] Tu choi thuc thi --execute ben ngoai moi truong WinPE (thieu MiniNT). Hay dung --dry-run de kiem tra.");
            return 2;
        }

        if (!string.IsNullOrWhiteSpace(driverDir))
        {
            Console.WriteLine($"[1/6] Nap driver o cung (Intel VMD/RST, AMD RAID) tu: {driverDir}");
            if (execute)
            {
                await LoadWinPeDriversAsync(driverDir, cancellationToken);
            }
            else
            {
                var infCount = Directory.Exists(driverDir)
                    ? Directory.GetFiles(driverDir, "*.inf", SearchOption.AllDirectories).Length
                    : 0;
                Console.WriteLine($"      (Dry-Run) Tim thay {infCount} tep .inf de drvload.");
            }
        }
        else
        {
            Console.WriteLine("[1/6] Bo qua nap driver WinPE ngoai (su dung driver san co trong WinPE).");
        }

        Console.WriteLine($"[2/6] Quet & doi chieu dau van tay o cung dich: {plan.TargetDisk.Model} ({plan.TargetDisk.UniqueId ?? plan.TargetDisk.SerialNumber})");
        var liveDisks = await hardwareService.GetPhysicalDisksAsync(cancellationToken);
        var matchedDisk = DiskFingerprintMatcher.MatchTargetDisk(plan.TargetDisk, liveDisks);
        if (matchedDisk is null)
        {
            Console.Error.WriteLine($"[ERROR] Khong khop duoc chinh xac o cung dich theo GUID/Serial (tim thay {liveDisks.Count} o cung).");
            Console.Error.WriteLine($"        Muc tieu: Model='{plan.TargetDisk.Model}', UniqueId='{plan.TargetDisk.UniqueId}', Serial='{plan.TargetDisk.SerialNumber}', Size={plan.TargetDisk.SizeBytes}");
            foreach (var d in liveDisks)
            {
                Console.Error.WriteLine($"        Live Disk {d.Number}: Model='{d.Model}', UniqueId='{d.UniqueId}', Serial='{d.SerialNumber}', Size={d.SizeBytes}, Parts={d.Partitions.Count}");
            }

            Console.Error.WriteLine("        Dung lai de bao toan du lieu!");
            return 3;
        }

        Console.WriteLine($"      -> Khop thanh cong Disk {matchedDisk.Number} (Hint cu: Disk {plan.TargetDisk.HintDiskNumber})");

        var livePartitionsToWipe = new List<PartitionInfo>();
        if (!plan.CleanEntireDisk)
        {
            foreach (var action in plan.Partitions.Where(p => p.Wipe))
            {
                var matchedPart = DiskFingerprintMatcher.MatchPartition(action, matchedDisk.Partitions);
                if (matchedPart is null)
                {
                    Console.Error.WriteLine($"[ERROR] Khong khop duoc phan vung can xoa tai Offset {action.OffsetBytes}. Dung an toan!");
                    return 4;
                }

                livePartitionsToWipe.Add(matchedPart);
            }
        }

        Console.WriteLine("[3/6] Sinh kich ban DiskPart...");
        var winLabel = DiskPartScriptBuilder.ResolveWindowsVolumeLabel(
            plan.ImageSource.EditionName,
            plan.ImageSource.OriginalImagePath);
        var diskPartScript = DiskPartScriptBuilder.Build(
            matchedDisk.Number,
            plan.HostFirmware,
            plan.CleanEntireDisk,
            livePartitionsToWipe,
            winLabel);

        if (!execute)
        {
            Console.WriteLine("--- DISKPART SCRIPT (DRY-RUN) ---");
            Console.WriteLine(diskPartScript);
            Console.WriteLine("--- END DRY-RUN ---");
            return 0;
        }

        if (await WaitForEscAbortAsync(10, matchedDisk.Number, matchedDisk.Model, cancellationToken))
        {
            Console.WriteLine();
            Console.WriteLine("[CANCELLED] Da huy cai dat theo yeu cau. Dang don dep Staging & BCD tam...");
            await CleanupAfterAbortAsync(plan, cancellationToken);
            Console.WriteLine("            Hoan tat don dep! Dang khoi dong lai vao Windows cu...");
            await RunToolAsync("wpeutil.exe", ["reboot"], cancellationToken);
            return 0;
        }

        var scriptPath = Path.Combine(Path.GetTempPath(), $"lkpcgs-dp-{Guid.NewGuid():N}.txt");
        await File.WriteAllTextAsync(scriptPath, diskPartScript, cancellationToken);
        try
        {
            if (await RunToolAsync("diskpart.exe", ["/s", scriptPath], cancellationToken) != 0)
            {
                return 5;
            }
        }
        finally
        {
            if (File.Exists(scriptPath))
            {
                File.Delete(scriptPath);
            }
        }

        Console.WriteLine("[4/6] Tim & bung anh Windows (wimlib / DISM)...");
        var (wimOrEsd, isoSession) = await ResolveInstallImageAsync(plan.ImageSource.OriginalImagePath, cancellationToken);
        await using var _ = isoSession;
        if (wimOrEsd is null)
        {
            Console.Error.WriteLine("[ERROR] Khong tim thay install.wim / install.esd.");
            return 6;
        }

        var targetRoot = $"{DiskPartScriptBuilder.WindowsPartitionLetter}:\\";
        var systemRoot = $"{DiskPartScriptBuilder.SystemPartitionLetter}:\\";

        var applyCode = -1;
        var wimLibExe = await TryExtractWimLibAsync(cancellationToken);
        if (wimLibExe is not null)
        {
            Console.WriteLine("      -> Dang bung anh toc do cao bang wimlib-imagex...");
            applyCode = await RunImageApplyWithProgressAsync(
                wimLibExe,
                ["apply", wimOrEsd, plan.ImageSource.EditionIndex.ToString(), targetRoot.TrimEnd('\\')],
                cancellationToken);
            if (applyCode != 0)
            {
                Console.WriteLine($"      [CANH BAO] wimlib tra ve ma {applyCode}, dang chuyen sang DISM chuan...");
            }
        }

        if (applyCode != 0)
        {
            Console.WriteLine("      -> Dang bung anh bang DISM...");
            applyCode = await RunImageApplyWithProgressAsync(
                "dism.exe",
                [
                    "/Apply-Image",
                    $"/ImageFile:{wimOrEsd}",
                    $"/Index:{plan.ImageSource.EditionIndex}",
                    $"/ApplyDir:{targetRoot}",
                ],
                cancellationToken);
        }

        if (applyCode != 0)
        {
            return 7;
        }

        Console.WriteLine("[5/6] Cay driver Intel VMD/RST, AMD RAID & phuc hoi driver da sao luu vao Windows moi...");
        if (Directory.Exists(driverDir) && Directory.GetFiles(driverDir, "*.inf", SearchOption.AllDirectories).Length > 0)
        {
            await RunToolAsync(
                "dism.exe",
                [
                    $"/Image:{targetRoot}",
                    "/Add-Driver",
                    $"/Driver:{driverDir}",
                    "/Recurse",
                ],
                cancellationToken);
        }

        if (plan.BackupAllDrivers)
        {
            var fullBackupDir = ResolveDirectoryAcrossMountedDrives(Path.Combine(plan.Staging.StagedDirectoryName, "DriversBackup"));
            if (fullBackupDir is not null
                && Directory.GetFiles(fullBackupDir, "*.inf", SearchOption.AllDirectories).Length > 0)
            {
                Console.WriteLine($"      -> Dang phuc hoi toan bo driver may cu tu: {fullBackupDir}");
                await RunToolAsync(
                    "dism.exe",
                    [
                        $"/Image:{targetRoot}",
                        "/Add-Driver",
                        $"/Driver:{fullBackupDir}",
                        "/Recurse",
                    ],
                    cancellationToken);
            }
        }

        Console.WriteLine("[6/6] Nap Boot Configuration (bcdboot)...");
        var firmwareArg = plan.HostFirmware == FirmwareType.Bios ? "BIOS" : "UEFI";
        var bcdCode = await RunToolAsync(
            "bcdboot.exe",
            [
                Path.Combine(targetRoot, "Windows"),
                "/s",
                systemRoot.TrimEnd('\\'),
                "/f",
                firmwareArg,
            ],
            cancellationToken);

        if (bcdCode != 0)
        {
            return 8;
        }

        if (plan.BypassWin11Requirements)
        {
            await InjectWin11BypassAsync(targetRoot, cancellationToken);
        }

        if (plan.UnattendOobe is { Enabled: true })
        {
            var pantherDir = Path.Combine(targetRoot, "Windows", "Panther");
            Directory.CreateDirectory(pantherDir);
            var unattendXml = UnattendXmlBuilder.Build(plan.UnattendOobe.Username, plan.UnattendOobe.AutoLogonOnce);
            await File.WriteAllTextAsync(Path.Combine(pantherDir, "unattend.xml"), unattendXml, cancellationToken);
            Console.WriteLine($"      -> Da ghi unattend.xml (User: {plan.UnattendOobe.Username}, AutoLogon: {plan.UnattendOobe.AutoLogonOnce})");
        }

        WritePostInstallScripts(
            targetRoot,
            plan.Staging.StagedDirectoryName,
            plan.Staging.RequiresShrinkCleanup,
            plan.PostInstallWingetIds,
            plan.Office,
            plan.ApplyTechnicianTweaks,
            plan.RemoveBloatware);

        if (autoReboot)
        {
            Console.WriteLine("[DONE] Trien khai Windows hoan tat! Dang khoi dong lai vao Windows moi...");
            await RunToolAsync("wpeutil.exe", ["reboot"], cancellationToken);
        }
        else
        {
            Console.WriteLine("[DONE] Trien khai Windows hoan tat! San sang khoi dong lai vao Windows moi.");
        }
        return 0;
    }

    private static void WritePostInstallScripts(
        string windowsRoot,
        string stagingDirName,
        bool requiresShrinkCleanup,
        IReadOnlyList<string>? wingetIds,
        OfficeInstallPlan? office,
        bool applyTechnicianTweaks,
        bool removeBloatware)
    {
        var scriptsDir = Path.Combine(windowsRoot, "Windows", "Setup", "Scripts");
        Directory.CreateDirectory(scriptsDir);

        // Clean Taskbar pin layout (Explorer, Edge, Chrome only — removes Store, Copilot, Outlook).
        var defaultShellDir = Path.Combine(windowsRoot, "Users", "Default", "AppData", "Local", "Microsoft", "Windows", "Shell");
        Directory.CreateDirectory(defaultShellDir);
        var layoutXml =
            "<?xml version=\"1.0\" encoding=\"utf-8\"?>\r\n" +
            "<LayoutModificationTemplate\r\n" +
            "    xmlns=\"http://schemas.microsoft.com/Start/2014/LayoutModification\"\r\n" +
            "    xmlns:defaultlayout=\"http://schemas.microsoft.com/Start/2014/FullDefaultLayout\"\r\n" +
            "    xmlns:start=\"http://schemas.microsoft.com/Start/2014/StartLayout\"\r\n" +
            "    xmlns:taskbar=\"http://schemas.microsoft.com/Start/2014/TaskbarLayout\"\r\n" +
            "    Version=\"1\">\r\n" +
            "  <CustomTaskbarLayoutCollection PinListPlacement=\"Replace\">\r\n" +
            "    <defaultlayout:TaskbarLayout>\r\n" +
            "      <taskbar:TaskbarPinList>\r\n" +
            "        <taskbar:DesktopApp DesktopApplicationID=\"Microsoft.Windows.Explorer\" />\r\n" +
            "        <taskbar:DesktopApp DesktopApplicationID=\"MSEdge\" />\r\n" +
            "        <taskbar:DesktopApp DesktopApplicationLinkPath=\"%ALLUSERSPROFILE%\\Microsoft\\Windows\\Start Menu\\Programs\\Google Chrome.lnk\" />\r\n" +
            "      </taskbar:TaskbarPinList>\r\n" +
            "    </defaultlayout:TaskbarLayout>\r\n" +
            "  </CustomTaskbarLayoutCollection>\r\n" +
            "</LayoutModificationTemplate>\r\n";
        File.WriteAllText(Path.Combine(defaultShellDir, "LayoutModification.xml"), layoutXml);

        var hasApps = wingetIds is { Count: > 0 };
        var hasOffice = office is { Enabled: true };
        var needsFirstLogonScript = applyTechnicianTweaks || removeBloatware || hasApps || hasOffice;

        var excludeOneDriveAfterOffice = false;
        if (hasOffice)
        {
            var channel = office!.ProductId switch
            {
                "ProPlus2024Volume" => "PerpetualVL2024",
                "ProPlus2019Volume" => "PerpetualVL2019",
                "O365ProPlusRetail" or "ProPlusRetail" => "Current",
                _ => "PerpetualVL2021",
            };
            var excludedList = office.ExcludedAppIds.ToList();
            excludeOneDriveAfterOffice = excludedList.Any(x => string.Equals(x, "OneDrive", StringComparison.OrdinalIgnoreCase));
            if (excludeOneDriveAfterOffice && !excludedList.Any(x => string.Equals(x, "Groove", StringComparison.OrdinalIgnoreCase)))
            {
                excludedList.Add("Groove");
            }

            var excludes = string.Join(
                "\r\n",
                excludedList.Select(id => $"      <ExcludeApp ID=\"{id}\" />"));
            var xml =
                "<Configuration>\r\n" +
                $"  <Add OfficeClientEdition=\"64\" Channel=\"{channel}\">\r\n" +
                $"    <Product ID=\"{office.ProductId}\">\r\n" +
                "      <Language ID=\"en-us\" />\r\n" +
                (string.IsNullOrEmpty(excludes) ? string.Empty : excludes + "\r\n") +
                "    </Product>\r\n" +
                "  </Add>\r\n" +
                "  <Display Level=\"Full\" AcceptEULA=\"TRUE\" />\r\n" +
                "</Configuration>\r\n";
            File.WriteAllText(Path.Combine(scriptsDir, "OfficeConfig.xml"), xml);
        }

        if (needsFirstLogonScript)
        {
            var tweaksBlock = applyTechnicianTweaks
                ? WindowsTweaksBuilder.BuildPowerShellBlock() + "\r\n"
                : string.Empty;
            var debloatBlock = removeBloatware
                ? WindowsDebloatCatalog.BuildDebloatPowerShellBlock() + "\r\n"
                : string.Empty;

            var idsArray = hasApps
                ? string.Join(", ", wingetIds!.Select(id => $"'{id.Replace("'", "''")}'"))
                : string.Empty;
            var onlineWaitBlock = (hasApps || hasOffice)
                ? "for ($i = 0; $i -lt 5; $i++) {\r\n" +
                  "    if (Test-Connection -ComputerName '8.8.8.8' -Count 1 -Quiet -ErrorAction SilentlyContinue) { break }\r\n" +
                  "    Start-Sleep -Seconds 2\r\n" +
                  "}\r\n"
                : string.Empty;

            var wingetSetupBlock = (hasApps || hasOffice)
                ? "function Resolve-WingetExe {\r\n" +
                  "    $cmd = Get-Command winget.exe -ErrorAction SilentlyContinue\r\n" +
                  "    if ($cmd) { return $cmd.Source }\r\n" +
                  "    $alias = Join-Path $env:LOCALAPPDATA 'Microsoft\\WindowsApps\\winget.exe'\r\n" +
                  "    if (Test-Path $alias) { return $alias }\r\n" +
                  "    $pkg = Get-ChildItem 'C:\\Program Files\\WindowsApps\\Microsoft.DesktopAppInstaller_*\\winget.exe' -ErrorAction SilentlyContinue | Select-Object -First 1\r\n" +
                  "    if ($pkg) { return $pkg.FullName }\r\n" +
                  "    return $null\r\n" +
                  "}\r\n" +
                  "$wingetExe = Resolve-WingetExe\r\n" +
                  "if (-not $wingetExe) {\r\n" +
                  "    Write-Host '-> Dang dang ky / tai winget (App Installer)...' -ForegroundColor Yellow\r\n" +
                  "    try { Add-AppxPackage -RegisterByFamilyName -MainPackage 'Microsoft.DesktopAppInstaller_8wekyb3d8bbwe' -ErrorAction SilentlyContinue } catch {}\r\n" +
                  "    Start-Sleep -Seconds 3\r\n" +
                  "    $wingetExe = Resolve-WingetExe\r\n" +
                  "}\r\n" +
                  "if (-not $wingetExe) {\r\n" +
                  "    try {\r\n" +
                  "        $dl = Join-Path $env:TEMP 'winget.msixbundle'\r\n" +
                  "        Invoke-WebRequest -Uri 'https://aka.ms/getwinget' -OutFile $dl -UseBasicParsing -ErrorAction Stop\r\n" +
                  "        Add-AppxPackage -Path $dl -ErrorAction Stop\r\n" +
                  "        Remove-Item $dl -Force -ErrorAction SilentlyContinue\r\n" +
                  "        $wingetExe = Resolve-WingetExe\r\n" +
                  "    } catch {\r\n" +
                  "        Write-Host \"[CANH BAO] Khong cai duoc winget: $($_.Exception.Message)\" -ForegroundColor Red\r\n" +
                  "    }\r\n" +
                  "}\r\n" +
                  "if ($wingetExe) {\r\n" +
                  "    & $wingetExe source update --disable-interactivity 2>$null | Out-Null\r\n" +
                  "}\r\n"
                : string.Empty;

            var postOfficeOneDriveCleanup = excludeOneDriveAfterOffice
                ? "    Stop-Process -Name 'OneDrive' -Force -ErrorAction SilentlyContinue\r\n" +
                  "    @(\"$env:SystemRoot\\System32\\OneDriveSetup.exe\", \"$env:SystemRoot\\SysWOW64\\OneDriveSetup.exe\") | ForEach-Object { if (Test-Path $_) { Start-Process -FilePath $_ -ArgumentList '/uninstall' -Wait -NoNewWindow -ErrorAction SilentlyContinue } }\r\n" +
                  "    Get-AppxPackage -AllUsers -Name '*OneDriveSync*' -ErrorAction SilentlyContinue | Remove-AppxPackage -AllUsers -ErrorAction SilentlyContinue\r\n"
                : string.Empty;

            var officeBlock = hasOffice
                ? "if ($wingetExe) {\r\n" +
                  "    Write-Host '-> Dang tai & cai dat Microsoft Office (tuy chon)...' -ForegroundColor Yellow\r\n" +
                  "    $odtDir = Join-Path $env:TEMP 'LKPCGS-ODT'\r\n" +
                  "    New-Item -ItemType Directory -Path $odtDir -Force | Out-Null\r\n" +
                  "    & $wingetExe install --id Microsoft.OfficeDeploymentTool --exact --source winget --silent --location $odtDir --accept-package-agreements --accept-source-agreements\r\n" +
                  "    $odtSetup = Get-ChildItem -Path $odtDir, 'C:\\Program Files*' -Filter 'setup.exe' -Recurse -ErrorAction SilentlyContinue | Select-Object -First 1\r\n" +
                  "    if ($odtSetup) { Write-Host '-> Dang chay Microsoft Office Setup (vui long doi 5-15 phut)...' -ForegroundColor Cyan; Start-Process -FilePath $odtSetup.FullName -ArgumentList '/configure C:\\Windows\\Setup\\Scripts\\OfficeConfig.xml' -Wait -NoNewWindow }\r\n" +
                  postOfficeOneDriveCleanup +
                  "    Remove-Item -Path 'C:\\Windows\\Setup\\Scripts\\OfficeConfig.xml' -Force -ErrorAction SilentlyContinue\r\n" +
                  "}\r\n"
                : string.Empty;

            var internetGateBlock = (hasApps || hasOffice)
                ? onlineWaitBlock +
                  "[Net.ServicePointManager]::SecurityProtocol = [Net.SecurityProtocolType]::Tls12\r\n" +
                  "function Test-InternetReady {\r\n" +
                  "    foreach ($ep in @(@('1.1.1.1', 443), @('8.8.8.8', 53))) {\r\n" +
                  "        try {\r\n" +
                  "            $tcp = New-Object System.Net.Sockets.TcpClient\r\n" +
                  "            $iar = $tcp.BeginConnect($ep[0], $ep[1], $null, $null)\r\n" +
                  "            if ($iar.AsyncWaitHandle.WaitOne(1500, $false) -and $tcp.Connected) {\r\n" +
                  "                $tcp.Close()\r\n" +
                  "                return $true\r\n" +
                  "            }\r\n" +
                  "            $tcp.Close()\r\n" +
                  "        } catch {}\r\n" +
                  "    }\r\n" +
                  "    try { $r = Invoke-WebRequest -Uri 'http://www.msftconnecttest.com/connecttest.txt' -UseBasicParsing -TimeoutSec 4; return $r.StatusCode -eq 200 } catch { return $false }\r\n" +
                  "}\r\n" +
                  "$skipOnlineApps = $false\r\n" +
                  "if (-not (Test-InternetReady)) {\r\n" +
                  "    Write-Host ''\r\n" +
                  "    Write-Host '[CHUA CO MANG INTERNET] Khong the tai app/Office khi chua co mang (WiFi hoac day mang).' -ForegroundColor Yellow\r\n" +
                  "    Write-Host '-> Hay ket noi WiFi / cai driver WiFi xong roi nhan [Enter] de tiep tuc (hoac go S roi Enter de bo qua cai app).' -ForegroundColor Cyan\r\n" +
                  "    try { Start-Process 'ms-availablenetworks:' -ErrorAction SilentlyContinue } catch {}\r\n" +
                  "    while ($true) {\r\n" +
                  "        $ans = Read-Host 'Nhan Enter de thu lai mang (hoac go S de bo qua)'\r\n" +
                  "        if ($ans -match '^[sS]$') { $skipOnlineApps = $true; break }\r\n" +
                  "        ipconfig /flushdns | Out-Null\r\n" +
                  "        if (Test-InternetReady) { Write-Host '-> Da co ket noi Internet! Dang tiep tuc cai ung dung...' -ForegroundColor Green; break }\r\n" +
                  "        Write-Host '   Van chua co mang, vui long kiem tra lai WiFi/day mang...' -ForegroundColor DarkYellow\r\n" +
                  "    }\r\n" +
                  "}\r\n" +
                  "if (-not $skipOnlineApps) {\r\n"
                : string.Empty;

            var internetGateEndBlock = (hasApps || hasOffice) ? "}\r\n" : string.Empty;

            var appScriptPath = Path.Combine(scriptsDir, "InstallBasicApps.ps1");
            var appScript =
                "$ErrorActionPreference = 'Continue'\r\n" +
                "$hasPostError = $false\r\n" +
                "try { Start-Transcript -Path 'C:\\Windows\\Temp\\LKPCGS-PostInstall.log' -Force | Out-Null } catch {}\r\n" +
                tweaksBlock +
                debloatBlock +
                internetGateBlock +
                wingetSetupBlock +
                (hasApps
                    ? $"$apps = @({idsArray})\r\n" +
                      "function Configure-ImeApp($AppName, $TargetDir, $ExePattern, $PackageId) {\r\n" +
                      "    New-Item -ItemType Directory -Path $TargetDir -Force | Out-Null\r\n" +
                      "    $pkgRoot = Join-Path $env:LOCALAPPDATA 'Microsoft\\WinGet\\Packages'\r\n" +
                      "    $found = Get-ChildItem -Path $TargetDir, $pkgRoot, 'C:\\Program Files*' -Filter $ExePattern -Recurse -ErrorAction SilentlyContinue | Select-Object -First 1\r\n" +
                      "    if ($found) {\r\n" +
                      "        if (-not $found.DirectoryName.StartsWith($TargetDir, [System.StringComparison]::OrdinalIgnoreCase)) {\r\n" +
                      "            Copy-Item -Path (Join-Path $found.DirectoryName '*') -Destination $TargetDir -Recurse -Force -ErrorAction SilentlyContinue\r\n" +
                      "            $exeDir = $TargetDir\r\n" +
                      "            $exePath = Join-Path $TargetDir $found.Name\r\n" +
                      "        } else {\r\n" +
                      "            $exeDir = $found.DirectoryName\r\n" +
                      "            $exePath = $found.FullName\r\n" +
                      "        }\r\n" +
                      "        if (Test-Path $exePath) {\r\n" +
                      "            $compatKey = 'HKLM:\\SOFTWARE\\Microsoft\\Windows NT\\CurrentVersion\\AppCompatFlags\\Layers'\r\n" +
                      "            if (-not (Test-Path $compatKey)) { New-Item -Path $compatKey -Force | Out-Null }\r\n" +
                      "            New-ItemProperty -Path $compatKey -Name $exePath -Value '~ RUNASADMIN' -PropertyType String -Force | Out-Null\r\n" +
                      "            Get-Process -Name \"$AppName*\" -ErrorAction SilentlyContinue | Stop-Process -Force -ErrorAction SilentlyContinue\r\n" +
                      "            if ($AppName -eq 'UniKey') {\r\n" +
                      ImePresetConfig.BuildPowerShellUniKeyBlock() +
                      "            } elseif ($AppName -eq 'EVKey') {\r\n" +
                      "                $evCfg = @'\r\n" +
                      ImePresetConfig.EvKeySettingTreeContent.TrimEnd() + "\r\n" +
                      "'@\r\n" +
                      "                [System.IO.File]::WriteAllText((Join-Path $exeDir 'setting.tree'), $evCfg, [System.Text.Encoding]::Unicode)\r\n" +
                      "            }\r\n" +
                      "            schtasks.exe /Create /TN \"LKPCGS_$AppName\" /TR \"\\\"$exePath\\\"\" /SC ONLOGON /RL HIGHEST /F | Out-Null\r\n" +
                      "            try {\r\n" +
                      "                $ws = New-Object -ComObject WScript.Shell\r\n" +
                      "                $lnk = $ws.CreateShortcut(\"C:\\Users\\Public\\Desktop\\$AppName.lnk\")\r\n" +
                      "                $lnk.TargetPath = $exePath\r\n" +
                      "                $lnk.WorkingDirectory = $exeDir\r\n" +
                      "                $lnk.Save()\r\n" +
                      "            } catch {}\r\n" +
                      "            Start-Process -FilePath $exePath -WorkingDirectory $exeDir -ErrorAction SilentlyContinue\r\n" +
                      "            Write-Host \"   -> Da cau hinh $AppName tai $exePath (Admin + Tu khoi dong)\" -ForegroundColor Green\r\n" +
                      "        }\r\n" +
                      "    }\r\n" +
                      "}\r\n" +
                      "if (-not $wingetExe) {\r\n" +
                      "    Write-Host '[LOI] May chua co winget de cai ung dung. Kiem tra ket noi mang hoac Windows Store.' -ForegroundColor Red\r\n" +
                      "    $hasPostError = $true\r\n" +
                      "} else {\r\n" +
                      "    $viLocaleApps = @('VNGCorp.Zalo', 'DucFabulous.UltraViewer', 'TeamViewer.TeamViewer')\r\n" +
                      "    foreach ($id in $apps) {\r\n" +
                      "        Write-Host \"-> Dang cai dat: $id\" -ForegroundColor Yellow\r\n" +
                      "        if ($id -eq 'UniKey.UniKey') {\r\n" +
                      "            New-Item -ItemType Directory -Path 'C:\\BoGoTiengViet\\UniKey' -Force | Out-Null\r\n" +
                      "            & $wingetExe install --id $id --exact --source winget --silent --location 'C:\\BoGoTiengViet\\UniKey' --accept-package-agreements --accept-source-agreements\r\n" +
                      "            if ($LASTEXITCODE -ne 0) { & $wingetExe install --id $id --exact --source winget --silent --accept-package-agreements --accept-source-agreements }\r\n" +
                      "            if ($LASTEXITCODE -eq 0) { Configure-ImeApp 'UniKey' 'C:\\BoGoTiengViet\\UniKey' 'UniKey*.exe' $id } else { $hasPostError = $true }\r\n" +
                      "        } elseif ($id -eq 'lamquangminh.EVKey') {\r\n" +
                      "            $evDir = 'C:\\BoGoTiengViet\\EVKey'\r\n" +
                      "            New-Item -ItemType Directory -Path $evDir -Force | Out-Null\r\n" +
                      "            try {\r\n" +
                      "                $evZip = Join-Path $env:TEMP 'EVKey.zip'\r\n" +
                      "                Invoke-WebRequest -Uri 'https://github.com/lamquangminh/EVKey/releases/download/Release/EVKey.zip' -OutFile $evZip -UseBasicParsing\r\n" +
                      "                Expand-Archive -Path $evZip -DestinationPath $evDir -Force\r\n" +
                      "                Remove-Item $evZip -Force -ErrorAction SilentlyContinue\r\n" +
                      "                $osArch = [System.Runtime.InteropServices.RuntimeInformation]::OSArchitecture.ToString()\r\n" +
                      "                $evSub = if ($osArch -eq 'Arm64') { 'arm64' } elseif ($osArch -eq 'X64') { 'x64' } else { 'x86' }\r\n" +
                      "                $evPat = if ($osArch -eq 'X86') { 'EVKey32.exe' } else { 'EVKey*.exe' }\r\n" +
                      "                $evSearchDir = if (Test-Path (Join-Path $evDir $evSub)) { Join-Path $evDir $evSub } else { $evDir }\r\n" +
                      "                Configure-ImeApp 'EVKey' $evSearchDir $evPat $id\r\n" +
                      "            } catch { Write-Host \"   [CANH BAO] Loi tai EVKey: $($_.Exception.Message)\" -ForegroundColor DarkYellow; $hasPostError = $true }\r\n" +
                      "        } elseif ($viLocaleApps -contains $id) {\r\n" +
                      "            & $wingetExe install --id $id --exact --source winget --silent --locale vi-VN --accept-package-agreements --accept-source-agreements\r\n" +
                      "            if ($LASTEXITCODE -ne 0) {\r\n" +
                      "                & $wingetExe install --id $id --exact --source winget --silent --accept-package-agreements --accept-source-agreements\r\n" +
                      "            }\r\n" +
                      "            if ($LASTEXITCODE -ne 0) { Write-Host \"   [CANH BAO] Cai $id tra ve ma $LASTEXITCODE\" -ForegroundColor DarkYellow; $hasPostError = $true }\r\n" +
                      "        } else {\r\n" +
                      "            & $wingetExe install --id $id --exact --source winget --silent --accept-package-agreements --accept-source-agreements\r\n" +
                      "            if ($LASTEXITCODE -ne 0) { Write-Host \"   [CANH BAO] Cai $id tra ve ma $LASTEXITCODE\" -ForegroundColor DarkYellow; $hasPostError = $true }\r\n" +
                      "        }\r\n" +
                      "        if ($id -eq 'Google.Chrome') {\r\n" +
                      "            $chromePol = 'HKLM:\\SOFTWARE\\Policies\\Google\\Chrome'\r\n" +
                      "            if (-not (Test-Path $chromePol)) { New-Item -Path $chromePol -Force | Out-Null }\r\n" +
                      "            New-ItemProperty -Path $chromePol -Name 'ApplicationLocaleValue' -Value 'vi' -PropertyType String -Force | Out-Null\r\n" +
                      "        } elseif ($id -eq 'RARLab.WinRAR' -and $LASTEXITCODE -eq 0) {\r\n" +
                      "            $rarKey = @'\r\n" +
                      ImePresetConfig.WinRarLicenseKeyContent.TrimEnd() + "\r\n" +
                      "'@\r\n" +
                      "            foreach ($rarDir in @((Join-Path $env:ProgramFiles 'WinRAR'), (Join-Path ${env:ProgramFiles(x86)} 'WinRAR'))) {\r\n" +
                      "                if ($rarDir -and (Test-Path $rarDir)) {\r\n" +
                      "                    [System.IO.File]::WriteAllText((Join-Path $rarDir 'rarreg.key'), $rarKey, (New-Object System.Text.UTF8Encoding($false)))\r\n" +
                      "                }\r\n" +
                      "            }\r\n" +
                      "        }\r\n" +
                      "    }\r\n" +
                      "}\r\n"
                    : string.Empty) +
                officeBlock +
                internetGateEndBlock +
                (applyTechnicianTweaks
                    ? "if (Test-Path 'C:\\ProgramData\\Microsoft\\Windows\\Start Menu\\Programs\\Google Chrome.lnk') {\r\n" +
                      "    Remove-ItemProperty -Path 'HKCU:\\Software\\Microsoft\\Windows\\CurrentVersion\\Explorer\\Taskband' -Name 'Favorites','FavoritesResolve' -Force -ErrorAction SilentlyContinue\r\n" +
                      "    Stop-Process -Name 'explorer' -Force -ErrorAction SilentlyContinue\r\n" +
                      "}\r\n" +
                      "Write-Host '-> Dang kich hoat .NET Framework 3.5 (chay nen)...' -ForegroundColor Yellow\r\n" +
                      "Start-Process -FilePath 'DISM.exe' -ArgumentList '/Online /Enable-Feature /FeatureName:NetFx3 /All /NoRestart /Quiet /LogPath:C:\\Windows\\Temp\\LKPCGS-NetFx3.log' -WindowStyle Hidden -ErrorAction SilentlyContinue\r\n"
                    : string.Empty) +
                "try { Stop-Transcript | Out-Null } catch {}\r\n" +
                "Write-Host 'Hoan tat thiet lap Windows!' -ForegroundColor Green\r\n" +
                "if ($hasPostError) { Read-Host 'Co canh bao/loi khi cai ung dung (xem C:\\Windows\\Temp\\LKPCGS-PostInstall.log). Nhan Enter de dong' }\r\n" +
                "Remove-Item -Path $MyInvocation.MyCommand.Path -Force -ErrorAction SilentlyContinue\r\n";
            File.WriteAllText(appScriptPath, appScript);
        }

        var cmdPath = Path.Combine(scriptsDir, "SetupComplete.cmd");
        var psCleanup = requiresShrinkCleanup
            ? "Get-Volume | Where-Object { $_.FileSystemLabel -eq 'LKPCGS-STAGE' } | ForEach-Object { Get-Partition -DriveLetter $_.DriveLetter | Remove-Partition -Confirm:$false }; $os = Get-Partition -DriveLetter C; $max = (Get-PartitionSupportedSize -DiskNumber $os.DiskNumber -PartitionNumber $os.PartitionNumber).SizeMax; Resize-Partition -DiskNumber $os.DiskNumber -PartitionNumber $os.PartitionNumber -Size $max"
            : $"Get-PSDrive -PSProvider FileSystem | ForEach-Object {{ $p = Join-Path $_.Root '{stagingDirName}'; if (Test-Path $p) {{ Remove-Item $p -Recurse -Force -ErrorAction SilentlyContinue }} }}";

        var runOnceLine = needsFirstLogonScript
            ? "reg add \"HKLM\\SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\RunOnce\" /v \"LKPCGS_InstallBasicApps\" /t REG_SZ /d \"cmd.exe /c start \\\"Tools LKPCGS - Setup\\\" powershell.exe -NoProfile -ExecutionPolicy Bypass -File C:\\Windows\\Setup\\Scripts\\InstallBasicApps.ps1\" /f >nul 2>&1\r\n"
            : string.Empty;

        var script =
            "@echo off\r\n" +
            $"powershell -NoProfile -Command \"{psCleanup}\" >nul 2>&1\r\n" +
            runOnceLine +
            "del /f /q \"%~f0\" >nul 2>&1\r\n";
        File.WriteAllText(cmdPath, script);
    }

    private static async Task CleanupAfterAbortAsync(DeploymentPlan plan, CancellationToken cancellationToken)
    {
        if (plan.Staging.BcdEntryGuid is { } bcdGuid)
        {
            await RunToolAsync("bcdedit.exe", ["/delete", $"{{{bcdGuid:D}}}", "/f"], cancellationToken);
        }

        if (plan.Staging.RequiresShrinkCleanup)
        {
            var stageVol = DriveInfo.GetDrives().FirstOrDefault(d =>
            {
                try { return d.IsReady && string.Equals(d.VolumeLabel, "LKPCGS-STAGE", StringComparison.OrdinalIgnoreCase); }
                catch { return false; }
            });

            if (stageVol is not null)
            {
                var dpScript = $"select volume {stageVol.Name[0]}\r\ndelete partition override\r\nexit\r\n";
                var dpPath = Path.Combine(Path.GetTempPath(), $"lkpcgs-abort-{Guid.NewGuid():N}.txt");
                await File.WriteAllTextAsync(dpPath, dpScript, cancellationToken);
                try
                {
                    await RunToolAsync("diskpart.exe", ["/s", dpPath], cancellationToken);
                }
                finally
                {
                    if (File.Exists(dpPath))
                    {
                        File.Delete(dpPath);
                    }
                }
            }
        }
        else
        {
            var stagingDir = ResolveDirectoryAcrossMountedDrives(plan.Staging.StagedDirectoryName);
            if (stagingDir is not null)
            {
                try
                {
                    Directory.Delete(stagingDir, recursive: true);
                }
                catch
                {
                    // Best-effort cleanup of staging directory.
                }
            }
        }
    }

    private static async Task<bool> WaitForEscAbortAsync(
        int seconds,
        int diskNumber,
        string diskModel,
        CancellationToken cancellationToken)
    {
        Console.WriteLine();
        Console.WriteLine("=================================================================");
        Console.WriteLine($"  CHUAN BI XOA PHAN VUNG TREN DISK {diskNumber} ({diskModel})");
        Console.WriteLine($"  Bam phim [ESC] trong {seconds} giay de HUY va quay lai Windows cu...");
        Console.WriteLine("=================================================================");

        for (var remaining = seconds; remaining > 0; remaining--)
        {
            Console.Write($"\r  Tu dong tien hanh sau {remaining:00} giay... (Bam ESC de huy)   ");
            for (var tick = 0; tick < 10; tick++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                try
                {
                    if (!Console.IsInputRedirected && Console.KeyAvailable)
                    {
                        var key = Console.ReadKey(intercept: true);
                        if (key.Key == ConsoleKey.Escape)
                        {
                            return true;
                        }
                    }
                }
                catch
                {
                    // Console input unavailable.
                }

                await Task.Delay(100, cancellationToken);
            }
        }

        Console.WriteLine("\r  Het thoi gian cho — bat dau trien khai Windows...              ");
        return false;
    }

    private static async Task LoadWinPeDriversAsync(string driverDir, CancellationToken cancellationToken)
    {
        if (!Directory.Exists(driverDir))
        {
            return;
        }

        foreach (var inf in Directory.GetFiles(driverDir, "*.inf", SearchOption.AllDirectories))
        {
            await RunToolAsync("drvload.exe", [inf], cancellationToken);
        }
    }

    private static async Task<(string? ImagePath, IsoMountHelper.IsoMountSession? IsoSession)> ResolveInstallImageAsync(
        string sourcePath,
        CancellationToken cancellationToken)
    {
        var resolvedPath = ResolveAcrossMountedDrives(sourcePath);
        if (resolvedPath is null)
        {
            return (null, null);
        }

        if (resolvedPath.EndsWith(".wim", StringComparison.OrdinalIgnoreCase)
            || resolvedPath.EndsWith(".esd", StringComparison.OrdinalIgnoreCase))
        {
            return (resolvedPath, null);
        }

        if (!resolvedPath.EndsWith(".iso", StringComparison.OrdinalIgnoreCase))
        {
            return (null, null);
        }

        var session = await IsoMountHelper.MountOrExtractInstallImageAsync(resolvedPath, cancellationToken);
        return (session.InstallImagePath, session);
    }

    private static string? ResolveAcrossMountedDrives(string originalPath)
    {
        if (File.Exists(originalPath))
        {
            return originalPath;
        }

        // In WinPE, drive letters (e.g. D: -> E:) can shift; locate the exact relative path across all fixed drives.
        var root = Path.GetPathRoot(originalPath);
        if (string.IsNullOrWhiteSpace(root))
        {
            return null;
        }

        var relative = Path.GetRelativePath(root, originalPath);
        foreach (var drive in DriveInfo.GetDrives())
        {
            try
            {
                if (!drive.IsReady || drive.DriveType == DriveType.CDRom)
                {
                    continue;
                }

                var candidate = Path.Combine(drive.Name, relative);
                if (File.Exists(candidate))
                {
                    return candidate;
                }
            }
            catch
            {
                // Ignore unready drives.
            }
        }

        return null;
    }

    private static string? ResolveDirectoryAcrossMountedDrives(string relativeSubFolder)
    {
        foreach (var drive in DriveInfo.GetDrives())
        {
            try
            {
                if (!drive.IsReady || drive.DriveType == DriveType.CDRom)
                {
                    continue;
                }

                var candidate = Path.Combine(drive.Name, relativeSubFolder);
                if (Directory.Exists(candidate))
                {
                    return candidate;
                }
            }
            catch
            {
                // Ignore unready drives.
            }
        }

        return null;
    }

    private static async Task InjectWin11BypassAsync(string windowsRoot, CancellationToken cancellationToken)
    {
        var systemHive = Path.Combine(windowsRoot, "Windows", "System32", "config", "SYSTEM");
        if (!File.Exists(systemHive))
        {
            return;
        }

        const string mountKey = @"HKLM\LKPCGS_OFFLINE_SYS";
        Console.WriteLine("-> Dang nap Bypass Windows 11 (TPM 2.0 / Secure Boot / RAM / CPU) vao Windows moi...");
        var loadCode = await RunToolAsync("reg.exe", ["load", mountKey, systemHive], cancellationToken);
        if (loadCode != 0)
        {
            Console.WriteLine($"   [CANH BAO] Khong nap duoc offline SYSTEM hive (ma {loadCode}).");
            return;
        }

        try
        {
            var labConfig = $@"{mountKey}\Setup\LabConfig";
            string[] bypassNames =
            [
                "BypassTPMCheck",
                "BypassSecureBootCheck",
                "BypassRAMCheck",
                "BypassCPUCheck",
                "BypassStorageCheck",
                "BypassDiskCheck",
            ];
            foreach (var name in bypassNames)
            {
                await RunToolAsync("reg.exe", ["add", labConfig, "/v", name, "/t", "REG_DWORD", "/d", "1", "/f"], cancellationToken);
            }

            var moSetup = $@"{mountKey}\Setup\MoSetup";
            await RunToolAsync("reg.exe", ["add", moSetup, "/v", "AllowUpgradesWithUnsupportedTPMOrCPU", "/t", "REG_DWORD", "/d", "1", "/f"], cancellationToken);
            Console.WriteLine("   -> [OK] Da ghi day du LabConfig Bypass vao Windows moi.");
        }
        finally
        {
            await RunToolAsync("reg.exe", ["unload", mountKey], cancellationToken);
        }
    }

    private static async Task<string?> TryExtractWimLibAsync(CancellationToken cancellationToken)
    {
        try
        {
            var asm = typeof(WinPeDeploymentRunner).Assembly;
            var resNames = asm.GetManifestResourceNames();
            var exeRes = resNames.FirstOrDefault(n => n.EndsWith("wimlib-imagex.exe", StringComparison.OrdinalIgnoreCase));
            var dllRes = resNames.FirstOrDefault(n => n.EndsWith("libwim-15.dll", StringComparison.OrdinalIgnoreCase));
            if (exeRes is null || dllRes is null)
            {
                return null;
            }

            var outDir = Path.Combine(Path.GetTempPath(), "LKPCGS-WimLib");
            Directory.CreateDirectory(outDir);

            var exePath = Path.Combine(outDir, "wimlib-imagex.exe");
            var dllPath = Path.Combine(outDir, "libwim-15.dll");

            await ExtractResourceIfNeededAsync(asm, exeRes, exePath, cancellationToken);
            await ExtractResourceIfNeededAsync(asm, dllRes, dllPath, cancellationToken);
            return File.Exists(exePath) && File.Exists(dllPath) ? exePath : null;
        }
        catch
        {
            return null;
        }
    }

    private static async Task ExtractResourceIfNeededAsync(
        System.Reflection.Assembly asm,
        string resourceName,
        string targetPath,
        CancellationToken cancellationToken)
    {
        await using var stream = asm.GetManifestResourceStream(resourceName);
        if (stream is null)
        {
            return;
        }

        if (File.Exists(targetPath) && new FileInfo(targetPath).Length == stream.Length)
        {
            return;
        }

        await using var fs = new FileStream(targetPath, FileMode.Create, FileAccess.Write, FileShare.None, 81920, useAsync: true);
        await stream.CopyToAsync(fs, cancellationToken);
    }

    private static async Task<int> RunImageApplyWithProgressAsync(
        string fileName,
        IReadOnlyList<string> args,
        CancellationToken cancellationToken)
    {
        var psi = new ProcessStartInfo
        {
            FileName = fileName,
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true,
        };
        foreach (var arg in args)
        {
            psi.ArgumentList.Add(arg);
        }

        using var proc = Process.Start(psi);
        if (proc is null)
        {
            return -1;
        }

        var lastReportedBucket = -1;
        var percentRegex = new System.Text.RegularExpressions.Regex(@"(\d+(?:\.\d+)?)\s*%");

        async Task PumpStreamAsync(StreamReader reader)
        {
            var buf = new char[256];
            var line = new System.Text.StringBuilder();
            while (true)
            {
                var read = await reader.ReadAsync(buf, cancellationToken);
                if (read <= 0)
                {
                    break;
                }

                for (var i = 0; i < read; i++)
                {
                    var ch = buf[i];
                    if (ch == '\r' || ch == '\n')
                    {
                        if (line.Length > 0)
                        {
                            var text = line.ToString().Trim();
                            line.Clear();
                            var match = percentRegex.Match(text);
                            if (match.Success && double.TryParse(
                                    match.Groups[1].Value,
                                    System.Globalization.NumberStyles.Float,
                                    System.Globalization.CultureInfo.InvariantCulture,
                                    out var pct))
                            {
                                var bucket = (int)(pct / 5.0) * 5;
                                if (bucket > lastReportedBucket && bucket <= 100)
                                {
                                    lastReportedBucket = bucket;
                                    Console.WriteLine($"      -> Tien trinh bung anh: {bucket}%");
                                }
                            }
                        }
                    }
                    else
                    {
                        line.Append(ch);
                    }
                }
            }
        }

        await Task.WhenAll(
            PumpStreamAsync(proc.StandardOutput),
            PumpStreamAsync(proc.StandardError),
            proc.WaitForExitAsync(cancellationToken));

        return proc.ExitCode;
    }

    private static async Task<int> RunToolAsync(string fileName, IReadOnlyList<string> args, CancellationToken cancellationToken)
    {
        var psi = new ProcessStartInfo
        {
            FileName = fileName,
            UseShellExecute = false,
            CreateNoWindow = true,
        };
        foreach (var arg in args)
        {
            psi.ArgumentList.Add(arg);
        }

        using var proc = Process.Start(psi);
        if (proc is null)
        {
            return -1;
        }

        await proc.WaitForExitAsync(cancellationToken);
        return proc.ExitCode;
    }
}
