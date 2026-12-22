using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Globalization;
using System.Text;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using LinhKienPCGiaSi.WindowsInstaller.App.Services;
using LinhKienPCGiaSi.WindowsInstaller.Core.Enums;
using LinhKienPCGiaSi.WindowsInstaller.Core.Interfaces;
using LinhKienPCGiaSi.WindowsInstaller.Core.Models;
using Microsoft.UI.Xaml;

namespace LinhKienPCGiaSi.WindowsInstaller.App.ViewModels;

public sealed class LogDisplayItem
{
    public LogDisplayItem(LogEntry entry)
    {
        Timestamp = entry.Timestamp;
        TimeText = entry.Timestamp.ToLocalTime().ToString("HH:mm:ss", CultureInfo.InvariantCulture);
        SourceShort = string.IsNullOrWhiteSpace(entry.Category)
            ? "Hệ thống"
            : entry.Category.Split('.').LastOrDefault() ?? entry.Category;
        Severity = entry.Severity;
        Message = entry.Message;

        SeverityLabel = entry.Severity switch
        {
            LogSeverity.Warning => "Cảnh báo",
            LogSeverity.Error or LogSeverity.Critical => "Lỗi",
            _ => "Thông tin",
        };
    }

    public DateTimeOffset Timestamp { get; }

    public string TimeText { get; }

    public string SourceShort { get; }

    public LogSeverity Severity { get; }

    public string SeverityLabel { get; }

    public string Message { get; }

    public Visibility InfoVisibility =>
        Severity is not (LogSeverity.Warning or LogSeverity.Error or LogSeverity.Critical)
            ? Visibility.Visible
            : Visibility.Collapsed;

    public Visibility WarningVisibility =>
        Severity == LogSeverity.Warning ? Visibility.Visible : Visibility.Collapsed;

    public Visibility ErrorVisibility =>
        Severity is LogSeverity.Error or LogSeverity.Critical ? Visibility.Visible : Visibility.Collapsed;
}

public sealed partial class LogsViewModel(ILogStore store, IUiDispatcher dispatcher) : ObservableObject
{
    public ObservableCollection<LogDisplayItem> Entries { get; } = [];

    public IReadOnlyList<string> SeverityFilters { get; } = ["Tất cả mức độ", "Thông tin", "Cảnh báo", "Lỗi"];

    [ObservableProperty]
    public partial string SearchQuery { get; set; } = string.Empty;

    [ObservableProperty]
    public partial int SelectedSeverityIndex { get; set; }

    [ObservableProperty]
    public partial string TotalCountText { get; set; } = "0 dòng";

    [ObservableProperty]
    public partial string WarningCountText { get; set; } = "0 cảnh báo";

    [ObservableProperty]
    public partial string ErrorCountText { get; set; } = "0 lỗi";

    [ObservableProperty]
    public partial string ExportStatusText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial Visibility EmptyStateVisibility { get; set; } = Visibility.Visible;

    partial void OnSearchQueryChanged(string value) => Refresh();

    partial void OnSelectedSeverityIndexChanged(int value) => Refresh();

    /// <summary>Starts listening to the log store. Call when the page is shown.</summary>
    public void Activate()
    {
        store.Changed += OnStoreChanged;
        Refresh();
    }

    /// <summary>Stops listening to the log store. Call when the page is hidden.</summary>
    public void Deactivate() => store.Changed -= OnStoreChanged;

    [RelayCommand]
    private void Refresh()
    {
        var all = store.GetEntries();
        var warnings = all.Count(e => e.Severity == LogSeverity.Warning);
        var errors = all.Count(e => e.Severity is LogSeverity.Error or LogSeverity.Critical);

        TotalCountText = $"{all.Count} sự kiện";
        WarningCountText = $"{warnings} cảnh báo";
        ErrorCountText = $"{errors} lỗi";

        var query = SearchQuery?.Trim() ?? string.Empty;
        IEnumerable<LogEntry> filtered = all;

        filtered = SelectedSeverityIndex switch
        {
            1 => filtered.Where(e => e.Severity is not (LogSeverity.Warning or LogSeverity.Error or LogSeverity.Critical)),
            2 => filtered.Where(e => e.Severity == LogSeverity.Warning),
            3 => filtered.Where(e => e.Severity is LogSeverity.Error or LogSeverity.Critical),
            _ => filtered,
        };

        if (!string.IsNullOrWhiteSpace(query))
        {
            filtered = filtered.Where(e =>
                e.Message.Contains(query, StringComparison.OrdinalIgnoreCase)
                || (e.Category?.Contains(query, StringComparison.OrdinalIgnoreCase) ?? false));
        }

        Entries.Clear();
        foreach (var entry in filtered.Reverse())
        {
            Entries.Add(new LogDisplayItem(entry));
        }

        EmptyStateVisibility = Entries.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    [RelayCommand]
    private void Clear()
    {
        store.Clear();
        ExportStatusText = "Đã xóa toàn bộ nhật ký phiên hiện tại.";
    }

    [RelayCommand]
    private void ExportLogs()
    {
        try
        {
            var logsDir = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "LinhKienPCGiaSi.WindowsInstaller",
                "Logs");
            Directory.CreateDirectory(logsDir);

            var filePath = Path.Combine(logsDir, $"lkpcgs-log-{DateTime.Now:yyyyMMdd-HHmmss}.log");
            var sb = new StringBuilder();
            foreach (var entry in store.GetEntries())
            {
                sb.AppendLine($"[{entry.Timestamp.ToLocalTime():yyyy-MM-dd HH:mm:ss}] [{entry.Severity}] [{entry.Category}] {entry.Message}");
            }

            File.WriteAllText(filePath, sb.ToString(), Encoding.UTF8);
            ExportStatusText = $"Đã xuất: {Path.GetFileName(filePath)}";

            Process.Start(new ProcessStartInfo
            {
                FileName = "explorer.exe",
                Arguments = $"/select,\"{filePath}\"",
                UseShellExecute = true,
            });
        }
        catch (Exception ex)
        {
            ExportStatusText = $"Lỗi xuất nhật ký: {ex.Message}";
        }
    }

    private void OnStoreChanged(object? sender, EventArgs e) => dispatcher.Post(Refresh);
}
