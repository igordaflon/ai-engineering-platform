using AIEngineeringPlatform.Agents;
using AIEngineeringPlatform.Infrastructure;
using AIEngineeringPlatform.Web;
using AIEngineeringPlatform.Web.Authentication;
using AIEngineeringPlatform.Web.Components;
using AIEngineeringPlatform.Web.Overview;
using AIEngineeringPlatform.Web.Specs;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.FluentUI.AspNetCore.Components;

WebApplication app;
AuthenticationMode authentication;
try
{
    (app, authentication) = Build(args);
    await app.Services.InitializeInfrastructureAsync();
}
catch (PlatformConfigurationException exception)
{
    await Console.Error.WriteLineAsync("Configuração inválida. " + exception.Message);
    return 1;
}

if (authentication == AuthenticationMode.Development)
{
    app.Lifetime.ApplicationStarted.Register(() => LoopbackGuard.StopUnlessLoopback(app));
}

await app.RunAsync();
return 0;

static (WebApplication App, AuthenticationMode Authentication) Build(string[] args)
{
    var builder = WebApplication.CreateBuilder(args);

    // Os segredos valem fora do ambiente de desenvolvimento também, como na CLI. As variáveis de ambiente vêm por último.
    builder.Configuration.AddUserSecrets<Program>(optional: true).AddEnvironmentVariables();

    builder.Services.AddInfrastructure(builder.Configuration);
    builder.Services.AddSoftwareFeatureDelivery();

    var web = builder.Configuration.GetSection(WebOptions.SectionName).Get<WebOptions>() ?? new WebOptions();
    builder.Services.AddSingleton(web);
    if (web.EnableAutomation)
    {
        builder.Services.AddSquadAutomation();
        builder.Logging.AddFilter("AIEngineeringPlatform.Agents.Automation", LogLevel.Information);

        // Ao encerrar, a execução em andamento é cancelada e registrada: isso leva alguns segundos.
        builder.Services.Configure<HostOptions>(options => options.ShutdownTimeout = TimeSpan.FromSeconds(90));
    }

    var authentication = builder.AddPlatformAuthentication(web);

    builder.Services.AddRazorComponents().AddInteractiveServerComponents();
    builder.Services.AddFluentUIComponents();
    builder.Services.AddScoped<DashboardQuery>();
    builder.Services.AddSingleton<OverviewReader>();
    builder.Services.AddSingleton<SpecReader>();
    builder.Services.AddSingleton<SpecActions>();
    builder.Services.TryAddSingleton(TimeProvider.System);

    var app = builder.Build();

    if (!app.Environment.IsDevelopment())
    {
        app.UseExceptionHandler("/erro", createScopeForErrors: true);
        app.UseHsts();
    }

    app.UseHttpsRedirection();
    if (authentication == AuthenticationMode.Development)
    {
        app.UseLoopbackOnly();
    }

    app.UseAuthentication();
    app.UseAuthorization();
    app.UseAntiforgery();

    app.MapStaticAssets().AllowAnonymous();
    app.MapPlatformAuthentication(authentication);
    app.MapRazorComponents<App>().AddInteractiveServerRenderMode();
    return (app, authentication);
}
