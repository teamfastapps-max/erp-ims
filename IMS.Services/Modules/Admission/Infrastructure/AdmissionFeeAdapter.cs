using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using IMS.DAL.Interfaces;
using IMS.Models.Entities;
using IMS.Models.Modules.Admission;
using IMS.Models.ViewModels;
using IMS.Services.Admission;

namespace IMS.Services.Modules.Admission.Infrastructure
{
    public interface IAdmissionFeeAdapter
    {
        Task<AdmissionFeeBreakdownResult?> CalculateForApplicationAsync(
            Guid tenantId,
            StudentApplication app,
            Guid? feeStructureIdOverride = null,
            Guid? discountIdOverride = null,
            string? installmentPlan = null);
    }

    /// <summary>
    /// Integrates the Clean Architecture Admission module with the existing Payment/Fee Master
    /// (FeeStructures_FS, FeeStructureItems_FSI, Discounts_DIS, and AdmissionFeeCalculator).
    /// Zero hardcoded amounts.
    /// </summary>
    public class AdmissionFeeAdapter : IAdmissionFeeAdapter
    {
        private readonly IFeeStructureDAL _feeStructureDAL;
        private readonly IFeeStructureItemDAL _feeStructureItemDAL;

        public AdmissionFeeAdapter(IFeeStructureDAL feeStructureDAL, IFeeStructureItemDAL feeStructureItemDAL)
        {
            _feeStructureDAL = feeStructureDAL;
            _feeStructureItemDAL = feeStructureItemDAL;
        }

        public async Task<AdmissionFeeBreakdownResult?> CalculateForApplicationAsync(
            Guid tenantId,
            StudentApplication app,
            Guid? feeStructureIdOverride = null,
            Guid? discountIdOverride = null,
            string? installmentPlan = null)
        {
            var fsId = feeStructureIdOverride ?? app.FeeStructureId;
            var discId = discountIdOverride ?? app.DiscountId;
            var plan = string.IsNullOrWhiteSpace(installmentPlan) ? (app.InstallmentPlan ?? "Full") : installmentPlan;
            var admTypeLabel = app.AdmissionType == AdmissionType.READMISSION ? "Readmission" : "New Admission";

            // Freeze immutably once any payment has been recorded against this application's fee snapshot
            if (app.PaidAmount > 0m && app.FeeStructureId.HasValue && (!feeStructureIdOverride.HasValue || feeStructureIdOverride == app.FeeStructureId))
            {
                var snapStructure = await _feeStructureDAL.GetByIdAsync(app.FeeStructureId.Value, tenantId);
                if (snapStructure != null)
                {
                    var snapItems = await _feeStructureItemDAL.GetByFeeStructureIdAsync(snapStructure.FS_Id);
                    DiscountRecord? snapDisc = app.DiscountId.HasValue
                        ? await _feeStructureDAL.GetDiscountByIdAsync(app.DiscountId.Value, tenantId)
                        : null;
                    var result = AdmissionFeeCalculator.Calculate(
                        snapStructure, snapItems, snapDisc, admTypeLabel,
                        app.RequiresTransport, app.RequiresHostel, plan, DateTime.Today, null);
                    // Preserve locked snapshot totals if fee master changed post-submission
                    result.GrossAmount = app.GrossAmount > 0 ? app.GrossAmount : result.GrossAmount;
                    result.DiscountAmount = app.DiscountAmount;
                    result.TaxAmount = app.TaxAmount;
                    result.LateFeeAmount = app.LateFeeAmount;
                    result.NetTotalAmount = app.NetPayableAmount > 0 ? app.NetPayableAmount : result.NetTotalAmount;
                    result.AdmissionTimePayable = app.AdmissionPayableAmount > 0 ? app.AdmissionPayableAmount : result.AdmissionTimePayable;
                    return result;
                }
            }

            FeeStructure? structure = null;
            if (fsId.HasValue && fsId.Value != Guid.Empty)
                structure = await _feeStructureDAL.GetByIdAsync(fsId.Value, tenantId);

            if (structure == null)
            {
                var candidates = await _feeStructureDAL.FindMatchingAsync(
                    tenantId, app.AcademicSessionId, app.ClassAppliedId, app.PreferredSectionId, admTypeLabel);
                structure = candidates.FirstOrDefault();
            }

            if (structure == null) return null;

            var items = await _feeStructureItemDAL.GetByFeeStructureIdAsync(structure.FS_Id);
            DiscountRecord? discount = discId.HasValue && discId.Value != Guid.Empty
                ? await _feeStructureDAL.GetDiscountByIdAsync(discId.Value, tenantId)
                : null;

            return AdmissionFeeCalculator.Calculate(
                structure, items, discount, admTypeLabel,
                app.RequiresTransport, app.RequiresHostel, plan, DateTime.Today, null);
        }
    }
}
