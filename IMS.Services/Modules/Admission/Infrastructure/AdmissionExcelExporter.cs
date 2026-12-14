using System;
using System.Collections.Generic;
using System.IO;
using ClosedXML.Excel;
using IMS.Models.Modules.Admission;

namespace IMS.Services.Modules.Admission.Infrastructure
{
    public static class AdmissionExcelExporter
    {
        public static byte[] ExportQueue(IReadOnlyList<StudentApplication> items, AdmissionQueueFilter filter)
        {
            using var wb = new XLWorkbook();
            var ws = wb.Worksheets.Add("Admissions");

            ws.Cell(1, 1).Value = "Student Admissions Register";
            ws.Cell(1, 1).Style.Font.Bold = true;
            ws.Cell(1, 1).Style.Font.FontSize = 14;
            ws.Cell(2, 1).Value = $"Generated: {DateTime.Now:dd MMM yyyy HH:mm} | Filter Status: {filter.Status ?? "ALL"} | Total: {items.Count}";

            string[] headers =
            {
                "Application No", "Type", "Applicant Name", "DOB", "Gender",
                "Phone", "Email", "Session", "Class", "Section",
                "Status", "Net Fee (INR)", "Paid (INR)", "Balance (INR)", "Admission No", "Created At"
            };

            for (int c = 0; c < headers.Length; c++)
            {
                var cell = ws.Cell(4, c + 1);
                cell.Value = headers[c];
                cell.Style.Font.Bold = true;
                cell.Style.Font.FontColor = XLColor.White;
                cell.Style.Fill.BackgroundColor = XLColor.FromHtml("#1e293b");
            }

            int row = 5;
            foreach (var app in items)
            {
                ws.Cell(row, 1).Value = app.ApplicationNo;
                ws.Cell(row, 2).Value = app.AdmissionType.ToString();
                ws.Cell(row, 3).Value = app.FullName;
                ws.Cell(row, 4).Value = app.DateOfBirth?.ToString("dd-MMM-yyyy") ?? "-";
                ws.Cell(row, 5).Value = app.Gender ?? "-";
                ws.Cell(row, 6).Value = app.Phone ?? "-";
                ws.Cell(row, 7).Value = app.Email ?? "-";
                ws.Cell(row, 8).Value = app.SessionName ?? "-";
                ws.Cell(row, 9).Value = app.ClassName ?? "-";
                ws.Cell(row, 10).Value = app.SectionName ?? "-";
                ws.Cell(row, 11).Value = app.Status.ToString();
                ws.Cell(row, 12).Value = app.NetPayableAmount;
                ws.Cell(row, 13).Value = app.PaidAmount;
                ws.Cell(row, 14).Value = app.BalanceAmount;
                ws.Cell(row, 15).Value = app.EnrolledStudentAdmissionNo ?? "-";
                ws.Cell(row, 16).Value = app.CreatedAt.ToString("dd-MMM-yyyy HH:mm");
                ws.Range(row, 12, row, 14).Style.NumberFormat.Format = "#,##0.00";
                row++;
            }

            ws.Columns().AdjustToContents();
            using var ms = new MemoryStream();
            wb.SaveAs(ms);
            return ms.ToArray();
        }
    }
}
