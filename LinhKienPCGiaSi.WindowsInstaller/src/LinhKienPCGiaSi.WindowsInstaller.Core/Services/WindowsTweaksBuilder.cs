namespace LinhKienPCGiaSi.WindowsInstaller.Core.Services;

/// <summary>
/// Generates the first-logon PowerShell script that applies the technician's curated Windows
/// UI, performance, power, pagefile, Explorer, .NET 3.5, and OneDrive-removal configuration.
/// </summary>
public static class WindowsTweaksBuilder
{
    public static string BuildPowerShellBlock() => """
        Write-Host '=== Linh Kien PC Gia Si: Dang ap dung bo tinh chinh Windows chuan ky thuat ===' -ForegroundColor Cyan

        function Set-RegValue($Path, $Name, $Value, $Type = 'DWord') {
            try {
                if (-not (Test-Path $Path)) { New-Item -Path $Path -Force -ErrorAction Stop | Out-Null }
                New-ItemProperty -Path $Path -Name $Name -Value $Value -PropertyType $Type -Force -ErrorAction Stop | Out-Null
            } catch {}
        }

        # 0. Ensure Windows Update internet access is unlocked (in case OOBE blocked it temporarily)
        Remove-ItemProperty -Path 'HKLM:\SOFTWARE\Policies\Microsoft\Windows\WindowsUpdate' -Name 'DoNotConnectToWindowsUpdateInternetLocations' -Force -ErrorAction SilentlyContinue

        # 1. Taskbar: Search icon only, Touch keyboard Always, Hide Task View & Widgets (via Policy to avoid Win11 UCPD lock on TaskbarDa)
        Set-RegValue 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Search' 'SearchboxTaskbarMode' 1
        Set-RegValue 'HKCU:\Software\Microsoft\TabletTip\1.7' 'TipbandDesiredVisibility' 1
        Set-RegValue 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced' 'ShowTaskViewButton' 0
        Set-RegValue 'HKLM:\SOFTWARE\Policies\Microsoft\Dsh' 'AllowNewsAndInterests' 0

        # 2. Colors: Custom (Windows Dark, App Light) + Blue Accent (#0063B1) on Start/Taskbar & Title bars
        Set-RegValue 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize' 'SystemUsesLightTheme' 0
        Set-RegValue 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize' 'AppsUseLightTheme' 1
        Set-RegValue 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize' 'ColorPrevalence' 1
        Set-RegValue 'HKCU:\Software\Microsoft\Windows\DWM' 'ColorPrevalence' 1
        Set-RegValue 'HKCU:\Software\Microsoft\Windows\DWM' 'AccentColor' 0xffb16300
        Set-RegValue 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Explorer\Accent' 'AccentColorMenu' 0xffb16300

        # 3. Desktop Icons: Show This PC, User Files, Network, Recycle Bin, Control Panel + Small Icons (32px)
        $deskIcons = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Explorer\HideDesktopIcons\NewStartPanel'
        @(
            '{20D04FE0-3AEA-1069-A2D8-08002B30309D}',
            '{59031a47-3f72-44a7-89c5-5595fe6b30ee}',
            '{F02C1A0D-BE21-4350-88B0-7367FC96EF3C}',
            '{645FF040-5081-101B-9F08-00AA002F954E}',
            '{5399E694-6CE5-4D6C-8FCE-1D8870FDCBA0}'
        ) | ForEach-Object { Set-RegValue $deskIcons $_ 0 }
        Set-RegValue 'HKCU:\Software\Microsoft\Windows\Shell\Bags\1\Desktop' 'IconSize' 32

        # 4. Start Menu: Disable recommendations
        Set-RegValue 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced' 'Start_IrisRecommendations' 0

        # 5. File Explorer: Show extensions, Open to This PC, Enable Preview pane (and disable Details pane without touching Control Panel Sizer)
        Set-RegValue 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced' 'HideFileExt' 0
        Set-RegValue 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced' 'LaunchTo' 1
        Set-RegValue 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced' 'ShowPreviewHandlers' 1
        Set-RegValue 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Explorer\Modules\GlobalSettings\DetailsContainer' 'DetailsContainer' ([byte[]](0x02,0x00,0x00,0x00,0x01,0x00,0x00,0x00)) 'Binary'

        # 6. Developer Mode = On
        Set-RegValue 'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\AppModelUnlock' 'AllowDevelopmentWithoutDevLicense' 1

        # 7. UAC: Never notify
        $uac = 'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\System'
        Set-RegValue $uac 'ConsentPromptBehaviorAdmin' 0
        Set-RegValue $uac 'PromptOnSecureDesktop' 0

        # 8. Power Plan: High performance + Display/Sleep = Never
        powercfg /setactive 8c5e7fda-e8bf-4a96-9a85-a6e23a8c635c 2>$null
        powercfg /change monitor-timeout-ac 0 2>$null
        powercfg /change monitor-timeout-dc 0 2>$null
        powercfg /change standby-timeout-ac 0 2>$null
        powercfg /change standby-timeout-dc 0 2>$null

        # 9. Visual Effects (Custom smooth preset via SystemParametersInfoW + Registry)
        Set-RegValue 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Explorer\VisualEffects' 'VisualFXSetting' 3
        Set-RegValue 'HKCU:\Control Panel\Desktop' 'DragFullWindows' '1' 'String'
        Set-RegValue 'HKCU:\Control Panel\Desktop' 'FontSmoothing' '2' 'String'
        Set-RegValue 'HKCU:\Control Panel\Desktop\WindowMetrics' 'MinAnimate' '0' 'String'
        Set-RegValue 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced' 'TaskbarAnimations' 0
        Set-RegValue 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced' 'IconsOnly' 0
        Set-RegValue 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced' 'ListviewAlphaSelect' 1
        Set-RegValue 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced' 'ListviewShadow' 1
        Set-RegValue 'HKCU:\Software\Microsoft\Windows\DWM' 'AlwaysHibernateThumbnails' 0
        Set-RegValue 'HKCU:\Software\Microsoft\Windows\DWM' 'EnableAeroPeek' 1
        try {
            Add-Type -TypeDefinition 'using System; using System.Runtime.InteropServices; [StructLayout(LayoutKind.Sequential)] public struct LkpcgsAnimInfo { public uint cbSize; public int iMinAnimate; } public static class LkpcgsSpi { [DllImport("user32.dll")] public static extern bool SystemParametersInfo(uint a, uint b, IntPtr c, uint d); [DllImport("user32.dll", EntryPoint = "SystemParametersInfoW")] public static extern bool SetAnim(uint a, uint b, ref LkpcgsAnimInfo c, uint d); }' -ErrorAction SilentlyContinue
            $anim = New-Object LkpcgsAnimInfo
            $anim.cbSize = 8
            $anim.iMinAnimate = 0
            [LkpcgsSpi]::SetAnim(0x0049, 8, [ref]$anim, 3) | Out-Null # Animate windows when minimizing and maximizing = Off
            [LkpcgsSpi]::SystemParametersInfo(0x1003, 0, [IntPtr]0, 3) | Out-Null # MenuAnimation = Off
            [LkpcgsSpi]::SystemParametersInfo(0x1005, 0, [IntPtr]1, 3) | Out-Null # ComboBoxAnimation = On
            [LkpcgsSpi]::SystemParametersInfo(0x1007, 0, [IntPtr]1, 3) | Out-Null # ListBoxSmoothScrolling = On
            [LkpcgsSpi]::SystemParametersInfo(0x1015, 0, [IntPtr]0, 3) | Out-Null # SelectionFade = Off
            [LkpcgsSpi]::SystemParametersInfo(0x1017, 0, [IntPtr]0, 3) | Out-Null # ToolTipAnimation = Off
            [LkpcgsSpi]::SystemParametersInfo(0x101B, 0, [IntPtr]0, 3) | Out-Null # CursorShadow = Off
            [LkpcgsSpi]::SystemParametersInfo(0x1025, 0, [IntPtr]0, 3) | Out-Null # DropShadow = Off
            [LkpcgsSpi]::SystemParametersInfo(0x1043, 0, [IntPtr]0, 3) | Out-Null # ClientAreaAnimation = Off
        } catch {}

        # 10. Virtual Memory (Pagefile C:\ 4096 - 8192 MB)
        Set-RegValue 'HKLM:\SYSTEM\CurrentControlSet\Control\Session Manager\Memory Management' 'PagingFiles' @('C:\pagefile.sys 4096 8192') 'MultiString'

        # 11. Startup and Recovery: Timeout 0, disable CrashControl LogEvent & AutoReboot
        bcdedit /timeout 0 2>$null
        Set-RegValue 'HKLM:\SYSTEM\CurrentControlSet\Control\CrashControl' 'LogEvent' 0
        Set-RegValue 'HKLM:\SYSTEM\CurrentControlSet\Control\CrashControl' 'AutoReboot' 0

        # 12. Uninstall OneDrive cleanly
        Stop-Process -Name 'OneDrive' -Force -ErrorAction SilentlyContinue
        @("$env:SystemRoot\System32\OneDriveSetup.exe", "$env:SystemRoot\SysWOW64\OneDriveSetup.exe") | ForEach-Object {
            if (Test-Path $_) { Start-Process -FilePath $_ -ArgumentList '/uninstall' -Wait -NoNewWindow -ErrorAction SilentlyContinue }
        }
        Remove-ItemProperty -Path 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Run' -Name 'OneDrive' -ErrorAction SilentlyContinue

        # 14. Turn off Smart App Control (0 = Off)
        Set-RegValue 'HKLM:\SYSTEM\CurrentControlSet\Control\CI\Policy' 'VerifiedAndReputablePolicyState' 0
        if (Test-Path "$env:SystemRoot\System32\citool.exe") { Start-Process -FilePath "$env:SystemRoot\System32\citool.exe" -ArgumentList '--refresh' -WindowStyle Hidden -ErrorAction SilentlyContinue }

        """ + ServiceOptimizationCatalog.BuildPowerShellDisableBlock() + """
        # Refresh Explorer so Taskbar/Desktop icons reflect changes immediately
        Stop-Process -Name 'explorer' -Force -ErrorAction SilentlyContinue
        """;
}
