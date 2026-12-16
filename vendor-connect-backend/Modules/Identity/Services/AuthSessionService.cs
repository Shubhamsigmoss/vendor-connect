using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using VendorConnect.Api.Data;
using VendorConnect.Api.Modules.Identity.Contracts;
using VendorConnect.Api.Modules.Identity.Entities;

namespace VendorConnect.Api.Modules.Identity.Services;

public sealed record IssuedSessionResult(
    LoginResponse Response,
    string RefreshToken,
    DateTime RefreshTokenExpiresAtUtc);

public sealed class AuthSessionService(
    VendorConnectDbContext db,
    JwtTokenService jwtTokenService,
    IOptions<JwtSettings> jwtOptions)
{
    private readonly JwtSettings _jwtSettings = jwtOptions.Value;

    public async Task<IssuedSessionResult> CreateSessionAsync(
        VcUser user,
        IReadOnlyList<string> roles,
        CancellationToken cancellationToken)
    {
        var sessionId = Guid.NewGuid();
        var refreshToken = GenerateRefreshToken();
        var refreshHash = HashToken(refreshToken);
        var now = DateTime.UtcNow;
        var refreshExpiresAtUtc = now.AddDays(_jwtSettings.RefreshDays);

        db.VcAuthSessions.Add(new VcAuthSession
        {
            SessionId = sessionId,
            UserId = user.Id,
            Email = user.Email,
            FullName = user.FullName,
            VendorId = user.VendorId,
            VendorName = user.VendorName,
            RolesCsv = string.Join(",", roles),
            CreatedAtUtc = now,
            ExpiresAtUtc = refreshExpiresAtUtc,
            CurrentRefreshTokenHash = refreshHash,
            PreviousRefreshTokenHash = null
        });

        await db.SaveChangesAsync(cancellationToken);

        var (accessToken, expiresAtUtc) = jwtTokenService.GenerateToken(user, roles, sessionId);
        var profile = MapProfile(user, roles);
        return new IssuedSessionResult(
            new LoginResponse(accessToken, expiresAtUtc, profile),
            refreshToken,
            refreshExpiresAtUtc);
    }

    public async Task<IssuedSessionResult?> RefreshAsync(
        string refreshToken,
        CancellationToken cancellationToken)
    {
        var tokenHash = HashToken(refreshToken);
        var now = DateTime.UtcNow;

        var session = await db.VcAuthSessions.SingleOrDefaultAsync(
            s => s.CurrentRefreshTokenHash == tokenHash || s.PreviousRefreshTokenHash == tokenHash,
            cancellationToken);

        if (session is null || session.ExpiresAtUtc <= now)
        {
            if (session is not null)
            {
                db.VcAuthSessions.Remove(session);
                await db.SaveChangesAsync(cancellationToken);
            }
            return null;
        }

        var user = await db.VcUsers
            .AsNoTracking()
            .SingleOrDefaultAsync(u => u.Id == session.UserId, cancellationToken);

        if (user is null || !user.IsActive)
        {
            db.VcAuthSessions.Remove(session);
            await db.SaveChangesAsync(cancellationToken);
            return null;
        }

        string[] roles = [RoleCodes.Vendor];

        var newRefreshToken = GenerateRefreshToken();
        var newRefreshHash = HashToken(newRefreshToken);
        var newExpiresAtUtc = now.AddDays(_jwtSettings.RefreshDays);

        session.PreviousRefreshTokenHash = session.CurrentRefreshTokenHash;
        session.CurrentRefreshTokenHash = newRefreshHash;
        session.ExpiresAtUtc = newExpiresAtUtc;
        session.RolesCsv = string.Join(",", roles);

        await db.SaveChangesAsync(cancellationToken);

        var (accessToken, accessExpiresAtUtc) = jwtTokenService.GenerateToken(user, roles, session.SessionId);
        var profile = MapProfile(user, roles);
        return new IssuedSessionResult(
            new LoginResponse(accessToken, accessExpiresAtUtc, profile),
            newRefreshToken,
            newExpiresAtUtc);
    }

    public async Task<bool> DeleteSessionAsync(Guid sessionId, CancellationToken cancellationToken)
    {
        var session = await db.VcAuthSessions.SingleOrDefaultAsync(s => s.SessionId == sessionId, cancellationToken);
        if (session is null) return false;

        db.VcAuthSessions.Remove(session);
        await db.SaveChangesAsync(cancellationToken);
        return true;
    }

    public async Task<bool> DeleteSessionByRefreshTokenAsync(string refreshToken, CancellationToken cancellationToken)
    {
        var tokenHash = HashToken(refreshToken);
        var session = await db.VcAuthSessions.SingleOrDefaultAsync(
            s => s.CurrentRefreshTokenHash == tokenHash || s.PreviousRefreshTokenHash == tokenHash,
            cancellationToken);
        if (session is null) return false;

        db.VcAuthSessions.Remove(session);
        await db.SaveChangesAsync(cancellationToken);
        return true;
    }

    public async Task<bool> IsSessionActiveAsync(Guid sessionId, CancellationToken cancellationToken)
    {
        var now = DateTime.UtcNow;
        return await db.VcAuthSessions
            .AsNoTracking()
            .AnyAsync(s => s.SessionId == sessionId && s.ExpiresAtUtc > now, cancellationToken);
    }

    private static string GenerateRefreshToken()
    {
        Span<byte> bytes = stackalloc byte[32];
        RandomNumberGenerator.Fill(bytes);
        return Convert.ToBase64String(bytes)
            .Replace('+', '-')
            .Replace('/', '_')
            .TrimEnd('=');
    }

    private static byte[] HashToken(string token) =>
        SHA256.HashData(Encoding.UTF8.GetBytes(token));

    private static UserProfileDto MapProfile(VcUser user, IReadOnlyList<string> roles) =>
        new(
            user.Id,
            user.Email,
            user.FullName,
            user.VendorId,
            user.VendorName,
            user.IsActive,
            roles,
            user.CreatedAtUtc,
            user.LastLoginAtUtc);
}
