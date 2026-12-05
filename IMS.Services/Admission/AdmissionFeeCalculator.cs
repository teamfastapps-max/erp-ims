using System;
using System.Collections.Generic;
using System.Linq;
using IMS.Models.Entities;
using IMS.Models.ViewModels;

namespace IMS.Services.Admission
{
    /// <summary>
    /// Pure, deterministic Fee Master breakdown calculator for New Admissions & Readmissions.
    /// Guarantees zero hardcoded fee amounts, strict concession eligibility enforcement,
    /// cent-accurate rounding reconciliation, tax, late fee, and installment scheduling.
    /// </summary>
    public static class AdmissionFeeCalculator
    {
        public static AdmissionFeeBreakdownResult Calculate(
            FeeStructure structure,
            IReadOnlyList<FeeStructureItem> rawItems,
            DiscountRecord? discount = null,
            string admissionType = "New Admission",
            bool requiresTransport = false,
            bool requiresHostel = false,
            string installmentPlan = "Full",
            DateTime? calculationDate = null,
            DateTime? feeDueDate = null)
        {
            if (structure == null) throw new ArgumentNullException(nameof(structure));
            var asOf = (calculationDate ?? DateTime.Today).Date;
            var normalizedAdmissionType = NormalizeAdmissionType(admissionType);

            // 1. Filter applicable Fee Master items strictly by admission type and optional facilities
            var applicableItems = (rawItems ?? Array.Empty<FeeStructureItem>())
                .Where(i => IsItemApplicable(i, normalizedAdmissionType, requiresTransport, requiresHostel))
                .OrderBy(i => i.FSI_InstallmentNo <= 0 ? 1 : i.FSI_InstallmentNo)
                .ThenByDescending(i => i.FSI_IsMandatory)
                .ThenBy(i => i.FeeCategoryName)
                .ToList();

            var lines = new List<AdmissionFeeLineItem>(applicableItems.Count);
            foreach (var item in applicableItems)
            {
                var amount = Math.Max(0m, Math.Round(item.FSI_Amount, 2, MidpointRounding.AwayFromZero));
                lines.Add(new AdmissionFeeLineItem
                {
                    FeeCategoryId = item.FSI_FeeCategoryId,
                    FeeHeadName = item.FeeCategoryName ?? "Fee Head",
                    GrossAmount = amount,
                    DiscountAmount = 0m,
                    TaxAmount = 0m,
                    NetAmount = amount,
                    IsMandatory = item.FSI_IsMandatory,
                    IsAdmissionTime = item.FSI_IsAdmissionTime,
                    InstallmentNo = item.FSI_InstallmentNo > 0 ? item.FSI_InstallmentNo : 1,
                    DueDays = item.FSI_DueDays ?? 0
                });
            }

            var grossTotal = lines.Sum(l => l.GrossAmount);

            // 2. Concession / Discount only on FC_IsConcessionEligible items
            var eligibleIndices = new List<int>();
            decimal eligibleSubtotal = 0m;
            for (int idx = 0; idx < applicableItems.Count; idx++)
            {
                if (applicableItems[idx].IsConcessionEligible && lines[idx].GrossAmount > 0m)
                {
                    eligibleIndices.Add(idx);
                    eligibleSubtotal += lines[idx].GrossAmount;
                }
            }

            decimal totalDiscount = 0m;
            if (discount != null && discount.DIS_IsActive && eligibleSubtotal > 0m && discount.DIS_Value > 0m)
            {
                if (string.Equals(discount.DIS_DiscountType, "percentage", StringComparison.OrdinalIgnoreCase))
                {
                    var pct = Math.Min(100m, Math.Max(0m, discount.DIS_Value));
                    totalDiscount = Math.Round(eligibleSubtotal * (pct / 100m), 2, MidpointRounding.AwayFromZero);
                }
                else
                {
                    totalDiscount = Math.Min(eligibleSubtotal, Math.Round(discount.DIS_Value, 2, MidpointRounding.AwayFromZero));
                }

                // Allocate discount proportionally across eligible lines with cent-reconciliation
                decimal allocated = 0m;
                for (int k = 0; k < eligibleIndices.Count; k++)
                {
                    var idx = eligibleIndices[k];
                    decimal lineDisc;
                    if (k == eligibleIndices.Count - 1)
                    {
                        lineDisc = Math.Min(lines[idx].GrossAmount, totalDiscount - allocated);
                    }
                    else
                    {
                        var share = lines[idx].GrossAmount / eligibleSubtotal;
                        lineDisc = Math.Min(lines[idx].GrossAmount, Math.Round(totalDiscount * share, 2, MidpointRounding.AwayFromZero));
                    }
                    lines[idx].DiscountAmount = lineDisc;
                    allocated += lineDisc;
                }
                totalDiscount = allocated;
            }

            // 3. Tax / GST on non-refundable fee heads (caution deposits stay tax-exempt)
            var taxPct = Math.Max(0m, Math.Min(100m, structure.FS_TaxPercentage));
            decimal taxableAmount = 0m;
            var taxableIndices = new List<int>();
            for (int idx = 0; idx < applicableItems.Count; idx++)
            {
                var afterDisc = Math.Max(0m, lines[idx].GrossAmount - lines[idx].DiscountAmount);
                if (!applicableItems[idx].IsRefundable && afterDisc > 0m)
                {
                    taxableIndices.Add(idx);
                    taxableAmount += afterDisc;
                }
            }

            decimal totalTax = 0m;
            if (taxPct > 0m && taxableAmount > 0m)
            {
                totalTax = Math.Round(taxableAmount * (taxPct / 100m), 2, MidpointRounding.AwayFromZero);
                decimal allocatedTax = 0m;
                for (int k = 0; k < taxableIndices.Count; k++)
                {
                    var idx = taxableIndices[k];
                    decimal lineTax;
                    if (k == taxableIndices.Count - 1)
                    {
                        lineTax = totalTax - allocatedTax;
                    }
                    else
                    {
                        var lineAfterDisc = Math.Max(0m, lines[idx].GrossAmount - lines[idx].DiscountAmount);
                        lineTax = Math.Round(totalTax * (lineAfterDisc / taxableAmount), 2, MidpointRounding.AwayFromZero);
                    }
                    lines[idx].TaxAmount = lineTax;
                    allocatedTax += lineTax;
                }
                totalTax = allocatedTax;
            }

            foreach (var l in lines)
            {
                l.NetAmount = Math.Round(l.GrossAmount - l.DiscountAmount + l.TaxAmount, 2, MidpointRounding.AwayFromZero);
            }

            // 4. Late Fee (strictly from FeeStructure rule if overdue past grace window)
            decimal lateFee = 0m;
            if (structure.FS_LateFeeAmount > 0m && feeDueDate.HasValue)
            {
                var cutoff = feeDueDate.Value.Date.AddDays(Math.Max(0, structure.FS_LateFeeGraceDays));
                if (asOf > cutoff)
                {
                    lateFee = Math.Round(structure.FS_LateFeeAmount, 2, MidpointRounding.AwayFromZero);
                }
            }

            var netTotal = Math.Round(lines.Sum(l => l.NetAmount) + lateFee, 2, MidpointRounding.AwayFromZero);

            // 5. Installment Plan Resolution
            var normalizedPlan = string.IsNullOrWhiteSpace(installmentPlan) ? "Full" : installmentPlan.Trim();
            bool applyInstallment = structure.FS_AllowInstallments &&
                !string.Equals(normalizedPlan, "Full", StringComparison.OrdinalIgnoreCase);

            decimal admissionTimePayable = netTotal;
            var schedule = new List<AdmissionInstallmentScheduleItem>();

            if (netTotal <= 0m)
            {
                admissionTimePayable = 0m;
                schedule.Add(new AdmissionInstallmentScheduleItem
                {
                    InstallmentNo = 1,
                    Label = "Zero Fee / 100% Waived",
                    DueDate = asOf,
                    Amount = 0m
                });
            }
            else if (applyInstallment && string.Equals(normalizedPlan, "AdmissionTimeOnly", StringComparison.OrdinalIgnoreCase))
            {
                admissionTimePayable = Math.Round(lines.Where(l => l.IsAdmissionTime).Sum(l => l.NetAmount) + lateFee, 2, MidpointRounding.AwayFromZero);
                if (admissionTimePayable <= 0m && lines.Any())
                    admissionTimePayable = Math.Round(netTotal * (Math.Clamp(structure.FS_FirstInstallmentPercent, 1m, 100m) / 100m), 2, MidpointRounding.AwayFromZero);
                admissionTimePayable = Math.Min(netTotal, admissionTimePayable);
                schedule.Add(new AdmissionInstallmentScheduleItem
                {
                    InstallmentNo = 1,
                    Label = "Admission-Time Fee Heads",
                    DueDate = asOf,
                    Amount = admissionTimePayable
                });
                var remainder = Math.Round(netTotal - admissionTimePayable, 2, MidpointRounding.AwayFromZero);
                if (remainder > 0m)
                {
                    schedule.Add(new AdmissionInstallmentScheduleItem
                    {
                        InstallmentNo = 2,
                        Label = "Remaining Academic Heads",
                        DueDate = asOf.AddDays(30),
                        Amount = remainder
                    });
                }
            }
            else if (applyInstallment)
            {
                var instCount = Math.Max(2, structure.FS_InstallmentCount);
                var pct = Math.Clamp(structure.FS_FirstInstallmentPercent > 0m ? structure.FS_FirstInstallmentPercent : 50m, 1m, 100m);
                admissionTimePayable = Math.Round(netTotal * (pct / 100m), 2, MidpointRounding.AwayFromZero);
                admissionTimePayable = Math.Min(netTotal, admissionTimePayable);

                schedule.Add(new AdmissionInstallmentScheduleItem
                {
                    InstallmentNo = 1,
                    Label = $"Installment 1 ({pct:0.##}% at Admission)",
                    DueDate = asOf,
                    Amount = admissionTimePayable
                });

                var balance = Math.Round(netTotal - admissionTimePayable, 2, MidpointRounding.AwayFromZero);
                var remainingCount = Math.Max(1, instCount - 1);
                decimal allocatedBal = 0m;
                for (int i = 1; i <= remainingCount && balance > 0m; i++)
                {
                    var amt = i == remainingCount
                        ? Math.Round(balance - allocatedBal, 2, MidpointRounding.AwayFromZero)
                        : Math.Round(balance / remainingCount, 2, MidpointRounding.AwayFromZero);
                    allocatedBal += amt;
                    schedule.Add(new AdmissionInstallmentScheduleItem
                    {
                        InstallmentNo = i + 1,
                        Label = $"Installment {i + 1}",
                        DueDate = asOf.AddDays(30 * i),
                        Amount = amt
                    });
                }
            }
            else
            {
                schedule.Add(new AdmissionInstallmentScheduleItem
                {
                    InstallmentNo = 1,
                    Label = "Full Payment at Admission",
                    DueDate = asOf,
                    Amount = netTotal
                });
            }

            return new AdmissionFeeBreakdownResult
            {
                FeeStructureId = structure.FS_Id,
                FeeStructureName = structure.FS_Name,
                AdmissionType = normalizedAdmissionType,
                DiscountId = discount?.DIS_Id,
                DiscountName = discount?.DIS_Name,
                GrossAmount = grossTotal,
                ConcessionEligibleSubtotal = eligibleSubtotal,
                DiscountAmount = totalDiscount,
                TaxableAmount = taxableAmount,
                TaxPercentage = taxPct,
                TaxAmount = totalTax,
                LateFeeAmount = lateFee,
                NetTotalAmount = netTotal,
                AllowInstallments = structure.FS_AllowInstallments,
                InstallmentsApplied = applyInstallment,
                FirstInstallmentPercent = structure.FS_FirstInstallmentPercent,
                InstallmentCount = Math.Max(1, structure.FS_InstallmentCount),
                AdmissionTimePayable = admissionTimePayable,
                DeferredBalanceAmount = Math.Round(Math.Max(0m, netTotal - admissionTimePayable), 2, MidpointRounding.AwayFromZero),
                Lines = lines,
                Installments = schedule
            };
        }

        public static string NormalizeAdmissionType(string? value)
        {
            if (string.IsNullOrWhiteSpace(value)) return "New Admission";
            var trimmed = value.Trim();
            if (trimmed.Equals("Readmission", StringComparison.OrdinalIgnoreCase) ||
                trimmed.Equals("Re-admission", StringComparison.OrdinalIgnoreCase) ||
                trimmed.Equals("ReAdmission", StringComparison.OrdinalIgnoreCase))
            {
                return "Readmission";
            }
            return "New Admission";
        }

        private static bool IsItemApplicable(FeeStructureItem item, string admissionType, bool requiresTransport, bool requiresHostel)
        {
            var appFor = (item.FSI_ApplicableFor ?? "All").Trim();
            if (appFor.Equals("Transport", StringComparison.OrdinalIgnoreCase))
                return requiresTransport;
            if (appFor.Equals("Hostel", StringComparison.OrdinalIgnoreCase))
                return requiresHostel;
            if (appFor.Equals("New Admission", StringComparison.OrdinalIgnoreCase))
                return admissionType == "New Admission";
            if (appFor.Equals("Readmission", StringComparison.OrdinalIgnoreCase))
                return admissionType == "Readmission";

            // Mandatory unless optional head explicitly excluded
            var name = (item.FeeCategoryName ?? "").ToLowerInvariant();
            if (!item.FSI_IsMandatory)
            {
                if (name.Contains("transport") && !requiresTransport) return false;
                if (name.Contains("hostel") && !requiresHostel) return false;
            }
            return true;
        }
    }
}
