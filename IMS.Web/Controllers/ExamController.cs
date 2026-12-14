using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Claims;
using System.Text;
using System.Threading.Tasks;
using IMS.Helpers.Constants;
using IMS.Models.Entities;
using IMS.Models.ViewModels;
using IMS.Services.Interfaces;
using IMS.Web.Authorization;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging;

namespace IMS.Web.Controllers
{
    [Authorize]
    public class ExamController : Controller
    {
        private readonly IExamService _examService;
        private readonly ILogger<ExamController> _logger;

        public ExamController(IExamService examService, ILogger<ExamController> logger)
        {
            _examService = examService;
            _logger = logger;
        }

        private Guid CurrentTenantId
        {
            get
            {
                var raw = User.FindFirst("tenant_id")?.Value;
                return Guid.TryParse(raw, out var id) && id != Guid.Empty ? id : HardcodedMasterData.CurrentTenantId;
            }
        }

        private Guid CurrentUserId
        {
            get
            {
                var raw = User.FindFirst("user_id")?.Value
                          ?? User.FindFirst("sub")?.Value
                          ?? User.FindFirst(ClaimTypes.NameIdentifier)?.Value;
                return Guid.TryParse(raw, out var id) ? id : Guid.Empty;
            }
        }

        private string CurrentUserName => User.Identity?.Name ?? "System";

        private bool IsAdmin =>
            User.IsInRole(AppRoles.TenantAdmin) ||
            User.IsInRole("SYSTEM_ADMIN") ||
            User.Claims.Any(c =>
                (c.Type == "roles" || c.Type == ClaimTypes.Role) &&
                (string.Equals(c.Value, AppRoles.TenantAdmin, StringComparison.OrdinalIgnoreCase) ||
                 string.Equals(c.Value, "SYSTEM_ADMIN", StringComparison.OrdinalIgnoreCase)));

        private async Task<bool> CanAccessPaperAsync(Guid examSubjectId)
        {
            if (IsAdmin) return true;
            if (CurrentUserId == Guid.Empty) return false;
            return await _examService.HasTeacherPaperAccessAsync(CurrentTenantId, CurrentUserId, examSubjectId);
        }

        // ─── Exam CRUD ───────────────────────────────────────────────────────────────
        [Permission(Permissions.ViewExam)]
        public async Task<IActionResult> Index(string? searchTerm, Guid? courseId, Guid? batchId, string? status, int page = 1)
        {
            if (CurrentTenantId == Guid.Empty) return Unauthorized();
            var vm = await _examService.GetExamListAsync(
                CurrentTenantId, searchTerm ?? string.Empty, courseId, batchId, status ?? string.Empty, page, pageSize: 10);
            ViewBag.IsAdmin = IsAdmin;
            return View(vm);
        }

        [Permission(Permissions.AddExam)]
        public IActionResult Create()
        {
            if (CurrentTenantId == Guid.Empty) return Unauthorized();
            var vm = new ExamFormViewModel();
            _examService.PopulateDropdowns(vm);
            return View(vm);
        }

        [Permission(Permissions.UpdateExam)]
        public async Task<IActionResult> Edit(Guid id)
        {
            if (CurrentTenantId == Guid.Empty) return Unauthorized();
            var vm = await _examService.GetExamForEditAsync(id, CurrentTenantId);
            if (vm == null) return NotFound();
            return View(vm);
        }

        [Permission(Permissions.ViewExam)]
        public async Task<IActionResult> Details(Guid id)
        {
            if (CurrentTenantId == Guid.Empty) return Unauthorized();
            var vm = await _examService.GetExamDetailsAsync(id, CurrentTenantId);
            if (vm == null) return NotFound();
            ViewBag.SubjectConfig = await _examService.GetExamSubjectConfigAsync(id, CurrentTenantId);
            ViewBag.Routine = await _examService.GetExamRoutineAsync(id, CurrentTenantId);
            return View(vm);
        }

        [Permission(Permissions.UpdateExam)]
        public async Task<IActionResult> MarksEntry(Guid id)
        {
            if (CurrentTenantId == Guid.Empty) return Unauthorized();
            var vm = await _examService.GetMarksEntryAsync(id, CurrentTenantId);
            if (vm == null) return NotFound();
            return View(vm);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [Permission(Permissions.AddExam)]
        public async Task<IActionResult> AddExam(ExamFormViewModel model)
        {
            if (CurrentTenantId == Guid.Empty)
                return Json(new { success = false, message = "Your session has expired." });
            try
            {
                var result = await _examService.CreateExamAsync(model, CurrentTenantId);
                return Json(new { success = result.Success, message = result.Message, id = result.Id });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error creating exam for tenant {TenantId}", CurrentTenantId);
                return Json(new { success = false, message = "Something went wrong while saving the exam." });
            }
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [Permission(Permissions.UpdateExam)]
        public async Task<IActionResult> EditExam(ExamFormViewModel model)
        {
            if (CurrentTenantId == Guid.Empty)
                return Json(new { success = false, message = "Your session has expired." });
            try
            {
                var result = await _examService.UpdateExamAsync(model, CurrentTenantId);
                return Json(new { success = result.Success, message = result.Message, id = result.Id });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error updating exam {ExamId} for tenant {TenantId}", model?.EX_Id, CurrentTenantId);
                return Json(new { success = false, message = "Something went wrong while saving the exam." });
            }
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [Permission(Permissions.DeleteExam)]
        public async Task<IActionResult> DeleteExam(Guid id)
        {
            if (CurrentTenantId == Guid.Empty)
                return Json(new { success = false, message = "Your session has expired." });
            try
            {
                var result = await _examService.DeleteExamAsync(id, CurrentTenantId);
                return Json(new { success = result.Success, message = result.Message });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error deleting exam {ExamId} for tenant {TenantId}", id, CurrentTenantId);
                return Json(new { success = false, message = "Something went wrong while removing the exam." });
            }
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [Permission(Permissions.UpdateExam)]
        public async Task<IActionResult> SaveMarks(MarksEntryViewModel model)
        {
            if (CurrentTenantId == Guid.Empty)
                return Json(new { success = false, message = "Your session has expired." });
            try
            {
                var result = await _examService.SaveMarksAsync(model, CurrentTenantId);
                return Json(new { success = result.Success, message = result.Message });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error saving marks for exam {ExamId}", model?.ExamId);
                return Json(new { success = false, message = "Something went wrong while saving marks." });
            }
        }

        // ─── Exam Types Master ───────────────────────────────────────────────────────
        [Permission(Permissions.ViewExam)]
        public async Task<IActionResult> ExamTypes()
        {
            if (CurrentTenantId == Guid.Empty) return Unauthorized();
            var list = await _examService.GetExamTypesAsync(CurrentTenantId);
            return View(list);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [Permission(Permissions.UpdateExam)]
        public async Task<IActionResult> SaveExamType([FromBody] ExamType model)
        {
            if (CurrentTenantId == Guid.Empty) return Unauthorized();
            try
            {
                var res = await _examService.SaveExamTypeAsync(model, CurrentTenantId);
                return Json(new { success = res.Success, message = res.Message, id = res.Id });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error saving exam type");
                return Json(new { success = false, message = "Failed to save exam type." });
            }
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [Permission(Permissions.UpdateExam)]
        public async Task<IActionResult> ToggleExamTypeActive(Guid id)
        {
            if (CurrentTenantId == Guid.Empty) return Unauthorized();
            var res = await _examService.ToggleExamTypeActiveAsync(id, CurrentTenantId);
            return Json(new { success = res.Success, message = res.Message });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [Permission(Permissions.DeleteExam)]
        public async Task<IActionResult> DeleteExamType(Guid id)
        {
            if (CurrentTenantId == Guid.Empty) return Unauthorized();
            var res = await _examService.DeleteExamTypeAsync(id, CurrentTenantId);
            return Json(new { success = res.Success, message = res.Message });
        }

        // ─── Subjects & Teacher Assignment ───────────────────────────────────────────
        [Permission(Permissions.UpdateExam)]
        public async Task<IActionResult> Subjects(Guid id)
        {
            if (CurrentTenantId == Guid.Empty) return Unauthorized();
            var vm = await _examService.GetExamSubjectConfigAsync(id, CurrentTenantId);
            if (vm == null) return NotFound();
            return View(vm);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [Permission(Permissions.UpdateExam)]
        public async Task<IActionResult> SaveSubjects([FromBody] SaveSubjectConfigRequestDto payload)
        {
            if (CurrentTenantId == Guid.Empty) return Unauthorized();
            try
            {
                var res = await _examService.SaveExamSubjectConfigAsync(payload.ExamId, CurrentTenantId, payload.Subjects ?? new());
                return Json(new { success = res.Success, message = res.Message });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error saving exam subject configuration for exam {ExamId}", payload?.ExamId);
                return Json(new { success = false, message = "Failed to save subject configuration." });
            }
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [Permission(Permissions.UpdateExam)]
        public async Task<IActionResult> SaveTeacherAssignments([FromBody] SaveTeacherAssignRequestDto payload)
        {
            if (CurrentTenantId == Guid.Empty) return Unauthorized();
            try
            {
                var items = (payload.Assignments ?? new())
                    .Where(a => a.ExamSubjectId != Guid.Empty && a.StaffId != Guid.Empty)
                    .Select(a => (a.ExamSubjectId, a.StaffId))
                    .ToList();
                var res = await _examService.SaveTeacherAssignmentsAsync(payload.ExamId, CurrentTenantId, items);
                return Json(new { success = res.Success, message = res.Message });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error assigning teachers for exam {ExamId}", payload?.ExamId);
                return Json(new { success = false, message = "Failed to save teacher assignments." });
            }
        }

        // ─── Routine & Invigilator Management ────────────────────────────────────────
        [Permission(Permissions.ManageExamRoutine)]
        public async Task<IActionResult> Routine(Guid id)
        {
            if (CurrentTenantId == Guid.Empty) return Unauthorized();
            var vm = await _examService.GetExamRoutineAsync(id, CurrentTenantId);
            if (vm == null) return NotFound();
            ViewBag.Invigilators = await _examService.GetInvigilatorsAsync(id, CurrentTenantId);
            return View(vm);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [Permission(Permissions.ManageExamRoutine)]
        public async Task<IActionResult> SaveRoutine([FromBody] SaveRoutineRequestDto payload)
        {
            if (CurrentTenantId == Guid.Empty) return Unauthorized();
            try
            {
                var vm = new ExamRoutineViewModel
                {
                    ExamId = payload.ExamId,
                    Subjects = payload.Rows ?? new()
                };
                var result = await _examService.SaveExamRoutineAsync(vm, CurrentTenantId, CurrentUserName);

                // Sync head invigilators into ExamInvigilators_EIV when selected
                if (result.Success && payload.Rows != null)
                {
                    var allocs = payload.Rows
                        .Where(r => r.InvigilatorId.HasValue && r.InvigilatorId.Value != Guid.Empty)
                        .Select(r => (r.ES_Id, r.InvigilatorId!.Value, true))
                        .ToList();
                    if (allocs.Count > 0)
                        await _examService.SaveInvigilatorsAsync(payload.ExamId, CurrentTenantId, allocs);
                }

                return Json(new { success = result.Success, message = result.Message });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error saving routine for exam {ExamId}", payload?.ExamId);
                return Json(new { success = false, message = "Failed to save routine." });
            }
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [Permission(Permissions.ManageExamRoutine)]
        public async Task<IActionResult> PublishRoutine(Guid id)
        {
            if (CurrentTenantId == Guid.Empty) return Unauthorized();
            var res = await _examService.PublishRoutineAsync(id, CurrentTenantId, CurrentUserName);
            return Json(new { success = res.Success, message = res.Message });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [Permission(Permissions.ManageExamRoutine)]
        public async Task<IActionResult> SaveInvigilators([FromBody] SaveInvigilatorsRequestDto payload)
        {
            if (CurrentTenantId == Guid.Empty) return Unauthorized();
            var allocs = (payload.Allocations ?? new())
                .Where(a => a.ExamSubjectId != Guid.Empty && a.StaffId != Guid.Empty)
                .Select(a => (a.ExamSubjectId, a.StaffId, a.IsHead))
                .ToList();
            var res = await _examService.SaveInvigilatorsAsync(payload.ExamId, CurrentTenantId, allocs);
            return Json(new { success = res.Success, message = res.Message });
        }

        // ─── Grade Scale System Settings ─────────────────────────────────────────────
        [Permission(Permissions.ViewExam)]
        public async Task<IActionResult> GradeScales()
        {
            if (CurrentTenantId == Guid.Empty) return Unauthorized();
            var scales = await _examService.GetGradeScalesAsync(CurrentTenantId);
            return View(scales);
        }

        [Permission(Permissions.ViewExam)]
        public async Task<IActionResult> GradeScaleItems(Guid id)
        {
            if (CurrentTenantId == Guid.Empty) return Unauthorized();
            var scales = await _examService.GetGradeScalesAsync(CurrentTenantId, id);
            var scale = scales.FirstOrDefault();
            if (scale == null) return NotFound();
            return View(scale);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [Permission(Permissions.UpdateExam)]
        public async Task<IActionResult> SaveGradeScale([FromBody] GradeScaleViewModel model)
        {
            if (CurrentTenantId == Guid.Empty) return Unauthorized();
            var res = await _examService.SaveGradeScaleAsync(CurrentTenantId, model);
            return Json(new { success = res.Success, message = res.Message, id = res.Id });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [Permission(Permissions.UpdateExam)]
        public async Task<IActionResult> SaveGradeScaleItems([FromBody] SaveGradeScaleItemsDto payload)
        {
            if (CurrentTenantId == Guid.Empty) return Unauthorized();
            var res = await _examService.SaveGradeScaleItemsAsync(CurrentTenantId, payload.GradeScaleId, payload.Items ?? new());
            return Json(new { success = res.Success, message = res.Message });
        }

        // ─── Eligibility & Roll Numbers ──────────────────────────────────────────────
        [Permission(Permissions.ManageExamEligibility)]
        public async Task<IActionResult> Eligibility(Guid id)
        {
            if (CurrentTenantId == Guid.Empty) return Unauthorized();
            var vm = await _examService.GetEligibilityAsync(id, CurrentTenantId);
            if (vm == null) return NotFound();
            return View(vm);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [Permission(Permissions.ManageExamEligibility)]
        public async Task<IActionResult> EvaluateEligibility(Guid id)
        {
            if (CurrentTenantId == Guid.Empty) return Unauthorized();
            var res = await _examService.EvaluateEligibilityAsync(id, CurrentTenantId, CurrentUserName);
            return Json(new { success = res.Success, message = res.Message });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [Permission(Permissions.ManageExamEligibility)]
        public async Task<IActionResult> GenerateRollNumbers(Guid id)
        {
            if (CurrentTenantId == Guid.Empty) return Unauthorized();
            try
            {
                var result = await _examService.GenerateRollNumbersAsync(id, CurrentTenantId);
                return Json(new { success = result.Success, message = result.Message });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error generating roll numbers for exam {ExamId}", id);
                return Json(new { success = false, message = "Failed to generate roll numbers." });
            }
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [Permission(Permissions.ManageExamEligibility)]
        public async Task<IActionResult> UpdateEligibility([FromBody] UpdateEligibilityDto dto)
        {
            if (CurrentTenantId == Guid.Empty) return Unauthorized();
            try
            {
                var result = await _examService.UpdateEligibilityAsync(dto.ExamId, dto.StudentId, CurrentTenantId, dto.IsEligible, dto.Remarks);
                return Json(new { success = result.Success, message = result.Message });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error updating eligibility for student {StudentId}", dto?.StudentId);
                return Json(new { success = false, message = "Failed to update eligibility." });
            }
        }

        // ─── Admit Cards ─────────────────────────────────────────────────────────────
        [Permission(Permissions.ManageAdmitCards)]
        public async Task<IActionResult> AdmitCards(Guid id)
        {
            if (CurrentTenantId == Guid.Empty) return Unauthorized();
            var vm = await _examService.GetEligibilityAsync(id, CurrentTenantId);
            if (vm == null) return NotFound();
            return View(vm);
        }

        [Permission(Permissions.ViewAdmitCards)]
        public async Task<IActionResult> StudentAdmitCard(Guid examId, Guid studentId)
        {
            if (CurrentTenantId == Guid.Empty) return Unauthorized();
            var card = await _examService.GetAdmitCardAsync(studentId, CurrentTenantId, examId);
            if (card == null) return NotFound();
            return View(card);
        }

        [Permission(Permissions.ViewAdmitCards)]
        public async Task<IActionResult> PrintAllAdmitCards(Guid examId)
        {
            if (CurrentTenantId == Guid.Empty) return Unauthorized();
            var eligibility = await _examService.GetEligibilityAsync(examId, CurrentTenantId);
            if (eligibility == null) return NotFound();

            var cards = new List<AdmitCardViewModel>();
            foreach (var s in eligibility.Students.Where(x => x.IsEligible))
            {
                var card = await _examService.GetAdmitCardAsync(s.StudentId, CurrentTenantId, examId);
                if (card != null) cards.Add(card);
            }
            return View("PrintAllAdmitCards", cards);
        }

        // ─── Exam Attendance ─────────────────────────────────────────────────────────
        [Permission(Permissions.ManageExamAttendance)]
        public async Task<IActionResult> Attendance(Guid examId, Guid examSubjectId)
        {
            if (CurrentTenantId == Guid.Empty) return Unauthorized();
            if (!await CanAccessPaperAsync(examSubjectId)) return Forbid();

            var vm = await _examService.GetExamAttendanceAsync(examId, examSubjectId, CurrentTenantId);
            if (vm == null) return NotFound();
            return View(vm);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [Permission(Permissions.ManageExamAttendance)]
        public async Task<IActionResult> SaveAttendance(ExamAttendanceViewModel model)
        {
            if (CurrentTenantId == Guid.Empty) return Unauthorized();
            if (!await CanAccessPaperAsync(model.ExamSubjectId))
            {
                Response.StatusCode = 403;
                return Json(new { success = false, message = "Forbidden: you are not assigned to this examination paper." });
            }

            try
            {
                var entries = (model.Students ?? new())
                    .Select(s => (s.StudentId, s.AttendanceStatus ?? "Present", s.Remarks))
                    .ToList();
                var res = await _examService.SaveExamAttendanceAsync(
                    model.ExamId, model.ExamSubjectId, CurrentTenantId, CurrentUserId, CurrentUserName, entries);
                return Json(new { success = res.Success, message = res.Message });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error saving exam attendance for paper {PaperId}", model?.ExamSubjectId);
                return Json(new { success = false, message = "Error saving exam attendance." });
            }
        }

        // ─── Bulk Marks Entry & Workflow (Server-Side Teacher Scoped) ────────────────
        [Permission(Permissions.EnterMarks)]
        public async Task<IActionResult> BulkMarksEntry(Guid examId, Guid examSubjectId)
        {
            if (CurrentTenantId == Guid.Empty) return Unauthorized();
            if (!await CanAccessPaperAsync(examSubjectId)) return Forbid();

            var vm = await _examService.GetBulkMarksEntryAsync(examId, examSubjectId, CurrentTenantId);
            if (vm == null) return NotFound();
            ViewBag.IsAdmin = IsAdmin;
            return View(vm);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [Permission(Permissions.EnterMarks)]
        public async Task<IActionResult> SaveBulkMarks(BulkMarksEntryViewModel model)
        {
            if (CurrentTenantId == Guid.Empty) return Unauthorized();
            if (!await CanAccessPaperAsync(model.ExamSubjectId))
            {
                Response.StatusCode = 403;
                return Json(new { success = false, message = "Forbidden: you cannot modify marks for an unassigned subject or class." });
            }

            try
            {
                var result = await _examService.SaveBulkMarksAsync(
                    model, CurrentTenantId, CurrentUserId == Guid.Empty ? null : CurrentUserId, CurrentUserName);
                return Json(new { success = result.Success, message = result.Message });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error saving bulk marks");
                return Json(new { success = false, message = "Error saving marks." });
            }
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [Permission(Permissions.SubmitMarks)]
        public async Task<IActionResult> SubmitMarks(Guid examSubjectId)
        {
            if (CurrentTenantId == Guid.Empty) return Unauthorized();
            if (!await CanAccessPaperAsync(examSubjectId))
            {
                Response.StatusCode = 403;
                return Json(new { success = false, message = "Forbidden: you cannot submit marks for an unassigned paper." });
            }

            try
            {
                var result = await _examService.SubmitMarksAsync(examSubjectId, CurrentTenantId, CurrentUserName, CurrentUserId);
                return Json(new { success = result.Success, message = result.Message });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error submitting marks");
                return Json(new { success = false, message = "Error submitting marks." });
            }
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [Permission(Permissions.VerifyMarks)]
        public async Task<IActionResult> VerifyMarks(Guid examSubjectId)
        {
            if (CurrentTenantId == Guid.Empty) return Unauthorized();
            try
            {
                var result = await _examService.VerifyMarksAsync(examSubjectId, CurrentTenantId, CurrentUserName, CurrentUserId);
                return Json(new { success = result.Success, message = result.Message });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error verifying marks");
                return Json(new { success = false, message = "Error verifying marks." });
            }
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [Permission(Permissions.ApproveMarks)]
        public async Task<IActionResult> ApproveMarks(Guid examSubjectId)
        {
            if (CurrentTenantId == Guid.Empty) return Unauthorized();
            try
            {
                var result = await _examService.ApproveMarksAsync(examSubjectId, CurrentTenantId, CurrentUserName, CurrentUserId);
                return Json(new { success = result.Success, message = result.Message });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error approving marks");
                return Json(new { success = false, message = "Error approving marks." });
            }
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [Permission(Permissions.LockMarks)]
        public async Task<IActionResult> LockMarks(Guid examSubjectId)
        {
            if (CurrentTenantId == Guid.Empty) return Unauthorized();
            try
            {
                var result = await _examService.LockMarksAsync(examSubjectId, CurrentTenantId, CurrentUserName, CurrentUserId);
                return Json(new { success = result.Success, message = result.Message });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error locking marks");
                return Json(new { success = false, message = "Error locking marks." });
            }
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [Permission(Permissions.ApproveMarks)]
        public async Task<IActionResult> UnlockMarks(Guid examSubjectId, string? remarks = null)
        {
            if (CurrentTenantId == Guid.Empty) return Unauthorized();
            if (!IsAdmin)
            {
                Response.StatusCode = 403;
                return Json(new { success = false, message = "Only administrators can unlock submitted/locked marks." });
            }

            try
            {
                var result = await _examService.UpdateMarksWorkflowAsync(
                    Guid.Empty, examSubjectId, CurrentTenantId, "Unlock", remarks ?? "Unlocked for correction by Administrator", CurrentUserId, CurrentUserName);
                return Json(new { success = result.Success, message = result.Message });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error unlocking marks");
                return Json(new { success = false, message = "Error unlocking marks." });
            }
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [Permission(Permissions.VerifyMarks)]
        public async Task<IActionResult> RejectMarks(Guid examSubjectId, string? remarks = null)
        {
            if (CurrentTenantId == Guid.Empty) return Unauthorized();
            try
            {
                var result = await _examService.UpdateMarksWorkflowAsync(
                    Guid.Empty, examSubjectId, CurrentTenantId, "Reject", remarks ?? "Returned to Draft for corrections", CurrentUserId, CurrentUserName);
                return Json(new { success = result.Success, message = result.Message });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error returning marks to draft");
                return Json(new { success = false, message = "Error returning marks to draft." });
            }
        }

        [Permission(Permissions.VerifyMarks)]
        public async Task<IActionResult> MarksVerification(Guid id)
        {
            if (CurrentTenantId == Guid.Empty) return Unauthorized();
            var vm = await _examService.GetMarksVerificationAsync(id, CurrentTenantId);
            if (vm == null) return NotFound();
            return View(vm);
        }

        // ─── Results Processing, Filtering, Unpublish & CSV Export ───────────────────
        [Permission(Permissions.ViewExamResults)]
        public async Task<IActionResult> Results(Guid id, Guid? courseId = null, Guid? batchId = null, Guid? subjectId = null, string? status = null, string? search = null)
        {
            if (CurrentTenantId == Guid.Empty) return Unauthorized();
            var vm = await _examService.GetResultsAsync(id, CurrentTenantId, courseId, batchId, subjectId, status, search);
            if (vm == null) return NotFound();
            return View(vm);
        }

        [Permission(Permissions.ViewExamResults)]
        public async Task<IActionResult> ExportResultsCsv(Guid id, Guid? courseId = null, Guid? batchId = null, Guid? subjectId = null, string? status = null, string? search = null)
        {
            if (CurrentTenantId == Guid.Empty) return Unauthorized();
            var vm = await _examService.GetResultsAsync(id, CurrentTenantId, courseId, batchId, subjectId, status, search);
            if (vm == null) return NotFound();

            var sb = new StringBuilder();
            sb.AppendLine("Rank,RollNumber,StudentCode,StudentName,ExamName,Class,Section,TotalMarks,MarksObtained,Percentage,Grade,GradePoint,Division,Status,Remarks");
            foreach (var r in vm.Results)
            {
                sb.AppendLine(string.Join(",",
                    CsvCell(r.Rank?.ToString() ?? "-"),
                    CsvCell(r.RollNumber ?? "-"),
                    CsvCell(r.StudentCode),
                    CsvCell(r.StudentName),
                    CsvCell(r.ExamName ?? vm.ExamName),
                    CsvCell(r.CourseName ?? vm.CourseName ?? "-"),
                    CsvCell(r.BatchName ?? vm.BatchName ?? "-"),
                    r.TotalMarks.ToString("0.00"),
                    r.MarksObtained.ToString("0.00"),
                    r.Percentage.ToString("0.00"),
                    CsvCell(r.Grade ?? "-"),
                    r.GradePoint?.ToString("0.00") ?? "-",
                    CsvCell(r.Division ?? "-"),
                    CsvCell(r.ResultStatus),
                    CsvCell(r.Remarks ?? string.Empty)));
            }

            var bytes = Encoding.UTF8.GetPreamble().Concat(Encoding.UTF8.GetBytes(sb.ToString())).ToArray();
            var fileName = $"Exam_Results_{DateTime.UtcNow:yyyyMMdd_HHmm}.csv";
            return File(bytes, "text/csv; charset=utf-8", fileName);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [Permission(Permissions.CalculateResults)]
        public async Task<IActionResult> CalculateResults(Guid id)
        {
            if (CurrentTenantId == Guid.Empty) return Unauthorized();
            try
            {
                var result = await _examService.CalculateResultsAsync(id, CurrentTenantId);
                return Json(new { success = result.Success, message = result.Message });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error calculating results for exam {ExamId}", id);
                return Json(new { success = false, message = "Error calculating results." });
            }
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [Permission(Permissions.PublishResults)]
        public async Task<IActionResult> PublishResults(Guid id)
        {
            if (CurrentTenantId == Guid.Empty) return Unauthorized();
            try
            {
                var result = await _examService.PublishResultsAsync(id, CurrentTenantId, CurrentUserName);
                return Json(new { success = result.Success, message = result.Message });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error publishing results for exam {ExamId}", id);
                return Json(new { success = false, message = "Error publishing results." });
            }
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [Permission(Permissions.PublishResults)]
        public async Task<IActionResult> UnpublishResults(Guid id)
        {
            if (CurrentTenantId == Guid.Empty) return Unauthorized();
            try
            {
                var result = await _examService.UnpublishResultsAsync(id, CurrentTenantId, CurrentUserName);
                return Json(new { success = result.Success, message = result.Message });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error unpublishing results for exam {ExamId}", id);
                return Json(new { success = false, message = "Error unpublishing results." });
            }
        }

        // ─── Marksheet & Analytics & Promotion ───────────────────────────────────────
        [Permission(Permissions.ManageMarksheet)]
        public async Task<IActionResult> Marksheet(Guid examId, Guid studentId)
        {
            if (CurrentTenantId == Guid.Empty) return Unauthorized();
            var vm = await _examService.GetMarksheetAsync(examId, studentId, CurrentTenantId);
            if (vm == null) return NotFound();
            return View(vm);
        }

        [Permission(Permissions.ViewExamAnalytics)]
        public async Task<IActionResult> Analytics(Guid id)
        {
            if (CurrentTenantId == Guid.Empty) return Unauthorized();
            var vm = await _examService.GetAnalyticsAsync(id, CurrentTenantId);
            if (vm == null) return NotFound();
            return View(vm);
        }

        [Permission(Permissions.ManagePromotion)]
        public async Task<IActionResult> Promotion(Guid id)
        {
            if (CurrentTenantId == Guid.Empty) return Unauthorized();
            var vm = await _examService.GetPromotionAsync(id, CurrentTenantId);
            if (vm == null) return NotFound();
            return View(vm);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [Permission(Permissions.ManagePromotion)]
        public async Task<IActionResult> SavePromotionDecision(Guid examId, Guid studentId, Guid? targetBatchId, string decision, string remarks)
        {
            if (CurrentTenantId == Guid.Empty) return Unauthorized();
            try
            {
                var result = await _examService.SavePromotionDecisionAsync(examId, studentId, CurrentTenantId, targetBatchId, decision, remarks);
                return Json(new { success = result.Success, message = result.Message });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error saving promotion decision");
                return Json(new { success = false, message = "Error saving promotion decision." });
            }
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [Permission(Permissions.ManagePromotion)]
        public async Task<IActionResult> ConfirmPromotion(Guid id)
        {
            if (CurrentTenantId == Guid.Empty) return Unauthorized();
            try
            {
                var result = await _examService.ConfirmPromotionAsync(id, CurrentTenantId, CurrentUserId);
                return Json(new { success = result.Success, message = result.Message });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error confirming promotion for exam {ExamId}", id);
                return Json(new { success = false, message = "Error confirming promotion." });
            }
        }

        // ─── Exam Lifecycle Publish / Unpublish / Cancel ─────────────────────────────
        [HttpPost]
        [ValidateAntiForgeryToken]
        [Permission(Permissions.UpdateExam)]
        public async Task<IActionResult> PublishExam(Guid id)
        {
            if (CurrentTenantId == Guid.Empty) return Unauthorized();
            var result = await _examService.PublishExamAsync(id, CurrentTenantId, CurrentUserName);
            return Json(new { success = result.Success, message = result.Message });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [Permission(Permissions.UpdateExam)]
        public async Task<IActionResult> UnpublishExam(Guid id)
        {
            if (CurrentTenantId == Guid.Empty) return Unauthorized();
            var result = await _examService.UnpublishExamAsync(id, CurrentTenantId, CurrentUserName);
            return Json(new { success = result.Success, message = result.Message });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [Permission(Permissions.UpdateExam)]
        public async Task<IActionResult> CancelExam(Guid id)
        {
            if (CurrentTenantId == Guid.Empty) return Unauthorized();
            var result = await _examService.CancelExamAsync(id, CurrentTenantId, CurrentUserName);
            return Json(new { success = result.Success, message = result.Message });
        }

        // ─── Teacher Portal Workspace ────────────────────────────────────────────────
        [Permission(Permissions.ViewExam)]
        public async Task<IActionResult> MyExams()
        {
            if (CurrentTenantId == Guid.Empty) return Unauthorized();
            var papers = await _examService.GetTeacherAssignedPapersAsync(CurrentTenantId, CurrentUserId);
            return View(papers);
        }

        [Permission(Permissions.ViewExam)]
        public async Task<IActionResult> MyInvigilation()
        {
            if (CurrentTenantId == Guid.Empty) return Unauthorized();
            var duties = await _examService.GetTeacherInvigilationDutiesAsync(CurrentTenantId, CurrentUserId);
            return View(duties);
        }

        [Permission(Permissions.ViewExam)]
        public async Task<IActionResult> SubjectResultSummary(Guid examSubjectId)
        {
            if (CurrentTenantId == Guid.Empty) return Unauthorized();
            if (!await CanAccessPaperAsync(examSubjectId)) return Forbid();

            var vm = await _examService.GetSubjectResultSummaryAsync(CurrentTenantId, examSubjectId);
            if (vm == null) return NotFound();
            return View(vm);
        }

        [Permission(Permissions.ViewExam)]
        public async Task<IActionResult> ExportSubjectMarksCsv(Guid examSubjectId)
        {
            if (CurrentTenantId == Guid.Empty) return Unauthorized();
            if (!await CanAccessPaperAsync(examSubjectId)) return Forbid();

            var vm = await _examService.GetSubjectResultSummaryAsync(CurrentTenantId, examSubjectId);
            if (vm == null) return NotFound();

            var sb = new StringBuilder();
            sb.AppendLine("RollNumber,StudentCode,StudentName,TheoryMarks,PracticalMarks,InternalMarks,ProjectMarks,MarksObtained,MaxMarks,Absent,Exempt,Status,Remarks");
            foreach (var s in vm.StudentMarks)
            {
                var status = s.IsExempt ? "Exempt" : s.IsAbsent ? "Absent" : (s.MarksObtained.HasValue && s.MarksObtained.Value >= vm.PassMarks ? "Pass" : "Fail");
                sb.AppendLine(string.Join(",",
                    CsvCell(s.RollNumber ?? "-"),
                    CsvCell(s.StudentCode),
                    CsvCell(s.StudentName),
                    s.TheoryMarks?.ToString("0.00") ?? "",
                    s.PracticalMarks?.ToString("0.00") ?? "",
                    s.InternalMarks?.ToString("0.00") ?? "",
                    s.ProjectMarks?.ToString("0.00") ?? "",
                    s.MarksObtained?.ToString("0.00") ?? "",
                    vm.MaxMarks.ToString("0.00"),
                    s.IsAbsent ? "Yes" : "No",
                    s.IsExempt ? "Yes" : "No",
                    CsvCell(status),
                    CsvCell(s.Remarks ?? "")));
            }

            var bytes = Encoding.UTF8.GetPreamble().Concat(Encoding.UTF8.GetBytes(sb.ToString())).ToArray();
            var safeSubject = string.Join("_", (vm.SubjectCode ?? vm.SubjectName).Split(System.IO.Path.GetInvalidFileNameChars()));
            return File(bytes, "text/csv; charset=utf-8", $"Subject_Marks_{safeSubject}_{DateTime.UtcNow:yyyyMMdd}.csv");
        }

        // ─── Dashboard Widget API ────────────────────────────────────────────────────
        [Permission(Permissions.ViewDashboard)]
        public async Task<IActionResult> DashboardSummary()
        {
            if (CurrentTenantId == Guid.Empty) return Unauthorized();
            var summary = await _examService.GetDashboardSummaryAsync(CurrentTenantId, IsAdmin ? null : CurrentUserId);
            return Json(new { success = true, data = summary });
        }

        private static string CsvCell(string? value)
        {
            if (string.IsNullOrEmpty(value)) return "\"\"";
            var clean = value.Trim();
            // Neutralize spreadsheet formula injection characters
            if (clean.StartsWith("=") || clean.StartsWith("+") || clean.StartsWith("-") || clean.StartsWith("@"))
                clean = "'" + clean;
            return $"\"{clean.Replace("\"", "\"\"")}\"";
        }
    }

    public class UpdateEligibilityDto
    {
        public Guid ExamId { get; set; }
        public Guid StudentId { get; set; }
        public bool IsEligible { get; set; }
        public string? Remarks { get; set; }
    }

    public class SaveRoutineRequestDto
    {
        public Guid ExamId { get; set; }
        public List<ExamSubjectScheduleViewModel> Rows { get; set; } = new();
    }

    public class SaveSubjectConfigRequestDto
    {
        public Guid ExamId { get; set; }
        public List<ExamSubjectConfigRowViewModel> Subjects { get; set; } = new();
    }

    public class SaveTeacherAssignRequestDto
    {
        public Guid ExamId { get; set; }
        public List<TeacherAssignItemDto> Assignments { get; set; } = new();
    }

    public class TeacherAssignItemDto
    {
        public Guid ExamSubjectId { get; set; }
        public Guid StaffId { get; set; }
    }

    public class SaveInvigilatorsRequestDto
    {
        public Guid ExamId { get; set; }
        public List<InvigilatorAllocDto> Allocations { get; set; } = new();
    }

    public class InvigilatorAllocDto
    {
        public Guid ExamSubjectId { get; set; }
        public Guid StaffId { get; set; }
        public bool IsHead { get; set; } = true;
    }

    public class SaveGradeScaleItemsDto
    {
        public Guid GradeScaleId { get; set; }
        public List<GradeScaleItemViewModel> Items { get; set; } = new();
    }
}
