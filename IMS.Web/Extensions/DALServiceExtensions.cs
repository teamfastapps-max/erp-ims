using IMS.DAL;
using IMS.DAL.Common;
using IMS.DAL.Interfaces;
using IMS.DAL.Repositories;

namespace IMS.Web.Extensions
{
    public static class DALServiceExtensions
    {
        public static IServiceCollection AddIMSDataAccess(this IServiceCollection services)
        {
            services.AddScoped<DBHelper>();

            services.AddScoped<IMasterDAL, MasterDAL>();
            services.AddScoped<IDropdownDAL, DropdownDAL>();
            services.AddScoped<IStudentDAL, StudentDAL>();
            services.AddScoped<IGuardianDAL, GuardianDAL>();
            services.AddScoped<IBatchDAL, BatchDAL>();
            services.AddScoped<ICourseSubjectDAL, CourseSubjectDAL>();
            services.AddScoped<IEnrollmentDAL, EnrollmentDAL>();
            services.AddScoped<ITimetableDAL, TimetableDAL>();
            services.AddScoped<IAcademicDeliveryDAL, AcademicDeliveryDAL>();
            services.AddScoped<IAdmissionWindowDAL, AdmissionWindowDAL>();
            services.AddScoped<IIdCardDAL, IdCardDAL>();
            services.AddScoped<IAdmissionApplicationDAL, AdmissionApplicationDAL>();

            services.AddScoped<IExpenseDAL, ExpenseDAL>();
            services.AddScoped<IExpenseCategoryDAL, ExpenseCategoryDAL>();
            services.AddScoped<IExpenseOpsDAL, ExpenseOpsDAL>();
            services.AddScoped<IInventoryOpsDAL, InventoryOpsDAL>();
            services.AddScoped<IStaffDAL, StaffDAL>();
            services.AddScoped<IAttendanceSessionDAL, AttendanceSessionDAL>();
            services.AddScoped<IAttendanceRecordDAL, AttendanceRecordDAL>();
            services.AddScoped<IExamDAL, ExamDAL>();
            services.AddScoped<IExamSubjectDAL, ExamSubjectDAL>();
            services.AddScoped<IMarkDAL, MarkDAL>();
            services.AddScoped<IResultDAL, ResultDAL>();
            services.AddScoped<IExamRollNumberDAL, ExamRollNumberDAL>();
            services.AddScoped<IExamAttendanceDAL, ExamAttendanceDAL>();
            services.AddScoped<IExamMarksDAL, ExamMarksDAL>();
            services.AddScoped<IExamResultsDAL, ExamResultsDAL>();
            services.AddScoped<IExamAnalyticsDAL, ExamAnalyticsDAL>();
            services.AddScoped<IPortalExaminationDAL, PortalExaminationDAL>();
            services.AddScoped<IExamPromotionDAL, ExamPromotionDAL>();
            services.AddScoped<IExamManagementDAL, ExamManagementDAL>();
            services.AddScoped<IFeeStructureDAL, FeeStructureDAL>();
            services.AddScoped<IFeeStructureItemDAL, FeeStructureItemDAL>();
            services.AddScoped<IFeeInvoiceDAL, FeeInvoiceDAL>();
            services.AddScoped<IPaymentDAL, PaymentDAL>();
            services.AddScoped<ITeacherDAL, TeacherDAL>();
            services.AddScoped<ITeacherAttendanceDAL, TeacherAttendanceDAL>();
            services.AddScoped<ITeacherLeaveDAL, TeacherLeaveDAL>();
            services.AddScoped<IStudentLeaveDAL, StudentLeaveDAL>();
            services.AddScoped<ITransferCertificateDAL, TransferCertificateDAL>();
            services.AddScoped<IStudentPortalDAL, StudentPortalDAL>();
            services.AddScoped<IAnnouncementDAL, AnnouncementDAL>();
            services.AddScoped<ISubjectSyllabusDAL, SubjectSyllabusDAL>();
            services.AddScoped<IHomeTaskDAL, HomeTaskDAL>();
            services.AddScoped<IMockTestDAL, MockTestDAL>();
            services.AddScoped<INotificationConfigDAL, NotificationConfigDAL>();
            services.AddScoped<INotificationDAL, NotificationDAL>();
            services.AddScoped<IDataBackupDAL, DataBackupDAL>();
            services.AddScoped<ISidebarMenuDAL, SidebarMenuDAL>();
            services.AddScoped<ITenantWebsiteDAL, TenantWebsiteDAL>();
            services.AddScoped<IAdminDashboardDAL, AdminDashboardDAL>();

            return services;
        }
    }
}
