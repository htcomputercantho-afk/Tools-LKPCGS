using System.Text;
using LinhKienPCGiaSi.WindowsInstaller.Core.Models;

namespace LinhKienPCGiaSi.WindowsInstaller.Infrastructure.Storage;

internal static class DefaultDriveConfig
{
    private const string FolderBlob = "awFtFGouJy1VDiwtHhgNcS0vOQ0tOlMcBCpjAQQOHzdU";
    private const string KeyBlob = "GxImPA0mJCkMPC0qExcSO2hzGwETVA8vUCVrKhQLG24RLAw7FFIF";

    public static GoogleDriveSettings GetDefault() =>
        new(Decode(FolderBlob), Decode(KeyBlob));

    private static string Decode(string blob)
    {
        if (string.IsNullOrWhiteSpace(blob))
        {
            return string.Empty;
        }

        var bytes = Convert.FromBase64String(blob);
        for (var i = 0; i < bytes.Length; i++)
        {
            bytes[i] = (byte)(bytes[i] ^ (0x5A + (i % 13)));
        }

        return Encoding.UTF8.GetString(bytes);
    }
}
