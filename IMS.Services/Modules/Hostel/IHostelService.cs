using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using IMS.Models.Modules.Hostel;

namespace IMS.Services.Modules.Hostel
{
    public interface IHostelService
    {
        Task<Guid?> ResolveOwnHostelStudentIdAsync(Guid tenantId, string? email);

        Task<HostelPageViewModel> GetPageContextAsync(Guid tenantId, HostelUserContext user);
        Task<HostelSettings> GetSettingsAsync(Guid tenantId);
        Task<HostelActionResult> SaveSettingsAsync(Guid tenantId, HostelSettings settings, HostelUserContext user);

        // Blocks, Rooms, Beds
        Task<List<HostelBlock>> GetBlocksAsync(Guid tenantId);
        Task<HostelActionResult> SaveBlockAsync(Guid tenantId, HostelBlock block, HostelUserContext user);
        Task<HostelActionResult> DeleteBlockAsync(Guid tenantId, Guid id, HostelUserContext user);
        Task<HostelPagedResult<HostelRoom>> GetRoomsAsync(Guid tenantId, Guid? blockId, string? type, string? status, HostelPagedQuery query);
        Task<HostelActionResult> SaveRoomAsync(Guid tenantId, HostelRoom room, HostelUserContext user);
        Task<List<HostelBed>> GetAvailableBedsAsync(Guid tenantId, Guid? blockId = null, string? roomType = null);
        Task<HostelActionResult> UpdateBedStatusAsync(Guid tenantId, Guid bedId, string status, HostelUserContext user);

        // Fee Plans
        Task<List<HostelFeePlan>> GetFeePlansAsync(Guid tenantId, bool activeOnly = false);
        Task<HostelActionResult> SaveFeePlanAsync(Guid tenantId, HostelFeePlan plan, HostelUserContext user);

        // Applications (Public apply + Admin review)
        Task<HostelActionResult> SubmitPublicApplicationAsync(
            Guid tenantId, HostelApplicationInput input, Stream? idDocStream = null, string? idDocFileName = null, long idDocLength = 0);
        Task<HostelPagedResult<HostelApplication>> GetApplicationsAsync(
            Guid tenantId, string? status, string? roomType, DateTime? fromDate, DateTime? toDate, HostelPagedQuery query, HostelUserContext user);
        Task<HostelActionResult> AdmitApplicationAsync(Guid tenantId, Guid applicationId, AdmitApplicationRequest req, HostelUserContext user);
        Task<HostelActionResult> RejectApplicationAsync(Guid tenantId, Guid applicationId, string remarks, HostelUserContext user);

        // Students & Checkout
        Task<HostelPagedResult<HostelStudent>> GetStudentsAsync(Guid tenantId, string? status, HostelPagedQuery query, HostelUserContext user);
        Task<HostelActionResult> GetStudentProfileAsync(Guid tenantId, Guid studentId, HostelUserContext user);
        Task<HostelActionResult> CheckoutStudentAsync(Guid tenantId, Guid studentId, HostelCheckoutRequest req, HostelUserContext user);

        // Invoices, Payments, Billing Cron, PDF
        Task<HostelPagedResult<HostelInvoice>> GetInvoicesAsync(Guid tenantId, Guid? studentId, string? status, HostelPagedQuery query, HostelUserContext user);
        Task<HostelActionResult> GetInvoiceDetailsAsync(Guid tenantId, Guid invoiceId, HostelUserContext user);
        Task<HostelActionResult> RecordPaymentAsync(Guid tenantId, Guid invoiceId, RecordHostelPaymentRequest req, HostelUserContext user);
        Task<HostelActionResult> ApplyInvoiceAdjustmentAsync(Guid tenantId, Guid invoiceId, InvoiceAdjustmentRequest req, HostelUserContext user);
        Task<HostelActionResult> RunMonthlyBillingAsync(Guid tenantId, string billingMonth, HostelUserContext user);
        Task<(bool Ok, string Error, byte[] Bytes, string FileName)> ExportInvoicePdfAsync(Guid tenantId, Guid invoiceId, HostelUserContext user);

        // Expenses
        Task<HostelPagedResult<HostelExpense>> GetExpensesAsync(Guid tenantId, Guid? studentId, bool? billed, HostelPagedQuery query, HostelUserContext user);
        Task<HostelActionResult> AddExpenseAsync(Guid tenantId, HostelExpense expense, HostelUserContext user);

        // Reports & CSV
        Task<HostelActionResult> GetDashboardAsync(Guid tenantId, HostelUserContext user);
        Task<List<HostelInvoice>> GetDuesReportAsync(Guid tenantId, HostelUserContext user);
        Task<List<HostelPayment>> GetCollectionReportAsync(Guid tenantId, DateTime fromDate, DateTime toDate, HostelUserContext user);
        Task<(byte[] Bytes, string FileName)> ExportReportCsvAsync(Guid tenantId, string reportType, DateTime? fromDate, DateTime? toDate, HostelUserContext user);
    }
}
