namespace VendorConnect.Api.Modules.Identity.Entities;

public sealed class VcAuthSession
{
    public Guid SessionId { get; set; }
    public int UserId { get; set; }
    public string Email { get; set; } = string.Empty;
    public string FullName { get; set; } = string.Empty;
    public int? VendorId { get; set; }
    public string? VendorName { get; set; }
    public string RolesCsv { get; set; } = string.Empty;
    public DateTime CreatedAtUtc { get; set; }
    public DateTime ExpiresAtUtc { get; set; }
    public byte[] CurrentRefreshTokenHash { get; set; } = [];
    public byte[]? PreviousRefreshTokenHash { get; set; }
}
