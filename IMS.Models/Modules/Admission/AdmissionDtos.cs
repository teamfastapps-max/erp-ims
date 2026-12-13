using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using IMS.Models.Academic;
using Microsoft.AspNetCore.Mvc.Rendering;

namespace IMS.Models.Modules.Admission
{
    public class AdmissionUserContext
    {
        public Guid UserId { get; set; }
        public string UserName { get; set; } = string.Empty;
        public string? Email { get; set; }
        public bool IsAdminOrPrincipal { get; set; }
        public bool CanReview { get; set; }
        public bool CanApprove { get; set; }
        public bool CanEnroll { get; set; }
        public bool CanOverride { get; set; }
        public bool CanCollectFee { get; set; }
        public bool CanExport { get; set; }
        public bool IsApplicantOrParent { get; set; }

        public AdmissionWindowUserContext ToWindowUserContext() => new()
        {
            UserId = UserId,
            UserName = UserName,
            IsAdmin = IsAdminOrPrincipal,
            HasOverridePermission = IsAdminOrPrincipal || CanOverride,
            IsTeacherOrStudent = IsApplicantOrParent
        };
    }

    public class UseCaseResult<T>
    {
        public bool Success { get; set; }
        public bool IsWarning { get; set; }
        public int StatusCode { get; set; } = 200;
        public string? Code { get; set; }
        public string Message { get; set; } = string.Empty;
        public Guid? EntityId { get; set; }
        public T? Data { get; set; }

        public static UseCaseResult<T> Ok(string message, T? data = default, Guid? entityId = null)
            => new() { Success = true, StatusCode = 200, Message = message, Data = data, EntityId = entityId };

        public static UseCaseResult<T> Warn(string message, int statusCode = 422, string? code = null, T? data = default)
            => new() { Success = false, IsWarning = true, StatusCode = statusCode, Code = code, Message = message, Data = data };

        public static UseCaseResult<T> Fail(string message, int statusCode = 400, string? code = null)
            => new() { Success = false, StatusCode = statusCode, Code = code, Message = message };
    }

    public class SaveApplicationRequest
    {
        public Guid? ApplicationId { get; set; }
        public Guid? AcademicSessionId { get; set; }
        public Guid? BranchId { get; set; }
        public string AdmissionType { get; set; } = "NEW"; // NEW | READMISSION
        public Guid? ExistingStudentId { get; set; }
        public Guid? ClassAppliedId { get; set; }
        public Guid? PreferredSectionId { get; set; }

        [Required, StringLength(100)] public string FirstName { get; set; } = string.Empty;
        public string? MiddleName { get; set; }
        [Required, StringLength(100)] public string LastName { get; set; } = string.Empty;
        public DateTime? DateOfBirth { get; set; }
        public string? Gender { get; set; }
        [EmailAddress] public string? Email { get; set; }
        [Required, StringLength(20)] public string Phone { get; set; } = string.Empty;
        public string? AlternatePhone { get; set; }
        public string? BloodGroup { get; set; }
        public string? Category { get; set; }
        public string? Nationality { get; set; } = "Indian";
        public string? Religion { get; set; }
        public string? AadhaarNumber { get; set; }
        public string? MotherTongue { get; set; }
        public string? SecondLanguage { get; set; }

        // Guardians & Emergency Contact
        public string? FatherName { get; set; }
        public string? FatherPhone { get; set; }
        public string? FatherEmail { get; set; }
        public string? FatherOccupation { get; set; }
        public string? MotherName { get; set; }
        public string? MotherPhone { get; set; }
        public string? MotherEmail { get; set; }
        public string? MotherOccupation { get; set; }
        public string? GuardianName { get; set; }
        public string? GuardianPhone { get; set; }
        public string? GuardianEmail { get; set; }
        public string? GuardianRelation { get; set; } = "Father";
        public string? EmergencyContactName { get; set; }
        public string? EmergencyContactPhone { get; set; }
        public string? EmergencyRelation { get; set; }

        // Address (Current + Permanent matching script_qwer.sql)
        public string? AddressLine1 { get; set; }
        public string? City { get; set; }
        public string? District { get; set; }
        public string? State { get; set; }
        public string? PostalCode { get; set; }
        public string? Country { get; set; } = "India";
        public bool SameAsCurrentAddress { get; set; } = true;
        public string? PermAddressLine1 { get; set; }
        public string? PermCity { get; set; }
        public string? PermDistrict { get; set; }
        public string? PermState { get; set; }
        public string? PermPostalCode { get; set; }
        public string? PermCountry { get; set; } = "India";

        // Academic
        public string? PreviousSchool { get; set; }
        public string? PreviousBoard { get; set; }
        public string? PreviousGrade { get; set; }
        public decimal? PreviousMarks { get; set; }
        public string? TransferCertificateNo { get; set; }
        public DateTime? TransferCertificateDate { get; set; }
        public string? Medium { get; set; }
        public string? Stream { get; set; }
        public string? ElectiveSubjects { get; set; }
        public bool RequiresTransport { get; set; }
        public bool RequiresHostel { get; set; }
        public bool HasSibling { get; set; }
        public Guid? SiblingStudentId { get; set; }
        public string? MedicalConditions { get; set; }

        public bool ConfirmDuplicateProceed { get; set; }
        public bool WindowOverrideRequested { get; set; }
        public string? WindowOverrideReason { get; set; }
        public string? TrackingToken { get; set; }
    }

    public class RequestDocumentsRequest
    {
        public Guid ApplicationId { get; set; }
        [Required] public string Message { get; set; } = string.Empty;
        public List<string> RequestedDocKeys { get; set; } = new();
    }

    public class VerifyDocumentRequest
    {
        public Guid ApplicationId { get; set; }
        [Required] public string DocTypeCode { get; set; } = string.Empty;
        public bool Verified { get; set; } = true;
        public string? Remarks { get; set; }
    }

    public class ApproveApplicationRequest
    {
        public Guid ApplicationId { get; set; }
        public Guid? AllocatedSectionId { get; set; }
        public Guid? FeeStructureId { get; set; }
        public Guid? DiscountId { get; set; }
        public string? Remarks { get; set; }
        public bool WaitlistIfFull { get; set; }
        public bool AllowCapacityOverride { get; set; }
        public bool WindowOverrideRequested { get; set; }
        public string? WindowOverrideReason { get; set; }
    }

    public class StatusReasonRequest
    {
        public Guid ApplicationId { get; set; }
        [Required] public string Reason { get; set; } = string.Empty;
        public string? Remarks { get; set; }
    }

    public class BulkActionRequest
    {
        public List<Guid> ApplicationIds { get; set; } = new();
        [Required] public string Action { get; set; } = string.Empty; // UNDER_REVIEW | REJECTED
        public string? Reason { get; set; }
    }

    public class RecordAdmissionFeeRequest
    {
        public Guid ApplicationId { get; set; }
        public Guid? FeeStructureId { get; set; }
        public Guid? DiscountId { get; set; }
        public string InstallmentPlan { get; set; } = "Full"; // Full | Installment
        [Range(0.01, 10000000)] public decimal Amount { get; set; }
        [Required] public string PaymentMode { get; set; } = "Cash"; // Cash | Cheque | UPI | Gateway
        public Guid? PaymentMethodId { get; set; }
        public string? ReferenceNo { get; set; }
        public string? ChequeNumber { get; set; }
        public string? BankName { get; set; }
        public DateTime? ChequeDate { get; set; }
        public string? IdempotencyKey { get; set; }
        public bool SimulateGatewaySuccess { get; set; } = true;
        public string? Notes { get; set; }
    }

    public class EnrollStudentRequest
    {
        public Guid ApplicationId { get; set; }
        public Guid? SectionId { get; set; }
        public Guid? FeeStructureId { get; set; }
        public Guid? DiscountId { get; set; }
        public string? FeeOverrideReason { get; set; }
        public bool AllowCapacityOverride { get; set; }
        public bool AllowFeeMinimumOverride { get; set; }
        public bool WindowOverrideRequested { get; set; }
        public string? WindowOverrideReason { get; set; }
        public bool SimulateRollbackFailure { get; set; }
    }

    public class EnrollStudentResult
    {
        public Guid StudentId { get; set; }
        public Guid EnrollmentId { get; set; }
        public string AdmissionNumber { get; set; } = string.Empty;
        public string EnrollmentNumber { get; set; } = string.Empty;
        public int? RollNumber { get; set; }
        public string? FeeLedgerInvoiceNo { get; set; }
        public string? PortalUsername { get; set; }
        public string? GeneratedPortalPassword { get; set; }
        public string? AdmissionLetterDownloadUrl { get; set; }
    }

    public class AdmissionQueueFilter
    {
        public string? Status { get; set; }
        public Guid? SessionId { get; set; }
        public Guid? ClassId { get; set; }
        public string? AdmissionType { get; set; }
        public DateTime? FromDate { get; set; }
        public DateTime? ToDate { get; set; }
        public string? Search { get; set; }
        public string SortBy { get; set; } = "CreatedAt";
        public bool SortDesc { get; set; } = true;
        public int Page { get; set; } = 1;
        public int PageSize { get; set; } = 15;
    }

    public class AdmissionDashboardStats
    {
        public int DraftCount { get; set; }
        public int SubmittedCount { get; set; }
        public int UnderReviewCount { get; set; }
        public int DocumentsPendingCount { get; set; }
        public int WaitlistedCount { get; set; }
        public int ApprovedCount { get; set; }
        public int RejectedCount { get; set; }
        public int EnrolledCount { get; set; }
        public int TodayCount { get; set; }
        public int TotalPendingDocs { get; set; }
        public List<ClassSeatAvailability> ClassSeats { get; set; } = new();
        public AdmissionWindowCheckResult? NewWindow { get; set; }
        public AdmissionWindowCheckResult? ReadmissionWindow { get; set; }
    }

    public class ClassSeatAvailability
    {
        public Guid ClassId { get; set; }
        public string ClassName { get; set; } = string.Empty;
        public Guid SectionId { get; set; }
        public string SectionName { get; set; } = string.Empty;
        public int Capacity { get; set; }
        public int Occupied { get; set; }
        public int Available => Math.Max(0, Capacity - Occupied);
        public bool IsFull => Capacity > 0 && Occupied >= Capacity;
    }

    public class AdmissionPaymentRecord
    {
        public Guid Id { get; set; }
        public string ReceiptNo { get; set; } = string.Empty;
        public decimal Amount { get; set; }
        public string Mode { get; set; } = "Cash";
        public string? Reference { get; set; }
        public string Status { get; set; } = "Completed";
        public DateTime PaidAt { get; set; }
    }

    public class ReadmissionLookupCandidate
    {
        public Guid StudentId { get; set; }
        public string AdmissionNumber { get; set; } = string.Empty;
        public string FullName { get; set; } = string.Empty;
        public string? Phone { get; set; }
        public string? Email { get; set; }
        public string? LastClassName { get; set; }
        public string Status { get; set; } = string.Empty;
        public decimal UnpaidDues { get; set; }
    }

    public class AdmissionDetailPageViewModel
    {
        public StudentApplication Application { get; set; } = new();
        public AdmissionUserContext User { get; set; } = new();
        public IReadOnlyList<ApplicationStatus> AllowedNextStatuses { get; set; } = Array.Empty<ApplicationStatus>();
        public ApplicationStatus? PrimaryNextStatus { get; set; }
        public ClassSeatAvailability? SectionSeats { get; set; }
        public List<SelectListItem> SectionOptions { get; set; } = new();
        public List<SelectListItem> FeeStructureOptions { get; set; } = new();
        public List<SelectListItem> DiscountOptions { get; set; } = new();
        public List<SelectListItem> PaymentMethodOptions { get; set; } = new();
        public List<AdmissionPaymentRecord> Payments { get; set; } = new();
        public AdmissionWindowCheckResult? WindowStatus { get; set; }
    }

    public class AdmissionApplyPageViewModel
    {
        public SaveApplicationRequest Form { get; set; } = new();
        public AdmissionUserContext User { get; set; } = new();
        public AdmissionWindowCheckResult? NewWindowStatus { get; set; }
        public AdmissionWindowCheckResult? ReadmissionWindowStatus { get; set; }
        public List<SelectListItem> SessionOptions { get; set; } = new();
        public List<SelectListItem> BranchOptions { get; set; } = new();
        public List<SelectListItem> ClassOptions { get; set; } = new();
        public List<SelectListItem> SectionOptions { get; set; } = new();
        public List<SelectListItem> BloodGroupOptions { get; set; } = new();
    }

    public class AdmissionQueuePageViewModel
    {
        public AdmissionDashboardStats Dashboard { get; set; } = new();
        public AdmissionUserContext User { get; set; } = new();
        public List<StudentApplication> Items { get; set; } = new();
        public int TotalCount { get; set; }
        public AdmissionQueueFilter Filter { get; set; } = new();
        public List<SelectListItem> SessionOptions { get; set; } = new();
        public List<SelectListItem> ClassOptions { get; set; } = new();
    }
}
