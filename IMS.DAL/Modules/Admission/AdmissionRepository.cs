using System;
using System.Collections.Generic;
using System.Data;
using System.Data.SqlClient;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using IMS.DAL.Common;
using IMS.Helpers.Security;
using IMS.Models.Modules.Admission;
using IMS.Models.ViewModels;
using Microsoft.AspNetCore.Mvc.Rendering;

namespace IMS.DAL.Modules.Admission
{
    /// <summary>
    /// ADO.NET Repository strictly aligned with database/Admission/script_qwer.sql:
    /// AdmissionApplications_AA, AdmissionNumberCounters_ANC, Students_S, Students_Guardians,
    /// Guardians_G, FeeInvoices_FI, FeeInvoiceItems_FII, Payments_PAY, PaymentAllocations_PA,
    /// StudentFeeAssignments_SFA, BatchStudents_BS, StudentSubjects_SSB, AuditLogs_AL.
    /// </summary>
    public class AdmissionRepository : IAdmissionRepository
    {
        private readonly DBHelper _db;

        public AdmissionRepository(DBHelper db) => _db = db;

        public async Task<AdmissionDashboardStats> GetDashboardStatsAsync(Guid tenantId, Guid? sessionId = null)
        {
            var stats = new AdmissionDashboardStats();
            using var conn = _db.GetConnection();
            await conn.OpenAsync();

            using (var cmd = conn.CreateCommand())
            {
                cmd.CommandText = @"
SELECT
    SUM(CASE WHEN UPPER(AA_Status) = N'DRAFT' THEN 1 ELSE 0 END) AS DraftCount,
    SUM(CASE WHEN UPPER(AA_Status) = N'SUBMITTED' THEN 1 ELSE 0 END) AS SubmittedCount,
    SUM(CASE WHEN UPPER(AA_Status) = N'UNDER_REVIEW' THEN 1 ELSE 0 END) AS UnderReviewCount,
    SUM(CASE WHEN UPPER(AA_Status) = N'DOCUMENTS_PENDING' THEN 1 ELSE 0 END) AS DocumentsPendingCount,
    SUM(CASE WHEN UPPER(AA_Status) = N'WAITLISTED' OR AA_IsWaitingList = 1 THEN 1 ELSE 0 END) AS WaitlistedCount,
    SUM(CASE WHEN UPPER(AA_Status) = N'APPROVED' THEN 1 ELSE 0 END) AS ApprovedCount,
    SUM(CASE WHEN UPPER(AA_Status) = N'REJECTED' THEN 1 ELSE 0 END) AS RejectedCount,
    SUM(CASE WHEN UPPER(AA_Status) = N'ENROLLED' THEN 1 ELSE 0 END) AS EnrolledCount,
    SUM(CASE WHEN CAST(AA_CreatedAt AS DATE) = CAST(SYSUTCDATETIME() AS DATE) THEN 1 ELSE 0 END) AS TodayCount,
    SUM(CASE WHEN UPPER(AA_Status) IN (N'SUBMITTED', N'UNDER_REVIEW', N'DOCUMENTS_PENDING')
             AND (AA_BirthCertificateURL IS NULL OR AA_PhotoPath IS NULL) THEN 1 ELSE 0 END) AS PendingDocsCount
FROM dbo.AdmissionApplications_AA
WHERE AA_TenantId = @T AND ISNULL(AA_IsDeleted, 0) = 0
  AND (@Ay IS NULL OR AA_AcademicYearId = @Ay);";
                cmd.Parameters.Add("@T", SqlDbType.UniqueIdentifier).Value = tenantId;
                cmd.Parameters.Add("@Ay", SqlDbType.UniqueIdentifier).Value = (object?)sessionId ?? DBNull.Value;

                using var r = await cmd.ExecuteReaderAsync();
                if (await r.ReadAsync())
                {
                    stats.DraftCount = r["DraftCount"] == DBNull.Value ? 0 : Convert.ToInt32(r["DraftCount"]);
                    stats.SubmittedCount = r["SubmittedCount"] == DBNull.Value ? 0 : Convert.ToInt32(r["SubmittedCount"]);
                    stats.UnderReviewCount = r["UnderReviewCount"] == DBNull.Value ? 0 : Convert.ToInt32(r["UnderReviewCount"]);
                    stats.DocumentsPendingCount = r["DocumentsPendingCount"] == DBNull.Value ? 0 : Convert.ToInt32(r["DocumentsPendingCount"]);
                    stats.WaitlistedCount = r["WaitlistedCount"] == DBNull.Value ? 0 : Convert.ToInt32(r["WaitlistedCount"]);
                    stats.ApprovedCount = r["ApprovedCount"] == DBNull.Value ? 0 : Convert.ToInt32(r["ApprovedCount"]);
                    stats.RejectedCount = r["RejectedCount"] == DBNull.Value ? 0 : Convert.ToInt32(r["RejectedCount"]);
                    stats.EnrolledCount = r["EnrolledCount"] == DBNull.Value ? 0 : Convert.ToInt32(r["EnrolledCount"]);
                    stats.TodayCount = r["TodayCount"] == DBNull.Value ? 0 : Convert.ToInt32(r["TodayCount"]);
                    stats.TotalPendingDocs = r["PendingDocsCount"] == DBNull.Value ? 0 : Convert.ToInt32(r["PendingDocsCount"]);
                }
            }

            using (var sc = conn.CreateCommand())
            {
                sc.CommandText = @"
SELECT c.C_Id, c.C_Name, bt.BT_Id, ISNULL(NULLIF(bt.BT_SectionName, N''), bt.BT_Name) AS SecName,
       ISNULL(bt.BT_Capacity, 40) AS Cap,
       (SELECT COUNT(1) FROM dbo.Students_S s WHERE s.S_BatchId = bt.BT_Id AND ISNULL(s.S_IsDeleted, 0) = 0 AND UPPER(ISNULL(s.S_Status, N'ACTIVE')) IN (N'ACTIVE', N'ADMITTED')) AS Occupied
FROM dbo.Batches_BT bt
INNER JOIN dbo.Courses_C c ON c.C_Id = bt.BT_CourseId
WHERE bt.BT_TenantId = @T AND ISNULL(bt.BT_Status, N'active') = N'active'
  AND (@Ay IS NULL OR bt.BT_AcademicYearId = @Ay)
ORDER BY c.C_Name, SecName;";
                sc.Parameters.Add("@T", SqlDbType.UniqueIdentifier).Value = tenantId;
                sc.Parameters.Add("@Ay", SqlDbType.UniqueIdentifier).Value = (object?)sessionId ?? DBNull.Value;

                using var sr = await sc.ExecuteReaderAsync();
                while (await sr.ReadAsync())
                {
                    stats.ClassSeats.Add(new ClassSeatAvailability
                    {
                        ClassId = (Guid)sr["C_Id"],
                        ClassName = sr["C_Name"].ToString() ?? string.Empty,
                        SectionId = (Guid)sr["BT_Id"],
                        SectionName = sr["SecName"].ToString() ?? string.Empty,
                        Capacity = Convert.ToInt32(sr["Cap"]),
                        Occupied = Convert.ToInt32(sr["Occupied"])
                    });
                }
            }

            return stats;
        }

        public async Task<(List<StudentApplication> Items, int TotalCount)> GetQueueAsync(Guid tenantId, AdmissionQueueFilter filter)
        {
            var list = new List<StudentApplication>();
            int total = 0;

            string orderCol = filter.SortBy?.ToUpperInvariant() switch
            {
                "APPNO" => "a.AA_ApplicationNumber",
                "NAME" => "a.AA_FirstName",
                "STATUS" => "a.AA_Status",
                _ => "a.AA_CreatedAt"
            };
            string dir = filter.SortDesc ? "DESC" : "ASC";

            using var conn = _db.GetConnection();
            await conn.OpenAsync();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = $@"
SELECT COUNT(1)
FROM dbo.AdmissionApplications_AA a
WHERE a.AA_TenantId = @T AND ISNULL(a.AA_IsDeleted, 0) = 0
  AND (@St IS NULL OR UPPER(a.AA_Status) = UPPER(@St))
  AND (@Ay IS NULL OR a.AA_AcademicYearId = @Ay)
  AND (@Cls IS NULL OR a.AA_ClassId = @Cls OR a.AA_CourseId = @Cls)
  AND (@Type IS NULL OR UPPER(ISNULL(a.AA_AdmissionType, N'NEW')) = UPPER(@Type))
  AND (@From IS NULL OR CAST(a.AA_CreatedAt AS DATE) >= @From)
  AND (@To IS NULL OR CAST(a.AA_CreatedAt AS DATE) <= @To)
  AND (@Q IS NULL OR a.AA_ApplicationNumber LIKE N'%' + @Q + N'%'
       OR (a.AA_FirstName + N' ' + ISNULL(a.AA_LastName, N'')) LIKE N'%' + @Q + N'%'
       OR a.AA_Phone LIKE N'%' + @Q + N'%');

SELECT a.*,
       c.C_Name AS CourseName,
       ay.AY_Name AS SessionName,
       ISNULL(NULLIF(bt.BT_SectionName, N''), bt.BT_Name) AS SectionName,
       stu.S_AdmissionNumber AS EnrolledStuAdmNo,
       inv.FI_Id AS FeeInvoiceId,
       inv.FI_InvoiceNumber AS FeeInvoiceNumber,
       inv.FI_Status AS FeeInvoiceStatus,
       ISNULL(inv.FI_Subtotal, 0) AS GrossAmount,
       ISNULL(inv.FI_DiscountAmount, 0) AS DiscountAmount,
       ISNULL(inv.FI_TaxAmount, 0) AS TaxAmount,
       ISNULL(inv.FI_TotalAmount, 0) AS NetPayableAmount,
       ISNULL(inv.FI_PaidAmount, 0) AS PaidAmount,
       sfa.SFA_FeeStructureId AS FeeStructureId,
       fs.FS_Name AS FeeName
FROM dbo.AdmissionApplications_AA a
LEFT JOIN dbo.Courses_C c ON c.C_Id = ISNULL(a.AA_ClassId, a.AA_CourseId)
LEFT JOIN dbo.AcademicYears_AY ay ON ay.AY_Id = a.AA_AcademicYearId
LEFT JOIN dbo.Batches_BT bt ON bt.BT_Id = ISNULL(a.AA_BatchId, a.AA_SectionId)
LEFT JOIN dbo.Students_S stu ON stu.S_Id = a.AA_AdmittedStudentId
OUTER APPLY (
    SELECT TOP 1 fi.FI_Id, fi.FI_InvoiceNumber, fi.FI_Status, fi.FI_Subtotal, fi.FI_DiscountAmount, fi.FI_TaxAmount, fi.FI_TotalAmount, fi.FI_PaidAmount
    FROM dbo.FeeInvoices_FI fi
    WHERE fi.FI_StudentId IN (a.AA_Id, a.AA_AdmittedStudentId) AND fi.FI_InvoiceType = N'Admission'
    ORDER BY fi.FI_CreatedAt DESC
) inv
OUTER APPLY (
    SELECT TOP 1 sf.SFA_FeeStructureId
    FROM dbo.StudentFeeAssignments_SFA sf
    WHERE sf.SFA_StudentId IN (a.AA_Id, a.AA_AdmittedStudentId)
    ORDER BY sf.SFA_AssignedDate DESC
) sfa
LEFT JOIN dbo.FeeStructures_FS fs ON fs.FS_Id = sfa.SFA_FeeStructureId
WHERE a.AA_TenantId = @T AND ISNULL(a.AA_IsDeleted, 0) = 0
  AND (@St IS NULL OR UPPER(a.AA_Status) = UPPER(@St))
  AND (@Ay IS NULL OR a.AA_AcademicYearId = @Ay)
  AND (@Cls IS NULL OR a.AA_ClassId = @Cls OR a.AA_CourseId = @Cls)
  AND (@Type IS NULL OR UPPER(ISNULL(a.AA_AdmissionType, N'NEW')) = UPPER(@Type))
  AND (@From IS NULL OR CAST(a.AA_CreatedAt AS DATE) >= @From)
  AND (@To IS NULL OR CAST(a.AA_CreatedAt AS DATE) <= @To)
  AND (@Q IS NULL OR a.AA_ApplicationNumber LIKE N'%' + @Q + N'%'
       OR (a.AA_FirstName + N' ' + ISNULL(a.AA_LastName, N'')) LIKE N'%' + @Q + N'%'
       OR a.AA_Phone LIKE N'%' + @Q + N'%')
ORDER BY {orderCol} {dir}
OFFSET @Skip ROWS FETCH NEXT @Take ROWS ONLY;";

            cmd.Parameters.Add("@T", SqlDbType.UniqueIdentifier).Value = tenantId;
            cmd.Parameters.Add("@St", SqlDbType.NVarChar, 40).Value = string.IsNullOrWhiteSpace(filter.Status) || filter.Status.Equals("ALL", StringComparison.OrdinalIgnoreCase) ? DBNull.Value : filter.Status.Trim();
            cmd.Parameters.Add("@Ay", SqlDbType.UniqueIdentifier).Value = (object?)filter.SessionId ?? DBNull.Value;
            cmd.Parameters.Add("@Cls", SqlDbType.UniqueIdentifier).Value = (object?)filter.ClassId ?? DBNull.Value;
            cmd.Parameters.Add("@Type", SqlDbType.NVarChar, 30).Value = string.IsNullOrWhiteSpace(filter.AdmissionType) ? DBNull.Value : filter.AdmissionType.Trim();
            cmd.Parameters.Add("@From", SqlDbType.Date).Value = (object?)filter.FromDate?.Date ?? DBNull.Value;
            cmd.Parameters.Add("@To", SqlDbType.Date).Value = (object?)filter.ToDate?.Date ?? DBNull.Value;
            cmd.Parameters.Add("@Q", SqlDbType.NVarChar, 120).Value = string.IsNullOrWhiteSpace(filter.Search) ? DBNull.Value : filter.Search.Trim();
            cmd.Parameters.Add("@Skip", SqlDbType.Int).Value = Math.Max(0, (Math.Max(1, filter.Page) - 1) * Math.Clamp(filter.PageSize, 1, 5000));
            cmd.Parameters.Add("@Take", SqlDbType.Int).Value = Math.Clamp(filter.PageSize, 1, 5000);

            using var r = await cmd.ExecuteReaderAsync();
            if (await r.ReadAsync()) total = r.GetInt32(0);
            if (await r.NextResultAsync())
            {
                while (await r.ReadAsync())
                    list.Add(MapApplication(r));
            }
            return (list, total);
        }

        public async Task<StudentApplication?> GetByIdAsync(Guid tenantId, Guid id, bool includeChildren = true)
        {
            using var conn = _db.GetConnection();
            await conn.OpenAsync();
            StudentApplication? app = null;

            using (var cmd = conn.CreateCommand())
            {
                cmd.CommandText = @"
SELECT a.*,
       c.C_Name AS CourseName,
       ay.AY_Name AS SessionName,
       ISNULL(NULLIF(bt.BT_SectionName, N''), bt.BT_Name) AS SectionName,
       stu.S_AdmissionNumber AS EnrolledStuAdmNo,
       exs.S_AdmissionNumber AS ExistingStuCode,
       inv.FI_Id AS FeeInvoiceId,
       inv.FI_InvoiceNumber AS FeeInvoiceNumber,
       inv.FI_Status AS FeeInvoiceStatus,
       ISNULL(inv.FI_Subtotal, 0) AS GrossAmount,
       ISNULL(inv.FI_DiscountAmount, 0) AS DiscountAmount,
       ISNULL(inv.FI_TaxAmount, 0) AS TaxAmount,
       ISNULL(inv.FI_TotalAmount, 0) AS NetPayableAmount,
       ISNULL(inv.FI_PaidAmount, 0) AS PaidAmount,
       sfa.SFA_FeeStructureId AS FeeStructureId,
       fs.FS_Name AS FeeName
FROM dbo.AdmissionApplications_AA a
LEFT JOIN dbo.Courses_C c ON c.C_Id = ISNULL(a.AA_ClassId, a.AA_CourseId)
LEFT JOIN dbo.AcademicYears_AY ay ON ay.AY_Id = a.AA_AcademicYearId
LEFT JOIN dbo.Batches_BT bt ON bt.BT_Id = ISNULL(a.AA_BatchId, a.AA_SectionId)
LEFT JOIN dbo.Students_S stu ON stu.S_Id = a.AA_AdmittedStudentId
LEFT JOIN dbo.Students_S exs ON exs.S_Id = a.AA_ExistingStudentId
OUTER APPLY (
    SELECT TOP 1 fi.FI_Id, fi.FI_InvoiceNumber, fi.FI_Status, fi.FI_Subtotal, fi.FI_DiscountAmount, fi.FI_TaxAmount, fi.FI_TotalAmount, fi.FI_PaidAmount
    FROM dbo.FeeInvoices_FI fi
    WHERE fi.FI_StudentId IN (a.AA_Id, a.AA_AdmittedStudentId) AND fi.FI_InvoiceType = N'Admission'
    ORDER BY fi.FI_CreatedAt DESC
) inv
OUTER APPLY (
    SELECT TOP 1 sf.SFA_FeeStructureId
    FROM dbo.StudentFeeAssignments_SFA sf
    WHERE sf.SFA_StudentId IN (a.AA_Id, a.AA_AdmittedStudentId)
    ORDER BY sf.SFA_AssignedDate DESC
) sfa
LEFT JOIN dbo.FeeStructures_FS fs ON fs.FS_Id = sfa.SFA_FeeStructureId
WHERE a.AA_Id = @Id AND a.AA_TenantId = @T AND ISNULL(a.AA_IsDeleted, 0) = 0;";
                cmd.Parameters.Add("@Id", SqlDbType.UniqueIdentifier).Value = id;
                cmd.Parameters.Add("@T", SqlDbType.UniqueIdentifier).Value = tenantId;
                using var r = await cmd.ExecuteReaderAsync();
                if (await r.ReadAsync())
                    app = MapApplication(r);
            }

            if (app == null || !includeChildren) return app;
            await HydrateChildrenFromAuditAndColumnsAsync(conn, tenantId, app);
            return app;
        }

        public async Task<StudentApplication?> GetByAppNoAndTokenAsync(string appNo, string? phoneOrToken)
        {
            if (string.IsNullOrWhiteSpace(appNo)) return null;
            using var conn = _db.GetConnection();
            await conn.OpenAsync();
            Guid tenantId = Guid.Empty;
            Guid id = Guid.Empty;

            using (var cmd = conn.CreateCommand())
            {
                cmd.CommandText = @"
SELECT TOP 1 AA_Id, AA_TenantId
FROM dbo.AdmissionApplications_AA
WHERE AA_ApplicationNumber = @No AND ISNULL(AA_IsDeleted, 0) = 0
  AND (@Tok IS NULL OR AA_Phone = @Tok OR AA_FatherPhone = @Tok OR AA_GuardianPhone = @Tok OR AA_TrackingToken = @Tok);";
                cmd.Parameters.Add("@No", SqlDbType.NVarChar, 50).Value = appNo.Trim();
                cmd.Parameters.Add("@Tok", SqlDbType.NVarChar, 100).Value = string.IsNullOrWhiteSpace(phoneOrToken) ? DBNull.Value : phoneOrToken.Trim();
                using var r = await cmd.ExecuteReaderAsync();
                if (!await r.ReadAsync()) return null;
                id = (Guid)r["AA_Id"];
                tenantId = (Guid)r["AA_TenantId"];
            }

            return await GetByIdAsync(tenantId, id, includeChildren: true);
        }

        private static async Task HydrateChildrenFromAuditAndColumnsAsync(SqlConnection conn, Guid tenantId, StudentApplication app)
        {
            // 1. Project Guardians directly from AA_* columns
            if (!string.IsNullOrWhiteSpace(app.FatherName))
                app.Guardians.Add(new ApplicationGuardian { Id = Guid.NewGuid(), ApplicationId = app.Id, Relation = "Father", FullName = app.FatherName!, Phone = app.FatherPhone, Email = app.FatherEmail, Occupation = app.FatherOccupation, IsPrimary = true });
            if (!string.IsNullOrWhiteSpace(app.MotherName))
                app.Guardians.Add(new ApplicationGuardian { Id = Guid.NewGuid(), ApplicationId = app.Id, Relation = "Mother", FullName = app.MotherName!, Phone = app.MotherPhone, Email = app.MotherEmail, Occupation = app.MotherOccupation, IsPrimary = app.Guardians.Count == 0 });
            if (!string.IsNullOrWhiteSpace(app.GuardianName))
                app.Guardians.Add(new ApplicationGuardian { Id = Guid.NewGuid(), ApplicationId = app.Id, Relation = app.GuardianRelation ?? "Guardian", FullName = app.GuardianName!, Phone = app.GuardianPhone, Email = app.GuardianEmail, IsPrimary = app.Guardians.Count == 0 });

            // 2. Hydrate AuditLogs_AL entries for Status History, Notes, and Per-Document Verification
            var docAuditMap = new Dictionary<string, (DocumentReviewStatus Status, string? Remarks, DateTime At)>(StringComparer.OrdinalIgnoreCase);

            using (var hc = conn.CreateCommand())
            {
                hc.CommandText = @"
SELECT AL_Id, AL_UserId, AL_Action, AL_EntityType, AL_OldValues, AL_NewValues, AL_CreatedAt
FROM dbo.AuditLogs_AL
WHERE AL_TenantId = @T AND AL_EntityId = @AppId
  AND AL_EntityType IN (N'AdmissionApplication', N'AdmissionDocument', N'AdmissionNote')
ORDER BY AL_CreatedAt DESC;";
                hc.Parameters.Add("@T", SqlDbType.UniqueIdentifier).Value = tenantId;
                hc.Parameters.Add("@AppId", SqlDbType.UniqueIdentifier).Value = app.Id;
                using var r = await hc.ExecuteReaderAsync();
                while (await r.ReadAsync())
                {
                    var et = r["AL_EntityType"].ToString() ?? "";
                    var act = r["AL_Action"].ToString() ?? "";
                    var newJson = r["AL_NewValues"] as string ?? "{}";
                    var oldJson = r["AL_OldValues"] as string;
                    var dt = Convert.ToDateTime(r["AL_CreatedAt"]);
                    var uid = r["AL_UserId"] as Guid? ?? Guid.Empty;

                    if (et.Equals("AdmissionNote", StringComparison.OrdinalIgnoreCase))
                    {
                        try
                        {
                            using var d = JsonDocument.Parse(newJson);
                            var root = d.RootElement;
                            app.Notes.Add(new ApplicationNote
                            {
                                Id = (Guid)r["AL_Id"],
                                ApplicationId = app.Id,
                                AuthorId = uid,
                                AuthorName = root.TryGetProperty("AuthorName", out var a) ? a.GetString() ?? "Staff" : "Staff",
                                NoteText = root.TryGetProperty("Text", out var t) ? t.GetString() ?? "" : newJson,
                                IsInternal = !root.TryGetProperty("IsInternal", out var ii) || ii.GetBoolean(),
                                CreatedAt = dt
                            });
                        }
                        catch { }
                    }
                    else if (et.Equals("AdmissionDocument", StringComparison.OrdinalIgnoreCase))
                    {
                        try
                        {
                            using var d = JsonDocument.Parse(newJson);
                            var root = d.RootElement;
                            var code = root.TryGetProperty("DocType", out var dtEl) ? dtEl.GetString() ?? "" : "";
                            var stStr = root.TryGetProperty("Status", out var stEl) ? stEl.GetString() ?? "PENDING" : "PENDING";
                            var rem = root.TryGetProperty("Remarks", out var rEl) ? rEl.GetString() : null;
                            if (!string.IsNullOrEmpty(code) && !docAuditMap.ContainsKey(code))
                            {
                                var st = Enum.TryParse<DocumentReviewStatus>(stStr, true, out var parsed) ? parsed : DocumentReviewStatus.PENDING;
                                docAuditMap[code] = (st, rem, dt);
                            }
                        }
                        catch { }
                    }
                    else
                    {
                        string? remarks = null;
                        string? actorName = null;
                        string toSt = act;
                        string? fromSt = null;
                        try
                        {
                            using var d = JsonDocument.Parse(newJson);
                            var root = d.RootElement;
                            if (root.TryGetProperty("Remarks", out var rEl)) remarks = rEl.GetString();
                            else if (root.TryGetProperty("ReceiptNo", out var rcEl)) remarks = $"Payment Receipt: {rcEl.GetString()}";
                            if (root.TryGetProperty("ActorName", out var anEl)) actorName = anEl.GetString();
                            if (root.TryGetProperty("To", out var toEl)) toSt = toEl.GetString() ?? toSt;
                        }
                        catch { }
                        if (!string.IsNullOrWhiteSpace(oldJson))
                        {
                            try
                            {
                                using var od = JsonDocument.Parse(oldJson);
                                if (od.RootElement.TryGetProperty("From", out var fEl)) fromSt = fEl.GetString();
                                else if (od.RootElement.TryGetProperty("Value", out var vEl)) fromSt = vEl.GetString();
                            }
                            catch { }
                        }

                        app.History.Add(new ApplicationStatusHistoryEntry
                        {
                            Id = (Guid)r["AL_Id"],
                            ApplicationId = app.Id,
                            FromStatus = fromSt,
                            ToStatus = toSt,
                            ChangedBy = uid,
                            ChangedByName = actorName ?? "Staff / System",
                            Remarks = remarks ?? act,
                            ChangedAt = dt
                        });
                    }
                }
            }

            // 3. Read the 6 exact document columns directly from AdmissionApplications_AA (script_qwer.sql)
            app.Documents = BuildChecklistFromRow(app, docAuditMap);
        }

        private static List<ApplicationDocument> BuildChecklistFromRow(
            StudentApplication app,
            Dictionary<string, (DocumentReviewStatus Status, string? Remarks, DateTime At)> auditMap,
            string? birthUrl = null,
            string? aadhaarUrl = null,
            string? marksheetUrl = null,
            string? tcUrl = null,
            string? casteUrl = null)
        {
            // Keep document storage path strings cleanly inside ExistingDocs dictionary if passed during mapping
            var docPaths = app.Documents.ToDictionary(d => d.DocTypeCode, d => d.StoragePath, StringComparer.OrdinalIgnoreCase);

            var defs = new (string Code, string Label, string? Path, bool Mandatory)[]
            {
                ("Photo", "Student Photograph", app.PhotoUrl ?? docPaths.GetValueOrDefault("Photo"), true),
                ("BirthCertificate", "Birth Certificate", birthUrl ?? docPaths.GetValueOrDefault("BirthCertificate"), true),
                ("NationalId", "Aadhaar Card / ID Proof", aadhaarUrl ?? docPaths.GetValueOrDefault("NationalId"), true),
                ("Marksheet", "Previous School Marksheet", marksheetUrl ?? docPaths.GetValueOrDefault("Marksheet"), false),
                ("TransferCertificate", "Transfer Certificate (TC)", tcUrl ?? docPaths.GetValueOrDefault("TransferCertificate"), app.AdmissionType == AdmissionType.READMISSION),
                ("CasteCertificate", "Caste / Category Certificate", casteUrl ?? docPaths.GetValueOrDefault("CasteCertificate"), false)
            };

            return defs.Select(d =>
            {
                bool hasFile = !string.IsNullOrWhiteSpace(d.Path);
                auditMap.TryGetValue(d.Code, out var rev);
                var st = !hasFile
                    ? DocumentReviewStatus.NOT_UPLOADED
                    : (rev.Status != DocumentReviewStatus.NOT_UPLOADED ? rev.Status : DocumentReviewStatus.PENDING);

                return new ApplicationDocument
                {
                    Id = Guid.NewGuid(),
                    ApplicationId = app.Id,
                    DocTypeCode = d.Code,
                    Label = d.Label,
                    FileName = hasFile ? System.IO.Path.GetFileName(d.Path) : null,
                    StoragePath = d.Path,
                    Status = st,
                    VerifiedAt = rev.At == default ? null : rev.At,
                    Remarks = rev.Remarks,
                    IsMandatory = d.Mandatory
                };
            }).ToList();
        }

        public async Task<(bool Duplicate, string Message)> CheckDuplicateAsync(
            Guid tenantId, Guid? excludeAppId, string firstName, string lastName, DateTime? dob, string phone, string? email, AdmissionType type, Guid? existingStudentId)
        {
            using var conn = _db.GetConnection();
            await conn.OpenAsync();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = @"
SELECT TOP 1 AA_ApplicationNumber, AA_Status
FROM dbo.AdmissionApplications_AA
WHERE AA_TenantId = @T AND ISNULL(AA_IsDeleted, 0) = 0
  AND (@Excl IS NULL OR AA_Id <> @Excl)
  AND UPPER(AA_Status) NOT IN (N'REJECTED', N'CANCELLED')
  AND (
        (@ExStu IS NOT NULL AND AA_ExistingStudentId = @ExStu)
     OR (LOWER(AA_FirstName) = LOWER(@Fn) AND LOWER(ISNULL(AA_LastName, N'')) = LOWER(@Ln)
         AND (@Dob IS NULL OR AA_DateOfBirth = @Dob) AND AA_Phone = @Ph)
  );";
            cmd.Parameters.Add("@T", SqlDbType.UniqueIdentifier).Value = tenantId;
            cmd.Parameters.Add("@Excl", SqlDbType.UniqueIdentifier).Value = (object?)excludeAppId ?? DBNull.Value;
            cmd.Parameters.Add("@ExStu", SqlDbType.UniqueIdentifier).Value = (object?)existingStudentId ?? DBNull.Value;
            cmd.Parameters.Add("@Fn", SqlDbType.NVarChar, 100).Value = firstName.Trim();
            cmd.Parameters.Add("@Ln", SqlDbType.NVarChar, 100).Value = (lastName ?? string.Empty).Trim();
            cmd.Parameters.Add("@Dob", SqlDbType.Date).Value = (object?)dob?.Date ?? DBNull.Value;
            cmd.Parameters.Add("@Ph", SqlDbType.NVarChar, 20).Value = phone.Trim();

            using var r = await cmd.ExecuteReaderAsync();
            if (await r.ReadAsync())
                return (true, $"Duplicate application detected (#{r["AA_ApplicationNumber"]}, status: {r["AA_Status"]}).");
            return (false, string.Empty);
        }

        public async Task<string> GenerateNextApplicationNumberAsync(Guid tenantId, int year)
        {
            using var conn = _db.GetConnection();
            await conn.OpenAsync();
            using var tran = conn.BeginTransaction();
            try
            {
                var no = await NextDocNumInTranAsync(conn, tran, tenantId, "APP", year, 5);
                tran.Commit();
                return no;
            }
            catch { tran.Rollback(); throw; }
        }

        public async Task<string> GenerateNextAdmissionNumberAsync(Guid tenantId, int year)
        {
            using var conn = _db.GetConnection();
            await conn.OpenAsync();
            using var tran = conn.BeginTransaction();
            try
            {
                var no = await NextAdmissionNumInTranAsync(conn, tran, tenantId, year);
                tran.Commit();
                return no;
            }
            catch { tran.Rollback(); throw; }
        }

        public async Task<(Guid Id, string AppNo, string TrackingToken)> SaveApplicationAsync(
            Guid tenantId, StudentApplication e, string changedByName, Guid? actorId, string? historyRemarks)
        {
            using var conn = _db.GetConnection();
            await conn.OpenAsync();
            using var tran = conn.BeginTransaction();
            try
            {
                bool isNew = e.Id == Guid.Empty;
                Guid id = isNew ? Guid.NewGuid() : e.Id;
                string appNo = !string.IsNullOrWhiteSpace(e.ApplicationNo)
                    ? e.ApplicationNo
                    : await NextDocNumInTranAsync(conn, tran, tenantId, "APP", DateTime.UtcNow.Year, 5);
                string token = Guid.NewGuid().ToString("N")[..12].ToUpperInvariant();

                if (e.BranchId == Guid.Empty)
                {
                    using var bc = conn.CreateCommand();
                    bc.Transaction = tran;
                    bc.CommandText = "SELECT TOP 1 B_Id FROM dbo.Branches_B WHERE B_TenantId=@T AND B_DeletedAt IS NULL ORDER BY CASE WHEN B_Status=N'active' THEN 0 ELSE 1 END;";
                    bc.Parameters.Add("@T", SqlDbType.UniqueIdentifier).Value = tenantId;
                    var br = await bc.ExecuteScalarAsync();
                    if (br is Guid bid) e.BranchId = bid;
                }

                using (var cmd = conn.CreateCommand())
                {
                    cmd.Transaction = tran;
                    if (isNew)
                    {
                        cmd.CommandText = @"
INSERT INTO dbo.AdmissionApplications_AA
    (AA_Id, AA_TenantId, AA_BranchId, AA_ApplicationNumber, AA_AcademicYearId, AA_Status, AA_IsDraft, AA_SubmittedAt,
     AA_TrackingToken, AA_FirstName, AA_MiddleName, AA_LastName, AA_DateOfBirth, AA_Gender, AA_BloodGroup, AA_Email, AA_Phone, AA_AlternatePhone,
     AA_Nationality, AA_Religion, AA_Category, AA_AadhaarNumber, AA_MotherTongue, AA_SecondLanguage, AA_MedicalConditions,
     AA_FatherName, AA_FatherPhone, AA_FatherEmail, AA_FatherOccupation,
     AA_MotherName, AA_MotherPhone, AA_MotherEmail, AA_MotherOccupation,
     AA_GuardianName, AA_GuardianRelation, AA_GuardianPhone, AA_GuardianEmail,
     AA_EmergencyContactName, AA_EmergencyContactPhone, AA_EmergencyRelation,
     AA_CurrentAddress, AA_CurrentCity, AA_CurrentDistrict, AA_CurrentState, AA_CurrentCountry, AA_CurrentPinCode,
     AA_PermanentAddress, AA_PermanentCity, AA_PermanentDistrict, AA_PermanentState, AA_PermanentCountry, AA_PermanentPinCode,
     AA_CourseId, AA_ClassId, AA_SectionId, AA_BatchId, AA_Stream, AA_Medium, AA_ElectiveSubjects,
     AA_AdmissionType, AA_ExistingStudentId, AA_PreviousSchoolName, AA_PreviousBoard, AA_PreviousClass, AA_PreviousMarks,
     AA_TransferCertificateNo, AA_TransferCertificateDate, AA_TransportRequired, AA_HostelRequired, AA_HasSibling, AA_SiblingStudentId,
     AA_IsWaitingList, AA_AdmissionWindowId, AA_AdmissionOverrideReason, AA_CreatedBy, AA_CreatedAt, AA_UpdatedAt, AA_IsDeleted)
VALUES
    (@Id, @T, @Branch, @No, @Ay, @Status, @IsDraft, @SubAt,
     @Token, @Fn, @Mn, @Ln, @Dob, @Gender, @Blood, @Email, @Phone, @AltPh,
     @Nat, @Rel, @Cat, @Aadhaar, @Lang1, @Lang2, @Medic,
     @FaN, @FaP, @FaE, @FaO,
     @MoN, @MoP, @MoE, @MoO,
     @GuN, @GuR, @GuP, @GuE,
     @EmN, @EmP, @EmR,
     @CAddr, @CCity, @CDist, @CState, @CCountry, @CPin,
     @PAddr, @PCity, @PDist, @PState, @PCountry, @PPin,
     @Course, @Course, @Sec, @Sec, @Strm, @Med, @Elec,
     @AdmType, @ExStu, @PrevSch, @PrevBrd, @PrevCls, @PrevMrk,
     @TcNo, @TcDt, @Trn, @Hos, @HasSib, @SibId,
     @IsWl, @WinId, @WinRsn, @Actor, SYSUTCDATETIME(), SYSUTCDATETIME(), 0);";
                    }
                    else
                    {
                        cmd.CommandText = @"
UPDATE dbo.AdmissionApplications_AA SET
    AA_BranchId = @Branch, AA_AcademicYearId = @Ay, AA_Status = @Status, AA_IsDraft = @IsDraft,
    AA_SubmittedAt = ISNULL(AA_SubmittedAt, @SubAt),
    AA_FirstName = @Fn, AA_MiddleName = @Mn, AA_LastName = @Ln, AA_DateOfBirth = @Dob, AA_Gender = @Gender,
    AA_BloodGroup = @Blood, AA_Email = @Email, AA_Phone = @Phone, AA_AlternatePhone = @AltPh,
    AA_Nationality = @Nat, AA_Religion = @Rel, AA_Category = @Cat, AA_AadhaarNumber = @Aadhaar,
    AA_MotherTongue = @Lang1, AA_SecondLanguage = @Lang2, AA_MedicalConditions = @Medic,
    AA_FatherName = @FaN, AA_FatherPhone = @FaP, AA_FatherEmail = @FaE, AA_FatherOccupation = @FaO,
    AA_MotherName = @MoN, AA_MotherPhone = @MoP, AA_MotherEmail = @MoE, AA_MotherOccupation = @MoO,
    AA_GuardianName = @GuN, AA_GuardianRelation = @GuR, AA_GuardianPhone = @GuP, AA_GuardianEmail = @GuE,
    AA_EmergencyContactName = @EmN, AA_EmergencyContactPhone = @EmP, AA_EmergencyRelation = @EmR,
    AA_CurrentAddress = @CAddr, AA_CurrentCity = @CCity, AA_CurrentDistrict = @CDist, AA_CurrentState = @CState, AA_CurrentCountry = @CCountry, AA_CurrentPinCode = @CPin,
    AA_PermanentAddress = @PAddr, AA_PermanentCity = @PCity, AA_PermanentDistrict = @PDist, AA_PermanentState = @PState, AA_PermanentCountry = @PCountry, AA_PermanentPinCode = @PPin,
    AA_CourseId = @Course, AA_ClassId = @Course, AA_SectionId = @Sec, AA_BatchId = @Sec,
    AA_Stream = @Strm, AA_Medium = @Med, AA_ElectiveSubjects = @Elec,
    AA_AdmissionType = @AdmType, AA_ExistingStudentId = @ExStu,
    AA_PreviousSchoolName = @PrevSch, AA_PreviousBoard = @PrevBrd, AA_PreviousClass = @PrevCls, AA_PreviousMarks = @PrevMrk,
    AA_TransferCertificateNo = @TcNo, AA_TransferCertificateDate = @TcDt,
    AA_TransportRequired = @Trn, AA_HostelRequired = @Hos, AA_HasSibling = @HasSib, AA_SiblingStudentId = @SibId,
    AA_AdmissionWindowId = ISNULL(@WinId, AA_AdmissionWindowId),
    AA_AdmissionOverrideReason = ISNULL(@WinRsn, AA_AdmissionOverrideReason),
    AA_UpdatedBy = @Actor, AA_UpdatedAt = SYSUTCDATETIME()
WHERE AA_Id = @Id AND AA_TenantId = @T;";
                    }

                    cmd.Parameters.Add("@Id", SqlDbType.UniqueIdentifier).Value = id;
                    cmd.Parameters.Add("@T", SqlDbType.UniqueIdentifier).Value = tenantId;
                    cmd.Parameters.Add("@Branch", SqlDbType.UniqueIdentifier).Value = e.BranchId == Guid.Empty ? DBNull.Value : e.BranchId;
                    cmd.Parameters.Add("@No", SqlDbType.NVarChar, 50).Value = appNo;
                    cmd.Parameters.Add("@Ay", SqlDbType.UniqueIdentifier).Value = (object?)e.AcademicSessionId ?? DBNull.Value;
                    cmd.Parameters.Add("@Status", SqlDbType.NVarChar, 30).Value = AdmissionStatusStateMachine.ToDbStatus(e.Status);
                    cmd.Parameters.Add("@IsDraft", SqlDbType.Bit).Value = e.Status == ApplicationStatus.DRAFT;
                    cmd.Parameters.Add("@SubAt", SqlDbType.DateTime2).Value = (object?)e.SubmittedAt ?? DBNull.Value;
                    cmd.Parameters.Add("@Token", SqlDbType.NVarChar, 100).Value = token;
                    cmd.Parameters.Add("@Fn", SqlDbType.NVarChar, 100).Value = e.FirstName.Trim();
                    cmd.Parameters.Add("@Mn", SqlDbType.NVarChar, 100).Value = (object?)e.MiddleName ?? DBNull.Value;
                    cmd.Parameters.Add("@Ln", SqlDbType.NVarChar, 100).Value = (object?)e.LastName ?? DBNull.Value;
                    cmd.Parameters.Add("@Dob", SqlDbType.Date).Value = (object?)e.DateOfBirth?.Date ?? DBNull.Value;
                    cmd.Parameters.Add("@Gender", SqlDbType.NVarChar, 20).Value = (object?)e.Gender ?? DBNull.Value;
                    cmd.Parameters.Add("@Blood", SqlDbType.NVarChar, 10).Value = (object?)e.BloodGroup ?? DBNull.Value;
                    cmd.Parameters.Add("@Email", SqlDbType.NVarChar, 150).Value = (object?)e.Email ?? DBNull.Value;
                    cmd.Parameters.Add("@Phone", SqlDbType.NVarChar, 20).Value = (object?)e.Phone ?? DBNull.Value;
                    cmd.Parameters.Add("@AltPh", SqlDbType.NVarChar, 20).Value = (object?)e.AlternatePhone ?? DBNull.Value;
                    cmd.Parameters.Add("@Nat", SqlDbType.NVarChar, 100).Value = (object?)e.Nationality ?? "Indian";
                    cmd.Parameters.Add("@Rel", SqlDbType.NVarChar, 100).Value = (object?)e.Religion ?? DBNull.Value;
                    cmd.Parameters.Add("@Cat", SqlDbType.NVarChar, 100).Value = (object?)e.Category ?? DBNull.Value;
                    cmd.Parameters.Add("@Aadhaar", SqlDbType.NVarChar, 20).Value = (object?)e.AadhaarNumber ?? DBNull.Value;
                    cmd.Parameters.Add("@Lang1", SqlDbType.NVarChar, 100).Value = (object?)e.MotherTongue ?? DBNull.Value;
                    cmd.Parameters.Add("@Lang2", SqlDbType.NVarChar, 100).Value = (object?)e.SecondLanguage ?? DBNull.Value;
                    cmd.Parameters.Add("@Medic", SqlDbType.NVarChar, -1).Value = (object?)e.MedicalConditions ?? DBNull.Value;

                    cmd.Parameters.Add("@FaN", SqlDbType.NVarChar, 200).Value = (object?)e.FatherName ?? DBNull.Value;
                    cmd.Parameters.Add("@FaP", SqlDbType.NVarChar, 20).Value = (object?)e.FatherPhone ?? DBNull.Value;
                    cmd.Parameters.Add("@FaE", SqlDbType.NVarChar, 150).Value = (object?)e.FatherEmail ?? DBNull.Value;
                    cmd.Parameters.Add("@FaO", SqlDbType.NVarChar, 150).Value = (object?)e.FatherOccupation ?? DBNull.Value;
                    cmd.Parameters.Add("@MoN", SqlDbType.NVarChar, 200).Value = (object?)e.MotherName ?? DBNull.Value;
                    cmd.Parameters.Add("@MoP", SqlDbType.NVarChar, 20).Value = (object?)e.MotherPhone ?? DBNull.Value;
                    cmd.Parameters.Add("@MoE", SqlDbType.NVarChar, 150).Value = (object?)e.MotherEmail ?? DBNull.Value;
                    cmd.Parameters.Add("@MoO", SqlDbType.NVarChar, 150).Value = (object?)e.MotherOccupation ?? DBNull.Value;
                    cmd.Parameters.Add("@GuN", SqlDbType.NVarChar, 200).Value = (object?)e.GuardianName ?? DBNull.Value;
                    cmd.Parameters.Add("@GuR", SqlDbType.NVarChar, 100).Value = (object?)e.GuardianRelation ?? DBNull.Value;
                    cmd.Parameters.Add("@GuP", SqlDbType.NVarChar, 20).Value = (object?)e.GuardianPhone ?? DBNull.Value;
                    cmd.Parameters.Add("@GuE", SqlDbType.NVarChar, 150).Value = (object?)e.GuardianEmail ?? DBNull.Value;
                    cmd.Parameters.Add("@EmN", SqlDbType.NVarChar, 200).Value = (object?)e.EmergencyContactName ?? DBNull.Value;
                    cmd.Parameters.Add("@EmP", SqlDbType.NVarChar, 20).Value = (object?)e.EmergencyContactPhone ?? DBNull.Value;
                    cmd.Parameters.Add("@EmR", SqlDbType.NVarChar, 100).Value = (object?)e.EmergencyRelation ?? DBNull.Value;

                    cmd.Parameters.Add("@CAddr", SqlDbType.NVarChar, 500).Value = (object?)e.AddressLine1 ?? DBNull.Value;
                    cmd.Parameters.Add("@CCity", SqlDbType.NVarChar, 100).Value = (object?)e.City ?? DBNull.Value;
                    cmd.Parameters.Add("@CDist", SqlDbType.NVarChar, 100).Value = (object?)e.District ?? DBNull.Value;
                    cmd.Parameters.Add("@CState", SqlDbType.NVarChar, 100).Value = (object?)e.State ?? DBNull.Value;
                    cmd.Parameters.Add("@CCountry", SqlDbType.NVarChar, 100).Value = (object?)e.Country ?? "India";
                    cmd.Parameters.Add("@CPin", SqlDbType.NVarChar, 15).Value = (object?)e.PostalCode ?? DBNull.Value;

                    var useCur = e.SameAsCurrentAddress;
                    cmd.Parameters.Add("@PAddr", SqlDbType.NVarChar, 500).Value = (object?)(useCur ? e.AddressLine1 : e.PermAddressLine1) ?? DBNull.Value;
                    cmd.Parameters.Add("@PCity", SqlDbType.NVarChar, 100).Value = (object?)(useCur ? e.City : e.PermCity) ?? DBNull.Value;
                    cmd.Parameters.Add("@PDist", SqlDbType.NVarChar, 100).Value = (object?)(useCur ? e.District : e.PermDistrict) ?? DBNull.Value;
                    cmd.Parameters.Add("@PState", SqlDbType.NVarChar, 100).Value = (object?)(useCur ? e.State : e.PermState) ?? DBNull.Value;
                    cmd.Parameters.Add("@PCountry", SqlDbType.NVarChar, 100).Value = (object?)(useCur ? (e.Country ?? "India") : (e.PermCountry ?? "India")) ?? "India";
                    cmd.Parameters.Add("@PPin", SqlDbType.NVarChar, 15).Value = (object?)(useCur ? e.PostalCode : e.PermPostalCode) ?? DBNull.Value;

                    cmd.Parameters.Add("@Course", SqlDbType.UniqueIdentifier).Value = (object?)e.ClassAppliedId ?? DBNull.Value;
                    cmd.Parameters.Add("@Sec", SqlDbType.UniqueIdentifier).Value = (object?)e.PreferredSectionId ?? DBNull.Value;
                    cmd.Parameters.Add("@Strm", SqlDbType.NVarChar, 100).Value = (object?)e.Stream ?? DBNull.Value;
                    cmd.Parameters.Add("@Med", SqlDbType.NVarChar, 100).Value = (object?)e.Medium ?? DBNull.Value;
                    cmd.Parameters.Add("@Elec", SqlDbType.NVarChar, -1).Value = (object?)e.ElectiveSubjects ?? DBNull.Value;
                    cmd.Parameters.Add("@AdmType", SqlDbType.NVarChar, 50).Value = AdmissionStatusStateMachine.ToDbAdmissionType(e.AdmissionType);
                    cmd.Parameters.Add("@ExStu", SqlDbType.UniqueIdentifier).Value = (object?)e.ExistingStudentId ?? DBNull.Value;
                    cmd.Parameters.Add("@PrevSch", SqlDbType.NVarChar, 250).Value = (object?)e.PreviousSchool ?? DBNull.Value;
                    cmd.Parameters.Add("@PrevBrd", SqlDbType.NVarChar, 150).Value = (object?)e.PreviousBoard ?? DBNull.Value;
                    cmd.Parameters.Add("@PrevCls", SqlDbType.NVarChar, 100).Value = (object?)e.PreviousGrade ?? DBNull.Value;
                    var mrkParam = cmd.Parameters.Add("@PrevMrk", SqlDbType.Decimal);
                    mrkParam.Precision = 6; mrkParam.Scale = 2;
                    mrkParam.Value = (object?)e.PreviousMarks ?? DBNull.Value;
                    cmd.Parameters.Add("@TcNo", SqlDbType.NVarChar, 100).Value = (object?)e.TransferCertificateNo ?? DBNull.Value;
                    cmd.Parameters.Add("@TcDt", SqlDbType.Date).Value = (object?)e.TransferCertificateDate?.Date ?? DBNull.Value;
                    cmd.Parameters.Add("@Trn", SqlDbType.Bit).Value = e.RequiresTransport;
                    cmd.Parameters.Add("@Hos", SqlDbType.Bit).Value = e.RequiresHostel;
                    cmd.Parameters.Add("@HasSib", SqlDbType.Bit).Value = e.HasSibling;
                    cmd.Parameters.Add("@SibId", SqlDbType.UniqueIdentifier).Value = (object?)e.SiblingStudentId ?? DBNull.Value;
                    cmd.Parameters.Add("@IsWl", SqlDbType.Bit).Value = e.IsWaitingList;
                    cmd.Parameters.Add("@WinId", SqlDbType.UniqueIdentifier).Value = (object?)e.WindowId ?? DBNull.Value;
                    cmd.Parameters.Add("@WinRsn", SqlDbType.NVarChar, 500).Value = (object?)e.WindowOverrideReason ?? DBNull.Value;
                    cmd.Parameters.Add("@Actor", SqlDbType.UniqueIdentifier).Value = actorId.HasValue && actorId.Value != Guid.Empty ? actorId.Value : DBNull.Value;
                    await cmd.ExecuteNonQueryAsync();
                }

                await InsertAuditInTranAsync(conn, tran, tenantId, actorId ?? Guid.Empty,
                    AdmissionStatusStateMachine.ToDbStatus(e.Status), "AdmissionApplication", id,
                    JsonSerializer.Serialize(new { From = isNew ? null : "DRAFT" }),
                    JsonSerializer.Serialize(new { To = AdmissionStatusStateMachine.ToDbStatus(e.Status), ActorName = changedByName, Remarks = historyRemarks ?? "Application saved" }));

                tran.Commit();
                return (id, appNo, token);
            }
            catch { tran.Rollback(); throw; }
        }

        public async Task<bool> TransitionStatusAsync(
            Guid tenantId, Guid applicationId, ApplicationStatus fromStatus, ApplicationStatus toStatus,
            Guid actorId, string actorName, string? remarks, string? requestedDocsMsg = null,
            Guid? allocatedSectionId = null, bool isWaitingList = false, string? recommendedByName = null)
        {
            using var conn = _db.GetConnection();
            await conn.OpenAsync();
            using var tran = conn.BeginTransaction();
            try
            {
                using (var cmd = conn.CreateCommand())
                {
                    cmd.Transaction = tran;
                    cmd.CommandText = @"
UPDATE dbo.AdmissionApplications_AA SET
    AA_Status = @ToStatus,
    AA_IsDraft = 0,
    AA_SubmittedAt = CASE WHEN @ToStatus = N'SUBMITTED' AND AA_SubmittedAt IS NULL THEN SYSUTCDATETIME() ELSE AA_SubmittedAt END,
    AA_ReviewedBy = @Actor,
    AA_ReviewedAt = SYSUTCDATETIME(),
    AA_DecisionRemarks = ISNULL(@Remarks, AA_DecisionRemarks),
    AA_Notes = CASE WHEN @ReqDocs IS NOT NULL THEN @ReqDocs ELSE ISNULL(@Remarks, AA_Notes) END,
    AA_SectionId = ISNULL(@SecId, AA_SectionId),
    AA_BatchId = ISNULL(@SecId, AA_BatchId),
    AA_IsWaitingList = @IsWl,
    AA_RecommendedBy = ISNULL(@RecBy, AA_RecommendedBy),
    AA_UpdatedBy = @Actor,
    AA_UpdatedAt = SYSUTCDATETIME()
WHERE AA_Id = @Id AND AA_TenantId = @T;";
                    cmd.Parameters.Add("@ToStatus", SqlDbType.NVarChar, 30).Value = AdmissionStatusStateMachine.ToDbStatus(toStatus);
                    cmd.Parameters.Add("@Actor", SqlDbType.UniqueIdentifier).Value = actorId == Guid.Empty ? DBNull.Value : actorId;
                    cmd.Parameters.Add("@Remarks", SqlDbType.NVarChar, -1).Value = (object?)remarks ?? DBNull.Value;
                    cmd.Parameters.Add("@ReqDocs", SqlDbType.NVarChar, -1).Value = (object?)requestedDocsMsg ?? DBNull.Value;
                    cmd.Parameters.Add("@SecId", SqlDbType.UniqueIdentifier).Value = (object?)allocatedSectionId ?? DBNull.Value;
                    cmd.Parameters.Add("@IsWl", SqlDbType.Bit).Value = isWaitingList || toStatus == ApplicationStatus.WAITLISTED;
                    cmd.Parameters.Add("@RecBy", SqlDbType.NVarChar, 200).Value = (object?)recommendedByName ?? DBNull.Value;
                    cmd.Parameters.Add("@Id", SqlDbType.UniqueIdentifier).Value = applicationId;
                    cmd.Parameters.Add("@T", SqlDbType.UniqueIdentifier).Value = tenantId;
                    await cmd.ExecuteNonQueryAsync();
                }

                await InsertAuditInTranAsync(conn, tran, tenantId, actorId, $"STATUS_{toStatus}", "AdmissionApplication", applicationId,
                    JsonSerializer.Serialize(new { From = fromStatus.ToString() }),
                    JsonSerializer.Serialize(new { To = toStatus.ToString(), ActorName = actorName, Remarks = remarks ?? requestedDocsMsg ?? $"Moved to {toStatus}" }));

                tran.Commit();
                return true;
            }
            catch { tran.Rollback(); throw; }
        }

        public async Task UpsertDocumentAsync(Guid tenantId, Guid applicationId, string docTypeCode, string storagePath, Guid actorId, string actorName)
        {
            string col = docTypeCode.ToUpperInvariant() switch
            {
                "PHOTO" => "AA_PhotoPath",
                "BIRTHCERTIFICATE" => "AA_BirthCertificateURL",
                "NATIONALID" or "AADHAAR" => "AA_AadhaarCardURL",
                "MARKSHEET" => "AA_PreviousSchoolMarksheetURL",
                "TRANSFERCERTIFICATE" or "TC" => "AA_TransferCertificateURL",
                "CASTECERTIFICATE" => "AA_CasteCertificateURL",
                _ => throw new AdmissionDomainException($"Unknown document type '{docTypeCode}'.", 400)
            };

            using var conn = _db.GetConnection();
            await conn.OpenAsync();
            using var tran = conn.BeginTransaction();
            try
            {
                using (var cmd = conn.CreateCommand())
                {
                    cmd.Transaction = tran;
                    cmd.CommandText = $"UPDATE dbo.AdmissionApplications_AA SET {col} = @Path, AA_UpdatedAt = SYSUTCDATETIME() WHERE AA_Id = @Id AND AA_TenantId = @T;";
                    cmd.Parameters.Add("@Path", SqlDbType.NVarChar, -1).Value = storagePath;
                    cmd.Parameters.Add("@Id", SqlDbType.UniqueIdentifier).Value = applicationId;
                    cmd.Parameters.Add("@T", SqlDbType.UniqueIdentifier).Value = tenantId;
                    await cmd.ExecuteNonQueryAsync();
                }

                await InsertAuditInTranAsync(conn, tran, tenantId, actorId, "DOC_UPLOADED", "AdmissionDocument", applicationId,
                    null, JsonSerializer.Serialize(new { DocType = docTypeCode, Status = "PENDING", ActorName = actorName, Remarks = "Document uploaded" }));

                tran.Commit();
            }
            catch { tran.Rollback(); throw; }
        }

        public async Task<string?> GetDocumentStoragePathAsync(Guid tenantId, Guid applicationId, string docTypeCode)
        {
            string? col = docTypeCode.ToUpperInvariant() switch
            {
                "PHOTO" => "AA_PhotoPath",
                "BIRTHCERTIFICATE" => "AA_BirthCertificateURL",
                "NATIONALID" or "AADHAAR" => "AA_AadhaarCardURL",
                "MARKSHEET" => "AA_PreviousSchoolMarksheetURL",
                "TRANSFERCERTIFICATE" or "TC" => "AA_TransferCertificateURL",
                "CASTECERTIFICATE" => "AA_CasteCertificateURL",
                _ => null
            };
            if (col == null) return null;

            using var conn = _db.GetConnection();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = $"SELECT {col} FROM dbo.AdmissionApplications_AA WHERE AA_Id=@Id AND AA_TenantId=@T;";
            cmd.Parameters.Add("@Id", SqlDbType.UniqueIdentifier).Value = applicationId;
            cmd.Parameters.Add("@T", SqlDbType.UniqueIdentifier).Value = tenantId;
            await conn.OpenAsync();
            return await cmd.ExecuteScalarAsync() as string;
        }

        public async Task<bool> VerifyDocumentAsync(Guid tenantId, Guid applicationId, string docTypeCode, DocumentReviewStatus status, string? remarks, Guid verifierId, string verifierName)
        {
            using var conn = _db.GetConnection();
            await conn.OpenAsync();
            using var tran = conn.BeginTransaction();
            try
            {
                await InsertAuditInTranAsync(conn, tran, tenantId, verifierId, $"DOC_{status}", "AdmissionDocument", applicationId,
                    JsonSerializer.Serialize(new { DocType = docTypeCode }),
                    JsonSerializer.Serialize(new { DocType = docTypeCode, Status = status.ToString(), ActorName = verifierName, Remarks = remarks }));
                tran.Commit();
                return true;
            }
            catch { tran.Rollback(); throw; }
        }

        public async Task AddNoteAsync(Guid tenantId, Guid applicationId, Guid authorId, string authorName, string text, bool isInternal = true)
        {
            using var conn = _db.GetConnection();
            await conn.OpenAsync();
            using var tran = conn.BeginTransaction();
            try
            {
                await InsertAuditInTranAsync(conn, tran, tenantId, authorId, "NOTE_ADDED", "AdmissionNote", applicationId,
                    null, JsonSerializer.Serialize(new { AuthorName = authorName, Text = text, IsInternal = isInternal }));
                tran.Commit();
            }
            catch { tran.Rollback(); throw; }
        }

        public async Task<ClassSeatAvailability?> GetSectionCapacityAsync(Guid tenantId, Guid sectionOrBatchId)
        {
            using var conn = _db.GetConnection();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = @"
SELECT c.C_Id, c.C_Name, bt.BT_Id, ISNULL(NULLIF(bt.BT_SectionName, N''), bt.BT_Name) AS SecName,
       ISNULL(bt.BT_Capacity, 40) AS Cap,
       (SELECT COUNT(1) FROM dbo.Students_S s WHERE s.S_BatchId = bt.BT_Id AND ISNULL(s.S_IsDeleted, 0) = 0 AND UPPER(ISNULL(s.S_Status, N'ACTIVE')) IN (N'ACTIVE', N'ADMITTED')) AS Occupied
FROM dbo.Batches_BT bt
INNER JOIN dbo.Courses_C c ON c.C_Id = bt.BT_CourseId
WHERE bt.BT_TenantId = @T AND bt.BT_Id = @Id;";
            cmd.Parameters.Add("@T", SqlDbType.UniqueIdentifier).Value = tenantId;
            cmd.Parameters.Add("@Id", SqlDbType.UniqueIdentifier).Value = sectionOrBatchId;
            await conn.OpenAsync();
            using var r = await cmd.ExecuteReaderAsync();
            if (!await r.ReadAsync()) return null;
            return new ClassSeatAvailability
            {
                ClassId = (Guid)r["C_Id"],
                ClassName = r["C_Name"].ToString() ?? string.Empty,
                SectionId = (Guid)r["BT_Id"],
                SectionName = r["SecName"].ToString() ?? string.Empty,
                Capacity = Convert.ToInt32(r["Cap"]),
                Occupied = Convert.ToInt32(r["Occupied"])
            };
        }

        public async Task<List<ReadmissionLookupCandidate>> SearchReadmissionCandidatesAsync(Guid tenantId, string term)
        {
            var list = new List<ReadmissionLookupCandidate>();
            using var conn = _db.GetConnection();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = @"
SELECT TOP 20 s.S_Id, s.S_AdmissionNumber, s.S_FirstName, s.S_LastName, s.S_Phone, s.S_Email, s.S_Status,
       c.C_Name AS LastClassName,
       ISNULL((SELECT SUM(fi.FI_BalanceAmount) FROM dbo.FeeInvoices_FI fi WHERE fi.FI_StudentId = s.S_Id AND fi.FI_Status IN (N'Pending', N'Partial', N'Overdue', N'Partially Paid') AND fi.FI_BalanceAmount > 0), 0) AS UnpaidDues
FROM dbo.Students_S s
LEFT JOIN dbo.Courses_C c ON c.C_Id = s.S_ClassId
WHERE s.S_TenantId = @T AND ISNULL(s.S_IsDeleted, 0) = 0
  AND (s.S_AdmissionNumber LIKE N'%' + @Q + N'%'
       OR (s.S_FirstName + N' ' + ISNULL(s.S_LastName, N'')) LIKE N'%' + @Q + N'%'
       OR s.S_Phone LIKE N'%' + @Q + N'%')
ORDER BY ISNULL(s.S_UpdatedAt, s.S_CreatedAt) DESC;";
            cmd.Parameters.Add("@T", SqlDbType.UniqueIdentifier).Value = tenantId;
            cmd.Parameters.Add("@Q", SqlDbType.NVarChar, 100).Value = term?.Trim() ?? string.Empty;
            await conn.OpenAsync();
            using var r = await cmd.ExecuteReaderAsync();
            while (await r.ReadAsync())
            {
                list.Add(new ReadmissionLookupCandidate
                {
                    StudentId = (Guid)r["S_Id"],
                    AdmissionNumber = r["S_AdmissionNumber"].ToString() ?? string.Empty,
                    FullName = $"{r["S_FirstName"]} {r["S_LastName"]}".Trim(),
                    Phone = r["S_Phone"] as string,
                    Email = r["S_Email"] as string,
                    LastClassName = r["LastClassName"] as string,
                    Status = r["S_Status"].ToString() ?? string.Empty,
                    UnpaidDues = Convert.ToDecimal(r["UnpaidDues"])
                });
            }
            return list;
        }

        public async Task<StudentApplication?> BuildReadmissionPreFillAsync(Guid tenantId, Guid existingStudentId)
        {
            using var conn = _db.GetConnection();
            await conn.OpenAsync();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = "SELECT TOP 1 * FROM dbo.Students_S WHERE S_Id=@Id AND S_TenantId=@T AND ISNULL(S_IsDeleted, 0) = 0;";
            cmd.Parameters.Add("@Id", SqlDbType.UniqueIdentifier).Value = existingStudentId;
            cmd.Parameters.Add("@T", SqlDbType.UniqueIdentifier).Value = tenantId;
            using var r = await cmd.ExecuteReaderAsync();
            if (!await r.ReadAsync()) return null;

            return new StudentApplication
            {
                TenantId = tenantId,
                BranchId = r["S_BranchId"] as Guid? ?? Guid.Empty,
                AdmissionType = AdmissionType.READMISSION,
                ExistingStudentId = existingStudentId,
                ExistingStudentCode = r["S_AdmissionNumber"].ToString(),
                FirstName = r["S_FirstName"].ToString() ?? string.Empty,
                MiddleName = r["S_MiddleName"] as string,
                LastName = r["S_LastName"] as string ?? string.Empty,
                DateOfBirth = r["S_DateOfBirth"] as DateTime?,
                Gender = r["S_Gender"] as string,
                Email = r["S_Email"] as string,
                Phone = r["S_Phone"] as string,
                AlternatePhone = r["S_AlternatePhone"] as string,
                BloodGroup = r["S_BloodGroup"] as string,
                Category = r["S_Category"] as string,
                Nationality = r["S_Nationality"] as string,
                Religion = r["S_Religion"] as string,
                AadhaarNumber = r["S_AadhaarNumber"] as string,
                MotherTongue = r["S_MotherTongue"] as string,
                SecondLanguage = r["S_SecondLanguage"] as string,
                FatherName = r["S_FatherName"] as string,
                FatherPhone = r["S_FatherPhone"] as string,
                FatherEmail = r["S_FatherEmail"] as string,
                FatherOccupation = r["S_FatherOccupation"] as string,
                MotherName = r["S_MotherName"] as string,
                MotherPhone = r["S_MotherPhone"] as string,
                MotherEmail = r["S_MotherEmail"] as string,
                MotherOccupation = r["S_MotherOccupation"] as string,
                GuardianName = r["S_GuardianName"] as string,
                GuardianRelation = r["S_GuardianRelation"] as string,
                GuardianPhone = r["S_GuardianPhone"] as string,
                GuardianEmail = r["S_GuardianEmail"] as string,
                EmergencyContactName = r["S_EmergencyContactName"] as string,
                EmergencyContactPhone = r["S_EmergencyContactPhone"] as string,
                EmergencyRelation = r["S_EmergencyRelation"] as string,
                AddressLine1 = r["S_CurrentAddress"] as string,
                City = r["S_CurrentCity"] as string,
                District = r["S_CurrentDistrict"] as string,
                State = r["S_CurrentState"] as string,
                Country = r["S_CurrentCountry"] as string,
                PostalCode = r["S_CurrentPinCode"] as string,
                PermAddressLine1 = r["S_PermanentAddress"] as string,
                PermCity = r["S_PermanentCity"] as string,
                PermDistrict = r["S_PermanentDistrict"] as string,
                PermState = r["S_PermanentState"] as string,
                PermCountry = r["S_PermanentCountry"] as string,
                PermPostalCode = r["S_PermanentPinCode"] as string,
                PhotoUrl = r["S_PhotoPath"] as string,
                Stream = r["S_Stream"] as string,
                Medium = r["S_Medium"] as string
            };
        }

        public async Task<(List<SelectListItem> Sessions, List<SelectListItem> Branches, List<SelectListItem> Classes, List<SelectListItem> Sections, List<SelectListItem> Discounts, List<SelectListItem> PaymentMethods)> LoadMasterLookupsAsync(Guid tenantId, Guid? sessionId = null, Guid? classId = null)
        {
            var sessions = new List<SelectListItem>();
            var branches = new List<SelectListItem>();
            var classes = new List<SelectListItem>();
            var discounts = new List<SelectListItem>();
            var methods = new List<SelectListItem>();

            using var conn = _db.GetConnection();
            await conn.OpenAsync();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = @"
SELECT AY_Id, AY_Name, AY_IsCurrent FROM dbo.AcademicYears_AY WHERE AY_TenantId=@T AND ISNULL(AY_IsActive,1)=1 ORDER BY AY_IsCurrent DESC, AY_StartDate DESC;
SELECT B_Id, B_Name FROM dbo.Branches_B WHERE B_TenantId=@T AND B_DeletedAt IS NULL AND ISNULL(B_Status,N'active')=N'active' ORDER BY B_Name;
SELECT C_Id, C_Name FROM dbo.Courses_C WHERE C_TenantId=@T AND C_DeletedAt IS NULL AND ISNULL(C_Status,N'active')=N'active' ORDER BY C_Name;
SELECT DIS_Id, DIS_Name, DIS_DiscountType, DIS_Value FROM dbo.Discounts_DIS WHERE DIS_TenantId=@T AND ISNULL(DIS_IsActive,1)=1 ORDER BY DIS_Name;
SELECT PM_Id, PM_Name FROM dbo.PaymentMethods_PM WHERE PM_TenantId=@T AND ISNULL(PM_IsActive,1)=1 ORDER BY PM_Name;";
            cmd.Parameters.Add("@T", SqlDbType.UniqueIdentifier).Value = tenantId;

            using var r = await cmd.ExecuteReaderAsync();
            while (await r.ReadAsync()) sessions.Add(new SelectListItem(r["AY_Name"].ToString(), r["AY_Id"].ToString(), r["AY_IsCurrent"] != DBNull.Value && Convert.ToBoolean(r["AY_IsCurrent"])));
            await r.NextResultAsync();
            while (await r.ReadAsync()) branches.Add(new SelectListItem(r["B_Name"].ToString(), r["B_Id"].ToString()));
            await r.NextResultAsync();
            while (await r.ReadAsync()) classes.Add(new SelectListItem(r["C_Name"].ToString(), r["C_Id"].ToString()));
            await r.NextResultAsync();
            while (await r.ReadAsync()) discounts.Add(new SelectListItem($"{r["DIS_Name"]} ({r["DIS_Value"]} {r["DIS_DiscountType"]})", r["DIS_Id"].ToString()));
            await r.NextResultAsync();
            while (await r.ReadAsync()) methods.Add(new SelectListItem(r["PM_Name"].ToString(), r["PM_Id"].ToString()));

            var sections = await GetDependentSectionsAsync(tenantId, sessionId, classId);
            return (sessions, branches, classes, sections, discounts, methods);
        }

        public async Task<List<SelectListItem>> GetDependentSectionsAsync(Guid tenantId, Guid? sessionId, Guid? classId)
        {
            var list = new List<SelectListItem>();
            using var conn = _db.GetConnection();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = @"
SELECT bt.BT_Id, ISNULL(NULLIF(bt.BT_SectionName, N''), bt.BT_Name) AS SecName, ISNULL(bt.BT_Capacity, 40) AS Cap,
       (SELECT COUNT(1) FROM dbo.Students_S s WHERE s.S_BatchId = bt.BT_Id AND ISNULL(s.S_IsDeleted, 0) = 0 AND UPPER(ISNULL(s.S_Status, N'ACTIVE')) IN (N'ACTIVE', N'ADMITTED')) AS Occupied
FROM dbo.Batches_BT bt
WHERE bt.BT_TenantId = @T AND ISNULL(bt.BT_Status, N'active') = N'active'
  AND (@Ay IS NULL OR bt.BT_AcademicYearId = @Ay)
  AND (@Cls IS NULL OR bt.BT_CourseId = @Cls)
ORDER BY SecName;";
            cmd.Parameters.Add("@T", SqlDbType.UniqueIdentifier).Value = tenantId;
            cmd.Parameters.Add("@Ay", SqlDbType.UniqueIdentifier).Value = (object?)sessionId ?? DBNull.Value;
            cmd.Parameters.Add("@Cls", SqlDbType.UniqueIdentifier).Value = (object?)classId ?? DBNull.Value;
            await conn.OpenAsync();
            using var r = await cmd.ExecuteReaderAsync();
            while (await r.ReadAsync())
                list.Add(new SelectListItem($"{r["SecName"]} ({r["Occupied"]}/{r["Cap"]} seats)", r["BT_Id"].ToString()));
            return list;
        }

        public async Task<List<SelectListItem>> GetDependentFeeStructuresAsync(Guid tenantId, Guid? sessionId, Guid? classId, string admissionType)
        {
            var list = new List<SelectListItem>();
            using var conn = _db.GetConnection();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = @"
SELECT FS_Id, FS_Name, ISNULL(FS_AdmissionType, N'All') AS AppTo
FROM dbo.FeeStructures_FS
WHERE FS_TenantId = @T AND ISNULL(FS_IsActive, 1) = 1
  AND (@Ay IS NULL OR FS_AcademicYearId = @Ay OR FS_AcademicYearId IS NULL)
  AND (@Cls IS NULL OR FS_CourseId = @Cls OR FS_CourseId IS NULL)
ORDER BY FS_Name;";
            cmd.Parameters.Add("@T", SqlDbType.UniqueIdentifier).Value = tenantId;
            cmd.Parameters.Add("@Ay", SqlDbType.UniqueIdentifier).Value = (object?)sessionId ?? DBNull.Value;
            cmd.Parameters.Add("@Cls", SqlDbType.UniqueIdentifier).Value = (object?)classId ?? DBNull.Value;
            await conn.OpenAsync();
            using var r = await cmd.ExecuteReaderAsync();
            while (await r.ReadAsync())
                list.Add(new SelectListItem($"{r["FS_Name"]} [{r["AppTo"]}]", r["FS_Id"].ToString()));
            return list;
        }

        public async Task<string?> ResolveClassNameAsync(Guid tenantId, Guid? classId)
        {
            if (!classId.HasValue || classId.Value == Guid.Empty) return null;
            using var conn = _db.GetConnection();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = "SELECT TOP 1 C_Name FROM dbo.Courses_C WHERE C_Id=@Id AND C_TenantId=@T;";
            cmd.Parameters.Add("@Id", SqlDbType.UniqueIdentifier).Value = classId.Value;
            cmd.Parameters.Add("@T", SqlDbType.UniqueIdentifier).Value = tenantId;
            await conn.OpenAsync();
            return await cmd.ExecuteScalarAsync() as string;
        }

        // ─── STEP 4: FINANCE INVOICE, PAYMENT & RECEIPT ─────────────────────────
        public async Task<(Guid InvoiceId, string InvoiceNumber)> CreateOrUpdateFinanceInvoiceAsync(
            Guid tenantId, StudentApplication app, AdmissionFeeBreakdownResult breakdown, Guid? discountId, Guid actorId, string actorName)
        {
            using var conn = _db.GetConnection();
            await conn.OpenAsync();
            using var tran = conn.BeginTransaction(IsolationLevel.Serializable);
            try
            {
                var (invId, invNo) = await UpsertFinanceInvoiceInTranAsync(conn, tran, tenantId, app, breakdown, discountId, actorId, actorName);
                tran.Commit();
                return (invId, invNo);
            }
            catch { tran.Rollback(); throw; }
        }

        private async Task<(Guid InvoiceId, string InvoiceNumber)> UpsertFinanceInvoiceInTranAsync(
            SqlConnection conn, SqlTransaction tran, Guid tenantId, StudentApplication app, AdmissionFeeBreakdownResult breakdown, Guid? discountId, Guid actorId, string actorName)
        {
            Guid ownerId = app.EnrolledStudentId ?? app.Id;
            Guid? invId = null;
            string? invNo = null;
            decimal existingPaid = 0m;

            using (var fc = conn.CreateCommand())
            {
                fc.Transaction = tran;
                fc.CommandText = @"
SELECT TOP 1 FI_Id, FI_InvoiceNumber, FI_PaidAmount
FROM dbo.FeeInvoices_FI WITH (UPDLOCK, HOLDLOCK)
WHERE FI_TenantId = @T AND FI_StudentId IN (@AppId, ISNULL(@StuId, @AppId)) AND FI_InvoiceType = N'Admission'
ORDER BY FI_CreatedAt DESC;";
                fc.Parameters.Add("@T", SqlDbType.UniqueIdentifier).Value = tenantId;
                fc.Parameters.Add("@AppId", SqlDbType.UniqueIdentifier).Value = app.Id;
                fc.Parameters.Add("@StuId", SqlDbType.UniqueIdentifier).Value = (object?)app.EnrolledStudentId ?? DBNull.Value;
                using var r = await fc.ExecuteReaderAsync();
                if (await r.ReadAsync())
                {
                    invId = (Guid)r["FI_Id"];
                    invNo = r["FI_InvoiceNumber"].ToString();
                    existingPaid = Convert.ToDecimal(r["FI_PaidAmount"]);
                }
            }

            decimal total = breakdown.NetTotalAmount;
            decimal paid = Math.Min(existingPaid, total);
            decimal bal = Math.Max(0m, total - paid);
            string st = paid >= total && total > 0 ? "Paid" : (paid > 0 ? "Partial" : "Pending");

            if (!invId.HasValue)
            {
                invId = Guid.NewGuid();
                invNo = await NextDocNumInTranAsync(conn, tran, tenantId, "INV", DateTime.UtcNow.Year, 5);
                using var ins = conn.CreateCommand();
                ins.Transaction = tran;
                ins.CommandText = @"
INSERT INTO dbo.FeeInvoices_FI
    (FI_Id, FI_TenantId, FI_StudentId, FI_InvoiceNumber, FI_InvoiceDate, FI_DueDate,
     FI_Subtotal, FI_DiscountAmount, FI_TaxAmount, FI_TotalAmount, FI_PaidAmount, FI_BalanceAmount,
     FI_Status, FI_InvoiceType, FI_Notes, FI_CreatedAt, FI_UpdatedAt)
VALUES
    (@Id, @T, @Owner, @No, CAST(SYSUTCDATETIME() AS DATE), DATEADD(DAY, 15, CAST(SYSUTCDATETIME() AS DATE)),
     @Sub, @Disc, @Tax, @Tot, @Paid, @Bal,
     @St, N'Admission', @Notes, SYSUTCDATETIME(), SYSUTCDATETIME());";
                ins.Parameters.Add("@Id", SqlDbType.UniqueIdentifier).Value = invId.Value;
                ins.Parameters.Add("@T", SqlDbType.UniqueIdentifier).Value = tenantId;
                ins.Parameters.Add("@Owner", SqlDbType.UniqueIdentifier).Value = ownerId;
                ins.Parameters.Add("@No", SqlDbType.NVarChar, 50).Value = invNo;
                ins.Parameters.Add("@Sub", SqlDbType.Decimal).Value = breakdown.GrossAmount;
                ins.Parameters.Add("@Disc", SqlDbType.Decimal).Value = breakdown.DiscountAmount;
                ins.Parameters.Add("@Tax", SqlDbType.Decimal).Value = breakdown.TaxAmount;
                ins.Parameters.Add("@Tot", SqlDbType.Decimal).Value = total;
                ins.Parameters.Add("@Paid", SqlDbType.Decimal).Value = paid;
                ins.Parameters.Add("@Bal", SqlDbType.Decimal).Value = bal;
                ins.Parameters.Add("@St", SqlDbType.NVarChar, 30).Value = st;
                ins.Parameters.Add("@Notes", SqlDbType.NVarChar, 500).Value = $"Admission Invoice ({app.ApplicationNo})";
                await ins.ExecuteNonQueryAsync();
            }
            else if (existingPaid == 0m)
            {
                using var upd = conn.CreateCommand();
                upd.Transaction = tran;
                upd.CommandText = @"
UPDATE dbo.FeeInvoices_FI SET
    FI_Subtotal = @Sub, FI_DiscountAmount = @Disc, FI_TaxAmount = @Tax, FI_TotalAmount = @Tot,
    FI_BalanceAmount = @Bal, FI_Status = @St, FI_UpdatedAt = SYSUTCDATETIME()
WHERE FI_Id = @Id AND FI_TenantId = @T;
DELETE FROM dbo.FeeInvoiceItems_FII WHERE FII_InvoiceId = @Id;";
                upd.Parameters.Add("@Sub", SqlDbType.Decimal).Value = breakdown.GrossAmount;
                upd.Parameters.Add("@Disc", SqlDbType.Decimal).Value = breakdown.DiscountAmount;
                upd.Parameters.Add("@Tax", SqlDbType.Decimal).Value = breakdown.TaxAmount;
                upd.Parameters.Add("@Tot", SqlDbType.Decimal).Value = total;
                upd.Parameters.Add("@Bal", SqlDbType.Decimal).Value = bal;
                upd.Parameters.Add("@St", SqlDbType.NVarChar, 30).Value = st;
                upd.Parameters.Add("@Id", SqlDbType.UniqueIdentifier).Value = invId.Value;
                upd.Parameters.Add("@T", SqlDbType.UniqueIdentifier).Value = tenantId;
                await upd.ExecuteNonQueryAsync();
            }

            if (existingPaid == 0m)
            {
                foreach (var line in breakdown.Lines)
                {
                    using var li = conn.CreateCommand();
                    li.Transaction = tran;
                    li.CommandText = @"
INSERT INTO dbo.FeeInvoiceItems_FII (FII_Id, FII_InvoiceId, FII_FeeCategoryId, FII_Description, FII_Quantity, FII_UnitAmount, FII_DiscountAmount, FII_TaxAmount, FII_TotalAmount)
VALUES (NEWID(), @Inv, @Cat, @Desc, 1, @Unit, @Disc, @Tax, @Net);";
                    li.Parameters.Add("@Inv", SqlDbType.UniqueIdentifier).Value = invId.Value;
                    li.Parameters.Add("@Cat", SqlDbType.UniqueIdentifier).Value = line.FeeCategoryId;
                    li.Parameters.Add("@Desc", SqlDbType.NVarChar, 250).Value = line.FeeHeadName;
                    li.Parameters.Add("@Unit", SqlDbType.Decimal).Value = line.GrossAmount;
                    li.Parameters.Add("@Disc", SqlDbType.Decimal).Value = line.DiscountAmount;
                    li.Parameters.Add("@Tax", SqlDbType.Decimal).Value = line.TaxAmount;
                    li.Parameters.Add("@Net", SqlDbType.Decimal).Value = line.NetAmount;
                    await li.ExecuteNonQueryAsync();
                }
            }

            // Record StudentFeeAssignments_SFA link safely
            if (breakdown.FeeStructureId != Guid.Empty)
            {
                using var sfa = conn.CreateCommand();
                sfa.Transaction = tran;
                sfa.CommandText = @"
IF NOT EXISTS (SELECT 1 FROM dbo.StudentFeeAssignments_SFA WHERE SFA_StudentId = @Owner AND SFA_FeeStructureId = @FsId)
    INSERT INTO dbo.StudentFeeAssignments_SFA (SFA_Id, SFA_StudentId, SFA_FeeStructureId, SFA_AssignedAmount, SFA_DiscountAmount, SFA_FinalAmount, SFA_AssignedDate, SFA_Status)
    VALUES (NEWID(), @Owner, @FsId, @Sub, @Disc, @Tot, CAST(SYSUTCDATETIME() AS DATE), N'active');";
                sfa.Parameters.Add("@Owner", SqlDbType.UniqueIdentifier).Value = ownerId;
                sfa.Parameters.Add("@FsId", SqlDbType.UniqueIdentifier).Value = breakdown.FeeStructureId;
                sfa.Parameters.Add("@Sub", SqlDbType.Decimal).Value = breakdown.GrossAmount;
                sfa.Parameters.Add("@Disc", SqlDbType.Decimal).Value = breakdown.DiscountAmount;
                sfa.Parameters.Add("@Tot", SqlDbType.Decimal).Value = total;
                await sfa.ExecuteNonQueryAsync();
            }

            await InsertAuditInTranAsync(conn, tran, tenantId, actorId, "INVOICE_GENERATED", "AdmissionApplication", app.Id,
                null, JsonSerializer.Serialize(new { InvoiceId = invId.Value, InvoiceNo = invNo, NetTotal = total, ActorName = actorName, Remarks = $"Finance invoice {invNo} generated (INR {total:N2})" }));

            return (invId.Value, invNo!);
        }

        public async Task<List<AdmissionPaymentRecord>> GetPaymentsAsync(Guid tenantId, Guid applicationId)
        {
            var list = new List<AdmissionPaymentRecord>();
            using var conn = _db.GetConnection();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = @"
SELECT p.PAY_Id, p.PAY_PaymentNumber, p.PAY_Amount, ISNULL(pm.PM_Name, N'Cash') AS ModeName,
       p.PAY_TransactionReference, p.PAY_Status, p.PAY_PaymentDate
FROM dbo.Payments_PAY p
INNER JOIN dbo.PaymentAllocations_PA pa ON pa.PA_PaymentId = p.PAY_Id
INNER JOIN dbo.FeeInvoices_FI fi ON fi.FI_Id = pa.PA_InvoiceId
INNER JOIN dbo.AdmissionApplications_AA a ON a.AA_Id = @AppId AND a.AA_TenantId = @T
LEFT JOIN dbo.PaymentMethods_PM pm ON pm.PM_Id = p.PAY_PaymentMethodId
WHERE fi.FI_StudentId IN (a.AA_Id, a.AA_AdmittedStudentId) AND fi.FI_InvoiceType = N'Admission'
ORDER BY p.PAY_PaymentDate DESC;";
            cmd.Parameters.Add("@AppId", SqlDbType.UniqueIdentifier).Value = applicationId;
            cmd.Parameters.Add("@T", SqlDbType.UniqueIdentifier).Value = tenantId;
            await conn.OpenAsync();
            using var r = await cmd.ExecuteReaderAsync();
            while (await r.ReadAsync())
            {
                list.Add(new AdmissionPaymentRecord
                {
                    Id = (Guid)r["PAY_Id"],
                    ReceiptNo = r["PAY_PaymentNumber"].ToString() ?? string.Empty,
                    Amount = Convert.ToDecimal(r["PAY_Amount"]),
                    Mode = r["ModeName"].ToString() ?? "Cash",
                    Reference = r["PAY_TransactionReference"] as string,
                    Status = r["PAY_Status"].ToString() ?? "Completed",
                    PaidAt = Convert.ToDateTime(r["PAY_PaymentDate"])
                });
            }
            return list;
        }

        public async Task<(bool Ok, string Message, Guid PaymentId, string ReceiptNo, Guid InvoiceId, decimal NewPaidTotal, bool WasIdempotentReplay)> RecordPaymentAtomicAsync(
            Guid tenantId, StudentApplication app, AdmissionFeeBreakdownResult breakdown,
            RecordAdmissionFeeRequest req, Guid actorId, string actorName)
        {
            using var conn = _db.GetConnection();
            await conn.OpenAsync();
            using var tran = conn.BeginTransaction(IsolationLevel.Serializable);
            try
            {
                // 1. Idempotency check in Payments_PAY
                if (!string.IsNullOrWhiteSpace(req.IdempotencyKey))
                {
                    var key = req.IdempotencyKey.Trim();
                    using var dup = conn.CreateCommand();
                    dup.Transaction = tran;
                    dup.CommandText = "SELECT TOP 1 PAY_Id, PAY_PaymentNumber, PAY_Amount FROM dbo.Payments_PAY WHERE PAY_TenantId=@T AND PAY_GatewayReference=@Key;";
                    dup.Parameters.Add("@T", SqlDbType.UniqueIdentifier).Value = tenantId;
                    dup.Parameters.Add("@Key", SqlDbType.NVarChar, 150).Value = key;
                    using var dr = await dup.ExecuteReaderAsync();
                    if (await dr.ReadAsync())
                    {
                        var exId = (Guid)dr["PAY_Id"];
                        var exRct = dr["PAY_PaymentNumber"].ToString() ?? string.Empty;
                        var exAmt = Convert.ToDecimal(dr["PAY_Amount"]);
                        dr.Close();
                        tran.Commit();
                        return (true, $"Payment already processed (Receipt {exRct}).", exId, exRct, app.FeeInvoiceId ?? Guid.Empty, exAmt, true);
                    }
                }

                // 2. Ensure Finance Invoice exists in FeeInvoices_FI
                var (invId, _) = await UpsertFinanceInvoiceInTranAsync(conn, tran, tenantId, app, breakdown, req.DiscountId ?? app.DiscountId, actorId, actorName);

                // 3. Resolve Payment Method FK (required NOT NULL in Payments_PAY)
                Guid? pmId = req.PaymentMethodId;
                if (!pmId.HasValue || pmId.Value == Guid.Empty)
                {
                    using var pmc = conn.CreateCommand();
                    pmc.Transaction = tran;
                    pmc.CommandText = "SELECT TOP 1 PM_Id FROM dbo.PaymentMethods_PM WHERE PM_TenantId=@T ORDER BY CASE WHEN LOWER(PM_Name) LIKE N'%' + LOWER(@M) + N'%' THEN 0 ELSE 1 END, PM_Name;";
                    pmc.Parameters.Add("@T", SqlDbType.UniqueIdentifier).Value = tenantId;
                    pmc.Parameters.Add("@M", SqlDbType.NVarChar, 40).Value = req.PaymentMode;
                    pmId = await pmc.ExecuteScalarAsync() as Guid?;
                }
                if (!pmId.HasValue || pmId.Value == Guid.Empty)
                {
                    tran.Rollback();
                    return (false, "No active Payment Method configured in Masters.", Guid.Empty, string.Empty, Guid.Empty, 0m, false);
                }

                // 4. Insert Payments_PAY + PaymentAllocations_PA & Update FeeInvoices_FI balance atomically
                Guid payId = Guid.NewGuid();
                Guid ownerId = app.EnrolledStudentId ?? app.Id;
                string rctNo = await NextDocNumInTranAsync(conn, tran, tenantId, "PAY", DateTime.UtcNow.Year, 5);
                decimal newPaidTotal = 0m;

                using (var ip = conn.CreateCommand())
                {
                    ip.Transaction = tran;
                    ip.CommandText = @"
INSERT INTO dbo.Payments_PAY
    (PAY_Id, PAY_TenantId, PAY_StudentId, PAY_PaymentNumber, PAY_PaymentDate, PAY_Amount, PAY_PaymentMethodId,
     PAY_Status, PAY_TransactionReference, PAY_GatewayReference, PAY_Notes, PAY_ChequeNumber, PAY_BankName, PAY_ChequeDate,
     PAY_CreatedBy, PAY_CreatedAt, PAY_UpdatedAt)
VALUES
    (@Id, @T, @Owner, @No, SYSUTCDATETIME(), @Amt, @PmId,
     N'Completed', @Ref, @IdemKey, @Notes, @ChqNo, @Bank, @ChqDt,
     @Actor, SYSUTCDATETIME(), SYSUTCDATETIME());

INSERT INTO dbo.PaymentAllocations_PA (PA_Id, PA_PaymentId, PA_InvoiceId, PA_AllocatedAmount, PA_CreatedAt)
VALUES (NEWID(), @Id, @InvId, @Amt, SYSUTCDATETIME());

UPDATE dbo.FeeInvoices_FI SET
    FI_PaidAmount = FI_PaidAmount + @Amt,
    FI_BalanceAmount = CASE WHEN FI_TotalAmount - (FI_PaidAmount + @Amt) < 0 THEN 0 ELSE FI_TotalAmount - (FI_PaidAmount + @Amt) END,
    FI_Status = CASE WHEN FI_PaidAmount + @Amt >= FI_TotalAmount THEN N'Paid' ELSE N'Partial' END,
    FI_UpdatedAt = SYSUTCDATETIME()
WHERE FI_Id = @InvId AND FI_TenantId = @T;

SELECT FI_PaidAmount FROM dbo.FeeInvoices_FI WHERE FI_Id = @InvId;";
                    ip.Parameters.Add("@Id", SqlDbType.UniqueIdentifier).Value = payId;
                    ip.Parameters.Add("@T", SqlDbType.UniqueIdentifier).Value = tenantId;
                    ip.Parameters.Add("@Owner", SqlDbType.UniqueIdentifier).Value = ownerId;
                    ip.Parameters.Add("@No", SqlDbType.NVarChar, 50).Value = rctNo;
                    ip.Parameters.Add("@Amt", SqlDbType.Decimal).Value = req.Amount;
                    ip.Parameters.Add("@PmId", SqlDbType.UniqueIdentifier).Value = pmId.Value;
                    ip.Parameters.Add("@Ref", SqlDbType.NVarChar, 150).Value = (object?)req.ReferenceNo ?? DBNull.Value;
                    ip.Parameters.Add("@IdemKey", SqlDbType.NVarChar, 150).Value = (object?)req.IdempotencyKey ?? DBNull.Value;
                    ip.Parameters.Add("@Notes", SqlDbType.NVarChar, 500).Value = (object?)req.Notes ?? $"Admission fee via {req.PaymentMode}";
                    ip.Parameters.Add("@ChqNo", SqlDbType.NVarChar, 50).Value = (object?)req.ChequeNumber ?? DBNull.Value;
                    ip.Parameters.Add("@Bank", SqlDbType.NVarChar, 100).Value = (object?)req.BankName ?? DBNull.Value;
                    ip.Parameters.Add("@ChqDt", SqlDbType.Date).Value = (object?)req.ChequeDate?.Date ?? DBNull.Value;
                    ip.Parameters.Add("@Actor", SqlDbType.UniqueIdentifier).Value = actorId == Guid.Empty ? app.Id : actorId;
                    ip.Parameters.Add("@InvId", SqlDbType.UniqueIdentifier).Value = invId;
                    newPaidTotal = Convert.ToDecimal(await ip.ExecuteScalarAsync());
                }

                await InsertAuditInTranAsync(conn, tran, tenantId, actorId, "ADMISSION_FEE_PAID", "AdmissionApplication", app.Id,
                    null, JsonSerializer.Serialize(new { PayId = payId, ReceiptNo = rctNo, Amount = req.Amount, Mode = req.PaymentMode, PaidTotal = newPaidTotal, ActorName = actorName, Remarks = $"Payment INR {req.Amount:N2} received (Receipt {rctNo})" }));

                tran.Commit();
                return (true, $"Payment of INR {req.Amount:N2} recorded. Receipt No: {rctNo}.", payId, rctNo, invId, newPaidTotal, false);
            }
            catch { tran.Rollback(); throw; }
        }

        // ─── STEP 5: STUDENT CONVERSION (ATOMIC TRANSACTION) ────────────────────
        public async Task<EnrollStudentResult> EnrollStudentAtomicAsync(
            Guid tenantId, StudentApplication app, EnrollStudentRequest req, Guid actorId, string actorName)
        {
            using var conn = _db.GetConnection();
            await conn.OpenAsync();
            using var tran = conn.BeginTransaction(IsolationLevel.Serializable);
            try
            {
                // 1. Lock application row & idempotency guard
                string currentStatus;
                Guid? existingEnrolledStuId;
                using (var lk = conn.CreateCommand())
                {
                    lk.Transaction = tran;
                    lk.CommandText = "SELECT AA_Status, AA_AdmittedStudentId FROM dbo.AdmissionApplications_AA WITH (UPDLOCK, HOLDLOCK) WHERE AA_Id=@Id AND AA_TenantId=@T;";
                    lk.Parameters.Add("@Id", SqlDbType.UniqueIdentifier).Value = app.Id;
                    lk.Parameters.Add("@T", SqlDbType.UniqueIdentifier).Value = tenantId;
                    using var r = await lk.ExecuteReaderAsync();
                    if (!await r.ReadAsync()) throw new AdmissionDomainException("Application not found.", 404);
                    currentStatus = r["AA_Status"].ToString() ?? string.Empty;
                    existingEnrolledStuId = r["AA_AdmittedStudentId"] as Guid?;
                }

                if (string.Equals(currentStatus, "ENROLLED", StringComparison.OrdinalIgnoreCase) && existingEnrolledStuId.HasValue)
                    throw new AdmissionDomainException("Application has already been converted to a permanent Student.", 409, "ALREADY_ENROLLED");

                Guid targetCourse = app.ClassAppliedId ?? throw new AdmissionDomainException("Class applied is missing.", 422);
                Guid targetSec = req.SectionId ?? app.PreferredSectionId ?? throw new AdmissionDomainException("Section / Batch must be selected for student conversion.", 422);
                Guid targetAy = app.AcademicSessionId ?? throw new AdmissionDomainException("Academic Session must be set.", 422);

                // 2. Lock section seat capacity directly against Students_S
                using (var sc = conn.CreateCommand())
                {
                    sc.Transaction = tran;
                    sc.CommandText = @"
SELECT ISNULL(bt.BT_Capacity, 40) AS Cap,
       (SELECT COUNT(1) FROM dbo.Students_S s WHERE s.S_BatchId = bt.BT_Id AND ISNULL(s.S_IsDeleted, 0) = 0 AND UPPER(ISNULL(s.S_Status, N'ACTIVE')) IN (N'ACTIVE', N'ADMITTED')) AS Occ
FROM dbo.Batches_BT bt WITH (UPDLOCK, HOLDLOCK)
WHERE bt.BT_Id = @Sec AND bt.BT_TenantId = @T;";
                    sc.Parameters.Add("@Sec", SqlDbType.UniqueIdentifier).Value = targetSec;
                    sc.Parameters.Add("@T", SqlDbType.UniqueIdentifier).Value = tenantId;
                    using var sr = await sc.ExecuteReaderAsync();
                    if (!await sr.ReadAsync()) throw new AdmissionDomainException("Selected section not found.", 404);
                    int cap = Convert.ToInt32(sr["Cap"]), occ = Convert.ToInt32(sr["Occ"]);
                    if (!req.AllowCapacityOverride && occ >= cap)
                        throw new AdmissionDomainException($"Section capacity full ({occ}/{cap}). Pick another section or override.", 409, "SECTION_FULL");
                }

                // 3. Determine Roll Number & Create or Update Students_S (script_qwer.sql)
                int nextRoll = 1;
                using (var rc = conn.CreateCommand())
                {
                    rc.Transaction = tran;
                    rc.CommandText = "SELECT ISNULL(MAX(TRY_CAST(S_RollNumber AS INT)), 0) + 1 FROM dbo.Students_S WHERE S_BatchId=@B AND S_AcademicYearId=@Ay AND ISNULL(S_IsDeleted,0)=0;";
                    rc.Parameters.Add("@B", SqlDbType.UniqueIdentifier).Value = targetSec;
                    rc.Parameters.Add("@Ay", SqlDbType.UniqueIdentifier).Value = targetAy;
                    nextRoll = Convert.ToInt32(await rc.ExecuteScalarAsync());
                }

                Guid studentId;
                string admNo;
                int year = DateTime.UtcNow.Year;
                var docMap = app.Documents.ToDictionary(d => d.DocTypeCode, d => d.StoragePath, StringComparer.OrdinalIgnoreCase);
                string? generatedPortalPassword = null;

                if (app.AdmissionType == AdmissionType.READMISSION && app.ExistingStudentId.HasValue)
                {
                    studentId = app.ExistingStudentId.Value;
                    string? existingAdmNo = null;
                    string? existingPwd = null;
                    using (var qS = conn.CreateCommand())
                    {
                        qS.Transaction = tran;
                        qS.CommandText = "SELECT S_AdmissionNumber, S_Password FROM dbo.Students_S WHERE S_Id=@Id AND S_TenantId=@T;";
                        qS.Parameters.Add("@Id", SqlDbType.UniqueIdentifier).Value = studentId;
                        qS.Parameters.Add("@T", SqlDbType.UniqueIdentifier).Value = tenantId;
                        using var rs = await qS.ExecuteReaderAsync();
                        if (await rs.ReadAsync())
                        {
                            existingAdmNo = rs["S_AdmissionNumber"] as string;
                            existingPwd = rs["S_Password"] as string;
                        }
                    }

                    string? pwdHash = null;
                    if (string.IsNullOrWhiteSpace(existingPwd))
                    {
                        generatedPortalPassword = PortalPasswordHelper.GenerateRandomPassword();
                        pwdHash = PortalPasswordHelper.HashPassword(generatedPortalPassword);
                    }

                    using var uS = conn.CreateCommand();
                    uS.Transaction = tran;
                    uS.CommandText = @"
UPDATE dbo.Students_S SET
    S_Status = N'ACTIVE', S_IsActive = 1, S_AcademicYearId = @Ay, S_ClassId = @Course, S_SectionId = @Sec, S_BatchId = @Sec,
    S_RollNumber = @Roll, S_Stream = ISNULL(@Strm, S_Stream), S_Medium = ISNULL(@Med, S_Medium),
    S_PhotoPath = ISNULL(@Photo, S_PhotoPath), S_BirthCertificateURL = ISNULL(@Birth, S_BirthCertificateURL),
    S_AadhaarCardURL = ISNULL(@AadhaarUrl, S_AadhaarCardURL), S_PreviousSchoolMarksheetURL = ISNULL(@MrkUrl, S_PreviousSchoolMarksheetURL),
    S_TransferCertificateURL = ISNULL(@TcUrl, S_TransferCertificateURL), S_CasteCertificateURL = ISNULL(@CasteUrl, S_CasteCertificateURL),
    S_Password = COALESCE(NULLIF(LTRIM(RTRIM(S_Password)), N''), @PwdHash),
    S_UpdatedBy = @Actor, S_UpdatedAt = SYSUTCDATETIME()
WHERE S_Id = @Id;";
                    uS.Parameters.Add("@Id", SqlDbType.UniqueIdentifier).Value = studentId;
                    uS.Parameters.Add("@Ay", SqlDbType.UniqueIdentifier).Value = targetAy;
                    uS.Parameters.Add("@Course", SqlDbType.UniqueIdentifier).Value = targetCourse;
                    uS.Parameters.Add("@Sec", SqlDbType.UniqueIdentifier).Value = targetSec;
                    uS.Parameters.Add("@Roll", SqlDbType.NVarChar, 50).Value = nextRoll.ToString();
                    uS.Parameters.Add("@Strm", SqlDbType.NVarChar, 100).Value = (object?)app.Stream ?? DBNull.Value;
                    uS.Parameters.Add("@Med", SqlDbType.NVarChar, 100).Value = (object?)app.Medium ?? DBNull.Value;
                    uS.Parameters.Add("@Photo", SqlDbType.NVarChar, 500).Value = (object?)docMap.GetValueOrDefault("Photo") ?? DBNull.Value;
                    uS.Parameters.Add("@Birth", SqlDbType.NVarChar, -1).Value = (object?)docMap.GetValueOrDefault("BirthCertificate") ?? DBNull.Value;
                    uS.Parameters.Add("@AadhaarUrl", SqlDbType.NVarChar, -1).Value = (object?)docMap.GetValueOrDefault("NationalId") ?? DBNull.Value;
                    uS.Parameters.Add("@MrkUrl", SqlDbType.NVarChar, -1).Value = (object?)docMap.GetValueOrDefault("Marksheet") ?? DBNull.Value;
                    uS.Parameters.Add("@TcUrl", SqlDbType.NVarChar, -1).Value = (object?)docMap.GetValueOrDefault("TransferCertificate") ?? DBNull.Value;
                    uS.Parameters.Add("@CasteUrl", SqlDbType.NVarChar, -1).Value = (object?)docMap.GetValueOrDefault("CasteCertificate") ?? DBNull.Value;
                    uS.Parameters.Add("@PwdHash", SqlDbType.NVarChar, -1).Value = (object?)pwdHash ?? DBNull.Value;
                    uS.Parameters.Add("@Actor", SqlDbType.UniqueIdentifier).Value = actorId == Guid.Empty ? DBNull.Value : actorId;
                    await uS.ExecuteNonQueryAsync();
                    admNo = !string.IsNullOrWhiteSpace(existingAdmNo) ? existingAdmNo : await NextAdmissionNumInTranAsync(conn, tran, tenantId, year);
                }
                else
                {
                    studentId = Guid.NewGuid();
                    admNo = await NextAdmissionNumInTranAsync(conn, tran, tenantId, year);
                    string stuCode = "STU-" + admNo;
                    generatedPortalPassword = PortalPasswordHelper.GenerateRandomPassword();
                    string passwordHash = PortalPasswordHelper.HashPassword(generatedPortalPassword);
                    using var insS = conn.CreateCommand();
                    insS.Transaction = tran;
                    insS.CommandText = @"
INSERT INTO dbo.Students_S
    (S_Id, S_TenantId, S_BranchId, S_StudentCode, S_AdmissionNumber, S_AdmissionDate, S_Status, S_IsActive,
     S_FirstName, S_MiddleName, S_LastName, S_DateOfBirth, S_Gender, S_BloodGroup, S_Email, S_Phone, S_AlternatePhone, S_PhotoPath,
     S_Nationality, S_Religion, S_Category, S_AadhaarNumber, S_MotherTongue, S_SecondLanguage, S_MedicalConditions,
     S_FatherName, S_FatherPhone, S_FatherEmail, S_FatherOccupation,
     S_MotherName, S_MotherPhone, S_MotherEmail, S_MotherOccupation,
     S_GuardianName, S_GuardianRelation, S_GuardianPhone, S_GuardianEmail,
     S_EmergencyContactName, S_EmergencyContactPhone, S_EmergencyRelation,
     S_CurrentAddress, S_CurrentCity, S_CurrentDistrict, S_CurrentState, S_CurrentCountry, S_CurrentPinCode,
     S_PermanentAddress, S_PermanentCity, S_PermanentDistrict, S_PermanentState, S_PermanentCountry, S_PermanentPinCode,
     S_AcademicYearId, S_ClassId, S_SectionId, S_BatchId, S_RollNumber, S_Stream, S_Medium,
     S_PreviousSchoolName, S_PreviousBoard, S_PreviousClass, S_PreviousMarks, S_TransferCertificateNo, S_TransferCertificateDate,
     S_TransportRequired, S_HostelRequired, S_HasSibling, S_SiblingStudentId, S_Password,
     S_CreatedBy, S_CreatedAt, S_UpdatedAt, S_IsDeleted,
     S_BirthCertificateURL, S_AadhaarCardURL, S_PreviousSchoolMarksheetURL, S_TransferCertificateURL, S_CasteCertificateURL)
VALUES
    (@Id, @T, @Branch, @Code, @AdmNo, CAST(SYSUTCDATETIME() AS DATE), N'ACTIVE', 1,
     @Fn, @Mn, @Ln, @Dob, @Gender, @Blood, @Email, @Phone, @AltPh, @Photo,
     @Nat, @Rel, @Cat, @Aadhaar, @Lang1, @Lang2, @Medic,
     @FaN, @FaP, @FaE, @FaO,
     @MoN, @MoP, @MoE, @MoO,
     @GuN, @GuR, @GuP, @GuE,
     @EmN, @EmP, @EmR,
     @CAddr, @CCity, @CDist, @CState, @CCountry, @CPin,
     @PAddr, @PCity, @PDist, @PState, @PCountry, @PPin,
     @Ay, @Course, @Sec, @Sec, @Roll, @Strm, @Med,
     @PrevSch, @PrevBrd, @PrevCls, @PrevMrk, @TcNo, @TcDt,
     @Trn, @Hos, @HasSib, @SibId, @PwdHash,
     @Actor, SYSUTCDATETIME(), SYSUTCDATETIME(), 0,
     @Birth, @AadhaarUrl, @MrkUrl, @TcUrl, @CasteUrl);";
                    insS.Parameters.Add("@Id", SqlDbType.UniqueIdentifier).Value = studentId;
                    insS.Parameters.Add("@T", SqlDbType.UniqueIdentifier).Value = tenantId;
                    insS.Parameters.Add("@Branch", SqlDbType.UniqueIdentifier).Value = app.BranchId == Guid.Empty ? DBNull.Value : app.BranchId;
                    insS.Parameters.Add("@Code", SqlDbType.NVarChar, 50).Value = stuCode;
                    insS.Parameters.Add("@AdmNo", SqlDbType.NVarChar, 50).Value = admNo;
                    insS.Parameters.Add("@Fn", SqlDbType.NVarChar, 100).Value = app.FirstName;
                    insS.Parameters.Add("@Mn", SqlDbType.NVarChar, 100).Value = (object?)app.MiddleName ?? DBNull.Value;
                    insS.Parameters.Add("@Ln", SqlDbType.NVarChar, 100).Value = (object?)app.LastName ?? DBNull.Value;
                    insS.Parameters.Add("@Dob", SqlDbType.Date).Value = (object?)app.DateOfBirth?.Date ?? DBNull.Value;
                    insS.Parameters.Add("@Gender", SqlDbType.NVarChar, 20).Value = (object?)app.Gender ?? DBNull.Value;
                    insS.Parameters.Add("@Blood", SqlDbType.NVarChar, 10).Value = (object?)app.BloodGroup ?? DBNull.Value;
                    insS.Parameters.Add("@Email", SqlDbType.NVarChar, 150).Value = (object?)app.Email ?? DBNull.Value;
                    insS.Parameters.Add("@Phone", SqlDbType.NVarChar, 20).Value = (object?)app.Phone ?? DBNull.Value;
                    insS.Parameters.Add("@AltPh", SqlDbType.NVarChar, 20).Value = (object?)app.AlternatePhone ?? DBNull.Value;
                    insS.Parameters.Add("@Photo", SqlDbType.NVarChar, 500).Value = (object?)docMap.GetValueOrDefault("Photo") ?? DBNull.Value;
                    insS.Parameters.Add("@Nat", SqlDbType.NVarChar, 100).Value = (object?)app.Nationality ?? "Indian";
                    insS.Parameters.Add("@Rel", SqlDbType.NVarChar, 100).Value = (object?)app.Religion ?? DBNull.Value;
                    insS.Parameters.Add("@Cat", SqlDbType.NVarChar, 100).Value = (object?)app.Category ?? DBNull.Value;
                    insS.Parameters.Add("@Aadhaar", SqlDbType.NVarChar, 20).Value = (object?)app.AadhaarNumber ?? DBNull.Value;
                    insS.Parameters.Add("@Lang1", SqlDbType.NVarChar, 100).Value = (object?)app.MotherTongue ?? DBNull.Value;
                    insS.Parameters.Add("@Lang2", SqlDbType.NVarChar, 100).Value = (object?)app.SecondLanguage ?? DBNull.Value;
                    insS.Parameters.Add("@Medic", SqlDbType.NVarChar, -1).Value = (object?)app.MedicalConditions ?? DBNull.Value;
                    insS.Parameters.Add("@FaN", SqlDbType.NVarChar, 200).Value = (object?)app.FatherName ?? DBNull.Value;
                    insS.Parameters.Add("@FaP", SqlDbType.NVarChar, 20).Value = (object?)app.FatherPhone ?? DBNull.Value;
                    insS.Parameters.Add("@FaE", SqlDbType.NVarChar, 150).Value = (object?)app.FatherEmail ?? DBNull.Value;
                    insS.Parameters.Add("@FaO", SqlDbType.NVarChar, 150).Value = (object?)app.FatherOccupation ?? DBNull.Value;
                    insS.Parameters.Add("@MoN", SqlDbType.NVarChar, 200).Value = (object?)app.MotherName ?? DBNull.Value;
                    insS.Parameters.Add("@MoP", SqlDbType.NVarChar, 20).Value = (object?)app.MotherPhone ?? DBNull.Value;
                    insS.Parameters.Add("@MoE", SqlDbType.NVarChar, 150).Value = (object?)app.MotherEmail ?? DBNull.Value;
                    insS.Parameters.Add("@MoO", SqlDbType.NVarChar, 150).Value = (object?)app.MotherOccupation ?? DBNull.Value;
                    insS.Parameters.Add("@GuN", SqlDbType.NVarChar, 200).Value = (object?)app.GuardianName ?? DBNull.Value;
                    insS.Parameters.Add("@GuR", SqlDbType.NVarChar, 100).Value = (object?)app.GuardianRelation ?? DBNull.Value;
                    insS.Parameters.Add("@GuP", SqlDbType.NVarChar, 20).Value = (object?)app.GuardianPhone ?? DBNull.Value;
                    insS.Parameters.Add("@GuE", SqlDbType.NVarChar, 150).Value = (object?)app.GuardianEmail ?? DBNull.Value;
                    insS.Parameters.Add("@EmN", SqlDbType.NVarChar, 200).Value = (object?)app.EmergencyContactName ?? DBNull.Value;
                    insS.Parameters.Add("@EmP", SqlDbType.NVarChar, 20).Value = (object?)app.EmergencyContactPhone ?? DBNull.Value;
                    insS.Parameters.Add("@EmR", SqlDbType.NVarChar, 100).Value = (object?)app.EmergencyRelation ?? DBNull.Value;
                    insS.Parameters.Add("@CAddr", SqlDbType.NVarChar, 500).Value = (object?)app.AddressLine1 ?? DBNull.Value;
                    insS.Parameters.Add("@CCity", SqlDbType.NVarChar, 100).Value = (object?)app.City ?? DBNull.Value;
                    insS.Parameters.Add("@CDist", SqlDbType.NVarChar, 100).Value = (object?)app.District ?? DBNull.Value;
                    insS.Parameters.Add("@CState", SqlDbType.NVarChar, 100).Value = (object?)app.State ?? DBNull.Value;
                    insS.Parameters.Add("@CCountry", SqlDbType.NVarChar, 100).Value = (object?)app.Country ?? "India";
                    insS.Parameters.Add("@CPin", SqlDbType.NVarChar, 15).Value = (object?)app.PostalCode ?? DBNull.Value;
                    insS.Parameters.Add("@PAddr", SqlDbType.NVarChar, 500).Value = (object?)app.PermAddressLine1 ?? DBNull.Value;
                    insS.Parameters.Add("@PCity", SqlDbType.NVarChar, 100).Value = (object?)app.PermCity ?? DBNull.Value;
                    insS.Parameters.Add("@PDist", SqlDbType.NVarChar, 100).Value = (object?)app.PermDistrict ?? DBNull.Value;
                    insS.Parameters.Add("@PState", SqlDbType.NVarChar, 100).Value = (object?)app.PermState ?? DBNull.Value;
                    insS.Parameters.Add("@PCountry", SqlDbType.NVarChar, 100).Value = (object?)app.PermCountry ?? "India";
                    insS.Parameters.Add("@PPin", SqlDbType.NVarChar, 15).Value = (object?)app.PermPostalCode ?? DBNull.Value;
                    insS.Parameters.Add("@Ay", SqlDbType.UniqueIdentifier).Value = targetAy;
                    insS.Parameters.Add("@Course", SqlDbType.UniqueIdentifier).Value = targetCourse;
                    insS.Parameters.Add("@Sec", SqlDbType.UniqueIdentifier).Value = targetSec;
                    insS.Parameters.Add("@Roll", SqlDbType.NVarChar, 50).Value = nextRoll.ToString();
                    insS.Parameters.Add("@Strm", SqlDbType.NVarChar, 100).Value = (object?)app.Stream ?? DBNull.Value;
                    insS.Parameters.Add("@Med", SqlDbType.NVarChar, 100).Value = (object?)app.Medium ?? DBNull.Value;
                    insS.Parameters.Add("@PrevSch", SqlDbType.NVarChar, 250).Value = (object?)app.PreviousSchool ?? DBNull.Value;
                    insS.Parameters.Add("@PrevBrd", SqlDbType.NVarChar, 150).Value = (object?)app.PreviousBoard ?? DBNull.Value;
                    insS.Parameters.Add("@PrevCls", SqlDbType.NVarChar, 100).Value = (object?)app.PreviousGrade ?? DBNull.Value;
                    var mrkP = insS.Parameters.Add("@PrevMrk", SqlDbType.Decimal); mrkP.Precision = 6; mrkP.Scale = 2; mrkP.Value = (object?)app.PreviousMarks ?? DBNull.Value;
                    insS.Parameters.Add("@TcNo", SqlDbType.NVarChar, 100).Value = (object?)app.TransferCertificateNo ?? DBNull.Value;
                    insS.Parameters.Add("@TcDt", SqlDbType.Date).Value = (object?)app.TransferCertificateDate?.Date ?? DBNull.Value;
                    insS.Parameters.Add("@Trn", SqlDbType.Bit).Value = app.RequiresTransport;
                    insS.Parameters.Add("@Hos", SqlDbType.Bit).Value = app.RequiresHostel;
                    insS.Parameters.Add("@HasSib", SqlDbType.Bit).Value = app.HasSibling;
                    insS.Parameters.Add("@SibId", SqlDbType.UniqueIdentifier).Value = (object?)app.SiblingStudentId ?? DBNull.Value;
                    insS.Parameters.Add("@PwdHash", SqlDbType.NVarChar, -1).Value = passwordHash;
                    insS.Parameters.Add("@Actor", SqlDbType.UniqueIdentifier).Value = actorId == Guid.Empty ? DBNull.Value : actorId;
                    insS.Parameters.Add("@Birth", SqlDbType.NVarChar, -1).Value = (object?)docMap.GetValueOrDefault("BirthCertificate") ?? DBNull.Value;
                    insS.Parameters.Add("@AadhaarUrl", SqlDbType.NVarChar, -1).Value = (object?)docMap.GetValueOrDefault("NationalId") ?? DBNull.Value;
                    insS.Parameters.Add("@MrkUrl", SqlDbType.NVarChar, -1).Value = (object?)docMap.GetValueOrDefault("Marksheet") ?? DBNull.Value;
                    insS.Parameters.Add("@TcUrl", SqlDbType.NVarChar, -1).Value = (object?)docMap.GetValueOrDefault("TransferCertificate") ?? DBNull.Value;
                    insS.Parameters.Add("@CasteUrl", SqlDbType.NVarChar, -1).Value = (object?)docMap.GetValueOrDefault("CasteCertificate") ?? DBNull.Value;
                    await insS.ExecuteNonQueryAsync();
                }

                // 4. Sync Primary Guardian into Guardians_G + Students_Guardians (script_qwer.sql)
                foreach (var g in app.Guardians.Where(x => !string.IsNullOrWhiteSpace(x.FullName)))
                {
                    Guid? gId = null;
                    if (!string.IsNullOrWhiteSpace(g.Phone))
                    {
                        using var fg = conn.CreateCommand();
                        fg.Transaction = tran;
                        fg.CommandText = "SELECT TOP 1 G_Id FROM dbo.Guardians_G WHERE G_TenantId=@T AND G_Phone=@Ph AND G_IsActive=1;";
                        fg.Parameters.Add("@T", SqlDbType.UniqueIdentifier).Value = tenantId;
                        fg.Parameters.Add("@Ph", SqlDbType.NVarChar, 30).Value = g.Phone!;
                        gId = await fg.ExecuteScalarAsync() as Guid?;
                    }
                    if (!gId.HasValue)
                    {
                        gId = Guid.NewGuid();
                        var parts = g.FullName.Split(' ', 2, StringSplitOptions.RemoveEmptyEntries);
                        using var ig = conn.CreateCommand();
                        ig.Transaction = tran;
                        ig.CommandText = "INSERT INTO dbo.Guardians_G (G_Id, G_TenantId, G_FirstName, G_LastName, G_Email, G_Phone, G_Occupation, G_IsActive) VALUES (@G, @T, @Fn, @Ln, @Em, @Ph, @Occ, 1);";
                        ig.Parameters.Add("@G", SqlDbType.UniqueIdentifier).Value = gId.Value;
                        ig.Parameters.Add("@T", SqlDbType.UniqueIdentifier).Value = tenantId;
                        ig.Parameters.Add("@Fn", SqlDbType.NVarChar, 100).Value = parts.Length > 0 ? parts[0] : g.FullName;
                        ig.Parameters.Add("@Ln", SqlDbType.NVarChar, 100).Value = parts.Length > 1 ? parts[1] : string.Empty;
                        ig.Parameters.Add("@Em", SqlDbType.NVarChar, 160).Value = (object?)g.Email ?? DBNull.Value;
                        ig.Parameters.Add("@Ph", SqlDbType.NVarChar, 30).Value = g.Phone ?? app.Phone ?? string.Empty;
                        ig.Parameters.Add("@Occ", SqlDbType.NVarChar, 100).Value = (object?)g.Occupation ?? DBNull.Value;
                        await ig.ExecuteNonQueryAsync();
                    }

                    using var sg = conn.CreateCommand();
                    sg.Transaction = tran;
                    sg.CommandText = @"
IF NOT EXISTS (SELECT 1 FROM dbo.Students_Guardians WHERE SG_StudentId=@S AND SG_GuardianId=@G)
    INSERT INTO dbo.Students_Guardians (SG_Id, SG_StudentId, SG_GuardianId, SG_Relation, SG_IsPrimary, SG_CreatedAt)
    VALUES (NEWID(), @S, @G, @Rel, @Prim, SYSUTCDATETIME());";
                    sg.Parameters.Add("@S", SqlDbType.UniqueIdentifier).Value = studentId;
                    sg.Parameters.Add("@G", SqlDbType.UniqueIdentifier).Value = gId.Value;
                    sg.Parameters.Add("@Rel", SqlDbType.NVarChar, 50).Value = g.Relation;
                    sg.Parameters.Add("@Prim", SqlDbType.Bit).Value = g.IsPrimary;
                    await sg.ExecuteNonQueryAsync();
                }

                // 5. Link BatchStudents_BS & StudentSubjects_SSB
                using (var bss = conn.CreateCommand())
                {
                    bss.Transaction = tran;
                    bss.CommandText = @"
UPDATE dbo.BatchStudents_BS SET BS_LeftAt = CAST(SYSUTCDATETIME() AS DATE) WHERE BS_StudentId=@S AND BS_BatchId<>@Sec AND BS_LeftAt IS NULL;
IF NOT EXISTS (SELECT 1 FROM dbo.BatchStudents_BS WHERE BS_BatchId=@Sec AND BS_StudentId=@S)
    INSERT INTO dbo.BatchStudents_BS (BS_BatchId, BS_StudentId, BS_JoinedAt) VALUES (@Sec, @S, SYSUTCDATETIME());

INSERT INTO dbo.StudentSubjects_SSB (SSB_Id, SSB_TenantId, SSB_StudentId, SSB_BatchId, SSB_AcademicYearId, SSB_SubjectId, SSB_SubjectType, SSB_IsActive)
SELECT NEWID(), @T, @S, @Sec, @Ay, cs.CS_SubjectId, ISNULL(cs.CS_SubjectType, N'Core'), 1
FROM dbo.CourseSubjects_CS cs
WHERE cs.CS_CourseId=@Course AND cs.CS_IsActive=1 AND (cs.CS_AcademicYearId=@Ay OR cs.CS_AcademicYearId IS NULL)
  AND NOT EXISTS (SELECT 1 FROM dbo.StudentSubjects_SSB ssb WHERE ssb.SSB_StudentId=@S AND ssb.SSB_AcademicYearId=@Ay AND ssb.SSB_SubjectId=cs.CS_SubjectId);";
                    bss.Parameters.Add("@T", SqlDbType.UniqueIdentifier).Value = tenantId;
                    bss.Parameters.Add("@S", SqlDbType.UniqueIdentifier).Value = studentId;
                    bss.Parameters.Add("@Sec", SqlDbType.UniqueIdentifier).Value = targetSec;
                    bss.Parameters.Add("@Ay", SqlDbType.UniqueIdentifier).Value = targetAy;
                    bss.Parameters.Add("@Course", SqlDbType.UniqueIdentifier).Value = targetCourse;
                    await bss.ExecuteNonQueryAsync();
                }

                // Simulated atomic rollback verification gate
                if (req.SimulateRollbackFailure)
                    throw new AdmissionDomainException("Simulated post-write failure to verify atomic rollback.", 500, "SIMULATED_ROLLBACK");

                // 6. Transfer pre-conversion Finance Invoices / Payments / Assignments from ApplicationId -> Permanent StudentId
                using (var fin = conn.CreateCommand())
                {
                    fin.Transaction = tran;
                    fin.CommandText = @"
UPDATE dbo.FeeInvoices_FI SET FI_StudentId=@S, FI_UpdatedAt=SYSUTCDATETIME() WHERE FI_TenantId=@T AND FI_StudentId=@AppId;
UPDATE dbo.Payments_PAY SET PAY_StudentId=@S, PAY_UpdatedAt=SYSUTCDATETIME() WHERE PAY_TenantId=@T AND PAY_StudentId=@AppId;
IF EXISTS (SELECT 1 FROM dbo.StudentFeeAssignments_SFA WHERE SFA_StudentId=@AppId)
BEGIN
    DELETE existing FROM dbo.StudentFeeAssignments_SFA existing
    WHERE existing.SFA_StudentId=@AppId
      AND EXISTS (SELECT 1 FROM dbo.StudentFeeAssignments_SFA cur WHERE cur.SFA_StudentId=@S AND cur.SFA_FeeStructureId=existing.SFA_FeeStructureId);
    UPDATE dbo.StudentFeeAssignments_SFA SET SFA_StudentId=@S WHERE SFA_StudentId=@AppId;
END;";
                    fin.Parameters.Add("@S", SqlDbType.UniqueIdentifier).Value = studentId;
                    fin.Parameters.Add("@T", SqlDbType.UniqueIdentifier).Value = tenantId;
                    fin.Parameters.Add("@AppId", SqlDbType.UniqueIdentifier).Value = app.Id;
                    await fin.ExecuteNonQueryAsync();
                }

                // 7. Finalize Application -> ENROLLED
                using (var ua = conn.CreateCommand())
                {
                    ua.Transaction = tran;
                    ua.CommandText = @"
UPDATE dbo.AdmissionApplications_AA SET
    AA_Status = N'ENROLLED', AA_AdmittedStudentId = @S,
    AA_SectionId = @Sec, AA_BatchId = @Sec, AA_IsWaitingList = 0,
    AA_DecisionRemarks = ISNULL(@FeeOv, AA_DecisionRemarks),
    AA_UpdatedBy = @Actor, AA_UpdatedAt = SYSUTCDATETIME()
WHERE AA_Id = @AppId AND AA_TenantId = @T;";
                    ua.Parameters.Add("@S", SqlDbType.UniqueIdentifier).Value = studentId;
                    ua.Parameters.Add("@Sec", SqlDbType.UniqueIdentifier).Value = targetSec;
                    ua.Parameters.Add("@FeeOv", SqlDbType.NVarChar, -1).Value = (object?)req.FeeOverrideReason ?? DBNull.Value;
                    ua.Parameters.Add("@Actor", SqlDbType.UniqueIdentifier).Value = actorId == Guid.Empty ? DBNull.Value : actorId;
                    ua.Parameters.Add("@AppId", SqlDbType.UniqueIdentifier).Value = app.Id;
                    ua.Parameters.Add("@T", SqlDbType.UniqueIdentifier).Value = tenantId;
                    await ua.ExecuteNonQueryAsync();
                }

                await InsertAuditInTranAsync(conn, tran, tenantId, actorId, "STUDENT_CONVERTED", "AdmissionApplication", app.Id,
                    JsonSerializer.Serialize(new { From = currentStatus }),
                    JsonSerializer.Serialize(new { To = "ENROLLED", StudentId = studentId, AdmissionNo = admNo, Roll = nextRoll, ActorName = actorName, Remarks = $"Converted to Permanent Student {admNo} (Roll #{nextRoll})" }));

                tran.Commit();
                return new EnrollStudentResult
                {
                    StudentId = studentId,
                    EnrollmentId = studentId,
                    AdmissionNumber = admNo,
                    EnrollmentNumber = admNo,
                    RollNumber = nextRoll,
                    FeeLedgerInvoiceNo = app.FeeInvoiceNumber,
                    PortalUsername = !string.IsNullOrWhiteSpace(app.Email) ? app.Email : admNo,
                    GeneratedPortalPassword = generatedPortalPassword
                };
            }
            catch { tran.Rollback(); throw; }
        }

        // ─── CONCURRENCY-SAFE COUNTERS & MAPPING HELPERS ────────────────────────
        private static async Task<string> NextDocNumInTranAsync(SqlConnection conn, SqlTransaction tran, Guid tenantId, string prefix, int year, int pad)
        {
            using var cmd = conn.CreateCommand();
            cmd.Transaction = tran;
            cmd.CommandText = @"
IF EXISTS (SELECT 1 FROM dbo.DocumentNumberCounters_DNC WITH (UPDLOCK, HOLDLOCK) WHERE DNC_TenantId=@T AND DNC_Prefix=@P AND DNC_Year=@Y)
BEGIN
    UPDATE dbo.DocumentNumberCounters_DNC SET DNC_LastNumber = DNC_LastNumber + 1 WHERE DNC_TenantId=@T AND DNC_Prefix=@P AND DNC_Year=@Y;
    SELECT DNC_LastNumber FROM dbo.DocumentNumberCounters_DNC WHERE DNC_TenantId=@T AND DNC_Prefix=@P AND DNC_Year=@Y;
END
ELSE
BEGIN
    INSERT INTO dbo.DocumentNumberCounters_DNC (DNC_TenantId, DNC_Prefix, DNC_Year, DNC_LastNumber) VALUES (@T, @P, @Y, 1);
    SELECT 1;
END";
            cmd.Parameters.Add("@T", SqlDbType.UniqueIdentifier).Value = tenantId;
            cmd.Parameters.Add("@P", SqlDbType.NVarChar, 20).Value = prefix;
            cmd.Parameters.Add("@Y", SqlDbType.Int).Value = year;
            int seq = Convert.ToInt32(await cmd.ExecuteScalarAsync());
            return $"{prefix}-{year}-{seq.ToString($"D{pad}")}";
        }

        private static async Task<string> NextAdmissionNumInTranAsync(SqlConnection conn, SqlTransaction tran, Guid tenantId, int year)
        {
            using var cmd = conn.CreateCommand();
            cmd.Transaction = tran;
            cmd.CommandText = @"
IF EXISTS (SELECT 1 FROM dbo.AdmissionNumberCounters_ANC WITH (UPDLOCK, HOLDLOCK) WHERE ANC_TenantId=@T AND ANC_Year=@Y)
BEGIN
    UPDATE dbo.AdmissionNumberCounters_ANC SET ANC_LastNumber = ANC_LastNumber + 1 WHERE ANC_TenantId=@T AND ANC_Year=@Y;
    SELECT ANC_LastNumber FROM dbo.AdmissionNumberCounters_ANC WHERE ANC_TenantId=@T AND ANC_Year=@Y;
END
ELSE
BEGIN
    INSERT INTO dbo.AdmissionNumberCounters_ANC (ANC_TenantId, ANC_Year, ANC_LastNumber) VALUES (@T, @Y, 1);
    SELECT 1;
END";
            cmd.Parameters.Add("@T", SqlDbType.UniqueIdentifier).Value = tenantId;
            cmd.Parameters.Add("@Y", SqlDbType.Int).Value = year;
            int seq = Convert.ToInt32(await cmd.ExecuteScalarAsync());
            return $"ADM-{year}-{seq:D4}";
        }

        private static async Task InsertAuditInTranAsync(SqlConnection conn, SqlTransaction tran, Guid tenantId, Guid userId, string action, string entity, Guid entityId, string? oldVal, string newVal)
        {
            static string? EnsureJson(string? val)
            {
                if (val == null) return null;
                var trimmed = val.TrimStart();
                return (trimmed.StartsWith('{') || trimmed.StartsWith('[')) ? val : JsonSerializer.Serialize(new { Value = val });
            }

            using var cmd = conn.CreateCommand();
            cmd.Transaction = tran;
            cmd.CommandText = "INSERT INTO dbo.AuditLogs_AL (AL_Id, AL_TenantId, AL_UserId, AL_Action, AL_EntityType, AL_EntityId, AL_OldValues, AL_NewValues) VALUES (NEWID(), @T, @U, @A, @Et, @Eid, @Old, @New);";
            cmd.Parameters.Add("@T", SqlDbType.UniqueIdentifier).Value = tenantId;
            cmd.Parameters.Add("@U", SqlDbType.UniqueIdentifier).Value = userId == Guid.Empty ? DBNull.Value : userId;
            cmd.Parameters.Add("@A", SqlDbType.NVarChar, 100).Value = action;
            cmd.Parameters.Add("@Et", SqlDbType.NVarChar, 100).Value = entity;
            cmd.Parameters.Add("@Eid", SqlDbType.UniqueIdentifier).Value = entityId;
            cmd.Parameters.Add("@Old", SqlDbType.NVarChar, -1).Value = (object?)EnsureJson(oldVal) ?? DBNull.Value;
            cmd.Parameters.Add("@New", SqlDbType.NVarChar, -1).Value = EnsureJson(newVal) ?? "{}";
            await cmd.ExecuteNonQueryAsync();
        }

        private static StudentApplication MapApplication(SqlDataReader r)
        {
            var cols = new HashSet<string>(Enumerable.Range(0, r.FieldCount).Select(r.GetName), StringComparer.OrdinalIgnoreCase);
            var app = new StudentApplication
            {
                Id = (Guid)r["AA_Id"],
                TenantId = (Guid)r["AA_TenantId"],
                BranchId = r["AA_BranchId"] as Guid? ?? Guid.Empty,
                ApplicationNo = r["AA_ApplicationNumber"].ToString() ?? string.Empty,
                AcademicSessionId = r["AA_AcademicYearId"] as Guid?,
                SessionName = cols.Contains("SessionName") ? r["SessionName"] as string : null,
                AdmissionType = AdmissionStatusStateMachine.ParseAdmissionType(r["AA_AdmissionType"] as string),
                ExistingStudentId = r["AA_ExistingStudentId"] as Guid?,
                ExistingStudentCode = cols.Contains("ExistingStuCode") ? r["ExistingStuCode"] as string : null,
                ClassAppliedId = r["AA_ClassId"] as Guid? ?? r["AA_CourseId"] as Guid?,
                ClassName = cols.Contains("CourseName") ? r["CourseName"] as string : null,
                PreferredSectionId = r["AA_BatchId"] as Guid? ?? r["AA_SectionId"] as Guid?,
                SectionName = cols.Contains("SectionName") ? r["SectionName"] as string : null,
                FirstName = r["AA_FirstName"].ToString() ?? string.Empty,
                MiddleName = r["AA_MiddleName"] as string,
                LastName = r["AA_LastName"] as string ?? string.Empty,
                DateOfBirth = r["AA_DateOfBirth"] as DateTime?,
                Gender = r["AA_Gender"] as string,
                Email = r["AA_Email"] as string,
                Phone = r["AA_Phone"] as string,
                AlternatePhone = r["AA_AlternatePhone"] as string,
                BloodGroup = r["AA_BloodGroup"] as string,
                Category = r["AA_Category"] as string,
                Nationality = r["AA_Nationality"] as string,
                Religion = r["AA_Religion"] as string,
                AadhaarNumber = r["AA_AadhaarNumber"] as string,
                MotherTongue = r["AA_MotherTongue"] as string,
                SecondLanguage = r["AA_SecondLanguage"] as string,
                PhotoUrl = r["AA_PhotoPath"] as string,
                FatherName = r["AA_FatherName"] as string,
                FatherPhone = r["AA_FatherPhone"] as string,
                FatherEmail = r["AA_FatherEmail"] as string,
                FatherOccupation = r["AA_FatherOccupation"] as string,
                MotherName = r["AA_MotherName"] as string,
                MotherPhone = r["AA_MotherPhone"] as string,
                MotherEmail = r["AA_MotherEmail"] as string,
                MotherOccupation = r["AA_MotherOccupation"] as string,
                GuardianName = r["AA_GuardianName"] as string,
                GuardianRelation = r["AA_GuardianRelation"] as string,
                GuardianPhone = r["AA_GuardianPhone"] as string,
                GuardianEmail = r["AA_GuardianEmail"] as string,
                EmergencyContactName = r["AA_EmergencyContactName"] as string,
                EmergencyContactPhone = r["AA_EmergencyContactPhone"] as string,
                EmergencyRelation = r["AA_EmergencyRelation"] as string,
                AddressLine1 = r["AA_CurrentAddress"] as string,
                City = r["AA_CurrentCity"] as string,
                District = r["AA_CurrentDistrict"] as string,
                State = r["AA_CurrentState"] as string,
                PostalCode = r["AA_CurrentPinCode"] as string,
                Country = r["AA_CurrentCountry"] as string,
                PermAddressLine1 = r["AA_PermanentAddress"] as string,
                PermCity = r["AA_PermanentCity"] as string,
                PermDistrict = r["AA_PermanentDistrict"] as string,
                PermState = r["AA_PermanentState"] as string,
                PermPostalCode = r["AA_PermanentPinCode"] as string,
                PermCountry = r["AA_PermanentCountry"] as string,
                PreviousSchool = r["AA_PreviousSchoolName"] as string,
                PreviousBoard = r["AA_PreviousBoard"] as string,
                PreviousGrade = r["AA_PreviousClass"] as string,
                PreviousMarks = r["AA_PreviousMarks"] as decimal?,
                TransferCertificateNo = r["AA_TransferCertificateNo"] as string,
                TransferCertificateDate = r["AA_TransferCertificateDate"] as DateTime?,
                Medium = r["AA_Medium"] as string,
                Stream = r["AA_Stream"] as string,
                ElectiveSubjects = r["AA_ElectiveSubjects"] as string,
                RequiresTransport = r["AA_TransportRequired"] != DBNull.Value && Convert.ToBoolean(r["AA_TransportRequired"]),
                RequiresHostel = r["AA_HostelRequired"] != DBNull.Value && Convert.ToBoolean(r["AA_HostelRequired"]),
                HasSibling = r["AA_HasSibling"] != DBNull.Value && Convert.ToBoolean(r["AA_HasSibling"]),
                SiblingStudentId = r["AA_SiblingStudentId"] as Guid?,
                MedicalConditions = r["AA_MedicalConditions"] as string,
                Status = AdmissionStatusStateMachine.Parse(r["AA_Status"] as string),
                SubmittedAt = r["AA_SubmittedAt"] as DateTime?,
                RecommendedByName = r["AA_RecommendedBy"] as string,
                DecidedBy = r["AA_ReviewedBy"] as Guid?,
                DecidedAt = r["AA_ReviewedAt"] as DateTime?,
                NotesText = r["AA_Notes"] as string,
                DecisionRemarks = r["AA_DecisionRemarks"] as string,
                RequestedDocumentsMessage = r["AA_Status"].ToString()?.Equals("DOCUMENTS_PENDING", StringComparison.OrdinalIgnoreCase) == true ? r["AA_Notes"] as string : null,
                IsWaitingList = r["AA_IsWaitingList"] != DBNull.Value && Convert.ToBoolean(r["AA_IsWaitingList"]),
                EnrolledStudentId = r["AA_AdmittedStudentId"] as Guid?,
                EnrolledStudentAdmissionNo = cols.Contains("EnrolledStuAdmNo") ? r["EnrolledStuAdmNo"] as string : null,
                FeeInvoiceId = cols.Contains("FeeInvoiceId") ? r["FeeInvoiceId"] as Guid? : null,
                FeeInvoiceNumber = cols.Contains("FeeInvoiceNumber") ? r["FeeInvoiceNumber"] as string : null,
                FeeInvoiceStatus = cols.Contains("FeeInvoiceStatus") ? r["FeeInvoiceStatus"] as string : null,
                FeeStructureId = cols.Contains("FeeStructureId") ? r["FeeStructureId"] as Guid? : null,
                FeeStructureName = cols.Contains("FeeName") ? r["FeeName"] as string : null,
                GrossAmount = cols.Contains("GrossAmount") ? Convert.ToDecimal(r["GrossAmount"]) : 0m,
                DiscountAmount = cols.Contains("DiscountAmount") ? Convert.ToDecimal(r["DiscountAmount"]) : 0m,
                TaxAmount = cols.Contains("TaxAmount") ? Convert.ToDecimal(r["TaxAmount"]) : 0m,
                NetPayableAmount = cols.Contains("NetPayableAmount") ? Convert.ToDecimal(r["NetPayableAmount"]) : 0m,
                AdmissionPayableAmount = cols.Contains("NetPayableAmount") ? Convert.ToDecimal(r["NetPayableAmount"]) : 0m,
                PaidAmount = cols.Contains("PaidAmount") ? Convert.ToDecimal(r["PaidAmount"]) : 0m,
                WindowId = r["AA_AdmissionWindowId"] as Guid?,
                WindowOverrideUsed = !string.IsNullOrWhiteSpace(r["AA_AdmissionOverrideReason"] as string),
                WindowOverrideReason = r["AA_AdmissionOverrideReason"] as string,
                CreatedAt = Convert.ToDateTime(r["AA_CreatedAt"])
            };

            app.SameAsCurrentAddress = string.Equals(app.AddressLine1, app.PermAddressLine1, StringComparison.OrdinalIgnoreCase);

            // Preserve the 6 raw document URLs right into Documents collection for HydrateChildren
            app.Documents = BuildChecklistFromRow(
                app,
                new Dictionary<string, (DocumentReviewStatus, string?, DateTime)>(),
                r["AA_BirthCertificateURL"] as string,
                r["AA_AadhaarCardURL"] as string,
                r["AA_PreviousSchoolMarksheetURL"] as string,
                r["AA_TransferCertificateURL"] as string,
                r["AA_CasteCertificateURL"] as string);

            return app;
        }
    }
}
