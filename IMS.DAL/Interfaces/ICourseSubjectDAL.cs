using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using IMS.Models.Entities;

namespace IMS.DAL.Interfaces
{
    public interface ICourseSubjectDAL
    {
        Task<List<CourseSubject>> GetAllAsync(Guid tenantId, Guid? academicYearId = null);
        Task<List<CourseSubject>> GetByCourseIdAsync(Guid courseId, Guid tenantId, Guid? academicYearId = null);
        Task<CourseSubject?> GetByIdAsync(Guid courseId, Guid subjectId, Guid tenantId, Guid? academicYearId = null);
        Task<bool> ExistsAsync(Guid courseId, Guid subjectId, Guid tenantId, Guid? academicYearId = null);
        Task<bool> SequenceExistsAsync(Guid courseId, int sequenceNo, Guid? excludeSubjectId, Guid tenantId, Guid? academicYearId = null);
        Task<int> GetNextSequenceNoAsync(Guid courseId, Guid tenantId, Guid? academicYearId = null);
        Task<bool> CreateAsync(CourseSubject cs);
        Task<bool> UpdateAsync(CourseSubject cs, Guid tenantId);
        Task<bool> DeleteAsync(Guid courseId, Guid subjectId, Guid tenantId, Guid? academicYearId = null);
        Task<int> CopyYearAsync(Guid tenantId, Guid sourceAcademicYearId, Guid targetAcademicYearId, Guid? courseId = null);
        Task<IMS.Models.Academic.MappingImpactSummary> GetMappingImpactAsync(Guid courseId, Guid subjectId);
    }
}
