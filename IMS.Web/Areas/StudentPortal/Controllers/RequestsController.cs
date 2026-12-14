using System;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Mvc;
using IMS.Models.Portal;
using IMS.Services.Interfaces;

namespace IMS.Web.Areas.StudentPortal.Controllers
{
    public class RequestsController : StudentPortalBaseController
    {
        private readonly IStudentPortalService _portalService;

        public RequestsController(IStudentPortalService portalService)
        {
            _portalService = portalService;
        }

        [HttpGet]
        public async Task<IActionResult> LeaveApply()
        {
            var studentId = CurrentStudentId;
            if (studentId == Guid.Empty) return View("NoStudentLinked");

            var leaves = await _portalService.GetLeavesAsync(studentId, CurrentTenantId);
            var vm = new PortalLeaveApplyViewModel
            {
                Leaves = leaves,
                FromDate = DateTime.Today.AddDays(1),
                ToDate = DateTime.Today.AddDays(1)
            };
            return View(vm);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> LeaveApply(
            PortalLeaveApplyViewModel model,
            [FromServices] INotificationService notificationService)
        {
            var studentId = CurrentStudentId;
            if (studentId == Guid.Empty) return View("NoStudentLinked");

            if (!ModelState.IsValid)
            {
                TempData["ErrorMessage"] = "Please correct the highlighted fields and try again.";
                model.Leaves = await _portalService.GetLeavesAsync(studentId, CurrentTenantId);
                return View(model);
            }

            var res = await _portalService.ApplyLeaveAsync(
                CurrentTenantId,
                studentId,
                model.FromDate!.Value,
                model.ToDate!.Value,
                model.LeaveType,
                model.Reason,
                CurrentUserType
            );

            if (res.Success)
            {
                TempData["SuccessMessage"] = "Leave application submitted successfully.";

                // Trigger in-app / email notification to Admin without blocking submission
                try
                {
                    await notificationService.RaiseNotificationAsync(
                        CurrentTenantId,
                        "STUDENT_LEAVE_APPLIED",
                        $"Student Leave Request ({model.LeaveType})",
                        $"A student submitted a {model.LeaveType.ToLowerInvariant()} leave request from {model.FromDate.Value:dd MMM} to {model.ToDate.Value:dd MMM}. Reason: {model.Reason}",
                        "/StudentLeave",
                        "TENANT_ADMIN"
                    );
                }
                catch { }

                return RedirectToAction(nameof(LeaveApply));
            }

            TempData["ErrorMessage"] = res.Message;
            ModelState.AddModelError(string.Empty, res.Message);
            model.Leaves = await _portalService.GetLeavesAsync(studentId, CurrentTenantId);
            return View(model);
        }

        [HttpGet]
        public async Task<IActionResult> Transport()
        {
            var studentId = CurrentStudentId;
            if (studentId == Guid.Empty) return View("NoStudentLinked");

            var vm = await _portalService.GetTransportDetailsAsync(studentId, CurrentTenantId);
            return View(vm);
        }

        [HttpGet]
        public async Task<IActionResult> TCApply()
        {
            var studentId = CurrentStudentId;
            if (studentId == Guid.Empty) return View("NoStudentLinked");

            var list = await _portalService.GetTCStatusAsync(studentId, CurrentTenantId);
            var vm = new PortalTCApplyViewModel
            {
                Applications = list
            };
            return View(vm);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> TCApply(
            PortalTCApplyViewModel model,
            [FromServices] INotificationService notificationService)
        {
            var studentId = CurrentStudentId;
            if (studentId == Guid.Empty) return View("NoStudentLinked");

            if (!ModelState.IsValid)
            {
                TempData["ErrorMessage"] = "Please correct the highlighted fields and try again.";
                model.Applications = await _portalService.GetTCStatusAsync(studentId, CurrentTenantId);
                return View(model);
            }

            var res = await _portalService.ApplyTCAsync(
                CurrentTenantId,
                studentId,
                model.Reason,
                model.ExpectedLeavingDate!.Value
            );

            if (res.Success)
            {
                TempData["SuccessMessage"] = "Transfer certificate application submitted successfully.";

                try
                {
                    await notificationService.RaiseNotificationAsync(
                        CurrentTenantId,
                        "STUDENT_TC_APPLIED",
                        "Transfer Certificate Request",
                        $"A student applied for a Transfer Certificate (expected leaving: {model.ExpectedLeavingDate.Value:dd MMM yyyy}).",
                        "/TransferCertificate",
                        "TENANT_ADMIN"
                    );
                }
                catch { }

                return RedirectToAction(nameof(TCApply));
            }

            TempData["ErrorMessage"] = res.Message;
            ModelState.AddModelError(string.Empty, res.Message);
            model.Applications = await _portalService.GetTCStatusAsync(studentId, CurrentTenantId);
            return View(model);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> DeleteLeave(Guid leaveId)
        {
            var studentId = CurrentStudentId;
            if (studentId == Guid.Empty) return Json(new { success = false, message = "No active student found." });

            var res = await _portalService.DeleteLeaveAsync(leaveId, studentId, CurrentTenantId);
            return Json(new { success = res.Success, message = res.Message });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> DeleteTC(Guid tcId)
        {
            var studentId = CurrentStudentId;
            if (studentId == Guid.Empty) return Json(new { success = false, message = "No active student found." });

            var res = await _portalService.DeleteTCAsync(tcId, studentId, CurrentTenantId);
            return Json(new { success = res.Success, message = res.Message });
        }

        [HttpGet]
        public async Task<IActionResult> PrintTC(Guid id)
        {
            var studentId = CurrentStudentId;
            if (studentId == Guid.Empty) return View("NoStudentLinked");

            var vm = await _portalService.GetTCForPrintAsync(id, studentId, CurrentTenantId);
            if (vm == null) return NotFound("Transfer Certificate record not found.");

            return View("~/Views/TransferCertificate/Print.cshtml", vm);
        }
    }
}
