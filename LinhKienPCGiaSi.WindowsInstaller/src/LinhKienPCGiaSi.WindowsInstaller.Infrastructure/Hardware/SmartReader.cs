using System.Buffers.Binary;
using System.Management;
using System.Numerics;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace LinhKienPCGiaSi.WindowsInstaller.Infrastructure.Hardware;

internal readonly record struct SmartMetrics(
    int? HealthPercent,
    int? TemperatureCelsius,
    int? PowerOnHours,
    long? TotalReadBytes,
    long? TotalWrittenBytes);

/// <summary>
/// Read-only S.M.A.R.T reader:
/// - NVMe drives via Windows IOCTL_STORAGE_QUERY_PROPERTY (Log Page 02h, GENERIC_READ only).
/// - SATA drives via read-only WMI MSStorageDriver_ATAPISmartData (root\wmi).
/// </summary>
internal static partial class SmartReader
{
    private const uint GenericRead = 0x80000000;
    private const uint FileShareReadWrite = 0x00000001 | 0x00000002;
    private const uint OpenExisting = 3;
    private const uint IoctlStorageQueryProperty = 0x002D1400;

    public static SmartMetrics TryReadNvme(int diskNumber)
    {
        try
        {
            using var handle = CreateFileW(
                $@"\\.\PhysicalDrive{diskNumber}",
                GenericRead,
                FileShareReadWrite,
                nint.Zero,
                OpenExisting,
                0,
                nint.Zero);

            if (handle.IsInvalid)
            {
                return default;
            }

            // STORAGE_PROPERTY_QUERY (12 bytes) + STORAGE_PROTOCOL_SPECIFIC_DATA (40 bytes) + 512-byte NVMe SMART log
            const int headerSize = 8; // PropertyId (4) + QueryType (4)
            const int protocolDataSize = 40; // STORAGE_PROTOCOL_SPECIFIC_DATA
            const int smartLogSize = 512;
            var buffer = new byte[headerSize + protocolDataSize + smartLogSize];

            // PropertyId = StorageDeviceProtocolSpecificProperty (49), QueryType = PropertyStandardQuery (0)
            BinaryPrimitives.WriteInt32LittleEndian(buffer.AsSpan(0, 4), 49);
            BinaryPrimitives.WriteInt32LittleEndian(buffer.AsSpan(4, 4), 0);

            // STORAGE_PROTOCOL_SPECIFIC_DATA starts at offset 8
            BinaryPrimitives.WriteInt32LittleEndian(buffer.AsSpan(8, 4), 3); // ProtocolTypeNvme
            BinaryPrimitives.WriteInt32LittleEndian(buffer.AsSpan(12, 4), 2); // NVMeDataTypeLogPage
            BinaryPrimitives.WriteInt32LittleEndian(buffer.AsSpan(16, 4), 2); // NVME_LOG_PAGE_HEALTH_INFO (0x02)
            BinaryPrimitives.WriteInt32LittleEndian(buffer.AsSpan(20, 4), 0); // SubValue
            BinaryPrimitives.WriteInt32LittleEndian(buffer.AsSpan(24, 4), protocolDataSize); // ProtocolDataOffset
            BinaryPrimitives.WriteInt32LittleEndian(buffer.AsSpan(28, 4), smartLogSize); // ProtocolDataLength

            if (!DeviceIoControl(
                    handle,
                    IoctlStorageQueryProperty,
                    buffer,
                    (uint)buffer.Length,
                    buffer,
                    (uint)buffer.Length,
                    out var bytesReturned,
                    nint.Zero))
            {
                return default;
            }

            // STORAGE_PROTOCOL_DATA_DESCRIPTOR header: Version(4) + Size(4) + STORAGE_PROTOCOL_SPECIFIC_DATA(40) = 48
            var logOffset = 8 + BinaryPrimitives.ReadInt32LittleEndian(buffer.AsSpan(24, 4));
            if (bytesReturned < logOffset + 160 || logOffset < 48 || logOffset + smartLogSize > buffer.Length)
            {
                return default;
            }

            var log = buffer.AsSpan(logOffset, smartLogSize);

            // Composite Temperature (bytes 1..2, Kelvin)
            int? tempC = null;
            var kelvin = BinaryPrimitives.ReadUInt16LittleEndian(log.Slice(1, 2));
            if (kelvin is > 273 and < 400)
            {
                tempC = kelvin - 273;
            }

            // Percentage Used (byte 5)
            int? healthPct = null;
            var pctUsed = log[5];
            if (pctUsed <= 100)
            {
                healthPct = 100 - pctUsed;
            }

            // Data Units Read (bytes 32..47) & Written (bytes 48..63): each unit = 1000 * 512 = 512,000 bytes
            var unitsRead = ReadUInt128Low(log.Slice(32, 16));
            var unitsWritten = ReadUInt128Low(log.Slice(48, 16));
            long? totalRead = unitsRead > 0 ? SafeMultiply(unitsRead, 512_000L) : null;
            long? totalWritten = unitsWritten > 0 ? SafeMultiply(unitsWritten, 512_000L) : null;

            // Power On Hours (bytes 128..143)
            var hoursRaw = ReadUInt128Low(log.Slice(128, 16));
            int? powerOnHours = hoursRaw is > 0 and < int.MaxValue ? (int)hoursRaw : null;

            return new SmartMetrics(healthPct, tempC, powerOnHours, totalRead, totalWritten);
        }
        catch
        {
            return default;
        }
    }

    public static Dictionary<string, SmartMetrics> TryReadAllSataWmi()
    {
        var map = new Dictionary<string, SmartMetrics>(StringComparer.OrdinalIgnoreCase);
        try
        {
            var scope = new ManagementScope(@"\\.\root\wmi");
            scope.Connect();

            using var searcher = new ManagementObjectSearcher(
                scope,
                new ObjectQuery("SELECT InstanceName, VendorSpecific FROM MSStorageDriver_ATAPISmartData"));
            foreach (ManagementObject obj in searcher.Get())
            {
                var instanceName = (obj["InstanceName"] as string)?.Trim();
                if (string.IsNullOrEmpty(instanceName) || obj["VendorSpecific"] is not byte[] raw || raw.Length < 362)
                {
                    continue;
                }

                var isIntel = instanceName.Contains("INTEL", StringComparison.OrdinalIgnoreCase);
                int? healthPct = null;
                int? tempC = null;
                int? powerOnHours = null;
                long? totalRead = null;
                long? totalWritten = null;

                // 30 attributes x 12 bytes starting at offset 2
                for (var offset = 2; offset + 12 <= 362; offset += 12)
                {
                    var id = raw[offset];
                    if (id == 0)
                    {
                        continue;
                    }

                    var currentVal = raw[offset + 3];
                    var rawVal = ReadUInt48LittleEndian(raw.AsSpan(offset + 5, 6));

                    switch (id)
                    {
                        case 0x09: // Power-On Hours
                            var hrs = (long)(rawVal & 0xFFFFFFFF);
                            if (hrs is > 0 and < int.MaxValue)
                            {
                                powerOnHours = (int)hrs;
                            }

                            break;
                        case 0xC2: // Temperature
                        case 0xBE: // Airflow Temperature
                            var t = (int)(rawVal & 0xFF);
                            if (tempC is null && t is > 0 and < 120)
                            {
                                tempC = t;
                            }

                            break;
                        case 0xE9: // Media Wearout Indicator (Intel/SSD)
                            if (currentVal is >= 1 and <= 100)
                            {
                                healthPct = currentVal;
                            }

                            break;
                        case 0xF1: // Total LBAs Written
                            if (rawVal > 0)
                            {
                                // Intel SATA SSDs report 0xF1/0xF2 in 32 MiB units; most other SATA SSDs report 512-byte sectors.
                                totalWritten = isIntel
                                    ? SafeMultiply(rawVal, 32L * 1024L * 1024L)
                                    : SafeMultiply(rawVal, 512L);
                            }

                            break;
                        case 0xF2: // Total LBAs Read
                            if (rawVal > 0)
                            {
                                totalRead = isIntel
                                    ? SafeMultiply(rawVal, 32L * 1024L * 1024L)
                                    : SafeMultiply(rawVal, 512L);
                            }

                            break;
                    }
                }

                map[instanceName] = new SmartMetrics(healthPct, tempC, powerOnHours, totalRead, totalWritten);
            }
        }
        catch
        {
            // root\wmi SMART may be unavailable on some controllers.
        }

        return map;
    }

    private static ulong ReadUInt128Low(ReadOnlySpan<byte> bytes)
    {
        var big = new BigInteger(bytes, isUnsigned: true, isBigEndian: false);
        return big > ulong.MaxValue ? ulong.MaxValue : (ulong)big;
    }

    private static ulong ReadUInt48LittleEndian(ReadOnlySpan<byte> bytes)
    {
        ulong value = 0;
        for (var i = 0; i < 6; i++)
        {
            value |= (ulong)bytes[i] << (8 * i);
        }

        return value;
    }

    private static long? SafeMultiply(ulong value, long multiplier)
    {
        try
        {
            var product = new BigInteger(value) * multiplier;
            return product > long.MaxValue ? long.MaxValue : (long)product;
        }
        catch
        {
            return null;
        }
    }

    [LibraryImport("kernel32.dll", SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
    private static partial SafeFileHandle CreateFileW(
        string lpFileName,
        uint dwDesiredAccess,
        uint dwShareMode,
        nint lpSecurityAttributes,
        uint dwCreationDisposition,
        uint dwFlagsAndAttributes,
        nint hTemplateFile);

    [LibraryImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool DeviceIoControl(
        SafeFileHandle hDevice,
        uint dwIoControlCode,
        byte[] lpInBuffer,
        uint nInBufferSize,
        byte[] lpOutBuffer,
        uint nOutBufferSize,
        out uint lpBytesReturned,
        nint lpOverlapped);
}
