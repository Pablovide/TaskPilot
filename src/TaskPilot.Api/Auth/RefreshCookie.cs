namespace TaskPilot.Api.Auth;

/// <summary>The <c>tp_refresh</c> cookie (ADR 0032): HttpOnly, SameSite=Strict, scoped to the auth routes.</summary>
public static class RefreshCookie
{
    public const string Name = "tp_refresh";

    public const string CookiePath = "/api/v1/auth";

    public static void Append(HttpResponse response, string token, DateTimeOffset expiresAt, DateTimeOffset now, bool secure)
    {
        var maxAge = TimeSpan.FromSeconds(Math.Max(0, Math.Floor((expiresAt - now).TotalSeconds)));
        response.Cookies.Append(Name, token, Options(secure, maxAge));
    }

    public static void Clear(HttpResponse response, bool secure)
    {
        response.Cookies.Append(Name, string.Empty, Options(secure, TimeSpan.Zero));
    }

    private static CookieOptions Options(bool secure, TimeSpan maxAge) => new()
    {
        HttpOnly = true,
        SameSite = SameSiteMode.Strict,
        Secure = secure,
        Path = CookiePath,
        MaxAge = maxAge,
    };
}
