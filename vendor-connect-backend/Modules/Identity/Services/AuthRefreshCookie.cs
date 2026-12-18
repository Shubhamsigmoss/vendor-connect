namespace VendorConnect.Api.Modules.Identity.Services;

public static class AuthRefreshCookie
{
    public const string Name = "vc_refresh";

    public static void Set(HttpRequest request, HttpResponse response, string token, DateTime expiresAtUtc)
    {
        response.Cookies.Append(Name, token, new CookieOptions
        {
            HttpOnly = true,
            Secure = request.IsHttps,
            SameSite = request.IsHttps ? SameSiteMode.None : SameSiteMode.Lax,
            Path = "/api/auth",
            Expires = expiresAtUtc
        });
    }

    public static void Clear(HttpRequest request, HttpResponse response)
    {
        response.Cookies.Delete(Name, new CookieOptions
        {
            HttpOnly = true,
            Secure = request.IsHttps,
            SameSite = request.IsHttps ? SameSiteMode.None : SameSiteMode.Lax,
            Path = "/api/auth"
        });
    }

    public static string? Read(HttpRequest request)
    {
        if (!request.Cookies.TryGetValue(Name, out var value) || string.IsNullOrWhiteSpace(value))
            return null;

        var trimmed = value.Trim();
        return trimmed.Length is > 0 and <= 256 &&
               trimmed.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_')
            ? trimmed
            : null;
    }
}
