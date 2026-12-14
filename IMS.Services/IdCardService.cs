using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using IMS.DAL.Interfaces;
using IMS.Models.IdCard;
using IMS.Services.IdCard;
using IMS.Services.Interfaces;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.Extensions.Logging;

namespace IMS.Services
{
    public class IdCardService : IIdCardService
    {
        public const int BackgroundQueueThreshold = 40;

        private readonly IIdCardDAL _dal;
        private readonly IdCardPdfRenderer _renderer;
        private readonly IIdCardBackgroundQueue? _queue;
        private readonly ILogger<IdCardService> _logger;
        private readonly string _webRootPath;
        private readonly string _privateStorageRoot;

        public IdCardService(
            IIdCardDAL dal,
            IdCardPdfRenderer renderer,
            ILogger<IdCardService> logger,
            IIdCardBackgroundQueue? queue = null,
            string? webRootPath = null,
            string? privateStorageRoot = null)
        {
            _dal = dal;
            _renderer = renderer;
            _queue = queue;
            _logger = logger;

            var baseDir = Directory.GetCurrentDirectory();
            _webRootPath = !string.IsNullOrWhiteSpace(webRootPath)
                ? webRootPath
                : Path.Combine(baseDir, "wwwroot");
            _privateStorageRoot = !string.IsNullOrWhiteSpace(privateStorageRoot)
                ? privateStorageRoot
                : Path.Combine(baseDir, "App_Data", "idcards");
        }

        public async Task<IdCardUserContext> BuildUserContextAsync(
            Guid tenantId, Guid userId, string? userName,
            bool isAdmin, bool canManageTemplates, bool canPrint, bool canReprint, bool canViewHistory,
            bool isTeacher, bool isStudentOrGuardian)
        {
            var ctx = new IdCardUserContext
            {
                UserId = userId,
                UserName = userName,
                IsAdmin = isAdmin,
                CanManageTemplates = isAdmin || (!isStudentOrGuardian && canManageTemplates),
                CanPrint = isAdmin || (!isStudentOrGuardian && canPrint),
                CanReprint = isAdmin || (!isStudentOrGuardian && canReprint),
                CanViewHistory = isAdmin || (!isStudentOrGuardian && canViewHistory),
                IsTeacher = !isAdmin && isTeacher,
                IsStudentOrGuardian = !isAdmin && isStudentOrGuardian
            };

            if (ctx.IsTeacher && userId != Guid.Empty)
            {
                var scope = await _dal.GetTeacherClassScopeAsync(tenantId, userId);
                ctx.TeacherId = scope.TeacherId;
                ctx.AssignedClassTeacherBatchIds = scope.AssignedBatchIds;
            }

            return ctx;
        }

        public Task<IdCardSchoolProfile> GetSchoolProfileAsync(Guid tenantId) =>
            _dal.GetSchoolProfileAsync(tenantId);

        public async Task<IdCardIndexPageViewModel> GetIndexPageModelAsync(
            Guid tenantId, string cardType, IdCardUserContext user, Guid? sessionId = null)
        {
            var normalizedType = NormalizeCardType(cardType);
            if (user.IsTeacher && normalizedType == IdCardCardTypes.Staff)
                normalizedType = IdCardCardTypes.Student;

            var lookups = await _dal.GetFilterLookupsAsync(tenantId, sessionId);
            var selectedAy = sessionId ?? lookups.Sessions.FirstOrDefault(s => s.IsCurrent).Id;
            if (selectedAy == Guid.Empty && lookups.Sessions.Count > 0)
                selectedAy = lookups.Sessions[0].Id;

            var templates = await _dal.GetTemplatesAsync(tenantId, normalizedType, activeOnly: true);
            var (portalEnabled, _) = await _dal.GetSettingsAsync(tenantId);

            var batches = lookups.Batches;
            if (user.IsTeacher && user.AssignedClassTeacherBatchIds.Count > 0)
                batches = batches.Where(b => user.AssignedClassTeacherBatchIds.Contains(b.Id)).ToList();

            return new IdCardIndexPageViewModel
            {
                CardType = normalizedType,
                SelectedAcademicYearId = selectedAy == Guid.Empty ? null : selectedAy,
                StudentPortalEnabled = portalEnabled,
                SessionOptions = lookups.Sessions.Select(s => new SelectListItem
                {
                    Value = s.Id.ToString(),
                    Text = $"{s.Name} (Valid thru {s.EndDate:dd MMM yyyy})",
                    Selected = s.Id == selectedAy
                }).ToList(),
                ClassOptions = lookups.Courses.Select(c => new SelectListItem { Value = c.Id.ToString(), Text = c.Name }).ToList(),
                BatchSectionOptions = batches.Select(b => new SelectListItem { Value = b.Id.ToString(), Text = b.Name }).ToList(),
                StreamOptions = lookups.Streams.Select(s => new SelectListItem { Value = s, Text = s }).ToList(),
                TransportRouteOptions = lookups.TransportRoutes.Select(t => new SelectListItem { Value = t.Id.ToString(), Text = t.Name }).ToList(),
                DepartmentOptions = lookups.Departments.Select(d => new SelectListItem { Value = d, Text = d }).ToList(),
                Templates = templates,
                UserContext = user
            };
        }

        public Task<List<IdCardTemplate>> GetTemplatesAsync(Guid tenantId, string? cardType = null, bool activeOnly = false)
            => _dal.GetTemplatesAsync(tenantId, cardType, activeOnly);

        public Task<IdCardTemplate?> GetTemplateByIdAsync(Guid tenantId, Guid templateId)
            => _dal.GetTemplateByIdAsync(tenantId, templateId);

        public async Task<(bool Success, string Message, Guid Id)> SaveTemplateAsync(
            Guid tenantId, IdCardTemplateSaveRequest request, Guid userId)
        {
            if (string.IsNullOrWhiteSpace(request.ICT_Name))
                return (false, "Template name is required.", Guid.Empty);

            var cardType = NormalizeCardType(request.ICT_CardType);
            var orientation = string.Equals(request.ICT_Orientation, "Portrait", StringComparison.OrdinalIgnoreCase)
                ? "Portrait" : "Landscape";

            if (request.ICT_WidthMm < 40 || request.ICT_WidthMm > 210 || request.ICT_HeightMm < 40 || request.ICT_HeightMm > 297)
                return (false, "Card dimensions must be between 40 mm and 210x297 mm.", Guid.Empty);

            var (frontOk, sanitizedFront, frontErr) = ValidateAndSanitizeLayoutJson(request.ICT_FrontLayoutJson, true);
            if (!frontOk) return (false, frontErr ?? "Front layout JSON is invalid.", Guid.Empty);

            string? sanitizedBack = null;
            if (!string.IsNullOrWhiteSpace(request.ICT_BackLayoutJson))
            {
                var (backOk, cleanBack, backErr) = ValidateAndSanitizeLayoutJson(request.ICT_BackLayoutJson, false);
                if (!backOk) return (false, backErr ?? "Back layout JSON is invalid.", Guid.Empty);
                sanitizedBack = cleanBack;
            }

            if (ContainsUnsafePath(request.ICT_FrontBgUrl) || ContainsUnsafePath(request.ICT_BackBgUrl) ||
                ContainsUnsafePath(request.ICT_LogoUrl) || ContainsUnsafePath(request.ICT_SignatureUrl))
            {
                return (false, "Invalid asset path detected in template.", Guid.Empty);
            }

            var entity = new IdCardTemplate
            {
                ICT_Id = request.ICT_Id ?? Guid.Empty,
                ICT_TenantId = tenantId,
                ICT_Name = SanitizePlainText(request.ICT_Name, 150),
                ICT_CardType = cardType,
                ICT_Orientation = orientation,
                ICT_WidthMm = request.ICT_WidthMm,
                ICT_HeightMm = request.ICT_HeightMm,
                ICT_FrontLayoutJson = sanitizedFront,
                ICT_BackLayoutJson = sanitizedBack,
                ICT_FrontBgUrl = NormalizeSafeAssetUrl(request.ICT_FrontBgUrl),
                ICT_BackBgUrl = NormalizeSafeAssetUrl(request.ICT_BackBgUrl),
                ICT_LogoUrl = NormalizeSafeAssetUrl(request.ICT_LogoUrl),
                ICT_SignatureUrl = NormalizeSafeAssetUrl(request.ICT_SignatureUrl),
                ICT_IsDefault = request.ICT_IsDefault && request.ICT_IsActive,
                ICT_IsActive = request.ICT_IsActive
            };

            var id = await _dal.SaveTemplateAsync(entity, userId);
            return (true, $"Template \"{entity.ICT_Name}\" saved successfully.", id);
        }

        public async Task<(bool Success, string Message, Guid Id)> CloneTemplateAsync(
            Guid tenantId, Guid sourceTemplateId, Guid userId)
        {
            var src = await _dal.GetTemplateByIdAsync(tenantId, sourceTemplateId);
            if (src == null) return (false, "Source template not found.", Guid.Empty);

            var clone = new IdCardTemplate
            {
                ICT_Id = Guid.NewGuid(),
                ICT_TenantId = tenantId,
                ICT_Name = $"{src.ICT_Name} (Copy)".Length > 145 ? $"{src.ICT_Name[..135]} (Copy)" : $"{src.ICT_Name} (Copy)",
                ICT_CardType = src.ICT_CardType,
                ICT_Orientation = src.ICT_Orientation,
                ICT_WidthMm = src.ICT_WidthMm,
                ICT_HeightMm = src.ICT_HeightMm,
                ICT_FrontLayoutJson = src.ICT_FrontLayoutJson,
                ICT_BackLayoutJson = src.ICT_BackLayoutJson,
                ICT_FrontBgUrl = src.ICT_FrontBgUrl,
                ICT_BackBgUrl = src.ICT_BackBgUrl,
                ICT_LogoUrl = src.ICT_LogoUrl,
                ICT_SignatureUrl = src.ICT_SignatureUrl,
                ICT_IsDefault = false,
                ICT_IsActive = true
            };

            var id = await _dal.SaveTemplateAsync(clone, userId);
            return (true, $"Template cloned as \"{clone.ICT_Name}\".", id);
        }

        public async Task<(bool Success, string Message)> SetDefaultTemplateAsync(Guid tenantId, Guid templateId, Guid userId)
        {
            var ok = await _dal.SetDefaultTemplateAsync(tenantId, templateId, userId);
            return ok ? (true, "Default ID card template updated successfully.") : (false, "Template not found.");
        }

        public async Task<(bool Success, string Message)> ToggleTemplateStatusAsync(Guid tenantId, Guid templateId, bool isActive, Guid userId)
        {
            var ok = await _dal.ToggleTemplateStatusAsync(tenantId, templateId, isActive, userId);
            return ok
                ? (true, isActive ? "Template activated successfully." : "Template deactivated successfully.")
                : (false, "Template not found.");
        }

        public async Task<(bool Success, string Message)> DeleteTemplateAsync(Guid tenantId, Guid templateId, Guid userId)
        {
            var existing = await _dal.GetTemplateByIdAsync(tenantId, templateId);
            if (existing == null) return (false, "Template not found.");
            if (existing.ICT_IsDefault) return (false, "Cannot delete the default template. Set another template as default first.");

            var ok = await _dal.DeleteTemplateAsync(tenantId, templateId, userId);
            return ok ? (true, "Template deleted successfully.") : (false, "Failed to delete template.");
        }

        public async Task<(bool Success, string Message, string? Url)> UploadTemplateAssetAsync(
            Guid tenantId, Stream fileStream, string fileName, long length, string assetKind)
        {
            var (cleanBytes, error) = _renderer.ValidateAndSanitizeImageUpload(fileStream, fileName, length);
            if (cleanBytes == null)
                return (false, error ?? "Invalid image file.", null);

            var ext = Path.GetExtension(fileName)?.ToLowerInvariant();
            if (ext is not (".png" or ".jpg" or ".jpeg")) ext = ".jpg";
            var prefix = SanitizePlainText(assetKind, 20).ToLowerInvariant();
            if (string.IsNullOrWhiteSpace(prefix)) prefix = "asset";

            var folder = Path.Combine(_webRootPath, "uploads", "idcards", "assets", tenantId.ToString("N"));
            Directory.CreateDirectory(folder);
            var safeName = $"{prefix}_{Guid.NewGuid():N}{ext}";
            var fullPath = Path.Combine(folder, safeName);
            await File.WriteAllBytesAsync(fullPath, cleanBytes);

            return (true, "Image uploaded and sanitized successfully.", $"/uploads/idcards/assets/{tenantId:N}/{safeName}");
        }

        public async Task<byte[]?> PreviewTemplatePdfAsync(Guid tenantId, Guid templateId, Guid? samplePersonId, string verifyBaseUrl)
        {
            var template = await _dal.GetTemplateByIdAsync(tenantId, templateId);
            if (template == null) return null;

            var school = await _dal.GetSchoolProfileAsync(tenantId);
            IdCardPersonRow? sample = null;
            if (samplePersonId.HasValue && samplePersonId.Value != Guid.Empty)
            {
                var found = await _dal.GetPeopleByIdsAsync(tenantId, template.ICT_CardType, null, new[] { samplePersonId.Value });
                sample = found.FirstOrDefault();
            }

            if (sample == null)
            {
                var list = await _dal.GetPeopleForSelectionAsync(tenantId, new IdCardSelectionFilter
                {
                    CardType = template.ICT_CardType,
                    StatusFilter = "Active"
                });
                sample = list.FirstOrDefault(x => !x.IsPhotoMissing) ?? list.FirstOrDefault();
            }

            sample ??= BuildFallbackSamplePerson(template.ICT_CardType);
            var issue = DateTime.UtcNow.Date;
            var validUntil = sample.SessionEndDate ?? new DateTime(issue.Year, 12, 31);
            var previewItem = new IdCardRenderItem
            {
                Person = sample,
                Record = new IdCardPrintRecord
                {
                    ICP_Id = Guid.NewGuid(),
                    ICP_CardNumber = "IDC-PREVIEW-001",
                    ICP_VerifyToken = "PREVIEW-ONLY-TOKEN",
                    ICP_IssueDate = issue,
                    ICP_ValidUntil = validUntil
                }
            };

            return _renderer.RenderSinglePdf(
                new[] { previewItem }, template, school,
                IdCardSides.Both, IdCardPaperLayouts.SingleCr80, false, 0m, verifyBaseUrl, _webRootPath);
        }

        public async Task<(bool Allowed, string Message, byte[]? PdfBytes)> PreviewSelectedAsync(
            Guid tenantId, string cardType, Guid templateId, Guid? academicYearId, List<Guid> personIds,
            string sideMode, string paperLayout, bool cropMarks, IdCardUserContext user, string verifyBaseUrl)
        {
            if (user.IsStudentOrGuardian ||
                (!user.IsAdmin && !user.CanPrint && (!user.IsTeacher || user.AssignedClassTeacherBatchIds.Count == 0)))
            {
                return (false, "You do not have permission to preview ID cards.", null);
            }

            var normalizedType = NormalizeCardType(cardType);
            if (user.IsTeacher && normalizedType != IdCardCardTypes.Student)
                return (false, "Teachers may only preview student ID cards in their assigned class teacher section.", null);

            var teacherScope = user.IsTeacher ? user.AssignedClassTeacherBatchIds : null;
            var people = await _dal.GetPeopleByIdsAsync(tenantId, normalizedType, academicYearId, personIds.Take(10).ToList(), teacherScope);
            if (people.Count == 0) return (true, "No matching records found for preview.", null);

            var tpl = templateId != Guid.Empty
                ? await _dal.GetTemplateByIdAsync(tenantId, templateId)
                : await _dal.GetDefaultTemplateAsync(tenantId, normalizedType);
            if (tpl == null) return (true, "Template not found.", null);

            var school = await _dal.GetSchoolProfileAsync(tenantId);
            var end = await _dal.GetAcademicYearEndDateAsync(tenantId, academicYearId) ?? DateTime.UtcNow.AddYears(1);
            var renderItems = people.Select((p, idx) => new IdCardRenderItem
            {
                Person = p,
                Record = new IdCardPrintRecord
                {
                    ICP_Id = Guid.NewGuid(),
                    ICP_CardNumber = $"PREVIEW-{(idx + 1):D3}",
                    ICP_VerifyToken = $"PREVIEW-{idx + 1}",
                    ICP_IssueDate = DateTime.UtcNow.Date,
                    ICP_ValidUntil = end.Date
                }
            }).ToList();

            var bytes = _renderer.RenderSinglePdf(renderItems, tpl, school, NormalizeSide(sideMode), NormalizePaperLayout(paperLayout), cropMarks, 2m, verifyBaseUrl, _webRootPath);
            return (true, string.Empty, bytes);
        }

        public async Task<(List<IdCardPrintLog> Logs, List<(Guid Id, string Name, DateTime EndDate, bool IsCurrent)> Sessions)> GetHistoryPageDataAsync(
            Guid tenantId, IdCardHistoryFilter filter)
        {
            var logs = await _dal.GetPrintHistoryAsync(tenantId, filter);
            var lookups = await _dal.GetFilterLookupsAsync(tenantId, filter?.AcademicYearId);
            return (logs, lookups.Sessions);
        }

        public async Task<(bool Allowed, string Message, List<IdCardPersonRow> Rows)> SearchPeopleAsync(
            Guid tenantId, IdCardSelectionFilter filter, IdCardUserContext user)
        {
            if (user.IsStudentOrGuardian)
                return (false, "You do not have permission to access bulk ID card selection.", new());

            var cardType = NormalizeCardType(filter.CardType);
            filter.CardType = cardType;

            if (!user.IsAdmin)
            {
                if (user.IsTeacher)
                {
                    if (cardType != IdCardCardTypes.Student || user.AssignedClassTeacherBatchIds.Count == 0)
                        return (false, "Teachers may only access ID cards for their assigned class teacher section.", new());
                }
                else if (!user.CanPrint)
                {
                    return (false, "You do not have permission to view or print ID cards.", new());
                }
            }

            var teacherScope = user.IsTeacher ? user.AssignedClassTeacherBatchIds : null;
            var rows = await _dal.GetPeopleForSelectionAsync(tenantId, filter, teacherScope);
            return (true, string.Empty, rows);
        }

        public async Task<IdCardGenerateResult> GenerateBatchAsync(
            Guid tenantId, IdCardBatchGenerateRequest request, IdCardUserContext user, string verifyBaseUrl)
        {
            try
            {
                if (user.IsStudentOrGuardian)
                    return Fail(403, "You do not have permission to generate ID cards.");

                var cardType = NormalizeCardType(request.CardType);
                if (!user.IsAdmin)
                {
                    if (user.IsTeacher)
                    {
                        if (cardType != IdCardCardTypes.Student || user.AssignedClassTeacherBatchIds.Count == 0)
                            return Fail(403, "Teachers may only print ID cards for their assigned class teacher section.");
                    }
                    else if (!user.CanPrint)
                    {
                        return Fail(403, "You do not have permission (idcard.print) to print ID cards.");
                    }
                }

                if (request.PersonIds == null || request.PersonIds.Count == 0)
                    return Fail(400, "Please select at least one person to generate ID cards.");

                var distinctIds = request.PersonIds.Distinct().ToList();
                var template = request.TemplateId != Guid.Empty
                    ? await _dal.GetTemplateByIdAsync(tenantId, request.TemplateId)
                    : await _dal.GetDefaultTemplateAsync(tenantId, cardType);

                if (template == null || !template.ICT_IsActive || !string.Equals(template.ICT_CardType, cardType, StringComparison.OrdinalIgnoreCase))
                    return Fail(400, "Selected ID card template is missing or inactive for this card type.");

                var teacherScope = user.IsTeacher ? user.AssignedClassTeacherBatchIds : null;
                var people = await _dal.GetPeopleByIdsAsync(tenantId, cardType, request.AcademicYearId, distinctIds, teacherScope);

                if (teacherScope != null && people.Count < distinctIds.Count)
                    return Fail(403, "One or more selected students are outside your assigned class teacher section.");

                if (people.Count == 0)
                    return Fail(404, "No matching records found for the selected IDs.");

                // 1. Block inactive / unenrolled students
                if (cardType == IdCardCardTypes.Student)
                {
                    var invalidStudents = people.Where(p => !p.HasActiveEnrollment).ToList();
                    if (invalidStudents.Count > 0)
                    {
                        var sampleNames = string.Join(", ", invalidStudents.Take(3).Select(x => x.FullName));
                        return Fail(422, $"Blocked: {invalidStudents.Count} student(s) do not have a valid active enrollment in the chosen session ({sampleNames}).");
                    }
                }
                else
                {
                    var inactiveStaff = people.Where(p => !p.HasActiveEnrollment).ToList();
                    if (inactiveStaff.Count > 0)
                        return Fail(422, $"Blocked: {inactiveStaff.Count} staff member(s) are inactive.");
                }

                // 2. Missing photo warning + skip decision
                var missingPhotos = people.Count(p => p.IsPhotoMissing);
                if (missingPhotos > 0 && !request.ConfirmMissingPhoto)
                {
                    return new IdCardGenerateResult
                    {
                        Success = false,
                        RequiresConfirmation = true,
                        AlertType = "warning",
                        StatusCode = 200,
                        MissingPhotoCount = missingPhotos,
                        Message = $"{missingPhotos} selected {(cardType == IdCardCardTypes.Student ? "student(s)" : "staff member(s)")} have no photo. Continue without them?"
                    };
                }

                var skippedPeople = request.SkipMissingPhoto
                    ? people.Where(p => p.IsPhotoMissing).ToList()
                    : new List<IdCardPersonRow>();

                var printablePeople = request.SkipMissingPhoto
                    ? people.Where(p => !p.IsPhotoMissing).ToList()
                    : people;

                if (printablePeople.Count == 0)
                    return Fail(422, "All selected records were skipped because photos are missing. No cards were issued.");

                // 3. Reprint detection + permission + mandatory reason
                int reprintPeopleCount = printablePeople.Count(p => p.PriorPrintCount > 0);
                var reason = (request.Reason ?? IdCardReasons.New).Trim().ToLowerInvariant();
                if (!IdCardReasons.Allowed.Contains(reason))
                    return Fail(422, "Invalid print reason. Choose new, lost, damaged, or correction.");

                if (reprintPeopleCount > 0)
                {
                    if (!user.IsAdmin && !user.CanReprint)
                        return Fail(403, "You do not have permission (idcard.reprint) to reprint already-issued ID cards.");

                    if (!request.ConfirmReprint || reason == IdCardReasons.New)
                    {
                        return new IdCardGenerateResult
                        {
                            Success = false,
                            RequiresConfirmation = true,
                            AlertType = "warning",
                            StatusCode = 200,
                            ReprintCount = reprintPeopleCount,
                            Message = $"Card already issued for {reprintPeopleCount} person(s) in this session. Reprint reason is required."
                        };
                    }
                }

                // 4. Validity & issue date calculation
                var issueDate = (request.IssueDate ?? DateTime.UtcNow).Date;
                var sessionEnd = await _dal.GetAcademicYearEndDateAsync(tenantId, request.AcademicYearId);
                var validUntil = (request.ValidUntilOverride ?? sessionEnd ?? issueDate.AddYears(1)).Date;
                if (validUntil < issueDate)
                    return Fail(422, "Validity end date cannot be earlier than the issue date.");

                // 5. Build print records with deterministic card metadata + cryptographic HMAC verify token
                var (_, verifyKey) = await _dal.GetSettingsAsync(tenantId);
                var school = await _dal.GetSchoolProfileAsync(tenantId);

                var records = new List<IdCardPrintRecord>(printablePeople.Count);
                foreach (var p in printablePeople)
                {
                    var cardId = Guid.NewGuid();
                    var snapshotJson = JsonSerializer.Serialize(new
                    {
                        p.FullName,
                        p.PrimaryCode,
                        ClassOrDesignation = p.CardType == IdCardCardTypes.Staff
                            ? $"{p.DesignationName ?? "Staff"} ({p.DepartmentName ?? "-"})"
                            : $"{p.ClassName}{(string.IsNullOrWhiteSpace(p.SectionName) ? "" : " - " + p.SectionName)}",
                        p.SessionName,
                        SchoolName = school.SchoolName
                    });

                    records.Add(new IdCardPrintRecord
                    {
                        ICP_Id = cardId,
                        ICP_TenantId = tenantId,
                        ICP_CardType = cardType,
                        ICP_PersonId = p.PersonId,
                        ICP_PersonSource = p.PersonSource,
                        ICP_AcademicYearId = request.AcademicYearId ?? p.AcademicYearId,
                        ICP_VerifyToken = GenerateSignedVerifyToken(cardId, verifyKey),
                        ICP_IssueDate = issueDate,
                        ICP_ValidUntil = validUntil,
                        ICP_ReprintCount = p.PriorPrintCount > 0 ? p.PriorPrintCount + 1 : 0,
                        ICP_Reason = p.PriorPrintCount > 0 && reason == IdCardReasons.New ? IdCardReasons.Lost : reason,
                        ICP_ReasonRemarks = SanitizePlainText(request.ReasonRemarks, 450),
                        ICP_Status = "Generated",
                        ICP_SnapshotJson = snapshotJson
                    });
                }

                bool queueAsync = printablePeople.Count > BackgroundQueueThreshold && _queue != null;

                var batchLog = new IdCardPrintLog
                {
                    ICPL_Id = Guid.NewGuid(),
                    ICPL_TenantId = tenantId,
                    ICPL_CardType = cardType,
                    ICPL_TemplateId = template.ICT_Id,
                    ICPL_AcademicYearId = request.AcademicYearId,
                    ICPL_PrintedBy = user.UserId == Guid.Empty ? null : user.UserId,
                    ICPL_PrintedByName = user.UserName ?? "Administrator",
                    ICPL_RequestedCount = printablePeople.Count,
                    ICPL_ProcessedCount = queueAsync ? 0 : printablePeople.Count,
                    ICPL_SkippedCount = skippedPeople.Count,
                    ICPL_FiltersJson = request.FiltersSummaryJson,
                    ICPL_OptionsJson = JsonSerializer.Serialize(new
                    {
                        request.SideMode,
                        request.PaperLayout,
                        request.IncludeCropMarks,
                        request.BleedMm,
                        Reason = reason,
                        IssueDate = issueDate.ToString("yyyy-MM-dd"),
                        ValidUntil = validUntil.ToString("yyyy-MM-dd")
                    }),
                    ICPL_Status = queueAsync ? "Pending" : "Processing"
                };

                var (batchId, batchCode, savedRecords, invoicesCreated) = await _dal.CreatePrintBatchAsync(
                    tenantId, batchLog, records, request.ApplyReprintFee, user.UserId == Guid.Empty ? null : user.UserId);

                if (queueAsync && _queue != null)
                {
                    await _queue.EnqueueAsync(new IdCardQueueWorkItem(tenantId, batchId, verifyBaseUrl));
                    return new IdCardGenerateResult
                    {
                        Success = true,
                        AlertType = "info",
                        StatusCode = 202,
                        BatchId = batchId,
                        BatchCode = batchCode,
                        IsQueued = true,
                        GeneratedCount = savedRecords.Count,
                        SkippedCount = skippedPeople.Count,
                        MissingPhotoCount = missingPhotos,
                        ReprintCount = reprintPeopleCount,
                        ReprintFeeInvoicesCreated = invoicesCreated,
                        Message = $"Large batch ({savedRecords.Count} ID cards) queued for background generation (Batch {batchCode})."
                    };
                }

                // Synchronous small/medium batch rendering to private storage
                var renderItems = BuildRenderItems(printablePeople, savedRecords);
                var relPath = _renderer.RenderBatchToStorage(
                    tenantId, batchId, renderItems, template, school,
                    NormalizeSide(request.SideMode), NormalizePaperLayout(request.PaperLayout),
                    request.IncludeCropMarks, request.BleedMm, verifyBaseUrl, _webRootPath, _privateStorageRoot);

                var mime = relPath.EndsWith(".zip", StringComparison.OrdinalIgnoreCase) ? "application/zip" : "application/pdf";
                await _dal.UpdateBatchProgressAsync(tenantId, batchId, "Completed", savedRecords.Count, skippedPeople.Count, relPath, mime, null, true);

                var dlUrl = await CreateDownloadTokenUrlAsync(tenantId, batchId);
                return new IdCardGenerateResult
                {
                    Success = true,
                    AlertType = "success",
                    StatusCode = 200,
                    BatchId = batchId,
                    BatchCode = batchCode,
                    IsQueued = false,
                    GeneratedCount = savedRecords.Count,
                    SkippedCount = skippedPeople.Count,
                    MissingPhotoCount = missingPhotos,
                    ReprintCount = reprintPeopleCount,
                    ReprintFeeInvoicesCreated = invoicesCreated,
                    DownloadTokenUrl = dlUrl,
                    Message = $"{savedRecords.Count} ID card{(savedRecords.Count == 1 ? "" : "s")} generated successfully."
                        + (skippedPeople.Count > 0 ? $" ({skippedPeople.Count} missing-photo record(s) skipped.)" : string.Empty)
                        + (invoicesCreated > 0 ? $" ({invoicesCreated} reprint fee invoice(s) posted.)" : string.Empty)
                };
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "ID card batch generation failed for tenant {TenantId}", tenantId);
                return Fail(500, "ID card generation failed. No cards were issued.");
            }
        }

        public async Task ProcessQueuedBatchAsync(Guid tenantId, Guid batchId, string verifyBaseUrl)
        {
            var log = await _dal.GetPrintLogByIdAsync(tenantId, batchId);
            if (log == null) return;

            try
            {
                await _dal.UpdateBatchProgressAsync(tenantId, batchId, "Processing", 0, log.ICPL_SkippedCount, null, null);

                var template = await _dal.GetTemplateByIdAsync(tenantId, log.ICPL_TemplateId);
                if (template == null) throw new InvalidOperationException("Template not found for batch.");

                var school = await _dal.GetSchoolProfileAsync(tenantId);
                var records = await _dal.GetBatchPrintRecordsAsync(tenantId, batchId);
                var personIds = records.Select(r => r.ICP_PersonId).Distinct().ToList();
                var people = await _dal.GetPeopleByIdsAsync(tenantId, log.ICPL_CardType, log.ICPL_AcademicYearId, personIds);

                var (sideMode, paperLayout, cropMarks, bleedMm) = ParseBatchOptions(log.ICPL_OptionsJson);
                var items = BuildRenderItems(people, records);

                var relPath = _renderer.RenderBatchToStorage(
                    tenantId, batchId, items, template, school,
                    sideMode, paperLayout, cropMarks, bleedMm, verifyBaseUrl, _webRootPath, _privateStorageRoot,
                    onChunkCompleted: count =>
                    {
                        _dal.UpdateBatchProgressAsync(tenantId, batchId, "Processing", count, log.ICPL_SkippedCount, null, null)
                            .GetAwaiter().GetResult();
                    });

                var mime = relPath.EndsWith(".zip", StringComparison.OrdinalIgnoreCase) ? "application/zip" : "application/pdf";
                await _dal.UpdateBatchProgressAsync(tenantId, batchId, "Completed", items.Count, log.ICPL_SkippedCount, relPath, mime, null, true);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Background ID card batch {BatchId} failed", batchId);
                await _dal.UpdateBatchProgressAsync(tenantId, batchId, "Failed", 0, log.ICPL_SkippedCount, null, null, "Generation failed in background worker.", true);
            }
        }

        public Task<IdCardPrintLog?> GetBatchStatusAsync(Guid tenantId, Guid batchId)
            => _dal.GetPrintLogByIdAsync(tenantId, batchId);

        public Task<List<IdCardPrintLog>> GetPrintHistoryAsync(Guid tenantId, IdCardHistoryFilter filter)
            => _dal.GetPrintHistoryAsync(tenantId, filter);

        public Task<List<IdCardPrintRecord>> GetBatchRecordsAsync(Guid tenantId, Guid batchId)
            => _dal.GetBatchPrintRecordsAsync(tenantId, batchId);

        public async Task<(bool Success, string Message)> MarkBatchPrintedAsync(Guid tenantId, Guid batchId, IdCardUserContext user)
        {
            if (user.IsStudentOrGuardian || (!user.IsAdmin && !user.CanPrint))
                return (false, "You do not have permission to mark batches as printed.");

            var ok = await _dal.MarkBatchPrintedAsync(tenantId, batchId, user.UserId);
            return ok ? (true, "Batch marked as Printed.") : (false, "Batch not found or not yet completed.");
        }

        public async Task<(bool Success, string Message)> CancelCardAsync(Guid tenantId, Guid printId, string reason, IdCardUserContext user)
        {
            if (user.IsStudentOrGuardian || (!user.IsAdmin && !user.CanReprint))
                return (false, "You do not have permission to cancel ID cards.");

            var ok = await _dal.CancelPrintRecordAsync(tenantId, printId, user.UserId, reason);
            return ok ? (true, "ID card cancelled and verification invalidated.") : (false, "Card not found or already cancelled.");
        }

        public async Task<string> CreateDownloadTokenUrlAsync(Guid tenantId, Guid batchId, TimeSpan? ttl = null)
        {
            var (_, key) = await _dal.GetSettingsAsync(tenantId);
            var exp = DateTimeOffset.UtcNow.Add(ttl ?? TimeSpan.FromHours(24)).ToUnixTimeSeconds();
            var sig = ComputeDownloadSig(tenantId, batchId, exp, key);
            var token = $"{exp}.{sig}";
            return $"/IdCard/DownloadBatch?batchId={batchId}&token={Uri.EscapeDataString(token)}";
        }

        public async Task<(bool Allowed, string Message, string? FullPath, string? MimeType, string? FileName)> ResolveAuthorizedDownloadAsync(
            Guid tenantId, Guid batchId, string? token)
        {
            if (string.IsNullOrWhiteSpace(token))
                return (false, "Missing download token.", null, null, null);

            var parts = token.Split('.', 2);
            if (parts.Length != 2 || !long.TryParse(parts[0], out var exp))
                return (false, "Invalid download token.", null, null, null);

            if (DateTimeOffset.UtcNow.ToUnixTimeSeconds() > exp)
                return (false, "Download link has expired. Please generate a fresh link from Print History.", null, null, null);

            var (_, key) = await _dal.GetSettingsAsync(tenantId);
            var expected = ComputeDownloadSig(tenantId, batchId, exp, key);
            if (!CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(expected), Encoding.UTF8.GetBytes(parts[1])))
                return (false, "Download link signature is invalid.", null, null, null);

            var log = await _dal.GetPrintLogByIdAsync(tenantId, batchId);
            if (log == null || string.IsNullOrWhiteSpace(log.ICPL_OutputFilePath))
                return (false, "Generated ID card file not found.", null, null, null);

            var resolved = IdCardPdfRenderer.ResolveSafePath(log.ICPL_OutputFilePath, _privateStorageRoot);
            if (string.IsNullOrEmpty(resolved) || !File.Exists(resolved))
                return (false, "Generated ID card file no longer exists on disk.", null, null, null);

            var ext = Path.GetExtension(resolved);
            var friendlyName = $"{log.ICPL_BatchCode}{ext}";
            return (true, string.Empty, resolved, log.ICPL_OutputMimeType ?? "application/pdf", friendlyName);
        }

        public async Task<IdCardVerifyResult> VerifyPublicTokenAsync(string? token)
        {
            if (string.IsNullOrWhiteSpace(token))
            {
                return new IdCardVerifyResult
                {
                    Found = false,
                    IsValid = false,
                    StatusLabel = "INVALID"
                };
            }

            var result = await _dal.GetVerifyByTokenAsync(token.Trim());
            return result ?? new IdCardVerifyResult
            {
                Found = false,
                IsValid = false,
                StatusLabel = "INVALID"
            };
        }

        public async Task<bool> IsStudentPortalDownloadEnabledAsync(Guid tenantId)
            => (await _dal.GetSettingsAsync(tenantId)).StudentPortalEnabled;

        public Task SetStudentPortalEnabledAsync(Guid tenantId, bool enabled)
            => _dal.SaveSettingAsync(tenantId, "IDCARD_STUDENT_PORTAL_ENABLED", JsonSerializer.Serialize(new { value = enabled }));

        public async Task<(bool Enabled, IdCardPrintRecord? Card, byte[]? PdfBytes)> GetStudentPortalCardAsync(
            Guid tenantId, Guid studentId, string verifyBaseUrl, bool includePdf)
        {
            var enabled = await IsStudentPortalDownloadEnabledAsync(tenantId);
            if (!enabled) return (false, null, null);

            var card = await _dal.GetLatestActiveStudentCardAsync(tenantId, studentId);
            if (card == null) return (true, null, null);
            if (!includePdf) return (true, card, null);

            var people = await _dal.GetPeopleByIdsAsync(tenantId, IdCardCardTypes.Student, card.ICP_AcademicYearId, new[] { studentId });
            var person = people.FirstOrDefault();
            var tpl = await _dal.GetDefaultTemplateAsync(tenantId, IdCardCardTypes.Student);
            if (person == null || tpl == null) return (true, card, null);

            var school = await _dal.GetSchoolProfileAsync(tenantId);
            var bytes = _renderer.RenderSinglePdf(
                new[] { new IdCardRenderItem { Person = person, Record = card } },
                tpl, school, IdCardSides.Both, IdCardPaperLayouts.SingleCr80, false, 0m, verifyBaseUrl, _webRootPath);

            return (true, card, bytes);
        }

        // ─── Helpers ──────────────────────────────────────────────────────
        private static IdCardGenerateResult Fail(int statusCode, string msg) => new()
        {
            Success = false,
            AlertType = statusCode == 403 ? "error" : "warning",
            StatusCode = statusCode,
            Message = msg
        };

        private static List<IdCardRenderItem> BuildRenderItems(List<IdCardPersonRow> people, List<IdCardPrintRecord> records)
        {
            var byId = people.ToDictionary(p => p.PersonId);
            var list = new List<IdCardRenderItem>(records.Count);
            foreach (var rec in records)
            {
                if (byId.TryGetValue(rec.ICP_PersonId, out var person))
                    list.Add(new IdCardRenderItem { Person = person, Record = rec });
            }
            return list;
        }

        private static string GenerateSignedVerifyToken(Guid cardId, string secret)
        {
            var raw = cardId.ToString("N")[..12] + Convert.ToHexString(RandomNumberGenerator.GetBytes(8)).ToLowerInvariant();
            using var hmac = new HMACSHA256(Encoding.UTF8.GetBytes(secret));
            var sig = Convert.ToHexString(hmac.ComputeHash(Encoding.UTF8.GetBytes(raw)))[..16].ToLowerInvariant();
            return $"IDC1-{raw}-{sig}";
        }

        private static string ComputeDownloadSig(Guid tenantId, Guid batchId, long expUnix, string secret)
        {
            using var hmac = new HMACSHA256(Encoding.UTF8.GetBytes(secret));
            var msg = $"{tenantId:N}:{batchId:N}:{expUnix}";
            return Convert.ToHexString(hmac.ComputeHash(Encoding.UTF8.GetBytes(msg))).ToLowerInvariant()[..24];
        }

        private static string NormalizeCardType(string? cardType)
            => string.Equals(cardType, IdCardCardTypes.Staff, StringComparison.OrdinalIgnoreCase)
                ? IdCardCardTypes.Staff : IdCardCardTypes.Student;

        private static string NormalizeSide(string? side)
            => side?.ToLowerInvariant() switch
            {
                IdCardSides.Front => IdCardSides.Front,
                IdCardSides.Back => IdCardSides.Back,
                _ => IdCardSides.Both
            };

        private static string NormalizePaperLayout(string? layout)
            => layout?.ToUpperInvariant() switch
            {
                IdCardPaperLayouts.SingleCr80 => IdCardPaperLayouts.SingleCr80,
                IdCardPaperLayouts.A4EightUp => IdCardPaperLayouts.A4EightUp,
                _ => IdCardPaperLayouts.A4TenUp
            };

        private static (bool Ok, string CleanJson, string? Error) ValidateAndSanitizeLayoutJson(string? json, bool isFront)
        {
            if (string.IsNullOrWhiteSpace(json))
                return (false, string.Empty, "Layout configuration JSON cannot be empty.");

            if (Regex.IsMatch(json, @"<\s*script|javascript\s*:|on\w+\s*=", RegexOptions.IgnoreCase))
                return (false, string.Empty, "Unsafe script content detected in template layout.");

            try
            {
                var spec = JsonSerializer.Deserialize<IdCardLayoutSideSpec>(json, new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
                if (spec == null)
                    return (false, string.Empty, "Unable to parse template layout JSON.");

                spec.HeaderBg = SanitizeHex(spec.HeaderBg, "#0F2A4A");
                spec.AccentColor = SanitizeHex(spec.AccentColor, "#2563EB");
                spec.BodyBg = SanitizeHex(spec.BodyBg, "#FFFFFF");
                spec.TextColor = SanitizeHex(spec.TextColor, "#0F172A");
                spec.MutedColor = SanitizeHex(spec.MutedColor, "#475569");
                spec.TitleText = SanitizePlainText(spec.TitleText, 80);
                spec.FooterNote = SanitizePlainText(spec.FooterNote, 200);
                spec.Fields ??= new List<IdCardFieldSpec>();

                foreach (var f in spec.Fields)
                {
                    f.Key = SanitizePlainText(f.Key, 40);
                    f.Label = SanitizePlainText(f.Label, 40);
                    f.Color = string.IsNullOrWhiteSpace(f.Color) ? null : SanitizeHex(f.Color, spec.TextColor);
                    f.FontSize = Math.Clamp(f.FontSize <= 0 ? 7.5 : f.FontSize, 5.0, 14.0);
                }

                return (true, JsonSerializer.Serialize(spec), null);
            }
            catch
            {
                return (false, string.Empty, $"Malformed {(isFront ? "front" : "back")} layout JSON.");
            }
        }

        private static string SanitizeHex(string? hex, string fallback)
            => !string.IsNullOrWhiteSpace(hex) && Regex.IsMatch(hex.Trim(), @"^#[0-9A-Fa-f]{6}$")
                ? hex.Trim().ToUpperInvariant()
                : fallback;

        private static string SanitizePlainText(string? value, int maxLen)
        {
            if (string.IsNullOrWhiteSpace(value)) return string.Empty;
            var stripped = Regex.Replace(value, "<.*?>", string.Empty).Trim();
            return stripped.Length > maxLen ? stripped[..maxLen] : stripped;
        }

        private static bool ContainsUnsafePath(string? url)
            => !string.IsNullOrWhiteSpace(url) &&
               (url.Contains("..", StringComparison.Ordinal) ||
                url.Contains("javascript:", StringComparison.OrdinalIgnoreCase) ||
                url.Contains("<script", StringComparison.OrdinalIgnoreCase));

        private static string? NormalizeSafeAssetUrl(string? url)
        {
            if (string.IsNullOrWhiteSpace(url)) return null;
            var trimmed = url.Trim();
            return trimmed.StartsWith("/uploads/", StringComparison.OrdinalIgnoreCase) ? trimmed : null;
        }

        private static (string SideMode, string PaperLayout, bool CropMarks, decimal BleedMm) ParseBatchOptions(string? optionsJson)
        {
            if (string.IsNullOrWhiteSpace(optionsJson))
                return (IdCardSides.Both, IdCardPaperLayouts.A4TenUp, true, 2m);
            try
            {
                using var doc = JsonDocument.Parse(optionsJson);
                var root = doc.RootElement;
                var side = root.TryGetProperty("SideMode", out var sm) ? sm.GetString() : IdCardSides.Both;
                var paper = root.TryGetProperty("PaperLayout", out var pl) ? pl.GetString() : IdCardPaperLayouts.A4TenUp;
                var crop = !root.TryGetProperty("IncludeCropMarks", out var cm) || cm.GetBoolean();
                var bleed = root.TryGetProperty("BleedMm", out var bl) && bl.TryGetDecimal(out var d) ? d : 2m;
                return (NormalizeSide(side), NormalizePaperLayout(paper), crop, bleed);
            }
            catch
            {
                return (IdCardSides.Both, IdCardPaperLayouts.A4TenUp, true, 2m);
            }
        }

        private static IdCardPersonRow BuildFallbackSamplePerson(string cardType)
        {
            if (cardType == IdCardCardTypes.Staff)
            {
                return new IdCardPersonRow
                {
                    PersonId = Guid.Empty,
                    PersonSource = "Staff",
                    CardType = IdCardCardTypes.Staff,
                    FullName = "Anirban Chatterjee",
                    PrimaryCode = "TCH-AD-01",
                    DepartmentName = "Science & Mathematics",
                    DesignationName = "Post Graduate Teacher",
                    BloodGroup = "O+",
                    Phone = "+91 98300 11223",
                    EmergencyContact = "+91 98300 99887",
                    JoiningDate = new DateTime(2020, 4, 1),
                    Address = "Kolkata Main Campus",
                    SessionName = "Academic Session 2026"
                };
            }

            return new IdCardPersonRow
            {
                PersonId = Guid.Empty,
                PersonSource = "Student",
                CardType = IdCardCardTypes.Student,
                FullName = "Sourav Ganguly",
                PrimaryCode = "ADM-2026-1001",
                RollNumber = "11",
                ClassName = "Class X (Madhyamik)",
                SectionName = "A",
                SessionName = "Academic Session 2026",
                BloodGroup = "B+",
                DateOfBirth = new DateTime(2010, 7, 8),
                GuardianName = "Chandi Ganguly",
                EmergencyContact = "9830101001",
                Phone = "9830101001",
                Address = "42 Behala Chowrasta, Kolkata 700034",
                TransportRouteName = "Salt Lake - Sector V Express"
            };
        }
    }
}
