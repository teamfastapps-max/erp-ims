using System;
using System.Threading.Tasks;
using IMS.Models.ViewModels;

namespace IMS.Services.Interfaces
{
    public interface ICourseSubjectService
    {
        Task<CourseSubjectIndexViewModel> GetListAsync(Guid tenantId, Guid? courseId, Guid? academicYearId = null);
        Task<CourseSubjectFormViewModel?> GetForEditAsync(Guid courseId, Guid subjectId, Guid tenantId, Guid? academicYearId = null);
        Task<int> GetNextSequenceNoAsync(Guid courseId, Guid tenantId, Guid? academicYearId = null);
        Task<ServiceResult> CreateAsync(CourseSubjectFormViewModel model, Guid tenantId);
        Task<ServiceResult> UpdateAsync(CourseSubjectFormViewModel model, Guid tenantId);
        Task<ServiceResult> DeleteAsync(Guid courseId, Guid subjectId, Guid tenantId, Guid? academicYearId = null);
        Task<ServiceResult> CopyFromPreviousYearAsync(Guid tenantId, Guid sourceAcademicYearId, Guid targetAcademicYearId, Guid? courseId = null);
        Task<ServiceResult> BulkAssignAsync(Guid tenantId, Guid courseId, Guid? academicYearId, System.Collections.Generic.List<Guid> subjectIds, string subjectType = "Core");
        Task<IMS.Models.Academic.MappingImpactSummary> GetImpactAsync(Guid courseId, Guid subjectId);

        void PopulateDropdowns(CourseSubjectFormViewModel vm, Guid tenantId);
    }
}
