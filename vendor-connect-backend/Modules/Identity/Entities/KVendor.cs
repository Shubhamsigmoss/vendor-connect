namespace VendorConnect.Api.Modules.Identity.Entities;

/// <summary>
/// Read-only projection of the shared dbo.K_Vendors master table in AGAVEWEBCLOUD.
/// </summary>
public sealed class KVendor
{
    public int VendorId { get; set; }
    public string VendorName { get; set; } = string.Empty;
    public string? EmailId { get; set; }
    public string? Gstin { get; set; }
    public string? Status { get; set; }
}
