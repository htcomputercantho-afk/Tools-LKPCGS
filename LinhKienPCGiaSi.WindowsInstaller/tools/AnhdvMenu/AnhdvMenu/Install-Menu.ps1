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
        $headers = @{ 'User-Agent' = 'Tools-LKPCGS-AnhdvMenu' }
        $release = Invoke-RestMethod -Uri "https://api.github.com/repos/$githubRepo/releases/latest" -Headers $headers -TimeoutSec 3 -ErrorAction Stop
        $latestTag = ($release.tag_name | Out-String).Trim()
        $currentTag = if (Test-Path $versionFile) { (Get-Content $versionFile -Raw).Trim() } else { '' }
        $zipAsset = $release.assets | Where-Object { $_.name -eq 'Tools-LKPCGS-Anhdv-Menu.zip' } | Select-Object -First 1

        if ($zipAsset -and $latestTag -and ($latestTag -ne $currentTag)) {
            Write-Host "-> Phat hien ban cap nhat moi ($latestTag) tren GitHub! Dang tai ve..." -ForegroundColor Yellow
            $zipTmp = Join-Path $env:TEMP ('LKPCGS_AnhdvMenu_' + [Guid]::NewGuid().ToString('N').Substring(0, 8) + '.zip')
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

$foundAppsDir = $null
$bootDiskNumber = $null
$bootDriveLetter = $null
$tempAssigned = $null

function Find-AppsOnMounted {
    foreach ($d in [System.IO.DriveInfo]::GetDrives()) {
        if (-not $d.IsReady) { continue }
        $xml = Join-Path $d.RootDirectory.FullName 'Apps\Windows.xml'
        if (Test-Path $xml) { return (Join-Path $d.RootDirectory.FullName 'Apps') }
    }
    return $null
}

try {
    Write-Host '-> Dang tim phan vung Anhdv Boot (ke ca phan vung dang bi an)...' -ForegroundColor Cyan
    $foundAppsDir = Find-AppsOnMounted
    if ($foundAppsDir) {
        $bootDriveLetter = $foundAppsDir[0]
        $bootDiskNumber = (Get-Partition -DriveLetter $bootDriveLetter -ErrorAction SilentlyContinue).DiskNumber
    }

    if (-not $foundAppsDir) {
        $used = [System.IO.DriveInfo]::GetDrives() | ForEach-Object { $_.Name[0].ToString().ToUpperInvariant() }
        $free = ([char[]](68..90) | ForEach-Object { $_.ToString() } | Where-Object { $used -notcontains $_ } | Select-Object -Last 1)
        if (-not $free) { throw 'Khong con ky tu o dia trong.' }

        $hidden = Get-Partition -ErrorAction SilentlyContinue | Where-Object {
            (-not $_.DriveLetter -or $_.DriveLetter -eq [char]0) -and $_.Size -ge 500MB -and $_.Type -ne 'Reserved'
        }
        foreach ($part in $hidden) {
            $ap = "$free`:\"
            try {
                Add-PartitionAccessPath -DiskNumber $part.DiskNumber -PartitionNumber $part.PartitionNumber -AccessPath $ap -ErrorAction Stop
                Start-Sleep -Milliseconds 400
                if (Test-Path (Join-Path $ap 'Apps\Windows.xml')) {
                    $foundAppsDir = Join-Path $ap 'Apps'
                    $bootDiskNumber = $part.DiskNumber
                    $bootDriveLetter = $free[0]
                    $tempAssigned = @{ DiskNumber = $part.DiskNumber; PartitionNumber = $part.PartitionNumber; AccessPath = $ap }
                    Write-Host "   Da tim thay phan vung Boot an -> tam gan o $free`:" -ForegroundColor Yellow
                    break
                }
                Remove-PartitionAccessPath -DiskNumber $part.DiskNumber -PartitionNumber $part.PartitionNumber -AccessPath $ap -ErrorAction SilentlyContinue
            } catch {}
        }
    }

    if (-not $foundAppsDir) {
        throw 'Khong tim thay Apps\Windows.xml cua Anhdv Boot tren bat ky o dia nao.'
    }

    # If run from a PC local drive, automatically copy Tools-LKPCGS-PE.exe (and Tools-LKPCGS.exe if present) to USB DATA\MyTools\
    if ($null -ne $bootDiskNumber) {
        $srcDiskNumber = (Get-Partition -DriveLetter $rootToolsDir[0] -ErrorAction SilentlyContinue).DiskNumber
        if ($null -ne $srcDiskNumber -and $srcDiskNumber -ne $bootDiskNumber) {
            $usbDataPart = Get-Partition -DiskNumber $bootDiskNumber -ErrorAction SilentlyContinue |
                Where-Object { $_.DriveLetter -and $_.DriveLetter -ne [char]0 -and $_.DriveLetter -ne $bootDriveLetter } |
                Select-Object -First 1
            if ($usbDataPart) {
                $usbMyTools = "$($usbDataPart.DriveLetter):\MyTools"
                foreach ($exeName in @('Tools-LKPCGS-PE.exe', 'Tools-LKPCGS.exe')) {
                    $srcExe = Join-Path $rootToolsDir $exeName
                    if (Test-Path $srcExe) {
                        New-Item -ItemType Directory -Path $usbMyTools -Force | Out-Null
                        Write-Host "-> Dang chep $exeName vao $usbMyTools..." -ForegroundColor Cyan
                        Copy-Item $srcExe (Join-Path $usbMyTools $exeName) -Force
                    }
                }
            }
        }
    }

    $destDir = Join-Path $foundAppsDir 'LKPCGS'
    New-Item -ItemType Directory -Path $destDir -Force | Out-Null

    $driveRoot = [System.IO.Path]::GetPathRoot($rootToolsDir)
    $relFolder = $rootToolsDir.Substring($driveRoot.Length).Trim('\')
    $relExePath = if ([string]::IsNullOrWhiteSpace($relFolder)) { 'Tools-LKPCGS-PE.exe' } else { "$relFolder\Tools-LKPCGS-PE.exe" }

    $launcherContent = @"
@echo off
for %%d in (C D E F G H I J K L M N O P Q R S T U V W Y Z) do (
    if exist "%%d:\$relExePath" (
        start "" "%%d:\$relExePath"
        exit /b 0
    )
)
for %%d in (C D E F G H I J K L M N O P Q R S T U V W Y Z) do (
    if exist "%%d:\MyTools\Tools-LKPCGS-PE.exe" (
        start "" "%%d:\MyTools\Tools-LKPCGS-PE.exe"
        exit /b 0
    )
    if exist "%%d:\Tools-LKPCGS-PE.exe" (
        start "" "%%d:\Tools-LKPCGS-PE.exe"
        exit /b 0
    )
    for /d %%p in ("%%d:\*") do (
        if exist "%%p\Tools-LKPCGS-PE.exe" (
            start "" "%%p\Tools-LKPCGS-PE.exe"
            exit /b 0
        )
    )
)
echo Khong tim thay Tools-LKPCGS-PE.exe tren bat ky o dia nao!
pause
"@
    [System.IO.File]::WriteAllText((Join-Path $destDir 'Launch-LKPCGS.cmd'), $launcherContent, [System.Text.Encoding]::ASCII)
    Copy-Item (Join-Path $scriptDir 'LKPCGS.ico') $destDir -Force

    $xmlPath = Join-Path $foundAppsDir 'Windows.xml'
    $bytes = [System.IO.File]::ReadAllBytes($xmlPath)
    $hasBom = ($bytes.Length -ge 3 -and $bytes[0] -eq 0xEF -and $bytes[1] -eq 0xBB -and $bytes[2] -eq 0xBF)
    $enc = New-Object System.Text.UTF8Encoding($hasBom)
    $text = $enc.GetString($bytes)
    if ($hasBom) { $text = $text.TrimStart([char]0xFEFF) }

    if ($text -match 'Tools LKPCGS') {
        Write-Host '[OK] Muc Tools LKPCGS da co san trong menu Apps!' -ForegroundColor Green
    } else {
        $entry = "`t`t<file name=`"Tools LKPCGS`">`r`n`t`t`t<path>LKPCGS\Launch-LKPCGS.cmd</path>`r`n`t`t`t<icon>LKPCGS\LKPCGS.ico</icon>`r`n`t`t</file>`r`n"
        $marker = "`t<files>`r`n"
        $idx = $text.IndexOf($marker)
        if ($idx -lt 0) { throw 'Khong tim thay the <files> trong Windows.xml.' }
        $newText = $text.Insert($idx + $marker.Length, $entry)
        [xml]$null = $newText
        [System.IO.File]::WriteAllText($xmlPath, $newText, $enc)
        Write-Host '[HOAN TAT] Da them Tools LKPCGS vao menu Apps Anhdv thanh cong!' -ForegroundColor Green
    }
}
finally {
    if ($tempAssigned) {
        Write-Host "-> Dang an lai phan vung Boot ($($tempAssigned.AccessPath))..." -ForegroundColor Cyan
        Remove-PartitionAccessPath -DiskNumber $tempAssigned.DiskNumber -PartitionNumber $tempAssigned.PartitionNumber -AccessPath $tempAssigned.AccessPath -ErrorAction SilentlyContinue
    }
}
