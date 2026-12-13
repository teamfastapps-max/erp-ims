using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using IMS.Models.Modules.Admission;
using SkiaSharp;

namespace IMS.Services.Modules.Admission.Infrastructure
{
    public static class AdmissionLetterPdfRenderer
    {
        public static byte[] RenderConfirmationLetter(StudentApplication app, IReadOnlyList<AdmissionPaymentRecord> payments)
        {
            using var ms = new MemoryStream();
            using var doc = SKDocument.CreatePdf(ms);
            const float pageW = 595f;
            const float pageH = 842f;

            using var headerBg = new SKPaint { Color = SKColor.Parse("#0f172a"), IsAntialias = true };
            using var accentPaint = new SKPaint { Color = SKColor.Parse("#2563eb"), IsAntialias = true };
            using var badgeEnrolled = new SKPaint { Color = SKColor.Parse("#15803d"), IsAntialias = true };
            using var badgeApproved = new SKPaint { Color = SKColor.Parse("#0369a1"), IsAntialias = true };
            using var tableHdr = new SKPaint { Color = SKColor.Parse("#f1f5f9"), IsAntialias = true };
            using var borderPaint = new SKPaint { Color = SKColor.Parse("#cbd5e1"), StrokeWidth = 0.8f, Style = SKPaintStyle.Stroke };

            using var titlePaint = new SKPaint { Color = SKColors.White, TextSize = 17, IsAntialias = true, Typeface = SKTypeface.FromFamilyName("Arial", SKFontStyle.Bold) };
            using var subWhite = new SKPaint { Color = SKColor.Parse("#cbd5e1"), TextSize = 9.5f, IsAntialias = true, Typeface = SKTypeface.FromFamilyName("Arial", SKFontStyle.Normal) };
            using var badgeText = new SKPaint { Color = SKColors.White, TextSize = 9, IsAntialias = true, Typeface = SKTypeface.FromFamilyName("Arial", SKFontStyle.Bold) };
            using var h2Paint = new SKPaint { Color = SKColor.Parse("#0f172a"), TextSize = 12, IsAntialias = true, Typeface = SKTypeface.FromFamilyName("Arial", SKFontStyle.Bold) };
            using var bodyPaint = new SKPaint { Color = SKColor.Parse("#334155"), TextSize = 9.5f, IsAntialias = true, Typeface = SKTypeface.FromFamilyName("Arial", SKFontStyle.Normal) };
            using var boldPaint = new SKPaint { Color = SKColor.Parse("#0f172a"), TextSize = 9.5f, IsAntialias = true, Typeface = SKTypeface.FromFamilyName("Arial", SKFontStyle.Bold) };

            var canvas = doc.BeginPage(pageW, pageH);

            // Header Banner
            canvas.DrawRect(0, 0, pageW, 92, headerBg);
            canvas.DrawRoundRect(36, 20, 48, 48, 8, 8, accentPaint);
            canvas.DrawText("IMS", 44, 51, new SKPaint { Color = SKColors.White, TextSize = 16, IsAntialias = true, Typeface = SKTypeface.FromFamilyName("Arial", SKFontStyle.Bold) });

            canvas.DrawText("ADMISSION CONFIRMATION & FEE RECEIPT", 96, 40, titlePaint);
            canvas.DrawText($"Institute Management System  |  Session: {app.SessionName ?? "Current Academic Session"}", 96, 56, subWhite);
            canvas.DrawText($"Generated: {DateTime.Now:dd MMM yyyy HH:mm}", 96, 70, subWhite);

            var statusPaint = app.Status == ApplicationStatus.ENROLLED ? badgeEnrolled : badgeApproved;
            canvas.DrawRoundRect(pageW - 132, 28, 96, 24, 5, 5, statusPaint);
            canvas.DrawText(app.Status.ToString(), pageW - 118, 44, badgeText);

            float y = 116;
            canvas.DrawText("STUDENT & ADMISSION SUMMARY", 36, y, h2Paint);
            y += 16;
            canvas.DrawLine(36, y, pageW - 36, y, borderPaint);
            y += 18;

            void RowPair(string l1, string v1, string l2, string v2)
            {
                canvas.DrawText(l1, 36, y, boldPaint);
                canvas.DrawText(v1, 145, y, bodyPaint);
                canvas.DrawText(l2, 315, y, boldPaint);
                canvas.DrawText(v2, 425, y, bodyPaint);
                y += 18;
            }

            RowPair("Application No:", app.ApplicationNo, "Admission No:", app.EnrolledStudentAdmissionNo ?? "Pending Enrollment");
            RowPair("Applicant Name:", app.FullName, "Admission Type:", app.AdmissionType.ToString());
            RowPair("Class Applied:", app.ClassName ?? "-", "Allocated Section:", app.SectionName ?? "-");
            RowPair("Date of Birth:", app.DateOfBirth?.ToString("dd MMM yyyy") ?? "-", "Gender:", app.Gender ?? "-");
            RowPair("Contact Phone:", app.Phone ?? "-", "Email:", app.Email ?? "-");

            var primaryG = app.Guardians.FirstOrDefault(g => g.IsPrimary) ?? app.Guardians.FirstOrDefault();
            RowPair("Guardian:", primaryG?.FullName ?? "-", "Guardian Phone:", primaryG?.Phone ?? "-");

            y += 12;
            canvas.DrawText("FEE SUMMARY & PAYMENT RECEIPTS", 36, y, h2Paint);
            y += 14;
            canvas.DrawLine(36, y, pageW - 36, y, borderPaint);
            y += 18;

            RowPair("Gross Fee:", $"INR {app.GrossAmount:N2}", "Concession:", $"INR {app.DiscountAmount:N2}");
            RowPair("Tax / Late Fee:", $"INR {app.TaxAmount + app.LateFeeAmount:N2}", "Net Payable:", $"INR {app.NetPayableAmount:N2}");
            RowPair("Total Paid:", $"INR {app.PaidAmount:N2}", "Outstanding Balance:", $"INR {app.BalanceAmount:N2}");

            y += 10;
            canvas.DrawRect(36, y, pageW - 72, 22, tableHdr);
            canvas.DrawText("Receipt No", 44, y + 15, boldPaint);
            canvas.DrawText("Date", 170, y + 15, boldPaint);
            canvas.DrawText("Mode", 285, y + 15, boldPaint);
            canvas.DrawText("Reference", 365, y + 15, boldPaint);
            canvas.DrawText("Amount (INR)", 475, y + 15, boldPaint);
            y += 28;

            if (payments.Count == 0)
            {
                canvas.DrawText("No payment receipts recorded yet.", 44, y, bodyPaint);
                y += 18;
            }
            else
            {
                foreach (var p in payments)
                {
                    if (y > pageH - 120)
                    {
                        doc.EndPage();
                        canvas = doc.BeginPage(pageW, pageH);
                        y = 44;
                    }
                    canvas.DrawText(p.ReceiptNo, 44, y, bodyPaint);
                    canvas.DrawText(p.PaidAt.ToString("dd MMM yyyy"), 170, y, bodyPaint);
                    canvas.DrawText(p.Mode, 285, y, bodyPaint);
                    canvas.DrawText((p.Reference ?? "-").Length > 18 ? p.Reference![..18] : (p.Reference ?? "-"), 365, y, bodyPaint);
                    canvas.DrawText($"{p.Amount:N2}", 475, y, boldPaint);
                    y += 18;
                }
            }

            // Signature Footer
            float fy = Math.Max(y + 40, pageH - 95);
            canvas.DrawLine(36, fy, pageW - 36, fy, borderPaint);
            canvas.DrawText("Authorized Signatory (Admissions Office)", 36, fy + 22, boldPaint);
            canvas.DrawText("This is a system-generated admission confirmation & fee receipt.", 36, fy + 40, bodyPaint);

            doc.EndPage();
            doc.Close();
            return ms.ToArray();
        }
    }
}
