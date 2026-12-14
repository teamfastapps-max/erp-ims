using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using IMS.Models.Modules.Hostel;

namespace IMS.DAL.Modules.Hostel
{
    public interface IHostelDAL
    {
        // Settings & Dashboard
        Task<HostelSettings> GetSettingsAsync(Guid tenantId);
        Task SaveSettingsAsync(Guid tenantId, HostelSettings settings);
        Task<HostelDashboardDto> GetDashboardAsync(Guid tenantId);

        // Blocks, Rooms, Beds
        Task<List<HostelBlock>> GetBlocksAsync(Guid tenantId);
        Task<Guid> SaveBlockAsync(Guid tenantId, HostelBlock block, Guid actorId, string? actorName);
        Task<bool> DeleteBlockIfEmptyAsync(Guid tenantId, Guid id);

        Task<HostelPagedResult<HostelRoom>> GetRoomsAsync(Guid tenantId, Guid? blockId, string? type, string? status, HostelPagedQuery query);
        Task<Guid> SaveRoomAsync(Guid tenantId, HostelRoom room, Guid actorId, string? actorName);
        Task<List<HostelBed>> GetAvailableBedsAsync(Guid tenantId, Guid? blockId = null, string? roomType = null);
        Task<bool> UpdateBedStatusAsync(Guid tenantId, Guid bedId, string status, Guid actorId, string? actorName);

        // Fee Plans
        Task<List<HostelFeePlan>> GetFeePlansAsync(Guid tenantId, bool activeOnly = false);
        Task<Guid> SaveFeePlanAsync(Guid tenantId, HostelFeePlan plan, Guid actorId, string? actorName);

        // Applications & Admission Transaction
        Task<(bool Duplicate, string Message)> CheckApplicationDuplicateAsync(Guid tenantId, string phone, string email);
        Task<(Guid Id, string ApplicationNo)> SubmitApplicationAsync(Guid tenantId, HostelApplicationInput input);
        Task<HostelPagedResult<HostelApplication>> GetApplicationsAsync(Guid tenantId, string? status, string? roomType, DateTime? fromDate, DateTime? toDate, HostelPagedQuery query);
        Task<HostelApplication?> GetApplicationByIdAsync(Guid tenantId, Guid id);
        Task<(bool Ok, string Message)> RejectApplicationAsync(Guid tenantId, Guid id, string remarks, Guid actorId, string? actorName);
        Task<(bool Ok, string Message, HostelStudent? Student, HostelInvoice? Invoice)> AdmitApplicationAsync(
            Guid tenantId, Guid applicationId, AdmitApplicationRequest req, Guid actorId, string? actorName);

        // Students & Checkout
        Task<HostelPagedResult<HostelStudent>> GetStudentsAsync(Guid tenantId, string? status, HostelPagedQuery query, Guid? onlyStudentId = null);
        Task<HostelStudentProfileDto?> GetStudentProfileAsync(Guid tenantId, Guid studentId);
        Task<Guid?> FindStudentIdByEmailAsync(Guid tenantId, string email);
        Task<(bool Ok, string Message, HostelCheckoutSummary? Summary)> CheckoutStudentAsync(Guid tenantId, Guid studentId, HostelCheckoutRequest req, Guid actorId, string? actorName);

        // Invoices, Payments, Billing Cron
        Task<HostelPagedResult<HostelInvoice>> GetInvoicesAsync(Guid tenantId, Guid? studentId, string? status, HostelPagedQuery query);
        Task<HostelInvoice?> GetInvoiceByIdAsync(Guid tenantId, Guid invoiceId);
        Task<(bool Ok, string Message, HostelPayment? Payment, HostelInvoice? UpdatedInvoice)> RecordPaymentAsync(
            Guid tenantId, Guid invoiceId, RecordHostelPaymentRequest req, Guid actorId, string? actorName);
        Task<(bool Ok, string Message)> ApplyInvoiceAdjustmentAsync(
            Guid tenantId, Guid invoiceId, InvoiceAdjustmentRequest req, Guid actorId, string? actorName);
        Task<int> GenerateMonthlyInvoicesAsync(Guid tenantId, string billingMonth, Guid? actorId, string? actorName);

        // Expenses
        Task<HostelPagedResult<HostelExpense>> GetExpensesAsync(Guid tenantId, Guid? studentId, bool? billed, HostelPagedQuery query);
        Task<Guid> AddExpenseAsync(Guid tenantId, HostelExpense expense, Guid actorId, string? actorName);

        // Reports & Audit Logs
        Task<List<HostelInvoice>> GetDuesReportAsync(Guid tenantId);
        Task<List<HostelPayment>> GetCollectionReportAsync(Guid tenantId, DateTime fromDate, DateTime toDate);
        Task<List<HostelAuditLog>> GetAuditLogsAsync(Guid tenantId, string? entity = null, int top = 100);
    }
}
