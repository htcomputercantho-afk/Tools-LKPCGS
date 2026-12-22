using System.Diagnostics;
using System.Globalization;
using System.Text.RegularExpressions;
using LinhKienPCGiaSi.WindowsInstaller.Core.Enums;
using LinhKienPCGiaSi.WindowsInstaller.Core.Models;

namespace LinhKienPCGiaSi.WindowsInstaller.Infrastructure.Hardware;

/// <summary>
/// WMI-free disk enumeration built purely on diskpart.exe. WinPE images extracted from
/// install media (boot.wim) ship without the WMI storage stack, so ManagementObjectSearcher
/// returns nothing there; diskpart is always present.
/// </summary>
public static partial class DiskPartDiskEnumerator
{
    public sealed record ParsedDisk(int Number, long ApproxSizeBytes);

    public sealed record ParsedPartition(int Index, string RawType, long SizeBytes, long ApproxOffsetBytes);

    public static IReadOnlyList<PhysicalDiskInfo> Enumerate()
    {
        try
        {
            var listOutput = RunDiskPart(["list disk"]);
            var parsedDisks = ParseListDisk(listOutput);
            if (parsedDisks.Count == 0)
            {
                return [];
            }

            // Pass 1: detail disk + list partition for each disk.
            var pass1 = new List<string>();
            foreach (var d in parsedDisks)
            {
                pass1.Add($"select disk {d.Number}");
                pass1.Add("detail disk");
                pass1.Add("list partition");
            }

            var pass1Out = RunDiskPart(pass1);
            var sections = SplitByDiskSelection(pass1Out);

            var partitionsByDisk = new Dictionary<int, List<ParsedPartition>>();
            var modelByDisk = new Dictionary<int, string>();
            foreach (var d in parsedDisks)
            {
                if (!sections.TryGetValue(d.Number, out var text))
                {
                    continue;
                }

                modelByDisk[d.Number] = ParseModelName(text) ?? "Physical Disk";
                partitionsByDisk[d.Number] = ParseListPartition(text);
            }

            var idMap = HardwareService.ParseDiskPartDetailOutput(pass1Out, parsedDisks.Select(d => d.Number).ToList());

            // Pass 2: exact partition offsets via detail partition.
            var pass2 = new List<string>();
            foreach (var d in parsedDisks)
            {
                if (!partitionsByDisk.TryGetValue(d.Number, out var plist))
                {
                    continue;
                }

                pass2.Add($"select disk {d.Number}");
                foreach (var p in plist)
                {
                    pass2.Add($"select partition {p.Index}");
                    pass2.Add("detail partition");
                }
            }

            var exactOffsets = pass2.Count > 0
                ? ParseDetailPartitionOffsets(RunDiskPart(pass2))
                : new Dictionary<(int Disk, int Part), long>();

            var result = new List<PhysicalDiskInfo>();
            foreach (var d in parsedDisks)
            {
                var plist = partitionsByDisk.TryGetValue(d.Number, out var pl) ? pl : [];
                var partitions = plist.Select(p =>
                {
                    var offset = exactOffsets.TryGetValue((d.Number, p.Index), out var exact) ? exact : p.ApproxOffsetBytes;
                    return ToPartitionInfo(p, offset);
                }).ToList();

                idMap.TryGetValue(d.Number, out var idInfo);
                result.Add(new PhysicalDiskInfo(
                    d.Number,
                    modelByDisk.TryGetValue(d.Number, out var m) ? m : "Physical Disk",
                    null,
                    d.ApproxSizeBytes,
                    DiskMediaType.Unknown,
                    idInfo.Style,
                    partitions,
                    "DiskPart",
                    "OK",
                    UniqueId: idInfo.UniqueId));
            }

            return result;
        }
        catch
        {
            return [];
        }
    }

    public static PartitionInfo ToPartitionInfo(ParsedPartition p, long offsetBytes)
    {
        var type = p.RawType;
        var isSystem = type.Contains("System", StringComparison.OrdinalIgnoreCase);
        var isReserved = type.Contains("Reserved", StringComparison.OrdinalIgnoreCase);
        var isRecovery = type.Contains("Recovery", StringComparison.OrdinalIgnoreCase);
        var label = isSystem ? "EFI System (Ẩn)"
            : isReserved ? "MSR Reserved (Ẩn)"
            : isRecovery ? "Recovery (Ẩn)"
            : string.IsNullOrWhiteSpace(type) ? "Data" : type;

        return new PartitionInfo(
            p.Index,
            DriveLetter: null,
            Label: null,
            FileSystem: null,
            SizeBytes: p.SizeBytes,
            OffsetBytes: offsetBytes,
            PartitionType: label,
            IsHidden: isSystem || isReserved || isRecovery,
            IsSystem: false);
    }

    public static long ParseSizeToBytes(string number, string unit)
    {
        var value = long.Parse(number, CultureInfo.InvariantCulture);
        return unit.ToUpperInvariant() switch
        {
            "KB" => value * 1024L,
            "MB" => value * 1024L * 1024L,
            "GB" => value * 1024L * 1024L * 1024L,
            "TB" => value * 1024L * 1024L * 1024L * 1024L,
            _ => value,
        };
    }

    public static List<ParsedDisk> ParseListDisk(string output)
    {
        var list = new List<ParsedDisk>();
        foreach (var line in SplitLines(output))
        {
            var m = ListDiskRegex().Match(line);
            if (m.Success)
            {
                list.Add(new ParsedDisk(
                    int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture),
                    ParseSizeToBytes(m.Groups[3].Value, m.Groups[4].Value)));
            }
        }

        return list;
    }

    public static List<ParsedPartition> ParseListPartition(string output)
    {
        var list = new List<ParsedPartition>();
        foreach (var line in SplitLines(output))
        {
            var m = ListPartitionRegex().Match(line);
            if (m.Success)
            {
                list.Add(new ParsedPartition(
                    int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture),
                    m.Groups[2].Value.Trim(),
                    ParseSizeToBytes(m.Groups[3].Value, m.Groups[4].Value),
                    ParseSizeToBytes(m.Groups[5].Value, m.Groups[6].Value)));
            }
        }

        return list;
    }

    public static Dictionary<(int Disk, int Part), long> ParseDetailPartitionOffsets(string output)
    {
        var map = new Dictionary<(int Disk, int Part), long>();
        int? disk = null;
        int? part = null;
        foreach (var line in SplitLines(output))
        {
            var dm = SelectedDiskRegex().Match(line);
            if (dm.Success)
            {
                disk = int.Parse(dm.Groups[1].Value, CultureInfo.InvariantCulture);
                part = null;
                continue;
            }

            var pm = SelectedPartitionRegex().Match(line);
            if (pm.Success)
            {
                part = int.Parse(pm.Groups[1].Value, CultureInfo.InvariantCulture);
                continue;
            }

            var om = OffsetBytesRegex().Match(line);
            if (om.Success && disk.HasValue && part.HasValue)
            {
                map[(disk.Value, part.Value)] = long.Parse(om.Groups[1].Value, CultureInfo.InvariantCulture);
            }
        }

        return map;
    }

    private static string? ParseModelName(string sectionText)
    {
        var lines = SplitLines(sectionText).ToList();
        for (var i = 0; i < lines.Count; i++)
        {
            if (SelectedDiskRegex().IsMatch(lines[i]))
            {
                for (var j = i + 1; j < lines.Count; j++)
                {
                    var candidate = lines[j].Trim();
                    if (candidate.Length == 0)
                    {
                        continue;
                    }

                    return candidate.Contains(':') ? null : candidate;
                }
            }
        }

        return null;
    }

    private static Dictionary<int, string> SplitByDiskSelection(string output)
    {
        var map = new Dictionary<int, string>();
        int? current = null;
        var sb = new System.Text.StringBuilder();
        foreach (var line in SplitLines(output))
        {
            var m = SelectedDiskRegex().Match(line);
            if (m.Success)
            {
                if (current.HasValue)
                {
                    map[current.Value] = sb.ToString();
                }

                current = int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture);
                sb.Clear();
            }

            sb.AppendLine(line);
        }

        if (current.HasValue)
        {
            map[current.Value] = sb.ToString();
        }

        return map;
    }

    private static IEnumerable<string> SplitLines(string text) =>
        (text ?? string.Empty).Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries);

    private static string RunDiskPart(IEnumerable<string> commands)
    {
        var scriptPath = Path.Combine(Path.GetTempPath(), $"lkpcgs-enum-{Guid.NewGuid():N}.txt");
        try
        {
            File.WriteAllLines(scriptPath, commands.Append("exit"));
            var exe = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "diskpart.exe");
            var psi = new ProcessStartInfo
            {
                FileName = File.Exists(exe) ? exe : "diskpart.exe",
                Arguments = $"/s \"{scriptPath}\"",
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true,
            };

            using var proc = Process.Start(psi) ?? throw new InvalidOperationException("Cannot start diskpart.");
            var stdout = proc.StandardOutput.ReadToEnd();
            proc.WaitForExit(30_000);
            return stdout;
        }
        finally
        {
            try
            {
                if (File.Exists(scriptPath))
                {
                    File.Delete(scriptPath);
                }
            }
            catch
            {
                // Best-effort cleanup.
            }
        }
    }

    [GeneratedRegex(@"^\s*Disk\s+(\d+)\s+(.+?)\s+(\d+)\s*(B|KB|MB|GB|TB)\s+(\d+)\s*(B|KB|MB|GB|TB)\b", RegexOptions.IgnoreCase)]
    private static partial Regex ListDiskRegex();

    [GeneratedRegex(@"^\s*Partition\s+(\d+)\s+(.+?)\s+(\d+)\s*(B|KB|MB|GB|TB)\s+(\d+)\s*(B|KB|MB|GB|TB)\s*$", RegexOptions.IgnoreCase)]
    private static partial Regex ListPartitionRegex();

    [GeneratedRegex(@"Disk\s+(\d+)\s+is now the selected disk", RegexOptions.IgnoreCase)]
    private static partial Regex SelectedDiskRegex();

    [GeneratedRegex(@"Partition\s+(\d+)\s+is now the selected partition", RegexOptions.IgnoreCase)]
    private static partial Regex SelectedPartitionRegex();

    [GeneratedRegex(@"Offset in Bytes\s*:\s*(\d+)", RegexOptions.IgnoreCase)]
    private static partial Regex OffsetBytesRegex();
}
