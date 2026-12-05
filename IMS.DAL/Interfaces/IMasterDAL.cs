// IMS.DAL/Interfaces/IMasterDAL.cs
using System;
using System.Collections.Generic;
using IMS.Models.Common.Master;

namespace IMS.DAL.Interfaces
{
    public interface IMasterDAL
    {
        List<Dictionary<string, object>> GetAll(MasterConfig config, Guid? tenantId = null);
        Dictionary<string, object>? GetById(MasterConfig config, Guid id, Guid? tenantId = null);
        Guid Insert(MasterConfig config, Dictionary<string, object> values, Guid tenantId, Guid createdBy);
        bool Update(MasterConfig config, Guid id, Dictionary<string, object> values, Guid tenantId, Guid updatedBy);
        bool Delete(MasterConfig config, Guid id, Guid? tenantId = null);
        bool ToggleActive(MasterConfig config, Guid id, Guid? tenantId = null);
        bool ExistsByField(MasterConfig config, string columnName, object value, Guid? excludeId = null, Guid? tenantId = null);
    }
}
