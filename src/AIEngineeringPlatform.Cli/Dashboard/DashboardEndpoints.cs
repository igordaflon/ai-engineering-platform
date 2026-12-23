using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Json;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace AIEngineeringPlatform.Cli.Dashboard;

/// <summary>Configuração do painel (seção "Dashboard").</summary>
internal sealed class DashboardOptions
{
    public const string SectionName = "Dashboard";

    /// <summary>
    /// Endereço em que o painel escuta. O padrão aceita só conexões desta máquina: o painel não tem login
    /// e mostra demandas e erros. Para uma TV na rede, use http://0.0.0.0:5080 numa rede confiável.
    /// </summary>
    public string Url { get; set; } = "http://localhost:5080";
}

internal static class DashboardEndpoints
{
    public static IServiceCollection AddDashboard(this IServiceCollection services, IConfiguration configuration)
    {
        services.Configure<JsonOptions>(options =>
        {
            // Nulos vão no JSON: para a página, "sem valor" é null, e não um campo ausente.
            options.SerializerOptions.Converters.Add(new JsonStringEnumConverter(JsonNamingPolicy.CamelCase));
        });
        services.AddScoped<DashboardQuery>();
        return services;
    }

    public static void MapDashboard(this WebApplication app)
    {
        app.MapGet("/", () => Results.Stream(OpenPage(), "text/html; charset=utf-8"));

        app.MapGet("/api/overview", async (DashboardQuery query, int? days, bool? simulated, CancellationToken cancellationToken) =>
            Results.Ok(await query.GetOverviewAsync(Math.Clamp(days ?? 30, 0, 3650), simulated ?? false, cancellationToken)));

        app.MapGet("/api/executions/{id:guid}", async (DashboardQuery query, Guid id, CancellationToken cancellationToken) =>
            await query.GetExecutionAsync(id, cancellationToken) is { } execution ? Results.Ok(execution) : Results.NotFound());
    }

    /// <summary>A página vai embutida no executável, para o painel não depender de arquivos ao lado dele.</summary>
    private static Stream OpenPage() =>
        typeof(DashboardEndpoints).Assembly.GetManifestResourceStream("AIEngineeringPlatform.Cli.Dashboard.index.html")
        ?? throw new InvalidOperationException("A página do painel não foi embutida no executável.");
}
