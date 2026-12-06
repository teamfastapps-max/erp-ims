using System;
using System.Collections.Generic;
using System.Linq;
using IMS.Models.Common.Dropdown;
using IMS.Services.Interfaces;
using Microsoft.AspNetCore.Mvc.Rendering;

namespace IMS.Services.Common
{
    /// <summary>
    /// Shared helper to build active-only SelectListItems exclusively from Master/Dropdown tables.
    /// Eliminates duplicated fallback code and ensures inactive/deleted masters never leak into dropdowns.
    /// </summary>
    public static class MasterSelectListHelper
    {
        public static List<SelectListItem> BuildSelectList(
            IDropdownService? dropdownService,
            IMasterService? masterService,
            string entityType,
            string? selectedValue = null,
            string? parentId = null,
            bool activeOnly = true)
        {
            if (dropdownService != null)
            {
                try
                {
                    var req = new DropdownRequestModel
                    {
                        EntityType = entityType,
                        ParentId = parentId,
                        ActiveOnly = activeOnly
                    };
                    var items = dropdownService.GetDropdown(req);
                    if (items != null && items.Count > 0)
                    {
                        return items
                            .Where(i => !activeOnly || i.IsActive)
                            .Select(i => new SelectListItem
                            {
                                Value = i.Value,
                                Text = !string.IsNullOrWhiteSpace(i.Code) && i.Text != null && !i.Text.Contains(i.Code, StringComparison.OrdinalIgnoreCase)
                                    ? $"{i.Text} ({i.Code})"
                                    : i.Text,
                                Selected = !string.IsNullOrWhiteSpace(selectedValue) &&
                                           string.Equals(i.Value, selectedValue, StringComparison.OrdinalIgnoreCase)
                            })
                            .ToList();
                    }
                }
                catch
                {
                    // Fall back cleanly to IMasterService below
                }
            }

            if (masterService != null)
            {
                try
                {
                    var masterItems = masterService.GetAll(entityType);
                    if (masterItems != null && masterItems.Count > 0)
                    {
                        var list = new List<SelectListItem>();
                        foreach (var item in masterItems)
                        {
                            if (activeOnly && !IsRowActive(item))
                                continue;

                            var keyEntry = item.FirstOrDefault(kvp => kvp.Key.EndsWith("_Id", StringComparison.OrdinalIgnoreCase));
                            var id = keyEntry.Value?.ToString() ?? string.Empty;
                            if (string.IsNullOrWhiteSpace(id)) continue;

                            var displayName = item.FirstOrDefault(kvp => kvp.Key.EndsWith("_Name", StringComparison.OrdinalIgnoreCase)).Value?.ToString();
                            if (string.IsNullOrWhiteSpace(displayName))
                                displayName = item.FirstOrDefault(kvp => kvp.Key.EndsWith("_FullName", StringComparison.OrdinalIgnoreCase)).Value?.ToString();

                            if (string.IsNullOrWhiteSpace(displayName))
                            {
                                var firstName = item.FirstOrDefault(kvp => kvp.Key.EndsWith("_FirstName", StringComparison.OrdinalIgnoreCase)).Value?.ToString() ?? string.Empty;
                                var lastName = item.FirstOrDefault(kvp => kvp.Key.EndsWith("_LastName", StringComparison.OrdinalIgnoreCase)).Value?.ToString() ?? string.Empty;
                                displayName = $"{firstName} {lastName}".Trim();
                            }

                            if (string.IsNullOrWhiteSpace(displayName))
                                displayName = item.Values.ElementAtOrDefault(1)?.ToString() ?? id;

                            list.Add(new SelectListItem
                            {
                                Value = id,
                                Text = displayName,
                                Selected = !string.IsNullOrWhiteSpace(selectedValue) &&
                                           string.Equals(id, selectedValue, StringComparison.OrdinalIgnoreCase)
                            });
                        }
                        return list;
                    }
                }
                catch
                {
                    // Return empty list rather than falling back to hardcoded lists
                }
            }

            return new List<SelectListItem>();
        }

        private static bool IsRowActive(Dictionary<string, object> row)
        {
            var deleted = row.FirstOrDefault(kvp => kvp.Key.EndsWith("_DeletedAt", StringComparison.OrdinalIgnoreCase)).Value;
            if (deleted != null && deleted != DBNull.Value && !string.IsNullOrWhiteSpace(deleted.ToString()))
                return false;

            var isActive = row.FirstOrDefault(kvp => kvp.Key.EndsWith("_IsActive", StringComparison.OrdinalIgnoreCase)).Value;
            if (isActive != null && isActive != DBNull.Value)
            {
                if (isActive is bool b) return b;
                var s = isActive.ToString()?.Trim();
                if (bool.TryParse(s, out var parsed)) return parsed;
                if (s == "0") return false;
            }

            var status = row.FirstOrDefault(kvp => kvp.Key.EndsWith("_Status", StringComparison.OrdinalIgnoreCase)).Value?.ToString();
            if (!string.IsNullOrWhiteSpace(status))
            {
                return string.Equals(status.Trim(), "Active", StringComparison.OrdinalIgnoreCase);
            }

            return true;
        }
    }
}
