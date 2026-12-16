namespace VendorConnect.Api.Modules.Identity.Contracts;

public sealed record LoginRequest(string Email, string Password);

public sealed record UserProfileDto(
    int Id,
    string Email,
    string FullName,
    int? VendorId,
    string? VendorName,
    bool IsActive,
    IReadOnlyList<string> Roles,
    DateTime CreatedAtUtc,
    DateTime? LastLoginAtUtc);

public sealed record LoginResponse(
    string AccessToken,
    DateTime ExpiresAtUtc,
    UserProfileDto User);
