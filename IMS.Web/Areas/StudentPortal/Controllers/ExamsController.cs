using System;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Mvc;
using IMS.Services.Interfaces;
using IMS.DAL.Interfaces;
using IMS.Web.Extensions;

namespace IMS.Web.Areas.StudentPortal.Controllers
{
    public class ExamsController : StudentPortalBaseController
    {
        private readonly IStudentPortalService _portalService;
        private readonly IPortalExaminationDAL _portalExamDAL;

        public ExamsController(IStudentPortalService portalService, IPortalExaminationDAL portalExamDAL)
        {
            _portalService = portalService;
            _portalExamDAL = portalExamDAL;
        }

        [HttpGet]
        public async Task<IActionResult> AdmitCard(Guid? examId = null)
        {
            var studentId = CurrentStudentId;
            if (studentId == Guid.Empty) return View("NoStudentLinked");

            var vm = await _portalService.GetAdmitCardAsync(studentId, CurrentTenantId, examId);
            if (vm.HasAdmitCard)
            {
                var qrPayload = $"ADM|{vm.ExamCode ?? vm.ExamId.ToString("N")[..8]}|{vm.RollNumber ?? vm.StudentCode}|{vm.StudentId:N}";
                ViewBag.AdmitCardQrSvg = QrCodeSvgHelper.GenerateSvg(qrPayload, 76, "#1b2230");
            }
            return View(vm);
        }

        [HttpGet]
        public async Task<IActionResult> MarkSheet()
        {
            var studentId = CurrentStudentId;
            if (studentId == Guid.Empty) return View("NoStudentLinked");

            var vm = await _portalService.GetMarkSheetAsync(studentId, CurrentTenantId);
            return View(vm);
        }

        [HttpGet]
        public async Task<IActionResult> Routine()
        {
            var studentId = CurrentStudentId;
            if (studentId == Guid.Empty) return View("NoStudentLinked");

            var vm = await _portalExamDAL.GetUpcomingExamsAsync(studentId, CurrentTenantId);
            return View(vm);
        }

        [HttpGet]
        public async Task<IActionResult> ExamSchedule(Guid examId)
        {
            var studentId = CurrentStudentId;
            if (studentId == Guid.Empty) return View("NoStudentLinked");

            var vm = await _portalExamDAL.GetExamRoutineAsync(examId, studentId, CurrentTenantId);
            if (vm == null) return NotFound();
            return View(vm);
        }

        [HttpGet]
        public async Task<IActionResult> Results()
        {
            var studentId = CurrentStudentId;
            if (studentId == Guid.Empty) return View("NoStudentLinked");

            var results = await _portalExamDAL.GetPublishedResultsAsync(studentId, CurrentTenantId);
            return View(results);
        }

        [HttpGet]
        public async Task<IActionResult> ExamMarksheet(Guid examId)
        {
            var studentId = CurrentStudentId;
            if (studentId == Guid.Empty) return View("NoStudentLinked");

            var vm = await _portalExamDAL.GetMarksheetAsync(examId, studentId, CurrentTenantId);
            if (vm == null) return NotFound();
            return View(vm);
        }

        [HttpGet]
        public async Task<IActionResult> ExamAttendance(Guid examId)
        {
            var studentId = CurrentStudentId;
            if (studentId == Guid.Empty) return View("NoStudentLinked");

            var records = await _portalExamDAL.GetExamAttendanceAsync(examId, studentId, CurrentTenantId);
            return View(records);
        }
    }
}
