using System;
using System.Collections.Generic;
using System.Linq;

namespace IMS.Models.Modules.Admission
{
    public enum ApplicationStatus
    {
        DRAFT,
        SUBMITTED,
        UNDER_REVIEW,
        DOCUMENTS_PENDING,
        WAITLISTED,
        APPROVED,
        REJECTED,
        ENROLLED,
        CANCELLED
    }

    public enum AdmissionType
    {
        NEW,
        READMISSION
    }

    public enum DocumentReviewStatus
    {
        NOT_UPLOADED,
        PENDING,
        VERIFIED,
        REJECTED
    }

    public class AdmissionDomainException : Exception
    {
        public int StatusCode { get; }
        public string Code { get; }

        public AdmissionDomainException(string message, int statusCode = 422, string code = "ADMISSION_DOMAIN_ERROR")
            : base(message)
        {
            StatusCode = statusCode;
            Code = code;
        }
    }

    /// <summary>
    /// Single source of truth enforcing the Admission Application lifecycle state machine.
    /// Any illegal status string or disallowed transition throws AdmissionDomainException.
    /// </summary>
    public static class AdmissionStatusStateMachine
    {
        private static readonly IReadOnlyDictionary<ApplicationStatus, ApplicationStatus[]> AllowedMap =
            new Dictionary<ApplicationStatus, ApplicationStatus[]>
            {
                [ApplicationStatus.DRAFT] = new[] { ApplicationStatus.SUBMITTED, ApplicationStatus.CANCELLED },
                [ApplicationStatus.SUBMITTED] = new[] { ApplicationStatus.UNDER_REVIEW, ApplicationStatus.CANCELLED },
                [ApplicationStatus.UNDER_REVIEW] = new[]
                {
                    ApplicationStatus.DOCUMENTS_PENDING,
                    ApplicationStatus.APPROVED,
                    ApplicationStatus.WAITLISTED,
                    ApplicationStatus.REJECTED,
                    ApplicationStatus.CANCELLED
                },
                [ApplicationStatus.DOCUMENTS_PENDING] = new[]
                {
                    ApplicationStatus.UNDER_REVIEW,
                    ApplicationStatus.CANCELLED
                },
                [ApplicationStatus.WAITLISTED] = new[]
                {
                    ApplicationStatus.APPROVED,
                    ApplicationStatus.REJECTED,
                    ApplicationStatus.CANCELLED
                },
                [ApplicationStatus.APPROVED] = new[]
                {
                    ApplicationStatus.ENROLLED,
                    ApplicationStatus.CANCELLED
                },
                [ApplicationStatus.REJECTED] = new[]
                {
                    ApplicationStatus.UNDER_REVIEW
                },
                [ApplicationStatus.ENROLLED] = Array.Empty<ApplicationStatus>(),
                [ApplicationStatus.CANCELLED] = Array.Empty<ApplicationStatus>()
            };

        public static ApplicationStatus Parse(string? rawStatus)
        {
            if (string.IsNullOrWhiteSpace(rawStatus))
                throw new AdmissionDomainException("Application status cannot be empty.", 400, "INVALID_STATUS");

            var norm = rawStatus.Trim().ToUpperInvariant().Replace(" ", "_").Replace("-", "_");
            return norm switch
            {
                "DRAFT" => ApplicationStatus.DRAFT,
                "SUBMITTED" => ApplicationStatus.SUBMITTED,
                "UNDER_REVIEW" or "UNDERREVIEW" => ApplicationStatus.UNDER_REVIEW,
                "DOCUMENTS_PENDING" or "DOCUMENTSPENDING" => ApplicationStatus.DOCUMENTS_PENDING,
                "WAITLISTED" or "WAITLIST" => ApplicationStatus.WAITLISTED,
                "APPROVED" => ApplicationStatus.APPROVED,
                "REJECTED" => ApplicationStatus.REJECTED,
                "ENROLLED" => ApplicationStatus.ENROLLED,
                "CANCELLED" or "CANCELED" => ApplicationStatus.CANCELLED,
                _ => throw new AdmissionDomainException($"Unknown application status '{rawStatus}'.", 400, "UNKNOWN_STATUS")
            };
        }

        public static AdmissionType ParseAdmissionType(string? rawType)
        {
            if (string.IsNullOrWhiteSpace(rawType)) return AdmissionType.NEW;
            var norm = rawType.Trim().ToUpperInvariant();
            return norm.Contains("RE") ? AdmissionType.READMISSION : AdmissionType.NEW;
        }

        public static string ToDbStatus(ApplicationStatus status) => status.ToString();

        public static string ToDbAdmissionType(AdmissionType type)
            => type == AdmissionType.READMISSION ? "READMISSION" : "NEW";

        public static bool CanTransition(ApplicationStatus from, ApplicationStatus to, bool isAdmin = false)
        {
            if (from == to) return false;
            if (!AllowedMap.TryGetValue(from, out var targets)) return false;
            if (!targets.Contains(to)) return false;
            if (from == ApplicationStatus.REJECTED && to == ApplicationStatus.UNDER_REVIEW && !isAdmin)
                return false;
            return true;
        }

        public static void EnsureCanTransition(ApplicationStatus from, ApplicationStatus to, bool isAdmin = false, string? reason = null)
        {
            if (from == ApplicationStatus.ENROLLED)
                throw new AdmissionDomainException("Enrolled applications are final. Use the student withdrawal / TC process instead.", 422, "FINAL_STATUS");

            if (from == ApplicationStatus.REJECTED && to == ApplicationStatus.UNDER_REVIEW)
            {
                if (!isAdmin)
                    throw new AdmissionDomainException("Only an Admin / Principal can reopen a rejected application.", 403, "REOPEN_ADMIN_ONLY");
                if (string.IsNullOrWhiteSpace(reason))
                    throw new AdmissionDomainException("A mandatory reason is required to reopen a rejected application.", 422, "REASON_REQUIRED");
            }

            if ((to == ApplicationStatus.REJECTED || to == ApplicationStatus.DOCUMENTS_PENDING) && string.IsNullOrWhiteSpace(reason))
            {
                throw new AdmissionDomainException(
                    to == ApplicationStatus.REJECTED
                        ? "A mandatory rejection reason is required."
                        : "Please specify which documents are requested from the applicant.",
                    422, "REASON_REQUIRED");
            }

            if (!CanTransition(from, to, isAdmin))
                throw new AdmissionDomainException($"Transition from '{from}' to '{to}' is not permitted.", 422, "ILLEGAL_TRANSITION");
        }

        public static IReadOnlyList<ApplicationStatus> GetAllowedNextStatuses(ApplicationStatus current, bool isAdmin)
        {
            if (!AllowedMap.TryGetValue(current, out var targets))
                return Array.Empty<ApplicationStatus>();

            return targets
                .Where(t => !(current == ApplicationStatus.REJECTED && t == ApplicationStatus.UNDER_REVIEW && !isAdmin))
                .ToArray();
        }

        public static ApplicationStatus? GetPrimaryNextStatus(ApplicationStatus current) => current switch
        {
            ApplicationStatus.DRAFT => ApplicationStatus.SUBMITTED,
            ApplicationStatus.SUBMITTED => ApplicationStatus.UNDER_REVIEW,
            ApplicationStatus.UNDER_REVIEW => ApplicationStatus.APPROVED,
            ApplicationStatus.DOCUMENTS_PENDING => ApplicationStatus.UNDER_REVIEW,
            ApplicationStatus.WAITLISTED => ApplicationStatus.APPROVED,
            ApplicationStatus.APPROVED => ApplicationStatus.ENROLLED,
            _ => null
        };
    }

    /// <summary>
    /// Configurable class-level age eligibility and maker-checker domain policies.
    /// </summary>
    public static class AdmissionDomainPolicies
    {
        public static (bool Eligible, string Message) CheckAgeEligibility(string? className, DateTime? dob, DateTime? referenceDate = null)
        {
            if (!dob.HasValue || string.IsNullOrWhiteSpace(className))
                return (true, string.Empty);

            var refDt = (referenceDate ?? new DateTime(DateTime.UtcNow.Year, 4, 1)).Date;
            int ageYears = refDt.Year - dob.Value.Year;
            if (dob.Value.Date > refDt.AddYears(-ageYears)) ageYears--;

            string norm = className.Trim().ToUpperInvariant();
            int? minAge = norm switch
            {
                var s when s.Contains("NURSERY") => 3,
                var s when s.Contains("LKG") || s.Contains("LOWER KG") => 4,
                var s when s.Contains("UKG") || s.Contains("UPPER KG") => 5,
                var s when s.Contains("XII") || s.Contains("12") => 16,
                var s when s.Contains("XI") || s.Contains("11") => 15,
                var s when s.Contains("IX") || s.Contains("9") => 13,
                var s when s.Contains("X") || s.Contains("10") => 14,
                var s when s.Contains("VIII") || s.Contains("8") => 12,
                var s when s.Contains("VII") || s.Contains("7") => 11,
                var s when s.Contains("VI") || s.Contains("6") => 10,
                var s when s.Contains("IV") || s.Contains("4") => 8,
                var s when s.Contains("III") || s.Contains("3") => 7,
                var s when s.Contains("II") || s.Contains("2") => 6,
                var s when s.Contains("V") || s.Contains("5") => 9,
                var s when s.Contains("I") || s.Contains("1") => 5,
                _ => null
            };

            if (minAge.HasValue && ageYears < minAge.Value)
                return (false, $"Applicant age ({ageYears} yrs) is below minimum age ({minAge.Value} yrs) for {className}.");

            return (true, string.Empty);
        }

        public static void EnsureMakerChecker(Guid? recommendedBy, Guid approverId, bool enforceSeparateApprover)
        {
            if (enforceSeparateApprover && recommendedBy.HasValue && recommendedBy.Value != Guid.Empty && recommendedBy.Value == approverId)
            {
                throw new AdmissionDomainException(
                    "Maker-checker policy: the officer who moved/recommended this application cannot approve it themselves.",
                    403, "MAKER_CHECKER_VIOLATION");
            }
        }
    }

    // ─── Domain Aggregate & Child Entities ──────────────────────────────────
    public class StudentApplication
    {
        public Guid Id { get; set; }
        public Guid TenantId { get; set; }
        public Guid BranchId { get; set; }
        public string ApplicationNo { get; set; } = string.Empty;
        public Guid? AcademicSessionId { get; set; }
        public string? SessionName { get; set; }
        public AdmissionType AdmissionType { get; set; } = AdmissionType.NEW;
        public Guid? ExistingStudentId { get; set; }
        public string? ExistingStudentCode { get; set; }
        public Guid? ClassAppliedId { get; set; }
        public string? ClassName { get; set; }
        public Guid? PreferredSectionId { get; set; }
        public string? SectionName { get; set; }

        // Student Details
        public string FirstName { get; set; } = string.Empty;
        public string? MiddleName { get; set; }
        public string LastName { get; set; } = string.Empty;
        public string FullName => string.Join(" ", new[] { FirstName, MiddleName, LastName }.Where(x => !string.IsNullOrWhiteSpace(x)));
        public DateTime? DateOfBirth { get; set; }
        public string? Gender { get; set; }
        public string? Email { get; set; }
        public string? Phone { get; set; }
        public string? AlternatePhone { get; set; }
        public string? BloodGroup { get; set; }
        public string? Category { get; set; }
        public string? Nationality { get; set; }
        public string? Religion { get; set; }
        public string? AadhaarNumber { get; set; }
        public string? MotherTongue { get; set; }
        public string? SecondLanguage { get; set; }
        public string? PhotoUrl { get; set; }

        // Guardian & Emergency Fields (mapped cleanly to AA_Father*/Mother*/Guardian*/Emergency*)
        public string? FatherName { get; set; }
        public string? FatherPhone { get; set; }
        public string? FatherEmail { get; set; }
        public string? FatherOccupation { get; set; }
        public string? MotherName { get; set; }
        public string? MotherPhone { get; set; }
        public string? MotherEmail { get; set; }
        public string? MotherOccupation { get; set; }
        public string? GuardianName { get; set; }
        public string? GuardianRelation { get; set; }
        public string? GuardianPhone { get; set; }
        public string? GuardianEmail { get; set; }
        public string? EmergencyContactName { get; set; }
        public string? EmergencyContactPhone { get; set; }
        public string? EmergencyRelation { get; set; }

        // Addresses
        public string? AddressLine1 { get; set; }
        public string? City { get; set; }
        public string? District { get; set; }
        public string? State { get; set; }
        public string? PostalCode { get; set; }
        public string? Country { get; set; }
        public bool SameAsCurrentAddress { get; set; } = true;
        public string? PermAddressLine1 { get; set; }
        public string? PermCity { get; set; }
        public string? PermDistrict { get; set; }
        public string? PermState { get; set; }
        public string? PermPostalCode { get; set; }
        public string? PermCountry { get; set; }

        // Academic Preferences & Previous School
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

        // Lifecycle State (Step 3, 4 & 5)
        public ApplicationStatus Status { get; set; } = ApplicationStatus.DRAFT;
        public DateTime? SubmittedAt { get; set; }
        public string? RecommendedByName { get; set; }
        public Guid? DecidedBy { get; set; }
        public DateTime? DecidedAt { get; set; }
        public string? NotesText { get; set; }
        public string? DecisionRemarks { get; set; }
        public string? RequestedDocumentsMessage { get; set; }
        public bool IsWaitingList { get; set; }
        public Guid? EnrolledStudentId { get; set; }
        public string? EnrolledStudentAdmissionNo { get; set; }

        // Finance Invoice & Fee Snapshot (Step 4)
        public Guid? FeeInvoiceId { get; set; }
        public string? FeeInvoiceNumber { get; set; }
        public string? FeeInvoiceStatus { get; set; }
        public Guid? FeeStructureId { get; set; }
        public string? FeeStructureName { get; set; }
        public Guid? DiscountId { get; set; }
        public decimal GrossAmount { get; set; }
        public decimal DiscountAmount { get; set; }
        public decimal TaxAmount { get; set; }
        public decimal LateFeeAmount { get; set; }
        public decimal NetPayableAmount { get; set; }
        public decimal AdmissionPayableAmount { get; set; }
        public decimal PaidAmount { get; set; }
        public decimal BalanceAmount => Math.Max(0m, NetPayableAmount - PaidAmount);
        public decimal RequiredPayableBalance => Math.Max(0m, (AdmissionPayableAmount > 0 ? AdmissionPayableAmount : NetPayableAmount) - PaidAmount);
        public string? InstallmentPlan { get; set; }
        public string? FeeOverrideReason { get; set; }

        // Window Audit
        public Guid? WindowId { get; set; }
        public bool WindowOverrideUsed { get; set; }
        public string? WindowOverrideReason { get; set; }
        public DateTime CreatedAt { get; set; }

        // Child Collections
        public List<ApplicationGuardian> Guardians { get; set; } = new();
        public List<ApplicationDocument> Documents { get; set; } = new();
        public List<ApplicationStatusHistoryEntry> History { get; set; } = new();
        public List<ApplicationNote> Notes { get; set; } = new();
    }

    public class ApplicationGuardian
    {
        public Guid Id { get; set; }
        public Guid ApplicationId { get; set; }
        public string Relation { get; set; } = "Father"; // Father | Mother | Guardian
        public string FullName { get; set; } = string.Empty;
        public string? Phone { get; set; }
        public string? Email { get; set; }
        public string? Occupation { get; set; }
        public bool IsPrimary { get; set; }
    }

    public class ApplicationDocument
    {
        public Guid Id { get; set; }
        public Guid ApplicationId { get; set; }
        public string DocTypeCode { get; set; } = string.Empty; // Photo | BirthCertificate | TransferCertificate | Marksheet | NationalId
        public string Label { get; set; } = string.Empty;
        public string? FileName { get; set; }
        public string? StoragePath { get; set; }
        public string? DownloadUrl { get; set; }
        public DocumentReviewStatus Status { get; set; } = DocumentReviewStatus.NOT_UPLOADED;
        public bool IsVerified => Status == DocumentReviewStatus.VERIFIED;
        public Guid? VerifiedBy { get; set; }
        public DateTime? VerifiedAt { get; set; }
        public string? Remarks { get; set; }
        public bool IsMandatory { get; set; }
    }

    public class ApplicationStatusHistoryEntry
    {
        public Guid Id { get; set; }
        public Guid ApplicationId { get; set; }
        public string? FromStatus { get; set; }
        public string ToStatus { get; set; } = string.Empty;
        public Guid? ChangedBy { get; set; }
        public string? ChangedByName { get; set; }
        public string? Remarks { get; set; }
        public DateTime ChangedAt { get; set; }
    }

    public class ApplicationNote
    {
        public Guid Id { get; set; }
        public Guid ApplicationId { get; set; }
        public Guid AuthorId { get; set; }
        public string AuthorName { get; set; } = string.Empty;
        public string NoteText { get; set; } = string.Empty;
        public bool IsInternal { get; set; } = true;
        public DateTime CreatedAt { get; set; }
    }
}
