using System;
using System.Collections.Generic;
using System.Data;
using System.Data.SqlClient;
using System.Threading.Tasks;
using IMS.DAL.Common;
using IMS.DAL.Interfaces;
using IMS.Models.Academic;
using IMS.Models.Entities;

namespace IMS.DAL.Repositories
{
    public class CourseSubjectDAL : ICourseSubjectDAL
    {
        private readonly DBHelper _dbHelper;

        public CourseSubjectDAL(DBHelper dbHelper) { _dbHelper = dbHelper; }

        public async Task<List<CourseSubject>> GetAllAsync(Guid tenantId, Guid? academicYearId = null)
        {
            using var conn = _dbHelper.GetConnection();
            using var cmd = _dbHelper.CreateCommand("USP_CourseSubjects_CS", conn);
            cmd.Parameters.Add("@Action", SqlDbType.NVarChar, 30).Value = "GetAll";
            cmd.Parameters.Add("@TenantId", SqlDbType.UniqueIdentifier).Value = tenantId;
            cmd.Parameters.Add("@CS_AcademicYearId", SqlDbType.UniqueIdentifier).Value = (object?)academicYearId ?? DBNull.Value;

            await conn.OpenAsync();
            using var reader = await cmd.ExecuteReaderAsync();
            var list = new List<CourseSubject>();
            while (await reader.ReadAsync()) list.Add(Map(reader));
            return list;
        }

        public async Task<List<CourseSubject>> GetByCourseIdAsync(Guid courseId, Guid tenantId, Guid? academicYearId = null)
        {
            using var conn = _dbHelper.GetConnection();
            using var cmd = _dbHelper.CreateCommand("USP_CourseSubjects_CS", conn);
            cmd.Parameters.Add("@Action", SqlDbType.NVarChar, 30).Value = "GetByCourseId";
            cmd.Parameters.Add("@CS_CourseId", SqlDbType.UniqueIdentifier).Value = courseId;
            cmd.Parameters.Add("@CS_AcademicYearId", SqlDbType.UniqueIdentifier).Value = (object?)academicYearId ?? DBNull.Value;
            cmd.Parameters.Add("@TenantId", SqlDbType.UniqueIdentifier).Value = tenantId;

            await conn.OpenAsync();
            using var reader = await cmd.ExecuteReaderAsync();
            var list = new List<CourseSubject>();
            while (await reader.ReadAsync()) list.Add(Map(reader));
            return list;
        }

        public async Task<CourseSubject?> GetByIdAsync(Guid courseId, Guid subjectId, Guid tenantId, Guid? academicYearId = null)
        {
            using var conn = _dbHelper.GetConnection();
            using var cmd = _dbHelper.CreateCommand("USP_CourseSubjects_CS", conn);
            cmd.Parameters.Add("@Action", SqlDbType.NVarChar, 30).Value = "GetById";
            cmd.Parameters.Add("@CS_CourseId", SqlDbType.UniqueIdentifier).Value = courseId;
            cmd.Parameters.Add("@CS_SubjectId", SqlDbType.UniqueIdentifier).Value = subjectId;
            cmd.Parameters.Add("@CS_AcademicYearId", SqlDbType.UniqueIdentifier).Value = (object?)academicYearId ?? DBNull.Value;
            cmd.Parameters.Add("@TenantId", SqlDbType.UniqueIdentifier).Value = tenantId;

            await conn.OpenAsync();
            using var reader = await cmd.ExecuteReaderAsync();
            return await reader.ReadAsync() ? Map(reader) : null;
        }

        public async Task<bool> ExistsAsync(Guid courseId, Guid subjectId, Guid tenantId, Guid? academicYearId = null)
        {
            using var conn = _dbHelper.GetConnection();
            using var cmd = _dbHelper.CreateCommand("USP_CourseSubjects_CS", conn);
            cmd.Parameters.Add("@Action", SqlDbType.NVarChar, 30).Value = "Exists";
            cmd.Parameters.Add("@CS_CourseId", SqlDbType.UniqueIdentifier).Value = courseId;
            cmd.Parameters.Add("@CS_SubjectId", SqlDbType.UniqueIdentifier).Value = subjectId;
            cmd.Parameters.Add("@CS_AcademicYearId", SqlDbType.UniqueIdentifier).Value = (object?)academicYearId ?? DBNull.Value;
            cmd.Parameters.Add("@TenantId", SqlDbType.UniqueIdentifier).Value = tenantId;

            await conn.OpenAsync();
            var res = await cmd.ExecuteScalarAsync();
            return res != null && Convert.ToInt32(res) == 1;
        }

        public async Task<bool> SequenceExistsAsync(Guid courseId, int sequenceNo, Guid? excludeSubjectId, Guid tenantId, Guid? academicYearId = null)
        {
            using var conn = _dbHelper.GetConnection();
            using var cmd = _dbHelper.CreateCommand("USP_CourseSubjects_CS", conn);
            cmd.Parameters.Add("@Action", SqlDbType.NVarChar, 30).Value = "SequenceExists";
            cmd.Parameters.Add("@CS_CourseId", SqlDbType.UniqueIdentifier).Value = courseId;
            cmd.Parameters.Add("@CS_SequenceNo", SqlDbType.Int).Value = sequenceNo;
            cmd.Parameters.Add("@CS_AcademicYearId", SqlDbType.UniqueIdentifier).Value = (object?)academicYearId ?? DBNull.Value;
            cmd.Parameters.Add("@ExcludeSubjectId", SqlDbType.UniqueIdentifier).Value = (object?)excludeSubjectId ?? DBNull.Value;
            cmd.Parameters.Add("@TenantId", SqlDbType.UniqueIdentifier).Value = tenantId;

            await conn.OpenAsync();
            var res = await cmd.ExecuteScalarAsync();
            return res != null && Convert.ToInt32(res) == 1;
        }

        public async Task<int> GetNextSequenceNoAsync(Guid courseId, Guid tenantId, Guid? academicYearId = null)
        {
            using var conn = _dbHelper.GetConnection();
            using var cmd = _dbHelper.CreateCommand("USP_CourseSubjects_CS", conn);
            cmd.Parameters.Add("@Action", SqlDbType.NVarChar, 30).Value = "GetNextSequence";
            cmd.Parameters.Add("@CS_CourseId", SqlDbType.UniqueIdentifier).Value = courseId;
            cmd.Parameters.Add("@CS_AcademicYearId", SqlDbType.UniqueIdentifier).Value = (object?)academicYearId ?? DBNull.Value;
            cmd.Parameters.Add("@TenantId", SqlDbType.UniqueIdentifier).Value = tenantId;

            await conn.OpenAsync();
            var res = await cmd.ExecuteScalarAsync();
            return (res != null && res != DBNull.Value) ? Convert.ToInt32(res) : 1;
        }

        public async Task<bool> CreateAsync(CourseSubject cs)
        {
            using var conn = _dbHelper.GetConnection();
            using var cmd = _dbHelper.CreateCommand("USP_CourseSubjects_CS", conn);
            cmd.Parameters.Add("@Action", SqlDbType.NVarChar, 30).Value = "Insert";
            AddParams(cmd, cs);

            await conn.OpenAsync();
            await cmd.ExecuteNonQueryAsync();
            return true;
        }

        public async Task<bool> UpdateAsync(CourseSubject cs, Guid tenantId)
        {
            using var conn = _dbHelper.GetConnection();
            using var cmd = _dbHelper.CreateCommand("USP_CourseSubjects_CS", conn);
            cmd.Parameters.Add("@Action", SqlDbType.NVarChar, 30).Value = "Update";
            cmd.Parameters.Add("@TenantId", SqlDbType.UniqueIdentifier).Value = tenantId;
            AddParams(cmd, cs);

            await conn.OpenAsync();
            await cmd.ExecuteNonQueryAsync();
            return true;
        }

        public async Task<bool> DeleteAsync(Guid courseId, Guid subjectId, Guid tenantId, Guid? academicYearId = null)
        {
            using var conn = _dbHelper.GetConnection();
            using var cmd = _dbHelper.CreateCommand("USP_CourseSubjects_CS", conn);
            cmd.Parameters.Add("@Action", SqlDbType.NVarChar, 30).Value = "Delete";
            cmd.Parameters.Add("@CS_CourseId", SqlDbType.UniqueIdentifier).Value = courseId;
            cmd.Parameters.Add("@CS_SubjectId", SqlDbType.UniqueIdentifier).Value = subjectId;
            cmd.Parameters.Add("@CS_AcademicYearId", SqlDbType.UniqueIdentifier).Value = (object?)academicYearId ?? DBNull.Value;
            cmd.Parameters.Add("@TenantId", SqlDbType.UniqueIdentifier).Value = tenantId;

            await conn.OpenAsync();
            var rows = await cmd.ExecuteScalarAsync();
            return rows != null && Convert.ToInt32(rows) > 0;
        }

        public async Task<int> CopyYearAsync(Guid tenantId, Guid sourceAcademicYearId, Guid targetAcademicYearId, Guid? courseId = null)
        {
            using var conn = _dbHelper.GetConnection();
            using var cmd = _dbHelper.CreateCommand("USP_CourseSubjects_CS", conn);
            cmd.Parameters.Add("@Action", SqlDbType.NVarChar, 30).Value = "CopyYear";
            cmd.Parameters.Add("@TenantId", SqlDbType.UniqueIdentifier).Value = tenantId;
            cmd.Parameters.Add("@CS_AcademicYearId", SqlDbType.UniqueIdentifier).Value = sourceAcademicYearId;
            cmd.Parameters.Add("@TargetAcademicYearId", SqlDbType.UniqueIdentifier).Value = targetAcademicYearId;
            cmd.Parameters.Add("@CS_CourseId", SqlDbType.UniqueIdentifier).Value = (object?)courseId ?? DBNull.Value;

            await conn.OpenAsync();
            var res = await cmd.ExecuteScalarAsync();
            return (res != null && res != DBNull.Value) ? Convert.ToInt32(res) : 0;
        }

        public async Task<MappingImpactSummary> GetMappingImpactAsync(Guid courseId, Guid subjectId)
        {
            using var conn = _dbHelper.GetConnection();
            using var cmd = _dbHelper.CreateCommand("USP_CourseSubjects_CS", conn);
            cmd.Parameters.Add("@Action", SqlDbType.NVarChar, 30).Value = "ImpactCheck";
            cmd.Parameters.Add("@CS_CourseId", SqlDbType.UniqueIdentifier).Value = courseId;
            cmd.Parameters.Add("@CS_SubjectId", SqlDbType.UniqueIdentifier).Value = subjectId;

            await conn.OpenAsync();
            using var r = await cmd.ExecuteReaderAsync();
            if (!await r.ReadAsync()) return new MappingImpactSummary();
            return new MappingImpactSummary
            {
                TimetableCount = Convert.ToInt32(r["TimetableCount"]),
                HomeTaskCount = Convert.ToInt32(r["HomeTaskCount"]),
                AllocationCount = Convert.ToInt32(r["AllocationCount"]),
                StudentCount = Convert.ToInt32(r["StudentCount"])
            };
        }

        private static void AddParams(SqlCommand cmd, CourseSubject cs)
        {
            cmd.Parameters.Add("@CS_Id", SqlDbType.UniqueIdentifier).Value = cs.CS_Id == Guid.Empty ? (object)DBNull.Value : cs.CS_Id;
            cmd.Parameters.Add("@CS_CourseId", SqlDbType.UniqueIdentifier).Value = cs.CS_CourseId;
            cmd.Parameters.Add("@CS_SubjectId", SqlDbType.UniqueIdentifier).Value = cs.CS_SubjectId;
            cmd.Parameters.Add("@CS_AcademicYearId", SqlDbType.UniqueIdentifier).Value = (object?)cs.CS_AcademicYearId ?? DBNull.Value;
            cmd.Parameters.Add("@CS_SequenceNo", SqlDbType.Int).Value = cs.CS_SequenceNo;
            cmd.Parameters.Add("@CS_IsMandatory", SqlDbType.Bit).Value = cs.CS_IsMandatory;
            cmd.Parameters.Add("@CS_SubjectType", SqlDbType.NVarChar, 20).Value = string.IsNullOrWhiteSpace(cs.CS_SubjectType) ? "Core" : cs.CS_SubjectType;
            cmd.Parameters.Add("@CS_Stream", SqlDbType.NVarChar, 100).Value = (object?)cs.CS_Stream ?? DBNull.Value;
            cmd.Parameters.Add("@CS_WeeklyPeriods", SqlDbType.Int).Value = (object?)cs.CS_WeeklyPeriods ?? DBNull.Value;
            cmd.Parameters.Add("@CS_MaxMarks", SqlDbType.Decimal).Value = (object?)cs.CS_MaxMarks ?? DBNull.Value;
            cmd.Parameters.Add("@CS_PassMarks", SqlDbType.Decimal).Value = (object?)cs.CS_PassMarks ?? DBNull.Value;
            cmd.Parameters.Add("@CS_IsActive", SqlDbType.Bit).Value = cs.CS_IsActive;
        }

        private static bool HasCol(SqlDataReader r, string name)
        {
            for (int i = 0; i < r.FieldCount; i++)
                if (string.Equals(r.GetName(i), name, StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }

        private static CourseSubject Map(SqlDataReader r) => new()
        {
            CS_Id = HasCol(r, "CS_Id") && r["CS_Id"] != DBNull.Value ? r.GetGuid(r.GetOrdinal("CS_Id")) : Guid.Empty,
            CS_CourseId = r.GetGuid(r.GetOrdinal("CS_CourseId")),
            CS_SubjectId = r.GetGuid(r.GetOrdinal("CS_SubjectId")),
            CS_AcademicYearId = HasCol(r, "CS_AcademicYearId") ? r["CS_AcademicYearId"] as Guid? : null,
            CS_SequenceNo = r.GetInt32(r.GetOrdinal("CS_SequenceNo")),
            CS_IsMandatory = r.GetBoolean(r.GetOrdinal("CS_IsMandatory")),
            CS_SubjectType = HasCol(r, "CS_SubjectType") ? r["CS_SubjectType"] as string ?? "Core" : (r.GetBoolean(r.GetOrdinal("CS_IsMandatory")) ? "Core" : "Elective"),
            CS_Stream = HasCol(r, "CS_Stream") ? r["CS_Stream"] as string : null,
            CS_WeeklyPeriods = HasCol(r, "CS_WeeklyPeriods") ? r["CS_WeeklyPeriods"] as int? : null,
            CS_MaxMarks = r["CS_MaxMarks"] as decimal?,
            CS_PassMarks = r["CS_PassMarks"] as decimal?,
            CS_IsActive = !HasCol(r, "CS_IsActive") || Convert.ToBoolean(r["CS_IsActive"]),
            CourseName = r["CourseName"] as string ?? "-",
            SubjectName = r["SubjectName"] as string ?? "-",
            SubjectCode = HasCol(r, "SubjectCode") ? r["SubjectCode"] as string : null,
            AcademicYearName = HasCol(r, "AcademicYearName") ? r["AcademicYearName"] as string ?? "All Years" : "All Years"
        };
    }
}
