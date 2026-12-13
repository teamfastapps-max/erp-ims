using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using IMS.Models.Entities;
using IMS.Models.ViewModels;

namespace IMS.DAL.Interfaces
{
    public class DuplicateCheckResult
    {
        public bool IsDuplicate { get; set; }
        public string? Reason { get; set; }
        public Guid? ExistingStudentId { get; set; }
        public Guid? ExistingApplicationId { get; set; }
    }

    public class BatchCapacityInfo
    {
        public Guid BatchId { get; set; }
        public string BatchName { get; set; } = string.Empty;
        public int? Capacity { get; set; }
        public int EnrolledCount { get; set; }
        public int? AvailableSeats => Capacity.HasValue ? Math.Max(0, Capacity.Value - EnrolledCount) : null;
        public bool IsFull => Capacity.HasValue && EnrolledCount >= Capacity.Value;
    }

    public class AtomicAdmissionEnrollmentRequest
    {
        public Guid TenantId { get; set; }
        public Guid ApplicationId { get; set; }
        public Guid PerformedBy { get; set; }
        public AdmissionApplication Application { get; set; } = null!;
        public bool IsReadmission { get; set; }
        public Guid? ExistingStudentId { get; set; }
        public string? RequestedStudentCode { get; set; }
        public string? RequestedAdmissionNumber { get; set; }
        public string? RequestedEnrollmentNumber { get; set; }
        public string? RollNumber { get; set; }
        public DateTime AdmissionDate { get; set; } = DateTime.Today;
        public Guid? ClassId { get; set; }
        public Guid? SectionId { get; set; }
        public Guid? CourseId { get; set; }
        public Guid? BatchId { get; set; }
        public Guid AcademicYearId { get; set; }
        public bool AllowCapacityOverride { get; set; }
        public string? Remarks { get; set; }
        public List<GuardianLinkInput> Guardians { get; set; } = new();

        public Guid? FeeStructureId { get; set; }
        public AdmissionFeeBreakdownResult? FeeBreakdown { get; set; }
        public string? InstallmentPlan { get; set; }
        public string? FeeOverrideReason { get; set; }

        public decimal PaidAmount { get; set; }
        public Guid? PaymentMethodId { get; set; }
        public DateTime PaymentDate { get; set; } = DateTime.Today;
        public string? TransactionReference { get; set; }
        public string? ChequeNumber { get; set; }
        public string? BankName { get; set; }
        public DateTime? ChequeDate { get; set; }
        public string? PaymentNotes { get; set; }
        public Guid? GatewayOrderId { get; set; }
        public bool SimulatePaymentFailure { get; set; }
    }

    public class AtomicAdmissionEnrollmentResult
    {
        public Guid StudentId { get; set; }
        public string StudentCode { get; set; } = string.Empty;
        public string AdmissionNumber { get; set; } = string.Empty;
        public Guid EnrollmentId { get; set; }
        public string EnrollmentNumber { get; set; } = string.Empty;
        public Guid? InvoiceId { get; set; }
        public string? InvoiceNumber { get; set; }
        public Guid? PaymentId { get; set; }
        public string? ReceiptNumber { get; set; }
        public decimal AdvanceCredited { get; set; }
        public string? GeneratedPortalPassword { get; set; }
    }

    public class PaymentGatewayOrderRecord
    {
        public Guid PGO_Id { get; set; }
        public Guid PGO_TenantId { get; set; }
        public string PGO_OrderNumber { get; set; } = string.Empty;
        public string PGO_IdempotencyKey { get; set; } = string.Empty;
        public Guid? PGO_ApplicationId { get; set; }
        public Guid? PGO_StudentId { get; set; }
        public decimal PGO_Amount { get; set; }
        public string PGO_Status { get; set; } = "created";
        public string? PGO_GatewayTransactionId { get; set; }
        public string? PGO_Signature { get; set; }
        public Guid? PGO_PaymentId { get; set; }
        public string? PGO_ErrorMessage { get; set; }
        public string? PGO_WebhookPayload { get; set; }
        public DateTime PGO_CreatedAt { get; set; }
        public DateTime PGO_UpdatedAt { get; set; }
    }

    public interface IAdmissionApplicationDAL
    {
        Task<AdmissionApplication?> GetByIdAsync(Guid id, Guid tenantId);
        Task<AdmissionApplication?> GetByApplicationNumberAsync(string applicationNumber, string? phone = null);
        Task<(List<AdmissionApplication> Items, int TotalCount)> GetPagedAsync(Guid tenantId, string? searchTerm,
            Guid? branchId, Guid? classId, Guid? courseId, Guid? academicYearId, string? status, int page, int pageSize,
            string? admissionType = null);
        Task<bool> IsApplicationNumberTakenAsync(Guid tenantId, string number, Guid? excludeId);
        Task<DuplicateCheckResult> CheckDuplicateCandidateAsync(
            Guid tenantId, string? firstName, string? lastName, DateTime? dob, string? phone,
            string? aadhaarNumber, Guid academicYearId, Guid? excludeApplicationId = null);
        Task<Guid> CreateAsync(AdmissionApplication a);
        Task<bool> UpdateAsync(AdmissionApplication a);
        Task<bool> DeleteAsync(Guid id, Guid tenantId);
        Task<bool> ReviewAsync(Guid id, string status, string? notes, Guid tenantId, Guid reviewedBy,
            Guid? feeStructureId = null, Guid? discountId = null, Guid? batchId = null,
            int? waitingListPosition = null, string? documentVerificationJson = null);
        Task UpsertApplicationFeeAssignmentAsync(
            Guid applicationId, Guid? feeStructureId, Guid? discountId, string? installmentPlan,
            decimal assignedAmount, decimal discountAmount, decimal finalAmount);
        Task<bool> LinkEnrolledStudentAsync(Guid id, Guid studentId, Guid enrollmentId, Guid tenantId, Guid currentUserId);
        Task<bool> UpdateDocumentVerificationAsync(Guid id, Guid tenantId, string verificationJson);
        Task<bool> ClearDocumentAsync(Guid id, Guid tenantId, string docType);
        Task<BatchCapacityInfo?> GetBatchCapacityInfoAsync(Guid batchId, Guid tenantId);
        Task<int> GetNextWaitlistPositionAsync(Guid tenantId, Guid academicYearId, Guid? courseId);
        Task<List<ReadmissionCandidateViewModel>> SearchReadmissionCandidatesAsync(Guid tenantId, string searchTerm);
        Task<decimal> GetStudentPendingDuesAsync(Guid studentId, Guid tenantId);
        Task<AtomicAdmissionEnrollmentResult> ExecuteAtomicAdmissionEnrollmentAsync(AtomicAdmissionEnrollmentRequest request);
        Task<(bool Success, string Message)> WithdrawAdmissionOrEnrollmentAsync(
            Guid tenantId, Guid? applicationId, Guid? enrollmentId, string reason,
            bool issueRefund, Guid? refundMethodId, Guid performedBy);
        Task WriteAuditLogAsync(Guid tenantId, Guid? userId, string action, string entityType, Guid entityId,
            string? oldValuesJson, string? newValuesJson, string? ipAddress = null, string? userAgent = null);

        Task<PaymentGatewayOrderRecord> CreateOrGetGatewayOrderAsync(
            Guid tenantId, Guid? applicationId, Guid? studentId, decimal amount, string idempotencyKey, string signature);
        Task<PaymentGatewayOrderRecord?> GetGatewayOrderByNumberAsync(Guid tenantId, string orderNumber);
        Task<bool> UpdateGatewayOrderCallbackAsync(
            Guid tenantId, string orderNumber, string status, string? gatewayTransactionId,
            string? signature, string? errorMessage, string? webhookPayload, Guid? linkedPaymentId = null);
    }
}
