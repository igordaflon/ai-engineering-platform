using System.Security.Claims;
using AIEngineeringPlatform.Core.Specifications;
using AIEngineeringPlatform.Infrastructure;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authentication.OpenIdConnect;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Identity.Web;

namespace AIEngineeringPlatform.Web.Authentication;

/// <summary>Como as pessoas entram no painel.</summary>
internal enum AuthenticationMode
{
    /// <summary>Microsoft Entra ID, com os papéis vindos dos app roles do registro do aplicativo.</summary>
    EntraId,

    /// <summary>Usuários fictícios para testar o fluxo numa máquina. Só no ambiente Development e só em localhost.</summary>
    Development,
}

/// <summary>Configuração do login (seção "Authentication"). Os dados do Entra ID ficam na seção "AzureAd".</summary>
internal sealed class AuthenticationSettings
{
    public const string SectionName = "Authentication";

    public AuthenticationMode Mode { get; set; } = AuthenticationMode.EntraId;

    /// <summary>Por quanto tempo o login vale sem uso. Cada acesso renova o prazo.</summary>
    public int SessionHours { get; set; } = 8;

    /// <summary>Quanto tempo depois do login ainda vale para assinar, rejeitar, iniciar e descartar.</summary>
    public int RecentSignInMinutes { get; set; } = 10;

    public TimeSpan RecentSignInWindow => TimeSpan.FromMinutes(RecentSignInMinutes);
}

internal static class PlatformPolicies
{
    /// <summary>Pessoa autenticada com pelo menos um papel da plataforma.</summary>
    public const string Member = "PlatformMember";

    /// <summary>A visão geral: igual a <see cref="Member"/>, ou aberta, se Web:AllowAnonymousOverview estiver ligado.</summary>
    public const string Overview = "PlatformOverview";
}

internal static class PlatformAuthentication
{
    /// <summary>O tipo de claim dos papéis: o mesmo nome que o Entra ID usa para os app roles.</summary>
    public const string RoleClaimType = "roles";

    /// <summary>O id estável da pessoa: o object id no Entra ID.</summary>
    public const string ObjectIdClaimType = "oid";

    public const string NameClaimType = "name";

    private static readonly string[] MultiTenantAuthorities = ["common", "organizations", "consumers"];

    public static AuthenticationMode AddPlatformAuthentication(this WebApplicationBuilder builder, WebOptions web)
    {
        var settings = builder.Configuration.GetSection(AuthenticationSettings.SectionName).Get<AuthenticationSettings>()
            ?? new AuthenticationSettings();
        if (settings.SessionHours is < 1 or > 24)
        {
            throw new PlatformConfigurationException("Authentication:SessionHours deve ficar entre 1 e 24.");
        }

        if (settings.RecentSignInMinutes is < 1 or > 60)
        {
            throw new PlatformConfigurationException("Authentication:RecentSignInMinutes deve ficar entre 1 e 60.");
        }

        var session = TimeSpan.FromHours(settings.SessionHours);
        if (settings.Mode == AuthenticationMode.Development)
        {
            if (!builder.Environment.IsDevelopment())
            {
                throw new PlatformConfigurationException(
                    "Authentication:Mode \"Development\" usa usuários fictícios e só funciona no ambiente Development. "
                    + "Em qualquer outro ambiente, configure o Entra ID.");
            }

            builder.Services
                .AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme)
                .AddCookie(options => ConfigureCookie(options, session, builder.Environment));
        }
        else
        {
            ValidateEntraId(builder.Configuration.GetSection("AzureAd"));
            builder.Services
                .AddAuthentication(OpenIdConnectDefaults.AuthenticationScheme)
                .AddMicrosoftIdentityWebApp(
                    options =>
                    {
                        builder.Configuration.Bind("AzureAd", options);
                        options.TokenValidationParameters.RoleClaimType = RoleClaimType;
                        options.TokenValidationParameters.NameClaimType = NameClaimType;
                        TrackSignInTime(options.Events);
                    },
                    options => ConfigureCookie(options, session, builder.Environment));
        }

        builder.Services.AddAuthorizationBuilder()
            .AddPolicy(PlatformPolicies.Member, policy => policy.RequireAuthenticatedUser().RequireRole(RoleNames))
            .AddPolicy(PlatformPolicies.Overview, policy =>
            {
                if (web.AllowAnonymousOverview)
                {
                    policy.RequireAssertion(_ => true);
                }
                else
                {
                    policy.RequireAuthenticatedUser().RequireRole(RoleNames);
                }
            });
        builder.Services.AddCascadingAuthenticationState();
        builder.Services.AddSingleton(settings);
        return settings.Mode;
    }

    public static void MapPlatformAuthentication(this WebApplication app, AuthenticationMode mode)
    {
        var auth = app.MapGroup("/auth").AllowAnonymous();

        auth.MapGet("/login", (string? returnUrl) => mode == AuthenticationMode.Development
            ? Results.Redirect("/login?returnUrl=" + Uri.EscapeDataString(LocalOrRoot(returnUrl)))
            : Results.Challenge(
                new AuthenticationProperties { RedirectUri = LocalOrRoot(returnUrl) },
                [OpenIdConnectDefaults.AuthenticationScheme]));

        // POST com antiforgery: um link ou uma imagem em outro site não consegue deslogar ninguém.
        auth.MapPost("/logout", () =>
        {
            var properties = new AuthenticationProperties { RedirectUri = mode == AuthenticationMode.Development ? "/login" : "/" };
            return mode == AuthenticationMode.Development
                ? Results.SignOut(properties, [CookieAuthenticationDefaults.AuthenticationScheme])
                : Results.SignOut(properties, [CookieAuthenticationDefaults.AuthenticationScheme, OpenIdConnectDefaults.AuthenticationScheme]);
        });

        // Confirmação de identidade antes de uma ação sensível: o Entra ID pede as credenciais de novo.
        auth.MapGet("/reauth", (string? returnUrl) =>
        {
            var target = LocalOrRoot(returnUrl);
            if (mode == AuthenticationMode.Development)
            {
                return Results.Redirect("/login?returnUrl=" + Uri.EscapeDataString(target));
            }

            var properties = new AuthenticationProperties { RedirectUri = target };
            properties.Items[RecentSignIn.ReauthenticationItem] = "1";
            return Results.Challenge(properties, [OpenIdConnectDefaults.AuthenticationScheme]);
        });

        if (mode == AuthenticationMode.Development)
        {
            auth.MapPost("/dev-login", ([FromForm] string userId, [FromForm] string? returnUrl) =>
            {
                if (DevelopmentUsers.Find(userId) is not { } user)
                {
                    return Results.BadRequest();
                }

                var identity = new ClaimsIdentity(
                    [
                        new Claim(ObjectIdClaimType, user.Id),
                        new Claim(NameClaimType, user.Name),
                        RecentSignIn.Claim(DateTimeOffset.UtcNow),
                        .. user.Roles.Select(role => new Claim(RoleClaimType, role.ToString())),
                    ],
                    CookieAuthenticationDefaults.AuthenticationScheme,
                    NameClaimType,
                    RoleClaimType);
                return Results.SignIn(
                    new ClaimsPrincipal(identity),
                    new AuthenticationProperties { RedirectUri = LocalOrRoot(returnUrl), IsPersistent = false },
                    CookieAuthenticationDefaults.AuthenticationScheme);
            });
        }
    }

    /// <summary>
    /// A pessoa como a spec a vê. Nulo para quem não entrou ou não tem papel na plataforma: essa pessoa só
    /// pode ver a visão geral, e nunca editar ou assinar.
    /// </summary>
    public static SpecActor? ToActor(this ClaimsPrincipal principal)
    {
        if (principal.Identity?.IsAuthenticated != true)
        {
            return null;
        }

        var id = principal.FindFirstValue(ObjectIdClaimType) ?? principal.GetObjectId();
        var roles = Enum.GetValues<PlatformRole>().Where(role => principal.IsInRole(role.ToString())).ToArray();
        if (string.IsNullOrWhiteSpace(id) || id == SpecActor.SystemId || roles.Length == 0)
        {
            return null;
        }

        var name = principal.FindFirstValue(NameClaimType) ?? principal.GetDisplayName() ?? id;
        return SpecActor.Person(id, name, roles);
    }

    /// <summary>Só caminhos deste site. Um returnUrl externo levaria a pessoa, já autenticada, para outro lugar.</summary>
    internal static string LocalOrRoot(string? returnUrl) =>
        returnUrl is { Length: > 0 } url
        && url[0] == '/'
        && (url.Length == 1 || (url[1] != '/' && url[1] != '\\'))
        && !url.Contains('\\')
        && !url.Any(char.IsControl)
            ? url
            : "/";

    private static string[] RoleNames => Enum.GetNames<PlatformRole>();

    /// <summary>
    /// Grava no cookie quando a pessoa digitou as credenciais: o auth_time do token, se o Entra ID o enviar
    /// (habilite o claim opcional auth_time no registro do aplicativo), ou o momento da confirmação de
    /// identidade, que pede prompt=login e max_age=0.
    /// </summary>
    private static void TrackSignInTime(OpenIdConnectEvents events)
    {
        var redirect = events.OnRedirectToIdentityProvider;
        events.OnRedirectToIdentityProvider = async context =>
        {
            if (context.Properties.Items.ContainsKey(RecentSignIn.ReauthenticationItem))
            {
                context.ProtocolMessage.Prompt = "login";
                context.ProtocolMessage.MaxAge = "0";
            }

            await redirect(context);
        };

        var validated = events.OnTokenValidated;
        events.OnTokenValidated = async context =>
        {
            await validated(context);
            var reauthentication = context.Properties?.Items.ContainsKey(RecentSignIn.ReauthenticationItem) == true;
            DateTimeOffset? signedInAt = long.TryParse(
                context.Principal?.FindFirstValue("auth_time"), System.Globalization.NumberStyles.Integer,
                System.Globalization.CultureInfo.InvariantCulture, out var seconds)
                ? DateTimeOffset.FromUnixTimeSeconds(seconds)
                : reauthentication ? DateTimeOffset.UtcNow : null;
            if (signedInAt is { } at && context.Principal?.Identity is ClaimsIdentity identity)
            {
                identity.AddClaim(RecentSignIn.Claim(at));
            }
        };
    }

    private static void ConfigureCookie(CookieAuthenticationOptions options, TimeSpan session, IWebHostEnvironment environment)
    {
        options.Cookie.Name = "aiep.auth";
        options.Cookie.HttpOnly = true;
        options.Cookie.SameSite = SameSiteMode.Lax;
        options.Cookie.SecurePolicy = environment.IsDevelopment() ? CookieSecurePolicy.SameAsRequest : CookieSecurePolicy.Always;
        options.ExpireTimeSpan = session;
        options.SlidingExpiration = true;
        options.LoginPath = "/auth/login";
        options.AccessDeniedPath = "/acesso-negado";
    }

    private static void ValidateEntraId(IConfigurationSection section)
    {
        var errors = new List<string>();
        if (string.IsNullOrWhiteSpace(section["ClientId"]))
        {
            errors.Add("AzureAd:ClientId está vazio.");
        }

        var tenant = section["TenantId"];
        if (string.IsNullOrWhiteSpace(tenant))
        {
            errors.Add("AzureAd:TenantId está vazio.");
        }
        else if (MultiTenantAuthorities.Contains(tenant.Trim(), StringComparer.OrdinalIgnoreCase))
        {
            errors.Add($"AzureAd:TenantId \"{tenant}\" aceita contas de qualquer organização. Use o id do tenant da empresa.");
        }

        if (errors.Count > 0)
        {
            throw new PlatformConfigurationException(
                "O login usa o Entra ID e a configuração está incompleta. " + string.Join(" ", errors)
                + " Para testar numa máquina sem Entra ID, use Authentication:Mode \"Development\" no ambiente Development.");
        }
    }
}
