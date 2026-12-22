using LinhKienPCGiaSi.WindowsInstaller.Core.Interfaces;
using LinhKienPCGiaSi.WindowsInstaller.Core.Models;
using LinhKienPCGiaSi.WindowsInstaller.Infrastructure.DependencyInjection;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace LinhKienPCGiaSi.WindowsInstaller.Tests.Infrastructure;

public class AuthServiceTests
{
    private sealed class InMemorySettingsService : ISettingsService
    {
        private GoogleDriveSettings _drive = new(string.Empty, string.Empty);
        private UserAccount? _remembered;

        public GoogleDriveSettings GetGoogleDriveSettings() => _drive;
        public void SaveGoogleDriveSettings(GoogleDriveSettings settings) => _drive = settings;
        public UserAccount? GetRememberedAccount() => _remembered;
        public void SaveRememberedAccount(UserAccount? account) => _remembered = account;
    }

    private static ServiceProvider Build(ISettingsService? settings = null)
    {
        var services = new ServiceCollection().AddInfrastructure();
        services.Replace(ServiceDescriptor.Singleton<ISettingsService>(settings ?? new InMemorySettingsService()));
        return services.BuildServiceProvider();
    }

    [Fact]
    public async Task SignIn_WithValidProAccount_SucceedsWithProTier()
    {
        using var provider = Build();
        var auth = provider.GetRequiredService<IAuthService>();

        var result = await auth.SignInAsync("admin", "123456");

        Assert.True(result.Succeeded);
        Assert.NotNull(result.Account);
        Assert.Equal("PRO", result.Account.Tier);
        Assert.Equal(result.Account, auth.CurrentUser);
    }

    [Fact]
    public async Task SignIn_WithInvalidCredentials_Fails()
    {
        using var provider = Build();
        var auth = provider.GetRequiredService<IAuthService>();

        var result = await auth.SignInAsync("admin", "wrong");

        Assert.False(result.Succeeded);
        Assert.Null(auth.CurrentUser);
        Assert.False(string.IsNullOrWhiteSpace(result.ErrorMessage));
    }

    [Fact]
    public async Task SignOut_ClearsCurrentUser()
    {
        using var provider = Build();
        var auth = provider.GetRequiredService<IAuthService>();
        await auth.SignInAsync("admin", "123456");

        auth.SignOut();

        Assert.Null(auth.CurrentUser);
    }

    [Fact]
    public async Task SignIn_WithRememberSession_RestoresAcrossInstances_AndSignOutClears()
    {
        var sharedSettings = new InMemorySettingsService();

        using (var first = Build(sharedSettings))
        {
            var auth = first.GetRequiredService<IAuthService>();
            var result = await auth.SignInAsync("admin", "123456", rememberSession: true);
            Assert.True(result.Succeeded);
        }

        using (var second = Build(sharedSettings))
        {
            var auth = second.GetRequiredService<IAuthService>();
            Assert.NotNull(auth.CurrentUser);
            Assert.Equal("admin", auth.CurrentUser.Username);
            Assert.Equal("PRO", auth.CurrentUser.Tier);

            auth.SignOut();
        }

        using (var third = Build(sharedSettings))
        {
            var auth = third.GetRequiredService<IAuthService>();
            Assert.Null(auth.CurrentUser);
        }
    }
}
