using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;

namespace IMS.Models.Modules.Hostel
{
    public class HostelUserContext
    {
        public Guid UserId { get; set; }
        public string UserName { get; set; } = string.Empty;
        public string Email { get; set; } = string.Empty;
        public bool IsAdminOrWarden { get; set; }
        public bool IsAccountant { get; set; }
        public bool IsStudent { get; set; }
        public Guid? OwnHostelStudentId { get; set; }
        public bool CanManageOperations => IsAdminOrWarden;
        public bool CanManageFinance => IsAdminOrWarden || IsAccountant;
        public bool CanReadDirectory => IsAdminOrWarden || IsAccountant;
    }

    public class HostelActionResult
    {
        public bool Success { get; set; }
        public bool IsWarning { get; set; }
        public int StatusCode { get; set; } = 200;
        public string Message { get; set; } = string.Empty;
        public Guid? Id { get; set; }
        public string? Code { get; set; }
        public object? Data { get; set; }

        public static HostelActionResult Ok(string message, Guid? id = null, string? code = null, object? data = null)
            => new() { Success = true, StatusCode = 200, Message = message, Id = id, Code = code, Data = data };

        public static HostelActionResult Created(string message, Guid id, string? code = null, object? data = null)
            => new() { Success = true, StatusCode = 201, Message = message, Id = id, Code = code, Data = data };

        public static HostelActionResult Warn(string message, int statusCode = 422)
            => new() { Success = false, IsWarning = true, StatusCode = statusCode, Message = message };

        public static HostelActionResult Fail(string message, int statusCode = 400)
            => new() { Success = false, StatusCode = statusCode, Message = message };
    }

    public class HostelPagedQuery
    {
        public int Page { get; set; } = 1;
        public int PageSize { get; set; } = 20;
        public string? Search { get; set; }
        public string? SortBy { get; set; }
        public bool SortDesc { get; set; } = true;
    }

    public class HostelPagedResult<T>
    {
        public List<T> Items { get; set; } = new();
        public int TotalCount { get; set; }
        public int Page { get; set; }
        public int PageSize { get; set; }
        public int TotalPages => PageSize > 0 ? (int)Math.Ceiling((double)TotalCount / PageSize) : 1;
    }

    // ─── Entities ────────────────────────────────────────────────────────────
    public class HostelSettings
    {
        public Guid TenantId { get; set; }
        [Required] public string HostelName { get; set; } = "Vidyasagar Residential Hostel";
        public string? Address { get; set; }
        public string? Phone { get; set; }
        public string? Email { get; set; }
        public string? LogoPath { get; set; }
        [Required] public string CurrencySymbol { get; set; } = "INR";
        [Range(0, 50)] public decimal TaxPercent { get; set; } = 0m;
        [Required] public string InvoicePrefix { get; set; } = "INV";
        [Range(0, 5000)] public decimal LateFeePerDay { get; set; } = 25m;
        [Range(1, 90)] public int DueDays { get; set; } = 10;
    }

    public class HostelBlock
    {
        public Guid Id { get; set; }
        public Guid TenantId { get; set; }
        [Required, StringLength(120)] public string Name { get; set; } = string.Empty;
        [Required] public string GenderType { get; set; } = "BOYS"; // BOYS | GIRLS | COED
        public string? Address { get; set; }
        public bool IsActive { get; set; } = true;
        public int RoomCount { get; set; }
        public int TotalBeds { get; set; }
        public int OccupiedBeds { get; set; }
    }

    public class HostelRoom
    {
        public Guid Id { get; set; }
        public Guid TenantId { get; set; }
        [Required] public Guid BlockId { get; set; }
        public string BlockName { get; set; } = string.Empty;
        public string GenderType { get; set; } = string.Empty;
        [Required, StringLength(30)] public string RoomNo { get; set; } = string.Empty;
        [Required] public string Type { get; set; } = "Double"; // Single | Double | Triple | Dormitory
        [Range(1, 50)] public int Capacity { get; set; } = 2;
        [Range(0, 50)] public int Floor { get; set; } = 1;
        [Range(0, 1000000)] public decimal MonthlyRent { get; set; }
        public string Status { get; set; } = "AVAILABLE"; // AVAILABLE | FULL | MAINTENANCE
        public List<HostelBed> Beds { get; set; } = new();
    }

    public class HostelBed
    {
        public Guid Id { get; set; }
        public Guid TenantId { get; set; }
        [Required] public Guid RoomId { get; set; }
        public string RoomNo { get; set; } = string.Empty;
        public string BlockName { get; set; } = string.Empty;
        public string RoomType { get; set; } = string.Empty;
        public decimal RoomMonthlyRent { get; set; }
        [Required, StringLength(20)] public string BedNo { get; set; } = string.Empty;
        public string Status { get; set; } = "AVAILABLE"; // AVAILABLE | OCCUPIED | MAINTENANCE
        public Guid? OccupantStudentId { get; set; }
        public string? OccupantName { get; set; }
        public string? OccupantCode { get; set; }
    }

    public class HostelFeePlan
    {
        public Guid Id { get; set; }
        public Guid TenantId { get; set; }
        [Required, StringLength(120)] public string Name { get; set; } = string.Empty;
        [Range(0, 1000000)] public decimal AdmissionFee { get; set; }
        [Range(0, 1000000)] public decimal SecurityDeposit { get; set; }
        [Range(0, 1000000)] public decimal MonthlyRent { get; set; }
        [Range(0, 1000000)] public decimal MessFee { get; set; }
        [Range(0, 1000000)] public decimal OtherCharges { get; set; }
        public string BillingCycle { get; set; } = "MONTHLY"; // MONTHLY | QUARTERLY | ANNUAL
        public bool IsActive { get; set; } = true;
    }

    public class HostelApplicationInput
    {
        [Required, StringLength(180)] public string FullName { get; set; } = string.Empty;
        [Required, StringLength(30)] public string Phone { get; set; } = string.Empty;
        [Required, EmailAddress, StringLength(180)] public string Email { get; set; } = string.Empty;
        [Required] public string Gender { get; set; } = "Male";
        [Required, StringLength(180)] public string GuardianName { get; set; } = string.Empty;
        [Required, StringLength(30)] public string GuardianPhone { get; set; } = string.Empty;
        [Required, StringLength(200)] public string CourseInstitution { get; set; } = string.Empty;
        [Required] public string PreferredRoomType { get; set; } = "Double";
        [Required] public DateTime PreferredCheckInDate { get; set; } = DateTime.UtcNow.Date;
        [Required, StringLength(80)] public string IdProofNumber { get; set; } = string.Empty;
        public string? IdProofDocUrl { get; set; }
    }

    public class HostelApplication
    {
        public Guid Id { get; set; }
        public Guid TenantId { get; set; }
        public string ApplicationNo { get; set; } = string.Empty;
        public string FullName { get; set; } = string.Empty;
        public string Phone { get; set; } = string.Empty;
        public string Email { get; set; } = string.Empty;
        public string Gender { get; set; } = string.Empty;
        public string GuardianName { get; set; } = string.Empty;
        public string GuardianPhone { get; set; } = string.Empty;
        public string CourseInstitution { get; set; } = string.Empty;
        public string PreferredRoomType { get; set; } = string.Empty;
        public DateTime PreferredCheckInDate { get; set; }
        public string IdProofNumber { get; set; } = string.Empty;
        public string? IdProofDocUrl { get; set; }
        public string Status { get; set; } = "PENDING"; // PENDING | APPROVED | REJECTED | ADMITTED
        public Guid? ReviewedBy { get; set; }
        public string? ReviewedByName { get; set; }
        public DateTime? ReviewedAt { get; set; }
        public string? Remarks { get; set; }
        public DateTime CreatedAt { get; set; }
    }

    public class AdmitApplicationRequest
    {
        [Required] public Guid BedId { get; set; }
        [Required] public Guid FeePlanId { get; set; }
        [Required] public DateTime AdmissionDate { get; set; } = DateTime.UtcNow.Date;
        public string? Remarks { get; set; }
    }

    public class RejectApplicationRequest
    {
        [Required] public string Remarks { get; set; } = string.Empty;
    }

    public class HostelStudent
    {
        public Guid Id { get; set; }
        public Guid TenantId { get; set; }
        public string StudentCode { get; set; } = string.Empty;
        public Guid? ApplicationId { get; set; }
        public string FullName { get; set; } = string.Empty;
        public string Phone { get; set; } = string.Empty;
        public string Email { get; set; } = string.Empty;
        public string Gender { get; set; } = string.Empty;
        public string GuardianName { get; set; } = string.Empty;
        public string GuardianPhone { get; set; } = string.Empty;
        public string CourseInstitution { get; set; } = string.Empty;
        public string IdProofNumber { get; set; } = string.Empty;
        public string? IdProofDocUrl { get; set; }
        public Guid? BedId { get; set; }
        public string? BedNo { get; set; }
        public string? RoomNo { get; set; }
        public string? RoomType { get; set; }
        public string? BlockName { get; set; }
        public Guid FeePlanId { get; set; }
        public string? FeePlanName { get; set; }
        public decimal SecurityDepositHeld { get; set; }
        public DateTime AdmissionDate { get; set; }
        public DateTime? LeavingDate { get; set; }
        public string Status { get; set; } = "ACTIVE"; // ACTIVE | LEFT | SUSPENDED
        public decimal TotalOutstanding { get; set; }
    }

    public class HostelInvoice
    {
        public Guid Id { get; set; }
        public Guid TenantId { get; set; }
        public string InvoiceNo { get; set; } = string.Empty;
        public Guid StudentId { get; set; }
        public string StudentCode { get; set; } = string.Empty;
        public string StudentName { get; set; } = string.Empty;
        public string StudentPhone { get; set; } = string.Empty;
        public string? StudentEmail { get; set; }
        public string? BedRoomLabel { get; set; }
        public DateTime IssueDate { get; set; }
        public DateTime DueDate { get; set; }
        public string? BillingMonth { get; set; }
        public string InvoiceType { get; set; } = "ADMISSION";
        public decimal Subtotal { get; set; }
        public decimal Discount { get; set; }
        public string? DiscountReason { get; set; }
        public decimal LateFee { get; set; }
        public decimal Tax { get; set; }
        public decimal Total { get; set; }
        public decimal PaidAmount { get; set; }
        public decimal Balance { get; set; }
        public string Status { get; set; } = "UNPAID";
        public string? Notes { get; set; }
        public List<HostelInvoiceItem> Items { get; set; } = new();
        public List<HostelPayment> Payments { get; set; } = new();
    }

    public class HostelInvoiceItem
    {
        public Guid Id { get; set; }
        public Guid InvoiceId { get; set; }
        public string Description { get; set; } = string.Empty;
        public decimal Quantity { get; set; } = 1;
        public decimal UnitPrice { get; set; }
        public decimal Amount { get; set; }
    }

    public class HostelPayment
    {
        public Guid Id { get; set; }
        public Guid TenantId { get; set; }
        public string ReceiptNo { get; set; } = string.Empty;
        public Guid InvoiceId { get; set; }
        public string? InvoiceNo { get; set; }
        public Guid StudentId { get; set; }
        public string? StudentName { get; set; }
        public decimal Amount { get; set; }
        public string Method { get; set; } = "CASH"; // CASH | UPI | CARD | BANK
        public string? Reference { get; set; }
        public DateTime PaidAt { get; set; }
        public string? ReceivedByName { get; set; }
        public string? Notes { get; set; }
    }

    public class RecordHostelPaymentRequest
    {
        [Range(0.01, 10000000)] public decimal Amount { get; set; }
        [Required] public string Method { get; set; } = "CASH";
        public string? Reference { get; set; }
        public string? Notes { get; set; }
    }

    public class InvoiceAdjustmentRequest
    {
        [Range(0, 1000000)] public decimal DiscountAmount { get; set; }
        [Range(0, 1000000)] public decimal LateFeeAmount { get; set; }
        [Required] public string Reason { get; set; } = string.Empty;
    }

    public class HostelExpense
    {
        public Guid Id { get; set; }
        public Guid TenantId { get; set; }
        [Required] public Guid StudentId { get; set; }
        public string? StudentName { get; set; }
        public string? StudentCode { get; set; }
        [Required] public string Category { get; set; } = "MESS"; // MESS | LAUNDRY | ELECTRICITY | DAMAGE | FINE | OTHER
        [Required, StringLength(300)] public string Description { get; set; } = string.Empty;
        [Range(0.01, 1000000)] public decimal Amount { get; set; }
        public DateTime ExpenseDate { get; set; } = DateTime.UtcNow.Date;
        public bool Billed { get; set; }
        public Guid? InvoiceId { get; set; }
        public string? InvoiceNo { get; set; }
    }

    public class HostelCheckoutRequest
    {
        public DateTime LeavingDate { get; set; } = DateTime.UtcNow.Date;
        public string? Remarks { get; set; }
    }

    public class HostelCheckoutSummary
    {
        public Guid StudentId { get; set; }
        public string StudentCode { get; set; } = string.Empty;
        public decimal DepositHeld { get; set; }
        public decimal PreviousOpenDues { get; set; }
        public decimal UnbilledExpensesRolledIn { get; set; }
        public decimal NetRefundOrPayable { get; set; } // Negative = refund due to student, Positive = payable by student
        public Guid? SettlementInvoiceId { get; set; }
        public string? SettlementInvoiceNo { get; set; }
    }

    public class HostelDashboardDto
    {
        public int TotalBeds { get; set; }
        public int OccupiedBeds { get; set; }
        public int VacantBeds { get; set; }
        public int MaintenanceBeds { get; set; }
        public int PendingApplications { get; set; }
        public int ActiveResidents { get; set; }
        public decimal MonthlyCollection { get; set; }
        public decimal OutstandingDues { get; set; }
        public List<HostelBlock> Blocks { get; set; } = new();
    }

    public class HostelStudentProfileDto
    {
        public HostelStudent Student { get; set; } = new();
        public List<HostelExpense> Expenses { get; set; } = new();
        public List<HostelInvoice> Invoices { get; set; } = new();
        public List<HostelPayment> Payments { get; set; } = new();
    }

    public class HostelAuditLog
    {
        public Guid Id { get; set; }
        public string? UserName { get; set; }
        public string Action { get; set; } = string.Empty;
        public string Entity { get; set; } = string.Empty;
        public Guid EntityId { get; set; }
        public string? Details { get; set; }
        public DateTime Timestamp { get; set; }
    }

    public class HostelPageViewModel
    {
        public HostelUserContext User { get; set; } = new();
        public HostelSettings Settings { get; set; } = new();
        public HostelDashboardDto Dashboard { get; set; } = new();
        public List<HostelFeePlan> FeePlans { get; set; } = new();
        public List<HostelBlock> Blocks { get; set; } = new();
    }
}
