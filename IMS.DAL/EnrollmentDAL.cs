using System;
using System.Collections.Generic;
using System.Data;
using System.Data.SqlClient;
using System.Threading.Tasks;
using IMS.DAL.Common;
using IMS.DAL.Interfaces;
using IMS.Models.Entities;
using IMS.Models.ViewModels;
using IMS.Helpers.Constants;

namespace IMS.DAL.Repositories
{
    public class EnrollmentDAL : IEnrollmentDAL
    {
        private readonly DBHelper _dbHelper;
        public EnrollmentDAL(DBHelper dbHelper) { _dbHelper = dbHelper; }

        public async Task<Enrollment?> GetByIdAsync(Guid id, Guid tenantId)
        {
            using var conn = _dbHelper.GetConnection();
            using var cmd = _dbHelper.CreateCommand("USP_Enrollments_E", conn);
            cmd.Parameters.Add("@Action", SqlDbType.NVarChar, 20).Value = "GetById";
            cmd.Parameters.Add("@E_Id", SqlDbType.UniqueIdentifier).Value = id;
            cmd.Parameters.Add("@E_TenantId", SqlDbType.UniqueIdentifier).Value = tenantId;
            await conn.OpenAsync();
            using var reader = await cmd.ExecuteReaderAsync();
            return await reader.ReadAsync() ? Map(reader) : null;
        }

        public async Task<(List<Enrollment> Items, int TotalCount)> GetPagedAsync(Guid tenantId, string? searchTerm,
            Guid? academicYearId, Guid? courseId, Guid? batchId, string? status, int page, int pageSize,
            Guid? branchId = null, Guid? classId = null, Guid? sectionId = null)
        {
            using var conn = _dbHelper.GetConnection();
            using var cmd = _dbHelper.CreateCommand("USP_Enrollments_E", conn);
            cmd.Parameters.Add("@Action", SqlDbType.NVarChar, 20).Value = "GetPaged";
            cmd.Parameters.Add("@E_TenantId", SqlDbType.UniqueIdentifier).Value = tenantId;
            cmd.Parameters.Add("@SearchTerm", SqlDbType.NVarChar, 255).Value = (object?)searchTerm ?? DBNull.Value;
            cmd.Parameters.Add("@AcademicYearId", SqlDbType.UniqueIdentifier).Value = (object?)academicYearId ?? DBNull.Value;
            cmd.Parameters.Add("@BranchId", SqlDbType.UniqueIdentifier).Value = (object?)branchId ?? DBNull.Value;
            cmd.Parameters.Add("@ClassId", SqlDbType.UniqueIdentifier).Value = (object?)classId ?? DBNull.Value;
            cmd.Parameters.Add("@SectionId", SqlDbType.UniqueIdentifier).Value = (object?)sectionId ?? DBNull.Value;
            cmd.Parameters.Add("@CourseId", SqlDbType.UniqueIdentifier).Value = (object?)courseId ?? DBNull.Value;
            cmd.Parameters.Add("@BatchId", SqlDbType.UniqueIdentifier).Value = (object?)batchId ?? DBNull.Value;
            cmd.Parameters.Add("@Status", SqlDbType.NVarChar, 20).Value = (object?)status ?? DBNull.Value;
            cmd.Parameters.Add("@PageNumber", SqlDbType.Int).Value = page;
            cmd.Parameters.Add("@PageSize", SqlDbType.Int).Value = pageSize;

            await conn.OpenAsync();
            using var reader = await cmd.ExecuteReaderAsync();
            int totalCount = 0;
            if (await reader.ReadAsync()) totalCount = reader.GetInt32(reader.GetOrdinal("TotalCount"));
            var items = new List<Enrollment>();
            await reader.NextResultAsync();
            while (await reader.ReadAsync()) items.Add(Map(reader));
            return (items, totalCount);
        }

        public async Task<bool> IsDuplicateAsync(Guid tenantId, Guid studentId, Guid academicYearId, Guid? classId, Guid? batchId, Guid? courseId, Guid? excludeId)
        {
            using var conn = _dbHelper.GetConnection();
            using var cmd = _dbHelper.CreateCommand("USP_Enrollments_E", conn);
            cmd.Parameters.Add("@Action", SqlDbType.NVarChar, 20).Value = "IsDuplicate";
            cmd.Parameters.Add("@E_TenantId", SqlDbType.UniqueIdentifier).Value = tenantId;
            cmd.Parameters.Add("@E_StudentId", SqlDbType.UniqueIdentifier).Value = studentId;
            cmd.Parameters.Add("@E_AcademicYearId", SqlDbType.UniqueIdentifier).Value = academicYearId;
            cmd.Parameters.Add("@E_ClassId", SqlDbType.UniqueIdentifier).Value = (object?)classId ?? DBNull.Value;
            cmd.Parameters.Add("@E_BatchId", SqlDbType.UniqueIdentifier).Value = (object?)batchId ?? DBNull.Value;
            cmd.Parameters.Add("@E_CourseId", SqlDbType.UniqueIdentifier).Value = (object?)courseId ?? DBNull.Value;
            cmd.Parameters.Add("@ExcludeId", SqlDbType.UniqueIdentifier).Value = (object?)excludeId ?? DBNull.Value;
            await conn.OpenAsync();
            var scalar = await cmd.ExecuteScalarAsync();
            return scalar != null && Convert.ToInt32(scalar) == 1;
        }

        public async Task<Guid> CreateAsync(Enrollment e)
        {
            using var conn = _dbHelper.GetConnection();
            using var cmd = _dbHelper.CreateCommand("USP_Enrollments_E", conn);
            cmd.Parameters.Add("@Action", SqlDbType.NVarChar, 20).Value = "Insert";
            AddParams(cmd, e);
            await conn.OpenAsync();
            var result = await cmd.ExecuteScalarAsync();
            return Guid.TryParse(result?.ToString(), out var id) ? id : e.E_Id;
        }

        public async Task<bool> UpdateAsync(Enrollment e)
        {
            using var conn = _dbHelper.GetConnection();
            using var cmd = _dbHelper.CreateCommand("USP_Enrollments_E", conn);
            cmd.Parameters.Add("@Action", SqlDbType.NVarChar, 20).Value = "Update";
            AddParams(cmd, e);
            await conn.OpenAsync();
            var result = await cmd.ExecuteScalarAsync();
            return result != null && Convert.ToInt32(result) > 0;
        }

        public async Task<bool> DeleteAsync(Guid id, Guid tenantId)
        {
            using var conn = _dbHelper.GetConnection();
            using var cmd = _dbHelper.CreateCommand("USP_Enrollments_E", conn);
            cmd.Parameters.Add("@Action", SqlDbType.NVarChar, 20).Value = "Delete";
            cmd.Parameters.Add("@E_Id", SqlDbType.UniqueIdentifier).Value = id;
            cmd.Parameters.Add("@E_TenantId", SqlDbType.UniqueIdentifier).Value = tenantId;
            await conn.OpenAsync();
            var result = await cmd.ExecuteScalarAsync();
            return result != null && Convert.ToInt32(result) > 0;
        }

        public async Task<BatchCapacityInfo?> GetBatchCapacityAsync(Guid batchId, Guid tenantId)
        {
            using var conn = _dbHelper.GetConnection();
            using var cmd = new SqlCommand(@"
SELECT bt.BT_Id, bt.BT_Name, bt.BT_Capacity,
       (SELECT COUNT(1) FROM dbo.BatchStudents_BS bs WHERE bs.BS_BatchId = bt.BT_Id AND bs.BS_LeftAt IS NULL) AS EnrolledCount
FROM dbo.Batches_BT bt
WHERE bt.BT_Id = @BatchId AND (bt.BT_TenantId = @TenantId OR @TenantId = '11111111-1111-1111-1111-111111111111');", conn);
            cmd.Parameters.Add("@BatchId", SqlDbType.UniqueIdentifier).Value = batchId;
            cmd.Parameters.Add("@TenantId", SqlDbType.UniqueIdentifier).Value = tenantId;
            await conn.OpenAsync();
            using var r = await cmd.ExecuteReaderAsync();
            if (!await r.ReadAsync()) return null;
            return new BatchCapacityInfo
            {
                BatchId = r.GetGuid(0),
                BatchName = r.GetString(1),
                Capacity = r.IsDBNull(2) ? null : r.GetInt32(2),
                EnrolledCount = r.GetInt32(3)
            };
        }

        public async Task<(bool Success, string Message)> WithdrawAsync(Guid enrollmentId, Guid tenantId, string reason, Guid performedBy)
        {
            using var conn = _dbHelper.GetConnection();
            await conn.OpenAsync();
            using var tran = conn.BeginTransaction();
            try
            {
                Guid studentId = Guid.Empty;
                Guid? batchId = null;

                using (var q = conn.CreateCommand())
                {
                    q.Transaction = tran;
                    q.CommandText = "SELECT E_StudentId, E_BatchId FROM dbo.Enrollments_E WHERE E_Id = @Id AND E_TenantId = @TenantId;";
                    q.Parameters.Add("@Id", SqlDbType.UniqueIdentifier).Value = enrollmentId;
                    q.Parameters.Add("@TenantId", SqlDbType.UniqueIdentifier).Value = tenantId;
                    using var r = await q.ExecuteReaderAsync();
                    if (!await r.ReadAsync()) return (false, "Enrollment not found.");
                    studentId = r.GetGuid(0);
                    batchId = r.IsDBNull(1) ? null : r.GetGuid(1);
                }

                using (var upE = conn.CreateCommand())
                {
                    upE.Transaction = tran;
                    upE.CommandText = @"
UPDATE dbo.Enrollments_E
SET E_Status = 'Withdrawn',
    E_CompletionDate = CAST(SYSUTCDATETIME() AS DATE),
    E_Remarks = ISNULL(E_Remarks + ' | ', '') + 'Withdrawn: ' + @Reason,
    E_UpdatedAt = SYSUTCDATETIME()
WHERE E_Id = @Id AND E_TenantId = @TenantId;";
                    upE.Parameters.Add("@Id", SqlDbType.UniqueIdentifier).Value = enrollmentId;
                    upE.Parameters.Add("@TenantId", SqlDbType.UniqueIdentifier).Value = tenantId;
                    upE.Parameters.Add("@Reason", SqlDbType.NVarChar, 500).Value = reason ?? "Withdrawn";
                    await upE.ExecuteNonQueryAsync();
                }

                if (batchId.HasValue)
                {
                    using var rel = conn.CreateCommand();
                    rel.Transaction = tran;
                    rel.CommandText = "UPDATE dbo.BatchStudents_BS SET BS_LeftAt = CAST(SYSUTCDATETIME() AS DATE) WHERE BS_StudentId = @Sid AND BS_BatchId = @Bid AND BS_LeftAt IS NULL;";
                    rel.Parameters.Add("@Sid", SqlDbType.UniqueIdentifier).Value = studentId;
                    rel.Parameters.Add("@Bid", SqlDbType.UniqueIdentifier).Value = batchId.Value;
                    await rel.ExecuteNonQueryAsync();
                }

                using (var logCmd = conn.CreateCommand())
                {
                    logCmd.Transaction = tran;
                    logCmd.CommandText = @"
INSERT INTO dbo.AuditLogs_AL (AL_Id, AL_TenantId, AL_UserId, AL_Action, AL_EntityType, AL_EntityId, AL_NewValues, AL_CreatedAt)
VALUES (NEWID(), @TenantId, @UserId, 'ENROLLMENT_WITHDRAWN', 'Enrollment', @EntityId, @Notes, SYSUTCDATETIME());";
                    logCmd.Parameters.Add("@TenantId", SqlDbType.UniqueIdentifier).Value = tenantId;
                    logCmd.Parameters.Add("@UserId", SqlDbType.UniqueIdentifier).Value = performedBy != Guid.Empty ? performedBy : DBNull.Value;
                    logCmd.Parameters.Add("@EntityId", SqlDbType.UniqueIdentifier).Value = enrollmentId;
                    logCmd.Parameters.Add("@Notes", SqlDbType.NVarChar, -1).Value = reason ?? "Withdrawn";
                    await logCmd.ExecuteNonQueryAsync();
                }

                await tran.CommitAsync();
                return (true, "Enrollment withdrawn and batch seat released successfully.");
            }
            catch (Exception ex)
            {
                try { await tran.RollbackAsync(); } catch { }
                return (false, ex.Message);
            }
        }

        public async Task<Guid?> AssignFeeInvoiceForEnrollmentAsync(
            Guid tenantId, Guid studentId, Guid feeStructureId, AdmissionFeeBreakdownResult breakdown, DateTime invoiceDate, string? notes)
        {
            using var conn = _dbHelper.GetConnection();
            await conn.OpenAsync();
            using var tran = conn.BeginTransaction();
            try
            {
                using (var sfaCmd = conn.CreateCommand())
                {
                    sfaCmd.Transaction = tran;
                    sfaCmd.CommandText = @"
INSERT INTO dbo.StudentFeeAssignments_SFA (
    SFA_Id, SFA_StudentId, SFA_FeeStructureId,
    SFA_AssignedAmount, SFA_DiscountAmount, SFA_FinalAmount,
    SFA_AssignedDate, SFA_Status, SFA_CreatedAt, SFA_UpdatedAt
)
VALUES (
    @Id, @StudentId, @FSId, @Gross, @Disc, @Final, @Dt, @Status, SYSUTCDATETIME(), SYSUTCDATETIME()
);";
                    sfaCmd.Parameters.Add("@Id", SqlDbType.UniqueIdentifier).Value = Guid.NewGuid();
                    sfaCmd.Parameters.Add("@StudentId", SqlDbType.UniqueIdentifier).Value = studentId;
                    sfaCmd.Parameters.Add("@FSId", SqlDbType.UniqueIdentifier).Value = feeStructureId;
                    sfaCmd.Parameters.Add("@Gross", SqlDbType.Decimal).Value = breakdown.GrossAmount;
                    sfaCmd.Parameters.Add("@Disc", SqlDbType.Decimal).Value = breakdown.DiscountAmount;
                    sfaCmd.Parameters.Add("@Final", SqlDbType.Decimal).Value = breakdown.NetTotalAmount;
                    sfaCmd.Parameters.Add("@Dt", SqlDbType.Date).Value = invoiceDate.Date;
                    sfaCmd.Parameters.Add("@Status", SqlDbType.NVarChar, 20).Value = breakdown.NetTotalAmount <= 0m ? "waived" : "active";
                    await sfaCmd.ExecuteNonQueryAsync();
                }

                using var numCmd = _dbHelper.CreateCommand("USP_NextDocumentNumber", conn);
                numCmd.Transaction = tran;
                numCmd.Parameters.Add("@TenantId", SqlDbType.UniqueIdentifier).Value = tenantId;
                numCmd.Parameters.Add("@Prefix", SqlDbType.NVarChar, 20).Value = "INV";
                numCmd.Parameters.Add("@PadLength", SqlDbType.Int).Value = 4;
                numCmd.Parameters.Add("@UseShortYear", SqlDbType.Bit).Value = false;
                var outInv = new SqlParameter("@NextNumber", SqlDbType.NVarChar, 60) { Direction = ParameterDirection.Output };
                numCmd.Parameters.Add(outInv);
                await numCmd.ExecuteNonQueryAsync();
                var invoiceNo = outInv.Value?.ToString() ?? $"INV-{DateTime.UtcNow:yyyy}-0001";

                var invoiceId = Guid.NewGuid();
                using (var invCmd = conn.CreateCommand())
                {
                    invCmd.Transaction = tran;
                    invCmd.CommandText = @"
INSERT INTO dbo.FeeInvoices_FI (
    FI_Id, FI_TenantId, FI_StudentId, FI_InvoiceNumber,
    FI_InvoiceDate, FI_DueDate, FI_Subtotal, FI_DiscountAmount,
    FI_TaxAmount, FI_TotalAmount, FI_PaidAmount, FI_BalanceAmount,
    FI_Status, FI_Notes, FI_InvoiceType, FI_BillingPeriod,
    FI_CreatedAt, FI_UpdatedAt
)
VALUES (
    @Id, @TenantId, @StudentId, @InvNo,
    @InvDate, @DueDate, @Subtotal, @Disc,
    @Tax, @Total, 0, @Total,
    @Status, @Notes, 'enrollment', @Period,
    SYSUTCDATETIME(), SYSUTCDATETIME()
);";
                    invCmd.Parameters.Add("@Id", SqlDbType.UniqueIdentifier).Value = invoiceId;
                    invCmd.Parameters.Add("@TenantId", SqlDbType.UniqueIdentifier).Value = tenantId;
                    invCmd.Parameters.Add("@StudentId", SqlDbType.UniqueIdentifier).Value = studentId;
                    invCmd.Parameters.Add("@InvNo", SqlDbType.NVarChar, 50).Value = invoiceNo;
                    invCmd.Parameters.Add("@InvDate", SqlDbType.Date).Value = invoiceDate.Date;
                    invCmd.Parameters.Add("@DueDate", SqlDbType.Date).Value = invoiceDate.Date.AddDays(30);
                    invCmd.Parameters.Add("@Subtotal", SqlDbType.Decimal).Value = breakdown.GrossAmount + breakdown.LateFeeAmount;
                    invCmd.Parameters.Add("@Disc", SqlDbType.Decimal).Value = breakdown.DiscountAmount;
                    invCmd.Parameters.Add("@Tax", SqlDbType.Decimal).Value = breakdown.TaxAmount;
                    invCmd.Parameters.Add("@Total", SqlDbType.Decimal).Value = breakdown.NetTotalAmount;
                    invCmd.Parameters.Add("@Status", SqlDbType.NVarChar, 20).Value = breakdown.NetTotalAmount <= 0m ? "paid" : "pending";
                    invCmd.Parameters.Add("@Notes", SqlDbType.NVarChar, -1).Value = (object?)notes ?? $"Enrollment Fee ({breakdown.FeeStructureName})";
                    invCmd.Parameters.Add("@Period", SqlDbType.NVarChar, 50).Value = invoiceDate.Year.ToString();
                    await invCmd.ExecuteNonQueryAsync();
                }

                foreach (var line in breakdown.Lines)
                {
                    using var fiiCmd = conn.CreateCommand();
                    fiiCmd.Transaction = tran;
                    fiiCmd.CommandText = @"
INSERT INTO dbo.FeeInvoiceItems_FII (
    FII_Id, FII_InvoiceId, FII_FeeCategoryId, FII_Description,
    FII_Quantity, FII_UnitAmount, FII_DiscountAmount, FII_TaxAmount, FII_TotalAmount
)
VALUES (@Id, @InvId, @CatId, @Desc, 1, @Unit, @Disc, @Tax, @Total);";
                    fiiCmd.Parameters.Add("@Id", SqlDbType.UniqueIdentifier).Value = Guid.NewGuid();
                    fiiCmd.Parameters.Add("@InvId", SqlDbType.UniqueIdentifier).Value = invoiceId;
                    fiiCmd.Parameters.Add("@CatId", SqlDbType.UniqueIdentifier).Value = line.FeeCategoryId;
                    fiiCmd.Parameters.Add("@Desc", SqlDbType.NVarChar, 255).Value = line.FeeHeadName;
                    fiiCmd.Parameters.Add("@Unit", SqlDbType.Decimal).Value = line.GrossAmount;
                    fiiCmd.Parameters.Add("@Disc", SqlDbType.Decimal).Value = line.DiscountAmount;
                    fiiCmd.Parameters.Add("@Tax", SqlDbType.Decimal).Value = line.TaxAmount;
                    fiiCmd.Parameters.Add("@Total", SqlDbType.Decimal).Value = line.NetAmount;
                    await fiiCmd.ExecuteNonQueryAsync();
                }

                await tran.CommitAsync();
                return invoiceId;
            }
            catch
            {
                try { await tran.RollbackAsync(); } catch { }
                return null;
            }
        }

        private void AddParams(SqlCommand cmd, Enrollment e)
        {
            cmd.Parameters.Add("@E_Id", SqlDbType.UniqueIdentifier).Value = e.E_Id;
            cmd.Parameters.Add("@E_TenantId", SqlDbType.UniqueIdentifier).Value = e.E_TenantId;
            cmd.Parameters.Add("@E_BranchId", SqlDbType.UniqueIdentifier).Value = (object?)e.E_BranchId ?? DBNull.Value;
            cmd.Parameters.Add("@E_StudentId", SqlDbType.UniqueIdentifier).Value = e.E_StudentId;
            cmd.Parameters.Add("@E_AcademicYearId", SqlDbType.UniqueIdentifier).Value = e.E_AcademicYearId;
            cmd.Parameters.Add("@E_ClassId", SqlDbType.UniqueIdentifier).Value = (object?)e.E_ClassId ?? DBNull.Value;
            cmd.Parameters.Add("@E_SectionId", SqlDbType.UniqueIdentifier).Value = (object?)e.E_SectionId ?? DBNull.Value;
            cmd.Parameters.Add("@E_CourseId", SqlDbType.UniqueIdentifier).Value = (object?)e.E_CourseId ?? DBNull.Value;
            cmd.Parameters.Add("@E_BatchId", SqlDbType.UniqueIdentifier).Value = (object?)e.E_BatchId ?? DBNull.Value;
            cmd.Parameters.Add("@E_EnrollmentNumber", SqlDbType.NVarChar, 50).Value = (object?)e.E_EnrollmentNumber ?? DBNull.Value;
            cmd.Parameters.Add("@E_RollNumber", SqlDbType.NVarChar, 50).Value = (object?)e.E_RollNumber ?? DBNull.Value;
            cmd.Parameters.Add("@E_EnrollmentDate", SqlDbType.Date).Value = e.E_EnrollmentDate;
            cmd.Parameters.Add("@E_EnrollmentType", SqlDbType.NVarChar, 50).Value = (object?)e.E_EnrollmentType ?? "New Admission";
            cmd.Parameters.Add("@E_Status", SqlDbType.NVarChar, 20).Value = (object?)e.E_Status ?? "Active";
            cmd.Parameters.Add("@E_CompletionDate", SqlDbType.Date).Value = (object?)e.E_CompletionDate ?? DBNull.Value;
            cmd.Parameters.Add("@E_FeeStructureId", SqlDbType.UniqueIdentifier).Value = (object?)e.E_FeeStructureId ?? DBNull.Value;
            cmd.Parameters.Add("@E_Remarks", SqlDbType.NVarChar, -1).Value = (object?)e.E_Remarks ?? DBNull.Value;
        }

        private static Enrollment Map(SqlDataReader r)
        {
            var e = new Enrollment
            {
                E_Id = r.GetGuid(r.GetOrdinal("E_Id")),
                E_TenantId = r.GetGuid(r.GetOrdinal("E_TenantId")),
                E_StudentId = r.GetGuid(r.GetOrdinal("E_StudentId")),
                E_AcademicYearId = r.GetGuid(r.GetOrdinal("E_AcademicYearId")),
                E_EnrollmentNumber = HasColumn(r, "E_EnrollmentNumber") && !r.IsDBNull(r.GetOrdinal("E_EnrollmentNumber")) ? r.GetString(r.GetOrdinal("E_EnrollmentNumber")) : null,
                E_EnrollmentDate = r.GetDateTime(r.GetOrdinal("E_EnrollmentDate")),
                E_Status = HasColumn(r, "E_Status") && !r.IsDBNull(r.GetOrdinal("E_Status")) ? r.GetString(r.GetOrdinal("E_Status")) : "Active",
                E_CompletionDate = HasColumn(r, "E_CompletionDate") && !r.IsDBNull(r.GetOrdinal("E_CompletionDate")) ? r.GetDateTime(r.GetOrdinal("E_CompletionDate")) : null,
                E_CreatedAt = HasColumn(r, "E_CreatedAt") ? r.GetDateTime(r.GetOrdinal("E_CreatedAt")) : DateTime.UtcNow,
                E_UpdatedAt = HasColumn(r, "E_UpdatedAt") ? r.GetDateTime(r.GetOrdinal("E_UpdatedAt")) : DateTime.UtcNow
            };

            if (HasColumn(r, "E_BranchId") && !r.IsDBNull(r.GetOrdinal("E_BranchId")))
                e.E_BranchId = r.GetGuid(r.GetOrdinal("E_BranchId"));

            if (HasColumn(r, "E_ClassId") && !r.IsDBNull(r.GetOrdinal("E_ClassId")))
                e.E_ClassId = r.GetGuid(r.GetOrdinal("E_ClassId"));

            if (HasColumn(r, "E_SectionId") && !r.IsDBNull(r.GetOrdinal("E_SectionId")))
                e.E_SectionId = r.GetGuid(r.GetOrdinal("E_SectionId"));

            if (HasColumn(r, "E_CourseId") && !r.IsDBNull(r.GetOrdinal("E_CourseId")))
                e.E_CourseId = r.GetGuid(r.GetOrdinal("E_CourseId"));

            if (HasColumn(r, "E_BatchId") && !r.IsDBNull(r.GetOrdinal("E_BatchId")))
                e.E_BatchId = r.GetGuid(r.GetOrdinal("E_BatchId"));

            if (HasColumn(r, "E_RollNumber") && !r.IsDBNull(r.GetOrdinal("E_RollNumber")))
                e.E_RollNumber = r.GetString(r.GetOrdinal("E_RollNumber"));

            if (HasColumn(r, "E_EnrollmentType") && !r.IsDBNull(r.GetOrdinal("E_EnrollmentType")))
                e.E_EnrollmentType = r.GetString(r.GetOrdinal("E_EnrollmentType"));

            if (HasColumn(r, "E_FeeStructureId") && !r.IsDBNull(r.GetOrdinal("E_FeeStructureId")))
                e.E_FeeStructureId = r.GetGuid(r.GetOrdinal("E_FeeStructureId"));

            if (HasColumn(r, "E_Remarks") && !r.IsDBNull(r.GetOrdinal("E_Remarks")))
                e.E_Remarks = r.GetString(r.GetOrdinal("E_Remarks"));

            // Display names
            if (HasColumn(r, "StudentName") && !r.IsDBNull(r.GetOrdinal("StudentName")))
                e.StudentName = r.GetString(r.GetOrdinal("StudentName"));

            if (HasColumn(r, "StudentAdmissionNumber") && !r.IsDBNull(r.GetOrdinal("StudentAdmissionNumber")))
                e.StudentAdmissionNumber = r.GetString(r.GetOrdinal("StudentAdmissionNumber"));

            if (HasColumn(r, "StudentCode") && !r.IsDBNull(r.GetOrdinal("StudentCode")))
                e.StudentCode = r.GetString(r.GetOrdinal("StudentCode"));

            if (HasColumn(r, "StudentPhone") && !r.IsDBNull(r.GetOrdinal("StudentPhone")))
                e.StudentPhone = r.GetString(r.GetOrdinal("StudentPhone"));

            if (HasColumn(r, "StudentEmail") && !r.IsDBNull(r.GetOrdinal("StudentEmail")))
                e.StudentEmail = r.GetString(r.GetOrdinal("StudentEmail"));

            if (HasColumn(r, "BranchName") && !r.IsDBNull(r.GetOrdinal("BranchName")))
                e.BranchName = r.GetString(r.GetOrdinal("BranchName"));

            if (HasColumn(r, "CourseName") && !r.IsDBNull(r.GetOrdinal("CourseName")))
                e.CourseName = r.GetString(r.GetOrdinal("CourseName"));

            if (HasColumn(r, "BatchName") && !r.IsDBNull(r.GetOrdinal("BatchName")))
                e.BatchName = r.GetString(r.GetOrdinal("BatchName"));

            if (HasColumn(r, "AcademicYearName") && !r.IsDBNull(r.GetOrdinal("AcademicYearName")))
                e.AcademicYearName = r.GetString(r.GetOrdinal("AcademicYearName"));

            return e;
        }

        public async Task<List<StudentEnrollmentHistoryViewModel>> GetEnrollmentHistoryByStudentIdAsync(Guid studentId, Guid tenantId)
        {
            using var conn = _dbHelper.GetConnection();
            using var cmd = _dbHelper.CreateCommand("USP_Enrollments_E", conn);
            cmd.Parameters.Add("@Action", SqlDbType.NVarChar, 30).Value = "GetByStudentId";
            cmd.Parameters.Add("@E_StudentId", SqlDbType.UniqueIdentifier).Value = studentId;
            cmd.Parameters.Add("@E_TenantId", SqlDbType.UniqueIdentifier).Value = tenantId;

            await conn.OpenAsync();
            using var reader = await cmd.ExecuteReaderAsync();
            var history = new List<StudentEnrollmentHistoryViewModel>();
            while (await reader.ReadAsync())
            {
                history.Add(MapHistoryItem(reader));
            }
            return history;
        }

        public async Task<Enrollment?> GetActiveEnrollmentByStudentAsync(Guid studentId, Guid tenantId)
        {
            using var conn = _dbHelper.GetConnection();
            using var cmd = _dbHelper.CreateCommand("USP_Enrollments_E", conn);
            cmd.Parameters.Add("@Action", SqlDbType.NVarChar, 30).Value = "GetActiveByStudentId";
            cmd.Parameters.Add("@E_StudentId", SqlDbType.UniqueIdentifier).Value = studentId;
            cmd.Parameters.Add("@E_TenantId", SqlDbType.UniqueIdentifier).Value = tenantId;

            await conn.OpenAsync();
            using var reader = await cmd.ExecuteReaderAsync();
            return await reader.ReadAsync() ? Map(reader) : null;
        }

        public async Task<List<BulkPromotionStudentItemViewModel>> GetStudentsForPromotionAsync(
            Guid tenantId, Guid? branchId, Guid academicYearId, Guid classId, Guid? sectionId)
        {
            using var conn = _dbHelper.GetConnection();
            using var cmd = _dbHelper.CreateCommand("USP_StudentPromotion_P", conn);
            cmd.Parameters.Add("@Action", SqlDbType.NVarChar, 40).Value = "GetCandidates";
            cmd.Parameters.Add("@TenantId", SqlDbType.UniqueIdentifier).Value = tenantId;
            cmd.Parameters.Add("@CurrentAcademicYearId", SqlDbType.UniqueIdentifier).Value = academicYearId;
            cmd.Parameters.Add("@ClassId", SqlDbType.UniqueIdentifier).Value = classId;
            cmd.Parameters.Add("@SectionId", SqlDbType.UniqueIdentifier).Value = (object?)sectionId ?? DBNull.Value;
            cmd.Parameters.Add("@BranchId", SqlDbType.UniqueIdentifier).Value = (object?)branchId ?? DBNull.Value;

            await conn.OpenAsync();
            using var reader = await cmd.ExecuteReaderAsync();
            var list = new List<BulkPromotionStudentItemViewModel>();
            while (await reader.ReadAsync())
            {
                list.Add(new BulkPromotionStudentItemViewModel
                {
                    StudentId = reader.GetGuid(reader.GetOrdinal("StudentId")),
                    StudentCode = reader["StudentCode"] as string ?? "-",
                    AdmissionNumber = reader["AdmissionNumber"] as string ?? "-",
                    FullName = reader["FullName"] as string ?? "-",
                    CurrentRollNumber = reader["CurrentRollNumber"] as string ?? "-",
                    CurrentStatus = reader["StudentStatus"] as string ?? "Active",
                    TotalAttendanceSessions = reader.IsDBNull(reader.GetOrdinal("TotalAttendanceSessions")) ? 0 : reader.GetInt32(reader.GetOrdinal("TotalAttendanceSessions")),
                    PresentSessions = reader.IsDBNull(reader.GetOrdinal("PresentSessions")) ? 0 : reader.GetInt32(reader.GetOrdinal("PresentSessions")),
                    PendingFeeBalance = reader.IsDBNull(reader.GetOrdinal("PendingFeeBalance")) ? 0 : reader.GetDecimal(reader.GetOrdinal("PendingFeeBalance")),
                    AlreadyEnrolledInNextYear = !reader.IsDBNull(reader.GetOrdinal("AlreadyEnrolledInNextYear")) && Convert.ToInt32(reader["AlreadyEnrolledInNextYear"]) == 1,
                    IsSelected = true,
                    Action = "Promote"
                });
            }

            return list;
        }

        public async Task<(bool Success, string Message, Guid? NewEnrollmentId)> PromoteSingleStudentAsync(
            Guid tenantId, Guid studentId, Guid currentAcademicYearId, Guid nextAcademicYearId,
            Guid nextClassId, Guid? nextSectionId, string? newRollNumber, string enrollmentType,
            Guid? nextFeeStructureId, string? remarks, Guid? branchId)
        {
            using var conn = _dbHelper.GetConnection();
            using var cmd = _dbHelper.CreateCommand("USP_StudentPromotion_P", conn);
            cmd.Parameters.Add("@Action", SqlDbType.NVarChar, 40).Value = "PromoteSingleStudent";
            cmd.Parameters.Add("@TenantId", SqlDbType.UniqueIdentifier).Value = tenantId;
            cmd.Parameters.Add("@StudentId", SqlDbType.UniqueIdentifier).Value = studentId;
            cmd.Parameters.Add("@CurrentAcademicYearId", SqlDbType.UniqueIdentifier).Value = currentAcademicYearId;
            cmd.Parameters.Add("@NextAcademicYearId", SqlDbType.UniqueIdentifier).Value = nextAcademicYearId;
            cmd.Parameters.Add("@NextClassId", SqlDbType.UniqueIdentifier).Value = nextClassId;
            cmd.Parameters.Add("@NextSectionId", SqlDbType.UniqueIdentifier).Value = (object?)nextSectionId ?? DBNull.Value;
            cmd.Parameters.Add("@NewRollNumber", SqlDbType.NVarChar, 50).Value = (object?)newRollNumber ?? DBNull.Value;
            cmd.Parameters.Add("@EnrollmentType", SqlDbType.NVarChar, 50).Value = string.IsNullOrWhiteSpace(enrollmentType) ? "Promotion" : enrollmentType;
            cmd.Parameters.Add("@NextFeeStructureId", SqlDbType.UniqueIdentifier).Value = (object?)nextFeeStructureId ?? DBNull.Value;
            cmd.Parameters.Add("@Remarks", SqlDbType.NVarChar, -1).Value = (object?)remarks ?? DBNull.Value;
            cmd.Parameters.Add("@BranchId", SqlDbType.UniqueIdentifier).Value = (object?)branchId ?? DBNull.Value;

            await conn.OpenAsync();
            using var reader = await cmd.ExecuteReaderAsync();
            if (await reader.ReadAsync())
            {
                bool success = Convert.ToInt32(reader["Success"]) == 1;
                string msg = reader["Message"] as string ?? "Promotion executed.";
                Guid? newId = reader["NewEnrollmentId"] != DBNull.Value ? (Guid)reader["NewEnrollmentId"] : null;
                return (success, msg, newId);
            }

            return (false, "Promotion failed: No response from stored procedure.", null);
        }

        private static StudentEnrollmentHistoryViewModel MapHistoryItem(SqlDataReader r)
        {
            var item = new StudentEnrollmentHistoryViewModel
            {
                EnrollmentId = r.GetGuid(r.GetOrdinal("E_Id")),
                AcademicYearId = r.GetGuid(r.GetOrdinal("E_AcademicYearId")),
                AcademicYearName = HasColumn(r, "AcademicYearName") && !r.IsDBNull(r.GetOrdinal("AcademicYearName")) ? r.GetString(r.GetOrdinal("AcademicYearName")) : "-",
                AcademicYearCode = HasColumn(r, "AcademicYearCode") && !r.IsDBNull(r.GetOrdinal("AcademicYearCode")) ? r.GetString(r.GetOrdinal("AcademicYearCode")) : null,
                AcademicYearStartDate = HasColumn(r, "AY_StartDate") && !r.IsDBNull(r.GetOrdinal("AY_StartDate")) ? r.GetDateTime(r.GetOrdinal("AY_StartDate")) : null,
                AcademicYearEndDate = HasColumn(r, "AY_EndDate") && !r.IsDBNull(r.GetOrdinal("AY_EndDate")) ? r.GetDateTime(r.GetOrdinal("AY_EndDate")) : null,
                IsCurrentYear = HasColumn(r, "AY_IsCurrent") && !r.IsDBNull(r.GetOrdinal("AY_IsCurrent")) && r.GetBoolean(r.GetOrdinal("AY_IsCurrent")),
                BranchName = HasColumn(r, "BranchName") && !r.IsDBNull(r.GetOrdinal("BranchName")) ? r.GetString(r.GetOrdinal("BranchName")) : null,
                CourseName = HasColumn(r, "CourseName") && !r.IsDBNull(r.GetOrdinal("CourseName")) ? r.GetString(r.GetOrdinal("CourseName")) : null,
                BatchName = HasColumn(r, "BatchName") && !r.IsDBNull(r.GetOrdinal("BatchName")) ? r.GetString(r.GetOrdinal("BatchName")) : null,
                EnrollmentNumber = HasColumn(r, "E_EnrollmentNumber") && !r.IsDBNull(r.GetOrdinal("E_EnrollmentNumber")) ? r.GetString(r.GetOrdinal("E_EnrollmentNumber")) : null,
                RollNumber = HasColumn(r, "E_RollNumber") && !r.IsDBNull(r.GetOrdinal("E_RollNumber")) ? r.GetString(r.GetOrdinal("E_RollNumber")) : "-",
                EnrollmentType = HasColumn(r, "E_EnrollmentType") && !r.IsDBNull(r.GetOrdinal("E_EnrollmentType")) ? r.GetString(r.GetOrdinal("E_EnrollmentType")) : "New Admission",
                Status = HasColumn(r, "E_Status") && !r.IsDBNull(r.GetOrdinal("E_Status")) ? r.GetString(r.GetOrdinal("E_Status")) : "Active",
                EnrollmentDate = r.GetDateTime(r.GetOrdinal("E_EnrollmentDate")),
                CompletionDate = HasColumn(r, "E_CompletionDate") && !r.IsDBNull(r.GetOrdinal("E_CompletionDate")) ? r.GetDateTime(r.GetOrdinal("E_CompletionDate")) : null,
                Remarks = HasColumn(r, "E_Remarks") && !r.IsDBNull(r.GetOrdinal("E_Remarks")) ? r.GetString(r.GetOrdinal("E_Remarks")) : null
            };

            if (HasColumn(r, "E_BranchId") && !r.IsDBNull(r.GetOrdinal("E_BranchId")))
                item.BranchId = r.GetGuid(r.GetOrdinal("E_BranchId"));

            if (HasColumn(r, "E_ClassId") && !r.IsDBNull(r.GetOrdinal("E_ClassId")))
            {
                item.ClassId = r.GetGuid(r.GetOrdinal("E_ClassId"));
                item.ClassName = HardcodedMasterData.GetClassName(item.ClassId);
            }

            if (HasColumn(r, "E_SectionId") && !r.IsDBNull(r.GetOrdinal("E_SectionId")))
            {
                item.SectionId = r.GetGuid(r.GetOrdinal("E_SectionId"));
                item.SectionName = HardcodedMasterData.GetSectionName(item.SectionId);
            }

            return item;
        }

        private static bool HasColumn(SqlDataReader reader, string columnName)
        {
            for (int i = 0; i < reader.FieldCount; i++)
            {
                if (reader.GetName(i).Equals(columnName, StringComparison.OrdinalIgnoreCase))
                    return true;
            }
            return false;
        }
    }
}
