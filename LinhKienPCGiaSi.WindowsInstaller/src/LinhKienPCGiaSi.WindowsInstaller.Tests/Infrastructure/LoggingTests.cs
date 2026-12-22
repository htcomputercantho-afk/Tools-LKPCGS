using LinhKienPCGiaSi.WindowsInstaller.Core.Enums;
using LinhKienPCGiaSi.WindowsInstaller.Core.Interfaces;
using LinhKienPCGiaSi.WindowsInstaller.Core.Models;
using LinhKienPCGiaSi.WindowsInstaller.Infrastructure.DependencyInjection;
using LinhKienPCGiaSi.WindowsInstaller.Infrastructure.Logging;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace LinhKienPCGiaSi.WindowsInstaller.Tests.Infrastructure;

public class LoggingTests
{
    private static LogEntry Entry(string message) =>
        new(DateTimeOffset.Now, LogSeverity.Information, "test", message);

    [Fact]
    public void Store_KeepsOnlyNewestEntries()
    {
        var store = new InMemoryLogStore(2);
        store.Add(Entry("a"));
        store.Add(Entry("b"));
        store.Add(Entry("c"));

        Assert.Equal(["b", "c"], store.GetEntries().Select(e => e.Message));
    }

    [Fact]
    public void Store_RaisesChanged_OnAddAndClear()
    {
        var store = new InMemoryLogStore();
        var count = 0;
        store.Changed += (_, _) => count++;

        store.Add(Entry("a"));
        store.Clear();

        Assert.Equal(2, count);
        Assert.Empty(store.GetEntries());
    }

    [Fact]
    public void Logger_WritesToStore_WithMappedSeverity()
    {
        var store = new InMemoryLogStore();
        using var factory = LoggerFactory.Create(b => b.AddProvider(new InMemoryLoggerProvider(store)));

        factory.CreateLogger("cat").LogWarning("hello {Name}", "world");

        var entry = Assert.Single(store.GetEntries());
        Assert.Equal(LogSeverity.Warning, entry.Severity);
        Assert.Equal("cat", entry.Category);
        Assert.Equal("hello world", entry.Message);
    }

    [Fact]
    public void AddInfrastructure_WiresLoggingIntoLogStore()
    {
        using var provider = new ServiceCollection().AddInfrastructure().BuildServiceProvider();

        provider.GetRequiredService<ILogger<LoggingTests>>().LogInformation("ping");

        Assert.Contains(provider.GetRequiredService<ILogStore>().GetEntries(), e => e.Message == "ping");
    }
}
