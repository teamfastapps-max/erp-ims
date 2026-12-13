using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using IMS.Models.Operations;

namespace IMS.DAL.Interfaces
{
    public interface IExpenseOpsDAL
    {
        // Masters & Lookups
        Task<List<ExpenseCategoryExtended>> GetExpenseCategoriesAsync(Guid tenantId, bool activeOnly = false);
        Task<Guid> SaveExpenseCategoryAsync(Guid tenantId, ExpenseCategoryExtended cat, Guid userId);
        Task<bool> DeleteExpenseCategoryIfUnusedAsync(Guid tenantId, Guid id, Guid userId);

        Task<List<VendorExtended>> GetVendorsAsync(Guid tenantId, bool activeOnly = false);
        Task<(bool Duplicate, string Message)> CheckVendorDuplicateAsync(Guid tenantId, VendorExtended v);
        Task<Guid> SaveVendorAsync(Guid tenantId, VendorExtended v, Guid userId);
        Task<bool> DeleteVendorIfUnusedAsync(Guid tenantId, Guid id, Guid userId);

        Task<OpsWorkspaceViewModel> LoadWorkspaceLookupsAsync(Guid tenantId);

        // Expenses & Approvals
        Task<List<ExpenseRecordDto>> GetExpensesAsync(Guid tenantId, string? status = null, Guid? categoryId = null, Guid? departmentId = null, Guid? vendorId = null, DateTime? fromDate = null, DateTime? toDate = null, string? search = null);
        Task<ExpenseRecordDto?> GetExpenseByIdAsync(Guid tenantId, Guid id);
        Task<bool> HasDuplicateBillAsync(Guid tenantId, Guid vendorId, string billNumber, decimal totalAmount, Guid? excludeId = null);
        Task<decimal> GetAutoApproveCeilingAsync(Guid tenantId);
        Task<(BudgetHeadDto? Budget, decimal AlreadySpent)> FindMatchingBudgetAsync(Guid tenantId, Guid? ayId, Guid? deptId, Guid categoryId, DateTime expenseDate);
        Task<(Guid Id, string Number)> SaveExpenseEntryAsync(Guid tenantId, ExpenseEntryRequest req, string initialStatus, Guid? budgetHeadId, bool budgetOverrideUsed, Guid userId, string? userName);
        Task<bool> TransitionExpenseStatusAsync(Guid tenantId, Guid expenseId, string newStatus, string? reason, Guid actorId, string? actorName, bool postLedger = false);
        Task<(Guid ReversalId, string ReversalNumber)> ReversePaidExpenseAsync(Guid tenantId, Guid originalExpenseId, string reason, Guid actorId, string? actorName);

        Task AddAttachmentAsync(Guid tenantId, Guid expenseId, string fileName, string storagePath, string mimeType, long fileSize, Guid? uploadedBy);
        Task<List<ExpenseAttachmentDto>> GetAttachmentsAsync(Guid tenantId, Guid expenseId);
        Task<ExpenseAttachmentDto?> GetAttachmentByIdAsync(Guid tenantId, Guid attachmentId);

        // Budgets
        Task<List<BudgetHeadDto>> GetBudgetsAsync(Guid tenantId, Guid? academicYearId = null);
        Task<Guid> SaveBudgetAsync(Guid tenantId, BudgetHeadDto budget, Guid userId);

        // Petty Cash
        Task<List<PettyCashAccountDto>> GetPettyCashAccountsAsync(Guid tenantId);
        Task<List<PettyCashTransactionDto>> GetPettyCashTransactionsAsync(Guid tenantId, Guid accountId);
        Task<(bool Ok, string Message, decimal NewBalance)> TransactPettyCashAsync(Guid tenantId, Guid accountId, string txnType, decimal amount, string description, string? reference, DateTime date, Guid? expenseId, Guid userId);

        // Recurring & Reimbursements
        Task<List<RecurringExpenseDto>> GetRecurringExpensesAsync(Guid tenantId);
        Task<Guid> SaveRecurringExpenseAsync(Guid tenantId, RecurringExpenseDto req);
        Task<int> ProcessDueRecurringDraftsAsync(Guid tenantId, Guid userId, string? userName);

        Task<List<StaffReimbursementDto>> GetReimbursementsAsync(Guid tenantId, Guid? onlyRequesterId = null);
        Task<(Guid Id, string ClaimNo)> CreateReimbursementAsync(Guid tenantId, StaffReimbursementDto req, Guid userId, string userName);
        Task<bool> ApproveRejectReimbursementAsync(Guid tenantId, Guid id, bool approve, string? rejectReason, Guid actorId);
        Task<(bool Ok, string Message, Guid? ExpenseId)> SettleReimbursementAsync(Guid tenantId, Guid id, string settlementRef, Guid actorId, string? actorName);

        // Dashboard & Financial Reports
        Task<OpsDashboardSummary> GetDashboardSummaryAsync(Guid tenantId, Guid? academicYearId = null);
        Task<OpsReportBundle> GetReportBundleAsync(Guid tenantId, DateTime fromDate, DateTime toDate, Guid? academicYearId = null);
    }
}
