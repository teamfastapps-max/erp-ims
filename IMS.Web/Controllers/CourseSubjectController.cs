using System;
using System.Collections.Generic;
using System.Data.SqlClient;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging;
using IMS.Models.Common;
using IMS.Models.ViewModels;
using IMS.Services.Interfaces;
using IMS.Helpers.Constants;
using IMS.Web.Authorization;
using IMS.Web.Extensions;

namespace IMS.Web.Controllers
{
    [Authorize]
    public class CourseSubjectController : Controller
    {
        private readonly ICourseSubjectService _service;
        private readonly ILogger<CourseSubjectController> _logger;

        public CourseSubjectController(ICourseSubjectService service, ILogger<CourseSubjectController> logger)
        {
            _service = service;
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

        [Permission(Permissions.ViewCourseSubject)]
        public async Task<IActionResult> Index(Guid? courseId, Guid? academicYearId = null)
        {
            if (CurrentTenantId == Guid.Empty) return Unauthorized();
            var vm = await _service.GetListAsync(CurrentTenantId, courseId, academicYearId);
            return View(vm);
        }

        [Permission(Permissions.AddCourseSubject)]
        public async Task<IActionResult> Create(Guid? courseId, Guid? academicYearId = null)
        {
            var vm = new CourseSubjectFormViewModel
            {
                CS_CourseId = courseId ?? Guid.Empty,
                CS_AcademicYearId = academicYearId
            };
            if (courseId.HasValue && courseId.Value != Guid.Empty)
            {
                vm.CS_SequenceNo = await _service.GetNextSequenceNoAsync(courseId.Value, CurrentTenantId, academicYearId);
            }
            _service.PopulateDropdowns(vm, CurrentTenantId);
            return View(vm);
        }

        [HttpGet]
        [Permission(Permissions.ViewCourseSubject)]
        public async Task<IActionResult> GetNextSequence(Guid courseId, Guid? academicYearId = null)
        {
            if (CurrentTenantId == Guid.Empty || courseId == Guid.Empty)
                return Json(new { success = false, nextSequence = 1 });

            try
            {
                var seq = await _service.GetNextSequenceNoAsync(courseId, CurrentTenantId, academicYearId);
                return Json(new { success = true, nextSequence = seq });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error fetching next sequence for course {CourseId}", courseId);
                return Json(new { success = false, nextSequence = 1 });
            }
        }

        [HttpGet]
        [Permission(Permissions.ViewCourseSubject)]
        public async Task<IActionResult> GetImpact(Guid courseId, Guid subjectId)
        {
            var impact = await _service.GetImpactAsync(courseId, subjectId);
            return this.JsonAlertSuccess("Impact fetched.", data: impact);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [Permission(Permissions.AddCourseSubject)]
        public async Task<IActionResult> CopyYear(Guid sourceAcademicYearId, Guid targetAcademicYearId, Guid? courseId = null)
        {
            try
            {
                var r = await _service.CopyFromPreviousYearAsync(CurrentTenantId, sourceAcademicYearId, targetAcademicYearId, courseId);
                return r.Success ? this.JsonAlertSuccess(r.Message) : this.JsonAlertWarning(r.Message, 422);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error copying course-subjects between years");
                return this.JsonAlertError(AlertMessages.Failed, 500);
            }
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [Permission(Permissions.AddCourseSubject)]
        public async Task<IActionResult> BulkAssign(Guid courseId, Guid? academicYearId, [FromForm] List<Guid> subjectIds, string subjectType = "Core")
        {
            try
            {
                var r = await _service.BulkAssignAsync(CurrentTenantId, courseId, academicYearId, subjectIds, subjectType);
                return r.Success ? this.JsonAlertSuccess(r.Message) : this.JsonAlertWarning(r.Message, 422);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error bulk assigning subjects to course {CourseId}", courseId);
                return this.JsonAlertError(AlertMessages.Failed, 500);
            }
        }

        [Permission(Permissions.UpdateCourseSubject)]
        public async Task<IActionResult> Edit(Guid courseId, Guid subjectId, Guid? academicYearId = null)
        {
            if (CurrentTenantId == Guid.Empty) return Unauthorized();
            var vm = await _service.GetForEditAsync(courseId, subjectId, CurrentTenantId, academicYearId);
            if (vm == null) return NotFound();
            return View(vm);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [Permission(Permissions.AddCourseSubject)]
        public async Task<IActionResult> AddCourseSubject(CourseSubjectFormViewModel model)
        {
            if (CurrentTenantId == Guid.Empty)
                return Json(new { success = false, message = "Your session has expired. Please log in again." });

            if (!ModelState.IsValid)
            {
                var errors = ModelState
                    .Where(x => x.Value?.Errors.Count > 0)
                    .ToDictionary(
                        k => k.Key,
                        v => v.Value!.Errors.First().ErrorMessage
                    );
                return Json(new { success = false, message = "Please correct the highlighted fields.", errors });
            }

            try
            {
                var result = await _service.CreateAsync(model, CurrentTenantId);
                if (!result.Success)
                {
                    var fieldErrors = new Dictionary<string, string>();
                    if (result.Message != null && result.Message.Contains("Sequence number", StringComparison.OrdinalIgnoreCase))
                    {
                        fieldErrors["CS_SequenceNo"] = result.Message;
                    }
                    else if (result.Message != null && result.Message.Contains("already assigned", StringComparison.OrdinalIgnoreCase))
                    {
                        fieldErrors["CS_SubjectId"] = result.Message;
                    }
                    else if (result.Message != null && result.Message.Contains("Pass Marks", StringComparison.OrdinalIgnoreCase))
                    {
                        fieldErrors["CS_PassMarks"] = result.Message;
                    }
                    return this.JsonAlertWarning(result.Message ?? AlertMessages.Validation, isConflictOrValidation(result.Message), fieldErrors);
                }

                return this.JsonAlertSuccess(result.Message ?? AlertMessages.Created("Subject Mapping"));
            }
            catch (SqlException ex)
            {
                _logger.LogError(ex, "SQL error creating course subject");
                if (ex.Message.Contains("UQ_CourseSubjects_CS_Course_SequenceNo", StringComparison.OrdinalIgnoreCase))
                {
                    var dupMsg = "This Sequence Number is already used for another subject in this course. Please choose a different sequence number.";
                    return this.JsonAlertWarning(dupMsg, 409, new Dictionary<string, string> { ["CS_SequenceNo"] = dupMsg });
                }
                return this.JsonFromSqlException(ex, "Course Subject");
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error creating course subject");
                return this.JsonAlertError(AlertMessages.Failed, 500);
            }
        }

        private static int isConflictOrValidation(string? msg) =>
            !string.IsNullOrEmpty(msg) && (msg.Contains("already", StringComparison.OrdinalIgnoreCase) || msg.Contains("duplicate", StringComparison.OrdinalIgnoreCase))
                ? 409
                : 422;

        [HttpPost]
        [ValidateAntiForgeryToken]
        [Permission(Permissions.UpdateCourseSubject)]
        public async Task<IActionResult> EditCourseSubject(CourseSubjectFormViewModel model)
        {
            if (CurrentTenantId == Guid.Empty)
                return this.JsonAlertError("Your session has expired. Please log in again.", 401);

            if (!ModelState.IsValid)
            {
                var errors = ModelState
                    .Where(x => x.Value?.Errors.Count > 0)
                    .ToDictionary(
                        k => k.Key,
                        v => v.Value!.Errors.First().ErrorMessage
                    );
                return this.JsonAlertValidation(errors);
            }

            try
            {
                var result = await _service.UpdateAsync(model, CurrentTenantId);
                if (!result.Success)
                {
                    var fieldErrors = new Dictionary<string, string>();
                    if (result.Message != null && result.Message.Contains("Sequence number", StringComparison.OrdinalIgnoreCase))
                    {
                        fieldErrors["CS_SequenceNo"] = result.Message;
                    }
                    else if (result.Message != null && result.Message.Contains("Pass Marks", StringComparison.OrdinalIgnoreCase))
                    {
                        fieldErrors["CS_PassMarks"] = result.Message;
                    }
                    return this.JsonAlertWarning(result.Message ?? AlertMessages.Validation, isConflictOrValidation(result.Message), fieldErrors);
                }

                return this.JsonAlertSuccess(result.Message ?? AlertMessages.Updated("Subject Mapping"));
            }
            catch (SqlException ex)
            {
                _logger.LogError(ex, "SQL error updating course subject");
                if (ex.Message.Contains("UQ_CourseSubjects_CS_Course_SequenceNo", StringComparison.OrdinalIgnoreCase))
                {
                    var dupMsg = "This Sequence Number is already used for another subject in this course. Please choose a different sequence number.";
                    return this.JsonAlertWarning(dupMsg, 409, new Dictionary<string, string> { ["CS_SequenceNo"] = dupMsg });
                }
                return this.JsonFromSqlException(ex, "Course Subject");
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error updating course subject");
                return this.JsonAlertError(AlertMessages.Failed, 500);
            }
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [Permission(Permissions.DeleteCourseSubject)]
        public async Task<IActionResult> DeleteCourseSubject(Guid courseId, Guid subjectId, Guid? academicYearId = null)
        {
            if (CurrentTenantId == Guid.Empty)
                return this.JsonAlertError("Your session has expired.", 401);
            try
            {
                var result = await _service.DeleteAsync(courseId, subjectId, CurrentTenantId, academicYearId);
                return result.Success
                    ? this.JsonAlertSuccess(result.Message ?? AlertMessages.Deleted("Subject Mapping"))
                    : this.JsonAlertWarning(result.Message ?? AlertMessages.Failed, 409);
            }
            catch (SqlException ex)
            {
                _logger.LogError(ex, "SQL error deleting course subject");
                return this.JsonFromSqlException(ex, "Course Subject");
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error deleting course subject");
                return this.JsonAlertError(AlertMessages.Failed, 500);
            }
        }
    }
}
