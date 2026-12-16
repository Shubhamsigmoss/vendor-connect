using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using VendorConnect.Api.Modules.Identity.Entities;

namespace VendorConnect.Api.Modules.Identity.Services;

public sealed class JwtSettings
{
    public const string SectionName = "Jwt";
    public string Key { get; set; } = string.Empty;
    public string Issuer { get; set; } = "AgaveVendorConnect";
    public string Audience { get; set; } = "AgaveVendorConnectPortal";
    public int ExpiryMinutes { get; set; } = 30;
    public int RefreshDays { get; set; } = 7;
}

public sealed class JwtTokenService(IOptions<JwtSettings> options)
{
    private readonly JwtSettings _settings = options.Value;

    public (string Token, DateTime ExpiresAtUtc) GenerateToken(
        VcUser user,
        IReadOnlyList<string> roles,
        Guid sessionId)
    {
        var keyBytes = Encoding.UTF8.GetBytes(_settings.Key);
        var credentials = new SigningCredentials(
            new SymmetricSecurityKey(keyBytes),
            SecurityAlgorithms.HmacSha256);

        var claims = new List<Claim>
        {
            new(JwtRegisteredClaimNames.Sub, user.Id.ToString()),
            new(ClaimTypes.NameIdentifier, user.Id.ToString()),
            new("sid", sessionId.ToString()),
            new(JwtRegisteredClaimNames.Email, user.Email),
            new(ClaimTypes.Email, user.Email),
            new(ClaimTypes.Name, user.FullName),
            new(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString("N"))
        };

        if (user.VendorId.HasValue)
        {
            claims.Add(new Claim("vendor_id", user.VendorId.Value.ToString()));
        }

        if (!string.IsNullOrWhiteSpace(user.VendorName))
        {
            claims.Add(new Claim("vendor_name", user.VendorName));
        }

        foreach (var role in roles)
        {
            claims.Add(new Claim(ClaimTypes.Role, role));
        }

        var expiresAtUtc = DateTime.UtcNow.AddMinutes(_settings.ExpiryMinutes);
        var token = new JwtSecurityToken(
            issuer: _settings.Issuer,
            audience: _settings.Audience,
            claims: claims,
            expires: expiresAtUtc,
            signingCredentials: credentials);

        return (new JwtSecurityTokenHandler().WriteToken(token), expiresAtUtc);
    }
}
