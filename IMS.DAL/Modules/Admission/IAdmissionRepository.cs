using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using IMS.Models.Modules.Admission;
using IMS.Models.ViewModels;
using Microsoft.AspNetCore.Mvc.Rendering;

namespace IMS.DAL.Modules.Admission
{
    public interface IAdmissionRepository
    {
        Task<AdmissionDashboardStats> GetDashboardStatsAsync(Guid tenantId, Guid? sessionId = null);
        Task<(List<StudentApplication> Items, int TotalCount)> GetQueueAsync(Guid tenantId, AdmissionQueueFilter filter);
        Task<StudentApplication?> GetByIdAsync(Guid tenantId, Guid id, bool includeChildren = true);
        Task<StudentApplication?> GetByAppNoAndTokenAsync(string appNo, string? phoneOrToken);

        Task<(bool Duplicate, string Message)> CheckDuplicateAsync(
            Guid tenantId, Guid? excludeAppId, string firstName, string lastName, DateTime? dob, string phone, string? email, AdmissionType type, Guid? existingStudentId);

        Task<string> GenerateNextApplicationNumberAsync(Guid tenantId, int year);
        Task<string> GenerateNextAdmissionNumberAsync(Guid tenantId, int year);

        Task<(Guid Id, string AppNo, string TrackingToken)> SaveApplicationAsync(
            Guid tenantId, StudentApplication entity, string changedByName, Guid? actorId, string? historyRemarks);

        Task<bool> TransitionStatusAsync(
            Guid tenantId, Guid applicationId, ApplicationStatus fromStatus, ApplicationStatus toStatus,
            Guid actorId, string actorName, string? remarks, string? requestedDocsMsg = null,
            Guid? allocatedSectionId = null, bool isWaitingList = false, string? recommendedByName = null);

        // Step 2: Documents stored directly on AdmissionApplications_AA (script_qwer.sql) + audit verification
        Task UpsertDocumentAsync(Guid tenantId, Guid applicationId, string docTypeCode, string storagePath, Guid actorId, string actorName);
        Task<string?> GetDocumentStoragePathAsync(Guid tenantId, Guid applicationId, string docTypeCode);
        Task<bool> VerifyDocumentAsync(Guid tenantId, Guid applicationId, string docTypeCode, DocumentReviewStatus status, string? remarks, Guid verifierId, string verifierName);
        Task AddNoteAsync(Guid tenantId, Guid applicationId, Guid authorId, string authorName, string text, bool isInternal = true);

        // Capacity, Waitlist & Readmission Lookup
        Task<ClassSeatAvailability?> GetSectionCapacityAsync(Guid tenantId, Guid sectionOrBatchId);
        Task<List<ReadmissionLookupCandidate>> SearchReadmissionCandidatesAsync(Guid tenantId, string term);
        Task<StudentApplication?> BuildReadmissionPreFillAsync(Guid tenantId, Guid existingStudentId);

        // Live Master Lookups (Branches_B, AcademicYears_AY, Courses_C, Batches_BT, Discounts_DIS, PaymentMethods_PM)
        Task<(List<SelectListItem> Sessions, List<SelectListItem> Branches, List<SelectListItem> Classes, List<SelectListItem> Sections, List<SelectListItem> Discounts, List<SelectListItem> PaymentMethods)> LoadMasterLookupsAsync(Guid tenantId, Guid? sessionId = null, Guid? classId = null);
        Task<List<SelectListItem>> GetDependentSectionsAsync(Guid tenantId, Guid? sessionId, Guid? classId);
        Task<List<SelectListItem>> GetDependentFeeStructuresAsync(Guid tenantId, Guid? sessionId, Guid? classId, string admissionType);
        Task<string?> ResolveClassNameAsync(Guid tenantId, Guid? classId);

        // Step 4 (Finance Invoice & Payment) & Step 5 (Student Conversion)
        Task<(Guid InvoiceId, string InvoiceNumber)> CreateOrUpdateFinanceInvoiceAsync(
            Guid tenantId, StudentApplication app, AdmissionFeeBreakdownResult breakdown, Guid? discountId, Guid actorId, string actorName);

        Task<List<AdmissionPaymentRecord>> GetPaymentsAsync(Guid tenantId, Guid applicationId);

        Task<(bool Ok, string Message, Guid PaymentId, string ReceiptNo, Guid InvoiceId, decimal NewPaidTotal, bool WasIdempotentReplay)> RecordPaymentAtomicAsync(
            Guid tenantId, StudentApplication app, AdmissionFeeBreakdownResult breakdown,
            RecordAdmissionFeeRequest req, Guid actorId, string actorName);

        Task<EnrollStudentResult> EnrollStudentAtomicAsync(
            Guid tenantId, StudentApplication app, EnrollStudentRequest req, Guid actorId, string actorName);
    }
}
