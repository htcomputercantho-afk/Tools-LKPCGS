using System.Text;

namespace LinhKienPCGiaSi.WindowsInstaller.Core.Services;

/// <summary>
/// Shared default configuration presets for Vietnamese IME apps (UniKey &amp; EVKey).
/// </summary>
public static class ImePresetConfig
{
    public static IReadOnlyList<(string Name, int Value)> UniKeyRegistryValues { get; } =
    [
        ("CodeTable", 0),                     // Unicode
        ("InputMethod", 0),                   // Telex
        ("SwitchKey", 0),                     // CTRL + SHIFT
        ("FreeMarking", 1),                   // Cho phep go tu do: ON
        ("ModernStyle", 1),                   // Dat dau oa, uy: ON
        ("UseUnicodeClipboard", 0),           // Luon su dung clipboard cho unicode: OFF
        ("SpellCheckEnabled", 1),             // Bat kiem tra chinh ta: ON
        ("AutoNonVnRestore", 1),              // Tu dong khoi phuc phim voi tu sai: ON
        ("Notification", 0),                  // Hien thong bao phan hoi: OFF
        ("SoundOnSwitch", 1),                 // Bat chuong khi chuyen ngon ngu: ON
        ("MacroEnabled", 1),                  // Cho phep go tat: ON
        ("AlwaysMacro", 1),                   // Cho phep go tat ca khi tat tieng Viet: ON
        ("ShowDlg", 0),                       // Bat hoi thoai nay khi khoi dong: OFF
        ("PerAppMode", 1),                    // Bat/Tat theo tung ung dung: ON
        ("VietGUI", 1),                       // Vietnamese interface: ON
        ("Vietnamese", 1),                    // Mac dinh bat go tieng Viet
        ("InConvCharset", 0),                 // Bat buoc phai co du 23 key de UniKey 4.6 khong reset mac dinh
        ("OutConvCharset", 1),
        ("ClipboardConvert", 1),
        ("UseIME", 0),
        ("AutoUpdate", 1),
        ("AutoUpcaseMacro", 1),
    ];

    public const string EvKeySettingTreeContent = """
# EVKey tree storage
auto_cs{
}
blacklist{
}
off_vn{
}
on_vn{
}
setting{
  AMarcro=1
  AResKey=1
  AUpdate=1
  AUpper=1
  AutoGame=1
  AutoStart=1
  CASF1=1
  CASF10=1
  CASF11=1
  CASF12=1
  CASF2=1
  CASF3=1
  CASF4=1
  CASF5=1
  CASF6=1
  CASF7=1
  CASF8=1
  CASF9=1
  CConvert=1
  CSuggestion=0
  CSuggestion2=1
  CTIcon=0
  CUnicode=0
  Codec=0
  DefSound=1
  DisFOK=1
  EApp=0
  EBColor=4294934528
  EColor=4294638330
  EMacro=1
  FKey=7
  FMark=1
  GMode=0
  ICCharset=0
  InputMech=0
  Lang=1
  MKey=6
  NPCAM=0
  NSound=1
  OCCharset=1
  RAdmin=1
  RKey=1073741825
  RemoveTone=0
  SBrowser=0
  SCheck=1
  SCodec=10
  SConso=1
  SGui=0
  SInput=0
  SKey=3
  SMetro=0
  SModern=1
  SSKey=1
  ShowNotify=1
  ThemeColor=0
  ToCapEachWord=0
  ToLower=0
  ToSenCase=0
  ToUpper=0
  Type=1
  UiClassic=1
  UiHeight=0
  UiWidth=0
  UiZoom=100
  UseIME=0
  UseSpCase=0
  VBColor=4286578943
  VColor=4294638330
}
special_cases{
}
user_method_input{
}
""";

    public static string BuildPowerShellUniKeyBlock()
    {
        var sb = new StringBuilder();
        sb.AppendLine("        $ukKey = 'HKCU:\\Software\\PkLong\\UniKey'");
        sb.AppendLine("        if (-not (Test-Path $ukKey)) { New-Item -Path $ukKey -Force | Out-Null }");
        foreach (var (name, val) in UniKeyRegistryValues)
        {
            sb.AppendLine($"        New-ItemProperty -Path $ukKey -Name '{name}' -Value {val} -PropertyType DWord -Force | Out-Null");
        }
        sb.AppendLine("        New-ItemProperty -Path $ukKey -Name 'MacroPath' -Value (Join-Path $exeDir 'ukmacro.txt') -PropertyType String -Force | Out-Null");
        sb.AppendLine("        $runKey = 'HKCU:\\Software\\Microsoft\\Windows\\CurrentVersion\\Run'");
        sb.AppendLine("        if (-not (Test-Path $runKey)) { New-Item -Path $runKey -Force | Out-Null }");
        sb.AppendLine("        New-ItemProperty -Path $runKey -Name 'UniKey' -Value $exePath -PropertyType String -Force | Out-Null");
        return sb.ToString();
    }

    public const string WinRarLicenseKeyContent = """
        RAR registration data
        ERIS
        100 PC usage license
        UID=12edd90ef4a1e170e984
        6412212250e9844c431856877b27ee1c24439545f7f940fb137734
        d4d21e630421cd1880216007e697024c155e27713a0f6ced4231f1
        bdd814b379ce793dea8dc738ed6feab43e470752e4be6223bc1505
        ef939613fad2a789a4e17319eb43d7f8b2606232409e3f485331f1
        fde60db429b3dad6060871f8bcfb08cbc917b2820c12cc5637c395
        97832ed3f18eb45ee27875fea524d066e84bf9569ba774d6603b71
        637c4356a6a78fe3310d8d6133301b1b3d20f308720f3981127653
        """;
}
