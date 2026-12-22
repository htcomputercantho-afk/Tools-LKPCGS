using LinhKienPCGiaSi.WinPE.Engine;
using LinhKienPCGiaSi.WindowsInstaller.Infrastructure.DependencyInjection;
using Microsoft.Extensions.DependencyInjection;

var planPath = string.Empty;
var execute = false;

for (var i = 0; i < args.Length; i++)
{
    if (string.Equals(args[i], "--plan", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length)
    {
        planPath = args[++i];
    }
    else if (string.Equals(args[i], "--execute", StringComparison.OrdinalIgnoreCase))
    {
        execute = true;
    }
}

if (string.IsNullOrWhiteSpace(planPath))
{
    Console.WriteLine("Su dung: LinhKienPCGiaSi.WinPE.Engine.exe --plan <deployment-plan.json> [--execute]");
    return 1;
}

using var provider = new ServiceCollection()
    .AddInfrastructure()
    .AddSingleton<WinPeDeploymentRunner>()
    .BuildServiceProvider();

var runner = provider.GetRequiredService<WinPeDeploymentRunner>();
return await runner.RunAsync(planPath, execute);
