using System.Management;
using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace LinhKienPCGiaSi.WindowsInstaller.Infrastructure.Hardware;

/// <summary>
/// Detects Windows 11 hardware compatibility (TPM 2.0 + UEFI Secure Boot) across both full Windows and WinPE.
/// </summary>
public static class Win11HardwareChecker
{
    public sealed record Result(bool NeedBypass, string StatusText, bool IsSupported);

    public static Result Detect()
    {
        var hasSecureBoot = DetectSecureBootEnabled();
        var hasTpm20 = DetectTpm20Present();

        if (hasSecureBoot && hasTpm20)
        {
            return new Result(false, "Phần cứng hỗ trợ chuẩn Win 11 (TPM 2.0 + Secure Boot)", true);
        }

        var missing = new List<string>();
        if (!hasTpm20)
        {
            missing.Add("TPM 2.0");
        }
        if (!hasSecureBoot)
        {
            missing.Add("Secure Boot đang tắt/không hỗ trợ");
        }

        return new Result(true, $"Phát hiện: {string.Join(" & ", missing)} — đã tự bật Bypass", false);
    }

    private static bool DetectSecureBootEnabled()
    {
        try
        {
            using var sbKey = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\SecureBoot\State");
            if (sbKey?.GetValue("UEFISecureBootEnabled") is int sbVal)
            {
                return sbVal == 1;
            }
        }
        catch
        {
            // Ignore registry errors in restricted environments.
        }

        try
        {
            byte val = 0;
            var read = GetFirmwareEnvironmentVariableW(
                "SecureBoot",
                "{8be4df61-93ca-11d2-aa0d-00e098032b8c}",
                ref val,
                1);
            if (read > 0)
            {
                return val == 1;
            }
        }
        catch
        {
            // Ignore UEFI variable errors on Legacy BIOS.
        }

        return false;
    }

    private static bool DetectTpm20Present()
    {
        // 1. TBS API (works in WinPE even when MicrosoftTpm WMI provider is stripped)
        try
        {
            var info = new TbsDeviceInfo { StructVersion = 1 };
            var hr = Tbsi_GetDeviceInfo((uint)Marshal.SizeOf<TbsDeviceInfo>(), ref info);
            if (hr == 0 && info.TpmVersion == 2)
            {
                return true;
            }
        }
        catch
        {
            // Ignore if tbs.dll is unavailable.
        }

        // 2. WMI Win32_Tpm (standard Windows)
        try
        {
            using var searcher = new ManagementObjectSearcher(
                @"root\CIMV2\Security\MicrosoftTpm",
                "SELECT SpecVersion, IsEnabled_InitialValue, IsActivated_InitialValue FROM Win32_Tpm");
            foreach (var obj in searcher.Get())
            {
                var spec = obj["SpecVersion"]?.ToString() ?? string.Empty;
                var enabled = obj["IsEnabled_InitialValue"] as bool? ?? false;
                var activated = obj["IsActivated_InitialValue"] as bool? ?? false;
                if (enabled && activated && spec.StartsWith("2.0", StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }
        }
        catch
        {
            // Ignore if MicrosoftTpm WMI namespace is unavailable (common in WinPE).
        }

        // 3. Kernel-enumerated ACPI TPM 2.0 device in Registry
        try
        {
            using var msftTpm = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Enum\ACPI\MSFT0101");
            if (msftTpm is not null && msftTpm.SubKeyCount > 0)
            {
                return true;
            }

            using var acpiTpm2 = Registry.LocalMachine.OpenSubKey(@"HARDWARE\ACPI\TPM2");
            if (acpiTpm2 is not null)
            {
                return true;
            }
        }
        catch
        {
            // Ignore registry errors.
        }

        return false;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct TbsDeviceInfo
    {
        public uint StructVersion;
        public uint TpmVersion;
        public uint TpmInterfaceType;
        public uint TpmImpRevision;
    }

    [DllImport("tbs.dll", ExactSpelling = true)]
    private static extern uint Tbsi_GetDeviceInfo(uint size, ref TbsDeviceInfo info);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern uint GetFirmwareEnvironmentVariableW(string lpName, string lpGuid, ref byte pBuffer, uint nSize);
}
