using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using IMS.DAL.Interfaces;
using IMS.Models.Operations;
using IMS.Services.Interfaces;
using IMS.Services.Operations;
using Microsoft.Extensions.Logging;

namespace IMS.Services
{
    public class ExpenseOpsService : IExpenseOpsService
    {
        private static readonly HashSet<string> AllowedExtensions = new(StringComparer.OrdinalIgnoreCase)
            { ".pdf", ".png", ".jpg", ".jpeg", ".webp" };

        private static readonly byte[] SigningKey = Encoding.UTF8.GetBytes("IMS-Ops-Private-Attachment-Key-v1-2026");

        private readonly IExpenseOpsDAL _dal;
        private readonly ILogger<ExpenseOpsService> _logger;
        private readonly string _privateRoot;

        public ExpenseOpsService(
            IExpenseOpsDAL dal,
            ILogger<ExpenseOpsService> logger,
            string? privateRoot = null)
        {
            _dal = dal;
            _logger = logger;
            _privateRoot = !string.IsNullOrWhiteSpace(privateRoot)
                ? privateRoot
                : Path.Combine(Directory.GetCurrentDirectory(), "App_Data", "operations");
        }

        public async Task<OpsWorkspaceViewModel> GetWorkspaceAsync(Guid tenantId, OpsUserContext user, Guid? sessionId = null)
        {
            var vm = await _dal.LoadWorkspaceLookupsAsync(tenantId);
            vm.User = user;
            vm.Summary = await _dal.GetDashboardSummaryAsync(tenantId, sessionId);
            return vm;
        }

        // ─── Masters: Categories & Vendors ───────────────────────────────────
        public Task<List<ExpenseCategoryExtended>> GetExpenseCategoriesAsync(Guid tenantId, bool activeOnly = false)
            => _dal.GetExpenseCategoriesAsync(tenantId, activeOnly);

        public async Task<OpsActionResult> SaveExpenseCategoryAsync(Guid tenantId, ExpenseCategoryExtended cat, OpsUserContext user)
        {
            if (!CanManageExpenseMasters(user))
                return OpsActionResult.Fail("You do not have permission to manage expense categories.", 403);
            if (string.IsNullOrWhiteSpace(cat.EC_Name) || string.IsNullOrWhiteSpace(cat.EC_Code))
                return OpsActionResult.Warn("Category name and code are required.");

            try
            {
                var id = await _dal.SaveExpenseCategoryAsync(tenantId, cat, user.UserId);
                return OpsActionResult.Ok("Expense category saved successfully.", id);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error saving expense category");
                return OpsActionResult.Fail("Could not save expense category. Ensure the code is unique.");
            }
        }

        public async Task<OpsActionResult> DeleteExpenseCategoryAsync(Guid tenantId, Guid id, OpsUserContext user)
        {
            if (!CanManageExpenseMasters(user))
                return OpsActionResult.Fail("You do not have permission to delete expense categories.", 403);

            var deleted = await _dal.DeleteExpenseCategoryIfUnusedAsync(tenantId, id, user.UserId);
            return deleted
                ? OpsActionResult.Ok("Expense category deleted successfully.")
                : OpsActionResult.Warn("This expense category is in use and cannot be deleted.", 409);
        }

        public Task<List<VendorExtended>> GetVendorsAsync(Guid tenantId, bool activeOnly = false)
            => _dal.GetVendorsAsync(tenantId, activeOnly);

        public async Task<OpsActionResult> SaveVendorAsync(Guid tenantId, VendorExtended vendor, OpsUserContext user)
        {
            if (!CanManageExpenseMasters(user) && !user.CanPurchase)
                return OpsActionResult.Fail("You do not have permission to manage vendors.", 403);
            if (string.IsNullOrWhiteSpace(vendor.V_Name))
                return OpsActionResult.Warn("Vendor name is required.");

            var dup = await _dal.CheckVendorDuplicateAsync(tenantId, vendor);
            if (dup.Duplicate)
                return OpsActionResult.Warn(dup.Message, 409);

            try
            {
                var id = await _dal.SaveVendorAsync(tenantId, vendor, user.UserId);
                return OpsActionResult.Ok("Vendor saved successfully.", id);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error saving vendor");
                return OpsActionResult.Fail("Could not save vendor. Check for duplicate code/GSTIN/phone.");
            }
        }

        public async Task<OpsActionResult> DeleteVendorAsync(Guid tenantId, Guid id, OpsUserContext user)
        {
            if (!CanManageExpenseMasters(user) && !user.CanPurchase)
                return OpsActionResult.Fail("You do not have permission to delete vendors.", 403);

            var deleted = await _dal.DeleteVendorIfUnusedAsync(tenantId, id, user.UserId);
            return deleted
                ? OpsActionResult.Ok("Vendor deleted successfully.")
                : OpsActionResult.Warn("This vendor has linked expenses, POs, or GRNs and cannot be deleted.", 409);
        }

        // ─── Expense Entry, Approval Workflow, Reversal ──────────────────────
        public Task<List<ExpenseRecordDto>> GetExpensesAsync(Guid tenantId, string? status = null, Guid? categoryId = null, Guid? departmentId = null, Guid? vendorId = null, DateTime? fromDate = null, DateTime? toDate = null, string? search = null)
            => _dal.GetExpensesAsync(tenantId, status, categoryId, departmentId, vendorId, fromDate, toDate, search);

        public Task<ExpenseRecordDto?> GetExpenseByIdAsync(Guid tenantId, Guid id)
            => _dal.GetExpenseByIdAsync(tenantId, id);

        public async Task<OpsActionResult> SaveOrSubmitExpenseAsync(Guid tenantId, ExpenseEntryRequest req, OpsUserContext user)
        {
            if (!user.IsAdmin && !user.CanExpenseCreate)
                return OpsActionResult.Fail("You do not have permission to create expenses.", 403);
            if (req.EXP_ExpenseCategoryId == Guid.Empty)
                return OpsActionResult.Warn("Expense category is required.");
            if (req.EXP_Amount <= 0 || req.EXP_TaxAmount < 0)
                return OpsActionResult.Warn("Amount must be positive and tax cannot be negative.");

            decimal total = req.EXP_Amount + req.EXP_TaxAmount;

            // Duplicate bill check
            if (req.EXP_VendorId.HasValue && !string.IsNullOrWhiteSpace(req.EXP_BillNumber) && !req.ConfirmDuplicateBill)
            {
                bool isDup = await _dal.HasDuplicateBillAsync(tenantId, req.EXP_VendorId.Value, req.EXP_BillNumber.Trim(), total, req.EXP_Id);
                if (isDup)
                {
                    var warn = OpsActionResult.Warn(
                        $"Duplicate bill detected for this vendor, bill '{req.EXP_BillNumber}', and amount INR {total:N2}. Confirm to proceed anyway.",
                        409,
                        requiresOverride: true);
                    warn.Code = "DUPLICATE_BILL";
                    return warn;
                }
            }

            // Budget control check
            var (budget, alreadySpent) = await _dal.FindMatchingBudgetAsync(
                tenantId, req.EXP_AcademicYearId, req.EXP_DepartmentId, req.EXP_ExpenseCategoryId, req.EXP_ExpenseDate);

            Guid? matchedBudgetId = budget?.BH_Id;
            bool budgetOverrideUsed = false;
            string? budgetNote = null;

            if (budget != null && budget.BH_AllocatedAmount > 0)
            {
                decimal projected = alreadySpent + total;
                decimal projectedPct = Math.Round((projected / budget.BH_AllocatedAmount) * 100m, 2);

                if (budget.BH_BlockAtHundred && projectedPct > 100m)
                {
                    if (!budget.BH_AllowOverride)
                        return OpsActionResult.Fail($"Budget '{budget.BH_Name}' has reached {projectedPct:0.#}% and overrides are disabled.", 422);

                    if (!req.ConfirmBudgetOverride)
                    {
                        var warn = OpsActionResult.Warn(
                            $"Budget '{budget.BH_Name}' reached {projectedPct:0.#}% (INR {projected:N2} / INR {budget.BH_AllocatedAmount:N2}). Override with a mandatory reason to continue.",
                            422,
                            requiresOverride: true);
                        warn.Code = "BUDGET_EXCEEDED";
                        return warn;
                    }

                    if (!user.IsAdmin && !user.IsApprover && !user.CanBudget)
                        return OpsActionResult.Fail("Only an Admin or Approver can override a 100% budget limit.", 403);

                    if (string.IsNullOrWhiteSpace(req.BudgetOverrideReason))
                        return OpsActionResult.Warn("A mandatory reason is required to override the budget limit.", 422, requiresOverride: true);

                    budgetOverrideUsed = true;
                    budgetNote = $"Budget override logged ({projectedPct:0.#}%).";
                }
                else if (projectedPct >= budget.BH_WarnPercent)
                {
                    budgetNote = $"Budget '{budget.BH_Name}' is at {projectedPct:0.#}% utilization.";
                }
            }

            // Approval threshold evaluation
            string initialStatus = "Draft";
            if (req.SubmitImmediately)
            {
                decimal ceiling = await _dal.GetAutoApproveCeilingAsync(tenantId);
                initialStatus = total <= ceiling ? "Approved" : "Submitted";
            }

            var (id, number) = await _dal.SaveExpenseEntryAsync(
                tenantId, req, initialStatus, matchedBudgetId, budgetOverrideUsed, user.UserId, user.UserName);

            var msg = initialStatus switch
            {
                "Approved" => $"Expense {number} auto-approved (within threshold <= ceiling).",
                "Submitted" => $"Expense {number} submitted for approval.",
                _ => $"Expense {number} saved as draft."
            };
            if (!string.IsNullOrWhiteSpace(budgetNote))
                msg += " " + budgetNote;

            var ok = OpsActionResult.Ok(msg, id, initialStatus);
            if (!string.IsNullOrWhiteSpace(budgetNote))
                ok.IsWarning = true;
            return ok;
        }

        public async Task<OpsActionResult> ApproveExpenseAsync(Guid tenantId, Guid expenseId, OpsUserContext user)
        {
            if (!user.IsAdmin && !user.CanExpenseApprove && !user.IsApprover)
                return OpsActionResult.Fail("You do not have permission to approve expenses.", 403);

            var exp = await _dal.GetExpenseByIdAsync(tenantId, expenseId);
            if (exp == null) return OpsActionResult.Fail("Expense record not found.", 404);

            if (exp.EXP_CreatedBy != Guid.Empty && exp.EXP_CreatedBy == user.UserId)
                return OpsActionResult.Fail("Maker-checker policy: creator cannot approve their own expense.", 403);

            if (!string.Equals(exp.EXP_Status, "Submitted", StringComparison.OrdinalIgnoreCase))
                return OpsActionResult.Warn($"Cannot approve an expense in '{exp.EXP_Status}' status.", 422);

            var ok = await _dal.TransitionExpenseStatusAsync(tenantId, expenseId, "Approved", null, user.UserId, user.UserName);
            return ok
                ? OpsActionResult.Ok($"Expense {exp.EXP_ExpenseNumber} approved.", expenseId)
                : OpsActionResult.Fail("Failed to approve expense.");
        }

        public async Task<OpsActionResult> RejectExpenseAsync(Guid tenantId, Guid expenseId, string reason, OpsUserContext user)
        {
            if (!user.IsAdmin && !user.CanExpenseApprove && !user.IsApprover)
                return OpsActionResult.Fail("You do not have permission to reject expenses.", 403);
            if (string.IsNullOrWhiteSpace(reason))
                return OpsActionResult.Warn("A rejection reason is required.");

            var exp = await _dal.GetExpenseByIdAsync(tenantId, expenseId);
            if (exp == null) return OpsActionResult.Fail("Expense record not found.", 404);

            if (exp.EXP_CreatedBy != Guid.Empty && exp.EXP_CreatedBy == user.UserId)
                return OpsActionResult.Fail("Maker-checker policy: creator cannot reject their own expense.", 403);

            if (!string.Equals(exp.EXP_Status, "Submitted", StringComparison.OrdinalIgnoreCase))
                return OpsActionResult.Warn($"Only submitted expenses can be rejected (current: '{exp.EXP_Status}').", 422);

            var ok = await _dal.TransitionExpenseStatusAsync(tenantId, expenseId, "Rejected", reason.Trim(), user.UserId, user.UserName);
            return ok
                ? OpsActionResult.Ok($"Expense {exp.EXP_ExpenseNumber} rejected and returned to creator.", expenseId)
                : OpsActionResult.Fail("Failed to reject expense.");
        }

        public async Task<OpsActionResult> MarkExpensePaidAsync(Guid tenantId, Guid expenseId, string? paymentRef, OpsUserContext user)
        {
            if (!user.IsAdmin && !user.CanExpensePay)
                return OpsActionResult.Fail("You do not have permission to pay expenses.", 403);

            var exp = await _dal.GetExpenseByIdAsync(tenantId, expenseId);
            if (exp == null) return OpsActionResult.Fail("Expense record not found.", 404);

            if (!string.Equals(exp.EXP_Status, "Approved", StringComparison.OrdinalIgnoreCase))
                return OpsActionResult.Warn($"Only Approved expenses can be paid (current: '{exp.EXP_Status}').", 422);

            var ok = await _dal.TransitionExpenseStatusAsync(tenantId, expenseId, "Paid", paymentRef, user.UserId, user.UserName, postLedger: true);
            return ok
                ? OpsActionResult.Ok($"Expense {exp.EXP_ExpenseNumber} marked as Paid and posted to finance ledger.", expenseId)
                : OpsActionResult.Fail("Failed to pay expense.");
        }

        public async Task<OpsActionResult> CancelOrReverseExpenseAsync(Guid tenantId, Guid expenseId, string reason, OpsUserContext user)
        {
            if (!user.IsAdmin && !user.CanExpenseApprove && !user.CanExpensePay)
                return OpsActionResult.Fail("You do not have permission to cancel or reverse expenses.", 403);
            if (string.IsNullOrWhiteSpace(reason))
                return OpsActionResult.Warn("A reason is mandatory for cancellation or reversal.");

            var exp = await _dal.GetExpenseByIdAsync(tenantId, expenseId);
            if (exp == null) return OpsActionResult.Fail("Expense record not found.", 404);
            if (exp.EXP_IsReversal || string.Equals(exp.EXP_Status, "Reversed", StringComparison.OrdinalIgnoreCase) || string.Equals(exp.EXP_Status, "Cancelled", StringComparison.OrdinalIgnoreCase))
                return OpsActionResult.Warn("This expense is already cancelled or reversed.", 422);

            if (string.Equals(exp.EXP_Status, "Paid", StringComparison.OrdinalIgnoreCase))
            {
                var (revId, revNo) = await _dal.ReversePaidExpenseAsync(tenantId, expenseId, reason.Trim(), user.UserId, user.UserName);
                return OpsActionResult.Ok($"Paid expense {exp.EXP_ExpenseNumber} reversed via immutable audit entry {revNo}.", revId, revNo);
            }

            var ok = await _dal.TransitionExpenseStatusAsync(tenantId, expenseId, "Cancelled", reason.Trim(), user.UserId, user.UserName);
            return ok
                ? OpsActionResult.Ok($"Expense {exp.EXP_ExpenseNumber} cancelled.", expenseId)
                : OpsActionResult.Fail("Failed to cancel expense.");
        }

        // ─── Private Attachments + Signed Download Links ─────────────────────
        public async Task<OpsActionResult> UploadAttachmentAsync(
            Guid tenantId, Guid expenseId, string originalFileName, string contentType, Stream fileStream, long length, OpsUserContext user)
        {
            if (!user.IsAdmin && !user.CanExpenseCreate && !user.CanExpensePay)
                return OpsActionResult.Fail("Permission denied.", 403);
            if (length <= 0 || length > 5 * 1024 * 1024)
                return OpsActionResult.Warn("Attachment size must be between 1 byte and 5 MB.");

            var ext = Path.GetExtension(originalFileName ?? string.Empty);
            if (!AllowedExtensions.Contains(ext))
                return OpsActionResult.Warn("Unsupported file format. Only PDF, PNG, JPG, and WEBP are allowed.");

            var safeName = Regex.Replace(Path.GetFileName(originalFileName ?? "bill"), @"[^A-Za-z0-9._-]", "_");
            var dir = Path.Combine(_privateRoot, "attachments", tenantId.ToString("N"));
            Directory.CreateDirectory(dir);
            var storedFile = $"{expenseId:N}_{Guid.NewGuid():N}{ext}";
            var fullPath = Path.Combine(dir, storedFile);

            await using (var fs = new FileStream(fullPath, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                await fileStream.CopyToAsync(fs);
            }

            await _dal.AddAttachmentAsync(tenantId, expenseId, safeName, Path.Combine("attachments", tenantId.ToString("N"), storedFile), contentType ?? "application/octet-stream", length, user.UserId);
            return OpsActionResult.Ok("Bill attachment uploaded privately.", expenseId);
        }

        public Task<List<ExpenseAttachmentDto>> GetAttachmentsAsync(Guid tenantId, Guid expenseId)
            => _dal.GetAttachmentsAsync(tenantId, expenseId);

        public string GenerateSignedAttachmentUrl(Guid tenantId, Guid attachmentId)
        {
            long exp = DateTimeOffset.UtcNow.AddMinutes(30).ToUnixTimeSeconds();
            var payload = $"{tenantId:N}.{attachmentId:N}.{exp}";
            var sig = ComputeHmac(payload);
            var token = Convert.ToBase64String(Encoding.UTF8.GetBytes($"{payload}.{sig}"))
                .Replace('+', '-').Replace('/', '_').TrimEnd('=');
            return $"/ExpenseOps/DownloadAttachment?token={Uri.EscapeDataString(token)}";
        }

        public async Task<(bool Ok, string Error, byte[] Bytes, string ContentType, string FileName)> DownloadAttachmentByTokenAsync(string token)
        {
            try
            {
                var padded = token.Replace('-', '+').Replace('_', '/');
                while (padded.Length % 4 != 0) padded += "=";
                var raw = Encoding.UTF8.GetString(Convert.FromBase64String(padded));
                var parts = raw.Split('.');
                if (parts.Length != 4 ||
                    !Guid.TryParseExact(parts[0], "N", out var tenantId) ||
                    !Guid.TryParseExact(parts[1], "N", out var attId) ||
                    !long.TryParse(parts[2], out var expUnix))
                {
                    return (false, "Invalid attachment token.", Array.Empty<byte>(), string.Empty, string.Empty);
                }

                if (DateTimeOffset.UtcNow.ToUnixTimeSeconds() > expUnix)
                    return (false, "Attachment download link has expired.", Array.Empty<byte>(), string.Empty, string.Empty);

                var expectedSig = ComputeHmac($"{parts[0]}.{parts[1]}.{parts[2]}");
                if (!CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(expectedSig), Encoding.UTF8.GetBytes(parts[3])))
                    return (false, "Invalid attachment signature.", Array.Empty<byte>(), string.Empty, string.Empty);

                var att = await _dal.GetAttachmentByIdAsync(tenantId, attId);
                if (att == null)
                    return (false, "Attachment not found.", Array.Empty<byte>(), string.Empty, string.Empty);

                var rootFull = Path.GetFullPath(_privateRoot);
                var fileFull = Path.GetFullPath(Path.Combine(_privateRoot, att.EXPA_StoragePath));
                if (!fileFull.StartsWith(rootFull, StringComparison.OrdinalIgnoreCase) || !File.Exists(fileFull))
                    return (false, "Attachment file unavailable.", Array.Empty<byte>(), string.Empty, string.Empty);

                var bytes = await File.ReadAllBytesAsync(fileFull);
                return (true, string.Empty, bytes, att.EXPA_MimeType, att.EXPA_FileName);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Attachment download failed");
                return (false, "Attachment download failed.", Array.Empty<byte>(), string.Empty, string.Empty);
            }
        }

        private static string ComputeHmac(string payload)
        {
            using var hmac = new HMACSHA256(SigningKey);
            return Convert.ToHexString(hmac.ComputeHash(Encoding.UTF8.GetBytes(payload))).ToLowerInvariant();
        }

        // ─── Budgets, Petty Cash, Recurring, Reimbursements ──────────────────
        public Task<List<BudgetHeadDto>> GetBudgetsAsync(Guid tenantId, Guid? academicYearId = null)
            => _dal.GetBudgetsAsync(tenantId, academicYearId);

        public async Task<OpsActionResult> SaveBudgetAsync(Guid tenantId, BudgetHeadDto budget, OpsUserContext user)
        {
            if (!user.IsAdmin && !user.CanBudget)
                return OpsActionResult.Fail("You do not have permission to manage budgets.", 403);
            if (budget.BH_AcademicYearId == Guid.Empty || string.IsNullOrWhiteSpace(budget.BH_Name) || budget.BH_AllocatedAmount <= 0)
                return OpsActionResult.Warn("Session, budget name, and a positive allocation amount are required.");

            var id = await _dal.SaveBudgetAsync(tenantId, budget, user.UserId);
            return OpsActionResult.Ok("Budget head saved successfully.", id);
        }

        public Task<List<PettyCashAccountDto>> GetPettyCashAccountsAsync(Guid tenantId)
            => _dal.GetPettyCashAccountsAsync(tenantId);

        public Task<List<PettyCashTransactionDto>> GetPettyCashTransactionsAsync(Guid tenantId, Guid accountId)
            => _dal.GetPettyCashTransactionsAsync(tenantId, accountId);

        public async Task<OpsActionResult> TransactPettyCashAsync(
            Guid tenantId, Guid accountId, string txnType, decimal amount, string description, string? reference, DateTime date, OpsUserContext user)
        {
            if (!user.IsAdmin && !user.CanPettyCash && !user.CanExpensePay)
                return OpsActionResult.Fail("You do not have permission to operate petty cash.", 403);
            if (amount <= 0)
                return OpsActionResult.Warn("Amount must be greater than zero.");

            var res = await _dal.TransactPettyCashAsync(tenantId, accountId, txnType, amount, description, reference, date, null, user.UserId);
            return res.Ok
                ? OpsActionResult.Ok(res.Message, accountId, data: new { newBalance = res.NewBalance })
                : OpsActionResult.Warn(res.Message, 422);
        }

        public Task<List<RecurringExpenseDto>> GetRecurringExpensesAsync(Guid tenantId)
            => _dal.GetRecurringExpensesAsync(tenantId);

        public async Task<OpsActionResult> SaveRecurringExpenseAsync(Guid tenantId, RecurringExpenseDto req, OpsUserContext user)
        {
            if (!user.IsAdmin && !user.CanExpenseCreate)
                return OpsActionResult.Fail("Permission denied.", 403);
            if (string.IsNullOrWhiteSpace(req.RE_Title) || req.RE_Amount <= 0)
                return OpsActionResult.Warn("Title and positive amount are required.");

            var id = await _dal.SaveRecurringExpenseAsync(tenantId, req);
            return OpsActionResult.Ok("Recurring schedule saved.", id);
        }

        public async Task<OpsActionResult> ProcessDueRecurringDraftsAsync(Guid tenantId, OpsUserContext user)
        {
            if (!user.IsAdmin && !user.CanExpenseCreate && !user.CanExpensePay)
                return OpsActionResult.Fail("Permission denied.", 403);

            var count = await _dal.ProcessDueRecurringDraftsAsync(tenantId, user.UserId, user.UserName);
            return OpsActionResult.Ok(count > 0
                ? $"{count} due recurring expense draft(s) created."
                : "No recurring expenses are due right now.");
        }

        public Task<List<StaffReimbursementDto>> GetReimbursementsAsync(Guid tenantId, OpsUserContext user)
        {
            Guid? filter = (!user.IsAdmin && !user.CanExpenseApprove && !user.CanExpensePay) ? user.UserId : null;
            return _dal.GetReimbursementsAsync(tenantId, filter);
        }

        public async Task<OpsActionResult> CreateReimbursementAsync(Guid tenantId, StaffReimbursementDto req, OpsUserContext user)
        {
            if (!user.IsAdmin && !user.CanExpenseCreate && !user.CanRequisition)
                return OpsActionResult.Fail("You do not have permission to request reimbursements.", 403);
            if (req.SR_Amount <= 0 || req.SR_ExpenseCategoryId == Guid.Empty)
                return OpsActionResult.Warn("Category and positive amount are required.");

            var (id, claimNo) = await _dal.CreateReimbursementAsync(tenantId, req, user.UserId, user.UserName ?? "Staff");
            return OpsActionResult.Ok($"Reimbursement claim {claimNo} submitted.", id, claimNo);
        }

        public async Task<OpsActionResult> ApproveRejectReimbursementAsync(Guid tenantId, Guid id, bool approve, string? reason, OpsUserContext user)
        {
            if (!user.IsAdmin && !user.CanExpenseApprove && !user.IsApprover)
                return OpsActionResult.Fail("Permission denied.", 403);
            if (!approve && string.IsNullOrWhiteSpace(reason))
                return OpsActionResult.Warn("Rejection reason is required.");

            var ok = await _dal.ApproveRejectReimbursementAsync(tenantId, id, approve, reason, user.UserId);
            return ok
                ? OpsActionResult.Ok(approve ? "Reimbursement approved." : "Reimbursement rejected.", id)
                : OpsActionResult.Warn("Cannot approve/reject claim (verify status or maker-checker rule).", 422);
        }

        public async Task<OpsActionResult> SettleReimbursementAsync(Guid tenantId, Guid id, string settlementRef, OpsUserContext user)
        {
            if (!user.IsAdmin && !user.CanExpensePay)
                return OpsActionResult.Fail("You do not have permission to settle reimbursements.", 403);

            var res = await _dal.SettleReimbursementAsync(tenantId, id, settlementRef, user.UserId, user.UserName);
            return res.Ok
                ? OpsActionResult.Ok(res.Message, res.ExpenseId)
                : OpsActionResult.Warn(res.Message, 422);
        }

        // ─── Reports & Exports ───────────────────────────────────────────────
        public Task<OpsReportBundle> GetReportBundleAsync(Guid tenantId, DateTime fromDate, DateTime toDate, Guid? academicYearId = null)
            => _dal.GetReportBundleAsync(tenantId, fromDate, toDate, academicYearId);

        public async Task<(byte[] Bytes, string FileName, string ContentType)> ExportReportExcelAsync(Guid tenantId, DateTime fromDate, DateTime toDate, Guid? academicYearId = null)
        {
            var bundle = await _dal.GetReportBundleAsync(tenantId, fromDate, toDate, academicYearId);
            var bytes = OpsReportExporter.BuildExcelWorkbook(bundle);
            return (bytes, $"IMS_Expense_Inventory_Report_{fromDate:yyyyMMdd}_{toDate:yyyyMMdd}.xlsx",
                "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet");
        }

        public async Task<(byte[] Bytes, string FileName, string ContentType)> ExportReportPdfAsync(Guid tenantId, DateTime fromDate, DateTime toDate, Guid? academicYearId = null)
        {
            var bundle = await _dal.GetReportBundleAsync(tenantId, fromDate, toDate, academicYearId);
            var bytes = OpsReportExporter.BuildPdfReport(bundle);
            return (bytes, $"IMS_Expense_Inventory_Report_{fromDate:yyyyMMdd}_{toDate:yyyyMMdd}.pdf",
                "application/pdf");
        }

        private static bool CanManageExpenseMasters(OpsUserContext user)
            => user.IsAdmin || user.CanBudget || user.CanExpenseApprove;
    }
}
