using System;
using System.Collections.Generic;
using System.Data;
using System.Data.SqlClient;
using System.Text.Json;
using System.Threading.Tasks;
using IMS.DAL.Common;
using IMS.DAL.Interfaces;
using IMS.Helpers.Constants;
using IMS.Helpers.Security;
using IMS.Models.Entities;
using IMS.Models.ViewModels;

namespace IMS.DAL.Repositories
{
    public class AdmissionApplicationDAL : IAdmissionApplicationDAL
    {
        private readonly DBHelper _dbHelper;
        public AdmissionApplicationDAL(DBHelper dbHelper) { _dbHelper = dbHelper; }

        public async Task<AdmissionApplication?> GetByIdAsync(Guid id, Guid tenantId)
        {
            using var conn = _dbHelper.GetConnection();
            using var cmd = _dbHelper.CreateCommand("USP_AdmissionApplications_AA", conn);
            cmd.Parameters.Add("@Action", SqlDbType.NVarChar, 30).Value = "GetById";
            cmd.Parameters.Add("@AA_Id", SqlDbType.UniqueIdentifier).Value = id;
            cmd.Parameters.Add("@AA_TenantId", SqlDbType.UniqueIdentifier).Value = tenantId;
            await conn.OpenAsync();
            using var reader = await cmd.ExecuteReaderAsync();
            return await reader.ReadAsync() ? Map(reader) : null;
        }

        public async Task<AdmissionApplication?> GetByApplicationNumberAsync(string applicationNumber, string? phone = null)
        {
            if (string.IsNullOrWhiteSpace(applicationNumber)) return null;
            using var conn = _dbHelper.GetConnection();
            using var cmd = _dbHelper.CreateCommand("USP_AdmissionApplications_AA", conn);
            cmd.Parameters.Add("@Action", SqlDbType.NVarChar, 40).Value = "GetByNumber";
            cmd.Parameters.Add("@AA_ApplicationNumber", SqlDbType.NVarChar, 50).Value = applicationNumber.Trim();
            cmd.Parameters.Add("@AA_Phone", SqlDbType.NVarChar, 30).Value = string.IsNullOrWhiteSpace(phone) ? DBNull.Value : (object)phone.Trim();
            await conn.OpenAsync();
            using var reader = await cmd.ExecuteReaderAsync();
            return await reader.ReadAsync() ? Map(reader) : null;
        }

        public async Task<(List<AdmissionApplication> Items, int TotalCount)> GetPagedAsync(
            Guid tenantId, string? searchTerm, Guid? branchId, Guid? classId, Guid? courseId,
            Guid? academicYearId, string? status, int page, int pageSize, string? admissionType = null)
        {
            using var conn = _dbHelper.GetConnection();
            using var cmd = _dbHelper.CreateCommand("USP_AdmissionApplications_AA", conn);
            cmd.Parameters.Add("@Action", SqlDbType.NVarChar, 30).Value = "GetPaged";
            cmd.Parameters.Add("@AA_TenantId", SqlDbType.UniqueIdentifier).Value = tenantId;
            cmd.Parameters.Add("@SearchTerm", SqlDbType.NVarChar, 255).Value = (object?)searchTerm ?? DBNull.Value;
            cmd.Parameters.Add("@BranchId", SqlDbType.UniqueIdentifier).Value = (object?)branchId ?? DBNull.Value;
            cmd.Parameters.Add("@ClassId", SqlDbType.UniqueIdentifier).Value = (object?)classId ?? DBNull.Value;
            cmd.Parameters.Add("@CourseId", SqlDbType.UniqueIdentifier).Value = (object?)courseId ?? DBNull.Value;
            cmd.Parameters.Add("@AcademicYearId", SqlDbType.UniqueIdentifier).Value = (object?)academicYearId ?? DBNull.Value;
            cmd.Parameters.Add("@Status", SqlDbType.NVarChar, 30).Value = (object?)status ?? DBNull.Value;
            cmd.Parameters.Add("@AdmissionType", SqlDbType.NVarChar, 30).Value = (object?)admissionType ?? DBNull.Value;
            cmd.Parameters.Add("@PageNumber", SqlDbType.Int).Value = page < 1 ? 1 : page;
            cmd.Parameters.Add("@PageSize", SqlDbType.Int).Value = pageSize < 1 ? 10 : pageSize;

            await conn.OpenAsync();
            using var reader = await cmd.ExecuteReaderAsync();
            int totalCount = 0;
            if (await reader.ReadAsync()) totalCount = reader.GetInt32(reader.GetOrdinal("TotalCount"));
            var items = new List<AdmissionApplication>();
            await reader.NextResultAsync();
            while (await reader.ReadAsync()) items.Add(Map(reader));
            return (items, totalCount);
        }

        public async Task<bool> IsApplicationNumberTakenAsync(Guid tenantId, string number, Guid? excludeId)
        {
            using var conn = _dbHelper.GetConnection();
            using var cmd = _dbHelper.CreateCommand("USP_AdmissionApplications_AA", conn);
            cmd.Parameters.Add("@Action", SqlDbType.NVarChar, 30).Value = "ExistsByNumber";
            cmd.Parameters.Add("@AA_TenantId", SqlDbType.UniqueIdentifier).Value = tenantId;
            cmd.Parameters.Add("@AA_ApplicationNumber", SqlDbType.NVarChar, 50).Value = number;
            cmd.Parameters.Add("@ExcludeId", SqlDbType.UniqueIdentifier).Value = (object?)excludeId ?? DBNull.Value;
            await conn.OpenAsync();
            var res = await cmd.ExecuteScalarAsync();
            return res != null && Convert.ToInt32(res) == 1;
        }

        public async Task<DuplicateCheckResult> CheckDuplicateCandidateAsync(
            Guid tenantId, string? firstName, string? lastName, DateTime? dob, string? phone,
            string? aadhaarNumber, Guid academicYearId, Guid? excludeApplicationId = null)
        {
            using var conn = _dbHelper.GetConnection();
            using var cmd = _dbHelper.CreateCommand("USP_AdmissionApplications_AA", conn);
            cmd.Parameters.Add("@Action", SqlDbType.NVarChar, 40).Value = "CheckDuplicate";
            cmd.Parameters.Add("@AA_TenantId", SqlDbType.UniqueIdentifier).Value = tenantId;
            cmd.Parameters.Add("@AA_FirstName", SqlDbType.NVarChar, 100).Value = (object?)firstName?.Trim() ?? DBNull.Value;
            cmd.Parameters.Add("@AA_LastName", SqlDbType.NVarChar, 100).Value = (object?)lastName?.Trim() ?? DBNull.Value;
            cmd.Parameters.Add("@AA_DateOfBirth", SqlDbType.Date).Value = (object?)dob?.Date ?? DBNull.Value;
            cmd.Parameters.Add("@AA_Phone", SqlDbType.NVarChar, 30).Value = (object?)phone?.Trim() ?? DBNull.Value;
            cmd.Parameters.Add("@AA_AadhaarNumber", SqlDbType.NVarChar, 30).Value = (object?)aadhaarNumber?.Trim() ?? DBNull.Value;
            cmd.Parameters.Add("@AcademicYearId", SqlDbType.UniqueIdentifier).Value = academicYearId;
            cmd.Parameters.Add("@ExcludeId", SqlDbType.UniqueIdentifier).Value = (object?)excludeApplicationId ?? DBNull.Value;

            await conn.OpenAsync();
            using var r = await cmd.ExecuteReaderAsync();
            if (await r.ReadAsync())
            {
                var stuId = r.GetGuid(r.GetOrdinal("MatchedId"));
                var admNo = r.IsDBNull(r.GetOrdinal("DocNumber")) ? stuId.ToString("N")[..8] : r.GetString(r.GetOrdinal("DocNumber"));
                return new DuplicateCheckResult
                {
                    IsDuplicate = true,
                    ExistingStudentId = stuId,
                    Reason = $"A student profile ({r["FirstName"]} {r["LastName"]}, Adm# {admNo}) already exists with the same identity details. Please use Readmission instead of creating a duplicate New Admission."
                };
            }

            if (await r.NextResultAsync() && await r.ReadAsync())
            {
                var appId = r.GetGuid(r.GetOrdinal("MatchedId"));
                var appNo = r["DocNumber"]?.ToString() ?? "";
                var st = r["Status"]?.ToString() ?? "";
                return new DuplicateCheckResult
                {
                    IsDuplicate = true,
                    ExistingApplicationId = appId,
                    Reason = $"Duplicate application detected: {appNo} (Status: {st}) already exists for this candidate in the selected Academic Year."
                };
            }

            return new DuplicateCheckResult { IsDuplicate = false };
        }

        public async Task<Guid> CreateAsync(AdmissionApplication a)
        {
            if (a.AA_Id == Guid.Empty) a.AA_Id = Guid.NewGuid();
            if (a.AA_TenantId == Guid.Empty) a.AA_TenantId = HardcodedMasterData.CurrentTenantId;

            using var conn = _dbHelper.GetConnection();
            using var cmd = _dbHelper.CreateCommand("USP_AdmissionApplications_AA", conn);
            cmd.Parameters.Add("@Action", SqlDbType.NVarChar, 30).Value = "Insert";
            AddParams(cmd, a);
            await conn.OpenAsync();
            using var reader = await cmd.ExecuteReaderAsync();
            if (await reader.ReadAsync())
            {
                if (!reader.IsDBNull(0) && Guid.TryParse(reader[0].ToString(), out var id) && id != Guid.Empty)
                    a.AA_Id = id;
                if (reader.FieldCount > 1 && !reader.IsDBNull(1))
                    a.AA_ApplicationNumber = reader.GetString(1);
            }
            return a.AA_Id;
        }

        public async Task<bool> UpdateAsync(AdmissionApplication a)
        {
            using var conn = _dbHelper.GetConnection();
            using var cmd = _dbHelper.CreateCommand("USP_AdmissionApplications_AA", conn);
            cmd.Parameters.Add("@Action", SqlDbType.NVarChar, 30).Value = "Update";
            AddParams(cmd, a);
            await conn.OpenAsync();
            var res = await cmd.ExecuteScalarAsync();
            return res != null && int.TryParse(res.ToString(), out var rows) && rows > 0;
        }

        public async Task<bool> DeleteAsync(Guid id, Guid tenantId)
        {
            using var conn = _dbHelper.GetConnection();
            using var cmd = _dbHelper.CreateCommand("USP_AdmissionApplications_AA", conn);
            cmd.Parameters.Add("@Action", SqlDbType.NVarChar, 30).Value = "Delete";
            cmd.Parameters.Add("@AA_Id", SqlDbType.UniqueIdentifier).Value = id;
            cmd.Parameters.Add("@AA_TenantId", SqlDbType.UniqueIdentifier).Value = tenantId;
            await conn.OpenAsync();
            var res = await cmd.ExecuteScalarAsync();
            return res != null && int.TryParse(res.ToString(), out var rows) && rows > 0;
        }

        public async Task<bool> ReviewAsync(
            Guid id, string status, string? notes, Guid tenantId, Guid reviewedBy,
            Guid? feeStructureId = null, Guid? discountId = null, Guid? batchId = null,
            int? waitingListPosition = null, string? documentVerificationJson = null)
        {
            using var conn = _dbHelper.GetConnection();
            using var cmd = _dbHelper.CreateCommand("USP_AdmissionApplications_AA", conn);
            cmd.Parameters.Add("@Action", SqlDbType.NVarChar, 30).Value = "Review";
            cmd.Parameters.Add("@AA_Id", SqlDbType.UniqueIdentifier).Value = id;
            cmd.Parameters.Add("@AA_TenantId", SqlDbType.UniqueIdentifier).Value = tenantId;
            cmd.Parameters.Add("@AA_Status", SqlDbType.NVarChar, 30).Value = status;
            cmd.Parameters.Add("@AA_Notes", SqlDbType.NVarChar, -1).Value = (object?)notes ?? DBNull.Value;
            cmd.Parameters.Add("@AA_ReviewedBy", SqlDbType.UniqueIdentifier).Value = reviewedBy;
            cmd.Parameters.Add("@AA_FeeStructureId", SqlDbType.UniqueIdentifier).Value = (object?)feeStructureId ?? DBNull.Value;
            cmd.Parameters.Add("@AA_DiscountId", SqlDbType.UniqueIdentifier).Value = (object?)discountId ?? DBNull.Value;
            cmd.Parameters.Add("@AA_BatchId", SqlDbType.UniqueIdentifier).Value = (object?)batchId ?? DBNull.Value;
            cmd.Parameters.Add("@AA_WaitingListPosition", SqlDbType.Int).Value = (object?)waitingListPosition ?? DBNull.Value;
            cmd.Parameters.Add("@AA_DocumentVerificationJson", SqlDbType.NVarChar, -1).Value = (object?)documentVerificationJson ?? DBNull.Value;
            await conn.OpenAsync();
            var res = await cmd.ExecuteScalarAsync();
            return res != null && int.TryParse(res.ToString(), out var rows) && rows > 0;
        }

        public async Task UpsertApplicationFeeAssignmentAsync(
            Guid applicationId, Guid? feeStructureId, Guid? discountId, string? installmentPlan,
            decimal assignedAmount, decimal discountAmount, decimal finalAmount)
        {
            if (applicationId == Guid.Empty) return;

            using var conn = _dbHelper.GetConnection();
            using var cmd = _dbHelper.CreateCommand("USP_AdmissionApplications_AA", conn);
            cmd.Parameters.Add("@Action", SqlDbType.NVarChar, 40).Value = "UpsertFeeAssignment";
            cmd.Parameters.Add("@AA_Id", SqlDbType.UniqueIdentifier).Value = applicationId;
            cmd.Parameters.Add("@AA_FeeStructureId", SqlDbType.UniqueIdentifier).Value = (object?)feeStructureId ?? DBNull.Value;
            cmd.Parameters.Add("@AA_DiscountId", SqlDbType.UniqueIdentifier).Value = (object?)discountId ?? DBNull.Value;
            cmd.Parameters.Add("@AA_InstallmentPlan", SqlDbType.NVarChar, 30).Value = string.IsNullOrWhiteSpace(installmentPlan) ? (object)DBNull.Value : installmentPlan.Trim();
            cmd.Parameters.Add("@AA_GrossAmount", SqlDbType.Decimal).Value = assignedAmount;
            cmd.Parameters.Add("@AA_DiscountAmount", SqlDbType.Decimal).Value = discountAmount;
            cmd.Parameters.Add("@AA_NetPayableAmount", SqlDbType.Decimal).Value = finalAmount;
            await conn.OpenAsync();
            await cmd.ExecuteNonQueryAsync();
        }

        public async Task<bool> LinkEnrolledStudentAsync(Guid id, Guid studentId, Guid enrollmentId, Guid tenantId, Guid currentUserId)
        {
            using var conn = _dbHelper.GetConnection();
            using var cmd = _dbHelper.CreateCommand("USP_AdmissionApplications_AA", conn);
            cmd.Parameters.Add("@Action", SqlDbType.NVarChar, 30).Value = "Review";
            cmd.Parameters.Add("@AA_Id", SqlDbType.UniqueIdentifier).Value = id;
            cmd.Parameters.Add("@AA_TenantId", SqlDbType.UniqueIdentifier).Value = tenantId;
            cmd.Parameters.Add("@AA_Status", SqlDbType.NVarChar, 30).Value = "Enrolled";
            cmd.Parameters.Add("@AA_AdmittedStudentId", SqlDbType.UniqueIdentifier).Value = studentId;
            cmd.Parameters.Add("@AA_ReviewedBy", SqlDbType.UniqueIdentifier).Value = currentUserId;
            await conn.OpenAsync();
            var res = await cmd.ExecuteScalarAsync();
            return res != null && int.TryParse(res.ToString(), out var rows) && rows > 0;
        }

        public async Task<bool> UpdateDocumentVerificationAsync(Guid id, Guid tenantId, string verificationJson)
        {
            using var conn = _dbHelper.GetConnection();
            using var cmd = _dbHelper.CreateCommand("USP_AdmissionApplications_AA", conn);
            cmd.Parameters.Add("@Action", SqlDbType.NVarChar, 40).Value = "TouchDocumentVerification";
            cmd.Parameters.Add("@AA_Id", SqlDbType.UniqueIdentifier).Value = id;
            cmd.Parameters.Add("@AA_TenantId", SqlDbType.UniqueIdentifier).Value = tenantId;
            await conn.OpenAsync();
            var res = await cmd.ExecuteScalarAsync();
            if (res != null && Convert.ToInt32(res) > 0)
            {
                await InsertAuditLogInTranAsync(conn, null, tenantId, null, "DOCUMENT_VERIFICATION_UPDATED", "AdmissionApplication", id, null, verificationJson);
                return true;
            }
            return false;
        }

        public async Task<bool> ClearDocumentAsync(Guid id, Guid tenantId, string docType)
        {
            if (string.IsNullOrWhiteSpace(docType)) return false;

            using var conn = _dbHelper.GetConnection();
            using var cmd = _dbHelper.CreateCommand("USP_AdmissionApplications_AA", conn);
            cmd.Parameters.Add("@Action", SqlDbType.NVarChar, 40).Value = "ClearDocument";
            cmd.Parameters.Add("@AA_Id", SqlDbType.UniqueIdentifier).Value = id;
            cmd.Parameters.Add("@AA_TenantId", SqlDbType.UniqueIdentifier).Value = tenantId;
            cmd.Parameters.Add("@DocType", SqlDbType.NVarChar, 50).Value = docType.Trim();
            await conn.OpenAsync();
            var res = await cmd.ExecuteScalarAsync();
            return res != null && Convert.ToInt32(res) > 0;
        }

        public async Task<BatchCapacityInfo?> GetBatchCapacityInfoAsync(Guid batchId, Guid tenantId)
        {
            using var conn = _dbHelper.GetConnection();
            using var cmd = _dbHelper.CreateCommand("USP_AdmissionApplications_AA", conn);
            cmd.Parameters.Add("@Action", SqlDbType.NVarChar, 40).Value = "GetBatchCapacity";
            cmd.Parameters.Add("@BatchId", SqlDbType.UniqueIdentifier).Value = batchId;
            cmd.Parameters.Add("@AA_TenantId", SqlDbType.UniqueIdentifier).Value = tenantId;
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

        public async Task<int> GetNextWaitlistPositionAsync(Guid tenantId, Guid academicYearId, Guid? courseId)
        {
            using var conn = _dbHelper.GetConnection();
            using var cmd = _dbHelper.CreateCommand("USP_AdmissionApplications_AA", conn);
            cmd.Parameters.Add("@Action", SqlDbType.NVarChar, 40).Value = "GetNextWaitlistPosition";
            cmd.Parameters.Add("@AA_TenantId", SqlDbType.UniqueIdentifier).Value = tenantId;
            cmd.Parameters.Add("@AcademicYearId", SqlDbType.UniqueIdentifier).Value = academicYearId;
            cmd.Parameters.Add("@CourseId", SqlDbType.UniqueIdentifier).Value = (object?)courseId ?? DBNull.Value;
            await conn.OpenAsync();
            var res = await cmd.ExecuteScalarAsync();
            return res != null && int.TryParse(res.ToString(), out var pos) ? pos : 1;
        }

        public async Task<List<ReadmissionCandidateViewModel>> SearchReadmissionCandidatesAsync(Guid tenantId, string searchTerm)
        {
            var results = new List<ReadmissionCandidateViewModel>();
            if (string.IsNullOrWhiteSpace(searchTerm)) return results;

            using var conn = _dbHelper.GetConnection();
            using var cmd = _dbHelper.CreateCommand("USP_AdmissionApplications_AA", conn);
            cmd.Parameters.Add("@Action", SqlDbType.NVarChar, 40).Value = "SearchReadmissionCandidates";
            cmd.Parameters.Add("@AA_TenantId", SqlDbType.UniqueIdentifier).Value = tenantId;
            cmd.Parameters.Add("@SearchTerm", SqlDbType.NVarChar, 255).Value = searchTerm.Trim();
            await conn.OpenAsync();
            using var r = await cmd.ExecuteReaderAsync();
            while (await r.ReadAsync())
            {
                results.Add(new ReadmissionCandidateViewModel
                {
                    StudentId = r.GetGuid(0),
                    StudentCode = r.GetString(1),
                    AdmissionNumber = r.IsDBNull(2) ? "" : r.GetString(2),
                    FirstName = r.GetString(3),
                    MiddleName = r.IsDBNull(4) ? null : r.GetString(4),
                    LastName = r.GetString(5),
                    DateOfBirth = r.IsDBNull(6) ? null : r.GetDateTime(6),
                    Gender = r.IsDBNull(7) ? null : r.GetString(7),
                    BloodGroup = r.IsDBNull(8) ? null : r.GetString(8),
                    Phone = r.IsDBNull(9) ? null : r.GetString(9),
                    Email = r.IsDBNull(10) ? null : r.GetString(10),
                    CurrentStatus = r.GetString(11),
                    BranchId = r.GetGuid(12),
                    AddressLine1 = r.IsDBNull(13) ? null : r.GetString(13),
                    City = r.IsDBNull(14) ? null : r.GetString(14),
                    State = r.IsDBNull(15) ? null : r.GetString(15),
                    PostalCode = r.IsDBNull(16) ? null : r.GetString(16),
                    Country = r.IsDBNull(17) ? null : r.GetString(17),
                    LastCourseId = r.IsDBNull(18) ? null : r.GetGuid(18),
                    LastCourseName = r.IsDBNull(19) ? null : r.GetString(19),
                    LastAcademicYearId = r.IsDBNull(20) ? null : r.GetGuid(20),
                    LastAcademicYearName = r.IsDBNull(21) ? null : r.GetString(21),
                    LastEnrollmentStatus = r.IsDBNull(22) ? null : r.GetString(22),
                    FatherOrGuardianName = r.IsDBNull(23) ? null : r.GetString(23)?.Trim(),
                    GuardianPhone = r.IsDBNull(24) ? null : r.GetString(24),
                    PendingFeeDues = r.GetDecimal(25),
                    HasTcIssued = !r.IsDBNull(26),
                    TcNumber = r.IsDBNull(26) ? null : r.GetString(26),
                    TcDate = r.IsDBNull(27) ? null : r.GetDateTime(27)
                });
            }
            return results;
        }

        public async Task<decimal> GetStudentPendingDuesAsync(Guid studentId, Guid tenantId)
        {
            using var conn = _dbHelper.GetConnection();
            using var cmd = _dbHelper.CreateCommand("USP_AdmissionApplications_AA", conn);
            cmd.Parameters.Add("@Action", SqlDbType.NVarChar, 40).Value = "GetStudentPendingDues";
            cmd.Parameters.Add("@StudentId", SqlDbType.UniqueIdentifier).Value = studentId;
            cmd.Parameters.Add("@AA_TenantId", SqlDbType.UniqueIdentifier).Value = tenantId;
            await conn.OpenAsync();
            var res = await cmd.ExecuteScalarAsync();
            return res == null || res == DBNull.Value ? 0m : Convert.ToDecimal(res);
        }

        public async Task<AtomicAdmissionEnrollmentResult> ExecuteAtomicAdmissionEnrollmentAsync(AtomicAdmissionEnrollmentRequest request)
        {
            using var conn = _dbHelper.GetConnection();
            await conn.OpenAsync();
            using var tran = conn.BeginTransaction(IsolationLevel.ReadCommitted);

            try
            {
                // 1. Lock application row & verify state
                string currentAppStatus = "";
                using (var lockAppCmd = _dbHelper.CreateCommand("USP_AdmissionEnrollment_Ops", conn))
                {
                    lockAppCmd.Transaction = tran;
                    lockAppCmd.Parameters.Add("@Action", SqlDbType.NVarChar, 50).Value = "LockApplicationForEnroll";
                    lockAppCmd.Parameters.Add("@ApplicationId", SqlDbType.UniqueIdentifier).Value = request.ApplicationId;
                    using var r = await lockAppCmd.ExecuteReaderAsync();
                    if (!await r.ReadAsync())
                        throw new InvalidOperationException("Admission application not found.");
                    currentAppStatus = r.GetString(0);
                    if (string.Equals(currentAppStatus, "Enrolled", StringComparison.OrdinalIgnoreCase))
                        throw new InvalidOperationException("Application is already enrolled.");
                }

                // 2. Lock batch & verify seat capacity
                if (request.BatchId.HasValue && request.BatchId.Value != Guid.Empty && !request.AllowCapacityOverride)
                {
                    using var capCmd = _dbHelper.CreateCommand("USP_AdmissionEnrollment_Ops", conn);
                    capCmd.Transaction = tran;
                    capCmd.Parameters.Add("@Action", SqlDbType.NVarChar, 50).Value = "CheckBatchCapacityLocked";
                    capCmd.Parameters.Add("@BatchId", SqlDbType.UniqueIdentifier).Value = request.BatchId.Value;
                    using var rc = await capCmd.ExecuteReaderAsync();
                    if (await rc.ReadAsync() && !rc.IsDBNull(1))
                    {
                        var batchName = rc.GetString(0);
                        var capacity = rc.GetInt32(1);
                        var enrolled = rc.GetInt32(2);
                        if (enrolled >= capacity)
                            throw new InvalidOperationException($"Batch '{batchName}' has reached full seat capacity ({enrolled}/{capacity}). Please place the applicant on the Waitlist or choose another section/batch.");
                    }
                }

                // 3. Create New Student OR Reuse Existing Student (Readmission)
                Guid studentId;
                string studentCode;
                string admissionNumber;
                string? generatedPortalPassword = null;
                var app = request.Application;

                if (request.IsReadmission && request.ExistingStudentId.HasValue && request.ExistingStudentId.Value != Guid.Empty)
                {
                    studentId = request.ExistingStudentId.Value;
                    string? existingPwd = null;
                    using (var stuLookup = _dbHelper.CreateCommand("USP_AdmissionEnrollment_Ops", conn))
                    {
                        stuLookup.Transaction = tran;
                        stuLookup.Parameters.Add("@Action", SqlDbType.NVarChar, 50).Value = "GetReadmissionStudent";
                        stuLookup.Parameters.Add("@StudentId", SqlDbType.UniqueIdentifier).Value = studentId;
                        stuLookup.Parameters.Add("@TenantId", SqlDbType.UniqueIdentifier).Value = request.TenantId;
                        using var rs = await stuLookup.ExecuteReaderAsync();
                        if (!await rs.ReadAsync())
                            throw new InvalidOperationException("Existing student record for readmission could not be found.");
                        studentCode = rs.GetString(0);
                        admissionNumber = rs.IsDBNull(1) ? studentCode : rs.GetString(1);
                        existingPwd = rs.IsDBNull(2) ? null : rs.GetString(2);
                    }

                    string? pwdHash = null;
                    if (string.IsNullOrWhiteSpace(existingPwd))
                    {
                        generatedPortalPassword = PortalPasswordHelper.GenerateRandomPassword();
                        pwdHash = PortalPasswordHelper.HashPassword(generatedPortalPassword);
                    }

                    using (var stuUpd = _dbHelper.CreateCommand("USP_AdmissionEnrollment_Ops", conn))
                    {
                        stuUpd.Transaction = tran;
                        stuUpd.Parameters.Add("@Action", SqlDbType.NVarChar, 50).Value = "UpdateReadmittedStudent";
                        stuUpd.Parameters.Add("@StudentId", SqlDbType.UniqueIdentifier).Value = studentId;
                        stuUpd.Parameters.Add("@TenantId", SqlDbType.UniqueIdentifier).Value = request.TenantId;
                        stuUpd.Parameters.Add("@BranchId", SqlDbType.UniqueIdentifier).Value = app.AA_BranchId;
                        stuUpd.Parameters.Add("@ClassId", SqlDbType.UniqueIdentifier).Value = (object?)request.ClassId ?? DBNull.Value;
                        stuUpd.Parameters.Add("@SectionId", SqlDbType.UniqueIdentifier).Value = (object?)request.SectionId ?? DBNull.Value;
                        stuUpd.Parameters.Add("@BatchId", SqlDbType.UniqueIdentifier).Value = (object?)request.BatchId ?? DBNull.Value;
                        stuUpd.Parameters.Add("@AcademicYearId", SqlDbType.UniqueIdentifier).Value = request.AcademicYearId;
                        stuUpd.Parameters.Add("@Phone", SqlDbType.NVarChar, 30).Value = (object?)app.AA_Phone ?? DBNull.Value;
                        stuUpd.Parameters.Add("@Email", SqlDbType.NVarChar, 255).Value = (object?)app.AA_Email ?? DBNull.Value;
                        stuUpd.Parameters.Add("@BloodGroup", SqlDbType.NVarChar, 10).Value = (object?)app.AA_BloodGroup ?? DBNull.Value;
                        stuUpd.Parameters.Add("@Addr1", SqlDbType.NVarChar, 255).Value = (object?)app.AA_AddressLine1 ?? DBNull.Value;
                        stuUpd.Parameters.Add("@City", SqlDbType.NVarChar, 100).Value = (object?)app.AA_City ?? DBNull.Value;
                        stuUpd.Parameters.Add("@State", SqlDbType.NVarChar, 100).Value = (object?)app.AA_State ?? DBNull.Value;
                        stuUpd.Parameters.Add("@PostalCode", SqlDbType.NVarChar, 20).Value = (object?)app.AA_PostalCode ?? DBNull.Value;
                        stuUpd.Parameters.Add("@Country", SqlDbType.NVarChar, 100).Value = (object?)app.AA_Country ?? DBNull.Value;
                        stuUpd.Parameters.Add("@PwdHash", SqlDbType.NVarChar, -1).Value = (object?)pwdHash ?? DBNull.Value;
                        await stuUpd.ExecuteNonQueryAsync();
                    }

                    // Close previous active batch memberships cleanly & add new batch
                    if (request.BatchId.HasValue && request.BatchId.Value != Guid.Empty)
                    {
                        using var bsCmd = _dbHelper.CreateCommand("USP_AdmissionEnrollment_Ops", conn);
                        bsCmd.Transaction = tran;
                        bsCmd.Parameters.Add("@Action", SqlDbType.NVarChar, 50).Value = "AssignBatchStudent";
                        bsCmd.Parameters.Add("@StudentId", SqlDbType.UniqueIdentifier).Value = studentId;
                        bsCmd.Parameters.Add("@BatchId", SqlDbType.UniqueIdentifier).Value = request.BatchId.Value;
                        bsCmd.Parameters.Add("@AdmissionDate", SqlDbType.Date).Value = request.AdmissionDate.Date;
                        await bsCmd.ExecuteNonQueryAsync();
                    }
                }
                else
                {
                    studentId = Guid.NewGuid();
                    studentCode = string.IsNullOrWhiteSpace(request.RequestedStudentCode)
                        ? await NextNumberInTranAsync(conn, tran, request.TenantId, "STU", 4, false)
                        : request.RequestedStudentCode.Trim();
                    generatedPortalPassword = PortalPasswordHelper.GenerateRandomPassword();
                    string pwdHash = PortalPasswordHelper.HashPassword(generatedPortalPassword);

                    using var stuCmd = _dbHelper.CreateCommand("SP_Students_Create", conn);
                    stuCmd.Transaction = tran;
                    stuCmd.Parameters.Add("@S_Id", SqlDbType.UniqueIdentifier).Value = studentId;
                    stuCmd.Parameters.Add("@S_TenantId", SqlDbType.UniqueIdentifier).Value = request.TenantId;
                    stuCmd.Parameters.Add("@S_BranchId", SqlDbType.UniqueIdentifier).Value = app.AA_BranchId;
                    stuCmd.Parameters.Add("@S_UserId", SqlDbType.UniqueIdentifier).Value = DBNull.Value;
                    stuCmd.Parameters.Add("@S_StudentCode", SqlDbType.NVarChar, 50).Value = studentCode;
                    stuCmd.Parameters.Add("@S_AdmissionNumber", SqlDbType.NVarChar, 50).Value =
                        string.IsNullOrWhiteSpace(request.RequestedAdmissionNumber) ? DBNull.Value : request.RequestedAdmissionNumber.Trim();
                    stuCmd.Parameters.Add("@S_FirstName", SqlDbType.NVarChar, 100).Value = app.AA_FirstName;
                    stuCmd.Parameters.Add("@S_MiddleName", SqlDbType.NVarChar, 100).Value = (object?)app.AA_MiddleName ?? DBNull.Value;
                    stuCmd.Parameters.Add("@S_LastName", SqlDbType.NVarChar, 100).Value = app.AA_LastName;
                    stuCmd.Parameters.Add("@S_DateOfBirth", SqlDbType.Date).Value = (object?)app.AA_DateOfBirth ?? DBNull.Value;
                    stuCmd.Parameters.Add("@S_Gender", SqlDbType.NVarChar, 20).Value = (object?)app.AA_Gender ?? DBNull.Value;
                    stuCmd.Parameters.Add("@S_Email", SqlDbType.NVarChar, 255).Value = (object?)app.AA_Email ?? DBNull.Value;
                    stuCmd.Parameters.Add("@S_Phone", SqlDbType.NVarChar, 30).Value = (object?)app.AA_Phone ?? DBNull.Value;
                    stuCmd.Parameters.Add("@S_AdmissionDate", SqlDbType.Date).Value = request.AdmissionDate.Date;
                    stuCmd.Parameters.Add("@S_Status", SqlDbType.NVarChar, 20).Value = "Active";
                    stuCmd.Parameters.Add("@S_ClassId", SqlDbType.UniqueIdentifier).Value = (object?)request.ClassId ?? DBNull.Value;
                    stuCmd.Parameters.Add("@S_SectionId", SqlDbType.UniqueIdentifier).Value = (object?)request.SectionId ?? DBNull.Value;
                    stuCmd.Parameters.Add("@S_BloodGroup", SqlDbType.NVarChar, 10).Value = (object?)app.AA_BloodGroup ?? DBNull.Value;
                    stuCmd.Parameters.Add("@S_AddressLine1", SqlDbType.NVarChar, 255).Value = (object?)app.AA_AddressLine1 ?? DBNull.Value;
                    stuCmd.Parameters.Add("@S_AddressLine2", SqlDbType.NVarChar, 255).Value = (object?)app.AA_AddressLine2 ?? DBNull.Value;
                    stuCmd.Parameters.Add("@S_City", SqlDbType.NVarChar, 100).Value = (object?)app.AA_City ?? DBNull.Value;
                    stuCmd.Parameters.Add("@S_State", SqlDbType.NVarChar, 100).Value = (object?)app.AA_State ?? DBNull.Value;
                    stuCmd.Parameters.Add("@S_PostalCode", SqlDbType.NVarChar, 20).Value = (object?)app.AA_PostalCode ?? DBNull.Value;
                    stuCmd.Parameters.Add("@S_Country", SqlDbType.NVarChar, 100).Value = (object?)app.AA_Country ?? DBNull.Value;
                    stuCmd.Parameters.Add("@S_BatchId", SqlDbType.UniqueIdentifier).Value = (object?)request.BatchId ?? DBNull.Value;
                    stuCmd.Parameters.Add("@S_AcademicYearId", SqlDbType.UniqueIdentifier).Value = request.AcademicYearId;
                    stuCmd.Parameters.Add("@S_Password", SqlDbType.NVarChar, -1).Value = pwdHash;

                    var admRes = await stuCmd.ExecuteScalarAsync();
                    admissionNumber = admRes?.ToString() ?? "";
                }

                // 4. Sync Guardians (reuse existing active Guardians_G by phone or email so zero duplicates!)
                foreach (var g in request.Guardians)
                {
                    var guardianId = g.ExistingGuardianId;
                    var phoneTrim = (g.Phone ?? string.Empty).Trim();
                    var emailTrim = (g.Email ?? string.Empty).Trim();

                    if ((!guardianId.HasValue || guardianId.Value == Guid.Empty) && (!string.IsNullOrEmpty(phoneTrim) || !string.IsNullOrEmpty(emailTrim)))
                    {
                        using var lookupG = _dbHelper.CreateCommand("USP_AdmissionEnrollment_Ops", conn);
                        lookupG.Transaction = tran;
                        lookupG.Parameters.Add("@Action", SqlDbType.NVarChar, 50).Value = "LookupGuardian";
                        lookupG.Parameters.Add("@TenantId", SqlDbType.UniqueIdentifier).Value = request.TenantId;
                        lookupG.Parameters.Add("@Phone", SqlDbType.NVarChar, 30).Value = phoneTrim;
                        lookupG.Parameters.Add("@Email", SqlDbType.NVarChar, 255).Value = emailTrim;
                        var foundG = await lookupG.ExecuteScalarAsync();
                        if (foundG != null && Guid.TryParse(foundG.ToString(), out var gid))
                            guardianId = gid;
                    }

                    if (!guardianId.HasValue || guardianId.Value == Guid.Empty)
                    {
                        guardianId = Guid.NewGuid();
                        using var createG = _dbHelper.CreateCommand("SP_Guardians_Create", conn);
                        createG.Transaction = tran;
                        createG.Parameters.Add("@G_Id", SqlDbType.UniqueIdentifier).Value = guardianId.Value;
                        createG.Parameters.Add("@G_TenantId", SqlDbType.UniqueIdentifier).Value = request.TenantId;
                        createG.Parameters.Add("@G_FirstName", SqlDbType.NVarChar, 100).Value = g.FirstName ?? "";
                        createG.Parameters.Add("@G_LastName", SqlDbType.NVarChar, 100).Value = (object?)g.LastName ?? "";
                        createG.Parameters.Add("@G_Phone", SqlDbType.NVarChar, 30).Value = (object?)g.Phone ?? "";
                        createG.Parameters.Add("@G_Email", SqlDbType.NVarChar, 255).Value = (object?)g.Email ?? DBNull.Value;
                        createG.Parameters.Add("@G_Occupation", SqlDbType.NVarChar, 100).Value = (object?)g.Occupation ?? DBNull.Value;
                        await createG.ExecuteNonQueryAsync();
                    }

                    using var linkG = _dbHelper.CreateCommand("SP_StudentGuardians_Add", conn);
                    linkG.Transaction = tran;
                    linkG.Parameters.Add("@SG_Id", SqlDbType.UniqueIdentifier).Value = Guid.NewGuid();
                    linkG.Parameters.Add("@SG_StudentId", SqlDbType.UniqueIdentifier).Value = studentId;
                    linkG.Parameters.Add("@SG_GuardianId", SqlDbType.UniqueIdentifier).Value = guardianId.Value;
                    linkG.Parameters.Add("@SG_Relation", SqlDbType.NVarChar, 50).Value = g.Relation ?? "Guardian";
                    linkG.Parameters.Add("@SG_IsPrimary", SqlDbType.Bit).Value = g.IsPrimary;
                    await linkG.ExecuteNonQueryAsync();
                }

                // 5. Duplicate active-year check & Enrollment identifier
                using (var dupEnrCmd = _dbHelper.CreateCommand("USP_AdmissionEnrollment_Ops", conn))
                {
                    dupEnrCmd.Transaction = tran;
                    dupEnrCmd.Parameters.Add("@Action", SqlDbType.NVarChar, 50).Value = "CheckDuplicateEnrolledInYear";
                    dupEnrCmd.Parameters.Add("@TenantId", SqlDbType.UniqueIdentifier).Value = request.TenantId;
                    dupEnrCmd.Parameters.Add("@StudentId", SqlDbType.UniqueIdentifier).Value = studentId;
                    dupEnrCmd.Parameters.Add("@AcademicYearId", SqlDbType.UniqueIdentifier).Value = request.AcademicYearId;
                    dupEnrCmd.Parameters.Add("@ApplicationId", SqlDbType.UniqueIdentifier).Value = request.ApplicationId;
                    if (Convert.ToInt32(await dupEnrCmd.ExecuteScalarAsync()) > 0)
                        throw new InvalidOperationException("Student already has an enrolled admission in this Academic Year.");
                }

                var enrollmentId = request.ApplicationId;
                var enrollmentNumber = string.IsNullOrWhiteSpace(request.RequestedEnrollmentNumber)
                    ? await NextNumberInTranAsync(conn, tran, request.TenantId, "ENR", 4, false)
                    : request.RequestedEnrollmentNumber.Trim();

                // 6. Immutable Fee Assignment + Invoice + Items + Payment inside same Transaction
                Guid? invoiceId = null;
                string? invoiceNumber = null;
                Guid? paymentId = null;
                string? receiptNumber = null;
                decimal advanceCredited = 0m;

                if (request.FeeStructureId.HasValue && request.FeeStructureId.Value != Guid.Empty && request.FeeBreakdown != null)
                {
                    var bd = request.FeeBreakdown;

                    // StudentFeeAssignments_SFA (clean pre-conversion assignment and upsert permanent student assignment)
                    using (var sfaCmd = _dbHelper.CreateCommand("USP_AdmissionEnrollment_Ops", conn))
                    {
                        sfaCmd.Transaction = tran;
                        sfaCmd.Parameters.Add("@Action", SqlDbType.NVarChar, 50).Value = "FinalizeFeeAssignmentOnEnroll";
                        sfaCmd.Parameters.Add("@ApplicationId", SqlDbType.UniqueIdentifier).Value = request.ApplicationId;
                        sfaCmd.Parameters.Add("@StudentId", SqlDbType.UniqueIdentifier).Value = studentId;
                        sfaCmd.Parameters.Add("@FeeStructureId", SqlDbType.UniqueIdentifier).Value = request.FeeStructureId.Value;
                        sfaCmd.Parameters.Add("@DiscountId", SqlDbType.UniqueIdentifier).Value = (object?)bd.DiscountId ?? DBNull.Value;
                        sfaCmd.Parameters.Add("@InstallmentPlan", SqlDbType.NVarChar, 30).Value = string.IsNullOrWhiteSpace(request.InstallmentPlan) ? (object)DBNull.Value : request.InstallmentPlan.Trim();
                        sfaCmd.Parameters.Add("@AssignedAmount", SqlDbType.Decimal).Value = bd.GrossAmount;
                        sfaCmd.Parameters.Add("@DiscountAmount", SqlDbType.Decimal).Value = bd.DiscountAmount;
                        sfaCmd.Parameters.Add("@FinalAmount", SqlDbType.Decimal).Value = bd.NetTotalAmount;
                        sfaCmd.Parameters.Add("@AdmissionDate", SqlDbType.Date).Value = request.AdmissionDate.Date;
                        sfaCmd.Parameters.Add("@FeeStatus", SqlDbType.NVarChar, 30).Value = bd.NetTotalAmount <= 0m ? "waived" : "active";
                        await sfaCmd.ExecuteNonQueryAsync();
                    }

                    // FeeInvoices_FI
                    invoiceId = Guid.NewGuid();
                    invoiceNumber = await NextNumberInTranAsync(conn, tran, request.TenantId, "INV", 4, false);
                    var invDate = request.AdmissionDate.Date;
                    var maxDueDays = 0;
                    foreach (var l in bd.Lines)
                        if (l.DueDays > maxDueDays) maxDueDays = l.DueDays;
                    var invDueDate = invDate.AddDays(Math.Max(0, maxDueDays));

                    using (var invCmd = _dbHelper.CreateCommand("USP_AdmissionEnrollment_Ops", conn))
                    {
                        invCmd.Transaction = tran;
                        invCmd.Parameters.Add("@Action", SqlDbType.NVarChar, 50).Value = "CreateFeeInvoice";
                        invCmd.Parameters.Add("@InvoiceId", SqlDbType.UniqueIdentifier).Value = invoiceId.Value;
                        invCmd.Parameters.Add("@TenantId", SqlDbType.UniqueIdentifier).Value = request.TenantId;
                        invCmd.Parameters.Add("@StudentId", SqlDbType.UniqueIdentifier).Value = studentId;
                        invCmd.Parameters.Add("@InvoiceNumber", SqlDbType.NVarChar, 50).Value = invoiceNumber;
                        invCmd.Parameters.Add("@AdmissionDate", SqlDbType.Date).Value = invDate;
                        invCmd.Parameters.Add("@DueDate", SqlDbType.Date).Value = invDueDate;
                        invCmd.Parameters.Add("@Subtotal", SqlDbType.Decimal).Value = bd.GrossAmount + bd.LateFeeAmount;
                        invCmd.Parameters.Add("@DiscountAmount", SqlDbType.Decimal).Value = bd.DiscountAmount;
                        invCmd.Parameters.Add("@TaxAmount", SqlDbType.Decimal).Value = bd.TaxAmount;
                        invCmd.Parameters.Add("@FinalAmount", SqlDbType.Decimal).Value = bd.NetTotalAmount;
                        invCmd.Parameters.Add("@InvoiceStatus", SqlDbType.NVarChar, 20).Value = bd.NetTotalAmount <= 0m ? "paid" : "pending";
                        invCmd.Parameters.Add("@InvoiceNotes", SqlDbType.NVarChar, -1).Value =
                            $"{(request.IsReadmission ? "Readmission" : "Admission")} Fee ({bd.FeeStructureName})" +
                            (string.IsNullOrWhiteSpace(request.FeeOverrideReason) ? "" : $" | Override: {request.FeeOverrideReason}");
                        invCmd.Parameters.Add("@InvoiceType", SqlDbType.NVarChar, 50).Value = request.IsReadmission ? "readmission" : "admission";
                        invCmd.Parameters.Add("@BillingPeriod", SqlDbType.NVarChar, 50).Value = app.AcademicYearName ?? DateTime.Today.Year.ToString();
                        await invCmd.ExecuteNonQueryAsync();
                    }

                    // Immutable FeeInvoiceItems_FII rows
                    foreach (var line in bd.Lines)
                    {
                        using var fiiCmd = _dbHelper.CreateCommand("USP_AdmissionEnrollment_Ops", conn);
                        fiiCmd.Transaction = tran;
                        fiiCmd.Parameters.Add("@Action", SqlDbType.NVarChar, 50).Value = "CreateFeeInvoiceItem";
                        fiiCmd.Parameters.Add("@InvoiceItemId", SqlDbType.UniqueIdentifier).Value = Guid.NewGuid();
                        fiiCmd.Parameters.Add("@InvoiceId", SqlDbType.UniqueIdentifier).Value = invoiceId.Value;
                        fiiCmd.Parameters.Add("@FeeCategoryId", SqlDbType.UniqueIdentifier).Value = line.FeeCategoryId;
                        fiiCmd.Parameters.Add("@ItemDescription", SqlDbType.NVarChar, 255).Value = line.FeeHeadName;
                        fiiCmd.Parameters.Add("@UnitAmount", SqlDbType.Decimal).Value = line.GrossAmount;
                        fiiCmd.Parameters.Add("@DiscountAmount", SqlDbType.Decimal).Value = line.DiscountAmount;
                        fiiCmd.Parameters.Add("@TaxAmount", SqlDbType.Decimal).Value = line.TaxAmount;
                        fiiCmd.Parameters.Add("@FinalAmount", SqlDbType.Decimal).Value = line.NetAmount;
                        await fiiCmd.ExecuteNonQueryAsync();
                    }

                    if (bd.LateFeeAmount > 0m && bd.Lines.Count > 0)
                    {
                        using var lateCmd = _dbHelper.CreateCommand("USP_AdmissionEnrollment_Ops", conn);
                        lateCmd.Transaction = tran;
                        lateCmd.Parameters.Add("@Action", SqlDbType.NVarChar, 50).Value = "CreateFeeInvoiceItem";
                        lateCmd.Parameters.Add("@InvoiceItemId", SqlDbType.UniqueIdentifier).Value = Guid.NewGuid();
                        lateCmd.Parameters.Add("@InvoiceId", SqlDbType.UniqueIdentifier).Value = invoiceId.Value;
                        lateCmd.Parameters.Add("@FeeCategoryId", SqlDbType.UniqueIdentifier).Value = bd.Lines[0].FeeCategoryId;
                        lateCmd.Parameters.Add("@ItemDescription", SqlDbType.NVarChar, 255).Value = "Late Fee Charges";
                        lateCmd.Parameters.Add("@UnitAmount", SqlDbType.Decimal).Value = bd.LateFeeAmount;
                        lateCmd.Parameters.Add("@DiscountAmount", SqlDbType.Decimal).Value = 0m;
                        lateCmd.Parameters.Add("@TaxAmount", SqlDbType.Decimal).Value = 0m;
                        lateCmd.Parameters.Add("@FinalAmount", SqlDbType.Decimal).Value = bd.LateFeeAmount;
                        await lateCmd.ExecuteNonQueryAsync();
                    }
                }

                // 7. Payment Processing inside the EXACT SAME Transaction
                if (request.SimulatePaymentFailure)
                {
                    throw new InvalidOperationException("Payment processing failed: entire admission enrollment transaction was safely rolled back.");
                }

                if (request.PaidAmount > 0m && request.PaymentMethodId.HasValue && request.PaymentMethodId.Value != Guid.Empty)
                {
                    using var payCmd = _dbHelper.CreateCommand("USP_ProcessStudentPayment", conn);
                    payCmd.Transaction = tran;
                    payCmd.Parameters.Add("@TenantId", SqlDbType.UniqueIdentifier).Value = request.TenantId;
                    payCmd.Parameters.Add("@StudentId", SqlDbType.UniqueIdentifier).Value = studentId;
                    payCmd.Parameters.Add("@PaymentDate", SqlDbType.DateTime2).Value = request.PaymentDate;
                    payCmd.Parameters.Add("@Amount", SqlDbType.Decimal).Value = request.PaidAmount;
                    payCmd.Parameters.Add("@PaymentMethodId", SqlDbType.UniqueIdentifier).Value = request.PaymentMethodId.Value;
                    payCmd.Parameters.Add("@TransactionReference", SqlDbType.NVarChar, 150).Value = (object?)request.TransactionReference ?? DBNull.Value;
                    payCmd.Parameters.Add("@ChequeNumber", SqlDbType.NVarChar, 50).Value = (object?)request.ChequeNumber ?? DBNull.Value;
                    payCmd.Parameters.Add("@BankName", SqlDbType.NVarChar, 100).Value = (object?)request.BankName ?? DBNull.Value;
                    payCmd.Parameters.Add("@ChequeDate", SqlDbType.Date).Value = (object?)request.ChequeDate ?? DBNull.Value;
                    payCmd.Parameters.Add("@Notes", SqlDbType.NVarChar, -1).Value =
                        (object?)request.PaymentNotes ?? $"Admission payment for {app.AA_ApplicationNumber}";
                    payCmd.Parameters.Add("@CreatedBy", SqlDbType.UniqueIdentifier).Value = request.PerformedBy;
                    payCmd.Parameters.Add("@SelectedInvoiceIds", SqlDbType.NVarChar, -1).Value =
                        invoiceId.HasValue ? invoiceId.Value.ToString() : DBNull.Value;

                    using var rp = await payCmd.ExecuteReaderAsync();
                    if (await rp.ReadAsync())
                    {
                        paymentId = rp.GetGuid(rp.GetOrdinal("PaymentId"));
                        receiptNumber = rp["ReceiptNumber"]?.ToString();
                        advanceCredited = rp["AdvanceCredited"] == DBNull.Value ? 0m : Convert.ToDecimal(rp["AdvanceCredited"]);
                    }
                }

                // 8. Link Gateway Order if used
                if (request.GatewayOrderId.HasValue && request.GatewayOrderId.Value != Guid.Empty)
                {
                    using var pgoCmd = _dbHelper.CreateCommand("USP_AdmissionEnrollment_Ops", conn);
                    pgoCmd.Transaction = tran;
                    pgoCmd.Parameters.Add("@Action", SqlDbType.NVarChar, 50).Value = "LinkGatewayOrderPaid";
                    pgoCmd.Parameters.Add("@OrderId", SqlDbType.UniqueIdentifier).Value = request.GatewayOrderId.Value;
                    pgoCmd.Parameters.Add("@StudentId", SqlDbType.UniqueIdentifier).Value = studentId;
                    pgoCmd.Parameters.Add("@PaymentId", SqlDbType.UniqueIdentifier).Value = (object?)paymentId ?? DBNull.Value;
                    await pgoCmd.ExecuteNonQueryAsync();
                }

                // 9. Update Admission Application as Enrolled cleanly
                using (var appUpd = _dbHelper.CreateCommand("USP_AdmissionEnrollment_Ops", conn))
                {
                    appUpd.Transaction = tran;
                    appUpd.Parameters.Add("@Action", SqlDbType.NVarChar, 50).Value = "FinalizeApplicationEnrolled";
                    appUpd.Parameters.Add("@ApplicationId", SqlDbType.UniqueIdentifier).Value = request.ApplicationId;
                    appUpd.Parameters.Add("@StudentId", SqlDbType.UniqueIdentifier).Value = studentId;
                    appUpd.Parameters.Add("@BatchId", SqlDbType.UniqueIdentifier).Value = (object?)request.BatchId ?? DBNull.Value;
                    appUpd.Parameters.Add("@SectionId", SqlDbType.UniqueIdentifier).Value = (object?)request.SectionId ?? DBNull.Value;
                    appUpd.Parameters.Add("@ClassId", SqlDbType.UniqueIdentifier).Value = (object?)request.ClassId ?? DBNull.Value;
                    appUpd.Parameters.Add("@CourseId", SqlDbType.UniqueIdentifier).Value = (object?)request.CourseId ?? DBNull.Value;
                    appUpd.Parameters.Add("@PerformedBy", SqlDbType.UniqueIdentifier).Value = request.PerformedBy;
                    await appUpd.ExecuteNonQueryAsync();
                }

                // 10. Audit Log
                var auditPayload = JsonSerializer.Serialize(new
                {
                    ApplicationNumber = app.AA_ApplicationNumber,
                    AdmissionType = request.IsReadmission ? "Readmission" : "New Admission",
                    StudentId = studentId,
                    AdmissionNumber = admissionNumber,
                    EnrollmentId = enrollmentId,
                    EnrollmentNumber = enrollmentNumber,
                    InvoiceNumber = invoiceNumber,
                    ReceiptNumber = receiptNumber,
                    PaidAmount = request.PaidAmount,
                    FeeOverrideReason = request.FeeOverrideReason
                });
                await InsertAuditLogInTranAsync(conn, tran, request.TenantId, request.PerformedBy,
                    request.IsReadmission ? "READMISSION_ENROLLED" : "ADMISSION_ENROLLED",
                    "AdmissionApplication", request.ApplicationId, currentAppStatus, auditPayload);

                await tran.CommitAsync();

                return new AtomicAdmissionEnrollmentResult
                {
                    StudentId = studentId,
                    StudentCode = studentCode,
                    AdmissionNumber = admissionNumber,
                    EnrollmentId = enrollmentId,
                    EnrollmentNumber = enrollmentNumber,
                    InvoiceId = invoiceId,
                    InvoiceNumber = invoiceNumber,
                    PaymentId = paymentId,
                    ReceiptNumber = receiptNumber,
                    AdvanceCredited = advanceCredited,
                    GeneratedPortalPassword = generatedPortalPassword
                };
            }
            catch
            {
                try { await tran.RollbackAsync(); } catch { }
                throw;
            }
        }

        public async Task<(bool Success, string Message)> WithdrawAdmissionOrEnrollmentAsync(
            Guid tenantId, Guid? applicationId, Guid? enrollmentId, string reason,
            bool issueRefund, Guid? refundMethodId, Guid performedBy)
        {
            using var conn = _dbHelper.GetConnection();
            await conn.OpenAsync();
            using var tran = conn.BeginTransaction(IsolationLevel.ReadCommitted);

            try
            {
                Guid? resolvedAppId = applicationId;
                Guid? resolvedEnrId = enrollmentId;
                Guid? studentId = null;
                Guid? batchId = null;
                decimal paidTotal = 0m;

                if (resolvedAppId.HasValue && resolvedAppId.Value != Guid.Empty)
                {
                    using var q = _dbHelper.CreateCommand("USP_AdmissionEnrollment_Ops", conn);
                    q.Transaction = tran;
                    q.Parameters.Add("@Action", SqlDbType.NVarChar, 50).Value = "GetApplicationForWithdraw";
                    q.Parameters.Add("@ApplicationId", SqlDbType.UniqueIdentifier).Value = resolvedAppId.Value;
                    q.Parameters.Add("@TenantId", SqlDbType.UniqueIdentifier).Value = tenantId;
                    using var r = await q.ExecuteReaderAsync();
                    if (!await r.ReadAsync()) return (false, "Application not found.");
                    studentId = r.IsDBNull(0) ? null : r.GetGuid(0);
                    if (!r.IsDBNull(1)) batchId = r.GetGuid(1);
                }

                // Release Seat Capacity
                if (studentId.HasValue && batchId.HasValue)
                {
                    using var rel = _dbHelper.CreateCommand("USP_AdmissionEnrollment_Ops", conn);
                    rel.Transaction = tran;
                    rel.Parameters.Add("@Action", SqlDbType.NVarChar, 50).Value = "ReleaseBatchSeat";
                    rel.Parameters.Add("@StudentId", SqlDbType.UniqueIdentifier).Value = studentId.Value;
                    rel.Parameters.Add("@BatchId", SqlDbType.UniqueIdentifier).Value = batchId.Value;
                    await rel.ExecuteNonQueryAsync();
                }

                // Cancel Pending Fee Invoices & Reversal/Refund Payments on Admission Invoice if requested
                if (studentId.HasValue)
                {
                    using (var cancelInv = _dbHelper.CreateCommand("USP_AdmissionEnrollment_Ops", conn))
                    {
                        cancelInv.Transaction = tran;
                        cancelInv.Parameters.Add("@Action", SqlDbType.NVarChar, 50).Value = "CancelPendingAdmissionInvoices";
                        cancelInv.Parameters.Add("@TenantId", SqlDbType.UniqueIdentifier).Value = tenantId;
                        cancelInv.Parameters.Add("@StudentId", SqlDbType.UniqueIdentifier).Value = studentId.Value;
                        cancelInv.Parameters.Add("@Reason", SqlDbType.NVarChar, 500).Value = reason;
                        await cancelInv.ExecuteNonQueryAsync();
                    }

                    if (issueRefund)
                    {
                        using var payIdsCmd = _dbHelper.CreateCommand("USP_AdmissionEnrollment_Ops", conn);
                        payIdsCmd.Transaction = tran;
                        payIdsCmd.Parameters.Add("@Action", SqlDbType.NVarChar, 50).Value = "GetCompletedAdmissionPayments";
                        payIdsCmd.Parameters.Add("@TenantId", SqlDbType.UniqueIdentifier).Value = tenantId;
                        payIdsCmd.Parameters.Add("@StudentId", SqlDbType.UniqueIdentifier).Value = studentId.Value;

                        var payList = new List<(Guid PayId, decimal Amt)>();
                        using (var rp = await payIdsCmd.ExecuteReaderAsync())
                        {
                            while (await rp.ReadAsync())
                                payList.Add((rp.GetGuid(0), rp.GetDecimal(1)));
                        }

                        foreach (var (payId, amt) in payList)
                        {
                            paidTotal += amt;
                            using var refundCmd = _dbHelper.CreateCommand("USP_AdmissionEnrollment_Ops", conn);
                            refundCmd.Transaction = tran;
                            refundCmd.Parameters.Add("@Action", SqlDbType.NVarChar, 50).Value = "RefundPayment";
                            refundCmd.Parameters.Add("@PaymentId", SqlDbType.UniqueIdentifier).Value = payId;
                            refundCmd.Parameters.Add("@Reason", SqlDbType.NVarChar, 500).Value = reason;
                            await refundCmd.ExecuteNonQueryAsync();
                        }

                        if (payList.Count > 0)
                        {
                            using var revInv = _dbHelper.CreateCommand("USP_AdmissionEnrollment_Ops", conn);
                            revInv.Transaction = tran;
                            revInv.Parameters.Add("@Action", SqlDbType.NVarChar, 50).Value = "CancelRefundedInvoices";
                            revInv.Parameters.Add("@TenantId", SqlDbType.UniqueIdentifier).Value = tenantId;
                            revInv.Parameters.Add("@StudentId", SqlDbType.UniqueIdentifier).Value = studentId.Value;
                            revInv.Parameters.Add("@Reason", SqlDbType.NVarChar, 500).Value = reason;
                            await revInv.ExecuteNonQueryAsync();
                        }
                    }

                    using var sfaCancel = _dbHelper.CreateCommand("USP_AdmissionEnrollment_Ops", conn);
                    sfaCancel.Transaction = tran;
                    sfaCancel.Parameters.Add("@Action", SqlDbType.NVarChar, 50).Value = "CancelActiveFeeAssignments";
                    sfaCancel.Parameters.Add("@StudentId", SqlDbType.UniqueIdentifier).Value = studentId.Value;
                    await sfaCancel.ExecuteNonQueryAsync();
                }

                if (resolvedAppId.HasValue && resolvedAppId.Value != Guid.Empty)
                {
                    using var cancelApp = _dbHelper.CreateCommand("USP_AdmissionEnrollment_Ops", conn);
                    cancelApp.Transaction = tran;
                    cancelApp.Parameters.Add("@Action", SqlDbType.NVarChar, 50).Value = "CancelApplication";
                    cancelApp.Parameters.Add("@ApplicationId", SqlDbType.UniqueIdentifier).Value = resolvedAppId.Value;
                    cancelApp.Parameters.Add("@Reason", SqlDbType.NVarChar, 500).Value = reason;
                    await cancelApp.ExecuteNonQueryAsync();
                }

                await InsertAuditLogInTranAsync(conn, tran, tenantId, performedBy, "ADMISSION_WITHDRAWN",
                    resolvedAppId.HasValue ? "AdmissionApplication" : "Enrollment",
                    resolvedAppId ?? resolvedEnrId ?? Guid.Empty,
                    null,
                    JsonSerializer.Serialize(new { Reason = reason, SeatReleased = batchId.HasValue, RefundIssued = issueRefund, RefundAmount = paidTotal }));

                await tran.CommitAsync();
                return (true, issueRefund && paidTotal > 0
                    ? $"Admission withdrawn, seat released, and refund of ₹{paidTotal:N2} recorded cleanly."
                    : "Admission/Enrollment withdrawn and seat released cleanly.");
            }
            catch (Exception ex)
            {
                try { await tran.RollbackAsync(); } catch { }
                return (false, ex.Message);
            }
        }

        public async Task WriteAuditLogAsync(
            Guid tenantId, Guid? userId, string action, string entityType, Guid entityId,
            string? oldValuesJson, string? newValuesJson, string? ipAddress = null, string? userAgent = null)
        {
            using var conn = _dbHelper.GetConnection();
            await conn.OpenAsync();
            await InsertAuditLogInTranAsync(conn, null, tenantId, userId, action, entityType, entityId, oldValuesJson, newValuesJson, ipAddress, userAgent);
        }

        public async Task<PaymentGatewayOrderRecord> CreateOrGetGatewayOrderAsync(
            Guid tenantId, Guid? applicationId, Guid? studentId, decimal amount, string idempotencyKey, string signature)
        {
            var orderId = Guid.NewGuid();
            var orderNo = $"ORD-{DateTime.UtcNow:yyyyMMdd}-{orderId.ToString("N")[..8].ToUpperInvariant()}";

            using var conn = _dbHelper.GetConnection();
            using var cmd = _dbHelper.CreateCommand("USP_PaymentGatewayOrders_PGO", conn);
            cmd.Parameters.Add("@Action", SqlDbType.NVarChar, 30).Value = "CreateOrGet";
            cmd.Parameters.Add("@PGO_Id", SqlDbType.UniqueIdentifier).Value = orderId;
            cmd.Parameters.Add("@PGO_TenantId", SqlDbType.UniqueIdentifier).Value = tenantId;
            cmd.Parameters.Add("@PGO_OrderNumber", SqlDbType.NVarChar, 60).Value = orderNo;
            cmd.Parameters.Add("@PGO_IdempotencyKey", SqlDbType.NVarChar, 100).Value = idempotencyKey;
            cmd.Parameters.Add("@PGO_ApplicationId", SqlDbType.UniqueIdentifier).Value = (object?)applicationId ?? DBNull.Value;
            cmd.Parameters.Add("@PGO_StudentId", SqlDbType.UniqueIdentifier).Value = (object?)studentId ?? DBNull.Value;
            cmd.Parameters.Add("@PGO_Amount", SqlDbType.Decimal).Value = amount;
            cmd.Parameters.Add("@PGO_Signature", SqlDbType.NVarChar, 200).Value = signature;
            await conn.OpenAsync();
            using var r = await cmd.ExecuteReaderAsync();
            if (await r.ReadAsync()) return MapGatewayOrder(r);

            throw new InvalidOperationException("Failed to create payment gateway order.");
        }

        public async Task<PaymentGatewayOrderRecord?> GetGatewayOrderByNumberAsync(Guid tenantId, string orderNumber)
        {
            using var conn = _dbHelper.GetConnection();
            using var cmd = _dbHelper.CreateCommand("USP_PaymentGatewayOrders_PGO", conn);
            cmd.Parameters.Add("@Action", SqlDbType.NVarChar, 30).Value = "GetByOrderNumber";
            cmd.Parameters.Add("@PGO_OrderNumber", SqlDbType.NVarChar, 60).Value = orderNumber;
            cmd.Parameters.Add("@PGO_TenantId", SqlDbType.UniqueIdentifier).Value = tenantId;
            await conn.OpenAsync();
            using var r = await cmd.ExecuteReaderAsync();
            return await r.ReadAsync() ? MapGatewayOrder(r) : null;
        }

        public async Task<bool> UpdateGatewayOrderCallbackAsync(
            Guid tenantId, string orderNumber, string status, string? gatewayTransactionId,
            string? signature, string? errorMessage, string? webhookPayload, Guid? linkedPaymentId = null)
        {
            using var conn = _dbHelper.GetConnection();
            using var cmd = _dbHelper.CreateCommand("USP_PaymentGatewayOrders_PGO", conn);
            cmd.Parameters.Add("@Action", SqlDbType.NVarChar, 30).Value = "UpdateCallback";
            cmd.Parameters.Add("@PGO_OrderNumber", SqlDbType.NVarChar, 60).Value = orderNumber;
            cmd.Parameters.Add("@PGO_TenantId", SqlDbType.UniqueIdentifier).Value = tenantId;
            cmd.Parameters.Add("@PGO_Status", SqlDbType.NVarChar, 30).Value = status;
            cmd.Parameters.Add("@PGO_GatewayTransactionId", SqlDbType.NVarChar, 120).Value = (object?)gatewayTransactionId ?? DBNull.Value;
            cmd.Parameters.Add("@PGO_Signature", SqlDbType.NVarChar, 200).Value = (object?)signature ?? DBNull.Value;
            cmd.Parameters.Add("@PGO_ErrorMessage", SqlDbType.NVarChar, 500).Value = (object?)errorMessage ?? DBNull.Value;
            cmd.Parameters.Add("@PGO_WebhookPayload", SqlDbType.NVarChar, -1).Value = (object?)webhookPayload ?? DBNull.Value;
            cmd.Parameters.Add("@PGO_PaymentId", SqlDbType.UniqueIdentifier).Value = (object?)linkedPaymentId ?? DBNull.Value;
            await conn.OpenAsync();
            var res = await cmd.ExecuteScalarAsync();
            return res != null && Convert.ToInt32(res) > 0;
        }

        private async Task<string> NextNumberInTranAsync(SqlConnection conn, SqlTransaction tran, Guid tenantId, string prefix, int padLength, bool shortYear)
        {
            using var cmd = _dbHelper.CreateCommand("USP_NextDocumentNumber", conn);
            cmd.Transaction = tran;
            cmd.Parameters.Add("@TenantId", SqlDbType.UniqueIdentifier).Value = tenantId;
            cmd.Parameters.Add("@Prefix", SqlDbType.NVarChar, 20).Value = prefix;
            cmd.Parameters.Add("@PadLength", SqlDbType.Int).Value = padLength;
            cmd.Parameters.Add("@UseShortYear", SqlDbType.Bit).Value = shortYear;
            var outParam = new SqlParameter("@NextNumber", SqlDbType.NVarChar, 60) { Direction = ParameterDirection.Output };
            cmd.Parameters.Add(outParam);
            await cmd.ExecuteNonQueryAsync();
            return outParam.Value?.ToString() ?? $"{prefix}-{DateTime.UtcNow:yyyy}-0001";
        }

        private async Task InsertAuditLogInTranAsync(
            SqlConnection conn, SqlTransaction? tran, Guid tenantId, Guid? userId,
            string action, string entityType, Guid entityId, string? oldValues, string? newValues,
            string? ipAddress = null, string? userAgent = null)
        {
            using var cmd = _dbHelper.CreateCommand("USP_AuditLogs_AL", conn);
            if (tran != null) cmd.Transaction = tran;
            cmd.Parameters.Add("@Action", SqlDbType.NVarChar, 30).Value = "Insert";
            cmd.Parameters.Add("@AL_Id", SqlDbType.UniqueIdentifier).Value = Guid.NewGuid();
            cmd.Parameters.Add("@AL_TenantId", SqlDbType.UniqueIdentifier).Value = tenantId;
            cmd.Parameters.Add("@AL_UserId", SqlDbType.UniqueIdentifier).Value = userId.HasValue && userId.Value != Guid.Empty ? userId.Value : DBNull.Value;
            cmd.Parameters.Add("@AL_Action", SqlDbType.NVarChar, 100).Value = action;
            cmd.Parameters.Add("@AL_EntityType", SqlDbType.NVarChar, 100).Value = entityType;
            cmd.Parameters.Add("@AL_EntityId", SqlDbType.UniqueIdentifier).Value = entityId;
            var oldJson = string.IsNullOrWhiteSpace(oldValues)
                ? null
                : (oldValues.TrimStart().StartsWith("{") || oldValues.TrimStart().StartsWith("[")
                    ? oldValues
                    : JsonSerializer.Serialize(new { value = oldValues }));
            var newJson = string.IsNullOrWhiteSpace(newValues)
                ? null
                : (newValues.TrimStart().StartsWith("{") || newValues.TrimStart().StartsWith("[")
                    ? newValues
                    : JsonSerializer.Serialize(new { value = newValues }));

            cmd.Parameters.Add("@AL_OldValues", SqlDbType.NVarChar, -1).Value = (object?)oldJson ?? DBNull.Value;
            cmd.Parameters.Add("@AL_NewValues", SqlDbType.NVarChar, -1).Value = (object?)newJson ?? DBNull.Value;
            cmd.Parameters.Add("@AL_IpAddress", SqlDbType.NVarChar, 64).Value = (object?)ipAddress ?? DBNull.Value;
            cmd.Parameters.Add("@AL_UserAgent", SqlDbType.NVarChar, 500).Value = (object?)userAgent ?? DBNull.Value;
            await cmd.ExecuteNonQueryAsync();
        }

        private void AddParams(SqlCommand cmd, AdmissionApplication a)
        {
            cmd.Parameters.Add("@AA_Id", SqlDbType.UniqueIdentifier).Value = a.AA_Id != Guid.Empty ? a.AA_Id : Guid.NewGuid();
            cmd.Parameters.Add("@AA_TenantId", SqlDbType.UniqueIdentifier).Value = a.AA_TenantId != Guid.Empty ? (object)a.AA_TenantId : DBNull.Value;
            cmd.Parameters.Add("@AA_BranchId", SqlDbType.UniqueIdentifier).Value = a.AA_BranchId != Guid.Empty ? (object)a.AA_BranchId : DBNull.Value;
            cmd.Parameters.Add("@AA_ApplicationNumber", SqlDbType.NVarChar, 50).Value = (object?)a.AA_ApplicationNumber ?? DBNull.Value;
            cmd.Parameters.Add("@AA_FirstName", SqlDbType.NVarChar, 100).Value = a.AA_FirstName ?? "";
            cmd.Parameters.Add("@AA_MiddleName", SqlDbType.NVarChar, 100).Value = (object?)a.AA_MiddleName ?? DBNull.Value;
            cmd.Parameters.Add("@AA_LastName", SqlDbType.NVarChar, 100).Value = a.AA_LastName ?? "";
            cmd.Parameters.Add("@AA_DateOfBirth", SqlDbType.Date).Value = (object?)a.AA_DateOfBirth ?? DBNull.Value;
            cmd.Parameters.Add("@AA_Gender", SqlDbType.NVarChar, 20).Value = (object?)a.AA_Gender ?? DBNull.Value;
            cmd.Parameters.Add("@AA_BloodGroup", SqlDbType.NVarChar, 10).Value = (object?)a.AA_BloodGroup ?? DBNull.Value;
            cmd.Parameters.Add("@AA_Nationality", SqlDbType.NVarChar, 50).Value = (object?)a.AA_Nationality ?? DBNull.Value;
            cmd.Parameters.Add("@AA_Category", SqlDbType.NVarChar, 50).Value = (object?)a.AA_Category ?? DBNull.Value;
            cmd.Parameters.Add("@AA_Religion", SqlDbType.NVarChar, 50).Value = (object?)a.AA_Religion ?? DBNull.Value;
            cmd.Parameters.Add("@AA_AadhaarNumber", SqlDbType.NVarChar, 30).Value = (object?)a.AA_AadhaarNumber ?? DBNull.Value;
            cmd.Parameters.Add("@AA_EmergencyContactName", SqlDbType.NVarChar, 100).Value = (object?)a.AA_EmergencyContactName ?? DBNull.Value;
            cmd.Parameters.Add("@AA_EmergencyContactPhone", SqlDbType.NVarChar, 30).Value = (object?)a.AA_EmergencyContactPhone ?? DBNull.Value;
            cmd.Parameters.Add("@AA_Email", SqlDbType.NVarChar, 255).Value = (object?)a.AA_Email ?? DBNull.Value;
            cmd.Parameters.Add("@AA_Phone", SqlDbType.NVarChar, 30).Value = a.AA_Phone ?? "";

            // Parent details
            cmd.Parameters.Add("@AA_FatherName", SqlDbType.NVarChar, 100).Value = (object?)a.AA_FatherName ?? DBNull.Value;
            cmd.Parameters.Add("@AA_FatherPhone", SqlDbType.NVarChar, 30).Value = (object?)a.AA_FatherPhone ?? DBNull.Value;
            cmd.Parameters.Add("@AA_FatherOccupation", SqlDbType.NVarChar, 100).Value = (object?)a.AA_FatherOccupation ?? DBNull.Value;
            cmd.Parameters.Add("@AA_FatherEmail", SqlDbType.NVarChar, 255).Value = (object?)a.AA_FatherEmail ?? DBNull.Value;
            cmd.Parameters.Add("@AA_MotherName", SqlDbType.NVarChar, 100).Value = (object?)a.AA_MotherName ?? DBNull.Value;
            cmd.Parameters.Add("@AA_MotherPhone", SqlDbType.NVarChar, 30).Value = (object?)a.AA_MotherPhone ?? DBNull.Value;
            cmd.Parameters.Add("@AA_MotherOccupation", SqlDbType.NVarChar, 100).Value = (object?)a.AA_MotherOccupation ?? DBNull.Value;
            cmd.Parameters.Add("@AA_MotherEmail", SqlDbType.NVarChar, 255).Value = (object?)a.AA_MotherEmail ?? DBNull.Value;
            cmd.Parameters.Add("@AA_GuardianName", SqlDbType.NVarChar, 100).Value = (object?)a.AA_GuardianName ?? DBNull.Value;
            cmd.Parameters.Add("@AA_GuardianPhone", SqlDbType.NVarChar, 30).Value = (object?)a.AA_GuardianPhone ?? DBNull.Value;
            cmd.Parameters.Add("@AA_GuardianRelation", SqlDbType.NVarChar, 50).Value = (object?)a.AA_GuardianRelation ?? DBNull.Value;
            cmd.Parameters.Add("@AA_GuardianEmail", SqlDbType.NVarChar, 255).Value = (object?)a.AA_GuardianEmail ?? DBNull.Value;
            cmd.Parameters.Add("@AA_GuardianOccupation", SqlDbType.NVarChar, 100).Value = (object?)a.AA_GuardianOccupation ?? DBNull.Value;

            // Current & Permanent Address
            cmd.Parameters.Add("@AA_AddressLine1", SqlDbType.NVarChar, 255).Value = (object?)a.AA_AddressLine1 ?? DBNull.Value;
            cmd.Parameters.Add("@AA_AddressLine2", SqlDbType.NVarChar, 255).Value = (object?)a.AA_AddressLine2 ?? DBNull.Value;
            cmd.Parameters.Add("@AA_City", SqlDbType.NVarChar, 100).Value = (object?)a.AA_City ?? DBNull.Value;
            cmd.Parameters.Add("@AA_State", SqlDbType.NVarChar, 100).Value = (object?)a.AA_State ?? DBNull.Value;
            cmd.Parameters.Add("@AA_PostalCode", SqlDbType.NVarChar, 20).Value = (object?)a.AA_PostalCode ?? DBNull.Value;
            cmd.Parameters.Add("@AA_Country", SqlDbType.NVarChar, 100).Value = (object?)a.AA_Country ?? DBNull.Value;
            cmd.Parameters.Add("@AA_SameAsCurrentAddress", SqlDbType.Bit).Value = a.AA_SameAsCurrentAddress;
            cmd.Parameters.Add("@AA_PermAddressLine1", SqlDbType.NVarChar, 255).Value = (object?)a.AA_PermAddressLine1 ?? DBNull.Value;
            cmd.Parameters.Add("@AA_PermAddressLine2", SqlDbType.NVarChar, 255).Value = (object?)a.AA_PermAddressLine2 ?? DBNull.Value;
            cmd.Parameters.Add("@AA_PermCity", SqlDbType.NVarChar, 100).Value = (object?)a.AA_PermCity ?? DBNull.Value;
            cmd.Parameters.Add("@AA_PermState", SqlDbType.NVarChar, 100).Value = (object?)a.AA_PermState ?? DBNull.Value;
            cmd.Parameters.Add("@AA_PermPostalCode", SqlDbType.NVarChar, 20).Value = (object?)a.AA_PermPostalCode ?? DBNull.Value;
            cmd.Parameters.Add("@AA_PermCountry", SqlDbType.NVarChar, 100).Value = (object?)a.AA_PermCountry ?? DBNull.Value;

            // Previous Academic Record
            cmd.Parameters.Add("@AA_PreviousSchool", SqlDbType.NVarChar, 255).Value = (object?)a.AA_PreviousSchool ?? DBNull.Value;
            cmd.Parameters.Add("@AA_PreviousBoard", SqlDbType.NVarChar, 100).Value = (object?)a.AA_PreviousBoard ?? DBNull.Value;
            cmd.Parameters.Add("@AA_PreviousGrade", SqlDbType.NVarChar, 50).Value = (object?)a.AA_PreviousGrade ?? DBNull.Value;
            cmd.Parameters.Add("@AA_PreviousMarks", SqlDbType.NVarChar, 50).Value = (object?)a.AA_PreviousMarks ?? DBNull.Value;
            cmd.Parameters.Add("@AA_TransferCertificateNumber", SqlDbType.NVarChar, 100).Value = (object?)a.AA_TransferCertificateNumber ?? DBNull.Value;
            cmd.Parameters.Add("@AA_TransferCertificateDate", SqlDbType.Date).Value = (object?)a.AA_TransferCertificateDate ?? DBNull.Value;

            // Academic Program & Readmission
            cmd.Parameters.Add("@AA_ClassId", SqlDbType.UniqueIdentifier).Value = (object?)a.AA_ClassId ?? DBNull.Value;
            cmd.Parameters.Add("@AA_CourseId", SqlDbType.UniqueIdentifier).Value = (object?)a.AA_CourseId ?? DBNull.Value;
            cmd.Parameters.Add("@AA_AcademicYearId", SqlDbType.UniqueIdentifier).Value = a.AA_AcademicYearId != Guid.Empty ? (object)a.AA_AcademicYearId : DBNull.Value;
            cmd.Parameters.Add("@AA_SectionId", SqlDbType.UniqueIdentifier).Value = (object?)a.AA_SectionId ?? DBNull.Value;
            cmd.Parameters.Add("@AA_BatchId", SqlDbType.UniqueIdentifier).Value = (object?)a.AA_BatchId ?? DBNull.Value;
            cmd.Parameters.Add("@AA_Medium", SqlDbType.NVarChar, 50).Value = (object?)a.AA_Medium ?? DBNull.Value;
            cmd.Parameters.Add("@AA_Stream", SqlDbType.NVarChar, 50).Value = (object?)a.AA_Stream ?? DBNull.Value;
            cmd.Parameters.Add("@AA_ElectiveSubjects", SqlDbType.NVarChar, 500).Value = (object?)a.AA_ElectiveSubjects ?? DBNull.Value;
            cmd.Parameters.Add("@AA_AdmissionType", SqlDbType.NVarChar, 30).Value = string.IsNullOrWhiteSpace(a.AA_AdmissionType) ? "New Admission" : a.AA_AdmissionType;
            cmd.Parameters.Add("@AA_ExistingStudentId", SqlDbType.UniqueIdentifier).Value = (object?)a.AA_ExistingStudentId ?? DBNull.Value;
            cmd.Parameters.Add("@AA_IsDraft", SqlDbType.Bit).Value = a.AA_IsDraft;
            cmd.Parameters.Add("@AA_Status", SqlDbType.NVarChar, 30).Value = a.AA_Status ?? (a.AA_IsDraft ? "Draft" : "Submitted");
            cmd.Parameters.Add("@AA_SubmittedAt", SqlDbType.DateTime2).Value = (object?)a.AA_SubmittedAt ?? DBNull.Value;
            cmd.Parameters.Add("@AA_Notes", SqlDbType.NVarChar, -1).Value = (object?)a.AA_Notes ?? DBNull.Value;

            // Documents & Verification
            cmd.Parameters.Add("@AA_StudentPhotoUrl", SqlDbType.NVarChar, 500).Value = (object?)a.AA_StudentPhotoUrl ?? DBNull.Value;
            cmd.Parameters.Add("@AA_BirthCertificateUrl", SqlDbType.NVarChar, 500).Value = (object?)a.AA_BirthCertificateUrl ?? DBNull.Value;
            cmd.Parameters.Add("@AA_TransferCertificateUrl", SqlDbType.NVarChar, 500).Value = (object?)a.AA_TransferCertificateUrl ?? DBNull.Value;
            cmd.Parameters.Add("@AA_MarksheetUrl", SqlDbType.NVarChar, 500).Value = (object?)a.AA_MarksheetUrl ?? DBNull.Value;
            cmd.Parameters.Add("@AA_NationalIdDocUrl", SqlDbType.NVarChar, 500).Value = (object?)a.AA_NationalIdDocUrl ?? DBNull.Value;
            cmd.Parameters.Add("@AA_DocumentVerificationJson", SqlDbType.NVarChar, -1).Value = (object?)a.AA_DocumentVerificationJson ?? DBNull.Value;

            // Medical & Facilities
            cmd.Parameters.Add("@AA_MedicalConditions", SqlDbType.NVarChar, -1).Value = (object?)a.AA_MedicalConditions ?? DBNull.Value;
            cmd.Parameters.Add("@AA_RequiresTransport", SqlDbType.Bit).Value = a.AA_RequiresTransport;
            cmd.Parameters.Add("@AA_TransportPickupPoint", SqlDbType.NVarChar, 200).Value = (object?)a.AA_TransportPickupPoint ?? DBNull.Value;
            cmd.Parameters.Add("@AA_RequiresHostel", SqlDbType.Bit).Value = a.AA_RequiresHostel;

            // Language & Sibling
            cmd.Parameters.Add("@AA_SecondLanguage", SqlDbType.NVarChar, 100).Value = (object?)a.AA_SecondLanguage ?? DBNull.Value;
            cmd.Parameters.Add("@AA_MotherTongue", SqlDbType.NVarChar, 100).Value = (object?)a.AA_MotherTongue ?? DBNull.Value;
            cmd.Parameters.Add("@AA_HasSibling", SqlDbType.Bit).Value = a.AA_HasSibling;
            cmd.Parameters.Add("@AA_SiblingDetails", SqlDbType.NVarChar, 300).Value = (object?)a.AA_SiblingDetails ?? DBNull.Value;

            // Fee Snapshot & Linkages
            cmd.Parameters.Add("@AA_FeeStructureId", SqlDbType.UniqueIdentifier).Value = (object?)a.AA_FeeStructureId ?? DBNull.Value;
            cmd.Parameters.Add("@AA_DiscountId", SqlDbType.UniqueIdentifier).Value = (object?)a.AA_DiscountId ?? DBNull.Value;
            cmd.Parameters.Add("@AA_GrossAmount", SqlDbType.Decimal).Value = (object?)a.AA_GrossAmount ?? DBNull.Value;
            cmd.Parameters.Add("@AA_DiscountAmount", SqlDbType.Decimal).Value = (object?)a.AA_DiscountAmount ?? DBNull.Value;
            cmd.Parameters.Add("@AA_TaxAmount", SqlDbType.Decimal).Value = (object?)a.AA_TaxAmount ?? DBNull.Value;
            cmd.Parameters.Add("@AA_LateFeeAmount", SqlDbType.Decimal).Value = (object?)a.AA_LateFeeAmount ?? DBNull.Value;
            cmd.Parameters.Add("@AA_NetPayableAmount", SqlDbType.Decimal).Value = (object?)a.AA_NetPayableAmount ?? DBNull.Value;
            cmd.Parameters.Add("@AA_AdmissionPayableAmount", SqlDbType.Decimal).Value = (object?)a.AA_AdmissionPayableAmount ?? DBNull.Value;
            cmd.Parameters.Add("@AA_InstallmentPlan", SqlDbType.NVarChar, 30).Value = (object?)a.AA_InstallmentPlan ?? DBNull.Value;
            cmd.Parameters.Add("@AA_FeeOverrideReason", SqlDbType.NVarChar, 500).Value = (object?)a.AA_FeeOverrideReason ?? DBNull.Value;
            cmd.Parameters.Add("@AA_WaitingListPosition", SqlDbType.Int).Value = (object?)a.AA_WaitingListPosition ?? DBNull.Value;
            cmd.Parameters.Add("@AA_AdmittedStudentId", SqlDbType.UniqueIdentifier).Value = (object?)a.AA_AdmittedStudentId ?? DBNull.Value;
            cmd.Parameters.Add("@AA_EnrollmentId", SqlDbType.UniqueIdentifier).Value = (object?)a.AA_EnrollmentId ?? DBNull.Value;
        }

        private static PaymentGatewayOrderRecord MapGatewayOrder(SqlDataReader r) => new()
        {
            PGO_Id = r.GetGuid(r.GetOrdinal("PGO_Id")),
            PGO_TenantId = r.GetGuid(r.GetOrdinal("PGO_TenantId")),
            PGO_OrderNumber = r["PGO_OrderNumber"] as string ?? "",
            PGO_IdempotencyKey = r["PGO_IdempotencyKey"] as string ?? "",
            PGO_ApplicationId = r["PGO_ApplicationId"] as Guid?,
            PGO_StudentId = r["PGO_StudentId"] as Guid?,
            PGO_Amount = r.GetDecimal(r.GetOrdinal("PGO_Amount")),
            PGO_Status = r["PGO_Status"] as string ?? "created",
            PGO_GatewayTransactionId = r["PGO_GatewayTransactionId"] as string,
            PGO_Signature = r["PGO_Signature"] as string,
            PGO_PaymentId = r["PGO_PaymentId"] as Guid?,
            PGO_ErrorMessage = r["PGO_ErrorMessage"] as string,
            PGO_WebhookPayload = r["PGO_WebhookPayload"] as string,
            PGO_CreatedAt = r.GetDateTime(r.GetOrdinal("PGO_CreatedAt")),
            PGO_UpdatedAt = r.GetDateTime(r.GetOrdinal("PGO_UpdatedAt"))
        };

        private static AdmissionApplication Map(SqlDataReader r) => new()
        {
            AA_Id = r.GetGuid(r.GetOrdinal("AA_Id")),
            AA_TenantId = r.GetGuid(r.GetOrdinal("AA_TenantId")),
            AA_BranchId = r.GetGuid(r.GetOrdinal("AA_BranchId")),
            AA_ApplicationNumber = r["AA_ApplicationNumber"] as string ?? "",
            AA_FirstName = r["AA_FirstName"] as string ?? "",
            AA_MiddleName = HasColumn(r, "AA_MiddleName") ? r["AA_MiddleName"] as string : null,
            AA_LastName = r["AA_LastName"] as string ?? "",
            AA_DateOfBirth = r["AA_DateOfBirth"] as DateTime?,
            AA_Gender = r["AA_Gender"] as string,
            AA_BloodGroup = HasColumn(r, "AA_BloodGroup") ? r["AA_BloodGroup"] as string : null,
            AA_Nationality = HasColumn(r, "AA_Nationality") ? r["AA_Nationality"] as string : null,
            AA_Category = HasColumn(r, "AA_Category") ? r["AA_Category"] as string : null,
            AA_Religion = HasColumn(r, "AA_Religion") ? r["AA_Religion"] as string : null,
            AA_AadhaarNumber = HasColumn(r, "AA_AadhaarNumber") ? r["AA_AadhaarNumber"] as string : null,
            AA_EmergencyContactName = HasColumn(r, "AA_EmergencyContactName") ? r["AA_EmergencyContactName"] as string : null,
            AA_EmergencyContactPhone = HasColumn(r, "AA_EmergencyContactPhone") ? r["AA_EmergencyContactPhone"] as string : null,
            AA_Email = r["AA_Email"] as string,
            AA_Phone = r["AA_Phone"] as string ?? "",

            AA_FatherName = HasColumn(r, "AA_FatherName") ? r["AA_FatherName"] as string : null,
            AA_FatherPhone = HasColumn(r, "AA_FatherPhone") ? r["AA_FatherPhone"] as string : null,
            AA_FatherOccupation = HasColumn(r, "AA_FatherOccupation") ? r["AA_FatherOccupation"] as string : null,
            AA_FatherEmail = HasColumn(r, "AA_FatherEmail") ? r["AA_FatherEmail"] as string : null,
            AA_MotherName = HasColumn(r, "AA_MotherName") ? r["AA_MotherName"] as string : null,
            AA_MotherPhone = HasColumn(r, "AA_MotherPhone") ? r["AA_MotherPhone"] as string : null,
            AA_MotherOccupation = HasColumn(r, "AA_MotherOccupation") ? r["AA_MotherOccupation"] as string : null,
            AA_MotherEmail = HasColumn(r, "AA_MotherEmail") ? r["AA_MotherEmail"] as string : null,
            AA_GuardianName = HasColumn(r, "AA_GuardianName") ? r["AA_GuardianName"] as string : null,
            AA_GuardianPhone = HasColumn(r, "AA_GuardianPhone") ? r["AA_GuardianPhone"] as string : null,
            AA_GuardianRelation = HasColumn(r, "AA_GuardianRelation") ? r["AA_GuardianRelation"] as string : null,
            AA_GuardianEmail = HasColumn(r, "AA_GuardianEmail") ? r["AA_GuardianEmail"] as string : null,
            AA_GuardianOccupation = HasColumn(r, "AA_GuardianOccupation") ? r["AA_GuardianOccupation"] as string : null,

            AA_AddressLine1 = HasColumn(r, "AA_AddressLine1") ? r["AA_AddressLine1"] as string : (HasColumn(r, "AA_CurrentAddress") ? r["AA_CurrentAddress"] as string : null),
            AA_AddressLine2 = HasColumn(r, "AA_AddressLine2") ? r["AA_AddressLine2"] as string : null,
            AA_City = HasColumn(r, "AA_City") ? r["AA_City"] as string : (HasColumn(r, "AA_CurrentCity") ? r["AA_CurrentCity"] as string : null),
            AA_State = HasColumn(r, "AA_State") ? r["AA_State"] as string : (HasColumn(r, "AA_CurrentState") ? r["AA_CurrentState"] as string : null),
            AA_PostalCode = HasColumn(r, "AA_PostalCode") ? r["AA_PostalCode"] as string : (HasColumn(r, "AA_CurrentPinCode") ? r["AA_CurrentPinCode"] as string : null),
            AA_Country = HasColumn(r, "AA_Country") ? r["AA_Country"] as string : (HasColumn(r, "AA_CurrentCountry") ? r["AA_CurrentCountry"] as string : null),
            AA_SameAsCurrentAddress = !HasColumn(r, "AA_SameAsCurrentAddress") || r["AA_SameAsCurrentAddress"] == DBNull.Value || Convert.ToBoolean(r["AA_SameAsCurrentAddress"]),
            AA_PermAddressLine1 = HasColumn(r, "AA_PermAddressLine1") ? r["AA_PermAddressLine1"] as string : (HasColumn(r, "AA_PermanentAddress") ? r["AA_PermanentAddress"] as string : null),
            AA_PermAddressLine2 = HasColumn(r, "AA_PermAddressLine2") ? r["AA_PermAddressLine2"] as string : null,
            AA_PermCity = HasColumn(r, "AA_PermCity") ? r["AA_PermCity"] as string : (HasColumn(r, "AA_PermanentCity") ? r["AA_PermanentCity"] as string : null),
            AA_PermState = HasColumn(r, "AA_PermState") ? r["AA_PermState"] as string : (HasColumn(r, "AA_PermanentState") ? r["AA_PermanentState"] as string : null),
            AA_PermPostalCode = HasColumn(r, "AA_PermPostalCode") ? r["AA_PermPostalCode"] as string : (HasColumn(r, "AA_PermanentPinCode") ? r["AA_PermanentPinCode"] as string : null),
            AA_PermCountry = HasColumn(r, "AA_PermCountry") ? r["AA_PermCountry"] as string : (HasColumn(r, "AA_PermanentCountry") ? r["AA_PermanentCountry"] as string : null),

            AA_PreviousSchool = HasColumn(r, "AA_PreviousSchool") ? r["AA_PreviousSchool"] as string : (HasColumn(r, "AA_PreviousSchoolName") ? r["AA_PreviousSchoolName"] as string : null),
            AA_PreviousBoard = HasColumn(r, "AA_PreviousBoard") ? r["AA_PreviousBoard"] as string : null,
            AA_PreviousGrade = HasColumn(r, "AA_PreviousGrade") ? r["AA_PreviousGrade"] as string : (HasColumn(r, "AA_PreviousClass") ? r["AA_PreviousClass"] as string : null),
            AA_PreviousMarks = HasColumn(r, "AA_PreviousMarks") && r["AA_PreviousMarks"] != DBNull.Value ? r["AA_PreviousMarks"].ToString() : null,
            AA_TransferCertificateNumber = HasColumn(r, "AA_TransferCertificateNumber") ? r["AA_TransferCertificateNumber"] as string : (HasColumn(r, "AA_TransferCertificateNo") ? r["AA_TransferCertificateNo"] as string : null),
            AA_TransferCertificateDate = HasColumn(r, "AA_TransferCertificateDate") ? r["AA_TransferCertificateDate"] as DateTime? : null,

            AA_ClassId = HasColumn(r, "AA_ClassId") && r["AA_ClassId"] != DBNull.Value ? (Guid?)r["AA_ClassId"] : null,
            AA_CourseId = r["AA_CourseId"] as Guid?,
            AA_AcademicYearId = r.GetGuid(r.GetOrdinal("AA_AcademicYearId")),
            AA_SectionId = HasColumn(r, "AA_SectionId") && r["AA_SectionId"] != DBNull.Value ? (Guid?)r["AA_SectionId"] : null,
            AA_BatchId = HasColumn(r, "AA_BatchId") && r["AA_BatchId"] != DBNull.Value ? (Guid?)r["AA_BatchId"] : null,
            AA_Medium = HasColumn(r, "AA_Medium") ? r["AA_Medium"] as string : null,
            AA_Stream = HasColumn(r, "AA_Stream") ? r["AA_Stream"] as string : null,
            AA_ElectiveSubjects = HasColumn(r, "AA_ElectiveSubjects") ? r["AA_ElectiveSubjects"] as string : null,
            AA_AdmissionType = HasColumn(r, "AA_AdmissionType") && r["AA_AdmissionType"] != DBNull.Value ? r["AA_AdmissionType"].ToString()! : "New Admission",
            AA_ExistingStudentId = HasColumn(r, "AA_ExistingStudentId") && r["AA_ExistingStudentId"] != DBNull.Value ? (Guid?)r["AA_ExistingStudentId"] : null,
            AA_IsDraft = HasColumn(r, "AA_IsDraft") && r["AA_IsDraft"] != DBNull.Value && Convert.ToBoolean(r["AA_IsDraft"]),

            AA_Status = r["AA_Status"] as string ?? "Submitted",
            AA_SubmittedAt = r["AA_SubmittedAt"] as DateTime?,
            AA_ReviewedAt = r["AA_ReviewedAt"] as DateTime?,
            AA_ReviewedBy = r["AA_ReviewedBy"] as Guid?,
            AA_Notes = r["AA_Notes"] as string,

            AA_StudentPhotoUrl = HasColumn(r, "AA_StudentPhotoUrl") ? r["AA_StudentPhotoUrl"] as string : (HasColumn(r, "AA_PhotoPath") ? r["AA_PhotoPath"] as string : null),
            AA_BirthCertificateUrl = HasColumn(r, "AA_BirthCertificateUrl") ? r["AA_BirthCertificateUrl"] as string : (HasColumn(r, "AA_BirthCertificateURL") ? r["AA_BirthCertificateURL"] as string : null),
            AA_TransferCertificateUrl = HasColumn(r, "AA_TransferCertificateUrl") ? r["AA_TransferCertificateUrl"] as string : (HasColumn(r, "AA_TransferCertificateURL") ? r["AA_TransferCertificateURL"] as string : null),
            AA_MarksheetUrl = HasColumn(r, "AA_MarksheetUrl") ? r["AA_MarksheetUrl"] as string : (HasColumn(r, "AA_PreviousSchoolMarksheetURL") ? r["AA_PreviousSchoolMarksheetURL"] as string : null),
            AA_NationalIdDocUrl = HasColumn(r, "AA_NationalIdDocUrl") ? r["AA_NationalIdDocUrl"] as string : (HasColumn(r, "AA_AadhaarCardURL") ? r["AA_AadhaarCardURL"] as string : null),
            AA_DocumentVerificationJson = HasColumn(r, "AA_DocumentVerificationJson") ? r["AA_DocumentVerificationJson"] as string : null,

            AA_MedicalConditions = HasColumn(r, "AA_MedicalConditions") ? r["AA_MedicalConditions"] as string : null,
            AA_RequiresTransport = (HasColumn(r, "AA_RequiresTransport") && r["AA_RequiresTransport"] != DBNull.Value && Convert.ToBoolean(r["AA_RequiresTransport"]))
                                   || (HasColumn(r, "AA_TransportRequired") && r["AA_TransportRequired"] != DBNull.Value && Convert.ToBoolean(r["AA_TransportRequired"])),
            AA_TransportPickupPoint = HasColumn(r, "AA_TransportPickupPoint") ? r["AA_TransportPickupPoint"] as string : null,
            AA_RequiresHostel = (HasColumn(r, "AA_RequiresHostel") && r["AA_RequiresHostel"] != DBNull.Value && Convert.ToBoolean(r["AA_RequiresHostel"]))
                                || (HasColumn(r, "AA_HostelRequired") && r["AA_HostelRequired"] != DBNull.Value && Convert.ToBoolean(r["AA_HostelRequired"])),

            AA_SecondLanguage = HasColumn(r, "AA_SecondLanguage") ? r["AA_SecondLanguage"] as string : null,
            AA_MotherTongue = HasColumn(r, "AA_MotherTongue") ? r["AA_MotherTongue"] as string : null,
            AA_HasSibling = HasColumn(r, "AA_HasSibling") && r["AA_HasSibling"] != DBNull.Value && Convert.ToBoolean(r["AA_HasSibling"]),
            AA_SiblingDetails = HasColumn(r, "AA_SiblingDetails") ? r["AA_SiblingDetails"] as string : null,

            AA_FeeStructureId = HasColumn(r, "AA_FeeStructureId") && r["AA_FeeStructureId"] != DBNull.Value ? (Guid?)r["AA_FeeStructureId"] : null,
            AA_DiscountId = HasColumn(r, "AA_DiscountId") && r["AA_DiscountId"] != DBNull.Value ? (Guid?)r["AA_DiscountId"] : null,
            AA_GrossAmount = HasColumn(r, "AA_GrossAmount") && r["AA_GrossAmount"] != DBNull.Value ? Convert.ToDecimal(r["AA_GrossAmount"]) : 0m,
            AA_DiscountAmount = HasColumn(r, "AA_DiscountAmount") && r["AA_DiscountAmount"] != DBNull.Value ? Convert.ToDecimal(r["AA_DiscountAmount"]) : 0m,
            AA_TaxAmount = HasColumn(r, "AA_TaxAmount") && r["AA_TaxAmount"] != DBNull.Value ? Convert.ToDecimal(r["AA_TaxAmount"]) : 0m,
            AA_LateFeeAmount = HasColumn(r, "AA_LateFeeAmount") && r["AA_LateFeeAmount"] != DBNull.Value ? Convert.ToDecimal(r["AA_LateFeeAmount"]) : 0m,
            AA_NetPayableAmount = HasColumn(r, "AA_NetPayableAmount") && r["AA_NetPayableAmount"] != DBNull.Value ? Convert.ToDecimal(r["AA_NetPayableAmount"]) : 0m,
            AA_AdmissionPayableAmount = HasColumn(r, "AA_AdmissionPayableAmount") && r["AA_AdmissionPayableAmount"] != DBNull.Value ? Convert.ToDecimal(r["AA_AdmissionPayableAmount"]) : 0m,
            AA_InstallmentPlan = HasColumn(r, "AA_InstallmentPlan") ? r["AA_InstallmentPlan"] as string : null,
            AA_FeeOverrideReason = HasColumn(r, "AA_FeeOverrideReason") ? r["AA_FeeOverrideReason"] as string : null,
            AA_WaitingListPosition = HasColumn(r, "AA_WaitingListPosition") && r["AA_WaitingListPosition"] != DBNull.Value ? Convert.ToInt32(r["AA_WaitingListPosition"]) : null,
            AA_AdmittedStudentId = HasColumn(r, "AA_AdmittedStudentId") && r["AA_AdmittedStudentId"] != DBNull.Value ? (Guid?)r["AA_AdmittedStudentId"] : null,
            AA_EnrollmentId = HasColumn(r, "AA_EnrollmentId") && r["AA_EnrollmentId"] != DBNull.Value ? (Guid?)r["AA_EnrollmentId"] : null,
            AA_WindowId = HasColumn(r, "AA_AdmissionWindowId") && r["AA_AdmissionWindowId"] != DBNull.Value ? (Guid?)r["AA_AdmissionWindowId"] : (HasColumn(r, "AA_WindowId") && r["AA_WindowId"] != DBNull.Value ? (Guid?)r["AA_WindowId"] : null),
            AA_WindowOverrideUsed = HasColumn(r, "AA_WindowOverrideUsed") && r["AA_WindowOverrideUsed"] != DBNull.Value && Convert.ToBoolean(r["AA_WindowOverrideUsed"]),
            AA_WindowOverrideReason = HasColumn(r, "AA_AdmissionOverrideReason") ? r["AA_AdmissionOverrideReason"] as string : (HasColumn(r, "AA_WindowOverrideReason") ? r["AA_WindowOverrideReason"] as string : null),
            AA_WindowOverrideBy = HasColumn(r, "AA_WindowOverrideBy") && r["AA_WindowOverrideBy"] != DBNull.Value ? (Guid?)r["AA_WindowOverrideBy"] : null,
            AA_WindowOverrideAt = HasColumn(r, "AA_WindowOverrideAt") && r["AA_WindowOverrideAt"] != DBNull.Value ? (DateTime?)r["AA_WindowOverrideAt"] : null,

            AA_CreatedAt = r.GetDateTime(r.GetOrdinal("AA_CreatedAt")),
            AA_UpdatedAt = r.GetDateTime(r.GetOrdinal("AA_UpdatedAt")),

            CourseName = HasColumn(r, "CourseName") ? r["CourseName"] as string : null,
            AcademicYearName = HasColumn(r, "AcademicYearName") ? r["AcademicYearName"] as string : null,
            ClassName = HasColumn(r, "ClassName") ? r["ClassName"] as string : null,
            BranchName = HasColumn(r, "BranchName") ? r["BranchName"] as string : null,
            BatchName = HasColumn(r, "BatchName") ? r["BatchName"] as string : null,
            FeeStructureName = HasColumn(r, "FeeStructureName") ? r["FeeStructureName"] as string : null,
            DiscountName = HasColumn(r, "DiscountName") ? r["DiscountName"] as string : null,
            AdmittedStudentCode = HasColumn(r, "AdmittedStudentCode") ? r["AdmittedStudentCode"] as string : null,
            AdmittedStudentAdmissionNumber = HasColumn(r, "AdmittedStudentAdmissionNumber") ? r["AdmittedStudentAdmissionNumber"] as string : null,
            ExistingStudentAdmissionNumber = HasColumn(r, "ExistingStudentAdmissionNumber") ? r["ExistingStudentAdmissionNumber"] as string : null,
            ExistingStudentCode = HasColumn(r, "ExistingStudentCode") ? r["ExistingStudentCode"] as string : null
        };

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
