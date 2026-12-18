using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using VendorConnect.Api.Data;
using VendorConnect.Api.Modules.Identity.Contracts;
using VendorConnect.Api.Modules.Identity.Services;
using VendorConnect.Api.Modules.VendorPortal;

namespace VendorConnect.Api.Modules.Identity.Controllers;

[ApiController]
[Route("api/auth")]
public sealed class AuthController(
    VendorConnectDbContext db,
    AuthSessionService sessionService,
    VendorPortalService vendorService) : ControllerBase
{
    [HttpPost("login")]
    [AllowAnonymous]
    [EnableRateLimiting("AuthStrict")]
    public async Task<IActionResult> Login([FromBody] LoginRequest request, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(request.Email) || string.IsNullOrWhiteSpace(request.Password))
        {
            return BadRequest(new { message = "Email and password are required." });
        }

        var normalizedInput = request.Email.Trim().ToLowerInvariant();
        var user = await db.VcUsers
            .SingleOrDefaultAsync(
                u => u.Email == normalizedInput || u.FullName.ToLower() == normalizedInput,
                cancellationToken);

        if (user is null || !BCrypt.Net.BCrypt.Verify(request.Password, user.PasswordHash))
        {
            await vendorService.LogAuditAsync(
                user?.VendorId,
                user?.Id,
                normalizedInput,
                "Login",
                "AuthSession",
                null,
                new { reason = "Invalid credentials" },
                HttpContext.Connection.RemoteIpAddress?.ToString(),
                Request.Headers.UserAgent.ToString(),
                "Failed",
                cancellationToken);
            return Unauthorized(new { message = "Invalid User Name or Password." });
        }

        if (!user.IsActive)
        {
            await vendorService.LogAuditAsync(
                user.VendorId,
                user.Id,
                user.Email,
                "Login",
                "AuthSession",
                null,
                new { reason = "Account deactivated" },
                HttpContext.Connection.RemoteIpAddress?.ToString(),
                Request.Headers.UserAgent.ToString(),
                "Failed",
                cancellationToken);
            return StatusCode(StatusCodes.Status403Forbidden, new { message = "Account is deactivated." });
        }

        string[] roles = [RoleCodes.Vendor];
        user.LastLoginAtUtc = DateTime.UtcNow;
        await db.SaveChangesAsync(cancellationToken);

        var issued = await sessionService.CreateSessionAsync(user, roles, cancellationToken);
        Response.Headers.CacheControl = "no-store";
        AuthRefreshCookie.Set(Request, Response, issued.RefreshToken, issued.RefreshTokenExpiresAtUtc);

        await vendorService.LogAuditAsync(
            user.VendorId,
            user.Id,
            user.Email,
            "Login",
            "AuthSession",
            null,
            new { user.FullName, user.VendorName },
            HttpContext.Connection.RemoteIpAddress?.ToString(),
            Request.Headers.UserAgent.ToString(),
            "Success",
            cancellationToken);

        return Ok(issued.Response);
    }

    [HttpPost("refresh")]
    [AllowAnonymous]
    public async Task<IActionResult> Refresh(CancellationToken cancellationToken)
    {
        var refreshToken = AuthRefreshCookie.Read(Request);
        if (refreshToken is null)
        {
            AuthRefreshCookie.Clear(Request, Response);
            return Unauthorized(new { message = "Your session has expired. Please sign in again." });
        }

        var issued = await sessionService.RefreshAsync(refreshToken, cancellationToken);
        if (issued is null)
        {
            AuthRefreshCookie.Clear(Request, Response);
            return Unauthorized(new { message = "Your session has expired. Please sign in again." });
        }

        Response.Headers.CacheControl = "no-store";
        AuthRefreshCookie.Set(Request, Response, issued.RefreshToken, issued.RefreshTokenExpiresAtUtc);
        return Ok(issued.Response);
    }

    [HttpPost("logout")]
    [AllowAnonymous]
    public async Task<IActionResult> Logout(CancellationToken cancellationToken)
    {
        var revoked = false;
        if (Guid.TryParse(User.FindFirstValue("sid"), out var sessionId))
        {
            revoked = await sessionService.DeleteSessionAsync(sessionId, cancellationToken);
        }
        else
        {
            var refreshToken = AuthRefreshCookie.Read(Request);
            if (refreshToken is not null)
            {
                revoked = await sessionService.DeleteSessionByRefreshTokenAsync(refreshToken, cancellationToken);
            }
        }

        AuthRefreshCookie.Clear(Request, Response);
        if (int.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var logoutUserId))
        {
            var logoutVendorId = int.TryParse(User.FindFirstValue("vendor_id"), out var vid) ? vid : (int?)null;
            await vendorService.LogAuditAsync(
                logoutVendorId,
                logoutUserId,
                User.FindFirstValue(ClaimTypes.Email),
                "Logout",
                "AuthSession",
                null,
                new { revoked },
                HttpContext.Connection.RemoteIpAddress?.ToString(),
                Request.Headers.UserAgent.ToString(),
                "Success",
                cancellationToken);
        }
        return Ok(new { revoked });
    }

    [HttpGet("me")]
    [Authorize]
    public async Task<IActionResult> Me(CancellationToken cancellationToken)
    {
        var idClaim = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (!int.TryParse(idClaim, out var userId))
        {
            return Unauthorized();
        }

        var user = await db.VcUsers
            .AsNoTracking()
            .SingleOrDefaultAsync(u => u.Id == userId, cancellationToken);

        if (user is null || !user.IsActive)
        {
            return Unauthorized();
        }

        return Ok(new UserProfileDto(
            user.Id,
            user.Email,
            user.FullName,
            user.VendorId,
            user.VendorName,
            user.IsActive,
            [RoleCodes.Vendor],
            user.CreatedAtUtc,
            user.LastLoginAtUtc));
    }
}
