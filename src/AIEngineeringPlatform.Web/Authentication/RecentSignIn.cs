using System.Globalization;
using System.Security.Claims;

namespace AIEngineeringPlatform.Web.Authentication;

/// <summary>
/// Assinar, rejeitar, iniciar o desenvolvimento e descartar exigem um login recente: uma sessão esquecida aberta
/// não basta para carimbar uma spec em nome de alguém.
/// </summary>
internal static class RecentSignIn
{
    /// <summary>Quando a pessoa digitou as credenciais, em segundos Unix. Gravado no cookie no login.</summary>
    public const string ClaimType = "aiep_auth_time";

    /// <summary>Marca, nas propriedades do desafio, que é uma confirmação de identidade.</summary>
    public const string ReauthenticationItem = "aiep.reauth";

    public static Claim Claim(DateTimeOffset at) =>
        new(ClaimType, at.ToUnixTimeSeconds().ToString(CultureInfo.InvariantCulture), ClaimValueTypes.Integer64);

    public static DateTimeOffset? SignedInAt(ClaimsPrincipal principal) =>
        long.TryParse(principal.FindFirstValue(ClaimType), NumberStyles.Integer, CultureInfo.InvariantCulture, out var seconds)
            ? DateTimeOffset.FromUnixTimeSeconds(seconds)
            : null;

    public static bool IsRecent(ClaimsPrincipal principal, TimeSpan window, DateTimeOffset now) =>
        SignedInAt(principal) is { } at && at <= now.AddMinutes(1) && now - at <= window;

    /// <summary>O caminho que pede o login de novo e volta para a página.</summary>
    public static string Url(string returnUrl) => "/auth/reauth?returnUrl=" + Uri.EscapeDataString(returnUrl);
}

/// <summary>A ação exige um login recente. A página oferece confirmar a identidade e voltar.</summary>
internal sealed class RecentSignInRequiredException(TimeSpan window)
    : Exception($"Por segurança, esta ação exige que você tenha entrado nos últimos {window.TotalMinutes:0} minutos. Confirme sua identidade e tente de novo.");
