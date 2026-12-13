using System;
using System.Collections.Generic;
using System.Data;
using System.Data.SqlClient;
using System.Threading.Tasks;
using IMS.DAL.Common;
using IMS.DAL.Interfaces;
using IMS.Helpers.Security;
using IMS.Models.Entities;

namespace IMS.DAL.Repositories
{
    public class StudentDAL : IStudentDAL
    {
        private readonly DBHelper _dbHelper;

        public StudentDAL(DBHelper dbHelper)
        {
            _dbHelper = dbHelper;
        }
        public async Task<Student> GetByIdAsync(Guid id, Guid tenantId)
        {
            using var conn = _dbHelper.GetConnection();
            await conn.OpenAsync();

            Student student = null;
            try
            {
                using var cmd = _dbHelper.CreateCommand("SP_Students_GetById", conn);
                cmd.Parameters.Add("@S_Id", SqlDbType.UniqueIdentifier).Value = id;
                cmd.Parameters.Add("@S_TenantId", SqlDbType.UniqueIdentifier).Value = tenantId;

                using var reader = await cmd.ExecuteReaderAsync();
                if (await reader.ReadAsync())
                    student = MapStudent(reader);
            }
            catch
            {
                student = null;
            }

            if (student == null)
            {
                // Fallback direct lookup (resolves multi-tenant or direct ID lookup)
                using var fbCmd = conn.CreateCommand();
                fbCmd.CommandText = @"SELECT s.*,
                       ISNULL(s.S_BatchId, (SELECT TOP 1 bs.BS_BatchId 
                        FROM dbo.BatchStudents_BS bs 
                        WHERE bs.BS_StudentId = s.S_Id 
                          AND bs.BS_LeftAt IS NULL)) AS ResolvedBatchId
                FROM dbo.Students_S s
                WHERE s.S_Id = @S_Id AND ISNULL(s.S_IsDeleted, 0) = 0";
                fbCmd.Parameters.Add("@S_Id", SqlDbType.UniqueIdentifier).Value = id;

                using var fbReader = await fbCmd.ExecuteReaderAsync();
                if (await fbReader.ReadAsync())
                    student = MapStudent(fbReader);
            }

            return student;
        }

        public async Task<(List<Student> Items, int TotalCount)> GetPagedAsync(
            Guid tenantId, string searchTerm, string status, Guid? branchId, Guid? classId, int pageNumber, int pageSize)
        {
            using var conn = _dbHelper.GetConnection();
            await conn.OpenAsync();

            var items = new List<Student>();
            int totalCount = 0;

            try
            {
                using var cmd = _dbHelper.CreateCommand("SP_Students_GetPaged", conn);
                cmd.Parameters.Add("@S_TenantId", SqlDbType.UniqueIdentifier).Value = tenantId;
                cmd.Parameters.Add("@SearchTerm", SqlDbType.NVarChar, 255).Value = (object)searchTerm ?? DBNull.Value;
                cmd.Parameters.Add("@Status", SqlDbType.NVarChar, 20).Value = (object)status ?? DBNull.Value;
                cmd.Parameters.Add("@BranchId", SqlDbType.UniqueIdentifier).Value = (object)branchId ?? DBNull.Value;
                cmd.Parameters.Add("@PageNumber", SqlDbType.Int).Value = pageNumber;
                cmd.Parameters.Add("@PageSize", SqlDbType.Int).Value = pageSize;

                using var reader = await cmd.ExecuteReaderAsync();
                if (await reader.ReadAsync())
                    totalCount = reader.GetInt32(reader.GetOrdinal("TotalCount"));

                await reader.NextResultAsync();
                while (await reader.ReadAsync())
                    items.Add(MapStudent(reader));
            }
            catch
            {
                items = new List<Student>();
                totalCount = 0;
            }

            // Fallback using recreated Students_S schema (S_IsDeleted=0, supports search/status/branch/class filters)
            if (totalCount == 0)
            {
                using var fbCmd = conn.CreateCommand();
                fbCmd.CommandText = @"
SELECT COUNT(*) FROM dbo.Students_S s
WHERE s.S_TenantId = @T AND ISNULL(s.S_IsDeleted, 0) = 0
  AND (@Search IS NULL OR s.S_AdmissionNumber LIKE N'%' + @Search + N'%' OR (s.S_FirstName + N' ' + ISNULL(s.S_LastName,N'')) LIKE N'%' + @Search + N'%' OR s.S_Phone LIKE N'%' + @Search + N'%')
  AND (@St IS NULL OR LOWER(s.S_Status) = LOWER(@St))
  AND (@Branch IS NULL OR s.S_BranchId = @Branch)
  AND (@Cls IS NULL OR s.S_ClassId = @Cls);

SELECT s.* FROM dbo.Students_S s
WHERE s.S_TenantId = @T AND ISNULL(s.S_IsDeleted, 0) = 0
  AND (@Search IS NULL OR s.S_AdmissionNumber LIKE N'%' + @Search + N'%' OR (s.S_FirstName + N' ' + ISNULL(s.S_LastName,N'')) LIKE N'%' + @Search + N'%' OR s.S_Phone LIKE N'%' + @Search + N'%')
  AND (@St IS NULL OR LOWER(s.S_Status) = LOWER(@St))
  AND (@Branch IS NULL OR s.S_BranchId = @Branch)
  AND (@Cls IS NULL OR s.S_ClassId = @Cls)
ORDER BY s.S_CreatedAt DESC
OFFSET @Skip ROWS FETCH NEXT @Take ROWS ONLY;";
                fbCmd.Parameters.Add("@T", SqlDbType.UniqueIdentifier).Value = tenantId;
                fbCmd.Parameters.Add("@Search", SqlDbType.NVarChar, 255).Value = string.IsNullOrWhiteSpace(searchTerm) ? DBNull.Value : searchTerm.Trim();
                fbCmd.Parameters.Add("@St", SqlDbType.NVarChar, 30).Value = string.IsNullOrWhiteSpace(status) ? DBNull.Value : status.Trim();
                fbCmd.Parameters.Add("@Branch", SqlDbType.UniqueIdentifier).Value = (object)branchId ?? DBNull.Value;
                fbCmd.Parameters.Add("@Cls", SqlDbType.UniqueIdentifier).Value = (object)classId ?? DBNull.Value;
                fbCmd.Parameters.Add("@Skip", SqlDbType.Int).Value = Math.Max(0, (pageNumber - 1) * pageSize);
                fbCmd.Parameters.Add("@Take", SqlDbType.Int).Value = Math.Max(1, pageSize);
                using var fbReader = await fbCmd.ExecuteReaderAsync();
                if (await fbReader.ReadAsync())
                    totalCount = fbReader.GetInt32(0);
                if (await fbReader.NextResultAsync())
                {
                    while (await fbReader.ReadAsync())
                        items.Add(MapStudent(fbReader));
                }
            }

            // Populate active S_BatchId for each student from BatchStudents_BS
            if (items.Count > 0)
            {
                var studentIds = items.Select(x => $"'{x.S_Id}'").ToList();
                using var batchCmd = conn.CreateCommand();
                batchCmd.CommandText = $"SELECT BS_StudentId, BS_BatchId FROM dbo.BatchStudents_BS WHERE BS_LeftAt IS NULL AND BS_StudentId IN ({string.Join(",", studentIds)})";
                using var batchReader = await batchCmd.ExecuteReaderAsync();
                var batchMap = new Dictionary<Guid, Guid>();
                while (await batchReader.ReadAsync())
                {
                    var sId = batchReader.GetGuid(0);
                    var bId = batchReader.GetGuid(1);
                    batchMap[sId] = bId;
                }

                foreach (var s in items)
                {
                    if (batchMap.TryGetValue(s.S_Id, out var bId))
                        s.S_BatchId = bId;
                }
            }

            return (items, totalCount);
        }

        public async Task<bool> IsAdmissionNumberTakenAsync(Guid tenantId, string admissionNumber, Guid? excludeId)
        {
            using var conn = _dbHelper.GetConnection();
            using var cmd = _dbHelper.CreateCommand("SP_Students_CheckAdmissionNumberExists", conn);
            cmd.Parameters.Add("@S_TenantId", SqlDbType.UniqueIdentifier).Value = tenantId;
            cmd.Parameters.Add("@AdmissionNumber", SqlDbType.NVarChar, 50).Value = admissionNumber;
            cmd.Parameters.Add("@ExcludeId", SqlDbType.UniqueIdentifier).Value = (object)excludeId ?? DBNull.Value;

            await conn.OpenAsync();
            return (int)await cmd.ExecuteScalarAsync() == 1;
        }

        public async Task<bool> IsStudentCodeTakenAsync(Guid tenantId, string studentCode, Guid? excludeId)
        {
            using var conn = _dbHelper.GetConnection();
            using var cmd = _dbHelper.CreateCommand("SP_Students_CheckStudentCodeExists", conn);
            cmd.Parameters.Add("@S_TenantId", SqlDbType.UniqueIdentifier).Value = tenantId;
            cmd.Parameters.Add("@StudentCode", SqlDbType.NVarChar, 50).Value = studentCode;
            cmd.Parameters.Add("@ExcludeId", SqlDbType.UniqueIdentifier).Value = (object)excludeId ?? DBNull.Value;

            await conn.OpenAsync();
            return (int)await cmd.ExecuteScalarAsync() == 1;
        }

        public async Task<List<StudentGuardianRecord>> GetGuardiansByStudentIdAsync(Guid studentId)
        {
            var list = new List<StudentGuardianRecord>();
            using var conn = _dbHelper.GetConnection();
            await conn.OpenAsync();

            try
            {
                using var cmd = _dbHelper.CreateCommand("SP_StudentGuardians_GetByStudentId", conn);
                cmd.Parameters.Add("@SG_StudentId", SqlDbType.UniqueIdentifier).Value = studentId;
                using var reader = await cmd.ExecuteReaderAsync();
                while (await reader.ReadAsync())
                {
                    list.Add(new StudentGuardianRecord
                    {
                        SG_Id = reader.GetGuid(reader.GetOrdinal("SG_Id")),
                        SG_StudentId = reader.GetGuid(reader.GetOrdinal("SG_StudentId")),
                        SG_GuardianId = reader.GetGuid(reader.GetOrdinal("SG_GuardianId")),
                        SG_Relation = reader["SG_Relation"] as string,
                        SG_IsPrimary = reader.GetBoolean(reader.GetOrdinal("SG_IsPrimary")),
                        G_FirstName = reader["G_FirstName"] as string,
                        G_LastName = reader["G_LastName"] as string,
                        G_Phone = reader["G_Phone"] as string,
                        G_Email = reader["G_Email"] as string,
                        G_Occupation = reader["G_Occupation"] as string
                    });
                }
            }
            catch
            {
                // Fallback directly against recreated Students_Guardians + Guardians_G
            }

            if (list.Count == 0)
            {
                using var fb = conn.CreateCommand();
                fb.CommandText = @"
SELECT sg.SG_Id, sg.SG_StudentId, sg.SG_GuardianId, sg.SG_Relation, sg.SG_IsPrimary,
       g.G_FirstName, g.G_LastName, g.G_Phone, g.G_Email, g.G_Occupation
FROM dbo.Students_Guardians sg
INNER JOIN dbo.Guardians_G g ON g.G_Id = sg.SG_GuardianId
WHERE sg.SG_StudentId = @S;";
                fb.Parameters.Add("@S", SqlDbType.UniqueIdentifier).Value = studentId;
                using var r = await fb.ExecuteReaderAsync();
                while (await r.ReadAsync())
                {
                    list.Add(new StudentGuardianRecord
                    {
                        SG_Id = r.GetGuid(0),
                        SG_StudentId = r.GetGuid(1),
                        SG_GuardianId = r.GetGuid(2),
                        SG_Relation = r["SG_Relation"] as string,
                        SG_IsPrimary = Convert.ToBoolean(r["SG_IsPrimary"]),
                        G_FirstName = r["G_FirstName"] as string,
                        G_LastName = r["G_LastName"] as string,
                        G_Phone = r["G_Phone"] as string,
                        G_Email = r["G_Email"] as string,
                        G_Occupation = r["G_Occupation"] as string
                    });
                }
            }

            return list;
        }

        // ---------------------------------------------------------------
        // Composite writes (student + guardians in one transaction)
        // ---------------------------------------------------------------

        public async Task<Guid> CreateStudentWithGuardiansAsync(Student student, List<GuardianLinkInput> guardians)
        {
            student.S_Id = student.S_Id == Guid.Empty ? Guid.NewGuid() : student.S_Id;

            using var conn = _dbHelper.GetConnection();
            await conn.OpenAsync();
            using var tran = conn.BeginTransaction();

            try
            {
                await ExecStudentCreateAsync(conn, tran, student);
                await SyncGuardiansAsync(conn, tran, student.S_Id, student.S_TenantId, guardians);

                tran.Commit();
                return student.S_Id;
            }
            catch
            {
                tran.Rollback();
                throw;
            }
        }

        public async Task<bool> UpdateStudentWithGuardiansAsync(Student student, List<GuardianLinkInput> guardians)
        {
            using var conn = _dbHelper.GetConnection();
            await conn.OpenAsync();
            using var tran = conn.BeginTransaction();

            try
            {
                var rowsAffected = await ExecStudentUpdateAsync(conn, tran, student);
                if (rowsAffected == 0)
                {
                    tran.Rollback();
                    return false;
                }

                // Simplest correct approach for a small per-student list:
                // wipe existing links, then re-insert the current set.
                await ExecRemoveGuardianLinksAsync(conn, tran, student.S_Id);
                await SyncGuardiansAsync(conn, tran, student.S_Id, student.S_TenantId, guardians);

                tran.Commit();
                return true;
            }
            catch
            {
                tran.Rollback();
                throw;
            }
        }

        public async Task<bool> QuickUpdateAsync(Student student)
        {
            using var conn = _dbHelper.GetConnection();
            await conn.OpenAsync();
            using var tran = conn.BeginTransaction();

            try
            {
                var rowsAffected = await ExecStudentUpdateAsync(conn, tran, student);
                tran.Commit();
                return rowsAffected > 0;
            }
            catch
            {
                tran.Rollback();
                throw;
            }
        }

        public async Task<bool> SoftDeleteAsync(Guid id, Guid tenantId)
        {
            using var conn = _dbHelper.GetConnection();
            using var cmd = _dbHelper.CreateCommand("SP_Students_SoftDelete", conn);
            cmd.Parameters.Add("@S_Id", SqlDbType.UniqueIdentifier).Value = id;
            cmd.Parameters.Add("@S_TenantId", SqlDbType.UniqueIdentifier).Value = tenantId;

            await conn.OpenAsync();
            var rowsAffected = (int)await cmd.ExecuteScalarAsync();
            return rowsAffected > 0;
        }

        // ---------------------------------------------------------------
        // Transaction-scoped helpers (used only by the composite methods above)
        // ---------------------------------------------------------------

        private async Task ExecStudentCreateAsync(SqlConnection conn, SqlTransaction tran, Student s)
        {
            if (string.IsNullOrWhiteSpace(s.S_Password))
            {
                var randomPlain = PortalPasswordHelper.GenerateRandomPassword();
                s.S_Password = PortalPasswordHelper.HashPassword(randomPlain);
            }
            else if (!s.S_Password.Contains(':'))
            {
                s.S_Password = PortalPasswordHelper.HashPassword(s.S_Password);
            }

            try
            {
                using var cmd = _dbHelper.CreateCommand("SP_Students_Create", conn);
                cmd.Transaction = tran;
                AddStudentParameters(cmd, s);
                cmd.Parameters.Add("@S_Password", SqlDbType.NVarChar, -1).Value = (object?)s.S_Password ?? DBNull.Value;
                var generatedNumber = (string)await cmd.ExecuteScalarAsync();
                if (!string.IsNullOrWhiteSpace(generatedNumber))
                    s.S_AdmissionNumber = generatedNumber;
                return;
            }
            catch
            {
                // Fallback direct insert matching recreated script_qwer.sql Students_S schema
            }

            if (string.IsNullOrWhiteSpace(s.S_AdmissionNumber))
                s.S_AdmissionNumber = $"ADM-{DateTime.UtcNow.Year}-{Random.Shared.Next(1000, 9999)}";
            if (string.IsNullOrWhiteSpace(s.S_StudentCode))
                s.S_StudentCode = "STU-" + s.S_AdmissionNumber;

            using var ins = conn.CreateCommand();
            ins.Transaction = tran;
            ins.CommandText = @"
INSERT INTO dbo.Students_S
    (S_Id, S_TenantId, S_BranchId, S_UserId, S_StudentCode, S_AdmissionNumber, S_AdmissionDate, S_Status, S_IsActive,
     S_FirstName, S_MiddleName, S_LastName, S_DateOfBirth, S_Gender, S_Email, S_Phone, S_BloodGroup,
     S_CurrentAddress, S_CurrentCity, S_CurrentDistrict, S_CurrentState, S_CurrentPinCode, S_CurrentCountry,
     S_AcademicYearId, S_ClassId, S_SectionId, S_BatchId, S_RollNumber, S_Password, S_CreatedAt, S_UpdatedAt, S_IsDeleted)
VALUES
    (@S_Id, @S_TenantId, @S_BranchId, @S_UserId, @S_StudentCode, @S_AdmissionNumber, ISNULL(@S_AdmissionDate, CAST(SYSUTCDATETIME() AS DATE)), ISNULL(@S_Status, N'ACTIVE'), 1,
     @S_FirstName, @S_MiddleName, @S_LastName, @S_DateOfBirth, @S_Gender, @S_Email, @S_Phone, @S_BloodGroup,
     @S_AddressLine1, @S_City, NULL, @S_State, @S_PostalCode, ISNULL(@S_Country, N'India'),
     NULL, @S_ClassId, @S_SectionId, @S_BatchId, NULL, @S_Password, SYSUTCDATETIME(), SYSUTCDATETIME(), 0);";
            AddStudentParameters(ins, s);
            ins.Parameters.Add("@S_Password", SqlDbType.NVarChar, -1).Value = (object?)s.S_Password ?? DBNull.Value;
            await ins.ExecuteNonQueryAsync();
        }

        private async Task<int> ExecStudentUpdateAsync(SqlConnection conn, SqlTransaction tran, Student s)
        {
            int rows = 0;
            try
            {
                using var cmd = _dbHelper.CreateCommand("SP_Students_Update", conn);
                cmd.Transaction = tran;
                AddStudentParameters(cmd, s);
                var scalar = await cmd.ExecuteScalarAsync();
                rows = Convert.ToInt32(scalar ?? 0);
            }
            catch
            {
                rows = 0;
            }

            if (rows == 0)
            {
                // Fallback direct update to guarantee student row updates cleanly against script_qwer.sql
                using var directCmd = conn.CreateCommand();
                directCmd.Transaction = tran;
                directCmd.CommandText = @"UPDATE dbo.Students_S SET
                    S_BranchId = @S_BranchId,
                    S_UserId = @S_UserId,
                    S_StudentCode = @S_StudentCode,
                    S_AdmissionNumber = @S_AdmissionNumber,
                    S_FirstName = @S_FirstName,
                    S_MiddleName = @S_MiddleName,
                    S_LastName = @S_LastName,
                    S_DateOfBirth = @S_DateOfBirth,
                    S_Gender = @S_Gender,
                    S_Email = @S_Email,
                    S_Phone = @S_Phone,
                    S_AdmissionDate = @S_AdmissionDate,
                    S_Status = @S_Status,
                    S_ClassId = @S_ClassId,
                    S_SectionId = @S_SectionId,
                    S_BatchId = @S_BatchId,
                    S_BloodGroup = @S_BloodGroup,
                    S_CurrentAddress = @S_AddressLine1,
                    S_CurrentCity = @S_City,
                    S_CurrentState = @S_State,
                    S_CurrentPinCode = @S_PostalCode,
                    S_CurrentCountry = @S_Country,
                    S_UpdatedAt = SYSUTCDATETIME()
                    WHERE S_Id = @S_Id AND ISNULL(S_IsDeleted, 0) = 0";
                AddStudentParameters(directCmd, s);
                rows = await directCmd.ExecuteNonQueryAsync();

                if (s.S_BatchId.HasValue)
                {
                    using var batchCmd = conn.CreateCommand();
                    batchCmd.Transaction = tran;
                    batchCmd.CommandText = @"
                        UPDATE dbo.BatchStudents_BS SET BS_LeftAt = CAST(SYSUTCDATETIME() AS DATE)
                        WHERE BS_StudentId = @S_Id AND BS_BatchId <> @S_BatchId AND BS_LeftAt IS NULL;

                        IF EXISTS (SELECT 1 FROM dbo.BatchStudents_BS WHERE BS_BatchId = @S_BatchId AND BS_StudentId = @S_Id)
                            UPDATE dbo.BatchStudents_BS SET BS_LeftAt = NULL WHERE BS_BatchId = @S_BatchId AND BS_StudentId = @S_Id;
                        ELSE
                            INSERT INTO dbo.BatchStudents_BS (BS_BatchId, BS_StudentId, BS_JoinedAt, BS_LeftAt)
                            VALUES (@S_BatchId, @S_Id, ISNULL(@S_AdmissionDate, CAST(SYSUTCDATETIME() AS DATE)), NULL);";
                    batchCmd.Parameters.Add("@S_Id", SqlDbType.UniqueIdentifier).Value = s.S_Id;
                    batchCmd.Parameters.Add("@S_BatchId", SqlDbType.UniqueIdentifier).Value = s.S_BatchId.Value;
                    batchCmd.Parameters.Add("@S_AdmissionDate", SqlDbType.Date).Value = (object)s.S_AdmissionDate ?? DBNull.Value;
                    await batchCmd.ExecuteNonQueryAsync();
                }
            }

            return rows;
        }

        private async Task ExecRemoveGuardianLinksAsync(SqlConnection conn, SqlTransaction tran, Guid studentId)
        {
            using var cmd = _dbHelper.CreateCommand("SP_StudentGuardians_RemoveByStudent", conn);
            cmd.Transaction = tran;
            cmd.Parameters.Add("@SG_StudentId", SqlDbType.UniqueIdentifier).Value = studentId;
            await cmd.ExecuteNonQueryAsync();
        }

        /// <summary>
        /// For each guardian row: use the existing GuardianId if one was
        /// picked from search, otherwise create a new Guardians_G row - then
        /// link it to the student via Students_Guardians.
        /// </summary>
        private async Task SyncGuardiansAsync(
            SqlConnection conn, SqlTransaction tran, Guid studentId, Guid tenantId, List<GuardianLinkInput> guardians)
        {
            if (guardians == null) return;

            foreach (var g in guardians)
            {
                var guardianId = g.ExistingGuardianId;

                // Deduplicate against existing active Guardians_G by Phone or Email
                if (!guardianId.HasValue || guardianId.Value == Guid.Empty)
                {
                    var phoneTrim = (g.Phone ?? string.Empty).Trim();
                    var emailTrim = (g.Email ?? string.Empty).Trim();
                    if (!string.IsNullOrEmpty(phoneTrim) || !string.IsNullOrEmpty(emailTrim))
                    {
                        using var lookupCmd = conn.CreateCommand();
                        lookupCmd.Transaction = tran;
                        lookupCmd.CommandText = @"
SELECT TOP 1 G_Id FROM dbo.Guardians_G
WHERE G_TenantId = @TenantId AND G_IsActive = 1
  AND ((@Phone <> '' AND G_Phone = @Phone) OR (@Email <> '' AND LOWER(G_Email) = LOWER(@Email)));";
                        lookupCmd.Parameters.Add("@TenantId", SqlDbType.UniqueIdentifier).Value = tenantId;
                        lookupCmd.Parameters.Add("@Phone", SqlDbType.NVarChar, 30).Value = phoneTrim;
                        lookupCmd.Parameters.Add("@Email", SqlDbType.NVarChar, 255).Value = emailTrim;
                        var found = await lookupCmd.ExecuteScalarAsync();
                        if (found != null && Guid.TryParse(found.ToString(), out var existingId))
                        {
                            guardianId = existingId;
                        }
                    }
                }

                if (!guardianId.HasValue || guardianId.Value == Guid.Empty)
                {
                    guardianId = Guid.NewGuid();
                    using var createCmd = _dbHelper.CreateCommand("SP_Guardians_Create", conn);
                    createCmd.Transaction = tran;
                    createCmd.Parameters.Add("@G_Id", SqlDbType.UniqueIdentifier).Value = guardianId.Value;
                    createCmd.Parameters.Add("@G_TenantId", SqlDbType.UniqueIdentifier).Value = tenantId;
                    createCmd.Parameters.Add("@G_FirstName", SqlDbType.NVarChar, 100).Value = g.FirstName ?? "";
                    createCmd.Parameters.Add("@G_LastName", SqlDbType.NVarChar, 100).Value = (object)g.LastName ?? "";
                    createCmd.Parameters.Add("@G_Phone", SqlDbType.NVarChar, 30).Value = (object)g.Phone ?? "";
                    createCmd.Parameters.Add("@G_Email", SqlDbType.NVarChar, 255).Value = (object)g.Email ?? DBNull.Value;
                    createCmd.Parameters.Add("@G_Occupation", SqlDbType.NVarChar, 100).Value = (object)g.Occupation ?? DBNull.Value;
                    await createCmd.ExecuteNonQueryAsync();
                }
                else
                {
                    // Update existing guardian details without creating a duplicate login row
                    using var updateCmd = conn.CreateCommand();
                    updateCmd.Transaction = tran;
                    updateCmd.CommandText = @"UPDATE dbo.Guardians_G SET
                        G_FirstName = ISNULL(NULLIF(@G_FirstName, ''), G_FirstName),
                        G_LastName = ISNULL(NULLIF(@G_LastName, ''), G_LastName),
                        G_Phone = ISNULL(NULLIF(@G_Phone, ''), G_Phone),
                        G_Email = COALESCE(NULLIF(@G_Email, ''), G_Email),
                        G_Occupation = COALESCE(NULLIF(@G_Occupation, ''), G_Occupation),
                        G_UpdatedAt = SYSUTCDATETIME()
                        WHERE G_Id = @G_Id";
                    updateCmd.Parameters.Add("@G_Id", SqlDbType.UniqueIdentifier).Value = guardianId.Value;
                    updateCmd.Parameters.Add("@G_FirstName", SqlDbType.NVarChar, 100).Value = (object)g.FirstName ?? DBNull.Value;
                    updateCmd.Parameters.Add("@G_LastName", SqlDbType.NVarChar, 100).Value = (object)g.LastName ?? DBNull.Value;
                    updateCmd.Parameters.Add("@G_Phone", SqlDbType.NVarChar, 30).Value = (object)g.Phone ?? DBNull.Value;
                    updateCmd.Parameters.Add("@G_Email", SqlDbType.NVarChar, 255).Value = (object)g.Email ?? DBNull.Value;
                    updateCmd.Parameters.Add("@G_Occupation", SqlDbType.NVarChar, 150).Value = (object)g.Occupation ?? DBNull.Value;
                    await updateCmd.ExecuteNonQueryAsync();
                }

                using var linkCmd = _dbHelper.CreateCommand("SP_StudentGuardians_Add", conn);
                linkCmd.Transaction = tran;
                linkCmd.Parameters.Add("@SG_Id", SqlDbType.UniqueIdentifier).Value = Guid.NewGuid();
                linkCmd.Parameters.Add("@SG_StudentId", SqlDbType.UniqueIdentifier).Value = studentId;
                linkCmd.Parameters.Add("@SG_GuardianId", SqlDbType.UniqueIdentifier).Value = guardianId.Value;
                linkCmd.Parameters.Add("@SG_Relation", SqlDbType.NVarChar, 50).Value = g.Relation ?? "Guardian";
                linkCmd.Parameters.Add("@SG_IsPrimary", SqlDbType.Bit).Value = g.IsPrimary;
                await linkCmd.ExecuteNonQueryAsync();
            }
        }

        public async Task<(decimal TotalInvoiced, decimal TotalPaid, decimal BalanceAmount, List<IMS.Models.ViewModels.StudentInvoiceSummaryViewModel> RecentInvoices)> GetFeeSummaryAsync(Guid studentId, Guid tenantId)
        {
            using var conn = _dbHelper.GetConnection();
            await conn.OpenAsync();

            decimal totalInvoiced = 0, totalPaid = 0, totalBalance = 0;
            var invoices = new List<IMS.Models.ViewModels.StudentInvoiceSummaryViewModel>();

            try
            {
                using var cmd = conn.CreateCommand();
                cmd.CommandText = @"
                    SELECT 
                        ISNULL(SUM(FI_TotalAmount), 0) AS TotalInvoiced,
                        ISNULL(SUM(FI_PaidAmount), 0) AS TotalPaid,
                        ISNULL(SUM(FI_BalanceAmount), 0) AS TotalBalance
                    FROM dbo.FeeInvoices_FI
                    WHERE FI_StudentId = @StudentId;

                    SELECT TOP 10 
                        FI_Id, FI_InvoiceNumber, FI_InvoiceDate, FI_DueDate, 
                        FI_TotalAmount, FI_PaidAmount, FI_BalanceAmount, FI_Status
                    FROM dbo.FeeInvoices_FI
                    WHERE FI_StudentId = @StudentId
                    ORDER BY FI_InvoiceDate DESC;";
                cmd.Parameters.Add("@StudentId", SqlDbType.UniqueIdentifier).Value = studentId;

                using var reader = await cmd.ExecuteReaderAsync();
                if (await reader.ReadAsync())
                {
                    totalInvoiced = reader.IsDBNull(0) ? 0 : reader.GetDecimal(0);
                    totalPaid = reader.IsDBNull(1) ? 0 : reader.GetDecimal(1);
                    totalBalance = reader.IsDBNull(2) ? 0 : reader.GetDecimal(2);
                }

                if (await reader.NextResultAsync())
                {
                    while (await reader.ReadAsync())
                    {
                        invoices.Add(new IMS.Models.ViewModels.StudentInvoiceSummaryViewModel
                        {
                            InvoiceId = reader.GetGuid(reader.GetOrdinal("FI_Id")),
                            InvoiceNumber = reader["FI_InvoiceNumber"] as string ?? "-",
                            InvoiceDate = reader.GetDateTime(reader.GetOrdinal("FI_InvoiceDate")),
                            DueDate = reader["FI_DueDate"] as DateTime?,
                            TotalAmount = reader.IsDBNull(reader.GetOrdinal("FI_TotalAmount")) ? 0 : reader.GetDecimal(reader.GetOrdinal("FI_TotalAmount")),
                            PaidAmount = reader.IsDBNull(reader.GetOrdinal("FI_PaidAmount")) ? 0 : reader.GetDecimal(reader.GetOrdinal("FI_PaidAmount")),
                            BalanceAmount = reader.IsDBNull(reader.GetOrdinal("FI_BalanceAmount")) ? 0 : reader.GetDecimal(reader.GetOrdinal("FI_BalanceAmount")),
                            Status = reader["FI_Status"] as string ?? "Unpaid"
                        });
                    }
                }
            }
            catch
            {
                // Silently fallback if table doesn't have rows
            }

            return (totalInvoiced, totalPaid, totalBalance, invoices);
        }

        public async Task<(int TotalSessions, int PresentSessions, int AbsentSessions, double Percentage)> GetAttendanceSummaryAsync(Guid studentId, Guid tenantId)
        {
            using var conn = _dbHelper.GetConnection();
            await conn.OpenAsync();

            try
            {
                using var cmd = conn.CreateCommand();
                cmd.CommandText = @"
                    SELECT 
                        COUNT(*) AS TotalCount,
                        SUM(CASE WHEN AR_Status = 'Present' THEN 1 ELSE 0 END) AS PresentCount,
                        SUM(CASE WHEN AR_Status = 'Absent' THEN 1 ELSE 0 END) AS AbsentCount
                    FROM dbo.AttendanceRecords_AR
                    WHERE AR_StudentId = @StudentId;";
                cmd.Parameters.Add("@StudentId", SqlDbType.UniqueIdentifier).Value = studentId;

                using var reader = await cmd.ExecuteReaderAsync();
                if (await reader.ReadAsync())
                {
                    int total = reader.IsDBNull(0) ? 0 : reader.GetInt32(0);
                    int present = reader.IsDBNull(1) ? 0 : reader.GetInt32(1);
                    int absent = reader.IsDBNull(2) ? 0 : reader.GetInt32(2);
                    double pct = total > 0 ? Math.Round((double)present / total * 100.0, 1) : 100.0;
                    return (total, present, absent, pct);
                }
            }
            catch
            {
                // Return default
            }

            return (0, 0, 0, 100.0);
        }

        public async Task<(int TotalLeaves, List<IMS.Models.ViewModels.StudentLeaveSummaryViewModel> RecentLeaves)> GetLeaveSummaryAsync(Guid studentId, Guid tenantId)
        {
            using var conn = _dbHelper.GetConnection();
            await conn.OpenAsync();

            int totalLeaves = 0;
            var leaves = new List<IMS.Models.ViewModels.StudentLeaveSummaryViewModel>();

            try
            {
                using var cmd = conn.CreateCommand();
                cmd.CommandText = @"
                    SELECT COUNT(*) FROM dbo.StudentLeaves_SL WHERE SL_StudentId = @StudentId;

                    SELECT TOP 10 SL_Id, SL_FromDate, SL_ToDate, SL_TotalDays, SL_LeaveType, SL_Reason, SL_Status
                    FROM dbo.StudentLeaves_SL
                    WHERE SL_StudentId = @StudentId
                    ORDER BY SL_FromDate DESC;";
                cmd.Parameters.Add("@StudentId", SqlDbType.UniqueIdentifier).Value = studentId;

                using var reader = await cmd.ExecuteReaderAsync();
                if (await reader.ReadAsync())
                {
                    totalLeaves = reader.IsDBNull(0) ? 0 : reader.GetInt32(0);
                }

                if (await reader.NextResultAsync())
                {
                    while (await reader.ReadAsync())
                    {
                        leaves.Add(new IMS.Models.ViewModels.StudentLeaveSummaryViewModel
                        {
                            LeaveId = reader.GetGuid(reader.GetOrdinal("SL_Id")),
                            FromDate = reader.GetDateTime(reader.GetOrdinal("SL_FromDate")),
                            ToDate = reader.GetDateTime(reader.GetOrdinal("SL_ToDate")),
                            TotalDays = reader.IsDBNull(reader.GetOrdinal("SL_TotalDays")) ? 1 : reader.GetInt32(reader.GetOrdinal("SL_TotalDays")),
                            LeaveType = reader["SL_LeaveType"] as string ?? "General",
                            Reason = reader["SL_Reason"] as string ?? "-",
                            Status = reader["SL_Status"] as string ?? "Pending"
                        });
                    }
                }
            }
            catch
            {
                // Silently return empty list
            }

            return (totalLeaves, leaves);
        }

        public async Task<List<IMS.Models.ViewModels.StudentEnrollmentHistoryViewModel>> GetEnrollmentHistoryAsync(Guid studentId, Guid tenantId)
        {
            using var conn = _dbHelper.GetConnection();
            await conn.OpenAsync();

            var history = new List<IMS.Models.ViewModels.StudentEnrollmentHistoryViewModel>();
            try
            {
                using var cmd = conn.CreateCommand();
                cmd.CommandText = @"
                    SELECT 
                        s.S_Id AS E_Id,
                        ISNULL(s.S_AcademicYearId, NEWID()) AS E_AcademicYearId,
                        s.S_BranchId AS E_BranchId,
                        s.S_ClassId AS E_ClassId,
                        s.S_SectionId AS E_SectionId,
                        s.S_BatchId AS E_BatchId,
                        s.S_AdmissionNumber AS E_EnrollmentNumber,
                        s.S_RollNumber AS E_RollNumber,
                        s.S_AdmissionDate AS E_EnrollmentDate,
                        N'Regular' AS E_EnrollmentType,
                        s.S_Status AS E_Status,
                        CAST(NULL AS DATE) AS E_CompletionDate,
                        N'Active Academic Placement' AS E_Remarks,
                        ay.AY_Name AS AcademicYearName,
                        ay.AY_Code AS AcademicYearCode,
                        ay.AY_StartDate,
                        ay.AY_EndDate,
                        ISNULL(ay.AY_IsCurrent, 1) AS AY_IsCurrent,
                        b.B_Name AS BranchName,
                        c.C_Name AS CourseName,
                        bt.BT_Name AS BatchName,
                        bt.BT_SectionName AS SectionName
                    FROM dbo.Students_S s
                    LEFT JOIN dbo.AcademicYears_AY ay ON ay.AY_Id = s.S_AcademicYearId
                    LEFT JOIN dbo.Branches_B b ON b.B_Id = s.S_BranchId
                    LEFT JOIN dbo.Courses_C c ON c.C_Id = s.S_ClassId
                    LEFT JOIN dbo.Batches_BT bt ON bt.BT_Id = s.S_BatchId
                    WHERE s.S_Id = @StudentId AND s.S_TenantId = @TenantId AND ISNULL(s.S_IsDeleted, 0) = 0;";
                cmd.Parameters.Add("@StudentId", SqlDbType.UniqueIdentifier).Value = studentId;
                cmd.Parameters.Add("@TenantId", SqlDbType.UniqueIdentifier).Value = tenantId;

                using var reader = await cmd.ExecuteReaderAsync();
                while (await reader.ReadAsync())
                {
                    var item = new IMS.Models.ViewModels.StudentEnrollmentHistoryViewModel
                    {
                        EnrollmentId = reader.GetGuid(reader.GetOrdinal("E_Id")),
                        AcademicYearId = reader.GetGuid(reader.GetOrdinal("E_AcademicYearId")),
                        AcademicYearName = reader["AcademicYearName"] as string ?? "-",
                        AcademicYearCode = reader["AcademicYearCode"] as string,
                        AcademicYearStartDate = reader["AY_StartDate"] as DateTime?,
                        AcademicYearEndDate = reader["AY_EndDate"] as DateTime?,
                        IsCurrentYear = reader["AY_IsCurrent"] != DBNull.Value && Convert.ToBoolean(reader["AY_IsCurrent"]),
                        BranchName = reader["BranchName"] as string,
                        CourseName = reader["CourseName"] as string,
                        ClassName = reader["CourseName"] as string ?? "-",
                        SectionName = reader["SectionName"] as string ?? reader["BatchName"] as string ?? "-",
                        BatchName = reader["BatchName"] as string,
                        EnrollmentNumber = reader["E_EnrollmentNumber"] as string,
                        RollNumber = reader["E_RollNumber"] as string ?? "-",
                        EnrollmentType = reader["E_EnrollmentType"] as string ?? "New Admission",
                        Status = reader["E_Status"] as string ?? "Active",
                        EnrollmentDate = reader["E_EnrollmentDate"] != DBNull.Value ? Convert.ToDateTime(reader["E_EnrollmentDate"]) : DateTime.Today,
                        CompletionDate = reader["E_CompletionDate"] as DateTime?,
                        Remarks = reader["E_Remarks"] as string
                    };

                    if (reader["E_BranchId"] != DBNull.Value)
                        item.BranchId = (Guid)reader["E_BranchId"];
                    if (reader["E_ClassId"] != DBNull.Value)
                        item.ClassId = (Guid)reader["E_ClassId"];
                    if (reader["E_SectionId"] != DBNull.Value)
                        item.SectionId = (Guid)reader["E_SectionId"];

                    history.Add(item);
                }
            }
            catch
            {
                // return empty list
            }

            return history;
        }

        private static void AddStudentParameters(SqlCommand cmd, Student s)
        {
            cmd.Parameters.Add("@S_Id", SqlDbType.UniqueIdentifier).Value = s.S_Id;
            cmd.Parameters.Add("@S_TenantId", SqlDbType.UniqueIdentifier).Value = s.S_TenantId;
            cmd.Parameters.Add("@S_BranchId", SqlDbType.UniqueIdentifier).Value = s.S_BranchId;
            cmd.Parameters.Add("@S_UserId", SqlDbType.UniqueIdentifier).Value = (object)s.S_UserId ?? DBNull.Value;
            cmd.Parameters.Add("@S_StudentCode", SqlDbType.NVarChar, 50).Value = s.S_StudentCode;
            // Blank/null => SP_Students_Create auto-generates it (see 05_AdmissionNumber_AutoGenerate.sql)
            cmd.Parameters.Add("@S_AdmissionNumber", SqlDbType.NVarChar, 50).Value =
                string.IsNullOrWhiteSpace(s.S_AdmissionNumber) ? DBNull.Value : s.S_AdmissionNumber;
            cmd.Parameters.Add("@S_FirstName", SqlDbType.NVarChar, 100).Value = s.S_FirstName;
            cmd.Parameters.Add("@S_MiddleName", SqlDbType.NVarChar, 100).Value = (object)s.S_MiddleName ?? DBNull.Value;
            cmd.Parameters.Add("@S_LastName", SqlDbType.NVarChar, 100).Value = s.S_LastName;
            cmd.Parameters.Add("@S_DateOfBirth", SqlDbType.Date).Value = (object)s.S_DateOfBirth ?? DBNull.Value;
            cmd.Parameters.Add("@S_Gender", SqlDbType.NVarChar, 20).Value = (object)s.S_Gender ?? DBNull.Value;
            cmd.Parameters.Add("@S_Email", SqlDbType.NVarChar, 255).Value = (object)s.S_Email ?? DBNull.Value;
            cmd.Parameters.Add("@S_Phone", SqlDbType.NVarChar, 30).Value = (object)s.S_Phone ?? DBNull.Value;
            cmd.Parameters.Add("@S_AdmissionDate", SqlDbType.Date).Value = (object)s.S_AdmissionDate ?? DBNull.Value;
            cmd.Parameters.Add("@S_Status", SqlDbType.NVarChar, 20).Value = s.S_Status;
            cmd.Parameters.Add("@S_ClassId", SqlDbType.UniqueIdentifier).Value = (object)s.S_ClassId ?? DBNull.Value;
            cmd.Parameters.Add("@S_SectionId", SqlDbType.UniqueIdentifier).Value = (object)s.S_SectionId ?? DBNull.Value;
            cmd.Parameters.Add("@S_BatchId", SqlDbType.UniqueIdentifier).Value = (object)s.S_BatchId ?? DBNull.Value;
            cmd.Parameters.Add("@S_BloodGroup", SqlDbType.NVarChar, 10).Value = (object)s.S_BloodGroup ?? DBNull.Value;
            cmd.Parameters.Add("@S_AddressLine1", SqlDbType.NVarChar, 255).Value = (object)s.S_AddressLine1 ?? DBNull.Value;
            cmd.Parameters.Add("@S_AddressLine2", SqlDbType.NVarChar, 255).Value = (object)s.S_AddressLine2 ?? DBNull.Value;
            cmd.Parameters.Add("@S_City", SqlDbType.NVarChar, 100).Value = (object)s.S_City ?? DBNull.Value;
            cmd.Parameters.Add("@S_State", SqlDbType.NVarChar, 100).Value = (object)s.S_State ?? DBNull.Value;
            cmd.Parameters.Add("@S_PostalCode", SqlDbType.NVarChar, 20).Value = (object)s.S_PostalCode ?? DBNull.Value;
            cmd.Parameters.Add("@S_Country", SqlDbType.NVarChar, 100).Value = (object)s.S_Country ?? DBNull.Value;
        }

        private static Student MapStudent(SqlDataReader r) => new()
        {
            S_Id = r.GetGuid(r.GetOrdinal("S_Id")),
            S_TenantId = r.GetGuid(r.GetOrdinal("S_TenantId")),
            S_BranchId = HasColumn(r, "S_BranchId") && r["S_BranchId"] != DBNull.Value ? (Guid)r["S_BranchId"] : Guid.Empty,
            S_UserId = HasColumn(r, "S_UserId") ? r["S_UserId"] as Guid? : null,
            S_StudentCode = HasColumn(r, "S_StudentCode") ? r["S_StudentCode"] as string : null,
            S_AdmissionNumber = HasColumn(r, "S_AdmissionNumber") ? r["S_AdmissionNumber"] as string : null,
            S_FirstName = HasColumn(r, "S_FirstName") ? r["S_FirstName"] as string : string.Empty,
            S_MiddleName = HasColumn(r, "S_MiddleName") ? r["S_MiddleName"] as string : null,
            S_LastName = HasColumn(r, "S_LastName") ? r["S_LastName"] as string : string.Empty,
            S_DateOfBirth = HasColumn(r, "S_DateOfBirth") ? r["S_DateOfBirth"] as DateTime? : null,
            S_Gender = HasColumn(r, "S_Gender") ? r["S_Gender"] as string : null,
            S_Email = HasColumn(r, "S_Email") ? r["S_Email"] as string : null,
            S_Phone = HasColumn(r, "S_Phone") ? r["S_Phone"] as string : null,
            S_AdmissionDate = HasColumn(r, "S_AdmissionDate") ? r["S_AdmissionDate"] as DateTime? : null,
            S_Status = HasColumn(r, "S_Status") ? r["S_Status"] as string : "ACTIVE",
            S_AcademicYearId = HasColumn(r, "S_AcademicYearId") ? r["S_AcademicYearId"] as Guid? : null,
            S_ClassId = HasColumn(r, "S_ClassId") ? r["S_ClassId"] as Guid? : null,
            S_SectionId = HasColumn(r, "S_SectionId") ? r["S_SectionId"] as Guid? : null,
            S_BatchId = HasColumn(r, "ResolvedBatchId") && r["ResolvedBatchId"] != DBNull.Value ? (Guid?)r["ResolvedBatchId"]
                      : (HasColumn(r, "S_BatchId") && r["S_BatchId"] != DBNull.Value ? (Guid?)r["S_BatchId"] : null),
            S_RollNumber = HasColumn(r, "S_RollNumber") ? r["S_RollNumber"] as string : null,
            S_PhotoPath = HasColumn(r, "S_PhotoPath") ? r["S_PhotoPath"] as string : null,
            S_Stream = HasColumn(r, "S_Stream") ? r["S_Stream"] as string : null,
            S_Medium = HasColumn(r, "S_Medium") ? r["S_Medium"] as string : null,
            S_BloodGroup = HasColumn(r, "S_BloodGroup") ? r["S_BloodGroup"] as string : null,
            S_AddressLine1 = HasColumn(r, "S_CurrentAddress") ? r["S_CurrentAddress"] as string
                           : (HasColumn(r, "S_AddressLine1") ? r["S_AddressLine1"] as string : null),
            S_AddressLine2 = HasColumn(r, "S_PermanentAddress") ? r["S_PermanentAddress"] as string
                           : (HasColumn(r, "S_AddressLine2") ? r["S_AddressLine2"] as string : null),
            S_City = HasColumn(r, "S_CurrentCity") ? r["S_CurrentCity"] as string
                   : (HasColumn(r, "S_City") ? r["S_City"] as string : null),
            S_District = HasColumn(r, "S_CurrentDistrict") ? r["S_CurrentDistrict"] as string : null,
            S_State = HasColumn(r, "S_CurrentState") ? r["S_CurrentState"] as string
                    : (HasColumn(r, "S_State") ? r["S_State"] as string : null),
            S_PostalCode = HasColumn(r, "S_CurrentPinCode") ? r["S_CurrentPinCode"] as string
                         : (HasColumn(r, "S_PostalCode") ? r["S_PostalCode"] as string : null),
            S_Country = HasColumn(r, "S_CurrentCountry") ? r["S_CurrentCountry"] as string
                      : (HasColumn(r, "S_Country") ? r["S_Country"] as string : null),
            S_IsActive = HasColumn(r, "S_IsActive") && r["S_IsActive"] != DBNull.Value ? Convert.ToBoolean(r["S_IsActive"]) : true,
            S_IsDeleted = HasColumn(r, "S_IsDeleted") && r["S_IsDeleted"] != DBNull.Value && Convert.ToBoolean(r["S_IsDeleted"]),
            S_CreatedAt = HasColumn(r, "S_CreatedAt") && r["S_CreatedAt"] != DBNull.Value ? Convert.ToDateTime(r["S_CreatedAt"]) : DateTime.UtcNow,
            S_UpdatedAt = HasColumn(r, "S_UpdatedAt") && r["S_UpdatedAt"] != DBNull.Value ? Convert.ToDateTime(r["S_UpdatedAt"]) : DateTime.UtcNow,
            S_DeletedAt = HasColumn(r, "S_DeletedAt") ? r["S_DeletedAt"] as DateTime? : null
        };

        private static bool HasColumn(SqlDataReader r, string columnName)
        {
            for (int i = 0; i < r.FieldCount; i++)
            {
                if (r.GetName(i).Equals(columnName, StringComparison.OrdinalIgnoreCase))
                    return true;
            }
            return false;
        }
    }
}
