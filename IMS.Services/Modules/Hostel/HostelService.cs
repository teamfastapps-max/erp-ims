using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using IMS.DAL.Modules.Hostel;
using IMS.Models.Modules.Hostel;
using IMS.Services.Interfaces;
using Microsoft.Extensions.Logging;

namespace IMS.Services.Modules.Hostel
{
    public class HostelService : IHostelService
    {
        private static readonly HashSet<string> AllowedIdDocExts = new(StringComparer.OrdinalIgnoreCase)
            { ".pdf", ".png", ".jpg", ".jpeg", ".webp" };

        private readonly IHostelDAL _dal;
        private readonly ILogger<HostelService> _logger;
        private readonly IEmailService? _emailService;
        private readonly string _privateUploadRoot;

        public HostelService(
            IHostelDAL dal,
            ILogger<HostelService> logger,
            IEmailService? emailService = null,
            string? privateUploadRoot = null)
        {
            _dal = dal;
            _logger = logger;
            _emailService = emailService;
            _privateUploadRoot = !string.IsNullOrWhiteSpace(privateUploadRoot)
                ? privateUploadRoot
                : Path.Combine(Directory.GetCurrentDirectory(), "App_Data", "hostel_docs");
        }

        // Pure invoice math helpers (tested directly by unit tests)
        public static (decimal Subtotal, decimal Tax, decimal Total) CalculateAdmissionTotals(
            decimal admissionFee, decimal securityDeposit, decimal firstMonthRent, decimal taxPercent)
        {
            decimal subtotal = Math.Round(admissionFee + securityDeposit + firstMonthRent, 2);
            decimal taxable = Math.Round(admissionFee + firstMonthRent, 2);
            decimal tax = Math.Round(taxable * taxPercent / 100m, 2);
            decimal total = Math.Round(subtotal + tax, 2);
            return (subtotal, tax, total);
        }

        public static (decimal Total, decimal Balance, string Status) CalculateInvoiceSummary(
            decimal subtotal, decimal tax, decimal lateFee, decimal discount, decimal paidAmount)
        {
            decimal total = Math.Round(subtotal + tax + lateFee - discount, 2);
            decimal balance = Math.Round(total - paidAmount, 2);
            string status = total <= 0 ? "PAID" : (balance <= 0 ? "PAID" : (paidAmount > 0 ? "PARTIAL" : "UNPAID"));
            return (total, balance, status);
        }

        public Task<Guid?> ResolveOwnHostelStudentIdAsync(Guid tenantId, string? email)
            => string.IsNullOrWhiteSpace(email) ? Task.FromResult<Guid?>(null) : _dal.FindStudentIdByEmailAsync(tenantId, email);

        public async Task<HostelPageViewModel> GetPageContextAsync(Guid tenantId, HostelUserContext user)
        {
            return new HostelPageViewModel
            {
                User = user,
                Settings = await _dal.GetSettingsAsync(tenantId),
                Dashboard = user.CanReadDirectory ? await _dal.GetDashboardAsync(tenantId) : new HostelDashboardDto(),
                FeePlans = await _dal.GetFeePlansAsync(tenantId, activeOnly: false),
                Blocks = await _dal.GetBlocksAsync(tenantId)
            };
        }

        public Task<HostelSettings> GetSettingsAsync(Guid tenantId) => _dal.GetSettingsAsync(tenantId);

        public async Task<HostelActionResult> SaveSettingsAsync(Guid tenantId, HostelSettings settings, HostelUserContext user)
        {
            if (!user.CanManageOperations)
                return HostelActionResult.Fail("Only Hostel Admin / Warden can modify hostel settings.", 403);
            if (string.IsNullOrWhiteSpace(settings.HostelName) || string.IsNullOrWhiteSpace(settings.InvoicePrefix))
                return HostelActionResult.Warn("Hostel name and invoice prefix are required.");

            await _dal.SaveSettingsAsync(tenantId, settings);
            return HostelActionResult.Ok("Hostel settings saved successfully.");
        }

        // ─── Blocks, Rooms & Beds ────────────────────────────────────────────
        public Task<List<HostelBlock>> GetBlocksAsync(Guid tenantId) => _dal.GetBlocksAsync(tenantId);

        public async Task<HostelActionResult> SaveBlockAsync(Guid tenantId, HostelBlock block, HostelUserContext user)
        {
            if (!user.CanManageOperations)
                return HostelActionResult.Fail("Only Hostel Admin / Warden can manage blocks.", 403);
            if (string.IsNullOrWhiteSpace(block.Name))
                return HostelActionResult.Warn("Block name is required.");

            try
            {
                var id = await _dal.SaveBlockAsync(tenantId, block, user.UserId, user.UserName);
                return HostelActionResult.Ok("Hostel block saved.", id);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error saving hostel block");
                return HostelActionResult.Warn("Block name already exists or invalid data.", 409);
            }
        }

        public async Task<HostelActionResult> DeleteBlockAsync(Guid tenantId, Guid id, HostelUserContext user)
        {
            if (!user.CanManageOperations)
                return HostelActionResult.Fail("Only Hostel Admin / Warden can delete blocks.", 403);

            var deleted = await _dal.DeleteBlockIfEmptyAsync(tenantId, id);
            return deleted
                ? HostelActionResult.Ok("Block deleted successfully.")
                : HostelActionResult.Warn("Cannot delete block while rooms exist under it.", 409);
        }

        public Task<HostelPagedResult<HostelRoom>> GetRoomsAsync(Guid tenantId, Guid? blockId, string? type, string? status, HostelPagedQuery query)
            => _dal.GetRoomsAsync(tenantId, blockId, type, status, query);

        public async Task<HostelActionResult> SaveRoomAsync(Guid tenantId, HostelRoom room, HostelUserContext user)
        {
            if (!user.CanManageOperations)
                return HostelActionResult.Fail("Only Hostel Admin / Warden can configure rooms and beds.", 403);
            if (room.BlockId == Guid.Empty || string.IsNullOrWhiteSpace(room.RoomNo) || room.Capacity <= 0)
                return HostelActionResult.Warn("Block, Room No, and positive Capacity are required.");

            try
            {
                var id = await _dal.SaveRoomAsync(tenantId, room, user.UserId, user.UserName);
                return HostelActionResult.Ok("Room saved cleanly.", id);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error saving room");
                return HostelActionResult.Warn("Room number already exists in this block.", 409);
            }
        }

        public Task<List<HostelBed>> GetAvailableBedsAsync(Guid tenantId, Guid? blockId = null, string? roomType = null)
            => _dal.GetAvailableBedsAsync(tenantId, blockId, roomType);

        public async Task<HostelActionResult> UpdateBedStatusAsync(Guid tenantId, Guid bedId, string status, HostelUserContext user)
        {
            if (!user.CanManageOperations)
                return HostelActionResult.Fail("Only Hostel Admin / Warden can change bed maintenance status.", 403);
            if (status != "AVAILABLE" && status != "MAINTENANCE")
                return HostelActionResult.Warn("Bed status can only toggle between AVAILABLE and MAINTENANCE.");

            var ok = await _dal.UpdateBedStatusAsync(tenantId, bedId, status, user.UserId, user.UserName);
            return ok
                ? HostelActionResult.Ok($"Bed status updated to {status}.")
                : HostelActionResult.Warn("Occupied beds cannot be modified manually. Checkout the resident first.", 409);
        }

        // ─── Fee Plans ───────────────────────────────────────────────────────
        public Task<List<HostelFeePlan>> GetFeePlansAsync(Guid tenantId, bool activeOnly = false)
            => _dal.GetFeePlansAsync(tenantId, activeOnly);

        public async Task<HostelActionResult> SaveFeePlanAsync(Guid tenantId, HostelFeePlan plan, HostelUserContext user)
        {
            if (!user.CanManageFinance)
                return HostelActionResult.Fail("You do not have permission to configure fee plans.", 403);
            if (string.IsNullOrWhiteSpace(plan.Name) || plan.MonthlyRent < 0)
                return HostelActionResult.Warn("Valid fee plan name and non-negative fees are required.");

            var id = await _dal.SaveFeePlanAsync(tenantId, plan, user.UserId, user.UserName);
            return HostelActionResult.Ok("Fee plan saved.", id);
        }

        // ─── Public Application & Admin Review / Admission ───────────────────
        public async Task<HostelActionResult> SubmitPublicApplicationAsync(
            Guid tenantId, HostelApplicationInput input, Stream? idDocStream = null, string? idDocFileName = null, long idDocLength = 0)
        {
            if (input == null ||
                string.IsNullOrWhiteSpace(input.FullName) ||
                string.IsNullOrWhiteSpace(input.Phone) ||
                string.IsNullOrWhiteSpace(input.Email) ||
                string.IsNullOrWhiteSpace(input.GuardianName) ||
                string.IsNullOrWhiteSpace(input.GuardianPhone) ||
                string.IsNullOrWhiteSpace(input.CourseInstitution) ||
                string.IsNullOrWhiteSpace(input.IdProofNumber))
            {
                return HostelActionResult.Warn("Please fill in all required hostel application fields.");
            }

            var dup = await _dal.CheckApplicationDuplicateAsync(tenantId, input.Phone, input.Email);
            if (dup.Duplicate)
                return HostelActionResult.Warn(dup.Message, 409);

            if (idDocStream != null && !string.IsNullOrWhiteSpace(idDocFileName) && idDocLength > 0)
            {
                if (idDocLength > 5 * 1024 * 1024)
                    return HostelActionResult.Warn("ID proof upload must be 5 MB or smaller.");
                var ext = Path.GetExtension(idDocFileName);
                if (!AllowedIdDocExts.Contains(ext))
                    return HostelActionResult.Warn("ID proof must be PDF, PNG, JPG, or WEBP.");

                var dir = Path.Combine(_privateUploadRoot, tenantId.ToString("N"));
                Directory.CreateDirectory(dir);
                var safe = Regex.Replace(Path.GetFileNameWithoutExtension(idDocFileName), @"[^A-Za-z0-9_-]", "_");
                var file = $"{Guid.NewGuid():N}_{safe}{ext}";
                var full = Path.Combine(dir, file);
                await using (var fs = new FileStream(full, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    await idDocStream.CopyToAsync(fs);
                }
                input.IdProofDocUrl = Path.Combine("hostel_docs", tenantId.ToString("N"), file);
            }

            var (id, appNo) = await _dal.SubmitApplicationAsync(tenantId, input);
            return HostelActionResult.Created($"Application {appNo} submitted successfully! Our hostel office will review it shortly.", id, appNo);
        }

        public async Task<HostelPagedResult<HostelApplication>> GetApplicationsAsync(
            Guid tenantId, string? status, string? roomType, DateTime? fromDate, DateTime? toDate, HostelPagedQuery query, HostelUserContext user)
        {
            if (!user.CanManageOperations)
                return new HostelPagedResult<HostelApplication>();
            return await _dal.GetApplicationsAsync(tenantId, status, roomType, fromDate, toDate, query);
        }

        public async Task<HostelActionResult> AdmitApplicationAsync(Guid tenantId, Guid applicationId, AdmitApplicationRequest req, HostelUserContext user)
        {
            if (!user.CanManageOperations)
                return HostelActionResult.Fail("Only Hostel Admin / Warden can admit hostel applicants.", 403);
            if (req.BedId == Guid.Empty || req.FeePlanId == Guid.Empty)
                return HostelActionResult.Warn("Please select an available bed and fee plan.");

            var res = await _dal.AdmitApplicationAsync(tenantId, applicationId, req, user.UserId, user.UserName);
            if (!res.Ok)
                return HostelActionResult.Warn(res.Message, 409);

            // Notification / Email stub (never fail admission if external SMTP is unconfigured)
            if (res.Student != null && res.Invoice != null)
                await TryNotifyAdmissionAsync(tenantId, res.Student, res.Invoice);

            return HostelActionResult.Ok(res.Message, res.Student?.Id, res.Student?.StudentCode, new
            {
                student = res.Student,
                invoice = res.Invoice
            });
        }

        public async Task<HostelActionResult> RejectApplicationAsync(Guid tenantId, Guid applicationId, string remarks, HostelUserContext user)
        {
            if (!user.CanManageOperations)
                return HostelActionResult.Fail("Only Hostel Admin / Warden can reject applications.", 403);
            if (string.IsNullOrWhiteSpace(remarks))
                return HostelActionResult.Warn("Rejection remarks are required.");

            var res = await _dal.RejectApplicationAsync(tenantId, applicationId, remarks, user.UserId, user.UserName);
            return res.Ok ? HostelActionResult.Ok(res.Message, applicationId) : HostelActionResult.Warn(res.Message, 422);
        }

        // ─── Students & Checkout ─────────────────────────────────────────────
        public Task<HostelPagedResult<HostelStudent>> GetStudentsAsync(Guid tenantId, string? status, HostelPagedQuery query, HostelUserContext user)
        {
            if (user.IsStudent)
            {
                if (!user.OwnHostelStudentId.HasValue)
                    return Task.FromResult(new HostelPagedResult<HostelStudent>());
                return _dal.GetStudentsAsync(tenantId, null, new HostelPagedQuery { Page = 1, PageSize = 1 }, user.OwnHostelStudentId.Value);
            }
            if (!user.CanReadDirectory)
                return Task.FromResult(new HostelPagedResult<HostelStudent>());
            return _dal.GetStudentsAsync(tenantId, status, query);
        }

        public async Task<HostelActionResult> GetStudentProfileAsync(Guid tenantId, Guid studentId, HostelUserContext user)
        {
            if (user.IsStudent && user.OwnHostelStudentId != studentId)
                return HostelActionResult.Fail("You can only view your own hostel profile.", 403);
            if (!user.CanReadDirectory && !user.IsStudent)
                return HostelActionResult.Fail("Forbidden.", 403);

            var prof = await _dal.GetStudentProfileAsync(tenantId, studentId);
            return prof == null
                ? HostelActionResult.Fail("Hostel student not found.", 404)
                : HostelActionResult.Ok("Loaded", studentId, data: prof);
        }

        public async Task<HostelActionResult> CheckoutStudentAsync(Guid tenantId, Guid studentId, HostelCheckoutRequest req, HostelUserContext user)
        {
            if (!user.CanManageOperations)
                return HostelActionResult.Fail("Only Hostel Admin / Warden can process resident checkout.", 403);

            var res = await _dal.CheckoutStudentAsync(tenantId, studentId, req ?? new(), user.UserId, user.UserName);
            return res.Ok ? HostelActionResult.Ok(res.Message, res.Summary?.SettlementInvoiceId, res.Summary?.SettlementInvoiceNo, res.Summary)
                          : HostelActionResult.Warn(res.Message, 422);
        }

        // ─── Invoices, Payments, Adjustments, Cron & PDF ─────────────────────
        public Task<HostelPagedResult<HostelInvoice>> GetInvoicesAsync(Guid tenantId, Guid? studentId, string? status, HostelPagedQuery query, HostelUserContext user)
        {
            if (user.IsStudent)
            {
                if (!user.OwnHostelStudentId.HasValue)
                    return Task.FromResult(new HostelPagedResult<HostelInvoice>());
                return _dal.GetInvoicesAsync(tenantId, user.OwnHostelStudentId.Value, status, query);
            }
            if (!user.CanManageFinance && !user.CanManageOperations)
                return Task.FromResult(new HostelPagedResult<HostelInvoice>());
            return _dal.GetInvoicesAsync(tenantId, studentId, status, query);
        }

        public async Task<HostelActionResult> GetInvoiceDetailsAsync(Guid tenantId, Guid invoiceId, HostelUserContext user)
        {
            var inv = await _dal.GetInvoiceByIdAsync(tenantId, invoiceId);
            if (inv == null) return HostelActionResult.Fail("Invoice not found.", 404);

            if (user.IsStudent && user.OwnHostelStudentId != inv.StudentId)
                return HostelActionResult.Fail("You can only access your own hostel invoices.", 403);
            if (!user.IsStudent && !user.CanManageFinance && !user.CanManageOperations)
                return HostelActionResult.Fail("Forbidden.", 403);

            return HostelActionResult.Ok("Loaded", invoiceId, inv.InvoiceNo, inv);
        }

        public async Task<HostelActionResult> RecordPaymentAsync(Guid tenantId, Guid invoiceId, RecordHostelPaymentRequest req, HostelUserContext user)
        {
            if (!user.CanManageFinance)
                return HostelActionResult.Fail("Only Admin / Warden or Accountant can record hostel payments.", 403);
            if (req == null || req.Amount <= 0)
                return HostelActionResult.Warn("Payment amount must be greater than zero.");

            var res = await _dal.RecordPaymentAsync(tenantId, invoiceId, req, user.UserId, user.UserName);
            return res.Ok
                ? HostelActionResult.Created(res.Message, res.Payment!.Id, res.Payment.ReceiptNo, new { payment = res.Payment, invoice = res.UpdatedInvoice })
                : HostelActionResult.Warn(res.Message, 422);
        }

        public async Task<HostelActionResult> ApplyInvoiceAdjustmentAsync(Guid tenantId, Guid invoiceId, InvoiceAdjustmentRequest req, HostelUserContext user)
        {
            if (!user.CanManageFinance)
                return HostelActionResult.Fail("Only Admin / Warden or Accountant can apply discounts or late fees.", 403);
            if (string.IsNullOrWhiteSpace(req.Reason))
                return HostelActionResult.Warn("A mandatory reason is required to apply discounts, waivers, or late fees.");

            var res = await _dal.ApplyInvoiceAdjustmentAsync(tenantId, invoiceId, req, user.UserId, user.UserName);
            return res.Ok ? HostelActionResult.Ok(res.Message, invoiceId) : HostelActionResult.Warn(res.Message, 422);
        }

        public async Task<HostelActionResult> RunMonthlyBillingAsync(Guid tenantId, string billingMonth, HostelUserContext user)
        {
            if (!user.CanManageFinance)
                return HostelActionResult.Fail("Only Admin / Warden or Accountant can run monthly hostel billing.", 403);
            if (!Regex.IsMatch(billingMonth ?? "", @"^\d{4}-\d{2}$"))
                return HostelActionResult.Warn("Billing month must be in YYYY-MM format.");

            var count = await _dal.GenerateMonthlyInvoicesAsync(tenantId, billingMonth!, user.UserId, user.UserName);
            return HostelActionResult.Ok(count > 0
                ? $"Generated {count} monthly invoice(s) for {billingMonth} (including unbilled expenses)."
                : $"All active residents already have monthly invoices for {billingMonth}.");
        }

        public async Task<(bool Ok, string Error, byte[] Bytes, string FileName)> ExportInvoicePdfAsync(Guid tenantId, Guid invoiceId, HostelUserContext user)
        {
            var inv = await _dal.GetInvoiceByIdAsync(tenantId, invoiceId);
            if (inv == null) return (false, "Invoice not found.", Array.Empty<byte>(), string.Empty);

            if (user.IsStudent && user.OwnHostelStudentId != inv.StudentId)
                return (false, "Forbidden: cannot download another student's invoice PDF.", Array.Empty<byte>(), string.Empty);
            if (!user.IsStudent && !user.CanManageFinance && !user.CanManageOperations)
                return (false, "Forbidden.", Array.Empty<byte>(), string.Empty);

            var settings = await _dal.GetSettingsAsync(tenantId);
            var bytes = HostelInvoicePdfRenderer.Render(inv, settings);
            return (true, string.Empty, bytes, $"{inv.InvoiceNo}.pdf");
        }

        // ─── Expenses ────────────────────────────────────────────────────────
        public Task<HostelPagedResult<HostelExpense>> GetExpensesAsync(Guid tenantId, Guid? studentId, bool? billed, HostelPagedQuery query, HostelUserContext user)
        {
            if (user.IsStudent)
            {
                if (!user.OwnHostelStudentId.HasValue)
                    return Task.FromResult(new HostelPagedResult<HostelExpense>());
                return _dal.GetExpensesAsync(tenantId, user.OwnHostelStudentId.Value, billed, query);
            }
            if (!user.CanManageFinance && !user.CanManageOperations)
                return Task.FromResult(new HostelPagedResult<HostelExpense>());
            return _dal.GetExpensesAsync(tenantId, studentId, billed, query);
        }

        public async Task<HostelActionResult> AddExpenseAsync(Guid tenantId, HostelExpense expense, HostelUserContext user)
        {
            if (!user.CanManageFinance)
                return HostelActionResult.Fail("Only Admin / Warden or Accountant can record student hostel expenses.", 403);
            if (expense.StudentId == Guid.Empty || expense.Amount <= 0 || string.IsNullOrWhiteSpace(expense.Description))
                return HostelActionResult.Warn("Student, positive amount, and description are required.");

            var id = await _dal.AddExpenseAsync(tenantId, expense, user.UserId, user.UserName);
            return HostelActionResult.Created("Student expense recorded and queued for next monthly invoice.", id);
        }

        // ─── Dashboard & CSV Reports ─────────────────────────────────────────
        public async Task<HostelActionResult> GetDashboardAsync(Guid tenantId, HostelUserContext user)
        {
            if (!user.CanReadDirectory)
                return HostelActionResult.Fail("Forbidden.", 403);
            return HostelActionResult.Ok("Loaded", data: await _dal.GetDashboardAsync(tenantId));
        }

        public async Task<List<HostelInvoice>> GetDuesReportAsync(Guid tenantId, HostelUserContext user)
            => user.CanManageFinance ? await _dal.GetDuesReportAsync(tenantId) : new();

        public async Task<List<HostelPayment>> GetCollectionReportAsync(Guid tenantId, DateTime fromDate, DateTime toDate, HostelUserContext user)
            => user.CanManageFinance ? await _dal.GetCollectionReportAsync(tenantId, fromDate, toDate) : new();

        public async Task<(byte[] Bytes, string FileName)> ExportReportCsvAsync(
            Guid tenantId, string reportType, DateTime? fromDate, DateTime? toDate, HostelUserContext user)
        {
            if (!user.CanManageFinance)
                return (Array.Empty<byte>(), string.Empty);

            var sb = new StringBuilder();
            string type = (reportType ?? "dues").ToLowerInvariant();
            if (type == "collections")
            {
                var from = fromDate ?? new DateTime(DateTime.UtcNow.Year, DateTime.UtcNow.Month, 1);
                var to = toDate ?? DateTime.UtcNow.Date;
                var rows = await _dal.GetCollectionReportAsync(tenantId, from, to);
                sb.AppendLine("ReceiptNo,InvoiceNo,Student,Date,Method,Reference,Amount");
                foreach (var p in rows)
                    sb.AppendLine($"\"{p.ReceiptNo}\",\"{p.InvoiceNo}\",\"{CsvSafe(p.StudentName)}\",\"{p.PaidAt:yyyy-MM-dd HH:mm}\",\"{p.Method}\",\"{CsvSafe(p.Reference)}\",{p.Amount:0.00}");
                return (Encoding.UTF8.GetBytes(sb.ToString()), $"hostel_collections_{from:yyyyMMdd}_{to:yyyyMMdd}.csv");
            }
            if (type == "occupancy")
            {
                var dash = await _dal.GetDashboardAsync(tenantId);
                sb.AppendLine("Block,GenderType,Rooms,TotalBeds,OccupiedBeds,VacantBeds");
                foreach (var b in dash.Blocks)
                    sb.AppendLine($"\"{CsvSafe(b.Name)}\",\"{b.GenderType}\",{b.RoomCount},{b.TotalBeds},{b.OccupiedBeds},{b.TotalBeds - b.OccupiedBeds}");
                return (Encoding.UTF8.GetBytes(sb.ToString()), $"hostel_occupancy_{DateTime.UtcNow:yyyyMMdd}.csv");
            }

            var dues = await _dal.GetDuesReportAsync(tenantId);
            sb.AppendLine("InvoiceNo,StudentCode,StudentName,IssueDate,DueDate,Total,Paid,Balance,Status");
            foreach (var d in dues)
                sb.AppendLine($"\"{d.InvoiceNo}\",\"{d.StudentCode}\",\"{CsvSafe(d.StudentName)}\",\"{d.IssueDate:yyyy-MM-dd}\",\"{d.DueDate:yyyy-MM-dd}\",{d.Total:0.00},{d.PaidAmount:0.00},{d.Balance:0.00},\"{d.Status}\"");
            return (Encoding.UTF8.GetBytes(sb.ToString()), $"hostel_dues_{DateTime.UtcNow:yyyyMMdd}.csv");
        }

        private static string CsvSafe(string? raw)
        {
            var s = (raw ?? string.Empty).Replace("\"", "\"\"");
            if (s.Length > 0 && (s[0] == '=' || s[0] == '+' || s[0] == '-' || s[0] == '@')) s = "'" + s;
            return s;
        }

        private async Task TryNotifyAdmissionAsync(Guid tenantId, HostelStudent stu, HostelInvoice inv)
        {
            var msg = $"Welcome {stu.FullName}! Code: {stu.StudentCode}. Room: {stu.BlockName} {stu.RoomNo}-{stu.BedNo}. Initial Invoice {inv.InvoiceNo} Amount: INR {inv.Total:N2}.";
            _logger.LogInformation("[Hostel Admission Notification] To={Email} | {Message}", stu.Email, msg);
            if (_emailService != null)
            {
                try
                {
                    await _emailService.SendEmailAsync(stu.Email, $"Hostel Admission Confirmed - {stu.StudentCode}", $"<p>{msg}</p>");
                }
                catch (Exception ex)
                {
                    _logger.LogWarning(ex, "SMTP notification stub fallback logged for {Email}", stu.Email);
                }
            }
        }
    }
}
