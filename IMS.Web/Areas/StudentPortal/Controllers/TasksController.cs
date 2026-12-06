using System;
using System.Data.SqlClient;
using System.Threading.Tasks;
using IMS.Models.Common;
using IMS.Services.Interfaces;
using IMS.Web.Extensions;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging;

namespace IMS.Web.Areas.StudentPortal.Controllers
{
    public class TasksController : StudentPortalBaseController
    {
        private readonly IStudentPortalService _portalService;
        private readonly ILogger<TasksController> _logger;

        public TasksController(IStudentPortalService portalService, ILogger<TasksController> logger)
        {
            _portalService = portalService;
            _logger = logger;
        }

        [HttpGet]
        public async Task<IActionResult> HomeTasks()
        {
            var studentId = CurrentStudentId;
            if (studentId == Guid.Empty) return View("NoStudentLinked");

            var vm = await _portalService.GetHomeTasksAsync(studentId, CurrentTenantId);
            return View(vm);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> SubmitHomeTask(Guid taskId, string? content, string? attachmentUrl)
        {
            var studentId = CurrentStudentId;
            if (studentId == Guid.Empty)
                return this.JsonAlertError("No active student selected.", 401);

            if (string.IsNullOrWhiteSpace(content) && string.IsNullOrWhiteSpace(attachmentUrl))
                return this.JsonAlertWarning("Please enter submission notes or attach a file/link.", 422);

            try
            {
                var success = await _portalService.SubmitHomeTaskAsync(taskId, studentId, content, attachmentUrl);
                if (success)
                    return this.JsonAlertSuccess("Home task submitted successfully.");

                return this.JsonAlertWarning("Failed to submit assignment. Please try again.", 422);
            }
            catch (SqlException ex) when (ex.Number is >= 53101 and <= 53199)
            {
                var status = ex.Number is 53103 or 53104 ? 403 : 422;
                return ex.Number is 53103 or 53104
                    ? this.JsonAlertError(ex.Message, status)
                    : this.JsonAlertWarning(ex.Message, status);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error submitting home task {TaskId} for student {StudentId}", taskId, studentId);
                return this.JsonAlertError(AlertMessages.Failed, 500);
            }
        }

        [HttpGet]
        public async Task<IActionResult> MockTests()
        {
            var studentId = CurrentStudentId;
            if (studentId == Guid.Empty) return View("NoStudentLinked");

            var vm = await _portalService.GetMockTestsAsync(studentId, CurrentTenantId);
            return View(vm);
        }
    }
}
