using System.Text;
using AIEngineeringPlatform.Agents;
using AIEngineeringPlatform.Cli;
using AIEngineeringPlatform.Cli.Dashboard;
using AIEngineeringPlatform.Core.Configuration;
using AIEngineeringPlatform.Infrastructure;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Console;
using Microsoft.Extensions.Options;
using Spectre.Console;

// UTF-16 é o que permite ler acentos digitados no console do Windows; em pipes, o padrão é UTF-8.
Console.OutputEncoding = Encoding.UTF8;
Console.InputEncoding = Console.IsInputRedirected || !OperatingSystem.IsWindows() ? Encoding.UTF8 : Encoding.Unicode;

return args switch
{
    ["serve"] => await RunServerAsync(withAutomation: true),
    ["dashboard"] => await RunServerAsync(withAutomation: false),
    _ => await RunCliAsync(args),
};

// Menu e comandos de uma execução: host genérico, sem servidor web.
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

// Painel web e, com serve, a automação pelo Jira. Fica no ar até Ctrl+C.
static async Task<int> RunServerAsync(bool withAutomation)
{
    var builder = WebApplication.CreateBuilder(new WebApplicationOptions { ContentRootPath = AppContext.BaseDirectory });
    ConfigurePlatform(builder);

    var dashboard = builder.Configuration.GetSection(DashboardOptions.SectionName).Get<DashboardOptions>() ?? new DashboardOptions();
    builder.WebHost.UseUrls(dashboard.Url);
    builder.Services.AddDashboard(builder.Configuration);

    if (withAutomation)
    {
        builder.Services.AddSquadAutomation();
        builder.Services.AddSpecAutomation();

        // No modo servidor, o andamento da fila aparece no terminal.
        builder.Logging.AddFilter("AIEngineeringPlatform.Agents.Automation", LogLevel.Information);

        // Ao encerrar, a execução em andamento é cancelada e o card volta para a fila: isso leva alguns segundos.
        builder.Services.Configure<HostOptions>(options => options.ShutdownTimeout = TimeSpan.FromSeconds(90));
    }

    await using var app = builder.Build();
    app.MapDashboard();

    return await RunGuardedAsync(app.Services, async () =>
    {
        if (withAutomation
            && app.Services.GetRequiredService<IOptions<AutomationOptions>>().Value.Validate() is { Count: > 0 } errors)
        {
            AnsiConsole.MarkupLine("[red]A automação não pode iniciar.[/]");
            foreach (var error in errors)
            {
                AnsiConsole.MarkupLineInterpolated($"  • {error}");
            }

            AnsiConsole.MarkupLine("Para abrir só o painel, use o comando [bold]dashboard[/].");
            return ExitCodes.InvalidUsage;
        }

        await app.StartAsync();
        AnsiConsole.Write(new Rule("[bold blue]AI Engineering Platform[/]").LeftJustified());
        AnsiConsole.MarkupLineInterpolated($"Painel: [link]{dashboard.Url}[/]");
        AnsiConsole.MarkupLine(withAutomation
            ? "[grey]Automação ligada. O andamento aparece aqui e no painel. Ctrl+C encerra.[/]"
            : "[grey]Só o painel, sem automação. Ctrl+C encerra.[/]");
        await app.WaitForShutdownAsync();
        return ExitCodes.Success;
    });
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
    catch (IOException exception) when (exception.InnerException is System.Net.Sockets.SocketException)
    {
        AnsiConsole.MarkupLineInterpolated($"[red]Não foi possível abrir o painel:[/] {exception.Message}\nAjuste Dashboard:Url para outra porta.");
        return ExitCodes.Failure;
    }
    catch (Exception exception)
    {
        services.GetRequiredService<ILogger<PlatformCli>>().LogCritical(exception, "Erro inesperado.");
        AnsiConsole.MarkupLineInterpolated($"[red]Erro inesperado:[/] {exception.Message}");
        return ExitCodes.Failure;
    }
}
