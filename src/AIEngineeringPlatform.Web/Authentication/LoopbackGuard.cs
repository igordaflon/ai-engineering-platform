using System.Net;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;

namespace AIEngineeringPlatform.Web.Authentication;

/// <summary>
/// No modo de desenvolvimento qualquer pessoa escolhe com quem entrar, inclusive Segurança e Tech Lead. Por isso
/// esse modo só atende esta máquina: o servidor se recusa a escutar na rede e rejeita conexões de fora.
/// </summary>
internal static class LoopbackGuard
{
    public static IApplicationBuilder UseLoopbackOnly(this IApplicationBuilder app) => app.Use(async (context, next) =>
    {
        if (context.Connection.RemoteIpAddress is not { } address || !IPAddress.IsLoopback(address))
        {
            context.Response.StatusCode = StatusCodes.Status403Forbidden;
            await context.Response.WriteAsync("O modo de desenvolvimento só atende conexões desta máquina.");
            return;
        }

        await next(context);
    });

    /// <summary>Encerra o servidor se algum endereço configurado aceitar conexões da rede.</summary>
    public static void StopUnlessLoopback(WebApplication app)
    {
        var addresses = app.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()?.Addresses ?? [];
        var exposed = addresses.Where(address => !IsLoopback(address)).ToList();
        if (exposed.Count == 0)
        {
            return;
        }

        app.Logger.LogCritical(
            "O modo de desenvolvimento só pode escutar em localhost, e o painel foi configurado em {Addresses}. Encerrando.",
            string.Join(", ", exposed));
        app.Lifetime.StopApplication();
    }

    internal static bool IsLoopback(string address)
    {
        if (!Uri.TryCreate(address.Replace("://+", "://0.0.0.0").Replace("://*", "://0.0.0.0"), UriKind.Absolute, out var uri))
        {
            return false;
        }

        return uri.IsLoopback || (IPAddress.TryParse(uri.Host.Trim('[', ']'), out var ip) && IPAddress.IsLoopback(ip));
    }
}
