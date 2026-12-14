using System;
using System.Collections.Generic;
using System.Data;
using System.Data.SqlClient;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;
using IMS.DAL.Common;
using IMS.DAL.Interfaces;
using IMS.Models.Operations;
using Microsoft.AspNetCore.Mvc.Rendering;

namespace IMS.DAL
{
    public class ExpenseOpsDAL : IExpenseOpsDAL
    {
        private readonly DBHelper _db;

        public ExpenseOpsDAL(DBHelper db)
        {
            _db = db;
        }

        // ─── Masters ────────────────────────────────────────────────────────
        public async Task<List<ExpenseCategoryExtended>> GetExpenseCategoriesAsync(Guid tenantId, bool activeOnly = false)
        {
            var list = new List<ExpenseCategoryExtended>();
            using var conn = _db.GetConnection();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = @"
SELECT c.EC_Id, c.EC_Name, c.EC_Code, c.EC_Description, c.EC_ParentCategoryId, p.EC_Name AS ParentName,
       c.EC_AccountHeadCode, c.EC_LedgerName, c.EC_IsActive
FROM dbo.ExpenseCategories_EC c
LEFT JOIN dbo.ExpenseCategories_EC p ON c.EC_ParentCategoryId = p.EC_Id
WHERE c.EC_TenantId = @TenantId AND (@ActiveOnly = 0 OR c.EC_IsActive = 1)
ORDER BY CASE WHEN c.EC_ParentCategoryId IS NULL THEN 0 ELSE 1 END, c.EC_Name;";
            cmd.Parameters.Add("@TenantId", SqlDbType.UniqueIdentifier).Value = tenantId;
            cmd.Parameters.Add("@ActiveOnly", SqlDbType.Bit).Value = activeOnly;

            await conn.OpenAsync();
            using var r = await cmd.ExecuteReaderAsync();
            while (await r.ReadAsync())
            {
                list.Add(new ExpenseCategoryExtended
                {
                    EC_Id = (Guid)r["EC_Id"],
                    EC_Name = r["EC_Name"].ToString() ?? string.Empty,
                    EC_Code = r["EC_Code"].ToString() ?? string.Empty,
                    EC_Description = r["EC_Description"] as string,
                    EC_ParentCategoryId = r["EC_ParentCategoryId"] as Guid?,
                    ParentCategoryName = r["ParentName"] as string,
                    EC_AccountHeadCode = r["EC_AccountHeadCode"] as string,
                    EC_LedgerName = r["EC_LedgerName"] as string,
                    EC_IsActive = Convert.ToBoolean(r["EC_IsActive"])
                });
            }
            return list;
        }

        public async Task<Guid> SaveExpenseCategoryAsync(Guid tenantId, ExpenseCategoryExtended cat, Guid userId)
        {
            using var conn = _db.GetConnection();
            await conn.OpenAsync();
            bool isNew = cat.EC_Id == Guid.Empty;
            if (isNew) cat.EC_Id = Guid.NewGuid();
            if (string.IsNullOrWhiteSpace(cat.EC_Code))
                cat.EC_Code = "EC-" + Guid.NewGuid().ToString("N")[..6].ToUpperInvariant();

            using var cmd = conn.CreateCommand();
            cmd.CommandText = isNew
                ? @"INSERT INTO dbo.ExpenseCategories_EC
                    (EC_Id, EC_TenantId, EC_Name, EC_Code, EC_Description, EC_ParentCategoryId, EC_AccountHeadCode, EC_LedgerName, EC_IsActive, EC_CreatedAt, EC_UpdatedAt)
                    VALUES (@Id, @TenantId, @Name, @Code, @Desc, @Parent, @Head, @Ledger, @Active, SYSUTCDATETIME(), SYSUTCDATETIME());"
                : @"UPDATE dbo.ExpenseCategories_EC
                    SET EC_Name = @Name, EC_Code = @Code, EC_Description = @Desc, EC_ParentCategoryId = @Parent,
                        EC_AccountHeadCode = @Head, EC_LedgerName = @Ledger, EC_IsActive = @Active, EC_UpdatedAt = SYSUTCDATETIME()
                    WHERE EC_Id = @Id AND EC_TenantId = @TenantId;";
            cmd.Parameters.Add("@Id", SqlDbType.UniqueIdentifier).Value = cat.EC_Id;
            cmd.Parameters.Add("@TenantId", SqlDbType.UniqueIdentifier).Value = tenantId;
            cmd.Parameters.Add("@Name", SqlDbType.NVarChar, 100).Value = cat.EC_Name.Trim();
            cmd.Parameters.Add("@Code", SqlDbType.NVarChar, 50).Value = cat.EC_Code.Trim();
            cmd.Parameters.Add("@Desc", SqlDbType.NVarChar, -1).Value = (object?)cat.EC_Description ?? DBNull.Value;
            cmd.Parameters.Add("@Parent", SqlDbType.UniqueIdentifier).Value = (object?)cat.EC_ParentCategoryId ?? DBNull.Value;
            cmd.Parameters.Add("@Head", SqlDbType.NVarChar, 50).Value = (object?)cat.EC_AccountHeadCode ?? DBNull.Value;
            cmd.Parameters.Add("@Ledger", SqlDbType.NVarChar, 150).Value = (object?)cat.EC_LedgerName ?? DBNull.Value;
            cmd.Parameters.Add("@Active", SqlDbType.Bit).Value = cat.EC_IsActive;

            await cmd.ExecuteNonQueryAsync();
            await InsertAuditAsync(conn, null, tenantId, userId, isNew ? "ExpenseCatCreated" : "ExpenseCatUpdated", "ExpenseCategory", cat.EC_Id, null, JsonSerializer.Serialize(new { cat.EC_Name, cat.EC_Code }));
            return cat.EC_Id;
        }

        public async Task<bool> DeleteExpenseCategoryIfUnusedAsync(Guid tenantId, Guid id, Guid userId)
        {
            using var conn = _db.GetConnection();
            await conn.OpenAsync();
            using (var chk = conn.CreateCommand())
            {
                chk.CommandText = @"
SELECT CASE WHEN EXISTS (SELECT 1 FROM dbo.Expenses_EXP WHERE EXP_TenantId = @T AND (EXP_ExpenseCategoryId = @Id OR EXP_SubCategoryId = @Id) AND EXP_IsDeleted = 0)
              OR EXISTS (SELECT 1 FROM dbo.BudgetHeads_BH WHERE BH_TenantId = @T AND BH_ExpenseCategoryId = @Id)
              OR EXISTS (SELECT 1 FROM dbo.ExpenseCategories_EC WHERE EC_TenantId = @T AND EC_ParentCategoryId = @Id)
       THEN 1 ELSE 0 END;";
                chk.Parameters.Add("@T", SqlDbType.UniqueIdentifier).Value = tenantId;
                chk.Parameters.Add("@Id", SqlDbType.UniqueIdentifier).Value = id;
                if (Convert.ToInt32(await chk.ExecuteScalarAsync()) == 1) return false;
            }

            using var del = conn.CreateCommand();
            del.CommandText = "DELETE FROM dbo.ExpenseCategories_EC WHERE EC_Id = @Id AND EC_TenantId = @T;";
            del.Parameters.Add("@Id", SqlDbType.UniqueIdentifier).Value = id;
            del.Parameters.Add("@T", SqlDbType.UniqueIdentifier).Value = tenantId;
            int rows = await del.ExecuteNonQueryAsync();
            if (rows > 0) await InsertAuditAsync(conn, null, tenantId, userId, "ExpenseCatDeleted", "ExpenseCategory", id, null, "{\"deleted\":true}");
            return rows > 0;
        }

        public async Task<List<VendorExtended>> GetVendorsAsync(Guid tenantId, bool activeOnly = false)
        {
            var list = new List<VendorExtended>();
            using var conn = _db.GetConnection();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = @"
SELECT v.*,
       ISNULL((SELECT SUM(g.GRN_TotalAmount) FROM dbo.GoodsReceipts_GRN g WHERE g.GRN_VendorId = v.V_Id AND g.GRN_TenantId = @TenantId), 0) AS Purchased,
       ISNULL((SELECT SUM(vp.VP_Amount) FROM dbo.VendorPayments_VP vp WHERE vp.VP_VendorId = v.V_Id AND vp.VP_TenantId = @TenantId), 0) AS Paid
FROM dbo.Vendors_V v
WHERE v.V_TenantId = @TenantId AND (@ActiveOnly = 0 OR v.V_IsActive = 1)
ORDER BY v.V_Name;";
            cmd.Parameters.Add("@TenantId", SqlDbType.UniqueIdentifier).Value = tenantId;
            cmd.Parameters.Add("@ActiveOnly", SqlDbType.Bit).Value = activeOnly;

            await conn.OpenAsync();
            using var r = await cmd.ExecuteReaderAsync();
            while (await r.ReadAsync())
            {
                list.Add(new VendorExtended
                {
                    V_Id = (Guid)r["V_Id"],
                    V_Name = r["V_Name"].ToString() ?? string.Empty,
                    V_Code = r["V_Code"].ToString() ?? string.Empty,
                    V_Email = r["V_Email"] as string,
                    V_Phone = r["V_Phone"] as string,
                    V_Address = r["V_Address"] as string,
                    V_TaxNumber = r["V_TaxNumber"] as string,
                    V_PAN = r["V_PAN"] as string,
                    V_BankName = r["V_BankName"] as string,
                    V_BankAccountNo = r["V_BankAccountNo"] as string,
                    V_IFSCCode = r["V_IFSCCode"] as string,
                    V_PaymentTerms = r["V_PaymentTerms"] as string,
                    V_ContactPerson = r["V_ContactPerson"] as string,
                    V_IsActive = Convert.ToBoolean(r["V_IsActive"]),
                    TotalPurchased = Convert.ToDecimal(r["Purchased"]),
                    TotalPaid = Convert.ToDecimal(r["Paid"])
                });
            }
            return list;
        }

        public async Task<(bool Duplicate, string Message)> CheckVendorDuplicateAsync(Guid tenantId, VendorExtended v)
        {
            using var conn = _db.GetConnection();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = @"
SELECT TOP 1
    CASE
        WHEN NULLIF(LTRIM(RTRIM(@Gstin)), N'') IS NOT NULL AND UPPER(LTRIM(RTRIM(V_TaxNumber))) = UPPER(LTRIM(RTRIM(@Gstin))) THEN N'Vendor with the same GSTIN already exists.'
        WHEN NULLIF(LTRIM(RTRIM(@Phone)), N'') IS NOT NULL AND LTRIM(RTRIM(V_Phone)) = LTRIM(RTRIM(@Phone)) THEN N'Vendor with the same phone number already exists.'
        WHEN UPPER(LTRIM(RTRIM(V_Code))) = UPPER(LTRIM(RTRIM(@Code))) THEN N'Vendor code already exists.'
        ELSE NULL
    END AS DupMsg
FROM dbo.Vendors_V
WHERE V_TenantId = @T AND (@Id = '00000000-0000-0000-0000-000000000000' OR V_Id <> @Id)
  AND (
        (NULLIF(LTRIM(RTRIM(@Gstin)), N'') IS NOT NULL AND UPPER(LTRIM(RTRIM(V_TaxNumber))) = UPPER(LTRIM(RTRIM(@Gstin))))
     OR (NULLIF(LTRIM(RTRIM(@Phone)), N'') IS NOT NULL AND LTRIM(RTRIM(V_Phone)) = LTRIM(RTRIM(@Phone)))
     OR UPPER(LTRIM(RTRIM(V_Code))) = UPPER(LTRIM(RTRIM(@Code)))
  );";
            cmd.Parameters.Add("@T", SqlDbType.UniqueIdentifier).Value = tenantId;
            cmd.Parameters.Add("@Id", SqlDbType.UniqueIdentifier).Value = v.V_Id;
            cmd.Parameters.Add("@Gstin", SqlDbType.NVarChar, 100).Value = (object?)v.V_TaxNumber ?? DBNull.Value;
            cmd.Parameters.Add("@Phone", SqlDbType.NVarChar, 30).Value = (object?)v.V_Phone ?? DBNull.Value;
            cmd.Parameters.Add("@Code", SqlDbType.NVarChar, 50).Value = v.V_Code ?? string.Empty;

            await conn.OpenAsync();
            var msg = (await cmd.ExecuteScalarAsync())?.ToString();
            return !string.IsNullOrEmpty(msg) ? (true, msg) : (false, string.Empty);
        }

        public async Task<Guid> SaveVendorAsync(Guid tenantId, VendorExtended v, Guid userId)
        {
            using var conn = _db.GetConnection();
            await conn.OpenAsync();
            bool isNew = v.V_Id == Guid.Empty;
            if (isNew) v.V_Id = Guid.NewGuid();
            if (string.IsNullOrWhiteSpace(v.V_Code))
                v.V_Code = "VND-" + Guid.NewGuid().ToString("N")[..5].ToUpperInvariant();

            using var cmd = conn.CreateCommand();
            cmd.CommandText = isNew
                ? @"INSERT INTO dbo.Vendors_V
                    (V_Id, V_TenantId, V_Name, V_Code, V_Email, V_Phone, V_Address, V_TaxNumber, V_PAN, V_BankName, V_BankAccountNo, V_IFSCCode, V_PaymentTerms, V_ContactPerson, V_IsActive, V_CreatedAt, V_UpdatedAt)
                    VALUES (@Id, @T, @Name, @Code, @Email, @Phone, @Addr, @Tax, @Pan, @Bank, @Acc, @Ifsc, @Terms, @Contact, @Active, SYSUTCDATETIME(), SYSUTCDATETIME());"
                : @"UPDATE dbo.Vendors_V
                    SET V_Name=@Name, V_Code=@Code, V_Email=@Email, V_Phone=@Phone, V_Address=@Addr, V_TaxNumber=@Tax,
                        V_PAN=@Pan, V_BankName=@Bank, V_BankAccountNo=@Acc, V_IFSCCode=@Ifsc, V_PaymentTerms=@Terms,
                        V_ContactPerson=@Contact, V_IsActive=@Active, V_UpdatedAt=SYSUTCDATETIME()
                    WHERE V_Id=@Id AND V_TenantId=@T;";
            cmd.Parameters.Add("@Id", SqlDbType.UniqueIdentifier).Value = v.V_Id;
            cmd.Parameters.Add("@T", SqlDbType.UniqueIdentifier).Value = tenantId;
            cmd.Parameters.Add("@Name", SqlDbType.NVarChar, 200).Value = v.V_Name.Trim();
            cmd.Parameters.Add("@Code", SqlDbType.NVarChar, 50).Value = v.V_Code.Trim();
            cmd.Parameters.Add("@Email", SqlDbType.NVarChar, 255).Value = (object?)v.V_Email?.Trim() ?? DBNull.Value;
            cmd.Parameters.Add("@Phone", SqlDbType.NVarChar, 30).Value = string.IsNullOrWhiteSpace(v.V_Phone) ? DBNull.Value : v.V_Phone.Trim();
            cmd.Parameters.Add("@Addr", SqlDbType.NVarChar, -1).Value = (object?)v.V_Address ?? DBNull.Value;
            cmd.Parameters.Add("@Tax", SqlDbType.NVarChar, 100).Value = string.IsNullOrWhiteSpace(v.V_TaxNumber) ? DBNull.Value : v.V_TaxNumber.Trim().ToUpperInvariant();
            cmd.Parameters.Add("@Pan", SqlDbType.NVarChar, 30).Value = (object?)v.V_PAN?.Trim() ?? DBNull.Value;
            cmd.Parameters.Add("@Bank", SqlDbType.NVarChar, 150).Value = (object?)v.V_BankName ?? DBNull.Value;
            cmd.Parameters.Add("@Acc", SqlDbType.NVarChar, 60).Value = (object?)v.V_BankAccountNo ?? DBNull.Value;
            cmd.Parameters.Add("@Ifsc", SqlDbType.NVarChar, 30).Value = (object?)v.V_IFSCCode ?? DBNull.Value;
            cmd.Parameters.Add("@Terms", SqlDbType.NVarChar, 100).Value = (object?)v.V_PaymentTerms ?? DBNull.Value;
            cmd.Parameters.Add("@Contact", SqlDbType.NVarChar, 150).Value = (object?)v.V_ContactPerson ?? DBNull.Value;
            cmd.Parameters.Add("@Active", SqlDbType.Bit).Value = v.V_IsActive;

            await cmd.ExecuteNonQueryAsync();
            await InsertAuditAsync(conn, null, tenantId, userId, isNew ? "VendorCreated" : "VendorUpdated", "Vendor", v.V_Id, null, JsonSerializer.Serialize(new { v.V_Name, v.V_TaxNumber, v.V_Phone }));
            return v.V_Id;
        }

        public async Task<bool> DeleteVendorIfUnusedAsync(Guid tenantId, Guid id, Guid userId)
        {
            using var conn = _db.GetConnection();
            await conn.OpenAsync();
            using (var chk = conn.CreateCommand())
            {
                chk.CommandText = @"
SELECT CASE WHEN EXISTS (SELECT 1 FROM dbo.Expenses_EXP WHERE EXP_TenantId = @T AND EXP_VendorId = @Id AND EXP_IsDeleted = 0)
              OR EXISTS (SELECT 1 FROM dbo.PurchaseOrders_PO WHERE PO_TenantId = @T AND PO_VendorId = @Id)
              OR EXISTS (SELECT 1 FROM dbo.GoodsReceipts_GRN WHERE GRN_TenantId = @T AND GRN_VendorId = @Id)
              OR EXISTS (SELECT 1 FROM dbo.InventoryItems_II WHERE II_TenantId = @T AND II_DefaultVendorId = @Id)
       THEN 1 ELSE 0 END;";
                chk.Parameters.Add("@T", SqlDbType.UniqueIdentifier).Value = tenantId;
                chk.Parameters.Add("@Id", SqlDbType.UniqueIdentifier).Value = id;
                if (Convert.ToInt32(await chk.ExecuteScalarAsync()) == 1) return false;
            }
            using var del = conn.CreateCommand();
            del.CommandText = "DELETE FROM dbo.Vendors_V WHERE V_Id = @Id AND V_TenantId = @T;";
            del.Parameters.Add("@Id", SqlDbType.UniqueIdentifier).Value = id;
            del.Parameters.Add("@T", SqlDbType.UniqueIdentifier).Value = tenantId;
            return await del.ExecuteNonQueryAsync() > 0;
        }

        public async Task<OpsWorkspaceViewModel> LoadWorkspaceLookupsAsync(Guid tenantId)
        {
            var vm = new OpsWorkspaceViewModel();
            using var conn = _db.GetConnection();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = @"
SELECT AY_Id, AY_Name, AY_IsCurrent FROM dbo.AcademicYears_AY WHERE AY_TenantId = @T AND AY_IsActive = 1 ORDER BY AY_IsCurrent DESC, AY_StartDate DESC;
SELECT D_Id, D_Name FROM dbo.Departments_D WHERE D_TenantId = @T AND D_IsActive = 1 ORDER BY D_Name;
SELECT EC_Id, EC_Name FROM dbo.ExpenseCategories_EC WHERE EC_TenantId = @T AND EC_IsActive = 1 ORDER BY EC_Name;
SELECT V_Id, V_Name FROM dbo.Vendors_V WHERE V_TenantId = @T AND V_IsActive = 1 ORDER BY V_Name;
SELECT IS_Id, IS_Name FROM dbo.InventoryStores_IS WHERE IS_TenantId = @T AND IS_IsActive = 1 ORDER BY IS_Name;
SELECT PM_Id, PM_Name FROM dbo.PaymentMethods_PM WHERE PM_TenantId = @T AND PM_IsActive = 1 AND PM_Name NOT LIKE N'Tst_%' ORDER BY PM_Name;
SELECT PU_Id, PU_UnitName FROM dbo.ProductUnit_PU WHERE PU_TenantId = @T AND PU_IsActive = 1 ORDER BY PU_UnitName;
SELECT PC_Id, PC_CategoryName FROM dbo.ProductCategory_PC WHERE PC_TenantId = @T AND PC_IsActive = 1 ORDER BY PC_CategoryName;
SELECT TOP 200 S_Id, CONCAT(S_FirstName, N' ', S_LastName, N' (', S_AdmissionNumber, N')') AS DisplayName FROM dbo.Students_S WHERE S_TenantId = @T AND S_IsActive = 1 AND S_DeletedAt IS NULL ORDER BY S_FirstName;";
            cmd.Parameters.Add("@T", SqlDbType.UniqueIdentifier).Value = tenantId;

            await conn.OpenAsync();
            using var r = await cmd.ExecuteReaderAsync();
            while (await r.ReadAsync()) vm.SessionOptions.Add(new SelectListItem { Value = r["AY_Id"].ToString(), Text = r["AY_Name"].ToString(), Selected = Convert.ToBoolean(r["AY_IsCurrent"]) });
            if (await r.NextResultAsync()) while (await r.ReadAsync()) vm.DepartmentOptions.Add(new SelectListItem { Value = r["D_Id"].ToString(), Text = r["D_Name"].ToString() });
            if (await r.NextResultAsync()) while (await r.ReadAsync()) vm.CategoryOptions.Add(new SelectListItem { Value = r["EC_Id"].ToString(), Text = r["EC_Name"].ToString() });
            if (await r.NextResultAsync()) while (await r.ReadAsync()) vm.VendorOptions.Add(new SelectListItem { Value = r["V_Id"].ToString(), Text = r["V_Name"].ToString() });
            if (await r.NextResultAsync()) while (await r.ReadAsync()) vm.StoreOptions.Add(new SelectListItem { Value = r["IS_Id"].ToString(), Text = r["IS_Name"].ToString() });
            if (await r.NextResultAsync()) while (await r.ReadAsync()) vm.PaymentMethodOptions.Add(new SelectListItem { Value = r["PM_Id"].ToString(), Text = r["PM_Name"].ToString() });
            if (await r.NextResultAsync()) while (await r.ReadAsync()) vm.UnitOptions.Add(new SelectListItem { Value = r["PU_Id"].ToString(), Text = r["PU_UnitName"].ToString() });
            if (await r.NextResultAsync()) while (await r.ReadAsync()) vm.InventoryCategoryOptions.Add(new SelectListItem { Value = r["PC_Id"].ToString(), Text = r["PC_CategoryName"].ToString() });
            if (await r.NextResultAsync()) while (await r.ReadAsync()) vm.StudentOptions.Add(new SelectListItem { Value = r["S_Id"].ToString(), Text = r["DisplayName"].ToString() });
            return vm;
        }

        // ─── Expenses & Approval Workflow ──────────────────────────────────
        public async Task<List<ExpenseRecordDto>> GetExpensesAsync(
            Guid tenantId, string? status = null, Guid? categoryId = null, Guid? departmentId = null,
            Guid? vendorId = null, DateTime? fromDate = null, DateTime? toDate = null, string? search = null)
        {
            var sb = new StringBuilder(@"
SELECT e.EXP_Id, e.EXP_ExpenseNumber, e.EXP_ExpenseDate, ec.EC_Name AS CatName, sub.EC_Name AS SubCatName,
       d.D_Name AS DeptName, v.V_Name AS VendorName, e.EXP_PayeeName, e.EXP_BillNumber,
       e.EXP_Amount, e.EXP_TaxAmount, CASE WHEN e.EXP_TotalAmount = 0 THEN e.EXP_Amount ELSE e.EXP_TotalAmount END AS TotalAmt,
       e.EXP_Status, e.EXP_PaymentModeCode, e.EXP_PaymentReference, e.EXP_Description, e.EXP_RejectionReason,
       e.EXP_CreatedBy, e.EXP_IsReversal, e.EXP_BudgetOverrideUsed, e.EXP_SourceType, e.EXP_CreatedAt,
       (SELECT COUNT(1) FROM dbo.ExpenseAttachments_EXPA a WHERE a.EXPA_ExpenseId = e.EXP_Id) AS AttCount
FROM dbo.Expenses_EXP e
INNER JOIN dbo.ExpenseCategories_EC ec ON ec.EC_Id = e.EXP_ExpenseCategoryId
LEFT JOIN dbo.ExpenseCategories_EC sub ON sub.EC_Id = e.EXP_SubCategoryId
LEFT JOIN dbo.Departments_D d ON d.D_Id = e.EXP_DepartmentId
LEFT JOIN dbo.Vendors_V v ON v.V_Id = e.EXP_VendorId
WHERE e.EXP_TenantId = @T AND ISNULL(e.EXP_IsDeleted, 0) = 0");

            using var conn = _db.GetConnection();
            using var cmd = conn.CreateCommand();
            cmd.Parameters.Add("@T", SqlDbType.UniqueIdentifier).Value = tenantId;

            if (!string.IsNullOrWhiteSpace(status)) { sb.Append(" AND e.EXP_Status = @Status"); cmd.Parameters.Add("@Status", SqlDbType.NVarChar, 20).Value = status.Trim(); }
            if (categoryId.HasValue) { sb.Append(" AND e.EXP_ExpenseCategoryId = @CatId"); cmd.Parameters.Add("@CatId", SqlDbType.UniqueIdentifier).Value = categoryId.Value; }
            if (departmentId.HasValue) { sb.Append(" AND e.EXP_DepartmentId = @DeptId"); cmd.Parameters.Add("@DeptId", SqlDbType.UniqueIdentifier).Value = departmentId.Value; }
            if (vendorId.HasValue) { sb.Append(" AND e.EXP_VendorId = @VendId"); cmd.Parameters.Add("@VendId", SqlDbType.UniqueIdentifier).Value = vendorId.Value; }
            if (fromDate.HasValue) { sb.Append(" AND e.EXP_ExpenseDate >= @From"); cmd.Parameters.Add("@From", SqlDbType.Date).Value = fromDate.Value.Date; }
            if (toDate.HasValue) { sb.Append(" AND e.EXP_ExpenseDate <= @To"); cmd.Parameters.Add("@To", SqlDbType.Date).Value = toDate.Value.Date; }
            if (!string.IsNullOrWhiteSpace(search))
            {
                sb.Append(" AND (e.EXP_ExpenseNumber LIKE @Q OR e.EXP_BillNumber LIKE @Q OR e.EXP_Description LIKE @Q OR v.V_Name LIKE @Q OR e.EXP_PayeeName LIKE @Q)");
                cmd.Parameters.Add("@Q", SqlDbType.NVarChar, 200).Value = $"%{search.Trim()}%";
            }
            sb.Append(" ORDER BY e.EXP_ExpenseDate DESC, e.EXP_CreatedAt DESC;");
            cmd.CommandText = sb.ToString();

            var list = new List<ExpenseRecordDto>();
            await conn.OpenAsync();
            using var r = await cmd.ExecuteReaderAsync();
            while (await r.ReadAsync()) list.Add(MapExpenseRow(r));
            return list;
        }

        public async Task<ExpenseRecordDto?> GetExpenseByIdAsync(Guid tenantId, Guid id)
        {
            using var conn = _db.GetConnection();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = @"
SELECT e.EXP_Id, e.EXP_ExpenseNumber, e.EXP_ExpenseDate, ec.EC_Name AS CatName, sub.EC_Name AS SubCatName,
       d.D_Name AS DeptName, v.V_Name AS VendorName, e.EXP_PayeeName, e.EXP_BillNumber,
       e.EXP_Amount, e.EXP_TaxAmount, CASE WHEN e.EXP_TotalAmount = 0 THEN e.EXP_Amount ELSE e.EXP_TotalAmount END AS TotalAmt,
       e.EXP_Status, e.EXP_PaymentModeCode, e.EXP_PaymentReference, e.EXP_Description, e.EXP_RejectionReason,
       e.EXP_CreatedBy, e.EXP_IsReversal, e.EXP_BudgetOverrideUsed, e.EXP_SourceType, e.EXP_CreatedAt,
       (SELECT COUNT(1) FROM dbo.ExpenseAttachments_EXPA a WHERE a.EXPA_ExpenseId = e.EXP_Id) AS AttCount
FROM dbo.Expenses_EXP e
INNER JOIN dbo.ExpenseCategories_EC ec ON ec.EC_Id = e.EXP_ExpenseCategoryId
LEFT JOIN dbo.ExpenseCategories_EC sub ON sub.EC_Id = e.EXP_SubCategoryId
LEFT JOIN dbo.Departments_D d ON d.D_Id = e.EXP_DepartmentId
LEFT JOIN dbo.Vendors_V v ON v.V_Id = e.EXP_VendorId
WHERE e.EXP_Id = @Id AND e.EXP_TenantId = @T AND ISNULL(e.EXP_IsDeleted, 0) = 0;";
            cmd.Parameters.Add("@Id", SqlDbType.UniqueIdentifier).Value = id;
            cmd.Parameters.Add("@T", SqlDbType.UniqueIdentifier).Value = tenantId;

            await conn.OpenAsync();
            using var r = await cmd.ExecuteReaderAsync();
            return await r.ReadAsync() ? MapExpenseRow(r) : null;
        }

        public async Task<bool> HasDuplicateBillAsync(Guid tenantId, Guid vendorId, string billNumber, decimal totalAmount, Guid? excludeId = null)
        {
            using var conn = _db.GetConnection();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = @"
SELECT COUNT(1)
FROM dbo.Expenses_EXP
WHERE EXP_TenantId = @T AND EXP_VendorId = @V
  AND UPPER(LTRIM(RTRIM(EXP_BillNumber))) = UPPER(LTRIM(RTRIM(@Bill)))
  AND (EXP_TotalAmount = @Amt OR EXP_Amount = @Amt)
  AND EXP_IsDeleted = 0
  AND EXP_Status NOT IN ('Rejected', 'Cancelled')
  AND (@Excl IS NULL OR EXP_Id <> @Excl);";
            cmd.Parameters.Add("@T", SqlDbType.UniqueIdentifier).Value = tenantId;
            cmd.Parameters.Add("@V", SqlDbType.UniqueIdentifier).Value = vendorId;
            cmd.Parameters.Add("@Bill", SqlDbType.NVarChar, 80).Value = billNumber;
            cmd.Parameters.Add("@Amt", SqlDbType.Decimal).Value = totalAmount;
            cmd.Parameters.Add("@Excl", SqlDbType.UniqueIdentifier).Value = (object?)excludeId ?? DBNull.Value;

            await conn.OpenAsync();
            return Convert.ToInt32(await cmd.ExecuteScalarAsync()) > 0;
        }

        public async Task<decimal> GetAutoApproveCeilingAsync(Guid tenantId)
        {
            using var conn = _db.GetConnection();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = @"
SELECT TOP 1 EAR_MaxAutoApproveAmount
FROM dbo.ExpenseApprovalRules_EAR
WHERE EAR_TenantId = @T AND EAR_IsActive = 1 AND EAR_MaxAutoApproveAmount > 0
ORDER BY EAR_MaxAutoApproveAmount DESC;";
            cmd.Parameters.Add("@T", SqlDbType.UniqueIdentifier).Value = tenantId;

            await conn.OpenAsync();
            var val = await cmd.ExecuteScalarAsync();
            return val != null && val != DBNull.Value ? Convert.ToDecimal(val) : 2500m;
        }

        public async Task<(BudgetHeadDto? Budget, decimal AlreadySpent)> FindMatchingBudgetAsync(
            Guid tenantId, Guid? ayId, Guid? deptId, Guid categoryId, DateTime expenseDate)
        {
            using var conn = _db.GetConnection();
            await conn.OpenAsync();

            if (!ayId.HasValue || ayId.Value == Guid.Empty)
            {
                using var ayCmd = conn.CreateCommand();
                ayCmd.CommandText = "SELECT TOP 1 AY_Id FROM dbo.AcademicYears_AY WHERE AY_TenantId = @T AND AY_IsActive = 1 ORDER BY AY_IsCurrent DESC, AY_StartDate DESC;";
                ayCmd.Parameters.Add("@T", SqlDbType.UniqueIdentifier).Value = tenantId;
                var found = await ayCmd.ExecuteScalarAsync();
                if (found != null && found != DBNull.Value) ayId = (Guid)found;
            }
            if (!ayId.HasValue || ayId.Value == Guid.Empty) return (null, 0m);

            using var cmd = conn.CreateCommand();
            cmd.CommandText = @"
SELECT TOP 1 b.*,
       ISNULL((SELECT SUM(CASE WHEN e.EXP_TotalAmount = 0 THEN e.EXP_Amount ELSE e.EXP_TotalAmount END)
               FROM dbo.Expenses_EXP e
               WHERE e.EXP_TenantId = @T AND e.EXP_IsDeleted = 0
                 AND e.EXP_Status NOT IN ('Rejected', 'Cancelled')
                 AND (e.EXP_BudgetHeadId = b.BH_Id OR (
                     e.EXP_ExpenseCategoryId = COALESCE(b.BH_ExpenseCategoryId, e.EXP_ExpenseCategoryId)
                     AND (b.BH_DepartmentId IS NULL OR e.EXP_DepartmentId = b.BH_DepartmentId)
                     AND (e.EXP_AcademicYearId = b.BH_AcademicYearId OR e.EXP_AcademicYearId IS NULL)
                 ))
                 AND (b.BH_PeriodType = 'Annual' OR MONTH(e.EXP_ExpenseDate) = ISNULL(b.BH_MonthNumber, MONTH(@ExpDate)))
       ), 0) AS Spent
FROM dbo.BudgetHeads_BH b
WHERE b.BH_TenantId = @T AND b.BH_IsActive = 1
  AND b.BH_AcademicYearId = @AyId
  AND (b.BH_ExpenseCategoryId IS NULL OR b.BH_ExpenseCategoryId = @CatId)
  AND (b.BH_DepartmentId IS NULL OR b.BH_DepartmentId = @DeptId)
  AND (b.BH_PeriodType = 'Annual' OR b.BH_MonthNumber = MONTH(@ExpDate))
ORDER BY CASE WHEN b.BH_DepartmentId IS NOT NULL THEN 0 ELSE 1 END,
         CASE WHEN b.BH_ExpenseCategoryId IS NOT NULL THEN 0 ELSE 1 END;";
            cmd.Parameters.Add("@T", SqlDbType.UniqueIdentifier).Value = tenantId;
            cmd.Parameters.Add("@AyId", SqlDbType.UniqueIdentifier).Value = ayId.Value;
            cmd.Parameters.Add("@CatId", SqlDbType.UniqueIdentifier).Value = categoryId;
            cmd.Parameters.Add("@DeptId", SqlDbType.UniqueIdentifier).Value = (object?)deptId ?? DBNull.Value;
            cmd.Parameters.Add("@ExpDate", SqlDbType.Date).Value = expenseDate.Date;

            using var r = await cmd.ExecuteReaderAsync();
            if (!await r.ReadAsync()) return (null, 0m);

            var spent = Convert.ToDecimal(r["Spent"]);
            return (new BudgetHeadDto
            {
                BH_Id = (Guid)r["BH_Id"],
                BH_AcademicYearId = (Guid)r["BH_AcademicYearId"],
                BH_DepartmentId = r["BH_DepartmentId"] as Guid?,
                BH_ExpenseCategoryId = r["BH_ExpenseCategoryId"] as Guid?,
                BH_Name = r["BH_Name"].ToString() ?? string.Empty,
                BH_PeriodType = r["BH_PeriodType"].ToString() ?? "Annual",
                BH_MonthNumber = r["BH_MonthNumber"] as int?,
                BH_AllocatedAmount = Convert.ToDecimal(r["BH_AllocatedAmount"]),
                SpentAmount = spent,
                BH_WarnPercent = Convert.ToDecimal(r["BH_WarnPercent"]),
                BH_BlockAtHundred = Convert.ToBoolean(r["BH_BlockAtHundred"]),
                BH_AllowOverride = Convert.ToBoolean(r["BH_AllowOverride"]),
                BH_IsActive = Convert.ToBoolean(r["BH_IsActive"])
            }, spent);
        }

        public async Task<(Guid Id, string Number)> SaveExpenseEntryAsync(
            Guid tenantId, ExpenseEntryRequest req, string initialStatus, Guid? budgetHeadId, bool budgetOverrideUsed,
            Guid userId, string? userName)
        {
            using var conn = _db.GetConnection();
            await conn.OpenAsync();
            using var tran = conn.BeginTransaction();
            try
            {
                Guid branchId = req.EXP_BranchId ?? await GetDefaultBranchIdAsync(conn, tran, tenantId);
                Guid ayId = req.EXP_AcademicYearId ?? await GetDefaultAcademicYearIdAsync(conn, tran, tenantId);
                var expNo = await NextDocNumberInTranAsync(conn, tran, tenantId, "EXP");
                var id = Guid.NewGuid();
                var total = req.EXP_Amount + req.EXP_TaxAmount;

                using (var cmd = conn.CreateCommand())
                {
                    cmd.Transaction = tran;
                    cmd.CommandText = @"
INSERT INTO dbo.Expenses_EXP
    (EXP_Id, EXP_TenantId, EXP_BranchId, EXP_ExpenseCategoryId, EXP_SubCategoryId, EXP_DepartmentId, EXP_AcademicYearId,
     EXP_VendorId, EXP_ExpenseNumber, EXP_ExpenseDate, EXP_Amount, EXP_TaxAmount, EXP_TotalAmount, EXP_Description,
     EXP_PaymentMethodId, EXP_PaymentModeCode, EXP_PaymentReference, EXP_PaidByUserId, EXP_PaidByName, EXP_PayeeName,
     EXP_BillNumber, EXP_Status, EXP_SubmittedAt, EXP_ApprovedBy, EXP_ApprovedByName, EXP_ApprovedAt,
     EXP_BudgetHeadId, EXP_BudgetOverrideUsed, EXP_BudgetOverrideReason, EXP_SourceType, EXP_CreatedBy, EXP_CreatedAt, EXP_UpdatedAt)
VALUES
    (@Id, @T, @Branch, @Cat, @SubCat, @Dept, @Ay,
     @Vendor, @No, @Dt, @Amt, @Tax, @Total, @Desc,
     @PmId, @Mode, @Ref, @PaidBy, @PaidByName, @Payee,
     @Bill, @Status, CASE WHEN @Status <> N'Draft' THEN SYSUTCDATETIME() ELSE NULL END,
     CASE WHEN @Status = N'Approved' THEN @PaidBy ELSE NULL END,
     CASE WHEN @Status = N'Approved' THEN @PaidByName ELSE NULL END,
     CASE WHEN @Status = N'Approved' THEN SYSUTCDATETIME() ELSE NULL END,
     @BudgetId, @BOver, @BReason, N'DIRECT', @CreatedBy, SYSUTCDATETIME(), SYSUTCDATETIME());";
                    cmd.Parameters.Add("@Id", SqlDbType.UniqueIdentifier).Value = id;
                    cmd.Parameters.Add("@T", SqlDbType.UniqueIdentifier).Value = tenantId;
                    cmd.Parameters.Add("@Branch", SqlDbType.UniqueIdentifier).Value = branchId;
                    cmd.Parameters.Add("@Cat", SqlDbType.UniqueIdentifier).Value = req.EXP_ExpenseCategoryId;
                    cmd.Parameters.Add("@SubCat", SqlDbType.UniqueIdentifier).Value = (object?)req.EXP_SubCategoryId ?? DBNull.Value;
                    cmd.Parameters.Add("@Dept", SqlDbType.UniqueIdentifier).Value = (object?)req.EXP_DepartmentId ?? DBNull.Value;
                    cmd.Parameters.Add("@Ay", SqlDbType.UniqueIdentifier).Value = ayId != Guid.Empty ? ayId : DBNull.Value;
                    cmd.Parameters.Add("@Vendor", SqlDbType.UniqueIdentifier).Value = (object?)req.EXP_VendorId ?? DBNull.Value;
                    cmd.Parameters.Add("@No", SqlDbType.NVarChar, 50).Value = expNo;
                    cmd.Parameters.Add("@Dt", SqlDbType.Date).Value = req.EXP_ExpenseDate.Date;
                    cmd.Parameters.Add("@Amt", SqlDbType.Decimal).Value = req.EXP_Amount;
                    cmd.Parameters.Add("@Tax", SqlDbType.Decimal).Value = req.EXP_TaxAmount;
                    cmd.Parameters.Add("@Total", SqlDbType.Decimal).Value = total;
                    cmd.Parameters.Add("@Desc", SqlDbType.NVarChar, -1).Value = (object?)req.EXP_Description ?? DBNull.Value;
                    cmd.Parameters.Add("@PmId", SqlDbType.UniqueIdentifier).Value = (object?)req.EXP_PaymentMethodId ?? DBNull.Value;
                    cmd.Parameters.Add("@Mode", SqlDbType.NVarChar, 30).Value = req.EXP_PaymentModeCode ?? "Cash";
                    cmd.Parameters.Add("@Ref", SqlDbType.NVarChar, 150).Value = (object?)req.EXP_PaymentReference ?? DBNull.Value;
                    cmd.Parameters.Add("@PaidBy", SqlDbType.UniqueIdentifier).Value = userId == Guid.Empty ? DBNull.Value : userId;
                    cmd.Parameters.Add("@PaidByName", SqlDbType.NVarChar, 150).Value = (object?)userName ?? DBNull.Value;
                    cmd.Parameters.Add("@Payee", SqlDbType.NVarChar, 200).Value = (object?)req.EXP_PayeeName ?? DBNull.Value;
                    cmd.Parameters.Add("@Bill", SqlDbType.NVarChar, 80).Value = (object?)req.EXP_BillNumber ?? DBNull.Value;
                    cmd.Parameters.Add("@Status", SqlDbType.NVarChar, 20).Value = initialStatus;
                    cmd.Parameters.Add("@BudgetId", SqlDbType.UniqueIdentifier).Value = (object?)budgetHeadId ?? DBNull.Value;
                    cmd.Parameters.Add("@BOver", SqlDbType.Bit).Value = budgetOverrideUsed;
                    cmd.Parameters.Add("@BReason", SqlDbType.NVarChar, 500).Value = (object?)req.BudgetOverrideReason ?? DBNull.Value;
                    cmd.Parameters.Add("@CreatedBy", SqlDbType.UniqueIdentifier).Value = userId;
                    await cmd.ExecuteNonQueryAsync();
                }

                await InsertAuditAsync(conn, tran, tenantId, userId, "ExpenseCreated", "Expense", id, null,
                    JsonSerializer.Serialize(new { expNo, total, initialStatus, budgetOverrideUsed, req.BudgetOverrideReason }));

                tran.Commit();
                return (id, expNo);
            }
            catch
            {
                tran.Rollback();
                throw;
            }
        }

        public async Task<bool> TransitionExpenseStatusAsync(
            Guid tenantId, Guid expenseId, string newStatus, string? reason, Guid actorId, string? actorName, bool postLedger = false)
        {
            using var conn = _db.GetConnection();
            await conn.OpenAsync();
            using var tran = conn.BeginTransaction();
            try
            {
                string? oldStatus = null;
                decimal total = 0;
                DateTime expDate = DateTime.UtcNow.Date;
                string? mode = null;
                string? expNo = null;
                Guid? ayId = null;

                using (var sel = conn.CreateCommand())
                {
                    sel.Transaction = tran;
                    sel.CommandText = @"
SELECT EXP_Status, CASE WHEN EXP_TotalAmount = 0 THEN EXP_Amount ELSE EXP_TotalAmount END AS TotalAmt,
       EXP_ExpenseDate, EXP_PaymentModeCode, EXP_ExpenseNumber, EXP_AcademicYearId
FROM dbo.Expenses_EXP WITH (UPDLOCK, ROWLOCK)
WHERE EXP_Id = @Id AND EXP_TenantId = @T AND ISNULL(EXP_IsDeleted, 0) = 0;";
                    sel.Parameters.Add("@Id", SqlDbType.UniqueIdentifier).Value = expenseId;
                    sel.Parameters.Add("@T", SqlDbType.UniqueIdentifier).Value = tenantId;
                    using var r = await sel.ExecuteReaderAsync();
                    if (!await r.ReadAsync()) { tran.Rollback(); return false; }
                    oldStatus = r["EXP_Status"]?.ToString();
                    total = Convert.ToDecimal(r["TotalAmt"]);
                    expDate = Convert.ToDateTime(r["EXP_ExpenseDate"]);
                    mode = r["EXP_PaymentModeCode"] as string;
                    expNo = r["EXP_ExpenseNumber"]?.ToString();
                    ayId = r["EXP_AcademicYearId"] as Guid?;
                }

                using (var upd = conn.CreateCommand())
                {
                    upd.Transaction = tran;
                    upd.CommandText = @"
UPDATE dbo.Expenses_EXP
SET EXP_Status = @NewStatus,
    EXP_SubmittedAt = CASE WHEN @NewStatus = N'Submitted' THEN SYSUTCDATETIME() ELSE EXP_SubmittedAt END,
    EXP_ApprovedBy = CASE WHEN @NewStatus = N'Approved' THEN @Actor ELSE EXP_ApprovedBy END,
    EXP_ApprovedByName = CASE WHEN @NewStatus = N'Approved' THEN @ActorName ELSE EXP_ApprovedByName END,
    EXP_ApprovedAt = CASE WHEN @NewStatus = N'Approved' THEN SYSUTCDATETIME() ELSE EXP_ApprovedAt END,
    EXP_RejectionReason = CASE WHEN @NewStatus = N'Rejected' THEN @Reason ELSE EXP_RejectionReason END,
    EXP_UpdatedAt = SYSUTCDATETIME()
WHERE EXP_Id = @Id AND EXP_TenantId = @T;";
                    upd.Parameters.Add("@NewStatus", SqlDbType.NVarChar, 20).Value = newStatus;
                    upd.Parameters.Add("@Actor", SqlDbType.UniqueIdentifier).Value = actorId == Guid.Empty ? DBNull.Value : actorId;
                    upd.Parameters.Add("@ActorName", SqlDbType.NVarChar, 150).Value = (object?)actorName ?? DBNull.Value;
                    upd.Parameters.Add("@Reason", SqlDbType.NVarChar, 500).Value = (object?)reason ?? DBNull.Value;
                    upd.Parameters.Add("@Id", SqlDbType.UniqueIdentifier).Value = expenseId;
                    upd.Parameters.Add("@T", SqlDbType.UniqueIdentifier).Value = tenantId;
                    await upd.ExecuteNonQueryAsync();
                }

                if (postLedger && string.Equals(newStatus, "Paid", StringComparison.OrdinalIgnoreCase))
                {
                    await InsertFinanceLedgerPairInTranAsync(conn, tran, tenantId, ayId, expDate,
                        "EXPENSE", "Operating Expenses",
                        string.Equals(mode, "Cash", StringComparison.OrdinalIgnoreCase) ? "CASH" : "BANK",
                        string.Equals(mode, "Cash", StringComparison.OrdinalIgnoreCase) ? "Cash Counter" : "School Bank Account",
                        total, mode, expNo, "EXPENSE", expenseId, $"Expense paid ({expNo})", actorId);
                }

                await InsertAuditAsync(conn, tran, tenantId, actorId, "ExpenseStatusChanged", "Expense", expenseId,
                    JsonSerializer.Serialize(new { oldStatus }),
                    JsonSerializer.Serialize(new { newStatus, reason }));

                tran.Commit();
                return true;
            }
            catch
            {
                tran.Rollback();
                throw;
            }
        }

        public async Task<(Guid ReversalId, string ReversalNumber)> ReversePaidExpenseAsync(
            Guid tenantId, Guid originalExpenseId, string reason, Guid actorId, string? actorName)
        {
            using var conn = _db.GetConnection();
            await conn.OpenAsync();
            using var tran = conn.BeginTransaction();
            try
            {
                Guid branchId, catId;
                Guid? subCatId, deptId, ayId, vendorId, pmId;
                decimal amt, tax, total;
                string? mode, origNo, desc;

                using (var sel = conn.CreateCommand())
                {
                    sel.Transaction = tran;
                    sel.CommandText = @"
SELECT EXP_BranchId, EXP_ExpenseCategoryId, EXP_SubCategoryId, EXP_DepartmentId, EXP_AcademicYearId,
       EXP_VendorId, EXP_Amount, EXP_TaxAmount, CASE WHEN EXP_TotalAmount = 0 THEN EXP_Amount ELSE EXP_TotalAmount END AS TotalAmt,
       EXP_PaymentMethodId, EXP_PaymentModeCode, EXP_ExpenseNumber, EXP_Description
FROM dbo.Expenses_EXP WITH (UPDLOCK, ROWLOCK)
WHERE EXP_Id = @Id AND EXP_TenantId = @T;";
                    sel.Parameters.Add("@Id", SqlDbType.UniqueIdentifier).Value = originalExpenseId;
                    sel.Parameters.Add("@T", SqlDbType.UniqueIdentifier).Value = tenantId;
                    using var r = await sel.ExecuteReaderAsync();
                    if (!await r.ReadAsync()) throw new InvalidOperationException("Original expense not found.");
                    branchId = (Guid)r["EXP_BranchId"];
                    catId = (Guid)r["EXP_ExpenseCategoryId"];
                    subCatId = r["EXP_SubCategoryId"] as Guid?;
                    deptId = r["EXP_DepartmentId"] as Guid?;
                    ayId = r["EXP_AcademicYearId"] as Guid?;
                    vendorId = r["EXP_VendorId"] as Guid?;
                    amt = Convert.ToDecimal(r["EXP_Amount"]);
                    tax = Convert.ToDecimal(r["EXP_TaxAmount"]);
                    total = Convert.ToDecimal(r["TotalAmt"]);
                    pmId = r["EXP_PaymentMethodId"] as Guid?;
                    mode = r["EXP_PaymentModeCode"] as string ?? "Cash";
                    origNo = r["EXP_ExpenseNumber"]?.ToString();
                    desc = r["EXP_Description"] as string;
                }

                // Mark original Reversed cleanly without deleting history, and append negative reversal row
                using (var u = conn.CreateCommand())
                {
                    u.Transaction = tran;
                    u.CommandText = "UPDATE dbo.Expenses_EXP SET EXP_Status = N'Reversed', EXP_RejectionReason = @Reason, EXP_UpdatedAt = SYSUTCDATETIME() WHERE EXP_Id = @Id AND EXP_TenantId = @T;";
                    u.Parameters.Add("@Id", SqlDbType.UniqueIdentifier).Value = originalExpenseId;
                    u.Parameters.Add("@T", SqlDbType.UniqueIdentifier).Value = tenantId;
                    u.Parameters.Add("@Reason", SqlDbType.NVarChar, 500).Value = reason;
                    await u.ExecuteNonQueryAsync();
                }

                var revId = Guid.NewGuid();
                var revNo = await NextDocNumberInTranAsync(conn, tran, tenantId, "REV");
                using (var ins = conn.CreateCommand())
                {
                    ins.Transaction = tran;
                    ins.CommandText = @"
INSERT INTO dbo.Expenses_EXP
    (EXP_Id, EXP_TenantId, EXP_BranchId, EXP_ExpenseCategoryId, EXP_SubCategoryId, EXP_DepartmentId, EXP_AcademicYearId,
     EXP_VendorId, EXP_ExpenseNumber, EXP_ExpenseDate, EXP_Amount, EXP_TaxAmount, EXP_TotalAmount, EXP_Description,
     EXP_PaymentMethodId, EXP_PaymentModeCode, EXP_PaidByUserId, EXP_PaidByName, EXP_Status, EXP_ReversalOfId, EXP_IsReversal, EXP_SourceType, EXP_CreatedBy, EXP_CreatedAt, EXP_UpdatedAt)
VALUES
    (@Id, @T, @Branch, @Cat, @SubCat, @Dept, @Ay,
     @Vendor, @No, CAST(SYSUTCDATETIME() AS DATE), @Amt, @Tax, @Total, @Desc,
     @PmId, @Mode, @Actor, @ActorName, N'Paid', @OrigId, 1, N'REVERSAL', @Actor, SYSUTCDATETIME(), SYSUTCDATETIME());";
                    ins.Parameters.Add("@Id", SqlDbType.UniqueIdentifier).Value = revId;
                    ins.Parameters.Add("@T", SqlDbType.UniqueIdentifier).Value = tenantId;
                    ins.Parameters.Add("@Branch", SqlDbType.UniqueIdentifier).Value = branchId;
                    ins.Parameters.Add("@Cat", SqlDbType.UniqueIdentifier).Value = catId;
                    ins.Parameters.Add("@SubCat", SqlDbType.UniqueIdentifier).Value = (object?)subCatId ?? DBNull.Value;
                    ins.Parameters.Add("@Dept", SqlDbType.UniqueIdentifier).Value = (object?)deptId ?? DBNull.Value;
                    ins.Parameters.Add("@Ay", SqlDbType.UniqueIdentifier).Value = (object?)ayId ?? DBNull.Value;
                    ins.Parameters.Add("@Vendor", SqlDbType.UniqueIdentifier).Value = (object?)vendorId ?? DBNull.Value;
                    ins.Parameters.Add("@No", SqlDbType.NVarChar, 50).Value = revNo;
                    ins.Parameters.Add("@Amt", SqlDbType.Decimal).Value = -amt;
                    ins.Parameters.Add("@Tax", SqlDbType.Decimal).Value = -tax;
                    ins.Parameters.Add("@Total", SqlDbType.Decimal).Value = -total;
                    ins.Parameters.Add("@Desc", SqlDbType.NVarChar, -1).Value = $"Reversal of {origNo}: {reason} | {desc}";
                    ins.Parameters.Add("@PmId", SqlDbType.UniqueIdentifier).Value = (object?)pmId ?? DBNull.Value;
                    ins.Parameters.Add("@Mode", SqlDbType.NVarChar, 30).Value = mode;
                    ins.Parameters.Add("@Actor", SqlDbType.UniqueIdentifier).Value = actorId == Guid.Empty ? Guid.Empty : actorId;
                    ins.Parameters.Add("@ActorName", SqlDbType.NVarChar, 150).Value = (object?)actorName ?? DBNull.Value;
                    ins.Parameters.Add("@OrigId", SqlDbType.UniqueIdentifier).Value = originalExpenseId;
                    await ins.ExecuteNonQueryAsync();
                }

                // Ledger reversal: Credit Expense, Debit Cash/Bank
                await InsertFinanceLedgerPairInTranAsync(conn, tran, tenantId, ayId, DateTime.UtcNow.Date,
                    string.Equals(mode, "Cash", StringComparison.OrdinalIgnoreCase) ? "CASH" : "BANK",
                    string.Equals(mode, "Cash", StringComparison.OrdinalIgnoreCase) ? "Cash Counter" : "School Bank Account",
                    "EXPENSE", "Operating Expenses (Reversal)",
                    total, mode, revNo, "EXPENSE_REVERSAL", revId, $"Reversal of paid expense {origNo}: {reason}", actorId);

                await InsertAuditAsync(conn, tran, tenantId, actorId, "ExpenseReversed", "Expense", originalExpenseId,
                    JsonSerializer.Serialize(new { origNo, total }),
                    JsonSerializer.Serialize(new { revNo, reason }));

                tran.Commit();
                return (revId, revNo);
            }
            catch
            {
                tran.Rollback();
                throw;
            }
        }

        public async Task AddAttachmentAsync(Guid tenantId, Guid expenseId, string fileName, string storagePath, string mimeType, long fileSize, Guid? uploadedBy)
        {
            using var conn = _db.GetConnection();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = @"
INSERT INTO dbo.ExpenseAttachments_EXPA (EXPA_Id, EXPA_TenantId, EXPA_ExpenseId, EXPA_FileName, EXPA_StoragePath, EXPA_MimeType, EXPA_FileSize, EXPA_UploadedBy)
VALUES (NEWID(), @T, @ExpId, @Name, @Path, @Mime, @Size, @By);";
            cmd.Parameters.Add("@T", SqlDbType.UniqueIdentifier).Value = tenantId;
            cmd.Parameters.Add("@ExpId", SqlDbType.UniqueIdentifier).Value = expenseId;
            cmd.Parameters.Add("@Name", SqlDbType.NVarChar, 255).Value = fileName;
            cmd.Parameters.Add("@Path", SqlDbType.NVarChar, 500).Value = storagePath;
            cmd.Parameters.Add("@Mime", SqlDbType.NVarChar, 100).Value = mimeType;
            cmd.Parameters.Add("@Size", SqlDbType.BigInt).Value = fileSize;
            cmd.Parameters.Add("@By", SqlDbType.UniqueIdentifier).Value = (object?)uploadedBy ?? DBNull.Value;
            await conn.OpenAsync();
            await cmd.ExecuteNonQueryAsync();
        }

        public async Task<List<ExpenseAttachmentDto>> GetAttachmentsAsync(Guid tenantId, Guid expenseId)
        {
            var list = new List<ExpenseAttachmentDto>();
            using var conn = _db.GetConnection();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = "SELECT * FROM dbo.ExpenseAttachments_EXPA WHERE EXPA_TenantId = @T AND EXPA_ExpenseId = @Id ORDER BY EXPA_UploadedAt DESC;";
            cmd.Parameters.Add("@T", SqlDbType.UniqueIdentifier).Value = tenantId;
            cmd.Parameters.Add("@Id", SqlDbType.UniqueIdentifier).Value = expenseId;
            await conn.OpenAsync();
            using var r = await cmd.ExecuteReaderAsync();
            while (await r.ReadAsync())
            {
                list.Add(new ExpenseAttachmentDto
                {
                    EXPA_Id = (Guid)r["EXPA_Id"],
                    EXPA_ExpenseId = (Guid)r["EXPA_ExpenseId"],
                    EXPA_FileName = r["EXPA_FileName"].ToString() ?? string.Empty,
                    EXPA_StoragePath = r["EXPA_StoragePath"].ToString() ?? string.Empty,
                    EXPA_MimeType = r["EXPA_MimeType"].ToString() ?? "application/octet-stream",
                    EXPA_FileSize = Convert.ToInt64(r["EXPA_FileSize"]),
                    EXPA_UploadedAt = Convert.ToDateTime(r["EXPA_UploadedAt"])
                });
            }
            return list;
        }

        public async Task<ExpenseAttachmentDto?> GetAttachmentByIdAsync(Guid tenantId, Guid attachmentId)
        {
            using var conn = _db.GetConnection();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = "SELECT TOP 1 * FROM dbo.ExpenseAttachments_EXPA WHERE EXPA_TenantId = @T AND EXPA_Id = @Id;";
            cmd.Parameters.Add("@T", SqlDbType.UniqueIdentifier).Value = tenantId;
            cmd.Parameters.Add("@Id", SqlDbType.UniqueIdentifier).Value = attachmentId;
            await conn.OpenAsync();
            using var r = await cmd.ExecuteReaderAsync();
            if (!await r.ReadAsync()) return null;
            return new ExpenseAttachmentDto
            {
                EXPA_Id = (Guid)r["EXPA_Id"],
                EXPA_ExpenseId = (Guid)r["EXPA_ExpenseId"],
                EXPA_FileName = r["EXPA_FileName"].ToString() ?? string.Empty,
                EXPA_StoragePath = r["EXPA_StoragePath"].ToString() ?? string.Empty,
                EXPA_MimeType = r["EXPA_MimeType"].ToString() ?? "application/octet-stream",
                EXPA_FileSize = Convert.ToInt64(r["EXPA_FileSize"]),
                EXPA_UploadedAt = Convert.ToDateTime(r["EXPA_UploadedAt"])
            };
        }

        // ─── Budgets ────────────────────────────────────────────────────────
        public async Task<List<BudgetHeadDto>> GetBudgetsAsync(Guid tenantId, Guid? academicYearId = null)
        {
            var list = new List<BudgetHeadDto>();
            using var conn = _db.GetConnection();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = @"
SELECT b.*, ay.AY_Name AS SessionName, d.D_Name AS DeptName, ec.EC_Name AS CatName,
       ISNULL((SELECT SUM(CASE WHEN e.EXP_TotalAmount = 0 THEN e.EXP_Amount ELSE e.EXP_TotalAmount END)
               FROM dbo.Expenses_EXP e
               WHERE e.EXP_TenantId = @T AND e.EXP_IsDeleted = 0
                 AND e.EXP_Status NOT IN ('Rejected', 'Cancelled')
                 AND (e.EXP_BudgetHeadId = b.BH_Id OR (
                     e.EXP_ExpenseCategoryId = COALESCE(b.BH_ExpenseCategoryId, e.EXP_ExpenseCategoryId)
                     AND (b.BH_DepartmentId IS NULL OR e.EXP_DepartmentId = b.BH_DepartmentId)
                     AND (e.EXP_AcademicYearId = b.BH_AcademicYearId OR e.EXP_AcademicYearId IS NULL)
                 ))
                 AND (b.BH_PeriodType = 'Annual' OR MONTH(e.EXP_ExpenseDate) = ISNULL(b.BH_MonthNumber, MONTH(e.EXP_ExpenseDate)))
       ), 0) AS Spent
FROM dbo.BudgetHeads_BH b
INNER JOIN dbo.AcademicYears_AY ay ON ay.AY_Id = b.BH_AcademicYearId
LEFT JOIN dbo.Departments_D d ON d.D_Id = b.BH_DepartmentId
LEFT JOIN dbo.ExpenseCategories_EC ec ON ec.EC_Id = b.BH_ExpenseCategoryId
WHERE b.BH_TenantId = @T AND (@AyId IS NULL OR b.BH_AcademicYearId = @AyId)
ORDER BY ay.AY_StartDate DESC, b.BH_Name;";
            cmd.Parameters.Add("@T", SqlDbType.UniqueIdentifier).Value = tenantId;
            cmd.Parameters.Add("@AyId", SqlDbType.UniqueIdentifier).Value = (object?)academicYearId ?? DBNull.Value;

            await conn.OpenAsync();
            using var r = await cmd.ExecuteReaderAsync();
            while (await r.ReadAsync())
            {
                list.Add(new BudgetHeadDto
                {
                    BH_Id = (Guid)r["BH_Id"],
                    BH_AcademicYearId = (Guid)r["BH_AcademicYearId"],
                    SessionName = r["SessionName"].ToString(),
                    BH_DepartmentId = r["BH_DepartmentId"] as Guid?,
                    DepartmentName = r["DeptName"] as string ?? "All Departments",
                    BH_ExpenseCategoryId = r["BH_ExpenseCategoryId"] as Guid?,
                    CategoryName = r["CatName"] as string ?? "All Categories",
                    BH_Name = r["BH_Name"].ToString() ?? string.Empty,
                    BH_PeriodType = r["BH_PeriodType"].ToString() ?? "Annual",
                    BH_MonthNumber = r["BH_MonthNumber"] as int?,
                    BH_AllocatedAmount = Convert.ToDecimal(r["BH_AllocatedAmount"]),
                    SpentAmount = Convert.ToDecimal(r["Spent"]),
                    BH_WarnPercent = Convert.ToDecimal(r["BH_WarnPercent"]),
                    BH_BlockAtHundred = Convert.ToBoolean(r["BH_BlockAtHundred"]),
                    BH_AllowOverride = Convert.ToBoolean(r["BH_AllowOverride"]),
                    BH_IsActive = Convert.ToBoolean(r["BH_IsActive"])
                });
            }
            return list;
        }

        public async Task<Guid> SaveBudgetAsync(Guid tenantId, BudgetHeadDto b, Guid userId)
        {
            using var conn = _db.GetConnection();
            await conn.OpenAsync();
            bool isNew = b.BH_Id == Guid.Empty;
            if (isNew) b.BH_Id = Guid.NewGuid();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = isNew
                ? @"INSERT INTO dbo.BudgetHeads_BH
                    (BH_Id, BH_TenantId, BH_AcademicYearId, BH_DepartmentId, BH_ExpenseCategoryId, BH_Name, BH_PeriodType, BH_MonthNumber,
                     BH_AllocatedAmount, BH_WarnPercent, BH_BlockAtHundred, BH_AllowOverride, BH_IsActive)
                    VALUES (@Id, @T, @Ay, @Dept, @Cat, @Name, @Period, @Month, @Amt, @Warn, @Block, @Override, @Active);"
                : @"UPDATE dbo.BudgetHeads_BH
                    SET BH_AcademicYearId=@Ay, BH_DepartmentId=@Dept, BH_ExpenseCategoryId=@Cat, BH_Name=@Name, BH_PeriodType=@Period,
                        BH_MonthNumber=@Month, BH_AllocatedAmount=@Amt, BH_WarnPercent=@Warn, BH_BlockAtHundred=@Block, BH_AllowOverride=@Override,
                        BH_IsActive=@Active, BH_UpdatedAt=SYSUTCDATETIME()
                    WHERE BH_Id=@Id AND BH_TenantId=@T;";
            cmd.Parameters.Add("@Id", SqlDbType.UniqueIdentifier).Value = b.BH_Id;
            cmd.Parameters.Add("@T", SqlDbType.UniqueIdentifier).Value = tenantId;
            cmd.Parameters.Add("@Ay", SqlDbType.UniqueIdentifier).Value = b.BH_AcademicYearId;
            cmd.Parameters.Add("@Dept", SqlDbType.UniqueIdentifier).Value = (object?)b.BH_DepartmentId ?? DBNull.Value;
            cmd.Parameters.Add("@Cat", SqlDbType.UniqueIdentifier).Value = (object?)b.BH_ExpenseCategoryId ?? DBNull.Value;
            cmd.Parameters.Add("@Name", SqlDbType.NVarChar, 150).Value = b.BH_Name.Trim();
            cmd.Parameters.Add("@Period", SqlDbType.NVarChar, 20).Value = b.BH_PeriodType;
            cmd.Parameters.Add("@Month", SqlDbType.Int).Value = (object?)b.BH_MonthNumber ?? DBNull.Value;
            cmd.Parameters.Add("@Amt", SqlDbType.Decimal).Value = b.BH_AllocatedAmount;
            cmd.Parameters.Add("@Warn", SqlDbType.Decimal).Value = b.BH_WarnPercent;
            cmd.Parameters.Add("@Block", SqlDbType.Bit).Value = b.BH_BlockAtHundred;
            cmd.Parameters.Add("@Override", SqlDbType.Bit).Value = b.BH_AllowOverride;
            cmd.Parameters.Add("@Active", SqlDbType.Bit).Value = b.BH_IsActive;

            await cmd.ExecuteNonQueryAsync();
            await InsertAuditAsync(conn, null, tenantId, userId, isNew ? "BudgetCreated" : "BudgetUpdated", "BudgetHead", b.BH_Id, null, JsonSerializer.Serialize(new { b.BH_Name, b.BH_AllocatedAmount }));
            return b.BH_Id;
        }

        // ─── Petty Cash ─────────────────────────────────────────────────────
        public async Task<List<PettyCashAccountDto>> GetPettyCashAccountsAsync(Guid tenantId)
        {
            var list = new List<PettyCashAccountDto>();
            using var conn = _db.GetConnection();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = "SELECT * FROM dbo.PettyCashAccounts_PCA WHERE PCA_TenantId = @T AND PCA_IsActive = 1 ORDER BY PCA_AccountName;";
            cmd.Parameters.Add("@T", SqlDbType.UniqueIdentifier).Value = tenantId;
            await conn.OpenAsync();
            using var r = await cmd.ExecuteReaderAsync();
            while (await r.ReadAsync())
            {
                list.Add(new PettyCashAccountDto
                {
                    PCA_Id = (Guid)r["PCA_Id"],
                    PCA_AccountName = r["PCA_AccountName"].ToString() ?? string.Empty,
                    PCA_CustodianName = r["PCA_CustodianName"].ToString() ?? string.Empty,
                    PCA_FloatLimit = Convert.ToDecimal(r["PCA_FloatLimit"]),
                    PCA_CurrentBalance = Convert.ToDecimal(r["PCA_CurrentBalance"]),
                    PCA_LastReconciledAt = r["PCA_LastReconciledAt"] as DateTime?
                });
            }
            return list;
        }

        public async Task<List<PettyCashTransactionDto>> GetPettyCashTransactionsAsync(Guid tenantId, Guid accountId)
        {
            var list = new List<PettyCashTransactionDto>();
            using var conn = _db.GetConnection();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = "SELECT TOP 100 * FROM dbo.PettyCashTransactions_PCT WHERE PCT_TenantId = @T AND PCT_AccountId = @A ORDER BY PCT_TxnDate DESC, PCT_CreatedAt DESC;";
            cmd.Parameters.Add("@T", SqlDbType.UniqueIdentifier).Value = tenantId;
            cmd.Parameters.Add("@A", SqlDbType.UniqueIdentifier).Value = accountId;
            await conn.OpenAsync();
            using var r = await cmd.ExecuteReaderAsync();
            while (await r.ReadAsync())
            {
                list.Add(new PettyCashTransactionDto
                {
                    PCT_Id = (Guid)r["PCT_Id"],
                    PCT_AccountId = (Guid)r["PCT_AccountId"],
                    PCT_TxnType = r["PCT_TxnType"].ToString() ?? string.Empty,
                    PCT_Amount = Convert.ToDecimal(r["PCT_Amount"]),
                    PCT_BalanceAfter = Convert.ToDecimal(r["PCT_BalanceAfter"]),
                    PCT_Description = r["PCT_Description"].ToString() ?? string.Empty,
                    PCT_Reference = r["PCT_Reference"] as string,
                    PCT_TxnDate = Convert.ToDateTime(r["PCT_TxnDate"])
                });
            }
            return list;
        }

        public async Task<(bool Ok, string Message, decimal NewBalance)> TransactPettyCashAsync(
            Guid tenantId, Guid accountId, string txnType, decimal amount, string description, string? reference, DateTime date, Guid? expenseId, Guid userId)
        {
            using var conn = _db.GetConnection();
            await conn.OpenAsync();
            using var tran = conn.BeginTransaction();
            try
            {
                decimal currentBal = 0m;
                using (var lk = conn.CreateCommand())
                {
                    lk.Transaction = tran;
                    lk.CommandText = "SELECT PCA_CurrentBalance FROM dbo.PettyCashAccounts_PCA WITH (UPDLOCK, ROWLOCK) WHERE PCA_Id = @Id AND PCA_TenantId = @T;";
                    lk.Parameters.Add("@Id", SqlDbType.UniqueIdentifier).Value = accountId;
                    lk.Parameters.Add("@T", SqlDbType.UniqueIdentifier).Value = tenantId;
                    var res = await lk.ExecuteScalarAsync();
                    if (res == null || res == DBNull.Value) { tran.Rollback(); return (false, "Petty cash account not found.", 0m); }
                    currentBal = Convert.ToDecimal(res);
                }

                string norm = txnType.Trim().ToUpperInvariant();
                decimal nextBal = norm switch
                {
                    "TOPUP" => currentBal + amount,
                    "SPEND" => currentBal - amount,
                    "RECONCILE" => currentBal,
                    _ => currentBal + amount
                };

                if (nextBal < 0m)
                {
                    tran.Rollback();
                    return (false, $"Insufficient petty cash balance. Available: {currentBal:N2}, Requested: {amount:N2}.", currentBal);
                }

                using (var upd = conn.CreateCommand())
                {
                    upd.Transaction = tran;
                    upd.CommandText = @"
UPDATE dbo.PettyCashAccounts_PCA
SET PCA_CurrentBalance = @Bal,
    PCA_LastReconciledAt = CASE WHEN @Typ = N'RECONCILE' THEN SYSUTCDATETIME() ELSE PCA_LastReconciledAt END,
    PCA_UpdatedAt = SYSUTCDATETIME()
WHERE PCA_Id = @Id AND PCA_TenantId = @T;";
                    upd.Parameters.Add("@Bal", SqlDbType.Decimal).Value = nextBal;
                    upd.Parameters.Add("@Typ", SqlDbType.NVarChar, 20).Value = norm;
                    upd.Parameters.Add("@Id", SqlDbType.UniqueIdentifier).Value = accountId;
                    upd.Parameters.Add("@T", SqlDbType.UniqueIdentifier).Value = tenantId;
                    await upd.ExecuteNonQueryAsync();
                }

                using (var ins = conn.CreateCommand())
                {
                    ins.Transaction = tran;
                    ins.CommandText = @"
INSERT INTO dbo.PettyCashTransactions_PCT
    (PCT_Id, PCT_TenantId, PCT_AccountId, PCT_TxnType, PCT_Amount, PCT_BalanceAfter, PCT_ExpenseId, PCT_Description, PCT_Reference, PCT_TxnDate, PCT_CreatedBy)
VALUES
    (NEWID(), @T, @A, @Typ, @Amt, @Bal, @ExpId, @Desc, @Ref, @Dt, @By);";
                    ins.Parameters.Add("@T", SqlDbType.UniqueIdentifier).Value = tenantId;
                    ins.Parameters.Add("@A", SqlDbType.UniqueIdentifier).Value = accountId;
                    ins.Parameters.Add("@Typ", SqlDbType.NVarChar, 20).Value = norm;
                    ins.Parameters.Add("@Amt", SqlDbType.Decimal).Value = amount;
                    ins.Parameters.Add("@Bal", SqlDbType.Decimal).Value = nextBal;
                    ins.Parameters.Add("@ExpId", SqlDbType.UniqueIdentifier).Value = (object?)expenseId ?? DBNull.Value;
                    ins.Parameters.Add("@Desc", SqlDbType.NVarChar, 400).Value = description;
                    ins.Parameters.Add("@Ref", SqlDbType.NVarChar, 100).Value = (object?)reference ?? DBNull.Value;
                    ins.Parameters.Add("@Dt", SqlDbType.Date).Value = date.Date;
                    ins.Parameters.Add("@By", SqlDbType.UniqueIdentifier).Value = userId == Guid.Empty ? DBNull.Value : userId;
                    await ins.ExecuteNonQueryAsync();
                }

                if (norm == "SPEND")
                {
                    await InsertFinanceLedgerPairInTranAsync(conn, tran, tenantId, null, date.Date,
                        "EXPENSE", "Petty Cash Expense", "PETTY_CASH", "Office Petty Cash", amount, "Cash", reference, "PETTY_CASH_SPEND", accountId, description, userId);
                }
                else if (norm == "TOPUP")
                {
                    await InsertFinanceLedgerPairInTranAsync(conn, tran, tenantId, null, date.Date,
                        "PETTY_CASH", "Office Petty Cash", "CASH", "Main Cash / Bank", amount, "Cash", reference, "PETTY_CASH_TOPUP", accountId, description, userId);
                }

                await InsertAuditAsync(conn, tran, tenantId, userId, $"PettyCash_{norm}", "PettyCashAccount", accountId,
                    JsonSerializer.Serialize(new { currentBal }), JsonSerializer.Serialize(new { nextBal, amount, reference }));

                tran.Commit();
                return (true, $"Petty cash {norm.ToLowerInvariant()} recorded. New balance: {nextBal:N2}.", nextBal);
            }
            catch
            {
                tran.Rollback();
                throw;
            }
        }

        // ─── Recurring & Reimbursements ─────────────────────────────────────
        public async Task<List<RecurringExpenseDto>> GetRecurringExpensesAsync(Guid tenantId)
        {
            var list = new List<RecurringExpenseDto>();
            using var conn = _db.GetConnection();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = @"
SELECT re.*, ec.EC_Name AS CatName, v.V_Name AS VendorName
FROM dbo.RecurringExpenses_RE re
INNER JOIN dbo.ExpenseCategories_EC ec ON ec.EC_Id = re.RE_ExpenseCategoryId
LEFT JOIN dbo.Vendors_V v ON v.V_Id = re.RE_VendorId
WHERE re.RE_TenantId = @T ORDER BY re.RE_NextDueDate;";
            cmd.Parameters.Add("@T", SqlDbType.UniqueIdentifier).Value = tenantId;
            await conn.OpenAsync();
            using var r = await cmd.ExecuteReaderAsync();
            while (await r.ReadAsync())
            {
                list.Add(new RecurringExpenseDto
                {
                    RE_Id = (Guid)r["RE_Id"],
                    RE_Title = r["RE_Title"].ToString() ?? string.Empty,
                    RE_ExpenseCategoryId = (Guid)r["RE_ExpenseCategoryId"],
                    CategoryName = r["CatName"] as string,
                    RE_VendorId = r["RE_VendorId"] as Guid?,
                    VendorName = r["VendorName"] as string,
                    RE_Amount = Convert.ToDecimal(r["RE_Amount"]),
                    RE_Frequency = r["RE_Frequency"].ToString() ?? "Monthly",
                    RE_NextDueDate = Convert.ToDateTime(r["RE_NextDueDate"]),
                    RE_AutoCreateDraft = Convert.ToBoolean(r["RE_AutoCreateDraft"]),
                    RE_IsActive = Convert.ToBoolean(r["RE_IsActive"])
                });
            }
            return list;
        }

        public async Task<Guid> SaveRecurringExpenseAsync(Guid tenantId, RecurringExpenseDto req)
        {
            using var conn = _db.GetConnection();
            var id = req.RE_Id == Guid.Empty ? Guid.NewGuid() : req.RE_Id;
            using var cmd = conn.CreateCommand();
            cmd.CommandText = req.RE_Id == Guid.Empty
                ? @"INSERT INTO dbo.RecurringExpenses_RE (RE_Id, RE_TenantId, RE_Title, RE_ExpenseCategoryId, RE_VendorId, RE_Amount, RE_Frequency, RE_NextDueDate, RE_AutoCreateDraft, RE_IsActive)
                    VALUES (@Id, @T, @Title, @Cat, @Vend, @Amt, @Freq, @Due, @Auto, @Act);"
                : @"UPDATE dbo.RecurringExpenses_RE SET RE_Title=@Title, RE_ExpenseCategoryId=@Cat, RE_VendorId=@Vend, RE_Amount=@Amt, RE_Frequency=@Freq, RE_NextDueDate=@Due, RE_AutoCreateDraft=@Auto, RE_IsActive=@Act WHERE RE_Id=@Id AND RE_TenantId=@T;";
            cmd.Parameters.Add("@Id", SqlDbType.UniqueIdentifier).Value = id;
            cmd.Parameters.Add("@T", SqlDbType.UniqueIdentifier).Value = tenantId;
            cmd.Parameters.Add("@Title", SqlDbType.NVarChar, 150).Value = req.RE_Title.Trim();
            cmd.Parameters.Add("@Cat", SqlDbType.UniqueIdentifier).Value = req.RE_ExpenseCategoryId;
            cmd.Parameters.Add("@Vend", SqlDbType.UniqueIdentifier).Value = (object?)req.RE_VendorId ?? DBNull.Value;
            cmd.Parameters.Add("@Amt", SqlDbType.Decimal).Value = req.RE_Amount;
            cmd.Parameters.Add("@Freq", SqlDbType.NVarChar, 20).Value = req.RE_Frequency;
            cmd.Parameters.Add("@Due", SqlDbType.Date).Value = req.RE_NextDueDate.Date;
            cmd.Parameters.Add("@Auto", SqlDbType.Bit).Value = req.RE_AutoCreateDraft;
            cmd.Parameters.Add("@Act", SqlDbType.Bit).Value = req.RE_IsActive;
            await conn.OpenAsync();
            await cmd.ExecuteNonQueryAsync();
            return id;
        }

        public async Task<int> ProcessDueRecurringDraftsAsync(Guid tenantId, Guid userId, string? userName)
        {
            var dueList = (await GetRecurringExpensesAsync(tenantId))
                .Where(x => x.RE_IsActive && x.RE_AutoCreateDraft && x.RE_NextDueDate.Date <= DateTime.UtcNow.Date)
                .ToList();
            int created = 0;

            foreach (var r in dueList)
            {
                await SaveExpenseEntryAsync(tenantId, new ExpenseEntryRequest
                {
                    EXP_ExpenseCategoryId = r.RE_ExpenseCategoryId,
                    EXP_VendorId = r.RE_VendorId,
                    EXP_Amount = r.RE_Amount,
                    EXP_ExpenseDate = r.RE_NextDueDate.Date,
                    EXP_Description = $"[Recurring Draft] {r.RE_Title} ({r.RE_Frequency})",
                    EXP_PaymentModeCode = "Bank"
                }, "Draft", null, false, userId, userName);

                var nextDate = r.RE_Frequency switch
                {
                    "Yearly" => r.RE_NextDueDate.AddYears(1),
                    "Quarterly" => r.RE_NextDueDate.AddMonths(3),
                    _ => r.RE_NextDueDate.AddMonths(1)
                };

                using var conn = _db.GetConnection();
                using var cmd = conn.CreateCommand();
                cmd.CommandText = "UPDATE dbo.RecurringExpenses_RE SET RE_NextDueDate = @Next, RE_LastGeneratedAt = SYSUTCDATETIME() WHERE RE_Id = @Id AND RE_TenantId = @T;";
                cmd.Parameters.Add("@Next", SqlDbType.Date).Value = nextDate;
                cmd.Parameters.Add("@Id", SqlDbType.UniqueIdentifier).Value = r.RE_Id;
                cmd.Parameters.Add("@T", SqlDbType.UniqueIdentifier).Value = tenantId;
                await conn.OpenAsync();
                await cmd.ExecuteNonQueryAsync();
                created++;
            }
            return created;
        }

        public async Task<List<StaffReimbursementDto>> GetReimbursementsAsync(Guid tenantId, Guid? onlyRequesterId = null)
        {
            var list = new List<StaffReimbursementDto>();
            using var conn = _db.GetConnection();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = @"
SELECT sr.*, ec.EC_Name AS CatName
FROM dbo.StaffReimbursements_SR sr
INNER JOIN dbo.ExpenseCategories_EC ec ON ec.EC_Id = sr.SR_ExpenseCategoryId
WHERE sr.SR_TenantId = @T AND (@ReqId IS NULL OR sr.SR_RequesterUserId = @ReqId)
ORDER BY sr.SR_CreatedAt DESC;";
            cmd.Parameters.Add("@T", SqlDbType.UniqueIdentifier).Value = tenantId;
            cmd.Parameters.Add("@ReqId", SqlDbType.UniqueIdentifier).Value = (object?)onlyRequesterId ?? DBNull.Value;
            await conn.OpenAsync();
            using var r = await cmd.ExecuteReaderAsync();
            while (await r.ReadAsync())
            {
                list.Add(new StaffReimbursementDto
                {
                    SR_Id = (Guid)r["SR_Id"],
                    SR_ClaimNumber = r["SR_ClaimNumber"].ToString() ?? string.Empty,
                    SR_RequesterName = r["SR_RequesterName"].ToString() ?? string.Empty,
                    SR_ClaimType = r["SR_ClaimType"].ToString() ?? "REIMBURSEMENT",
                    SR_ExpenseCategoryId = (Guid)r["SR_ExpenseCategoryId"],
                    CategoryName = r["CatName"] as string,
                    SR_AcademicYearId = r["SR_AcademicYearId"] as Guid?,
                    SR_Amount = Convert.ToDecimal(r["SR_Amount"]),
                    SR_BillReference = r["SR_BillReference"] as string,
                    SR_Description = r["SR_Description"].ToString() ?? string.Empty,
                    SR_Status = r["SR_Status"].ToString() ?? "Pending",
                    SR_RejectionReason = r["SR_RejectionReason"] as string,
                    SR_SettledExpenseId = r["SR_SettledExpenseId"] as Guid?,
                    SR_SettlementRef = r["SR_SettlementRef"] as string,
                    SR_CreatedAt = Convert.ToDateTime(r["SR_CreatedAt"])
                });
            }
            return list;
        }

        public async Task<(Guid Id, string ClaimNo)> CreateReimbursementAsync(Guid tenantId, StaffReimbursementDto req, Guid userId, string userName)
        {
            using var conn = _db.GetConnection();
            await conn.OpenAsync();
            using var tran = conn.BeginTransaction();
            try
            {
                var id = Guid.NewGuid();
                var no = await NextDocNumberInTranAsync(conn, tran, tenantId, "CLM");
                using var cmd = conn.CreateCommand();
                cmd.Transaction = tran;
                cmd.CommandText = @"
INSERT INTO dbo.StaffReimbursements_SR
    (SR_Id, SR_TenantId, SR_ClaimNumber, SR_RequesterUserId, SR_RequesterName, SR_ClaimType, SR_ExpenseCategoryId, SR_AcademicYearId, SR_Amount, SR_BillReference, SR_Description, SR_Status)
VALUES
    (@Id, @T, @No, @ReqId, @ReqName, @Typ, @Cat, @Ay, @Amt, @Bill, @Desc, N'Pending');";
                cmd.Parameters.Add("@Id", SqlDbType.UniqueIdentifier).Value = id;
                cmd.Parameters.Add("@T", SqlDbType.UniqueIdentifier).Value = tenantId;
                cmd.Parameters.Add("@No", SqlDbType.NVarChar, 50).Value = no;
                cmd.Parameters.Add("@ReqId", SqlDbType.UniqueIdentifier).Value = userId == Guid.Empty ? DBNull.Value : userId;
                cmd.Parameters.Add("@ReqName", SqlDbType.NVarChar, 150).Value = string.IsNullOrWhiteSpace(req.SR_RequesterName) ? userName : req.SR_RequesterName;
                cmd.Parameters.Add("@Typ", SqlDbType.NVarChar, 20).Value = req.SR_ClaimType;
                cmd.Parameters.Add("@Cat", SqlDbType.UniqueIdentifier).Value = req.SR_ExpenseCategoryId;
                cmd.Parameters.Add("@Ay", SqlDbType.UniqueIdentifier).Value = (object?)req.SR_AcademicYearId ?? DBNull.Value;
                cmd.Parameters.Add("@Amt", SqlDbType.Decimal).Value = req.SR_Amount;
                cmd.Parameters.Add("@Bill", SqlDbType.NVarChar, 100).Value = (object?)req.SR_BillReference ?? DBNull.Value;
                cmd.Parameters.Add("@Desc", SqlDbType.NVarChar, 500).Value = req.SR_Description;
                await cmd.ExecuteNonQueryAsync();
                tran.Commit();
                return (id, no);
            }
            catch { tran.Rollback(); throw; }
        }

        public async Task<bool> ApproveRejectReimbursementAsync(Guid tenantId, Guid id, bool approve, string? rejectReason, Guid actorId)
        {
            using var conn = _db.GetConnection();
            await conn.OpenAsync();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = @"
UPDATE dbo.StaffReimbursements_SR
SET SR_Status = CASE WHEN @Approve = 1 THEN N'Approved' ELSE N'Rejected' END,
    SR_ApprovedBy = @Actor,
    SR_ApprovedAt = SYSUTCDATETIME(),
    SR_RejectionReason = @Reason
WHERE SR_Id = @Id AND SR_TenantId = @T AND SR_Status = N'Pending' AND (@Actor = '00000000-0000-0000-0000-000000000000' OR SR_RequesterUserId IS NULL OR SR_RequesterUserId <> @Actor);";
            cmd.Parameters.Add("@Approve", SqlDbType.Bit).Value = approve;
            cmd.Parameters.Add("@Actor", SqlDbType.UniqueIdentifier).Value = actorId;
            cmd.Parameters.Add("@Reason", SqlDbType.NVarChar, 400).Value = (object?)rejectReason ?? DBNull.Value;
            cmd.Parameters.Add("@Id", SqlDbType.UniqueIdentifier).Value = id;
            cmd.Parameters.Add("@T", SqlDbType.UniqueIdentifier).Value = tenantId;
            int rows = await cmd.ExecuteNonQueryAsync();
            if (rows > 0) await InsertAuditAsync(conn, null, tenantId, actorId, approve ? "ReimbursementApproved" : "ReimbursementRejected", "Reimbursement", id, null, JsonSerializer.Serialize(new { approve, rejectReason }));
            return rows > 0;
        }

        public async Task<(bool Ok, string Message, Guid? ExpenseId)> SettleReimbursementAsync(
            Guid tenantId, Guid id, string settlementRef, Guid actorId, string? actorName)
        {
            using var conn = _db.GetConnection();
            await conn.OpenAsync();
            using var tran = conn.BeginTransaction();
            try
            {
                Guid catId;
                Guid? ayId;
                decimal amt;
                string reqName, clmNo, desc, clmType;
                using (var sel = conn.CreateCommand())
                {
                    sel.Transaction = tran;
                    sel.CommandText = "SELECT * FROM dbo.StaffReimbursements_SR WITH (UPDLOCK, ROWLOCK) WHERE SR_Id = @Id AND SR_TenantId = @T AND SR_Status = N'Approved';";
                    sel.Parameters.Add("@Id", SqlDbType.UniqueIdentifier).Value = id;
                    sel.Parameters.Add("@T", SqlDbType.UniqueIdentifier).Value = tenantId;
                    using var r = await sel.ExecuteReaderAsync();
                    if (!await r.ReadAsync()) { tran.Rollback(); return (false, "Claim not found or not in Approved state.", null); }
                    catId = (Guid)r["SR_ExpenseCategoryId"];
                    ayId = r["SR_AcademicYearId"] as Guid?;
                    amt = Convert.ToDecimal(r["SR_Amount"]);
                    reqName = r["SR_RequesterName"].ToString() ?? "Staff";
                    clmNo = r["SR_ClaimNumber"].ToString() ?? "CLM";
                    desc = r["SR_Description"].ToString() ?? string.Empty;
                    clmType = r["SR_ClaimType"].ToString() ?? "REIMBURSEMENT";
                }

                var expId = Guid.NewGuid();
                var expNo = await NextDocNumberInTranAsync(conn, tran, tenantId, "EXP");
                var branchId = await GetDefaultBranchIdAsync(conn, tran, tenantId);
                using (var insExp = conn.CreateCommand())
                {
                    insExp.Transaction = tran;
                    insExp.CommandText = @"
INSERT INTO dbo.Expenses_EXP
    (EXP_Id, EXP_TenantId, EXP_BranchId, EXP_ExpenseCategoryId, EXP_AcademicYearId, EXP_ExpenseNumber, EXP_ExpenseDate,
     EXP_Amount, EXP_TaxAmount, EXP_TotalAmount, EXP_Description, EXP_PaymentModeCode, EXP_PaymentReference,
     EXP_PayeeName, EXP_Status, EXP_SourceType, EXP_SourceId, EXP_CreatedBy)
VALUES
    (@ExpId, @T, @Branch, @Cat, @Ay, @ExpNo, CAST(SYSUTCDATETIME() AS DATE),
     @Amt, 0, @Amt, @Desc, N'Bank', @Ref, @Payee, N'Paid', N'REIMBURSEMENT', @SrcId, @Actor);";
                    insExp.Parameters.Add("@ExpId", SqlDbType.UniqueIdentifier).Value = expId;
                    insExp.Parameters.Add("@T", SqlDbType.UniqueIdentifier).Value = tenantId;
                    insExp.Parameters.Add("@Branch", SqlDbType.UniqueIdentifier).Value = branchId;
                    insExp.Parameters.Add("@Cat", SqlDbType.UniqueIdentifier).Value = catId;
                    insExp.Parameters.Add("@Ay", SqlDbType.UniqueIdentifier).Value = (object?)ayId ?? DBNull.Value;
                    insExp.Parameters.Add("@ExpNo", SqlDbType.NVarChar, 50).Value = expNo;
                    insExp.Parameters.Add("@Amt", SqlDbType.Decimal).Value = amt;
                    insExp.Parameters.Add("@Desc", SqlDbType.NVarChar, -1).Value = $"{clmType} Settlement {clmNo} - {reqName}: {desc}";
                    insExp.Parameters.Add("@Ref", SqlDbType.NVarChar, 150).Value = settlementRef;
                    insExp.Parameters.Add("@Payee", SqlDbType.NVarChar, 200).Value = reqName;
                    insExp.Parameters.Add("@SrcId", SqlDbType.UniqueIdentifier).Value = id;
                    insExp.Parameters.Add("@Actor", SqlDbType.UniqueIdentifier).Value = actorId;
                    await insExp.ExecuteNonQueryAsync();
                }

                using (var upd = conn.CreateCommand())
                {
                    upd.Transaction = tran;
                    upd.CommandText = "UPDATE dbo.StaffReimbursements_SR SET SR_Status=N'Settled', SR_SettledExpenseId=@ExpId, SR_SettlementRef=@Ref, SR_SettledAt=SYSUTCDATETIME() WHERE SR_Id=@Id AND SR_TenantId=@T;";
                    upd.Parameters.Add("@ExpId", SqlDbType.UniqueIdentifier).Value = expId;
                    upd.Parameters.Add("@Ref", SqlDbType.NVarChar, 120).Value = settlementRef;
                    upd.Parameters.Add("@Id", SqlDbType.UniqueIdentifier).Value = id;
                    upd.Parameters.Add("@T", SqlDbType.UniqueIdentifier).Value = tenantId;
                    await upd.ExecuteNonQueryAsync();
                }

                await InsertFinanceLedgerPairInTranAsync(conn, tran, tenantId, ayId, DateTime.UtcNow.Date,
                    "EXPENSE", "Staff Reimbursements", "BANK", "School Bank Account", amt, "Bank", settlementRef, "REIMBURSEMENT", id, $"Claim {clmNo} settled for {reqName}", actorId);

                tran.Commit();
                return (true, $"Claim {clmNo} settled via expense {expNo}.", expId);
            }
            catch { tran.Rollback(); throw; }
        }

        // ─── Dashboard & Financial Reports ──────────────────────────────────
        public async Task<OpsDashboardSummary> GetDashboardSummaryAsync(Guid tenantId, Guid? academicYearId = null)
        {
            var s = new OpsDashboardSummary();
            using var conn = _db.GetConnection();
            await conn.OpenAsync();

            using (var cmd = conn.CreateCommand())
            {
                cmd.CommandText = @"
SELECT
    ISNULL((SELECT SUM(CASE WHEN EXP_TotalAmount = 0 THEN EXP_Amount ELSE EXP_TotalAmount END)
            FROM dbo.Expenses_EXP WHERE EXP_TenantId = @T AND EXP_IsDeleted = 0 AND EXP_Status IN ('Approved','Paid','Reversed')
              AND YEAR(EXP_ExpenseDate) = YEAR(SYSUTCDATETIME()) AND MONTH(EXP_ExpenseDate) = MONTH(SYSUTCDATETIME())), 0) AS MonthSpend,
    ISNULL((SELECT SUM(BH_AllocatedAmount) FROM dbo.BudgetHeads_BH WHERE BH_TenantId = @T AND BH_IsActive = 1 AND (@AyId IS NULL OR BH_AcademicYearId = @AyId)), 0) AS TotalBudget,
    ISNULL((SELECT SUM(CASE WHEN EXP_TotalAmount = 0 THEN EXP_Amount ELSE EXP_TotalAmount END)
            FROM dbo.Expenses_EXP WHERE EXP_TenantId = @T AND EXP_IsDeleted = 0 AND EXP_Status NOT IN ('Rejected','Cancelled')
              AND (@AyId IS NULL OR EXP_AcademicYearId = @AyId OR EXP_AcademicYearId IS NULL)), 0) AS TotalSpend,
    (SELECT COUNT(1) FROM dbo.Expenses_EXP WHERE EXP_TenantId = @T AND EXP_IsDeleted = 0 AND EXP_Status = N'Submitted') AS PendExp,
    (SELECT COUNT(1) FROM dbo.InventoryRequisitions_IR WHERE IR_TenantId = @T AND IR_Status = N'Pending') AS PendReq,
    (SELECT COUNT(1) FROM dbo.PurchaseOrders_PO WHERE PO_TenantId = @T AND PO_Status IN (N'Issued', N'PartialReceived')) AS OpenPo,
    ISNULL((SELECT SUM(PCA_CurrentBalance) FROM dbo.PettyCashAccounts_PCA WHERE PCA_TenantId = @T AND PCA_IsActive = 1), 0) AS PettyBal,
    ISNULL((SELECT SUM(b.ISB_RemainingQty * b.ISB_UnitCost) FROM dbo.InventoryStockBatches_ISB b WHERE b.ISB_TenantId = @T AND b.ISB_RemainingQty > 0), 0) AS InvVal,
    ISNULL((SELECT SUM(PAY_Amount) FROM dbo.Payments_PAY WHERE PAY_TenantId = @T AND LOWER(PAY_Status) = 'completed'), 0) AS FeeInc;

SELECT TOP 5 ec.EC_Name, SUM(CASE WHEN e.EXP_TotalAmount = 0 THEN e.EXP_Amount ELSE e.EXP_TotalAmount END) AS Amt
FROM dbo.Expenses_EXP e
INNER JOIN dbo.ExpenseCategories_EC ec ON ec.EC_Id = e.EXP_ExpenseCategoryId
WHERE e.EXP_TenantId = @T AND e.EXP_IsDeleted = 0 AND e.EXP_Status IN ('Approved','Paid','Reversed')
GROUP BY ec.EC_Name
ORDER BY Amt DESC;

SELECT ii.II_Id, ii.II_Sku, ii.II_Name, ii.II_ReorderLevel, ISNULL(SUM(b.ISB_RemainingQty), 0) AS Qty, st.IS_Name
FROM dbo.InventoryItems_II ii
LEFT JOIN dbo.InventoryStockBatches_ISB b ON b.ISB_ItemId = ii.II_Id AND b.ISB_RemainingQty > 0
LEFT JOIN dbo.InventoryStores_IS st ON st.IS_Id = ii.II_DefaultStoreId
WHERE ii.II_TenantId = @T AND ii.II_IsActive = 1
GROUP BY ii.II_Id, ii.II_Sku, ii.II_Name, ii.II_ReorderLevel, st.IS_Name
HAVING ISNULL(SUM(b.ISB_RemainingQty), 0) <= ii.II_ReorderLevel;

SELECT ii.II_Name, st.IS_Name, b.ISB_BatchNo, b.ISB_ExpiryDate, b.ISB_RemainingQty
FROM dbo.InventoryStockBatches_ISB b
INNER JOIN dbo.InventoryItems_II ii ON ii.II_Id = b.ISB_ItemId
INNER JOIN dbo.InventoryStores_IS st ON st.IS_Id = b.ISB_StoreId
WHERE b.ISB_TenantId = @T AND b.ISB_RemainingQty > 0 AND b.ISB_ExpiryDate IS NOT NULL
  AND b.ISB_ExpiryDate <= DATEADD(DAY, 60, CAST(SYSUTCDATETIME() AS DATE))
ORDER BY b.ISB_ExpiryDate ASC;";
                cmd.Parameters.Add("@T", SqlDbType.UniqueIdentifier).Value = tenantId;
                cmd.Parameters.Add("@AyId", SqlDbType.UniqueIdentifier).Value = (object?)academicYearId ?? DBNull.Value;

                using var r = await cmd.ExecuteReaderAsync();
                if (await r.ReadAsync())
                {
                    s.MonthExpenseTotal = Convert.ToDecimal(r["MonthSpend"]);
                    s.SessionBudgetAllocated = Convert.ToDecimal(r["TotalBudget"]);
                    s.SessionBudgetUsed = Convert.ToDecimal(r["TotalSpend"]);
                    s.PendingExpenseApprovals = Convert.ToInt32(r["PendExp"]);
                    s.PendingRequisitions = Convert.ToInt32(r["PendReq"]);
                    s.OpenPoCount = Convert.ToInt32(r["OpenPo"]);
                    s.PettyCashTotalBalance = Convert.ToDecimal(r["PettyBal"]);
                    s.TotalInventoryValuation = Convert.ToDecimal(r["InvVal"]);
                    s.SessionFeeIncome = Convert.ToDecimal(r["FeeInc"]);
                    s.SessionTotalExpenses = s.SessionBudgetUsed;
                }
                if (await r.NextResultAsync())
                {
                    while (await r.ReadAsync())
                        s.TopSpendCategories.Add((r["EC_Name"].ToString() ?? "-", Convert.ToDecimal(r["Amt"])));
                }
                if (await r.NextResultAsync())
                {
                    while (await r.ReadAsync())
                    {
                        s.LowStockItems.Add(new InventoryItem
                        {
                            II_Id = (Guid)r["II_Id"],
                            II_Sku = r["II_Sku"].ToString() ?? string.Empty,
                            II_Name = r["II_Name"].ToString() ?? string.Empty,
                            II_ReorderLevel = Convert.ToDecimal(r["II_ReorderLevel"]),
                            CurrentStock = Convert.ToDecimal(r["Qty"]),
                            StoreName = r["IS_Name"] as string
                        });
                    }
                    s.LowStockCount = s.LowStockItems.Count;
                }
                if (await r.NextResultAsync())
                {
                    while (await r.ReadAsync())
                        s.ExpiringBatches.Add((r["II_Name"].ToString()!, r["IS_Name"].ToString()!, r["ISB_BatchNo"].ToString()!, Convert.ToDateTime(r["ISB_ExpiryDate"]), Convert.ToDecimal(r["ISB_RemainingQty"])));
                    s.ExpiringSoonCount = s.ExpiringBatches.Count;
                }
            }

            return s;
        }

        public async Task<OpsReportBundle> GetReportBundleAsync(Guid tenantId, DateTime fromDate, DateTime toDate, Guid? academicYearId = null)
        {
            var b = new OpsReportBundle
            {
                FromDate = fromDate.Date,
                ToDate = toDate.Date,
                AcademicYearId = academicYearId
            };

            b.Expenses = await GetExpensesAsync(tenantId, null, null, null, null, fromDate, toDate, null);
            b.TotalExpensesPaid = b.Expenses.Where(x => x.EXP_Status == "Paid" || x.EXP_Status == "Approved" || x.EXP_Status == "Reversed").Sum(x => x.EXP_TotalAmount);
            b.BudgetActuals = await GetBudgetsAsync(tenantId, academicYearId);
            b.VendorLedger = await GetVendorsAsync(tenantId, false);
            var invDal = new InventoryOpsDAL(_db);
            b.StockValuation = await invDal.GetItemsWithStockAsync(tenantId);
            b.Assets = await invDal.GetFixedAssetsAsync(tenantId);

            // Build Monthly Trend from Expenses & Collections
            var trendMap = new SortedDictionary<string, (decimal Inc, decimal Exp)>();
            foreach (var e in b.Expenses.Where(x => x.EXP_Status == "Paid" || x.EXP_Status == "Approved" || x.EXP_Status == "Reversed"))
            {
                var k = e.EXP_ExpenseDate.ToString("yyyy-MM");
                trendMap.TryGetValue(k, out var cur);
                trendMap[k] = (cur.Inc, cur.Exp + e.EXP_TotalAmount);
            }

            using var conn = _db.GetConnection();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = @"
SELECT ISNULL(SUM(PAY_Amount), 0) AS FeeInc
FROM dbo.Payments_PAY
WHERE PAY_TenantId = @T AND LOWER(PAY_Status) = 'completed'
  AND CAST(PAY_PaymentDate AS DATE) BETWEEN @From AND @To;

SELECT ISNULL(SUM(SIS_TotalAmount), 0) AS CounterSales
FROM dbo.SaleableItemSales_SIS
WHERE SIS_TenantId = @T AND SIS_PaymentStatus <> 'Returned'
  AND SIS_SaleDate BETWEEN @From AND @To;

SELECT FL_EntryDate, FL_AccountName, FL_PaymentMode, FL_DebitAmount, FL_CreditAmount, FL_Description
FROM dbo.FinanceLedger_FL
WHERE FL_TenantId = @T AND FL_EntryDate BETWEEN @From AND @To
ORDER BY FL_EntryDate DESC, FL_CreatedAt DESC;

SELECT FORMAT(CAST(PAY_PaymentDate AS DATE), 'yyyy-MM') AS MKey, SUM(PAY_Amount) AS Inc
FROM dbo.Payments_PAY
WHERE PAY_TenantId = @T AND LOWER(PAY_Status) = 'completed'
  AND CAST(PAY_PaymentDate AS DATE) BETWEEN @From AND @To
GROUP BY FORMAT(CAST(PAY_PaymentDate AS DATE), 'yyyy-MM');";
            cmd.Parameters.Add("@T", SqlDbType.UniqueIdentifier).Value = tenantId;
            cmd.Parameters.Add("@From", SqlDbType.Date).Value = fromDate.Date;
            cmd.Parameters.Add("@To", SqlDbType.Date).Value = toDate.Date;

            await conn.OpenAsync();
            using var r = await cmd.ExecuteReaderAsync();
            if (await r.ReadAsync()) b.TotalFeeCollections = Convert.ToDecimal(r["FeeInc"]);
            if (await r.NextResultAsync() && await r.ReadAsync()) b.TotalCounterSales = Convert.ToDecimal(r["CounterSales"]);
            if (await r.NextResultAsync())
            {
                while (await r.ReadAsync())
                    b.CashBankBook.Add((Convert.ToDateTime(r["FL_EntryDate"]), r["FL_AccountName"].ToString() ?? "-", r["FL_PaymentMode"] as string ?? "-", Convert.ToDecimal(r["FL_DebitAmount"]), Convert.ToDecimal(r["FL_CreditAmount"]), r["FL_Description"] as string ?? "-"));
            }
            if (await r.NextResultAsync())
            {
                while (await r.ReadAsync())
                {
                    var mk = r["MKey"].ToString() ?? string.Empty;
                    trendMap.TryGetValue(mk, out var cur);
                    trendMap[mk] = (cur.Inc + Convert.ToDecimal(r["Inc"]), cur.Exp);
                }
            }
            foreach (var kv in trendMap)
                b.MonthlyTrend.Add((kv.Key, kv.Value.Inc, kv.Value.Exp));

            return b;
        }

        // ─── Shared Helpers ─────────────────────────────────────────────────
        internal static async Task<string> NextDocNumberInTranAsync(SqlConnection conn, SqlTransaction tran, Guid tenantId, string prefix)
        {
            using var cmd = new SqlCommand("dbo.USP_NextDocumentNumber", conn, tran) { CommandType = CommandType.StoredProcedure };
            cmd.Parameters.Add("@TenantId", SqlDbType.UniqueIdentifier).Value = tenantId;
            cmd.Parameters.Add("@Prefix", SqlDbType.NVarChar, 20).Value = prefix;
            cmd.Parameters.Add("@Year", SqlDbType.Int).Value = DateTime.UtcNow.Year;
            cmd.Parameters.Add("@PadLength", SqlDbType.Int).Value = 5;
            cmd.Parameters.Add("@UseShortYear", SqlDbType.Bit).Value = false;
            var outParam = new SqlParameter("@NextNumber", SqlDbType.NVarChar, 60) { Direction = ParameterDirection.Output };
            cmd.Parameters.Add(outParam);
            await cmd.ExecuteNonQueryAsync();
            return outParam.Value?.ToString() ?? $"{prefix}-{DateTime.UtcNow:yyyy}-{Guid.NewGuid().ToString("N")[..5].ToUpperInvariant()}";
        }

        internal static async Task<Guid> GetDefaultBranchIdAsync(SqlConnection conn, SqlTransaction? tran, Guid tenantId)
        {
            using var cmd = conn.CreateCommand();
            if (tran != null) cmd.Transaction = tran;
            cmd.CommandText = "SELECT TOP 1 B_Id FROM dbo.Branches_B WHERE B_TenantId = @T ORDER BY CASE WHEN B_Status='active' THEN 0 ELSE 1 END;";
            cmd.Parameters.Add("@T", SqlDbType.UniqueIdentifier).Value = tenantId;
            var res = await cmd.ExecuteScalarAsync();
            return res != null && res != DBNull.Value ? (Guid)res : Guid.Empty;
        }

        internal static async Task<Guid> GetDefaultAcademicYearIdAsync(SqlConnection conn, SqlTransaction? tran, Guid tenantId)
        {
            using var cmd = conn.CreateCommand();
            if (tran != null) cmd.Transaction = tran;
            cmd.CommandText = "SELECT TOP 1 AY_Id FROM dbo.AcademicYears_AY WHERE AY_TenantId = @T AND AY_IsActive = 1 ORDER BY AY_IsCurrent DESC, AY_StartDate DESC;";
            cmd.Parameters.Add("@T", SqlDbType.UniqueIdentifier).Value = tenantId;
            var res = await cmd.ExecuteScalarAsync();
            return res != null && res != DBNull.Value ? (Guid)res : Guid.Empty;
        }

        internal static async Task InsertFinanceLedgerPairInTranAsync(
            SqlConnection conn, SqlTransaction tran, Guid tenantId, Guid? ayId, DateTime entryDate,
            string debitAcctType, string debitAcctName, string creditAcctType, string creditAcctName,
            decimal amount, string? paymentMode, string? refNo, string sourceType, Guid sourceId, string description, Guid? userId)
        {
            if (amount <= 0) return;
            using var cmd = conn.CreateCommand();
            cmd.Transaction = tran;
            cmd.CommandText = @"
INSERT INTO dbo.FinanceLedger_FL (FL_Id, FL_TenantId, FL_EntryDate, FL_AcademicYearId, FL_AccountType, FL_AccountName, FL_DebitAmount, FL_CreditAmount, FL_PaymentMode, FL_ReferenceNo, FL_SourceType, FL_SourceId, FL_Description, FL_CreatedBy)
VALUES
    (NEWID(), @T, @Dt, @Ay, @DrTyp, @DrName, @Amt, 0, @Mode, @Ref, @SrcTyp, @SrcId, @Desc, @By),
    (NEWID(), @T, @Dt, @Ay, @CrTyp, @CrName, 0, @Amt, @Mode, @Ref, @SrcTyp, @SrcId, @Desc, @By);";
            cmd.Parameters.Add("@T", SqlDbType.UniqueIdentifier).Value = tenantId;
            cmd.Parameters.Add("@Dt", SqlDbType.Date).Value = entryDate.Date;
            cmd.Parameters.Add("@Ay", SqlDbType.UniqueIdentifier).Value = (object?)ayId ?? DBNull.Value;
            cmd.Parameters.Add("@DrTyp", SqlDbType.NVarChar, 30).Value = debitAcctType;
            cmd.Parameters.Add("@DrName", SqlDbType.NVarChar, 150).Value = debitAcctName;
            cmd.Parameters.Add("@CrTyp", SqlDbType.NVarChar, 30).Value = creditAcctType;
            cmd.Parameters.Add("@CrName", SqlDbType.NVarChar, 150).Value = creditAcctName;
            cmd.Parameters.Add("@Amt", SqlDbType.Decimal).Value = amount;
            cmd.Parameters.Add("@Mode", SqlDbType.NVarChar, 30).Value = (object?)paymentMode ?? DBNull.Value;
            cmd.Parameters.Add("@Ref", SqlDbType.NVarChar, 100).Value = (object?)refNo ?? DBNull.Value;
            cmd.Parameters.Add("@SrcTyp", SqlDbType.NVarChar, 40).Value = sourceType;
            cmd.Parameters.Add("@SrcId", SqlDbType.UniqueIdentifier).Value = sourceId;
            cmd.Parameters.Add("@Desc", SqlDbType.NVarChar, 500).Value = description;
            cmd.Parameters.Add("@By", SqlDbType.UniqueIdentifier).Value = (object?)userId ?? DBNull.Value;
            await cmd.ExecuteNonQueryAsync();
        }

        internal static async Task InsertAuditAsync(
            SqlConnection conn, SqlTransaction? tran, Guid tenantId, Guid? userId,
            string action, string entityType, Guid entityId, string? oldJson, string? newJson)
        {
            using var cmd = conn.CreateCommand();
            if (tran != null) cmd.Transaction = tran;
            cmd.CommandText = @"
INSERT INTO dbo.AuditLogs_AL (AL_Id, AL_TenantId, AL_UserId, AL_Action, AL_EntityType, AL_EntityId, AL_OldValues, AL_NewValues, AL_CreatedAt)
VALUES (NEWID(), @T, @U, @Act, @ET, @EId, @Old, @New, SYSUTCDATETIME());";
            cmd.Parameters.Add("@T", SqlDbType.UniqueIdentifier).Value = tenantId;
            cmd.Parameters.Add("@U", SqlDbType.UniqueIdentifier).Value = userId.HasValue && userId.Value != Guid.Empty ? userId.Value : DBNull.Value;
            cmd.Parameters.Add("@Act", SqlDbType.NVarChar, 50).Value = action;
            cmd.Parameters.Add("@ET", SqlDbType.NVarChar, 100).Value = entityType;
            cmd.Parameters.Add("@EId", SqlDbType.UniqueIdentifier).Value = entityId;
            cmd.Parameters.Add("@Old", SqlDbType.NVarChar, -1).Value = (object?)oldJson ?? DBNull.Value;
            cmd.Parameters.Add("@New", SqlDbType.NVarChar, -1).Value = (object?)newJson ?? DBNull.Value;
            await cmd.ExecuteNonQueryAsync();
        }

        private static ExpenseRecordDto MapExpenseRow(SqlDataReader r) => new()
        {
            EXP_Id = (Guid)r["EXP_Id"],
            EXP_ExpenseNumber = r["EXP_ExpenseNumber"].ToString() ?? string.Empty,
            EXP_ExpenseDate = Convert.ToDateTime(r["EXP_ExpenseDate"]),
            CategoryName = r["CatName"].ToString() ?? "-",
            SubCategoryName = r["SubCatName"] as string,
            DepartmentName = r["DeptName"] as string,
            VendorName = r["VendorName"] as string,
            PayeeName = r["EXP_PayeeName"] as string,
            BillNumber = r["EXP_BillNumber"] as string,
            EXP_Amount = Convert.ToDecimal(r["EXP_Amount"]),
            EXP_TaxAmount = Convert.ToDecimal(r["EXP_TaxAmount"]),
            EXP_TotalAmount = Convert.ToDecimal(r["TotalAmt"]),
            EXP_Status = r["EXP_Status"].ToString() ?? "Paid",
            EXP_PaymentModeCode = r["EXP_PaymentModeCode"] as string,
            EXP_PaymentReference = r["EXP_PaymentReference"] as string,
            EXP_Description = r["EXP_Description"] as string,
            EXP_RejectionReason = r["EXP_RejectionReason"] as string,
            EXP_CreatedBy = (Guid)r["EXP_CreatedBy"],
            EXP_IsReversal = Convert.ToBoolean(r["EXP_IsReversal"]),
            EXP_BudgetOverrideUsed = Convert.ToBoolean(r["EXP_BudgetOverrideUsed"]),
            EXP_SourceType = r["EXP_SourceType"] as string,
            EXP_CreatedAt = Convert.ToDateTime(r["EXP_CreatedAt"]),
            AttachmentCount = Convert.ToInt32(r["AttCount"])
        };
    }
}
