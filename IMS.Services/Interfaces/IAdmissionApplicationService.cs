using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using IMS.DAL.Interfaces;
using IMS.Models.Academic;
using IMS.Models.ViewModels;
using Microsoft.AspNetCore.Http;

namespace IMS.Services.Interfaces
{
    public interface IAdmissionApplicationService
    {
        Task<AdmissionApplicationIndexViewModel> GetListAsync(Guid tenantId, string? searchTerm, Guid? branchId,
            Guid? classId, Guid? courseId, Guid? academicYearId, string? status, int page, int pageSize,
            string? admissionType = null);
        Task<AdmissionApplicationDetailsViewModel?> GetDetailsAsync(Guid id, Guid tenantId);
        Task<AdmissionApplicationDetailsViewModel?> GetDetailsByNumberAsync(string applicationNumber, string? phone = null);
        Task<AdmissionApplicationFormViewModel?> GetForEditAsync(Guid id, Guid tenantId);
        Task<ServiceResult> CreateAsync(AdmissionApplicationFormViewModel model, Guid tenantId, Guid currentUserId = default, AdmissionWindowUserContext? windowUser = null);
        Task<ServiceResult> SaveDraftAsync(AdmissionApplicationFormViewModel model, Guid tenantId, Guid currentUserId = default, AdmissionWindowUserContext? windowUser = null);
        Task<ServiceResult> UpdateAsync(AdmissionApplicationFormViewModel model, Guid tenantId, Guid currentUserId = default, AdmissionWindowUserContext? windowUser = null);
        Task<ServiceResult> DeleteAsync(Guid id, Guid tenantId);
        Task<ServiceResult> ReviewAsync(AdmissionReviewViewModel model, Guid tenantId, Guid reviewedBy, AdmissionWindowUserContext? windowUser = null);
        Task<ServiceResult> EnrollStudentAsync(AdmissionEnrollViewModel model, Guid tenantId, Guid currentUserId, AdmissionWindowUserContext? windowUser = null);
        Task<ServiceResult> WithdrawAdmissionAsync(Guid id, string reason, bool issueRefund, Guid? refundMethodId, Guid tenantId, Guid currentUserId);

        Task<ServiceResult> UploadAttachmentAsync(Guid id, string docType, IFormFile file, Guid tenantId);
        Task<ServiceResult> DeleteAttachmentAsync(Guid id, string docType, Guid tenantId);
        Task<ServiceResult> VerifyDocumentAsync(Guid id, string docKey, string status, string? remarks, Guid tenantId, Guid verifiedBy);

        Task<List<FeeStructureItemSummaryViewModel>> GetFeeStructureItemsAsync(Guid feeStructureId);
        Task<AdmissionFeeBreakdownResult?> CalculateAdmissionFeeAsync(
            Guid tenantId, Guid? applicationId, Guid? feeStructureId, Guid? academicYearId,
            Guid? courseId, Guid? batchId, Guid? discountId, string? admissionType,
            bool requiresTransport, bool requiresHostel, string? installmentPlan, DateTime? dueDate = null);

        Task<List<ReadmissionCandidateViewModel>> SearchReadmissionCandidatesAsync(Guid tenantId, string searchTerm);
        Task<ReadmissionRequestViewModel?> PrepareReadmissionAsync(Guid tenantId, Guid existingStudentId);
        Task<BatchCapacityInfo?> GetBatchCapacityAsync(Guid batchId, Guid tenantId);
        Task<List<Microsoft.AspNetCore.Mvc.Rendering.SelectListItem>> GetDependentFeeStructuresAsync(
            Guid tenantId, Guid? academicYearId, Guid? courseId, Guid? batchId, string? admissionType);
        Task<List<Microsoft.AspNetCore.Mvc.Rendering.SelectListItem>> GetActiveDiscountOptionsAsync(Guid tenantId);
        Task<List<Microsoft.AspNetCore.Mvc.Rendering.SelectListItem>> GetActivePaymentMethodOptionsAsync(Guid tenantId);

        Task<ServiceResult> CreateGatewayCheckoutAsync(PaymentGatewayCheckoutRequest request, Guid tenantId, AdmissionWindowUserContext? windowUser = null);
        Task<ServiceResult> ProcessGatewayCallbackAsync(PaymentGatewayCallbackModel callback, Guid tenantId, Guid currentUserId, bool bypassSignatureCheck = false);
        string ComputeGatewaySignature(string orderNumber, decimal amount, string status, Guid tenantId);

        void PopulateDropdowns(AdmissionApplicationFormViewModel vm);
    }
}
