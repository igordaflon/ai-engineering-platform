using System.Text;
using AIEngineeringPlatform.Agents;
using AIEngineeringPlatform.Cli;
using AIEngineeringPlatform.Infrastructure;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Console;
using Spectre.Console;

// UTF-16 é o que permite ler acentos digitados no console do Windows; em pipes, o padrão é UTF-8.
Console.OutputEncoding = Encoding.UTF8;
Console.InputEncoding = Console.IsInputRedirected || !OperatingSystem.IsWindows() ? Encoding.UTF8 : Encoding.Unicode;

// O painel e a automação ficam no projeto AIEngineeringPlatform.Web. A CLI só consulta e simula.
return await RunCliAsync(args);

static async Task<int> RunCliAsync(string[] args)
{
    // O appsettings.json é lido da pasta do executável, e não da pasta atual.
    var builder = Host.CreateApplicationBuilder(new HostApplicationBuilderSettings { ContentRootPath = AppContext.BaseDirectory });
    ConfigurePlatform(builder);
    builder.Services.AddSingleton(AnsiConsole.Console);
    builder.Services.AddSingleton<ExecutionRenderer>();
    builder.Services.AddSingleton<PlatformCli>();

    using var host = builder.Build();
    return await RunGuardedAsync(host.Services, () => host.Services.GetRequiredService<PlatformCli>().RunAsync(args));
}

static void ConfigurePlatform(IHostApplicationBuilder builder)
{
    builder.Configuration.AddUserSecrets<Program>(optional: true).AddEnvironmentVariables();

    // Logs vão para stderr, para não se misturarem aos resultados.
    builder.Logging.ClearProviders().AddSimpleConsole(options =>
    {
        options.SingleLine = true;
        options.IncludeScopes = true;
    });
    builder.Services.Configure<ConsoleLoggerOptions>(options => options.LogToStandardErrorThreshold = LogLevel.Trace);

    builder.Services.AddInfrastructure(builder.Configuration);
    builder.Services.AddSoftwareFeatureDelivery();
}

static async Task<int> RunGuardedAsync(IServiceProvider services, Func<Task<int>> run)
{
    try
    {
        await services.InitializeInfrastructureAsync();
        return await run();
    }
    catch (PlatformConfigurationException exception)
    {
        AnsiConsole.MarkupLineInterpolated($"[red]Configuração inválida.[/]\n{exception.Message}");
        return ExitCodes.Failure;
    }
    catch (Exception exception)
    {
        services.GetRequiredService<ILogger<PlatformCli>>().LogCritical(exception, "Erro inesperado.");
        AnsiConsole.MarkupLineInterpolated($"[red]Erro inesperado:[/] {exception.Message}");
        return ExitCodes.Failure;
    }
}
