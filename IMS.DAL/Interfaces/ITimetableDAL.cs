using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using IMS.Models.Entities;

namespace IMS.DAL.Interfaces
{
    public interface ITimetableDAL
    {
        Task<Timetable?> GetByIdAsync(Guid id, Guid tenantId);
        Task<List<Timetable>> GetAllAsync(Guid tenantId, Guid? batchId, Guid? branchId, Guid? staffId = null, Guid? academicYearId = null);
        Task<bool> HasConflictAsync(Guid tenantId, Guid batchId, int dayOfWeek, TimeSpan start, TimeSpan end, Guid? excludeId);
        Task<string?> GetConflictReasonAsync(Guid tenantId, Guid batchId, Guid staffId, Guid? classroomId, int dayOfWeek, TimeSpan start, TimeSpan end, DateTime? effectiveFrom, DateTime? effectiveTo, Guid? excludeId);
        Task<Guid> CreateAsync(Timetable t);
        Task<bool> UpdateAsync(Timetable t);
        Task<bool> DeleteAsync(Guid id, Guid tenantId);
    }
}
