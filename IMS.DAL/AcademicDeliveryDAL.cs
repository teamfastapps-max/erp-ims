using System;
using System.Collections.Generic;
using System.Data;
using System.Data.SqlClient;
using System.Threading.Tasks;
using IMS.DAL.Common;
using IMS.DAL.Interfaces;
using IMS.Models.Academic;
using IMS.Models.Entities;
using IMS.Models.HomeTask;
using IMS.Models.Portal;

namespace IMS.DAL
{
    public class AcademicDeliveryDAL : IAcademicDeliveryDAL
    {
        private readonly DBHelper _db;
        public AcademicDeliveryDAL(DBHelper db) { _db = db; }

        private const string TeacherNameOuterApply = @"
            OUTER APPLY (
                SELECT TOP 1 Name AS TeacherName FROM (
                    SELECT COALESCE(NULLIF(LTRIM(RTRIM(T_FullName)), ''), T_EmployeeCode) AS Name, 1 AS Pri
                    FROM dbo.Teachers_T WHERE T_Id = {0} OR T_UserId = {0}
                    UNION ALL
                    SELECT LTRIM(RTRIM(CONCAT(ST_FirstName, ' ', ST_LastName))) AS Name, 2 AS Pri
                    FROM dbo.Staff_ST WHERE ST_Id = {0} OR ST_UserId = {0}
                ) _tx ORDER BY Pri
            )";

        public async Task<List<TeacherSubjectAllocation>> GetAllocationsAsync(Guid tenantId, Guid? academicYearId = null, Guid? batchId = null, Guid? teacherId = null)
        {
            var list = new List<TeacherSubjectAllocation>();
            using var conn = _db.GetConnection();
            using var cmd = _db.CreateCommand("USP_TeacherAllocations_TSA", conn);
            cmd.Parameters.Add("@Action", SqlDbType.NVarChar, 30).Value = "GetAll";
            cmd.Parameters.Add("@TSA_TenantId", SqlDbType.UniqueIdentifier).Value = tenantId;
            cmd.Parameters.Add("@TSA_AcademicYearId", SqlDbType.UniqueIdentifier).Value = (object?)academicYearId ?? DBNull.Value;
            cmd.Parameters.Add("@TSA_BatchId", SqlDbType.UniqueIdentifier).Value = (object?)batchId ?? DBNull.Value;
            cmd.Parameters.Add("@TSA_TeacherId", SqlDbType.UniqueIdentifier).Value = (object?)teacherId ?? DBNull.Value;

            await conn.OpenAsync();
            using var r = await cmd.ExecuteReaderAsync();
            while (await r.ReadAsync())
            {
                list.Add(new TeacherSubjectAllocation
                {
                    TSA_Id = r.GetGuid(r.GetOrdinal("TSA_Id")),
                    TSA_TenantId = r.GetGuid(r.GetOrdinal("TSA_TenantId")),
                    TSA_AcademicYearId = r.GetGuid(r.GetOrdinal("TSA_AcademicYearId")),
                    TSA_BatchId = r.GetGuid(r.GetOrdinal("TSA_BatchId")),
                    TSA_SubjectId = r.GetGuid(r.GetOrdinal("TSA_SubjectId")),
                    TSA_TeacherId = r.GetGuid(r.GetOrdinal("TSA_TeacherId")),
                    TSA_IsClassTeacher = Convert.ToBoolean(r["TSA_IsClassTeacher"]),
                    TSA_MaxWeeklyPeriods = r["TSA_MaxWeeklyPeriods"] as int?,
                    TSA_IsActive = Convert.ToBoolean(r["TSA_IsActive"]),
                    TSA_CreatedAt = r.GetDateTime(r.GetOrdinal("TSA_CreatedAt")),
                    AcademicYearName = r["AcademicYearName"] as string ?? "-",
                    BatchName = r["BatchName"] as string ?? "-",
                    SectionName = r["SectionName"] as string,
                    CourseName = r["CourseName"] as string ?? "-",
                    SubjectName = r["SubjectName"] as string ?? "-",
                    SubjectCode = r["SubjectCode"] as string,
                    TeacherName = r["TeacherName"] as string ?? "-"
                });
            }
            return list;
        }

        public async Task<bool> UpsertAllocationAsync(Guid tenantId, TeacherAllocationFormModel m)
        {
            using var conn = _db.GetConnection();
            using var cmd = _db.CreateCommand("USP_TeacherAllocations_TSA", conn);
            cmd.Parameters.Add("@Action", SqlDbType.NVarChar, 30).Value = "Upsert";
            cmd.Parameters.Add("@TSA_Id", SqlDbType.UniqueIdentifier).Value = m.TSA_Id ?? Guid.NewGuid();
            cmd.Parameters.Add("@TSA_TenantId", SqlDbType.UniqueIdentifier).Value = tenantId;
            cmd.Parameters.Add("@TSA_AcademicYearId", SqlDbType.UniqueIdentifier).Value = m.TSA_AcademicYearId;
            cmd.Parameters.Add("@TSA_BatchId", SqlDbType.UniqueIdentifier).Value = m.TSA_BatchId;
            cmd.Parameters.Add("@TSA_SubjectId", SqlDbType.UniqueIdentifier).Value = m.TSA_SubjectId;
            cmd.Parameters.Add("@TSA_TeacherId", SqlDbType.UniqueIdentifier).Value = m.TSA_TeacherId;
            cmd.Parameters.Add("@TSA_IsClassTeacher", SqlDbType.Bit).Value = m.TSA_IsClassTeacher;
            cmd.Parameters.Add("@TSA_MaxWeeklyPeriods", SqlDbType.Int).Value = (object?)m.TSA_MaxWeeklyPeriods ?? DBNull.Value;

            await conn.OpenAsync();
            var res = await cmd.ExecuteScalarAsync();
            return res != null && Convert.ToInt32(res) > 0;
        }

        public async Task<bool> DeleteAllocationAsync(Guid tenantId, Guid allocationId)
        {
            using var conn = _db.GetConnection();
            using var cmd = _db.CreateCommand("USP_TeacherAllocations_TSA", conn);
            cmd.Parameters.Add("@Action", SqlDbType.NVarChar, 30).Value = "Delete";
            cmd.Parameters.Add("@TSA_TenantId", SqlDbType.UniqueIdentifier).Value = tenantId;
            cmd.Parameters.Add("@TSA_Id", SqlDbType.UniqueIdentifier).Value = allocationId;

            await conn.OpenAsync();
            var res = await cmd.ExecuteScalarAsync();
            return res != null && Convert.ToInt32(res) > 0;
        }

        public async Task<int> CopyAllocationsFromYearAsync(Guid tenantId, Guid sourceYearId, Guid targetYearId)
        {
            using var conn = _db.GetConnection();
            using var cmd = _db.CreateCommand("USP_TeacherAllocations_TSA", conn);
            cmd.Parameters.Add("@Action", SqlDbType.NVarChar, 30).Value = "CopyYear";
            cmd.Parameters.Add("@TSA_TenantId", SqlDbType.UniqueIdentifier).Value = tenantId;
            cmd.Parameters.Add("@TSA_AcademicYearId", SqlDbType.UniqueIdentifier).Value = sourceYearId;
            cmd.Parameters.Add("@TargetAcademicYearId", SqlDbType.UniqueIdentifier).Value = targetYearId;

            await conn.OpenAsync();
            var res = await cmd.ExecuteScalarAsync();
            return res != null && res != DBNull.Value ? Convert.ToInt32(res) : 0;
        }

        public async Task<bool> HasTeacherScopeAsync(Guid tenantId, Guid teacherOrUserId, Guid batchId, Guid? subjectId = null)
        {
            using var conn = _db.GetConnection();
            using var cmd = _db.CreateCommand("USP_TeacherAllocations_TSA", conn);
            cmd.Parameters.Add("@Action", SqlDbType.NVarChar, 30).Value = "CheckTeacherScope";
            cmd.Parameters.Add("@TSA_TenantId", SqlDbType.UniqueIdentifier).Value = tenantId;
            cmd.Parameters.Add("@TSA_TeacherId", SqlDbType.UniqueIdentifier).Value = teacherOrUserId;
            cmd.Parameters.Add("@TSA_BatchId", SqlDbType.UniqueIdentifier).Value = batchId;
            cmd.Parameters.Add("@TSA_SubjectId", SqlDbType.UniqueIdentifier).Value = (object?)subjectId ?? DBNull.Value;

            await conn.OpenAsync();
            var res = await cmd.ExecuteScalarAsync();
            return res != null && Convert.ToInt32(res) == 1;
        }

        public async Task<bool> HasTeacherCourseScopeAsync(Guid tenantId, Guid teacherOrUserId, Guid courseId, Guid? subjectId = null)
        {
            using var conn = _db.GetConnection();
            const string sql = @"
                SELECT CASE WHEN EXISTS (
                    SELECT 1 FROM dbo.TeacherSubjectAllocations_TSA tsa
                    INNER JOIN dbo.Batches_BT bt ON bt.BT_Id = tsa.TSA_BatchId
                    WHERE tsa.TSA_TenantId = @TenantId AND bt.BT_CourseId = @CourseId
                      AND (@SubjectId IS NULL OR tsa.TSA_SubjectId = @SubjectId)
                      AND tsa.TSA_IsActive = 1
                      AND (tsa.TSA_TeacherId = @TeacherId OR EXISTS (SELECT 1 FROM dbo.Teachers_T t WHERE t.T_Id = tsa.TSA_TeacherId AND t.T_UserId = @TeacherId))
                ) OR EXISTS (
                    SELECT 1 FROM dbo.Timetables_TT tt
                    INNER JOIN dbo.Batches_BT bt ON bt.BT_Id = tt.TT_BatchId
                    WHERE tt.TT_TenantId = @TenantId AND bt.BT_CourseId = @CourseId
                      AND (@SubjectId IS NULL OR tt.TT_SubjectId = @SubjectId)
                      AND ISNULL(tt.TT_IsActive, 1) = 1
                      AND (tt.TT_StaffId = @TeacherId OR EXISTS (SELECT 1 FROM dbo.Teachers_T t WHERE t.T_Id = tt.TT_StaffId AND t.T_UserId = @TeacherId))
                ) THEN 1 ELSE 0 END";
            using var cmd = new SqlCommand(sql, conn);
            cmd.Parameters.Add("@TenantId", SqlDbType.UniqueIdentifier).Value = tenantId;
            cmd.Parameters.Add("@TeacherId", SqlDbType.UniqueIdentifier).Value = teacherOrUserId;
            cmd.Parameters.Add("@CourseId", SqlDbType.UniqueIdentifier).Value = courseId;
            cmd.Parameters.Add("@SubjectId", SqlDbType.UniqueIdentifier).Value = (object?)subjectId ?? DBNull.Value;
            await conn.OpenAsync();
            var res = await cmd.ExecuteScalarAsync();
            return res != null && Convert.ToInt32(res) == 1;
        }

        public async Task<HashSet<Guid>> GetTeacherScopedBatchIdsAsync(Guid tenantId, Guid teacherOrUserId)
        {
            var set = new HashSet<Guid>();
            using var conn = _db.GetConnection();
            const string sql = @"
                SELECT TSA_BatchId AS BId FROM dbo.TeacherSubjectAllocations_TSA tsa
                WHERE TSA_TenantId = @TenantId AND TSA_IsActive = 1
                  AND (TSA_TeacherId = @TId OR EXISTS (SELECT 1 FROM dbo.Teachers_T t WHERE t.T_Id = tsa.TSA_TeacherId AND t.T_UserId = @TId))
                UNION
                SELECT TT_BatchId AS BId FROM dbo.Timetables_TT tt
                WHERE TT_TenantId = @TenantId AND ISNULL(TT_IsActive, 1) = 1
                  AND (TT_StaffId = @TId OR EXISTS (SELECT 1 FROM dbo.Teachers_T t WHERE t.T_Id = tt.TT_StaffId AND t.T_UserId = @TId))
                UNION
                SELECT TSB_BatchId AS BId FROM dbo.TeacherSubstitutions_TSB sub
                WHERE TSB_TenantId = @TenantId AND TSB_Status = 'Active' AND TSB_SubstitutionDate = CAST(SYSUTCDATETIME() AS DATE)
                  AND (TSB_SubstituteTeacherId = @TId OR EXISTS (SELECT 1 FROM dbo.Teachers_T t WHERE t.T_Id = sub.TSB_SubstituteTeacherId AND t.T_UserId = @TId))";
            using var cmd = new SqlCommand(sql, conn);
            cmd.Parameters.Add("@TenantId", SqlDbType.UniqueIdentifier).Value = tenantId;
            cmd.Parameters.Add("@TId", SqlDbType.UniqueIdentifier).Value = teacherOrUserId;
            await conn.OpenAsync();
            using var r = await cmd.ExecuteReaderAsync();
            while (await r.ReadAsync()) set.Add(r.GetGuid(0));
            return set;
        }

        // ---------------- Substitutions ----------------
        public async Task<List<TeacherSubstitution>> GetSubstitutionsAsync(Guid tenantId, Guid? batchId = null, Guid? substituteTeacherId = null, DateTime? onDate = null)
        {
            var list = new List<TeacherSubstitution>();
            using var conn = _db.GetConnection();
            var sql = $@"
                SELECT tsb.*, bt.BT_Name AS BatchName, sb.SB_Name AS SubjectName,
                       ISNULL(orig.TeacherName, '-') AS OriginalTeacherName,
                       ISNULL(sub.TeacherName, '-') AS SubstituteTeacherName
                FROM dbo.TeacherSubstitutions_TSB tsb
                INNER JOIN dbo.Batches_BT bt ON bt.BT_Id = tsb.TSB_BatchId
                INNER JOIN dbo.Subjects_SB sb ON sb.SB_Id = tsb.TSB_SubjectId
                {string.Format(TeacherNameOuterApply, "tsb.TSB_OriginalTeacherId")} orig
                {string.Format(TeacherNameOuterApply.Replace("_tx", "_ty"), "tsb.TSB_SubstituteTeacherId")} sub
                WHERE tsb.TSB_TenantId = @TenantId
                  AND (@BatchId IS NULL OR tsb.TSB_BatchId = @BatchId)
                  AND (@SubId IS NULL OR tsb.TSB_SubstituteTeacherId = @SubId)
                  AND (@OnDate IS NULL OR tsb.TSB_SubstitutionDate = @OnDate)
                ORDER BY tsb.TSB_SubstitutionDate DESC, tsb.TSB_StartTime";
            using var cmd = new SqlCommand(sql, conn);
            cmd.Parameters.Add("@TenantId", SqlDbType.UniqueIdentifier).Value = tenantId;
            cmd.Parameters.Add("@BatchId", SqlDbType.UniqueIdentifier).Value = (object?)batchId ?? DBNull.Value;
            cmd.Parameters.Add("@SubId", SqlDbType.UniqueIdentifier).Value = (object?)substituteTeacherId ?? DBNull.Value;
            cmd.Parameters.Add("@OnDate", SqlDbType.Date).Value = (object?)onDate ?? DBNull.Value;

            await conn.OpenAsync();
            using var r = await cmd.ExecuteReaderAsync();
            while (await r.ReadAsync())
            {
                list.Add(new TeacherSubstitution
                {
                    TSB_Id = r.GetGuid(r.GetOrdinal("TSB_Id")),
                    TSB_TenantId = r.GetGuid(r.GetOrdinal("TSB_TenantId")),
                    TSB_TimetableId = r["TSB_TimetableId"] as Guid?,
                    TSB_BatchId = r.GetGuid(r.GetOrdinal("TSB_BatchId")),
                    TSB_SubjectId = r.GetGuid(r.GetOrdinal("TSB_SubjectId")),
                    TSB_SubstitutionDate = r.GetDateTime(r.GetOrdinal("TSB_SubstitutionDate")),
                    TSB_StartTime = r["TSB_StartTime"] as TimeSpan?,
                    TSB_EndTime = r["TSB_EndTime"] as TimeSpan?,
                    TSB_OriginalTeacherId = r["TSB_OriginalTeacherId"] as Guid?,
                    TSB_SubstituteTeacherId = r.GetGuid(r.GetOrdinal("TSB_SubstituteTeacherId")),
                    TSB_Reason = r["TSB_Reason"] as string,
                    TSB_Status = r["TSB_Status"] as string ?? "Active",
                    BatchName = r["BatchName"] as string ?? "-",
                    SubjectName = r["SubjectName"] as string ?? "-",
                    OriginalTeacherName = r["OriginalTeacherName"] as string ?? "-",
                    SubstituteTeacherName = r["SubstituteTeacherName"] as string ?? "-"
                });
            }
            return list;
        }

        public async Task<Guid> CreateSubstitutionAsync(Guid tenantId, TeacherSubstitutionFormModel m)
        {
            var id = Guid.NewGuid();
            using var conn = _db.GetConnection();
            const string sql = @"
                INSERT INTO dbo.TeacherSubstitutions_TSB (
                    TSB_Id, TSB_TenantId, TSB_TimetableId, TSB_BatchId, TSB_SubjectId,
                    TSB_SubstitutionDate, TSB_StartTime, TSB_EndTime,
                    TSB_OriginalTeacherId, TSB_SubstituteTeacherId, TSB_Reason, TSB_Status
                ) VALUES (
                    @Id, @TenantId, @TtId, @BatchId, @SubjId,
                    @Date, @Start, @End,
                    @OrigId, @SubId, @Reason, 'Active'
                )";
            using var cmd = new SqlCommand(sql, conn);
            cmd.Parameters.Add("@Id", SqlDbType.UniqueIdentifier).Value = id;
            cmd.Parameters.Add("@TenantId", SqlDbType.UniqueIdentifier).Value = tenantId;
            cmd.Parameters.Add("@TtId", SqlDbType.UniqueIdentifier).Value = (object?)m.TSB_TimetableId ?? DBNull.Value;
            cmd.Parameters.Add("@BatchId", SqlDbType.UniqueIdentifier).Value = m.TSB_BatchId;
            cmd.Parameters.Add("@SubjId", SqlDbType.UniqueIdentifier).Value = m.TSB_SubjectId;
            cmd.Parameters.Add("@Date", SqlDbType.Date).Value = m.TSB_SubstitutionDate.Date;
            cmd.Parameters.Add("@Start", SqlDbType.Time).Value = TimeSpan.TryParse(m.TSB_StartTime, out var st) ? st : DBNull.Value;
            cmd.Parameters.Add("@End", SqlDbType.Time).Value = TimeSpan.TryParse(m.TSB_EndTime, out var et) ? et : DBNull.Value;
            cmd.Parameters.Add("@OrigId", SqlDbType.UniqueIdentifier).Value = (object?)m.TSB_OriginalTeacherId ?? DBNull.Value;
            cmd.Parameters.Add("@SubId", SqlDbType.UniqueIdentifier).Value = m.TSB_SubstituteTeacherId;
            cmd.Parameters.Add("@Reason", SqlDbType.NVarChar, 300).Value = (object?)m.TSB_Reason ?? DBNull.Value;

            await conn.OpenAsync();
            await cmd.ExecuteNonQueryAsync();
            return id;
        }

        public async Task<bool> DeleteSubstitutionAsync(Guid tenantId, Guid substitutionId)
        {
            using var conn = _db.GetConnection();
            using var cmd = new SqlCommand("DELETE FROM dbo.TeacherSubstitutions_TSB WHERE TSB_Id = @Id AND TSB_TenantId = @TenantId", conn);
            cmd.Parameters.Add("@Id", SqlDbType.UniqueIdentifier).Value = substitutionId;
            cmd.Parameters.Add("@TenantId", SqlDbType.UniqueIdentifier).Value = tenantId;
            await conn.OpenAsync();
            return await cmd.ExecuteNonQueryAsync() > 0;
        }

        // ---------------- Student Electives & Cascading Helpers ----------------
        public async Task<List<StudentSubjectEnrollment>> GetStudentElectivesAsync(Guid tenantId, Guid? batchId = null, Guid? studentId = null)
        {
            var list = new List<StudentSubjectEnrollment>();
            using var conn = _db.GetConnection();
            const string sql = @"
                SELECT ssb.*, s.S_FirstName + ' ' + ISNULL(s.S_LastName, '') AS StudentName,
                       s.S_StudentCode AS StudentCode, sb.SB_Name AS SubjectName, sb.SB_Code AS SubjectCode
                FROM dbo.StudentSubjects_SSB ssb
                INNER JOIN dbo.Students_S s ON s.S_Id = ssb.SSB_StudentId
                INNER JOIN dbo.Subjects_SB sb ON sb.SB_Id = ssb.SSB_SubjectId
                WHERE ssb.SSB_TenantId = @TenantId AND ssb.SSB_IsActive = 1
                  AND (@BatchId IS NULL OR ssb.SSB_BatchId = @BatchId)
                  AND (@StudentId IS NULL OR ssb.SSB_StudentId = @StudentId)
                ORDER BY s.S_FirstName, sb.SB_Name";
            using var cmd = new SqlCommand(sql, conn);
            cmd.Parameters.Add("@TenantId", SqlDbType.UniqueIdentifier).Value = tenantId;
            cmd.Parameters.Add("@BatchId", SqlDbType.UniqueIdentifier).Value = (object?)batchId ?? DBNull.Value;
            cmd.Parameters.Add("@StudentId", SqlDbType.UniqueIdentifier).Value = (object?)studentId ?? DBNull.Value;

            await conn.OpenAsync();
            using var r = await cmd.ExecuteReaderAsync();
            while (await r.ReadAsync())
            {
                list.Add(new StudentSubjectEnrollment
                {
                    SSB_Id = r.GetGuid(r.GetOrdinal("SSB_Id")),
                    SSB_StudentId = r.GetGuid(r.GetOrdinal("SSB_StudentId")),
                    SSB_BatchId = r.GetGuid(r.GetOrdinal("SSB_BatchId")),
                    SSB_AcademicYearId = r.GetGuid(r.GetOrdinal("SSB_AcademicYearId")),
                    SSB_SubjectId = r.GetGuid(r.GetOrdinal("SSB_SubjectId")),
                    SSB_SubjectType = r["SSB_SubjectType"] as string ?? "Elective",
                    StudentName = r["StudentName"] as string ?? "-",
                    StudentCode = r["StudentCode"] as string ?? "-",
                    SubjectName = r["SubjectName"] as string ?? "-",
                    SubjectCode = r["SubjectCode"] as string ?? "-"
                });
            }
            return list;
        }

        public async Task<bool> SaveStudentElectivesAsync(Guid tenantId, Guid studentId, Guid batchId, Guid academicYearId, List<Guid> subjectIds)
        {
            using var conn = _db.GetConnection();
            await conn.OpenAsync();
            using var tran = conn.BeginTransaction();
            try
            {
                using (var del = new SqlCommand("DELETE FROM dbo.StudentSubjects_SSB WHERE SSB_TenantId = @TenantId AND SSB_StudentId = @SId AND SSB_BatchId = @BId", conn, tran))
                {
                    del.Parameters.Add("@TenantId", SqlDbType.UniqueIdentifier).Value = tenantId;
                    del.Parameters.Add("@SId", SqlDbType.UniqueIdentifier).Value = studentId;
                    del.Parameters.Add("@BId", SqlDbType.UniqueIdentifier).Value = batchId;
                    await del.ExecuteNonQueryAsync();
                }

                foreach (var sid in subjectIds)
                {
                    using var ins = new SqlCommand(@"
                        INSERT INTO dbo.StudentSubjects_SSB (SSB_Id, SSB_TenantId, SSB_StudentId, SSB_BatchId, SSB_AcademicYearId, SSB_SubjectId, SSB_SubjectType, SSB_IsActive)
                        VALUES (NEWID(), @TenantId, @SId, @BId, @AyId, @SubjId, 'Elective', 1)", conn, tran);
                    ins.Parameters.Add("@TenantId", SqlDbType.UniqueIdentifier).Value = tenantId;
                    ins.Parameters.Add("@SId", SqlDbType.UniqueIdentifier).Value = studentId;
                    ins.Parameters.Add("@BId", SqlDbType.UniqueIdentifier).Value = batchId;
                    ins.Parameters.Add("@AyId", SqlDbType.UniqueIdentifier).Value = academicYearId;
                    ins.Parameters.Add("@SubjId", SqlDbType.UniqueIdentifier).Value = sid;
                    await ins.ExecuteNonQueryAsync();
                }

                tran.Commit();
                return true;
            }
            catch
            {
                tran.Rollback();
                throw;
            }
        }

        public async Task<List<(Guid Id, string Name, string Code)>> GetElectiveSubjectsByBatchAsync(Guid tenantId, Guid batchId)
        {
            var list = new List<(Guid, string, string)>();
            using var conn = _db.GetConnection();
            const string sql = @"
                SELECT DISTINCT sb.SB_Id, sb.SB_Name, ISNULL(sb.SB_Code, '')
                FROM dbo.Batches_BT bt
                INNER JOIN dbo.CourseSubjects_CS cs ON cs.CS_CourseId = bt.BT_CourseId
                    AND (cs.CS_AcademicYearId IS NULL OR cs.CS_AcademicYearId = bt.BT_AcademicYearId)
                    AND cs.CS_IsActive = 1 AND cs.CS_IsMandatory = 0
                INNER JOIN dbo.Subjects_SB sb ON sb.SB_Id = cs.CS_SubjectId AND sb.SB_IsActive = 1
                WHERE bt.BT_TenantId = @TenantId AND bt.BT_Id = @BatchId
                ORDER BY sb.SB_Name";
            using var cmd = new SqlCommand(sql, conn);
            cmd.Parameters.Add("@TenantId", SqlDbType.UniqueIdentifier).Value = tenantId;
            cmd.Parameters.Add("@BatchId", SqlDbType.UniqueIdentifier).Value = batchId;
            await conn.OpenAsync();
            using var r = await cmd.ExecuteReaderAsync();
            while (await r.ReadAsync()) list.Add((r.GetGuid(0), r.GetString(1), r.GetString(2)));
            return list;
        }

        public async Task<List<(Guid Id, string Name, string Code)>> GetSubjectsByBatchAsync(Guid tenantId, Guid batchId)
        {
            var list = new List<(Guid, string, string)>();
            using var conn = _db.GetConnection();
            const string sql = @"
                SELECT DISTINCT sb.SB_Id, sb.SB_Name, ISNULL(sb.SB_Code, ''), cs.CS_SequenceNo
                FROM dbo.Batches_BT bt
                INNER JOIN dbo.CourseSubjects_CS cs ON cs.CS_CourseId = bt.BT_CourseId
                    AND (cs.CS_AcademicYearId IS NULL OR cs.CS_AcademicYearId = bt.BT_AcademicYearId)
                    AND cs.CS_IsActive = 1
                INNER JOIN dbo.Subjects_SB sb ON sb.SB_Id = cs.CS_SubjectId AND sb.SB_IsActive = 1
                WHERE bt.BT_TenantId = @TenantId AND bt.BT_Id = @BatchId
                ORDER BY cs.CS_SequenceNo, sb.SB_Name";
            using var cmd = new SqlCommand(sql, conn);
            cmd.Parameters.Add("@TenantId", SqlDbType.UniqueIdentifier).Value = tenantId;
            cmd.Parameters.Add("@BatchId", SqlDbType.UniqueIdentifier).Value = batchId;
            await conn.OpenAsync();
            using var r = await cmd.ExecuteReaderAsync();
            while (await r.ReadAsync()) list.Add((r.GetGuid(0), r.GetString(1), r.GetString(2)));
            return list;
        }

        // ---------------- Holidays & Period Slots ----------------
        public async Task<string?> CheckHolidayOnDateAsync(Guid tenantId, DateTime date, Guid? branchId = null)
        {
            using var conn = _db.GetConnection();
            const string sql = @"
                SELECT TOP 1 HL_Name
                FROM dbo.Holidays_HL
                WHERE HL_TenantId = @TenantId AND HL_IsActive = 1
                  AND (@BranchId IS NULL OR HL_BranchId IS NULL OR HL_BranchId = @BranchId)
                  AND @Dt BETWEEN HL_HolidayDate AND ISNULL(HL_EndDate, HL_HolidayDate)";
            using var cmd = new SqlCommand(sql, conn);
            cmd.Parameters.Add("@TenantId", SqlDbType.UniqueIdentifier).Value = tenantId;
            cmd.Parameters.Add("@Dt", SqlDbType.Date).Value = date.Date;
            cmd.Parameters.Add("@BranchId", SqlDbType.UniqueIdentifier).Value = (object?)branchId ?? DBNull.Value;
            await conn.OpenAsync();
            var res = await cmd.ExecuteScalarAsync();
            return res == null || res == DBNull.Value ? null : res.ToString();
        }

        public async Task<List<PortalHolidayDto>> GetUpcomingHolidaysAsync(Guid tenantId, int count = 10)
        {
            var list = new List<PortalHolidayDto>();
            using var conn = _db.GetConnection();
            const string sql = @"
                SELECT TOP (@Cnt) HL_Name, HL_HolidayDate, HL_EndDate, HL_HolidayType, HL_Description
                FROM dbo.Holidays_HL
                WHERE HL_TenantId = @TenantId AND HL_IsActive = 1
                  AND ISNULL(HL_EndDate, HL_HolidayDate) >= CAST(SYSUTCDATETIME() AS DATE)
                ORDER BY HL_HolidayDate ASC";
            using var cmd = new SqlCommand(sql, conn);
            cmd.Parameters.Add("@Cnt", SqlDbType.Int).Value = count;
            cmd.Parameters.Add("@TenantId", SqlDbType.UniqueIdentifier).Value = tenantId;
            await conn.OpenAsync();
            using var r = await cmd.ExecuteReaderAsync();
            while (await r.ReadAsync())
            {
                list.Add(new PortalHolidayDto
                {
                    Name = r.GetString(0),
                    HolidayDate = r.GetDateTime(1),
                    EndDate = r[2] as DateTime?,
                    HolidayType = r[3] as string ?? "Academic",
                    Description = r[4] as string
                });
            }
            return list;
        }

        public async Task<List<(Guid Id, string Name, string StartTime, string EndTime, bool IsBreak)>> GetActivePeriodSlotsAsync(Guid tenantId)
        {
            var list = new List<(Guid, string, string, string, bool)>();
            using var conn = _db.GetConnection();
            const string sql = @"
                SELECT PS_Id, PS_Name, PS_StartTime, PS_EndTime, PS_IsBreak
                FROM dbo.PeriodSlots_PS
                WHERE PS_TenantId = @TenantId AND PS_IsActive = 1
                ORDER BY PS_SortOrder, PS_StartTime";
            using var cmd = new SqlCommand(sql, conn);
            cmd.Parameters.Add("@TenantId", SqlDbType.UniqueIdentifier).Value = tenantId;
            await conn.OpenAsync();
            using var r = await cmd.ExecuteReaderAsync();
            while (await r.ReadAsync()) list.Add((r.GetGuid(0), r.GetString(1), r.GetString(2), r.GetString(3), r.GetBoolean(4)));
            return list;
        }

        // ---------------- Lesson Plans ----------------
        public async Task<List<LessonPlan>> GetLessonPlansAsync(Guid tenantId, Guid? batchId = null, Guid? subjectId = null, Guid? teacherId = null, bool studentViewOnly = false)
        {
            var list = new List<LessonPlan>();
            using var conn = _db.GetConnection();
            var sql = $@"
                SELECT lp.*, bt.BT_Name AS BatchName, sb.SB_Name AS SubjectName,
                       ISNULL(tch.TeacherName, '-') AS TeacherName, ss.SS_UnitTitle AS SyllabusTitle
                FROM dbo.LessonPlans_LP lp
                INNER JOIN dbo.Batches_BT bt ON bt.BT_Id = lp.LP_BatchId
                INNER JOIN dbo.Subjects_SB sb ON sb.SB_Id = lp.LP_SubjectId
                LEFT JOIN dbo.SubjectSyllabus_SS ss ON ss.SS_Id = lp.LP_SyllabusId
                {string.Format(TeacherNameOuterApply, "lp.LP_TeacherId")} tch
                WHERE lp.LP_TenantId = @TenantId AND lp.LP_IsActive = 1
                  AND (@BatchId IS NULL OR lp.LP_BatchId = @BatchId)
                  AND (@SubjectId IS NULL OR lp.LP_SubjectId = @SubjectId)
                  AND (@TeacherId IS NULL OR lp.LP_TeacherId = @TeacherId OR EXISTS (SELECT 1 FROM dbo.Teachers_T t WHERE t.T_Id = lp.LP_TeacherId AND t.T_UserId = @TeacherId))
                  AND (@StudentOnly = 0 OR (lp.LP_IsSharedWithStudents = 1 AND lp.LP_Status IN ('Published', 'Completed')))
                ORDER BY lp.LP_PlannedDate DESC, lp.LP_CreatedAt DESC";
            using var cmd = new SqlCommand(sql, conn);
            cmd.Parameters.Add("@TenantId", SqlDbType.UniqueIdentifier).Value = tenantId;
            cmd.Parameters.Add("@BatchId", SqlDbType.UniqueIdentifier).Value = (object?)batchId ?? DBNull.Value;
            cmd.Parameters.Add("@SubjectId", SqlDbType.UniqueIdentifier).Value = (object?)subjectId ?? DBNull.Value;
            cmd.Parameters.Add("@TeacherId", SqlDbType.UniqueIdentifier).Value = (object?)teacherId ?? DBNull.Value;
            cmd.Parameters.Add("@StudentOnly", SqlDbType.Bit).Value = studentViewOnly ? 1 : 0;

            await conn.OpenAsync();
            using var r = await cmd.ExecuteReaderAsync();
            while (await r.ReadAsync()) list.Add(MapLessonPlan(r));
            return list;
        }

        public async Task<LessonPlan?> GetLessonPlanByIdAsync(Guid tenantId, Guid id)
        {
            using var conn = _db.GetConnection();
            var sql = $@"
                SELECT lp.*, bt.BT_Name AS BatchName, sb.SB_Name AS SubjectName,
                       ISNULL(tch.TeacherName, '-') AS TeacherName, ss.SS_UnitTitle AS SyllabusTitle
                FROM dbo.LessonPlans_LP lp
                INNER JOIN dbo.Batches_BT bt ON bt.BT_Id = lp.LP_BatchId
                INNER JOIN dbo.Subjects_SB sb ON sb.SB_Id = lp.LP_SubjectId
                LEFT JOIN dbo.SubjectSyllabus_SS ss ON ss.SS_Id = lp.LP_SyllabusId
                {string.Format(TeacherNameOuterApply, "lp.LP_TeacherId")} tch
                WHERE lp.LP_TenantId = @TenantId AND lp.LP_Id = @Id";
            using var cmd = new SqlCommand(sql, conn);
            cmd.Parameters.Add("@TenantId", SqlDbType.UniqueIdentifier).Value = tenantId;
            cmd.Parameters.Add("@Id", SqlDbType.UniqueIdentifier).Value = id;
            await conn.OpenAsync();
            using var r = await cmd.ExecuteReaderAsync();
            return await r.ReadAsync() ? MapLessonPlan(r) : null;
        }

        public async Task<Guid> UpsertLessonPlanAsync(LessonPlan p)
        {
            p.LP_Id = p.LP_Id == Guid.Empty ? Guid.NewGuid() : p.LP_Id;
            using var conn = _db.GetConnection();
            const string sql = @"
                IF EXISTS (SELECT 1 FROM dbo.LessonPlans_LP WHERE LP_Id = @Id AND LP_TenantId = @TenantId)
                    UPDATE dbo.LessonPlans_LP SET
                        LP_BatchId = @BatchId, LP_SubjectId = @SubjectId, LP_SyllabusId = @SylId,
                        LP_Title = @Title, LP_Objectives = @Obj, LP_Content = @Content,
                        LP_PlannedDate = @Dt, LP_DurationMinutes = @Dur, LP_AttachmentUrl = @Url,
                        LP_IsSharedWithStudents = @Shared, LP_Status = @Status, LP_UpdatedAt = SYSUTCDATETIME()
                    WHERE LP_Id = @Id AND LP_TenantId = @TenantId
                ELSE
                    INSERT INTO dbo.LessonPlans_LP (
                        LP_Id, LP_TenantId, LP_BatchId, LP_SubjectId, LP_TeacherId, LP_SyllabusId,
                        LP_Title, LP_Objectives, LP_Content, LP_PlannedDate, LP_DurationMinutes,
                        LP_AttachmentUrl, LP_IsSharedWithStudents, LP_Status, LP_IsActive
                    ) VALUES (
                        @Id, @TenantId, @BatchId, @SubjectId, @TeacherId, @SylId,
                        @Title, @Obj, @Content, @Dt, @Dur,
                        @Url, @Shared, @Status, 1
                    )";
            using var cmd = new SqlCommand(sql, conn);
            cmd.Parameters.Add("@Id", SqlDbType.UniqueIdentifier).Value = p.LP_Id;
            cmd.Parameters.Add("@TenantId", SqlDbType.UniqueIdentifier).Value = p.LP_TenantId;
            cmd.Parameters.Add("@BatchId", SqlDbType.UniqueIdentifier).Value = p.LP_BatchId;
            cmd.Parameters.Add("@SubjectId", SqlDbType.UniqueIdentifier).Value = p.LP_SubjectId;
            cmd.Parameters.Add("@TeacherId", SqlDbType.UniqueIdentifier).Value = p.LP_TeacherId;
            cmd.Parameters.Add("@SylId", SqlDbType.UniqueIdentifier).Value = (object?)p.LP_SyllabusId ?? DBNull.Value;
            cmd.Parameters.Add("@Title", SqlDbType.NVarChar, 250).Value = p.LP_Title;
            cmd.Parameters.Add("@Obj", SqlDbType.NVarChar, 1000).Value = (object?)p.LP_Objectives ?? DBNull.Value;
            cmd.Parameters.Add("@Content", SqlDbType.NVarChar, -1).Value = (object?)p.LP_Content ?? DBNull.Value;
            cmd.Parameters.Add("@Dt", SqlDbType.Date).Value = p.LP_PlannedDate.Date;
            cmd.Parameters.Add("@Dur", SqlDbType.Int).Value = (object?)p.LP_DurationMinutes ?? DBNull.Value;
            cmd.Parameters.Add("@Url", SqlDbType.NVarChar, 500).Value = (object?)p.LP_AttachmentUrl ?? DBNull.Value;
            cmd.Parameters.Add("@Shared", SqlDbType.Bit).Value = p.LP_IsSharedWithStudents;
            cmd.Parameters.Add("@Status", SqlDbType.NVarChar, 20).Value = string.IsNullOrWhiteSpace(p.LP_Status) ? "Draft" : p.LP_Status;
            await conn.OpenAsync();
            await cmd.ExecuteNonQueryAsync();
            return p.LP_Id;
        }

        public async Task<bool> DeleteLessonPlanAsync(Guid tenantId, Guid id)
        {
            using var conn = _db.GetConnection();
            using var cmd = new SqlCommand("DELETE FROM dbo.LessonPlans_LP WHERE LP_Id = @Id AND LP_TenantId = @TenantId", conn);
            cmd.Parameters.Add("@Id", SqlDbType.UniqueIdentifier).Value = id;
            cmd.Parameters.Add("@TenantId", SqlDbType.UniqueIdentifier).Value = tenantId;
            await conn.OpenAsync();
            return await cmd.ExecuteNonQueryAsync() > 0;
        }

        // ---------------- Study Materials ----------------
        public async Task<List<StudyMaterial>> GetStudyMaterialsAsync(Guid tenantId, Guid? batchId = null, Guid? subjectId = null, Guid? teacherId = null, bool studentViewOnly = false)
        {
            var list = new List<StudyMaterial>();
            using var conn = _db.GetConnection();
            var sql = $@"
                SELECT sm.*, bt.BT_Name AS BatchName, sb.SB_Name AS SubjectName,
                       ISNULL(tch.TeacherName, '-') AS TeacherName
                FROM dbo.StudyMaterials_SM sm
                INNER JOIN dbo.Batches_BT bt ON bt.BT_Id = sm.SM_BatchId
                INNER JOIN dbo.Subjects_SB sb ON sb.SB_Id = sm.SM_SubjectId
                {string.Format(TeacherNameOuterApply, "sm.SM_TeacherId")} tch
                WHERE sm.SM_TenantId = @TenantId AND sm.SM_IsActive = 1
                  AND (@BatchId IS NULL OR sm.SM_BatchId = @BatchId)
                  AND (@SubjectId IS NULL OR sm.SM_SubjectId = @SubjectId)
                  AND (@TeacherId IS NULL OR sm.SM_TeacherId = @TeacherId OR EXISTS (SELECT 1 FROM dbo.Teachers_T t WHERE t.T_Id = sm.SM_TeacherId AND t.T_UserId = @TeacherId))
                  AND (@StudentOnly = 0 OR sm.SM_IsPublished = 1)
                ORDER BY sm.SM_CreatedAt DESC";
            using var cmd = new SqlCommand(sql, conn);
            cmd.Parameters.Add("@TenantId", SqlDbType.UniqueIdentifier).Value = tenantId;
            cmd.Parameters.Add("@BatchId", SqlDbType.UniqueIdentifier).Value = (object?)batchId ?? DBNull.Value;
            cmd.Parameters.Add("@SubjectId", SqlDbType.UniqueIdentifier).Value = (object?)subjectId ?? DBNull.Value;
            cmd.Parameters.Add("@TeacherId", SqlDbType.UniqueIdentifier).Value = (object?)teacherId ?? DBNull.Value;
            cmd.Parameters.Add("@StudentOnly", SqlDbType.Bit).Value = studentViewOnly ? 1 : 0;

            await conn.OpenAsync();
            using var r = await cmd.ExecuteReaderAsync();
            while (await r.ReadAsync()) list.Add(MapStudyMaterial(r));
            return list;
        }

        public async Task<StudyMaterial?> GetStudyMaterialByIdAsync(Guid tenantId, Guid id)
        {
            using var conn = _db.GetConnection();
            var sql = $@"
                SELECT sm.*, bt.BT_Name AS BatchName, sb.SB_Name AS SubjectName,
                       ISNULL(tch.TeacherName, '-') AS TeacherName
                FROM dbo.StudyMaterials_SM sm
                INNER JOIN dbo.Batches_BT bt ON bt.BT_Id = sm.SM_BatchId
                INNER JOIN dbo.Subjects_SB sb ON sb.SB_Id = sm.SM_SubjectId
                {string.Format(TeacherNameOuterApply, "sm.SM_TeacherId")} tch
                WHERE sm.SM_TenantId = @TenantId AND sm.SM_Id = @Id";
            using var cmd = new SqlCommand(sql, conn);
            cmd.Parameters.Add("@TenantId", SqlDbType.UniqueIdentifier).Value = tenantId;
            cmd.Parameters.Add("@Id", SqlDbType.UniqueIdentifier).Value = id;
            await conn.OpenAsync();
            using var r = await cmd.ExecuteReaderAsync();
            return await r.ReadAsync() ? MapStudyMaterial(r) : null;
        }

        public async Task<Guid> CreateStudyMaterialAsync(StudyMaterial item)
        {
            item.SM_Id = item.SM_Id == Guid.Empty ? Guid.NewGuid() : item.SM_Id;
            using var conn = _db.GetConnection();
            const string sql = @"
                INSERT INTO dbo.StudyMaterials_SM (
                    SM_Id, SM_TenantId, SM_BatchId, SM_SubjectId, SM_TeacherId, SM_SyllabusId,
                    SM_Title, SM_Description, SM_MaterialType, SM_FileUrl, SM_IsPublished, SM_IsActive
                ) VALUES (
                    @Id, @TenantId, @BatchId, @SubjectId, @TeacherId, @SylId,
                    @Title, @Desc, @Type, @Url, @Pub, 1
                )";
            using var cmd = new SqlCommand(sql, conn);
            cmd.Parameters.Add("@Id", SqlDbType.UniqueIdentifier).Value = item.SM_Id;
            cmd.Parameters.Add("@TenantId", SqlDbType.UniqueIdentifier).Value = item.SM_TenantId;
            cmd.Parameters.Add("@BatchId", SqlDbType.UniqueIdentifier).Value = item.SM_BatchId;
            cmd.Parameters.Add("@SubjectId", SqlDbType.UniqueIdentifier).Value = item.SM_SubjectId;
            cmd.Parameters.Add("@TeacherId", SqlDbType.UniqueIdentifier).Value = item.SM_TeacherId;
            cmd.Parameters.Add("@SylId", SqlDbType.UniqueIdentifier).Value = (object?)item.SM_SyllabusId ?? DBNull.Value;
            cmd.Parameters.Add("@Title", SqlDbType.NVarChar, 250).Value = item.SM_Title;
            cmd.Parameters.Add("@Desc", SqlDbType.NVarChar, 1000).Value = (object?)item.SM_Description ?? DBNull.Value;
            cmd.Parameters.Add("@Type", SqlDbType.NVarChar, 30).Value = string.IsNullOrWhiteSpace(item.SM_MaterialType) ? "Document" : item.SM_MaterialType;
            cmd.Parameters.Add("@Url", SqlDbType.NVarChar, 500).Value = item.SM_FileUrl;
            cmd.Parameters.Add("@Pub", SqlDbType.Bit).Value = item.SM_IsPublished;
            await conn.OpenAsync();
            await cmd.ExecuteNonQueryAsync();
            return item.SM_Id;
        }

        public async Task<bool> ToggleStudyMaterialPublishAsync(Guid tenantId, Guid id, bool isPublished)
        {
            using var conn = _db.GetConnection();
            using var cmd = new SqlCommand("UPDATE dbo.StudyMaterials_SM SET SM_IsPublished = @Pub, SM_UpdatedAt = SYSUTCDATETIME() WHERE SM_Id = @Id AND SM_TenantId = @TenantId", conn);
            cmd.Parameters.Add("@Pub", SqlDbType.Bit).Value = isPublished;
            cmd.Parameters.Add("@Id", SqlDbType.UniqueIdentifier).Value = id;
            cmd.Parameters.Add("@TenantId", SqlDbType.UniqueIdentifier).Value = tenantId;
            await conn.OpenAsync();
            return await cmd.ExecuteNonQueryAsync() > 0;
        }

        public async Task<bool> DeleteStudyMaterialAsync(Guid tenantId, Guid id)
        {
            using var conn = _db.GetConnection();
            using var cmd = new SqlCommand("DELETE FROM dbo.StudyMaterials_SM WHERE SM_Id = @Id AND SM_TenantId = @TenantId", conn);
            cmd.Parameters.Add("@Id", SqlDbType.UniqueIdentifier).Value = id;
            cmd.Parameters.Add("@TenantId", SqlDbType.UniqueIdentifier).Value = tenantId;
            await conn.OpenAsync();
            return await cmd.ExecuteNonQueryAsync() > 0;
        }

        // ---------------- Online Classes ----------------
        public async Task<List<OnlineClassSession>> GetOnlineClassesAsync(Guid tenantId, Guid? batchId = null, Guid? subjectId = null, Guid? teacherId = null, bool studentViewOnly = false)
        {
            var list = new List<OnlineClassSession>();
            using var conn = _db.GetConnection();
            var sql = $@"
                SELECT oc.*, bt.BT_Name AS BatchName, sb.SB_Name AS SubjectName,
                       ISNULL(tch.TeacherName, '-') AS TeacherName
                FROM dbo.OnlineClasses_OC oc
                INNER JOIN dbo.Batches_BT bt ON bt.BT_Id = oc.OC_BatchId
                INNER JOIN dbo.Subjects_SB sb ON sb.SB_Id = oc.OC_SubjectId
                {string.Format(TeacherNameOuterApply, "oc.OC_TeacherId")} tch
                WHERE oc.OC_TenantId = @TenantId AND oc.OC_IsActive = 1
                  AND (@BatchId IS NULL OR oc.OC_BatchId = @BatchId)
                  AND (@SubjectId IS NULL OR oc.OC_SubjectId = @SubjectId)
                  AND (@TeacherId IS NULL OR oc.OC_TeacherId = @TeacherId OR EXISTS (SELECT 1 FROM dbo.Teachers_T t WHERE t.T_Id = oc.OC_TeacherId AND t.T_UserId = @TeacherId))
                  AND (@StudentOnly = 0 OR (oc.OC_IsPublished = 1 AND oc.OC_Status <> 'Cancelled'))
                ORDER BY oc.OC_ScheduledDate DESC, oc.OC_StartTime";
            using var cmd = new SqlCommand(sql, conn);
            cmd.Parameters.Add("@TenantId", SqlDbType.UniqueIdentifier).Value = tenantId;
            cmd.Parameters.Add("@BatchId", SqlDbType.UniqueIdentifier).Value = (object?)batchId ?? DBNull.Value;
            cmd.Parameters.Add("@SubjectId", SqlDbType.UniqueIdentifier).Value = (object?)subjectId ?? DBNull.Value;
            cmd.Parameters.Add("@TeacherId", SqlDbType.UniqueIdentifier).Value = (object?)teacherId ?? DBNull.Value;
            cmd.Parameters.Add("@StudentOnly", SqlDbType.Bit).Value = studentViewOnly ? 1 : 0;

            await conn.OpenAsync();
            using var r = await cmd.ExecuteReaderAsync();
            while (await r.ReadAsync()) list.Add(MapOnlineClass(r));
            return list;
        }

        public async Task<OnlineClassSession?> GetOnlineClassByIdAsync(Guid tenantId, Guid id)
        {
            using var conn = _db.GetConnection();
            var sql = $@"
                SELECT oc.*, bt.BT_Name AS BatchName, sb.SB_Name AS SubjectName,
                       ISNULL(tch.TeacherName, '-') AS TeacherName
                FROM dbo.OnlineClasses_OC oc
                INNER JOIN dbo.Batches_BT bt ON bt.BT_Id = oc.OC_BatchId
                INNER JOIN dbo.Subjects_SB sb ON sb.SB_Id = oc.OC_SubjectId
                {string.Format(TeacherNameOuterApply, "oc.OC_TeacherId")} tch
                WHERE oc.OC_TenantId = @TenantId AND oc.OC_Id = @Id";
            using var cmd = new SqlCommand(sql, conn);
            cmd.Parameters.Add("@TenantId", SqlDbType.UniqueIdentifier).Value = tenantId;
            cmd.Parameters.Add("@Id", SqlDbType.UniqueIdentifier).Value = id;
            await conn.OpenAsync();
            using var r = await cmd.ExecuteReaderAsync();
            return await r.ReadAsync() ? MapOnlineClass(r) : null;
        }

        public async Task<Guid> UpsertOnlineClassAsync(OnlineClassSession oc)
        {
            oc.OC_Id = oc.OC_Id == Guid.Empty ? Guid.NewGuid() : oc.OC_Id;
            using var conn = _db.GetConnection();
            const string sql = @"
                IF EXISTS (SELECT 1 FROM dbo.OnlineClasses_OC WHERE OC_Id = @Id AND OC_TenantId = @TenantId)
                    UPDATE dbo.OnlineClasses_OC SET
                        OC_BatchId = @BatchId, OC_SubjectId = @SubjectId, OC_Title = @Title, OC_Description = @Desc,
                        OC_ScheduledDate = @Dt, OC_StartTime = @St, OC_EndTime = @Et, OC_MeetingUrl = @Url,
                        OC_Platform = @Plat, OC_Status = @Status, OC_IsPublished = @Pub, OC_UpdatedAt = SYSUTCDATETIME()
                    WHERE OC_Id = @Id AND OC_TenantId = @TenantId
                ELSE
                    INSERT INTO dbo.OnlineClasses_OC (
                        OC_Id, OC_TenantId, OC_BatchId, OC_SubjectId, OC_TeacherId, OC_Title, OC_Description,
                        OC_ScheduledDate, OC_StartTime, OC_EndTime, OC_MeetingUrl, OC_Platform, OC_Status, OC_IsPublished, OC_IsActive
                    ) VALUES (
                        @Id, @TenantId, @BatchId, @SubjectId, @TeacherId, @Title, @Desc,
                        @Dt, @St, @Et, @Url, @Plat, @Status, @Pub, 1
                    )";
            using var cmd = new SqlCommand(sql, conn);
            cmd.Parameters.Add("@Id", SqlDbType.UniqueIdentifier).Value = oc.OC_Id;
            cmd.Parameters.Add("@TenantId", SqlDbType.UniqueIdentifier).Value = oc.OC_TenantId;
            cmd.Parameters.Add("@BatchId", SqlDbType.UniqueIdentifier).Value = oc.OC_BatchId;
            cmd.Parameters.Add("@SubjectId", SqlDbType.UniqueIdentifier).Value = oc.OC_SubjectId;
            cmd.Parameters.Add("@TeacherId", SqlDbType.UniqueIdentifier).Value = oc.OC_TeacherId;
            cmd.Parameters.Add("@Title", SqlDbType.NVarChar, 250).Value = oc.OC_Title;
            cmd.Parameters.Add("@Desc", SqlDbType.NVarChar, 1000).Value = (object?)oc.OC_Description ?? DBNull.Value;
            cmd.Parameters.Add("@Dt", SqlDbType.Date).Value = oc.OC_ScheduledDate.Date;
            cmd.Parameters.Add("@St", SqlDbType.Time).Value = oc.OC_StartTime;
            cmd.Parameters.Add("@Et", SqlDbType.Time).Value = oc.OC_EndTime;
            cmd.Parameters.Add("@Url", SqlDbType.NVarChar, 500).Value = oc.OC_MeetingUrl;
            cmd.Parameters.Add("@Plat", SqlDbType.NVarChar, 50).Value = (object?)oc.OC_Platform ?? "Google Meet";
            cmd.Parameters.Add("@Status", SqlDbType.NVarChar, 20).Value = string.IsNullOrWhiteSpace(oc.OC_Status) ? "Scheduled" : oc.OC_Status;
            cmd.Parameters.Add("@Pub", SqlDbType.Bit).Value = oc.OC_IsPublished;
            await conn.OpenAsync();
            await cmd.ExecuteNonQueryAsync();
            return oc.OC_Id;
        }

        public async Task<bool> UpdateOnlineClassStatusAsync(Guid tenantId, Guid id, string status)
        {
            using var conn = _db.GetConnection();
            using var cmd = new SqlCommand("UPDATE dbo.OnlineClasses_OC SET OC_Status = @Status, OC_UpdatedAt = SYSUTCDATETIME() WHERE OC_Id = @Id AND OC_TenantId = @TenantId", conn);
            cmd.Parameters.Add("@Status", SqlDbType.NVarChar, 20).Value = status;
            cmd.Parameters.Add("@Id", SqlDbType.UniqueIdentifier).Value = id;
            cmd.Parameters.Add("@TenantId", SqlDbType.UniqueIdentifier).Value = tenantId;
            await conn.OpenAsync();
            return await cmd.ExecuteNonQueryAsync() > 0;
        }

        public async Task<bool> DeleteOnlineClassAsync(Guid tenantId, Guid id)
        {
            using var conn = _db.GetConnection();
            using var cmd = new SqlCommand("DELETE FROM dbo.OnlineClasses_OC WHERE OC_Id = @Id AND OC_TenantId = @TenantId", conn);
            cmd.Parameters.Add("@Id", SqlDbType.UniqueIdentifier).Value = id;
            cmd.Parameters.Add("@TenantId", SqlDbType.UniqueIdentifier).Value = tenantId;
            await conn.OpenAsync();
            return await cmd.ExecuteNonQueryAsync() > 0;
        }

        // ---------------- Student Diary ----------------
        public async Task<List<StudentDiaryEntry>> GetDiaryEntriesAsync(Guid tenantId, Guid? batchId = null, Guid? studentId = null, Guid? teacherId = null, bool studentViewOnly = false)
        {
            var list = new List<StudentDiaryEntry>();
            using var conn = _db.GetConnection();
            var sql = $@"
                SELECT sd.*, bt.BT_Name AS BatchName,
                       CASE WHEN sd.SD_StudentId IS NULL THEN 'Whole Section' ELSE LTRIM(RTRIM(CONCAT(s.S_FirstName, ' ', s.S_LastName))) END AS StudentName,
                       sb.SB_Name AS SubjectName,
                       ISNULL(tch.TeacherName, '-') AS TeacherName
                FROM dbo.StudentDiary_SD sd
                INNER JOIN dbo.Batches_BT bt ON bt.BT_Id = sd.SD_BatchId
                LEFT JOIN dbo.Students_S s ON s.S_Id = sd.SD_StudentId
                LEFT JOIN dbo.Subjects_SB sb ON sb.SB_Id = sd.SD_SubjectId
                {string.Format(TeacherNameOuterApply, "sd.SD_TeacherId")} tch
                WHERE sd.SD_TenantId = @TenantId AND sd.SD_IsActive = 1
                  AND (@BatchId IS NULL OR sd.SD_BatchId = @BatchId)
                  AND (@StudentId IS NULL OR sd.SD_StudentId IS NULL OR sd.SD_StudentId = @StudentId)
                  AND (@TeacherId IS NULL OR sd.SD_TeacherId = @TeacherId OR EXISTS (SELECT 1 FROM dbo.Teachers_T t WHERE t.T_Id = sd.SD_TeacherId AND t.T_UserId = @TeacherId))
                  AND (@StudentOnly = 0 OR sd.SD_IsPublished = 1)
                ORDER BY sd.SD_EntryDate DESC, sd.SD_CreatedAt DESC";
            using var cmd = new SqlCommand(sql, conn);
            cmd.Parameters.Add("@TenantId", SqlDbType.UniqueIdentifier).Value = tenantId;
            cmd.Parameters.Add("@BatchId", SqlDbType.UniqueIdentifier).Value = (object?)batchId ?? DBNull.Value;
            cmd.Parameters.Add("@StudentId", SqlDbType.UniqueIdentifier).Value = (object?)studentId ?? DBNull.Value;
            cmd.Parameters.Add("@TeacherId", SqlDbType.UniqueIdentifier).Value = (object?)teacherId ?? DBNull.Value;
            cmd.Parameters.Add("@StudentOnly", SqlDbType.Bit).Value = studentViewOnly ? 1 : 0;

            await conn.OpenAsync();
            using var r = await cmd.ExecuteReaderAsync();
            while (await r.ReadAsync()) list.Add(MapDiary(r));
            return list;
        }

        public async Task<Guid> CreateDiaryEntryAsync(StudentDiaryEntry entry)
        {
            entry.SD_Id = entry.SD_Id == Guid.Empty ? Guid.NewGuid() : entry.SD_Id;
            using var conn = _db.GetConnection();
            const string sql = @"
                INSERT INTO dbo.StudentDiary_SD (
                    SD_Id, SD_TenantId, SD_BatchId, SD_StudentId, SD_SubjectId, SD_TeacherId,
                    SD_EntryDate, SD_Category, SD_Title, SD_Note, SD_IsPublished, SD_IsActive
                ) VALUES (
                    @Id, @TenantId, @BatchId, @StudentId, @SubjectId, @TeacherId,
                    @Dt, @Cat, @Title, @Note, @Pub, 1
                )";
            using var cmd = new SqlCommand(sql, conn);
            cmd.Parameters.Add("@Id", SqlDbType.UniqueIdentifier).Value = entry.SD_Id;
            cmd.Parameters.Add("@TenantId", SqlDbType.UniqueIdentifier).Value = entry.SD_TenantId;
            cmd.Parameters.Add("@BatchId", SqlDbType.UniqueIdentifier).Value = entry.SD_BatchId;
            cmd.Parameters.Add("@StudentId", SqlDbType.UniqueIdentifier).Value = (object?)entry.SD_StudentId ?? DBNull.Value;
            cmd.Parameters.Add("@SubjectId", SqlDbType.UniqueIdentifier).Value = (object?)entry.SD_SubjectId ?? DBNull.Value;
            cmd.Parameters.Add("@TeacherId", SqlDbType.UniqueIdentifier).Value = entry.SD_TeacherId;
            cmd.Parameters.Add("@Dt", SqlDbType.Date).Value = entry.SD_EntryDate.Date;
            cmd.Parameters.Add("@Cat", SqlDbType.NVarChar, 40).Value = string.IsNullOrWhiteSpace(entry.SD_Category) ? "General" : entry.SD_Category;
            cmd.Parameters.Add("@Title", SqlDbType.NVarChar, 200).Value = entry.SD_Title;
            cmd.Parameters.Add("@Note", SqlDbType.NVarChar, -1).Value = entry.SD_Note;
            cmd.Parameters.Add("@Pub", SqlDbType.Bit).Value = entry.SD_IsPublished;
            await conn.OpenAsync();
            await cmd.ExecuteNonQueryAsync();
            return entry.SD_Id;
        }

        public async Task<bool> DeleteDiaryEntryAsync(Guid tenantId, Guid id)
        {
            using var conn = _db.GetConnection();
            using var cmd = new SqlCommand("DELETE FROM dbo.StudentDiary_SD WHERE SD_Id = @Id AND SD_TenantId = @TenantId", conn);
            cmd.Parameters.Add("@Id", SqlDbType.UniqueIdentifier).Value = id;
            cmd.Parameters.Add("@TenantId", SqlDbType.UniqueIdentifier).Value = tenantId;
            await conn.OpenAsync();
            return await cmd.ExecuteNonQueryAsync() > 0;
        }

        // ---------------- Admin Reports ----------------
        public async Task<AcademicDeliveryReportsViewModel> GetAdminReportsAsync(Guid tenantId, Guid? academicYearId = null)
        {
            var vm = new AcademicDeliveryReportsViewModel { AcademicYearFilter = academicYearId };
            using var conn = _db.GetConnection();
            const string sql = @"
                -- 1. Unassigned Subjects (Course-Subject mapped to active Batch with no Teacher Allocation)
                SELECT bt.BT_Name AS PrimaryLabel, sb.SB_Name AS SecondaryLabel, c.C_Name AS DetailLabel, 1 AS Cnt
                FROM dbo.Batches_BT bt
                INNER JOIN dbo.Courses_C c ON c.C_Id = bt.BT_CourseId
                INNER JOIN dbo.CourseSubjects_CS cs ON cs.CS_CourseId = bt.BT_CourseId
                    AND (cs.CS_AcademicYearId IS NULL OR cs.CS_AcademicYearId = bt.BT_AcademicYearId)
                    AND cs.CS_IsActive = 1
                INNER JOIN dbo.Subjects_SB sb ON sb.SB_Id = cs.CS_SubjectId AND sb.SB_IsActive = 1
                WHERE bt.BT_TenantId = @TenantId AND LOWER(bt.BT_Status) = 'active'
                  AND (@AyId IS NULL OR bt.BT_AcademicYearId = @AyId)
                  AND NOT EXISTS (
                      SELECT 1 FROM dbo.TeacherSubjectAllocations_TSA tsa
                      WHERE tsa.TSA_BatchId = bt.BT_Id AND tsa.TSA_SubjectId = sb.SB_Id AND tsa.TSA_IsActive = 1
                  )
                ORDER BY c.C_Name, bt.BT_Name, sb.SB_Name;

                -- 2. Teachers with Zero Load
                SELECT COALESCE(NULLIF(LTRIM(RTRIM(t.T_FullName)), ''), t.T_EmployeeCode) AS PrimaryLabel,
                       ISNULL(t.T_Department, '-') AS SecondaryLabel, t.T_EmployeeCode AS DetailLabel, 0 AS Cnt
                FROM dbo.Teachers_T t
                WHERE t.T_TenantId = @TenantId AND t.T_IsActive = 1 AND LOWER(t.T_Status) = 'active'
                  AND NOT EXISTS (
                      SELECT 1 FROM dbo.TeacherSubjectAllocations_TSA tsa
                      WHERE tsa.TSA_TeacherId IN (t.T_Id, ISNULL(t.T_UserId, t.T_Id))
                        AND tsa.TSA_IsActive = 1
                        AND (@AyId IS NULL OR tsa.TSA_AcademicYearId = @AyId)
                  )
                ORDER BY PrimaryLabel;

                -- 3. Overloaded Teachers (allocated periods or timetable periods exceeding MaxWeeklyPeriods or >20)
                SELECT COALESCE(NULLIF(LTRIM(RTRIM(t.T_FullName)), ''), t.T_EmployeeCode) AS PrimaryLabel,
                       'Assigned Load vs Max Limit' AS SecondaryLabel,
                       'Limit: ' + CAST(MAX(ISNULL(tsa.TSA_MaxWeeklyPeriods, 20)) AS NVARCHAR(10)) AS DetailLabel,
                       ISNULL(SUM(ISNULL(cs.CS_WeeklyPeriods, 4)), 0) AS Cnt
                FROM dbo.TeacherSubjectAllocations_TSA tsa
                INNER JOIN dbo.Teachers_T t ON (t.T_Id = tsa.TSA_TeacherId OR t.T_UserId = tsa.TSA_TeacherId)
                INNER JOIN dbo.Batches_BT bt ON bt.BT_Id = tsa.TSA_BatchId
                LEFT JOIN dbo.CourseSubjects_CS cs ON cs.CS_CourseId = bt.BT_CourseId AND cs.CS_SubjectId = tsa.TSA_SubjectId AND cs.CS_IsActive = 1
                WHERE tsa.TSA_TenantId = @TenantId AND tsa.TSA_IsActive = 1
                  AND (@AyId IS NULL OR tsa.TSA_AcademicYearId = @AyId)
                GROUP BY t.T_Id, t.T_FullName, t.T_EmployeeCode
                HAVING ISNULL(SUM(ISNULL(cs.CS_WeeklyPeriods, 4)), 0) > MAX(ISNULL(tsa.TSA_MaxWeeklyPeriods, 20))
                ORDER BY Cnt DESC;

                -- 4. Classes/Sections without a Class Teacher
                SELECT bt.BT_Name AS PrimaryLabel, c.C_Name AS SecondaryLabel, ay.AY_Name AS DetailLabel, 1 AS Cnt
                FROM dbo.Batches_BT bt
                INNER JOIN dbo.Courses_C c ON c.C_Id = bt.BT_CourseId
                INNER JOIN dbo.AcademicYears_AY ay ON ay.AY_Id = bt.BT_AcademicYearId
                WHERE bt.BT_TenantId = @TenantId AND LOWER(bt.BT_Status) = 'active'
                  AND (@AyId IS NULL OR bt.BT_AcademicYearId = @AyId)
                  AND bt.BT_ClassTeacherId IS NULL
                ORDER BY c.C_Name, bt.BT_Name;

                -- 5. Subjects without Syllabus
                SELECT c.C_Name AS PrimaryLabel, sb.SB_Name AS SecondaryLabel, ISNULL(ay.AY_Name, 'All Years') AS DetailLabel, 0 AS Cnt
                FROM dbo.CourseSubjects_CS cs
                INNER JOIN dbo.Courses_C c ON c.C_Id = cs.CS_CourseId
                INNER JOIN dbo.Subjects_SB sb ON sb.SB_Id = cs.CS_SubjectId AND sb.SB_IsActive = 1
                LEFT JOIN dbo.AcademicYears_AY ay ON ay.AY_Id = cs.CS_AcademicYearId
                WHERE c.C_TenantId = @TenantId AND cs.CS_IsActive = 1
                  AND (@AyId IS NULL OR cs.CS_AcademicYearId IS NULL OR cs.CS_AcademicYearId = @AyId)
                  AND NOT EXISTS (
                      SELECT 1 FROM dbo.SubjectSyllabus_SS ss
                      WHERE ss.SS_CourseId = cs.CS_CourseId AND ss.SS_SubjectId = cs.CS_SubjectId AND ss.SS_IsActive = 1
                  )
                ORDER BY c.C_Name, sb.SB_Name;";

            using var cmd = new SqlCommand(sql, conn);
            cmd.Parameters.Add("@TenantId", SqlDbType.UniqueIdentifier).Value = tenantId;
            cmd.Parameters.Add("@AyId", SqlDbType.UniqueIdentifier).Value = (object?)academicYearId ?? DBNull.Value;

            await conn.OpenAsync();
            using var r = await cmd.ExecuteReaderAsync();

            static async Task<List<AcademicReportRow>> ReadRowsAsync(SqlDataReader reader)
            {
                var rows = new List<AcademicReportRow>();
                while (await reader.ReadAsync())
                {
                    rows.Add(new AcademicReportRow
                    {
                        PrimaryLabel = reader[0] as string ?? "-",
                        SecondaryLabel = reader[1] as string ?? "-",
                        DetailLabel = reader[2] as string ?? "-",
                        CountValue = Convert.ToInt32(reader[3])
                    });
                }
                return rows;
            }

            vm.UnassignedSubjects = await ReadRowsAsync(r);
            if (await r.NextResultAsync()) vm.TeachersWithNoLoad = await ReadRowsAsync(r);
            if (await r.NextResultAsync()) vm.OverloadedTeachers = await ReadRowsAsync(r);
            if (await r.NextResultAsync()) vm.BatchesWithoutClassTeacher = await ReadRowsAsync(r);
            if (await r.NextResultAsync()) vm.SubjectsWithoutSyllabus = await ReadRowsAsync(r);

            return vm;
        }

        // ---------------- Teacher Dashboard ----------------
        public async Task<TeacherWorkspaceViewModel> GetTeacherDashboardAsync(Guid tenantId, Guid userOrTeacherId, bool isAdmin)
        {
            var vm = new TeacherWorkspaceViewModel { IsAdmin = isAdmin };
            var today = DateTime.UtcNow.Date;
            int isoDay = today.DayOfWeek == DayOfWeek.Sunday ? 7 : (int)today.DayOfWeek;

            vm.TodayHolidayName = await CheckHolidayOnDateAsync(tenantId, today);
            vm.MyAllocations = await GetAllocationsAsync(tenantId, null, null, isAdmin ? null : userOrTeacherId);
            vm.TodaySubstitutions = await GetSubstitutionsAsync(tenantId, null, isAdmin ? null : userOrTeacherId, today);

            using var conn = _db.GetConnection();
            const string sql = @"
                -- Today's timetable slots for this teacher (or all if admin)
                SELECT tt.TT_Id, tt.TT_DayOfWeek, tt.TT_StartTime, tt.TT_EndTime,
                       bt.BT_Name AS BatchName, sb.SB_Name AS SubjectName, cr.CR_Name AS ClassroomName
                FROM dbo.Timetables_TT tt
                INNER JOIN dbo.Batches_BT bt ON bt.BT_Id = tt.TT_BatchId
                INNER JOIN dbo.Subjects_SB sb ON sb.SB_Id = tt.TT_SubjectId
                LEFT JOIN dbo.Classrooms_CR cr ON cr.CR_Id = tt.TT_ClassroomId
                WHERE tt.TT_TenantId = @TenantId AND ISNULL(tt.TT_IsActive, 1) = 1
                  AND tt.TT_DayOfWeek = @IsoDay
                  AND (tt.TT_EffectiveFrom IS NULL OR tt.TT_EffectiveFrom <= @Today)
                  AND (tt.TT_EffectiveTo IS NULL OR tt.TT_EffectiveTo >= @Today)
                  AND (@IsAdmin = 1 OR tt.TT_StaffId = @TId OR EXISTS (SELECT 1 FROM dbo.Teachers_T t WHERE t.T_Id = tt.TT_StaffId AND t.T_UserId = @TId))
                ORDER BY tt.TT_StartTime;

                -- Pending homework submissions count to review
                SELECT COUNT(1)
                FROM dbo.HomeTaskSubmissions_HTS hts
                INNER JOIN dbo.HomeTasks_HT ht ON ht.HT_Id = hts.HTS_HomeTaskId
                WHERE ht.HT_TenantId = @TenantId AND hts.HTS_Status = 'Submitted'
                  AND (@IsAdmin = 1 OR ht.HT_TeacherId = @TId OR EXISTS (
                      SELECT 1 FROM dbo.TeacherSubjectAllocations_TSA tsa
                      WHERE tsa.TSA_BatchId = ht.HT_BatchId AND tsa.TSA_SubjectId = ht.HT_SubjectId AND tsa.TSA_IsActive = 1
                        AND (tsa.TSA_TeacherId = @TId OR EXISTS (SELECT 1 FROM dbo.Teachers_T t WHERE t.T_Id = tsa.TSA_TeacherId AND t.T_UserId = @TId))
                  ));

                -- Upcoming deadlines (next 7 days)
                SELECT TOP 8 ht.HT_Id, bt.BT_Name AS BatchName, sb.SB_Name AS SubjectName, ht.HT_Title,
                       ht.HT_AssignedDate, ht.HT_DueDate, ht.HT_MaxMarks, ht.HT_Status, ht.HT_IsActive,
                       (SELECT COUNT(1) FROM dbo.HomeTaskSubmissions_HTS s WHERE s.HTS_HomeTaskId = ht.HT_Id) AS SubmissionCount
                FROM dbo.HomeTasks_HT ht
                INNER JOIN dbo.Batches_BT bt ON bt.BT_Id = ht.HT_BatchId
                INNER JOIN dbo.Subjects_SB sb ON sb.SB_Id = ht.HT_SubjectId
                WHERE ht.HT_TenantId = @TenantId AND ht.HT_IsActive = 1 AND ht.HT_Status IN ('Active', 'Published')
                  AND ht.HT_DueDate >= @Today
                  AND (@IsAdmin = 1 OR ht.HT_TeacherId = @TId OR EXISTS (
                      SELECT 1 FROM dbo.TeacherSubjectAllocations_TSA tsa
                      WHERE tsa.TSA_BatchId = ht.HT_BatchId AND tsa.TSA_SubjectId = ht.HT_SubjectId AND tsa.TSA_IsActive = 1
                        AND (tsa.TSA_TeacherId = @TId OR EXISTS (SELECT 1 FROM dbo.Teachers_T t WHERE t.T_Id = tsa.TSA_TeacherId AND t.T_UserId = @TId))
                  ))
                ORDER BY ht.HT_DueDate ASC;";

            using var cmd = new SqlCommand(sql, conn);
            cmd.Parameters.Add("@TenantId", SqlDbType.UniqueIdentifier).Value = tenantId;
            cmd.Parameters.Add("@IsoDay", SqlDbType.Int).Value = isoDay;
            cmd.Parameters.Add("@Today", SqlDbType.Date).Value = today;
            cmd.Parameters.Add("@IsAdmin", SqlDbType.Bit).Value = isAdmin ? 1 : 0;
            cmd.Parameters.Add("@TId", SqlDbType.UniqueIdentifier).Value = userOrTeacherId;

            await conn.OpenAsync();
            using var r = await cmd.ExecuteReaderAsync();
            while (await r.ReadAsync())
            {
                vm.TodayPeriods.Add(new Timetable
                {
                    TT_Id = r.GetGuid(0),
                    TT_DayOfWeek = Convert.ToInt32(r[1]),
                    TT_StartTime = (TimeSpan)r[2],
                    TT_EndTime = (TimeSpan)r[3],
                    BatchName = r[4] as string ?? "-",
                    SubjectName = r[5] as string ?? "-",
                    ClassroomName = r[6] as string ?? "-"
                });
            }

            if (await r.NextResultAsync() && await r.ReadAsync())
            {
                vm.PendingSubmissionsToReview = Convert.ToInt32(r[0]);
            }

            if (await r.NextResultAsync())
            {
                while (await r.ReadAsync())
                {
                    vm.UpcomingTasks.Add(new HomeTaskListItemViewModel
                    {
                        HT_Id = r.GetGuid(0),
                        BatchName = r.GetString(1),
                        SubjectName = r.GetString(2),
                        HT_Title = r.GetString(3),
                        HT_AssignedDate = r.GetDateTime(4),
                        HT_DueDate = r.GetDateTime(5),
                        HT_MaxMarks = r[6] as decimal?,
                        HT_Status = r.GetString(7),
                        HT_IsActive = r.GetBoolean(8),
                        SubmissionCount = Convert.ToInt32(r[9])
                    });
                }
                vm.UpcomingDeadlinesCount = vm.UpcomingTasks.Count;
            }

            vm.UpcomingOnlineClasses = await GetOnlineClassesAsync(tenantId, null, null, isAdmin ? null : userOrTeacherId, studentViewOnly: true);
            return vm;
        }

        // ---------------- Student Portal Learning Feed (Lesson Plans + Materials + Online Classes + Diary) ----------------
        public async Task<(List<LessonPlan> Lessons, List<StudyMaterial> Materials, List<OnlineClassSession> Classes, List<StudentDiaryEntry> Diary)> GetStudentLearningFeedAsync(Guid tenantId, Guid studentId)
        {
            var lessons = new List<LessonPlan>();
            var materials = new List<StudyMaterial>();
            var classes = new List<OnlineClassSession>();
            var diary = new List<StudentDiaryEntry>();

            using var conn = _db.GetConnection();
            const string electiveClause = @"
                (NOT EXISTS (SELECT 1 FROM dbo.CourseSubjects_CS cs WHERE cs.CS_CourseId = bt.BT_CourseId AND cs.CS_SubjectId = {0} AND cs.CS_IsActive = 1 AND cs.CS_IsMandatory = 0)
                 OR EXISTS (SELECT 1 FROM dbo.StudentSubjects_SSB ssb WHERE ssb.SSB_StudentId = @StudentId AND ssb.SSB_BatchId = bt.BT_Id AND ssb.SSB_SubjectId = {0} AND ssb.SSB_IsActive = 1))";

            var sql = $@"
                DECLARE @BatchId UNIQUEIDENTIFIER, @CourseId UNIQUEIDENTIFIER;
                SELECT TOP 1 @BatchId = bt.BT_Id, @CourseId = bt.BT_CourseId
                FROM dbo.BatchStudents_BS bs
                INNER JOIN dbo.Batches_BT bt ON bt.BT_Id = bs.BS_BatchId
                WHERE bs.BS_StudentId = @StudentId AND bs.BS_LeftAt IS NULL;

                -- 1. Shared Lesson Plans
                SELECT lp.*, bt.BT_Name AS BatchName, sb.SB_Name AS SubjectName,
                       ISNULL(tch.TeacherName, '-') AS TeacherName, ss.SS_UnitTitle AS SyllabusTitle
                FROM dbo.LessonPlans_LP lp
                INNER JOIN dbo.Batches_BT bt ON bt.BT_Id = lp.LP_BatchId
                INNER JOIN dbo.Subjects_SB sb ON sb.SB_Id = lp.LP_SubjectId
                LEFT JOIN dbo.SubjectSyllabus_SS ss ON ss.SS_Id = lp.LP_SyllabusId
                {string.Format(TeacherNameOuterApply, "lp.LP_TeacherId")} tch
                WHERE lp.LP_TenantId = @TenantId AND lp.LP_BatchId = @BatchId AND lp.LP_IsActive = 1
                  AND lp.LP_IsSharedWithStudents = 1 AND lp.LP_Status IN ('Published', 'Completed')
                  AND {string.Format(electiveClause, "lp.LP_SubjectId")}
                ORDER BY lp.LP_PlannedDate DESC;

                -- 2. Published Study Materials
                SELECT sm.*, bt.BT_Name AS BatchName, sb.SB_Name AS SubjectName,
                       ISNULL(tch.TeacherName, '-') AS TeacherName
                FROM dbo.StudyMaterials_SM sm
                INNER JOIN dbo.Batches_BT bt ON bt.BT_Id = sm.SM_BatchId
                INNER JOIN dbo.Subjects_SB sb ON sb.SB_Id = sm.SM_SubjectId
                {string.Format(TeacherNameOuterApply.Replace("_tx", "_tm"), "sm.SM_TeacherId")} tch
                WHERE sm.SM_TenantId = @TenantId AND sm.SM_BatchId = @BatchId AND sm.SM_IsActive = 1 AND sm.SM_IsPublished = 1
                  AND {string.Format(electiveClause, "sm.SM_SubjectId")}
                ORDER BY sm.SM_CreatedAt DESC;

                -- 3. Published Online Classes
                SELECT oc.*, bt.BT_Name AS BatchName, sb.SB_Name AS SubjectName,
                       ISNULL(tch.TeacherName, '-') AS TeacherName
                FROM dbo.OnlineClasses_OC oc
                INNER JOIN dbo.Batches_BT bt ON bt.BT_Id = oc.OC_BatchId
                INNER JOIN dbo.Subjects_SB sb ON sb.SB_Id = oc.OC_SubjectId
                {string.Format(TeacherNameOuterApply.Replace("_tx", "_to"), "oc.OC_TeacherId")} tch
                WHERE oc.OC_TenantId = @TenantId AND oc.OC_BatchId = @BatchId AND oc.OC_IsActive = 1 AND oc.OC_IsPublished = 1
                  AND oc.OC_Status <> 'Cancelled'
                  AND {string.Format(electiveClause, "oc.OC_SubjectId")}
                ORDER BY oc.OC_ScheduledDate DESC, oc.OC_StartTime;

                -- 4. Published Student Diary & Class Remarks
                SELECT sd.*, bt.BT_Name AS BatchName,
                       CASE WHEN sd.SD_StudentId IS NULL THEN 'Whole Section' ELSE LTRIM(RTRIM(CONCAT(s.S_FirstName, ' ', s.S_LastName))) END AS StudentName,
                       sb.SB_Name AS SubjectName, ISNULL(tch.TeacherName, '-') AS TeacherName
                FROM dbo.StudentDiary_SD sd
                INNER JOIN dbo.Batches_BT bt ON bt.BT_Id = sd.SD_BatchId
                LEFT JOIN dbo.Students_S s ON s.S_Id = sd.SD_StudentId
                LEFT JOIN dbo.Subjects_SB sb ON sb.SB_Id = sd.SD_SubjectId
                {string.Format(TeacherNameOuterApply.Replace("_tx", "_td"), "sd.SD_TeacherId")} tch
                WHERE sd.SD_TenantId = @TenantId AND sd.SD_BatchId = @BatchId AND sd.SD_IsActive = 1 AND sd.SD_IsPublished = 1
                  AND (sd.SD_StudentId IS NULL OR sd.SD_StudentId = @StudentId)
                ORDER BY sd.SD_EntryDate DESC, sd.SD_CreatedAt DESC;";

            using var cmd = new SqlCommand(sql, conn);
            cmd.Parameters.Add("@TenantId", SqlDbType.UniqueIdentifier).Value = tenantId;
            cmd.Parameters.Add("@StudentId", SqlDbType.UniqueIdentifier).Value = studentId;
            await conn.OpenAsync();
            using var r = await cmd.ExecuteReaderAsync();

            while (await r.ReadAsync()) lessons.Add(MapLessonPlan(r));
            if (await r.NextResultAsync()) while (await r.ReadAsync()) materials.Add(MapStudyMaterial(r));
            if (await r.NextResultAsync()) while (await r.ReadAsync()) classes.Add(MapOnlineClass(r));
            if (await r.NextResultAsync()) while (await r.ReadAsync()) diary.Add(MapDiary(r));

            return (lessons, materials, classes, diary);
        }

        private static LessonPlan MapLessonPlan(SqlDataReader r) => new()
        {
            LP_Id = r.GetGuid(r.GetOrdinal("LP_Id")),
            LP_TenantId = r.GetGuid(r.GetOrdinal("LP_TenantId")),
            LP_BatchId = r.GetGuid(r.GetOrdinal("LP_BatchId")),
            LP_SubjectId = r.GetGuid(r.GetOrdinal("LP_SubjectId")),
            LP_TeacherId = r.GetGuid(r.GetOrdinal("LP_TeacherId")),
            LP_SyllabusId = r["LP_SyllabusId"] as Guid?,
            LP_Title = r["LP_Title"] as string ?? "",
            LP_Objectives = r["LP_Objectives"] as string,
            LP_Content = r["LP_Content"] as string,
            LP_PlannedDate = r.GetDateTime(r.GetOrdinal("LP_PlannedDate")),
            LP_DurationMinutes = r["LP_DurationMinutes"] as int?,
            LP_AttachmentUrl = r["LP_AttachmentUrl"] as string,
            LP_IsSharedWithStudents = Convert.ToBoolean(r["LP_IsSharedWithStudents"]),
            LP_Status = r["LP_Status"] as string ?? "Draft",
            BatchName = r["BatchName"] as string ?? "-",
            SubjectName = r["SubjectName"] as string ?? "-",
            TeacherName = r["TeacherName"] as string ?? "-",
            SyllabusTitle = r["SyllabusTitle"] as string
        };

        private static StudyMaterial MapStudyMaterial(SqlDataReader r) => new()
        {
            SM_Id = r.GetGuid(r.GetOrdinal("SM_Id")),
            SM_TenantId = r.GetGuid(r.GetOrdinal("SM_TenantId")),
            SM_BatchId = r.GetGuid(r.GetOrdinal("SM_BatchId")),
            SM_SubjectId = r.GetGuid(r.GetOrdinal("SM_SubjectId")),
            SM_TeacherId = r.GetGuid(r.GetOrdinal("SM_TeacherId")),
            SM_SyllabusId = r["SM_SyllabusId"] as Guid?,
            SM_Title = r["SM_Title"] as string ?? "",
            SM_Description = r["SM_Description"] as string,
            SM_MaterialType = r["SM_MaterialType"] as string ?? "Document",
            SM_FileUrl = r["SM_FileUrl"] as string ?? "",
            SM_IsPublished = Convert.ToBoolean(r["SM_IsPublished"]),
            SM_CreatedAt = r.GetDateTime(r.GetOrdinal("SM_CreatedAt")),
            BatchName = r["BatchName"] as string ?? "-",
            SubjectName = r["SubjectName"] as string ?? "-",
            TeacherName = r["TeacherName"] as string ?? "-"
        };

        private static OnlineClassSession MapOnlineClass(SqlDataReader r) => new()
        {
            OC_Id = r.GetGuid(r.GetOrdinal("OC_Id")),
            OC_TenantId = r.GetGuid(r.GetOrdinal("OC_TenantId")),
            OC_BatchId = r.GetGuid(r.GetOrdinal("OC_BatchId")),
            OC_SubjectId = r.GetGuid(r.GetOrdinal("OC_SubjectId")),
            OC_TeacherId = r.GetGuid(r.GetOrdinal("OC_TeacherId")),
            OC_Title = r["OC_Title"] as string ?? "",
            OC_Description = r["OC_Description"] as string,
            OC_ScheduledDate = r.GetDateTime(r.GetOrdinal("OC_ScheduledDate")),
            OC_StartTime = (TimeSpan)r["OC_StartTime"],
            OC_EndTime = (TimeSpan)r["OC_EndTime"],
            OC_MeetingUrl = r["OC_MeetingUrl"] as string ?? "",
            OC_Platform = r["OC_Platform"] as string,
            OC_Status = r["OC_Status"] as string ?? "Scheduled",
            OC_IsPublished = Convert.ToBoolean(r["OC_IsPublished"]),
            BatchName = r["BatchName"] as string ?? "-",
            SubjectName = r["SubjectName"] as string ?? "-",
            TeacherName = r["TeacherName"] as string ?? "-"
        };

        private static StudentDiaryEntry MapDiary(SqlDataReader r) => new()
        {
            SD_Id = r.GetGuid(r.GetOrdinal("SD_Id")),
            SD_TenantId = r.GetGuid(r.GetOrdinal("SD_TenantId")),
            SD_BatchId = r.GetGuid(r.GetOrdinal("SD_BatchId")),
            SD_StudentId = r["SD_StudentId"] as Guid?,
            SD_SubjectId = r["SD_SubjectId"] as Guid?,
            SD_TeacherId = r.GetGuid(r.GetOrdinal("SD_TeacherId")),
            SD_EntryDate = r.GetDateTime(r.GetOrdinal("SD_EntryDate")),
            SD_Category = r["SD_Category"] as string ?? "General",
            SD_Title = r["SD_Title"] as string ?? "",
            SD_Note = r["SD_Note"] as string ?? "",
            SD_IsPublished = Convert.ToBoolean(r["SD_IsPublished"]),
            SD_CreatedAt = r.GetDateTime(r.GetOrdinal("SD_CreatedAt")),
            BatchName = r["BatchName"] as string ?? "-",
            StudentName = r["StudentName"] as string,
            SubjectName = r["SubjectName"] as string,
            TeacherName = r["TeacherName"] as string ?? "-"
        };
    }
}
