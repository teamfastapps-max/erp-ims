using System;
using System.Collections.Generic;
using System.Data;
using System.Data.SqlClient;
using System.Text.Json;
using System.Threading.Tasks;
using IMS.DAL.Common;
using IMS.DAL.Interfaces;
using IMS.Helpers.Constants;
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
            using var cmd = new SqlCommand(@"
SELECT TOP 1
    a.*,
    c.C_Name AS CourseName,
    ay.AY_Name AS AcademicYearName,
    cr.CR_Name AS ClassName,
    b.B_Name AS BranchName,
    bt.BT_Name AS BatchName,
    fs.FS_Name AS FeeStructureName,
    dis.DIS_Name AS DiscountName,
    s.S_StudentCode AS AdmittedStudentCode,
    s.S_AdmissionNumber AS AdmittedStudentAdmissionNumber,
    es.S_AdmissionNumber AS ExistingStudentAdmissionNumber,
    es.S_StudentCode AS ExistingStudentCode
FROM dbo.AdmissionApplications_AA a
LEFT JOIN dbo.Courses_C c ON a.AA_CourseId = c.C_Id
LEFT JOIN dbo.AcademicYears_AY ay ON a.AA_AcademicYearId = ay.AY_Id
LEFT JOIN dbo.Classrooms_CR cr ON a.AA_ClassId = cr.CR_Id
LEFT JOIN dbo.Branches_B b ON a.AA_BranchId = b.B_Id
LEFT JOIN dbo.Batches_BT bt ON a.AA_BatchId = bt.BT_Id
LEFT JOIN dbo.FeeStructures_FS fs ON a.AA_FeeStructureId = fs.FS_Id
LEFT JOIN dbo.Discounts_DIS dis ON a.AA_DiscountId = dis.DIS_Id
LEFT JOIN dbo.Students_S s ON a.AA_AdmittedStudentId = s.S_Id
LEFT JOIN dbo.Students_S es ON a.AA_ExistingStudentId = es.S_Id
WHERE (a.AA_ApplicationNumber = @AppNum OR CAST(a.AA_Id AS NVARCHAR(50)) = @AppNum)
  AND (@Phone IS NULL OR a.AA_Phone = @Phone OR a.AA_FatherPhone = @Phone OR a.AA_MotherPhone = @Phone OR a.AA_GuardianPhone = @Phone);", conn);
            cmd.Parameters.Add("@AppNum", SqlDbType.NVarChar, 50).Value = applicationNumber.Trim();
            cmd.Parameters.Add("@Phone", SqlDbType.NVarChar, 30).Value = string.IsNullOrWhiteSpace(phone) ? DBNull.Value : (object)phone.Trim();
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
            await conn.OpenAsync();

            var cleanAadhaar = (aadhaarNumber ?? string.Empty).Replace(" ", "").Trim();
            var cleanPhone = (phone ?? string.Empty).Trim();
            var cleanFirst = (firstName ?? string.Empty).Trim();
            var cleanLast = (lastName ?? string.Empty).Trim();

            // 1. Check active student profile match (by Aadhaar OR exact Name+DOB+Phone)
            using (var cmdStu = conn.CreateCommand())
            {
                cmdStu.CommandText = @"
SELECT TOP 1 s.S_Id, s.S_FirstName, s.S_LastName, s.S_AdmissionNumber, aa.AA_AadhaarNumber
FROM dbo.Students_S s
LEFT JOIN dbo.AdmissionApplications_AA aa ON aa.AA_AdmittedStudentId = s.S_Id
WHERE s.S_TenantId = @TenantId
  AND s.S_DeletedAt IS NULL
  AND (
      (@Aadhaar <> '' AND REPLACE(ISNULL(aa.AA_AadhaarNumber, ''), ' ', '') = @Aadhaar)
      OR (
          @Dob IS NOT NULL AND @FirstName <> '' AND @LastName <> '' AND @Phone <> ''
          AND LOWER(LTRIM(RTRIM(s.S_FirstName))) = LOWER(@FirstName)
          AND LOWER(LTRIM(RTRIM(s.S_LastName))) = LOWER(@LastName)
          AND CAST(s.S_DateOfBirth AS DATE) = CAST(@Dob AS DATE)
          AND LTRIM(RTRIM(ISNULL(s.S_Phone, ''))) = @Phone
      )
  );";
                cmdStu.Parameters.Add("@TenantId", SqlDbType.UniqueIdentifier).Value = tenantId;
                cmdStu.Parameters.Add("@Aadhaar", SqlDbType.NVarChar, 30).Value = cleanAadhaar;
                cmdStu.Parameters.Add("@FirstName", SqlDbType.NVarChar, 100).Value = cleanFirst;
                cmdStu.Parameters.Add("@LastName", SqlDbType.NVarChar, 100).Value = cleanLast;
                cmdStu.Parameters.Add("@Phone", SqlDbType.NVarChar, 30).Value = cleanPhone;
                cmdStu.Parameters.Add("@Dob", SqlDbType.Date).Value = (object?)dob?.Date ?? DBNull.Value;

                using var r = await cmdStu.ExecuteReaderAsync();
                if (await r.ReadAsync())
                {
                    var stuId = r.GetGuid(0);
                    var admNo = r.IsDBNull(3) ? stuId.ToString("N")[..8] : r.GetString(3);
                    return new DuplicateCheckResult
                    {
                        IsDuplicate = true,
                        ExistingStudentId = stuId,
                        Reason = $"A student profile ({r.GetString(1)} {r.GetString(2)}, Adm# {admNo}) already exists with the same identity details. Please use Readmission instead of creating a duplicate New Admission."
                    };
                }
            }

            // 2. Check open admission applications in the same Academic Year
            using (var cmdApp = conn.CreateCommand())
            {
                cmdApp.CommandText = @"
SELECT TOP 1 AA_Id, AA_ApplicationNumber, AA_Status
FROM dbo.AdmissionApplications_AA
WHERE AA_TenantId = @TenantId
  AND AA_AcademicYearId = @YearId
  AND (@ExcludeId IS NULL OR AA_Id <> @ExcludeId)
  AND UPPER(ISNULL(AA_Status, 'Submitted')) NOT IN ('REJECTED', 'CANCELLED')
  AND (
      (@Aadhaar <> '' AND REPLACE(ISNULL(AA_AadhaarNumber, ''), ' ', '') = @Aadhaar)
      OR (
          @Dob IS NOT NULL AND @FirstName <> '' AND @LastName <> '' AND @Phone <> ''
          AND LOWER(LTRIM(RTRIM(AA_FirstName))) = LOWER(@FirstName)
          AND LOWER(LTRIM(RTRIM(AA_LastName))) = LOWER(@LastName)
          AND CAST(AA_DateOfBirth AS DATE) = CAST(@Dob AS DATE)
          AND LTRIM(RTRIM(ISNULL(AA_Phone, ''))) = @Phone
      )
  );";
                cmdApp.Parameters.Add("@TenantId", SqlDbType.UniqueIdentifier).Value = tenantId;
                cmdApp.Parameters.Add("@YearId", SqlDbType.UniqueIdentifier).Value = academicYearId;
                cmdApp.Parameters.Add("@ExcludeId", SqlDbType.UniqueIdentifier).Value = (object?)excludeApplicationId ?? DBNull.Value;
                cmdApp.Parameters.Add("@Aadhaar", SqlDbType.NVarChar, 30).Value = cleanAadhaar;
                cmdApp.Parameters.Add("@FirstName", SqlDbType.NVarChar, 100).Value = cleanFirst;
                cmdApp.Parameters.Add("@LastName", SqlDbType.NVarChar, 100).Value = cleanLast;
                cmdApp.Parameters.Add("@Phone", SqlDbType.NVarChar, 30).Value = cleanPhone;
                cmdApp.Parameters.Add("@Dob", SqlDbType.Date).Value = (object?)dob?.Date ?? DBNull.Value;

                using var r2 = await cmdApp.ExecuteReaderAsync();
                if (await r2.ReadAsync())
                {
                    var appId = r2.GetGuid(0);
                    var appNo = r2.GetString(1);
                    var st = r2.GetString(2);
                    return new DuplicateCheckResult
                    {
                        IsDuplicate = true,
                        ExistingApplicationId = appId,
                        Reason = $"Duplicate application detected: {appNo} (Status: {st}) already exists for this candidate in the selected Academic Year."
                    };
                }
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

        public async Task<bool> LinkEnrolledStudentAsync(Guid id, Guid studentId, Guid enrollmentId, Guid tenantId, Guid currentUserId)
        {
            using var conn = _dbHelper.GetConnection();
            using var cmd = _dbHelper.CreateCommand("USP_AdmissionApplications_AA", conn);
            cmd.Parameters.Add("@Action", SqlDbType.NVarChar, 30).Value = "Review";
            cmd.Parameters.Add("@AA_Id", SqlDbType.UniqueIdentifier).Value = id;
            cmd.Parameters.Add("@AA_TenantId", SqlDbType.UniqueIdentifier).Value = tenantId;
            cmd.Parameters.Add("@AA_Status", SqlDbType.NVarChar, 30).Value = "Enrolled";
            cmd.Parameters.Add("@AA_AdmittedStudentId", SqlDbType.UniqueIdentifier).Value = studentId;
            cmd.Parameters.Add("@AA_EnrollmentId", SqlDbType.UniqueIdentifier).Value = enrollmentId;
            cmd.Parameters.Add("@AA_ReviewedBy", SqlDbType.UniqueIdentifier).Value = currentUserId;
            await conn.OpenAsync();
            var res = await cmd.ExecuteScalarAsync();
            return res != null && int.TryParse(res.ToString(), out var rows) && rows > 0;
        }

        public async Task<bool> UpdateDocumentVerificationAsync(Guid id, Guid tenantId, string verificationJson)
        {
            using var conn = _dbHelper.GetConnection();
            using var cmd = new SqlCommand(@"
UPDATE dbo.AdmissionApplications_AA
SET AA_DocumentVerificationJson = @Json,
    AA_UpdatedAt = SYSUTCDATETIME()
WHERE AA_Id = @Id AND (AA_TenantId = @TenantId OR @TenantId = '11111111-1111-1111-1111-111111111111');
SELECT @@ROWCOUNT;", conn);
            cmd.Parameters.Add("@Id", SqlDbType.UniqueIdentifier).Value = id;
            cmd.Parameters.Add("@TenantId", SqlDbType.UniqueIdentifier).Value = tenantId;
            cmd.Parameters.Add("@Json", SqlDbType.NVarChar, -1).Value = verificationJson;
            await conn.OpenAsync();
            var res = await cmd.ExecuteScalarAsync();
            return res != null && Convert.ToInt32(res) > 0;
        }

        public async Task<bool> ClearDocumentAsync(Guid id, Guid tenantId, string docType)
        {
            string? col = (docType ?? "").ToLowerInvariant() switch
            {
                "photo" => "AA_StudentPhotoUrl",
                "birthcertificate" or "birth" => "AA_BirthCertificateUrl",
                "transfercertificate" or "tc" => "AA_TransferCertificateUrl",
                "marksheet" => "AA_MarksheetUrl",
                "nationalid" or "aadhaar" => "AA_NationalIdDocUrl",
                _ => null
            };
            if (col == null) return false;

            using var conn = _dbHelper.GetConnection();
            using var cmd = new SqlCommand($@"
UPDATE dbo.AdmissionApplications_AA
SET {col} = NULL,
    AA_UpdatedAt = SYSUTCDATETIME()
WHERE AA_Id = @Id AND (AA_TenantId = @TenantId OR @TenantId = '11111111-1111-1111-1111-111111111111');
SELECT @@ROWCOUNT;", conn);
            cmd.Parameters.Add("@Id", SqlDbType.UniqueIdentifier).Value = id;
            cmd.Parameters.Add("@TenantId", SqlDbType.UniqueIdentifier).Value = tenantId;
            await conn.OpenAsync();
            var res = await cmd.ExecuteScalarAsync();
            return res != null && Convert.ToInt32(res) > 0;
        }

        public async Task<BatchCapacityInfo?> GetBatchCapacityInfoAsync(Guid batchId, Guid tenantId)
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

        public async Task<int> GetNextWaitlistPositionAsync(Guid tenantId, Guid academicYearId, Guid? courseId)
        {
            using var conn = _dbHelper.GetConnection();
            using var cmd = new SqlCommand(@"
SELECT ISNULL(MAX(AA_WaitingListPosition), 0) + 1
FROM dbo.AdmissionApplications_AA
WHERE AA_TenantId = @TenantId AND AA_AcademicYearId = @YearId
  AND (@CourseId IS NULL OR AA_CourseId = @CourseId)
  AND UPPER(ISNULL(AA_Status, '')) IN ('WAITLISTED', 'WAITLIST');", conn);
            cmd.Parameters.Add("@TenantId", SqlDbType.UniqueIdentifier).Value = tenantId;
            cmd.Parameters.Add("@YearId", SqlDbType.UniqueIdentifier).Value = academicYearId;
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
            using var cmd = new SqlCommand(@"
SELECT TOP 25
    s.S_Id, s.S_StudentCode, s.S_AdmissionNumber,
    s.S_FirstName, s.S_MiddleName, s.S_LastName, s.S_DateOfBirth, s.S_Gender, s.S_BloodGroup,
    s.S_Phone, s.S_Email, s.S_Status, s.S_BranchId,
    s.S_AddressLine1, s.S_City, s.S_State, s.S_PostalCode, s.S_Country,
    le.E_CourseId, c.C_Name AS LastCourseName,
    le.E_AcademicYearId AS LastAcademicYearId, ay.AY_Name AS LastAcademicYearName,
    le.E_Status AS LastEnrollmentStatus,
    g.G_FirstName + ' ' + ISNULL(g.G_LastName, '') AS FatherOrGuardianName,
    g.G_Phone AS GuardianPhone,
    ISNULL(dues.PendingDues, 0) AS PendingDues,
    tc.TC_CertificateNumber AS TcNumber,
    tc.TC_IssuedDate AS TcDate
FROM dbo.Students_S s
OUTER APPLY (
    SELECT TOP 1 e.E_CourseId, e.E_AcademicYearId, e.E_Status
    FROM dbo.Enrollments_E e
    WHERE e.E_StudentId = s.S_Id
    ORDER BY e.E_EnrollmentDate DESC, e.E_CreatedAt DESC
) le
LEFT JOIN dbo.Courses_C c ON le.E_CourseId = c.C_Id
LEFT JOIN dbo.AcademicYears_AY ay ON le.E_AcademicYearId = ay.AY_Id
OUTER APPLY (
    SELECT TOP 1 gu.G_FirstName, gu.G_LastName, gu.G_Phone
    FROM dbo.Students_Guardians sg
    JOIN dbo.Guardians_G gu ON sg.SG_GuardianId = gu.G_Id
    WHERE sg.SG_StudentId = s.S_Id
    ORDER BY sg.SG_IsPrimary DESC, sg.SG_CreatedAt ASC
) g
OUTER APPLY (
    SELECT SUM(FI_BalanceAmount) AS PendingDues
    FROM dbo.FeeInvoices_FI fi
    WHERE fi.FI_StudentId = s.S_Id AND fi.FI_BalanceAmount > 0 AND LOWER(ISNULL(fi.FI_Status, '')) <> 'cancelled'
) dues
OUTER APPLY (
    SELECT TOP 1 t.TC_CertificateNumber, t.TC_IssuedDate
    FROM dbo.TransferCertificates_TC t
    WHERE t.TC_StudentId = s.S_Id AND LOWER(ISNULL(t.TC_Status, '')) <> 'cancelled'
    ORDER BY t.TC_CreatedAt DESC
) tc
WHERE s.S_TenantId = @TenantId
  AND s.S_DeletedAt IS NULL
  AND (
      s.S_AdmissionNumber LIKE '%' + @Term + '%'
      OR s.S_StudentCode LIKE '%' + @Term + '%'
      OR s.S_FirstName LIKE '%' + @Term + '%'
      OR s.S_LastName LIKE '%' + @Term + '%'
      OR (s.S_FirstName + ' ' + s.S_LastName) LIKE '%' + @Term + '%'
      OR s.S_Phone LIKE '%' + @Term + '%'
      OR s.S_Email LIKE '%' + @Term + '%'
  )
ORDER BY s.S_UpdatedAt DESC;", conn);
            cmd.Parameters.Add("@TenantId", SqlDbType.UniqueIdentifier).Value = tenantId;
            cmd.Parameters.Add("@Term", SqlDbType.NVarChar, 200).Value = searchTerm.Trim();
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
            using var cmd = new SqlCommand(@"
SELECT ISNULL(SUM(FI_BalanceAmount), 0)
FROM dbo.FeeInvoices_FI
WHERE FI_StudentId = @StudentId AND FI_TenantId = @TenantId AND FI_BalanceAmount > 0 AND LOWER(ISNULL(FI_Status, '')) <> 'cancelled';", conn);
            cmd.Parameters.Add("@StudentId", SqlDbType.UniqueIdentifier).Value = studentId;
            cmd.Parameters.Add("@TenantId", SqlDbType.UniqueIdentifier).Value = tenantId;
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
                using (var lockAppCmd = conn.CreateCommand())
                {
                    lockAppCmd.Transaction = tran;
                    lockAppCmd.CommandText = @"
SELECT AA_Status, AA_AdmittedStudentId
FROM dbo.AdmissionApplications_AA WITH (UPDLOCK, HOLDLOCK)
WHERE AA_Id = @AppId;";
                    lockAppCmd.Parameters.Add("@AppId", SqlDbType.UniqueIdentifier).Value = request.ApplicationId;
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
                    using var capCmd = conn.CreateCommand();
                    capCmd.Transaction = tran;
                    capCmd.CommandText = @"
SELECT bt.BT_Name, bt.BT_Capacity,
       (SELECT COUNT(1) FROM dbo.BatchStudents_BS bs WITH (UPDLOCK, HOLDLOCK) WHERE bs.BS_BatchId = bt.BT_Id AND bs.BS_LeftAt IS NULL) AS EnrolledCount
FROM dbo.Batches_BT bt WITH (UPDLOCK, HOLDLOCK)
WHERE bt.BT_Id = @BatchId;";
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
                var app = request.Application;

                if (request.IsReadmission && request.ExistingStudentId.HasValue && request.ExistingStudentId.Value != Guid.Empty)
                {
                    studentId = request.ExistingStudentId.Value;
                    using (var stuLookup = conn.CreateCommand())
                    {
                        stuLookup.Transaction = tran;
                        stuLookup.CommandText = "SELECT S_StudentCode, S_AdmissionNumber FROM dbo.Students_S WHERE S_Id = @Id AND S_TenantId = @TenantId;";
                        stuLookup.Parameters.Add("@Id", SqlDbType.UniqueIdentifier).Value = studentId;
                        stuLookup.Parameters.Add("@TenantId", SqlDbType.UniqueIdentifier).Value = request.TenantId;
                        using var rs = await stuLookup.ExecuteReaderAsync();
                        if (!await rs.ReadAsync())
                            throw new InvalidOperationException("Existing student record for readmission could not be found.");
                        studentCode = rs.GetString(0);
                        admissionNumber = rs.IsDBNull(1) ? studentCode : rs.GetString(1);
                    }

                    using (var stuUpd = conn.CreateCommand())
                    {
                        stuUpd.Transaction = tran;
                        stuUpd.CommandText = @"
UPDATE dbo.Students_S
SET S_BranchId = @BranchId,
    S_ClassId = @ClassId,
    S_SectionId = @SectionId,
    S_Phone = COALESCE(NULLIF(@Phone, ''), S_Phone),
    S_Email = COALESCE(NULLIF(@Email, ''), S_Email),
    S_BloodGroup = COALESCE(NULLIF(@BloodGroup, ''), S_BloodGroup),
    S_AddressLine1 = COALESCE(NULLIF(@Addr1, ''), S_AddressLine1),
    S_AddressLine2 = COALESCE(NULLIF(@Addr2, ''), S_AddressLine2),
    S_City = COALESCE(NULLIF(@City, ''), S_City),
    S_State = COALESCE(NULLIF(@State, ''), S_State),
    S_PostalCode = COALESCE(NULLIF(@Postal, ''), S_PostalCode),
    S_Country = COALESCE(NULLIF(@Country, ''), S_Country),
    S_Status = 'Active',
    S_IsActive = 1,
    S_UpdatedAt = SYSUTCDATETIME()
WHERE S_Id = @Id AND S_TenantId = @TenantId;";
                        stuUpd.Parameters.Add("@Id", SqlDbType.UniqueIdentifier).Value = studentId;
                        stuUpd.Parameters.Add("@TenantId", SqlDbType.UniqueIdentifier).Value = request.TenantId;
                        stuUpd.Parameters.Add("@BranchId", SqlDbType.UniqueIdentifier).Value = app.AA_BranchId;
                        stuUpd.Parameters.Add("@ClassId", SqlDbType.UniqueIdentifier).Value = (object?)request.ClassId ?? DBNull.Value;
                        stuUpd.Parameters.Add("@SectionId", SqlDbType.UniqueIdentifier).Value = (object?)request.SectionId ?? DBNull.Value;
                        stuUpd.Parameters.Add("@Phone", SqlDbType.NVarChar, 30).Value = (object?)app.AA_Phone ?? DBNull.Value;
                        stuUpd.Parameters.Add("@Email", SqlDbType.NVarChar, 255).Value = (object?)app.AA_Email ?? DBNull.Value;
                        stuUpd.Parameters.Add("@BloodGroup", SqlDbType.NVarChar, 10).Value = (object?)app.AA_BloodGroup ?? DBNull.Value;
                        stuUpd.Parameters.Add("@Addr1", SqlDbType.NVarChar, 255).Value = (object?)app.AA_AddressLine1 ?? DBNull.Value;
                        stuUpd.Parameters.Add("@Addr2", SqlDbType.NVarChar, 255).Value = (object?)app.AA_AddressLine2 ?? DBNull.Value;
                        stuUpd.Parameters.Add("@City", SqlDbType.NVarChar, 100).Value = (object?)app.AA_City ?? DBNull.Value;
                        stuUpd.Parameters.Add("@State", SqlDbType.NVarChar, 100).Value = (object?)app.AA_State ?? DBNull.Value;
                        stuUpd.Parameters.Add("@Postal", SqlDbType.NVarChar, 20).Value = (object?)app.AA_PostalCode ?? DBNull.Value;
                        stuUpd.Parameters.Add("@Country", SqlDbType.NVarChar, 100).Value = (object?)app.AA_Country ?? DBNull.Value;
                        await stuUpd.ExecuteNonQueryAsync();
                    }

                    // Close previous active batch memberships cleanly & add new batch
                    if (request.BatchId.HasValue && request.BatchId.Value != Guid.Empty)
                    {
                        using var bsCmd = conn.CreateCommand();
                        bsCmd.Transaction = tran;
                        bsCmd.CommandText = @"
UPDATE dbo.BatchStudents_BS SET BS_LeftAt = CAST(@JoinedDate AS DATE) WHERE BS_StudentId = @StudentId AND BS_BatchId <> @BatchId AND BS_LeftAt IS NULL;
IF EXISTS (SELECT 1 FROM dbo.BatchStudents_BS WHERE BS_BatchId = @BatchId AND BS_StudentId = @StudentId)
    UPDATE dbo.BatchStudents_BS SET BS_JoinedAt = @JoinedDate, BS_LeftAt = NULL WHERE BS_BatchId = @BatchId AND BS_StudentId = @StudentId;
ELSE
    INSERT INTO dbo.BatchStudents_BS (BS_BatchId, BS_StudentId, BS_JoinedAt, BS_LeftAt) VALUES (@BatchId, @StudentId, @JoinedDate, NULL);";
                        bsCmd.Parameters.Add("@StudentId", SqlDbType.UniqueIdentifier).Value = studentId;
                        bsCmd.Parameters.Add("@BatchId", SqlDbType.UniqueIdentifier).Value = request.BatchId.Value;
                        bsCmd.Parameters.Add("@JoinedDate", SqlDbType.Date).Value = request.AdmissionDate.Date;
                        await bsCmd.ExecuteNonQueryAsync();
                    }
                }
                else
                {
                    studentId = Guid.NewGuid();
                    studentCode = string.IsNullOrWhiteSpace(request.RequestedStudentCode)
                        ? await NextNumberInTranAsync(conn, tran, request.TenantId, "STU", 4, false)
                        : request.RequestedStudentCode.Trim();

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
                        using var lookupG = conn.CreateCommand();
                        lookupG.Transaction = tran;
                        lookupG.CommandText = @"
SELECT TOP 1 G_Id FROM dbo.Guardians_G
WHERE G_TenantId = @TenantId AND G_IsActive = 1
  AND ((@Phone <> '' AND G_Phone = @Phone) OR (@Email <> '' AND LOWER(G_Email) = LOWER(@Email)));";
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

                // 5. Create Enrollment (atomic ENR-YYYY-NNNN + duplicate active-year check)
                using (var dupEnrCmd = conn.CreateCommand())
                {
                    dupEnrCmd.Transaction = tran;
                    dupEnrCmd.CommandText = @"
SELECT COUNT(1) FROM dbo.Enrollments_E
WHERE E_TenantId = @TenantId AND E_StudentId = @StudentId AND E_AcademicYearId = @YearId
  AND ISNULL(E_Status, 'Active') NOT IN ('Withdrawn', 'Transferred', 'Cancelled');";
                    dupEnrCmd.Parameters.Add("@TenantId", SqlDbType.UniqueIdentifier).Value = request.TenantId;
                    dupEnrCmd.Parameters.Add("@StudentId", SqlDbType.UniqueIdentifier).Value = studentId;
                    dupEnrCmd.Parameters.Add("@YearId", SqlDbType.UniqueIdentifier).Value = request.AcademicYearId;
                    if (Convert.ToInt32(await dupEnrCmd.ExecuteScalarAsync()) > 0)
                        throw new InvalidOperationException("Student already has a non-withdrawn enrollment in this Academic Year.");
                }

                var enrollmentId = Guid.NewGuid();
                var enrollmentNumber = string.IsNullOrWhiteSpace(request.RequestedEnrollmentNumber)
                    ? await NextNumberInTranAsync(conn, tran, request.TenantId, "ENR", 4, false)
                    : request.RequestedEnrollmentNumber.Trim();

                using (var enrCmd = conn.CreateCommand())
                {
                    enrCmd.Transaction = tran;
                    enrCmd.CommandText = @"
INSERT INTO dbo.Enrollments_E (
    E_Id, E_TenantId, E_BranchId, E_StudentId, E_AcademicYearId,
    E_ClassId, E_SectionId, E_CourseId, E_BatchId,
    E_EnrollmentNumber, E_RollNumber, E_EnrollmentDate, E_EnrollmentType,
    E_Status, E_FeeStructureId, E_Remarks, E_CreatedAt, E_UpdatedAt
)
VALUES (
    @E_Id, @E_TenantId, @E_BranchId, @E_StudentId, @E_AcademicYearId,
    @E_ClassId, @E_SectionId, @E_CourseId, @E_BatchId,
    @E_EnrollmentNumber, @E_RollNumber, @E_EnrollmentDate, @E_EnrollmentType,
    'Active', @E_FeeStructureId, @E_Remarks, SYSUTCDATETIME(), SYSUTCDATETIME()
);";
                    enrCmd.Parameters.Add("@E_Id", SqlDbType.UniqueIdentifier).Value = enrollmentId;
                    enrCmd.Parameters.Add("@E_TenantId", SqlDbType.UniqueIdentifier).Value = request.TenantId;
                    enrCmd.Parameters.Add("@E_BranchId", SqlDbType.UniqueIdentifier).Value = app.AA_BranchId;
                    enrCmd.Parameters.Add("@E_StudentId", SqlDbType.UniqueIdentifier).Value = studentId;
                    enrCmd.Parameters.Add("@E_AcademicYearId", SqlDbType.UniqueIdentifier).Value = request.AcademicYearId;
                    enrCmd.Parameters.Add("@E_ClassId", SqlDbType.UniqueIdentifier).Value = (object?)request.ClassId ?? DBNull.Value;
                    enrCmd.Parameters.Add("@E_SectionId", SqlDbType.UniqueIdentifier).Value = (object?)request.SectionId ?? DBNull.Value;
                    enrCmd.Parameters.Add("@E_CourseId", SqlDbType.UniqueIdentifier).Value = (object?)request.CourseId ?? DBNull.Value;
                    enrCmd.Parameters.Add("@E_BatchId", SqlDbType.UniqueIdentifier).Value = (object?)request.BatchId ?? DBNull.Value;
                    enrCmd.Parameters.Add("@E_EnrollmentNumber", SqlDbType.NVarChar, 50).Value = enrollmentNumber;
                    enrCmd.Parameters.Add("@E_RollNumber", SqlDbType.NVarChar, 50).Value = (object?)request.RollNumber ?? DBNull.Value;
                    enrCmd.Parameters.Add("@E_EnrollmentDate", SqlDbType.Date).Value = request.AdmissionDate.Date;
                    enrCmd.Parameters.Add("@E_EnrollmentType", SqlDbType.NVarChar, 50).Value = request.IsReadmission ? "Readmission" : "New Admission";
                    enrCmd.Parameters.Add("@E_FeeStructureId", SqlDbType.UniqueIdentifier).Value = (object?)request.FeeStructureId ?? DBNull.Value;
                    enrCmd.Parameters.Add("@E_Remarks", SqlDbType.NVarChar, -1).Value = (object?)request.Remarks ?? DBNull.Value;
                    await enrCmd.ExecuteNonQueryAsync();
                }

                // 6. Immutable Fee Assignment + Invoice + Items + Payment inside same Transaction
                Guid? invoiceId = null;
                string? invoiceNumber = null;
                Guid? paymentId = null;
                string? receiptNumber = null;
                decimal advanceCredited = 0m;

                if (request.FeeStructureId.HasValue && request.FeeStructureId.Value != Guid.Empty && request.FeeBreakdown != null)
                {
                    var bd = request.FeeBreakdown;

                    // StudentFeeAssignments_SFA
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
    @SFA_Id, @SFA_StudentId, @SFA_FeeStructureId,
    @AssignedAmount, @DiscountAmount, @FinalAmount,
    @AssignedDate, @Status, SYSUTCDATETIME(), SYSUTCDATETIME()
);";
                        sfaCmd.Parameters.Add("@SFA_Id", SqlDbType.UniqueIdentifier).Value = Guid.NewGuid();
                        sfaCmd.Parameters.Add("@SFA_StudentId", SqlDbType.UniqueIdentifier).Value = studentId;
                        sfaCmd.Parameters.Add("@SFA_FeeStructureId", SqlDbType.UniqueIdentifier).Value = request.FeeStructureId.Value;
                        sfaCmd.Parameters.Add("@AssignedAmount", SqlDbType.Decimal).Value = bd.GrossAmount;
                        sfaCmd.Parameters.Add("@DiscountAmount", SqlDbType.Decimal).Value = bd.DiscountAmount;
                        sfaCmd.Parameters.Add("@FinalAmount", SqlDbType.Decimal).Value = bd.NetTotalAmount;
                        sfaCmd.Parameters.Add("@AssignedDate", SqlDbType.Date).Value = request.AdmissionDate.Date;
                        sfaCmd.Parameters.Add("@Status", SqlDbType.NVarChar, 20).Value = bd.NetTotalAmount <= 0m ? "waived" : "active";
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
    @FI_Id, @FI_TenantId, @FI_StudentId, @FI_InvoiceNumber,
    @FI_InvoiceDate, @FI_DueDate, @FI_Subtotal, @FI_DiscountAmount,
    @FI_TaxAmount, @FI_TotalAmount, 0, @FI_TotalAmount,
    @FI_Status, @FI_Notes, @FI_InvoiceType, @FI_BillingPeriod,
    SYSUTCDATETIME(), SYSUTCDATETIME()
);";
                        invCmd.Parameters.Add("@FI_Id", SqlDbType.UniqueIdentifier).Value = invoiceId.Value;
                        invCmd.Parameters.Add("@FI_TenantId", SqlDbType.UniqueIdentifier).Value = request.TenantId;
                        invCmd.Parameters.Add("@FI_StudentId", SqlDbType.UniqueIdentifier).Value = studentId;
                        invCmd.Parameters.Add("@FI_InvoiceNumber", SqlDbType.NVarChar, 50).Value = invoiceNumber;
                        invCmd.Parameters.Add("@FI_InvoiceDate", SqlDbType.Date).Value = invDate;
                        invCmd.Parameters.Add("@FI_DueDate", SqlDbType.Date).Value = invDueDate;
                        invCmd.Parameters.Add("@FI_Subtotal", SqlDbType.Decimal).Value = bd.GrossAmount + bd.LateFeeAmount;
                        invCmd.Parameters.Add("@FI_DiscountAmount", SqlDbType.Decimal).Value = bd.DiscountAmount;
                        invCmd.Parameters.Add("@FI_TaxAmount", SqlDbType.Decimal).Value = bd.TaxAmount;
                        invCmd.Parameters.Add("@FI_TotalAmount", SqlDbType.Decimal).Value = bd.NetTotalAmount;
                        invCmd.Parameters.Add("@FI_Status", SqlDbType.NVarChar, 20).Value = bd.NetTotalAmount <= 0m ? "paid" : "pending";
                        invCmd.Parameters.Add("@FI_Notes", SqlDbType.NVarChar, -1).Value =
                            $"{(request.IsReadmission ? "Readmission" : "Admission")} Fee ({bd.FeeStructureName})" +
                            (string.IsNullOrWhiteSpace(request.FeeOverrideReason) ? "" : $" | Override: {request.FeeOverrideReason}");
                        invCmd.Parameters.Add("@FI_InvoiceType", SqlDbType.NVarChar, 50).Value = request.IsReadmission ? "readmission" : "admission";
                        invCmd.Parameters.Add("@FI_BillingPeriod", SqlDbType.NVarChar, 50).Value = app.AcademicYearName ?? DateTime.Today.Year.ToString();
                        await invCmd.ExecuteNonQueryAsync();
                    }

                    // Immutable FeeInvoiceItems_FII rows
                    foreach (var line in bd.Lines)
                    {
                        using var fiiCmd = conn.CreateCommand();
                        fiiCmd.Transaction = tran;
                        fiiCmd.CommandText = @"
INSERT INTO dbo.FeeInvoiceItems_FII (
    FII_Id, FII_InvoiceId, FII_FeeCategoryId, FII_Description,
    FII_Quantity, FII_UnitAmount, FII_DiscountAmount, FII_TaxAmount, FII_TotalAmount
)
VALUES (
    @FII_Id, @FII_InvoiceId, @FII_FeeCategoryId, @FII_Description,
    1, @UnitAmount, @DiscountAmount, @TaxAmount, @TotalAmount
);";
                        fiiCmd.Parameters.Add("@FII_Id", SqlDbType.UniqueIdentifier).Value = Guid.NewGuid();
                        fiiCmd.Parameters.Add("@FII_InvoiceId", SqlDbType.UniqueIdentifier).Value = invoiceId.Value;
                        fiiCmd.Parameters.Add("@FII_FeeCategoryId", SqlDbType.UniqueIdentifier).Value = line.FeeCategoryId;
                        fiiCmd.Parameters.Add("@FII_Description", SqlDbType.NVarChar, 255).Value = line.FeeHeadName;
                        fiiCmd.Parameters.Add("@UnitAmount", SqlDbType.Decimal).Value = line.GrossAmount;
                        fiiCmd.Parameters.Add("@DiscountAmount", SqlDbType.Decimal).Value = line.DiscountAmount;
                        fiiCmd.Parameters.Add("@TaxAmount", SqlDbType.Decimal).Value = line.TaxAmount;
                        fiiCmd.Parameters.Add("@TotalAmount", SqlDbType.Decimal).Value = line.NetAmount;
                        await fiiCmd.ExecuteNonQueryAsync();
                    }

                    if (bd.LateFeeAmount > 0m && bd.Lines.Count > 0)
                    {
                        using var lateCmd = conn.CreateCommand();
                        lateCmd.Transaction = tran;
                        lateCmd.CommandText = @"
INSERT INTO dbo.FeeInvoiceItems_FII (
    FII_Id, FII_InvoiceId, FII_FeeCategoryId, FII_Description,
    FII_Quantity, FII_UnitAmount, FII_DiscountAmount, FII_TaxAmount, FII_TotalAmount
)
VALUES (
    @FII_Id, @FII_InvoiceId, @FII_FeeCategoryId, N'Late Fee Charges',
    1, @LateAmt, 0, 0, @LateAmt
);";
                        lateCmd.Parameters.Add("@FII_Id", SqlDbType.UniqueIdentifier).Value = Guid.NewGuid();
                        lateCmd.Parameters.Add("@FII_InvoiceId", SqlDbType.UniqueIdentifier).Value = invoiceId.Value;
                        lateCmd.Parameters.Add("@FII_FeeCategoryId", SqlDbType.UniqueIdentifier).Value = bd.Lines[0].FeeCategoryId;
                        lateCmd.Parameters.Add("@LateAmt", SqlDbType.Decimal).Value = bd.LateFeeAmount;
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
                    using var pgoCmd = conn.CreateCommand();
                    pgoCmd.Transaction = tran;
                    pgoCmd.CommandText = @"
UPDATE dbo.PaymentGatewayOrders_PGO
SET PGO_StudentId = @StudentId,
    PGO_PaymentId = @PaymentId,
    PGO_Status = 'paid',
    PGO_UpdatedAt = SYSUTCDATETIME()
WHERE PGO_Id = @OrderId;";
                    pgoCmd.Parameters.Add("@OrderId", SqlDbType.UniqueIdentifier).Value = request.GatewayOrderId.Value;
                    pgoCmd.Parameters.Add("@StudentId", SqlDbType.UniqueIdentifier).Value = studentId;
                    pgoCmd.Parameters.Add("@PaymentId", SqlDbType.UniqueIdentifier).Value = (object?)paymentId ?? DBNull.Value;
                    await pgoCmd.ExecuteNonQueryAsync();
                }

                // 9. Update Admission Application as Enrolled + snapshot Fee amounts
                using (var appUpd = conn.CreateCommand())
                {
                    appUpd.Transaction = tran;
                    appUpd.CommandText = @"
UPDATE dbo.AdmissionApplications_AA
SET AA_Status = 'Enrolled',
    AA_IsDraft = 0,
    AA_AdmittedStudentId = @StudentId,
    AA_EnrollmentId = @EnrollmentId,
    AA_BatchId = @BatchId,
    AA_SectionId = @SectionId,
    AA_ClassId = @ClassId,
    AA_CourseId = @CourseId,
    AA_FeeStructureId = @FeeStructureId,
    AA_DiscountId = @DiscountId,
    AA_GrossAmount = @Gross,
    AA_DiscountAmount = @Discount,
    AA_TaxAmount = @Tax,
    AA_LateFeeAmount = @LateFee,
    AA_NetPayableAmount = @NetTotal,
    AA_AdmissionPayableAmount = @AdmPayable,
    AA_InstallmentPlan = @Plan,
    AA_FeeOverrideReason = @OverrideReason,
    AA_WaitingListPosition = NULL,
    AA_ReviewedBy = @PerformedBy,
    AA_ReviewedAt = SYSUTCDATETIME(),
    AA_UpdatedAt = SYSUTCDATETIME()
WHERE AA_Id = @AppId;";
                    appUpd.Parameters.Add("@AppId", SqlDbType.UniqueIdentifier).Value = request.ApplicationId;
                    appUpd.Parameters.Add("@StudentId", SqlDbType.UniqueIdentifier).Value = studentId;
                    appUpd.Parameters.Add("@EnrollmentId", SqlDbType.UniqueIdentifier).Value = enrollmentId;
                    appUpd.Parameters.Add("@BatchId", SqlDbType.UniqueIdentifier).Value = (object?)request.BatchId ?? DBNull.Value;
                    appUpd.Parameters.Add("@SectionId", SqlDbType.UniqueIdentifier).Value = (object?)request.SectionId ?? DBNull.Value;
                    appUpd.Parameters.Add("@ClassId", SqlDbType.UniqueIdentifier).Value = (object?)request.ClassId ?? DBNull.Value;
                    appUpd.Parameters.Add("@CourseId", SqlDbType.UniqueIdentifier).Value = (object?)request.CourseId ?? DBNull.Value;
                    appUpd.Parameters.Add("@FeeStructureId", SqlDbType.UniqueIdentifier).Value = (object?)request.FeeStructureId ?? DBNull.Value;
                    appUpd.Parameters.Add("@DiscountId", SqlDbType.UniqueIdentifier).Value = (object?)request.FeeBreakdown?.DiscountId ?? DBNull.Value;
                    appUpd.Parameters.Add("@Gross", SqlDbType.Decimal).Value = (object?)request.FeeBreakdown?.GrossAmount ?? DBNull.Value;
                    appUpd.Parameters.Add("@Discount", SqlDbType.Decimal).Value = (object?)request.FeeBreakdown?.DiscountAmount ?? DBNull.Value;
                    appUpd.Parameters.Add("@Tax", SqlDbType.Decimal).Value = (object?)request.FeeBreakdown?.TaxAmount ?? DBNull.Value;
                    appUpd.Parameters.Add("@LateFee", SqlDbType.Decimal).Value = (object?)request.FeeBreakdown?.LateFeeAmount ?? DBNull.Value;
                    appUpd.Parameters.Add("@NetTotal", SqlDbType.Decimal).Value = (object?)request.FeeBreakdown?.NetTotalAmount ?? DBNull.Value;
                    appUpd.Parameters.Add("@AdmPayable", SqlDbType.Decimal).Value = (object?)request.FeeBreakdown?.AdmissionTimePayable ?? DBNull.Value;
                    appUpd.Parameters.Add("@Plan", SqlDbType.NVarChar, 30).Value = (object?)request.InstallmentPlan ?? DBNull.Value;
                    appUpd.Parameters.Add("@OverrideReason", SqlDbType.NVarChar, 500).Value = (object?)request.FeeOverrideReason ?? DBNull.Value;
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
                    AdvanceCredited = advanceCredited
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
                    using var q = conn.CreateCommand();
                    q.Transaction = tran;
                    q.CommandText = "SELECT AA_AdmittedStudentId, AA_EnrollmentId, AA_BatchId FROM dbo.AdmissionApplications_AA WHERE AA_Id = @Id AND AA_TenantId = @TenantId;";
                    q.Parameters.Add("@Id", SqlDbType.UniqueIdentifier).Value = resolvedAppId.Value;
                    q.Parameters.Add("@TenantId", SqlDbType.UniqueIdentifier).Value = tenantId;
                    using var r = await q.ExecuteReaderAsync();
                    if (!await r.ReadAsync()) return (false, "Application not found.");
                    studentId = r.IsDBNull(0) ? null : r.GetGuid(0);
                    if (!resolvedEnrId.HasValue && !r.IsDBNull(1)) resolvedEnrId = r.GetGuid(1);
                    if (!r.IsDBNull(2)) batchId = r.GetGuid(2);
                }

                if (resolvedEnrId.HasValue && resolvedEnrId.Value != Guid.Empty)
                {
                    using var q2 = conn.CreateCommand();
                    q2.Transaction = tran;
                    q2.CommandText = "SELECT E_StudentId, E_BatchId FROM dbo.Enrollments_E WHERE E_Id = @Id AND E_TenantId = @TenantId;";
                    q2.Parameters.Add("@Id", SqlDbType.UniqueIdentifier).Value = resolvedEnrId.Value;
                    q2.Parameters.Add("@TenantId", SqlDbType.UniqueIdentifier).Value = tenantId;
                    using var r2 = await q2.ExecuteReaderAsync();
                    if (await r2.ReadAsync())
                    {
                        studentId ??= r2.GetGuid(0);
                        batchId ??= r2.IsDBNull(1) ? null : r2.GetGuid(1);
                    }

                    // Mark Enrollment Withdrawn
                    using var upE = conn.CreateCommand();
                    upE.Transaction = tran;
                    upE.CommandText = @"
UPDATE dbo.Enrollments_E
SET E_Status = 'Withdrawn',
    E_CompletionDate = CAST(SYSUTCDATETIME() AS DATE),
    E_Remarks = ISNULL(E_Remarks + ' | ', '') + 'Withdrawn: ' + @Reason,
    E_UpdatedAt = SYSUTCDATETIME()
WHERE E_Id = @EnrId;";
                    upE.Parameters.Add("@EnrId", SqlDbType.UniqueIdentifier).Value = resolvedEnrId.Value;
                    upE.Parameters.Add("@Reason", SqlDbType.NVarChar, 500).Value = reason;
                    await upE.ExecuteNonQueryAsync();
                }

                // Release Seat Capacity
                if (studentId.HasValue && batchId.HasValue)
                {
                    using var rel = conn.CreateCommand();
                    rel.Transaction = tran;
                    rel.CommandText = @"
UPDATE dbo.BatchStudents_BS
SET BS_LeftAt = CAST(SYSUTCDATETIME() AS DATE)
WHERE BS_StudentId = @StudentId AND BS_BatchId = @BatchId AND BS_LeftAt IS NULL;";
                    rel.Parameters.Add("@StudentId", SqlDbType.UniqueIdentifier).Value = studentId.Value;
                    rel.Parameters.Add("@BatchId", SqlDbType.UniqueIdentifier).Value = batchId.Value;
                    await rel.ExecuteNonQueryAsync();
                }

                // Cancel Pending Fee Invoices & Reversal/Refund Payments on Admission Invoice if requested
                if (studentId.HasValue)
                {
                    using (var cancelInv = conn.CreateCommand())
                    {
                        cancelInv.Transaction = tran;
                        cancelInv.CommandText = @"
UPDATE dbo.FeeInvoices_FI
SET FI_Status = 'cancelled',
    FI_Notes = ISNULL(FI_Notes + ' | ', '') + 'Cancelled due to withdrawal: ' + @Reason,
    FI_UpdatedAt = SYSUTCDATETIME()
WHERE FI_TenantId = @TenantId AND FI_StudentId = @StudentId AND LOWER(ISNULL(FI_InvoiceType, '')) IN ('admission', 'readmission')
  AND LOWER(ISNULL(FI_Status, '')) <> 'cancelled' AND FI_PaidAmount = 0;";
                        cancelInv.Parameters.Add("@TenantId", SqlDbType.UniqueIdentifier).Value = tenantId;
                        cancelInv.Parameters.Add("@StudentId", SqlDbType.UniqueIdentifier).Value = studentId.Value;
                        cancelInv.Parameters.Add("@Reason", SqlDbType.NVarChar, 500).Value = reason;
                        await cancelInv.ExecuteNonQueryAsync();
                    }

                    if (issueRefund)
                    {
                        using var payIdsCmd = conn.CreateCommand();
                        payIdsCmd.Transaction = tran;
                        payIdsCmd.CommandText = @"
SELECT DISTINCT pa.PA_PaymentId, pay.PAY_Amount
FROM dbo.PaymentAllocations_PA pa
INNER JOIN dbo.FeeInvoices_FI fi ON pa.PA_InvoiceId = fi.FI_Id
INNER JOIN dbo.Payments_PAY pay ON pa.PA_PaymentId = pay.PAY_Id
WHERE fi.FI_TenantId = @TenantId AND fi.FI_StudentId = @StudentId
  AND LOWER(ISNULL(fi.FI_InvoiceType, '')) IN ('admission', 'readmission')
  AND LOWER(ISNULL(pay.PAY_Status, '')) = 'completed';";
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
                            using var refundCmd = conn.CreateCommand();
                            refundCmd.Transaction = tran;
                            refundCmd.CommandText = @"
UPDATE dbo.Payments_PAY
SET PAY_Status = 'refunded',
    PAY_Notes = ISNULL(PAY_Notes + ' | ', '') + 'Refunded on Admission Withdrawal: ' + @Reason,
    PAY_UpdatedAt = SYSUTCDATETIME()
WHERE PAY_Id = @PayId;";
                            refundCmd.Parameters.Add("@PayId", SqlDbType.UniqueIdentifier).Value = payId;
                            refundCmd.Parameters.Add("@Reason", SqlDbType.NVarChar, 500).Value = reason;
                            await refundCmd.ExecuteNonQueryAsync();
                        }

                        if (payList.Count > 0)
                        {
                            using var revInv = conn.CreateCommand();
                            revInv.Transaction = tran;
                            revInv.CommandText = @"
UPDATE dbo.FeeInvoices_FI
SET FI_Status = 'cancelled',
    FI_BalanceAmount = 0,
    FI_Notes = ISNULL(FI_Notes + ' | ', '') + 'Refunded & cancelled on withdrawal: ' + @Reason,
    FI_UpdatedAt = SYSUTCDATETIME()
WHERE FI_TenantId = @TenantId AND FI_StudentId = @StudentId
  AND LOWER(ISNULL(FI_InvoiceType, '')) IN ('admission', 'readmission');";
                            revInv.Parameters.Add("@TenantId", SqlDbType.UniqueIdentifier).Value = tenantId;
                            revInv.Parameters.Add("@StudentId", SqlDbType.UniqueIdentifier).Value = studentId.Value;
                            revInv.Parameters.Add("@Reason", SqlDbType.NVarChar, 500).Value = reason;
                            await revInv.ExecuteNonQueryAsync();
                        }
                    }

                    using var sfaCancel = conn.CreateCommand();
                    sfaCancel.Transaction = tran;
                    sfaCancel.CommandText = "UPDATE dbo.StudentFeeAssignments_SFA SET SFA_Status = 'cancelled', SFA_UpdatedAt = SYSUTCDATETIME() WHERE SFA_StudentId = @StudentId AND SFA_Status = 'active';";
                    sfaCancel.Parameters.Add("@StudentId", SqlDbType.UniqueIdentifier).Value = studentId.Value;
                    await sfaCancel.ExecuteNonQueryAsync();
                }

                if (resolvedAppId.HasValue && resolvedAppId.Value != Guid.Empty)
                {
                    using var cancelApp = conn.CreateCommand();
                    cancelApp.Transaction = tran;
                    cancelApp.CommandText = @"
UPDATE dbo.AdmissionApplications_AA
SET AA_Status = 'Cancelled',
    AA_IsDraft = 0,
    AA_WaitingListPosition = NULL,
    AA_Notes = ISNULL(AA_Notes + ' | ', '') + 'Cancelled: ' + @Reason,
    AA_UpdatedAt = SYSUTCDATETIME()
WHERE AA_Id = @AppId;";
                    cancelApp.Parameters.Add("@AppId", SqlDbType.UniqueIdentifier).Value = resolvedAppId.Value;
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
            using var conn = _dbHelper.GetConnection();
            await conn.OpenAsync();

            using (var checkCmd = conn.CreateCommand())
            {
                checkCmd.CommandText = @"
SELECT TOP 1 * FROM dbo.PaymentGatewayOrders_PGO
WHERE PGO_TenantId = @TenantId AND PGO_IdempotencyKey = @Key;";
                checkCmd.Parameters.Add("@TenantId", SqlDbType.UniqueIdentifier).Value = tenantId;
                checkCmd.Parameters.Add("@Key", SqlDbType.NVarChar, 100).Value = idempotencyKey;
                using var r = await checkCmd.ExecuteReaderAsync();
                if (await r.ReadAsync()) return MapGatewayOrder(r);
            }

            var orderId = Guid.NewGuid();
            var orderNo = $"ORD-{DateTime.UtcNow:yyyyMMdd}-{orderId.ToString("N")[..8].ToUpperInvariant()}";

            using (var insCmd = conn.CreateCommand())
            {
                insCmd.CommandText = @"
INSERT INTO dbo.PaymentGatewayOrders_PGO (
    PGO_Id, PGO_TenantId, PGO_OrderNumber, PGO_IdempotencyKey,
    PGO_ApplicationId, PGO_StudentId, PGO_Amount, PGO_Status,
    PGO_Signature, PGO_CreatedAt, PGO_UpdatedAt
)
VALUES (
    @Id, @TenantId, @OrderNo, @Key,
    @AppId, @StudentId, @Amount, 'created',
    @Sig, SYSUTCDATETIME(), SYSUTCDATETIME()
);
SELECT * FROM dbo.PaymentGatewayOrders_PGO WHERE PGO_Id = @Id;";
                insCmd.Parameters.Add("@Id", SqlDbType.UniqueIdentifier).Value = orderId;
                insCmd.Parameters.Add("@TenantId", SqlDbType.UniqueIdentifier).Value = tenantId;
                insCmd.Parameters.Add("@OrderNo", SqlDbType.NVarChar, 60).Value = orderNo;
                insCmd.Parameters.Add("@Key", SqlDbType.NVarChar, 100).Value = idempotencyKey;
                insCmd.Parameters.Add("@AppId", SqlDbType.UniqueIdentifier).Value = (object?)applicationId ?? DBNull.Value;
                insCmd.Parameters.Add("@StudentId", SqlDbType.UniqueIdentifier).Value = (object?)studentId ?? DBNull.Value;
                insCmd.Parameters.Add("@Amount", SqlDbType.Decimal).Value = amount;
                insCmd.Parameters.Add("@Sig", SqlDbType.NVarChar, 200).Value = signature;
                using var r = await insCmd.ExecuteReaderAsync();
                if (await r.ReadAsync()) return MapGatewayOrder(r);
            }

            throw new InvalidOperationException("Failed to create payment gateway order.");
        }

        public async Task<PaymentGatewayOrderRecord?> GetGatewayOrderByNumberAsync(Guid tenantId, string orderNumber)
        {
            using var conn = _dbHelper.GetConnection();
            using var cmd = new SqlCommand(@"
SELECT TOP 1 * FROM dbo.PaymentGatewayOrders_PGO
WHERE PGO_OrderNumber = @OrderNo AND (PGO_TenantId = @TenantId OR @TenantId = '11111111-1111-1111-1111-111111111111');", conn);
            cmd.Parameters.Add("@OrderNo", SqlDbType.NVarChar, 60).Value = orderNumber;
            cmd.Parameters.Add("@TenantId", SqlDbType.UniqueIdentifier).Value = tenantId;
            await conn.OpenAsync();
            using var r = await cmd.ExecuteReaderAsync();
            return await r.ReadAsync() ? MapGatewayOrder(r) : null;
        }

        public async Task<bool> UpdateGatewayOrderCallbackAsync(
            Guid tenantId, string orderNumber, string status, string? gatewayTransactionId,
            string? signature, string? errorMessage, string? webhookPayload, Guid? linkedPaymentId = null)
        {
            using var conn = _dbHelper.GetConnection();
            using var cmd = new SqlCommand(@"
UPDATE dbo.PaymentGatewayOrders_PGO
SET PGO_Status = @Status,
    PGO_GatewayTransactionId = ISNULL(@TxnId, PGO_GatewayTransactionId),
    PGO_Signature = ISNULL(@Sig, PGO_Signature),
    PGO_ErrorMessage = @Error,
    PGO_WebhookPayload = @Payload,
    PGO_PaymentId = ISNULL(@PaymentId, PGO_PaymentId),
    PGO_UpdatedAt = SYSUTCDATETIME()
WHERE PGO_OrderNumber = @OrderNo
  AND (PGO_TenantId = @TenantId OR @TenantId = '11111111-1111-1111-1111-111111111111');
SELECT @@ROWCOUNT;", conn);
            cmd.Parameters.Add("@OrderNo", SqlDbType.NVarChar, 60).Value = orderNumber;
            cmd.Parameters.Add("@TenantId", SqlDbType.UniqueIdentifier).Value = tenantId;
            cmd.Parameters.Add("@Status", SqlDbType.NVarChar, 30).Value = status;
            cmd.Parameters.Add("@TxnId", SqlDbType.NVarChar, 120).Value = (object?)gatewayTransactionId ?? DBNull.Value;
            cmd.Parameters.Add("@Sig", SqlDbType.NVarChar, 200).Value = (object?)signature ?? DBNull.Value;
            cmd.Parameters.Add("@Error", SqlDbType.NVarChar, 500).Value = (object?)errorMessage ?? DBNull.Value;
            cmd.Parameters.Add("@Payload", SqlDbType.NVarChar, -1).Value = (object?)webhookPayload ?? DBNull.Value;
            cmd.Parameters.Add("@PaymentId", SqlDbType.UniqueIdentifier).Value = (object?)linkedPaymentId ?? DBNull.Value;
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

        private static async Task InsertAuditLogInTranAsync(
            SqlConnection conn, SqlTransaction? tran, Guid tenantId, Guid? userId,
            string action, string entityType, Guid entityId, string? oldValues, string? newValues,
            string? ipAddress = null, string? userAgent = null)
        {
            using var cmd = conn.CreateCommand();
            if (tran != null) cmd.Transaction = tran;
            cmd.CommandText = @"
INSERT INTO dbo.AuditLogs_AL (
    AL_Id, AL_TenantId, AL_UserId, AL_Action, AL_EntityType, AL_EntityId,
    AL_OldValues, AL_NewValues, AL_IpAddress, AL_UserAgent, AL_CreatedAt
)
VALUES (
    @Id, @TenantId, @UserId, @Action, @EntityType, @EntityId,
    @OldValues, @NewValues, @Ip, @Ua, SYSUTCDATETIME()
);";
            cmd.Parameters.Add("@Id", SqlDbType.UniqueIdentifier).Value = Guid.NewGuid();
            cmd.Parameters.Add("@TenantId", SqlDbType.UniqueIdentifier).Value = tenantId;
            cmd.Parameters.Add("@UserId", SqlDbType.UniqueIdentifier).Value = userId.HasValue && userId.Value != Guid.Empty ? userId.Value : DBNull.Value;
            cmd.Parameters.Add("@Action", SqlDbType.NVarChar, 100).Value = action;
            cmd.Parameters.Add("@EntityType", SqlDbType.NVarChar, 100).Value = entityType;
            cmd.Parameters.Add("@EntityId", SqlDbType.UniqueIdentifier).Value = entityId;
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

            cmd.Parameters.Add("@OldValues", SqlDbType.NVarChar, -1).Value = (object?)oldJson ?? DBNull.Value;
            cmd.Parameters.Add("@NewValues", SqlDbType.NVarChar, -1).Value = (object?)newJson ?? DBNull.Value;
            cmd.Parameters.Add("@Ip", SqlDbType.NVarChar, 64).Value = (object?)ipAddress ?? DBNull.Value;
            cmd.Parameters.Add("@Ua", SqlDbType.NVarChar, 500).Value = (object?)userAgent ?? DBNull.Value;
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

            AA_AddressLine1 = HasColumn(r, "AA_AddressLine1") ? r["AA_AddressLine1"] as string : null,
            AA_AddressLine2 = HasColumn(r, "AA_AddressLine2") ? r["AA_AddressLine2"] as string : null,
            AA_City = HasColumn(r, "AA_City") ? r["AA_City"] as string : null,
            AA_State = HasColumn(r, "AA_State") ? r["AA_State"] as string : null,
            AA_PostalCode = HasColumn(r, "AA_PostalCode") ? r["AA_PostalCode"] as string : null,
            AA_Country = HasColumn(r, "AA_Country") ? r["AA_Country"] as string : null,
            AA_SameAsCurrentAddress = !HasColumn(r, "AA_SameAsCurrentAddress") || r["AA_SameAsCurrentAddress"] == DBNull.Value || Convert.ToBoolean(r["AA_SameAsCurrentAddress"]),
            AA_PermAddressLine1 = HasColumn(r, "AA_PermAddressLine1") ? r["AA_PermAddressLine1"] as string : null,
            AA_PermAddressLine2 = HasColumn(r, "AA_PermAddressLine2") ? r["AA_PermAddressLine2"] as string : null,
            AA_PermCity = HasColumn(r, "AA_PermCity") ? r["AA_PermCity"] as string : null,
            AA_PermState = HasColumn(r, "AA_PermState") ? r["AA_PermState"] as string : null,
            AA_PermPostalCode = HasColumn(r, "AA_PermPostalCode") ? r["AA_PermPostalCode"] as string : null,
            AA_PermCountry = HasColumn(r, "AA_PermCountry") ? r["AA_PermCountry"] as string : null,

            AA_PreviousSchool = HasColumn(r, "AA_PreviousSchool") ? r["AA_PreviousSchool"] as string : null,
            AA_PreviousBoard = HasColumn(r, "AA_PreviousBoard") ? r["AA_PreviousBoard"] as string : null,
            AA_PreviousGrade = HasColumn(r, "AA_PreviousGrade") ? r["AA_PreviousGrade"] as string : null,
            AA_PreviousMarks = HasColumn(r, "AA_PreviousMarks") ? r["AA_PreviousMarks"] as string : null,
            AA_TransferCertificateNumber = HasColumn(r, "AA_TransferCertificateNumber") ? r["AA_TransferCertificateNumber"] as string : null,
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

            AA_StudentPhotoUrl = HasColumn(r, "AA_StudentPhotoUrl") ? r["AA_StudentPhotoUrl"] as string : null,
            AA_BirthCertificateUrl = HasColumn(r, "AA_BirthCertificateUrl") ? r["AA_BirthCertificateUrl"] as string : null,
            AA_TransferCertificateUrl = HasColumn(r, "AA_TransferCertificateUrl") ? r["AA_TransferCertificateUrl"] as string : null,
            AA_MarksheetUrl = HasColumn(r, "AA_MarksheetUrl") ? r["AA_MarksheetUrl"] as string : null,
            AA_NationalIdDocUrl = HasColumn(r, "AA_NationalIdDocUrl") ? r["AA_NationalIdDocUrl"] as string : null,
            AA_DocumentVerificationJson = HasColumn(r, "AA_DocumentVerificationJson") ? r["AA_DocumentVerificationJson"] as string : null,

            AA_MedicalConditions = HasColumn(r, "AA_MedicalConditions") ? r["AA_MedicalConditions"] as string : null,
            AA_RequiresTransport = HasColumn(r, "AA_RequiresTransport") && r["AA_RequiresTransport"] != DBNull.Value && Convert.ToBoolean(r["AA_RequiresTransport"]),
            AA_TransportPickupPoint = HasColumn(r, "AA_TransportPickupPoint") ? r["AA_TransportPickupPoint"] as string : null,
            AA_RequiresHostel = HasColumn(r, "AA_RequiresHostel") && r["AA_RequiresHostel"] != DBNull.Value && Convert.ToBoolean(r["AA_RequiresHostel"]),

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
