namespace VendorConnect.Api.Modules.VendorPortal;

public sealed record VendorOutletDto(
    int OutletId,
    string OutletName,
    string? ShortCode,
    string? CityName);

public sealed record VendorIndentSkuDto(
    int RmId,
    string RmCode,
    string RmName,
    decimal RequiredQty,
    decimal? ApprovedRate,
    decimal TaxPercent);

public sealed record VendorIndentDto(
    int IndentId,
    int OutletId,
    string OutletName,
    DateTime? IndentDate,
    string? Remarks,
    IReadOnlyList<VendorIndentSkuDto> Items);

public sealed record VendorInvoiceDto(
    long PurchaseVoucherId,
    string VoucherNo,
    DateTime? PurchaseDate,
    string? InvoiceDate,
    int? OutletId,
    string OutletName,
    int? PoId,
    decimal InvoiceValue,
    decimal TotalPrice,
    string Status,
    string? VerifiedBy,
    DateTime? VerifiedDateTime,
    string? Remarks,
    string? File1Url,
    DateTime? CreatedAt);

public sealed record VendorInvoiceLineDto(
    long PurchaseId,
    int RmId,
    string RmCode,
    string RmName,
    decimal Quantity,
    decimal UnitPrice,
    decimal Price,
    decimal Tax,
    decimal Total);

public sealed record VendorInvoiceDetailDto(
    VendorInvoiceDto Header,
    IReadOnlyList<VendorInvoiceLineDto> Items);

public sealed record VendorGrnStatusDto(
    long PurchaseVoucherId,
    string VoucherNo,
    string OutletName,
    DateTime? PurchaseDate,
    string VerificationStatus,
    string? VerifiedBy,
    DateTime? VerifiedDateTime,
    int DocumentCount,
    string? Remarks);

public sealed record VendorDocumentDto(
    string Source,
    long DocumentId,
    string DocumentType,
    string FileName,
    string? MimeType,
    long? SizeBytes,
    DateTime? CreatedAt,
    long? PurchaseVoucherId);

public sealed record CreateVendorInvoiceItemRequest(
    int RmId,
    decimal Quantity,
    decimal UnitPrice,
    decimal TaxPercent);

public sealed record CreateVendorInvoiceRequest(
    string VoucherNo,
    string InvoiceDate,
    int OutletId,
    int? PoId,
    string? Remarks,
    IReadOnlyList<CreateVendorInvoiceItemRequest> Items,
    string? PriceVarianceReason = null);

public sealed record BrandDto(
    int BrandId,
    string BrandName);

public sealed record VendorPaymentTransactionDto(
    long PaymentId,
    long PurchaseVoucherId,
    int VendorId,
    int? BrandId,
    string? BrandName,
    decimal PaidAmount,
    string PaymentType,
    string PaymentSource,
    string? ReferenceNo,
    DateTime PaymentDate,
    string? Remarks,
    string? CreatedBy,
    DateTime CreatedAtUtc);

public sealed record VendorPaymentDto(
    long PurchaseVoucherId,
    string VoucherNo,
    string OutletName,
    decimal InvoiceAmount,
    decimal PaidAmount,
    decimal OutstandingAmount,
    DateTime? PaymentDate,
    string PaymentStatus,
    string? Remarks,
    int? BrandId = null,
    string? BrandName = null,
    string? LatestPaymentSource = null,
    string? LatestReferenceNo = null,
    int TransactionCount = 0,
    IReadOnlyList<VendorPaymentTransactionDto>? Transactions = null);

public sealed record RecordVendorPaymentRequest(
    long PurchaseVoucherId,
    decimal PaidAmount,
    string PaymentSource,
    int? BrandId = null,
    string? BrandName = null,
    string? ReferenceNo = null,
    DateTime? PaymentDate = null,
    string? Remarks = null);

public sealed record VendorPurchaseOrderItemDto(
    long PoItemId,
    int RmId,
    string RmName,
    decimal Quantity,
    decimal Rate,
    decimal TaxPercent,
    decimal Tax,
    decimal LineTotal);

public sealed record VendorPurchaseOrderDto(
    long PoId,
    string PoNumber,
    DateTime? PoDate,
    DateTime? DeliveryDate,
    int? OutletId,
    string OutletName,
    string PoStatus,
    string? PoModel,
    decimal TotalAmount,
    IReadOnlyList<VendorPurchaseOrderItemDto> Items,
    int SupplyCount = 0,
    decimal SuppliedAmount = 0m);

public sealed record VendorSkuDto(
    int MappingId,
    int RmId,
    string RmCode,
    string RmName,
    decimal RmPrice,
    decimal TaxPercent,
    int? LeadTimeDays,
    bool IsContractPrice);

public sealed record VendorTrendPointDto(
    string Month,
    decimal Revenue,
    decimal PoValue,
    int SupplyCount);

public sealed record VendorSyncResultDto(
    int SyncedInvoices,
    int SyncedItems,
    int SyncedPayments,
    DateTime SyncedAtUtc);
