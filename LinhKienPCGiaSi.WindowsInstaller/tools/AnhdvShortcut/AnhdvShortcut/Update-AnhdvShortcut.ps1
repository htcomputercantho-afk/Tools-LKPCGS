param(
    [switch]$SkipSelfUpdate
)

$ErrorActionPreference = 'Stop'

$scriptDir = Split-Path -Parent $MyInvocation.MyCommand.Path
$rootToolsDir = Split-Path -Parent $scriptDir
$versionFile = Join-Path $scriptDir 'version.txt'
$githubRepo = 'htcomputercantho-afk/Tools-LKPCGS'

if (-not $SkipSelfUpdate) {
    try {
        [Net.ServicePointManager]::SecurityProtocol = [Net.SecurityProtocolType]::Tls12
        $headers = @{ 'User-Agent' = 'Tools-LKPCGS-AnhdvShortcut' }
        $release = Invoke-RestMethod -Uri "https://api.github.com/repos/$githubRepo/releases/latest" -Headers $headers -TimeoutSec 3 -ErrorAction Stop
        $latestTag = ($release.tag_name | Out-String).Trim()
        $currentTag = if (Test-Path $versionFile) { (Get-Content $versionFile -Raw).Trim() } else { '' }
        $zipAsset = $release.assets | Where-Object { $_.name -eq 'Tools-LKPCGS-Anhdv-Shortcut.zip' } | Select-Object -First 1

        if ($zipAsset -and $latestTag -and ($latestTag -ne $currentTag)) {
            Write-Host "-> Phat hien ban cap nhat moi ($latestTag) tren GitHub! Dang tai ve..." -ForegroundColor Yellow
            $zipTmp = Join-Path $env:TEMP ('LKPCGS_AnhdvKit_' + [Guid]::NewGuid().ToString('N').Substring(0, 8) + '.zip')
            Invoke-WebRequest -Uri $zipAsset.browser_download_url -OutFile $zipTmp -UseBasicParsing -TimeoutSec 20 -ErrorAction Stop
            Expand-Archive -Path $zipTmp -DestinationPath $rootToolsDir -Force
            Remove-Item $zipTmp -Force -ErrorAction SilentlyContinue
            [System.IO.File]::WriteAllText($versionFile, $latestTag, [System.Text.Encoding]::ASCII)
            Write-Host "-> Da cap nhat len $latestTag! Dang chay lai ban moi..." -ForegroundColor Green
            & powershell -NoProfile -ExecutionPolicy Bypass -File $MyInvocation.MyCommand.Path -SkipSelfUpdate
            exit $LASTEXITCODE
        }
    }
    catch {
        # Offline or GitHub unreachable: continue with local script silently.
    }
}

$wimLibExe = Join-Path $scriptDir 'wimlib-imagex.exe'
$iconSrc = Join-Path $scriptDir 'AppIcon.ico'

if (-not (Test-Path $wimLibExe)) {
    throw "Khong tim thay wimlib-imagex.exe tai: $wimLibExe"
}
if (-not (Test-Path $iconSrc)) {
    throw "Khong tim thay AppIcon.ico tai: $iconSrc"
}

$wimNames = @('w11pe64.wim', 'w10pe64.wim', 'w11pe.wim')
$foundWimPath = $null
$tempAssigned = $null

function Find-WimOnMountedDrives {
    foreach ($d in [System.IO.DriveInfo]::GetDrives()) {
        if (-not $d.IsReady) { continue }
        foreach ($name in $wimNames) {
            $candidate = Join-Path $d.RootDirectory.FullName ("WIM\$name")
            if (Test-Path $candidate) {
                return $candidate
            }
        }
    }
    return $null
}

try {
    Write-Host '-> Dang tim phan vung Anhdv Boot (ke ca phan vung dang bi an)...' -ForegroundColor Cyan
    $foundWimPath = Find-WimOnMountedDrives

    if (-not $foundWimPath) {
        $usedLetters = [System.IO.DriveInfo]::GetDrives() | ForEach-Object { $_.Name[0].ToString().ToUpperInvariant() }
        $freeLetter = ([char[]](68..90) | ForEach-Object { $_.ToString() } | Where-Object { $usedLetters -notcontains $_ } | Select-Object -Last 1)
        if (-not $freeLetter) {
            throw 'Khong con ky tu o dia trong de tam mo phan vung Boot an.'
        }

        $hiddenParts = Get-Partition -ErrorAction SilentlyContinue | Where-Object {
            (-not $_.DriveLetter -or $_.DriveLetter -eq [char]0) -and
            $_.Size -ge 500MB -and
            $_.Type -ne 'Reserved'
        }

        foreach ($part in $hiddenParts) {
            $accessPath = "$freeLetter`:\"
            try {
                Add-PartitionAccessPath -DiskNumber $part.DiskNumber -PartitionNumber $part.PartitionNumber -AccessPath $accessPath -ErrorAction Stop
                Start-Sleep -Milliseconds 400
                foreach ($name in $wimNames) {
                    $candidate = Join-Path $accessPath ("WIM\$name")
                    if (Test-Path $candidate) {
                        $foundWimPath = $candidate
                        $tempAssigned = @{
                            DiskNumber = $part.DiskNumber
                            PartitionNumber = $part.PartitionNumber
                            AccessPath = $accessPath
                        }
                        Write-Host "   Da tim thay phan vung Boot an -> tam gan o $freeLetter`:" -ForegroundColor Yellow
                        break
                    }
                }
                if ($foundWimPath) { break }
                Remove-PartitionAccessPath -DiskNumber $part.DiskNumber -PartitionNumber $part.PartitionNumber -AccessPath $accessPath -ErrorAction SilentlyContinue
            }
            catch {
                # Skip partitions that cannot be mounted.
            }
        }
    }

    if (-not $foundWimPath) {
        throw 'Khong tim thay file WIM cua Anhdv Boot (WIM\w11pe64.wim) tren bat ky o dia nao.'
    }

    Write-Host "-> Muc tieu: $foundWimPath" -ForegroundColor Green

    $stageDir = Join-Path $env:TEMP ('LKPCGS_Anhdv_' + [Guid]::NewGuid().ToString('N').Substring(0, 8))
    New-Item -ItemType Directory -Path $stageDir -Force | Out-Null

    try {
        $launcherPath = Join-Path $stageDir 'Launch-LKPCGS.cmd'
        $launcherContent = @"
@echo off
for %%d in (C D E F G H I J K L M N O P Q R S T U V W Y Z) do (
    if exist "%%d:\MyTools\Tools-LKPCGS-PE.exe" (
        start "" "%%d:\MyTools\Tools-LKPCGS-PE.exe"
        exit /b 0
    )
)
echo Khong tim thay MyTools\Tools-LKPCGS-PE.exe tren bat ky o dia nao!
pause
"@
        [System.IO.File]::WriteAllText($launcherPath, $launcherContent, [System.Text.Encoding]::ASCII)

        $lnkPath = Join-Path $stageDir 'Tools LKPCGS.lnk'
        $wsh = New-Object -ComObject WScript.Shell
        $sc = $wsh.CreateShortcut($lnkPath)
        $sc.TargetPath = 'X:\Windows\System32\cmd.exe'
        $sc.Arguments = '/c X:\Windows\System32\Launch-LKPCGS.cmd'
        $sc.WorkingDirectory = 'X:\Windows\System32'
        $sc.IconLocation = 'X:\Windows\System32\LKPCGS.ico,0'
        $sc.WindowStyle = 7
        $sc.Description = 'Tools LKPCGS - WinPE Installer & Rescue'
        $sc.Save()

        $cmdFile = Join-Path $stageDir 'wimlib-commands.txt'
        $cmds = @"
add "$launcherPath" "\Windows\System32\Launch-LKPCGS.cmd"
add "$iconSrc" "\Windows\System32\LKPCGS.ico"
add "$lnkPath" "\Users\Public\Desktop\Tools LKPCGS.lnk"
"@
        [System.IO.File]::WriteAllText($cmdFile, $cmds, (New-Object System.Text.UTF8Encoding($false)))

        Write-Host '-> Dang chen shortcut Tools LKPCGS vao WIM bang wimlib-imagex...' -ForegroundColor Cyan
        Get-Content $cmdFile -Raw | & $wimLibExe update $foundWimPath 1
        if ($LASTEXITCODE -ne 0) {
            throw "wimlib-imagex update that bai voi ma loi $LASTEXITCODE"
        }

        Write-Host '[HOAN TAT] Da them icon Tools LKPCGS ra Desktop cua Anhdv Boot thanh cong!' -ForegroundColor Green
    }
    finally {
        if (Test-Path $stageDir) {
            Remove-Item $stageDir -Recurse -Force -ErrorAction SilentlyContinue
        }
    }
}
finally {
    if ($tempAssigned) {
        Write-Host "-> Dang an lai phan vung Boot ($($tempAssigned.AccessPath))..." -ForegroundColor Cyan
        Remove-PartitionAccessPath -DiskNumber $tempAssigned.DiskNumber -PartitionNumber $tempAssigned.PartitionNumber -AccessPath $tempAssigned.AccessPath -ErrorAction SilentlyContinue
    }
}
