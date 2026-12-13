using System;
using System.IO;
using IMS.Models.Modules.Hostel;
using SkiaSharp;

namespace IMS.Services.Modules.Hostel
{
    public static class HostelInvoicePdfRenderer
    {
        public static byte[] Render(HostelInvoice inv, HostelSettings settings)
        {
            using var ms = new MemoryStream();
            using var doc = SKDocument.CreatePdf(ms);
            const float pageW = 595f;
            const float pageH = 842f;

            using var headerBg = new SKPaint { Color = SKColor.Parse("#1e293b"), IsAntialias = true };
            using var badgePaid = new SKPaint { Color = SKColor.Parse("#15803d"), IsAntialias = true };
            using var badgeUnpaid = new SKPaint { Color = SKColor.Parse("#b91c1c"), IsAntialias = true };
            using var badgePartial = new SKPaint { Color = SKColor.Parse("#b45309"), IsAntialias = true };
            using var tableHdr = new SKPaint { Color = SKColor.Parse("#f1f5f9"), IsAntialias = true };
            using var borderPaint = new SKPaint { Color = SKColor.Parse("#cbd5e1"), StrokeWidth = 0.8f, Style = SKPaintStyle.Stroke };

            using var whiteTitle = new SKPaint { Color = SKColors.White, TextSize = 17, IsAntialias = true, Typeface = SKTypeface.FromFamilyName("Arial", SKFontStyle.Bold) };
            using var whiteSub = new SKPaint { Color = SKColor.Parse("#cbd5e1"), TextSize = 9, IsAntialias = true, Typeface = SKTypeface.FromFamilyName("Arial", SKFontStyle.Normal) };
            using var whiteBadge = new SKPaint { Color = SKColors.White, TextSize = 9, IsAntialias = true, Typeface = SKTypeface.FromFamilyName("Arial", SKFontStyle.Bold) };
            using var h2Paint = new SKPaint { Color = SKColor.Parse("#0f172a"), TextSize = 11, IsAntialias = true, Typeface = SKTypeface.FromFamilyName("Arial", SKFontStyle.Bold) };
            using var bodyPaint = new SKPaint { Color = SKColor.Parse("#334155"), TextSize = 9.5f, IsAntialias = true, Typeface = SKTypeface.FromFamilyName("Arial", SKFontStyle.Normal) };
            using var boldPaint = new SKPaint { Color = SKColor.Parse("#0f172a"), TextSize = 9.5f, IsAntialias = true, Typeface = SKTypeface.FromFamilyName("Arial", SKFontStyle.Bold) };

            var canvas = doc.BeginPage(pageW, pageH);

            // Top Banner / Hostel Logo Mark
            canvas.DrawRect(0, 0, pageW, 92, headerBg);
            canvas.DrawRoundRect(36, 20, 48, 48, 8, 8, new SKPaint { Color = SKColor.Parse("#3b82f6"), IsAntialias = true });
            canvas.DrawText("H", 51, 52, new SKPaint { Color = SKColors.White, TextSize = 24, IsAntialias = true, Typeface = SKTypeface.FromFamilyName("Arial", SKFontStyle.Bold) });

            canvas.DrawText(settings.HostelName, 96, 38, whiteTitle);
            canvas.DrawText(settings.Address ?? "Residential Hostel Campus", 96, 54, whiteSub);
            canvas.DrawText($"Phone: {settings.Phone ?? "-"}   |   Email: {settings.Email ?? "-"}", 96, 68, whiteSub);

            // Status Pill
            var stPaint = inv.Status == "PAID" ? badgePaid : (inv.Status == "PARTIAL" ? badgePartial : badgeUnpaid);
            canvas.DrawRoundRect(pageW - 126, 28, 90, 24, 5, 5, stPaint);
            canvas.DrawText(inv.Status, pageW - 106, 44, whiteBadge);

            // Invoice Meta & Student Details
            float y = 116;
            canvas.DrawText($"INVOICE: {inv.InvoiceNo}", 36, y, h2Paint);
            canvas.DrawText($"Issue Date: {inv.IssueDate:dd MMM yyyy}   |   Due Date: {inv.DueDate:dd MMM yyyy}", 36, y + 16, bodyPaint);
            canvas.DrawText($"Type: {inv.InvoiceType}" + (string.IsNullOrEmpty(inv.BillingMonth) ? "" : $" ({inv.BillingMonth})"), 36, y + 30, bodyPaint);

            canvas.DrawText("BILLED TO RESIDENT", 340, y, boldPaint);
            canvas.DrawText($"{inv.StudentName} ({inv.StudentCode})", 340, y + 15, boldPaint);
            canvas.DrawText($"Room / Bed: {inv.BedRoomLabel ?? "-"}", 340, y + 29, bodyPaint);
            canvas.DrawText($"Phone: {inv.StudentPhone}", 340, y + 43, bodyPaint);

            y += 62;
            canvas.DrawLine(36, y, pageW - 36, y, borderPaint);
            y += 16;

            // Itemized Table Header
            canvas.DrawRect(36, y, pageW - 72, 22, tableHdr);
            canvas.DrawText("#", 44, y + 15, boldPaint);
            canvas.DrawText("Description", 70, y + 15, boldPaint);
            canvas.DrawText("Qty", 360, y + 15, boldPaint);
            canvas.DrawText($"Rate ({settings.CurrencySymbol})", 410, y + 15, boldPaint);
            canvas.DrawText($"Amount ({settings.CurrencySymbol})", 485, y + 15, boldPaint);
            y += 28;

            int idx = 1;
            foreach (var it in inv.Items)
            {
                if (y > pageH - 170)
                {
                    doc.EndPage();
                    canvas = doc.BeginPage(pageW, pageH);
                    y = 42;
                }
                canvas.DrawText(idx.ToString(), 44, y, bodyPaint);
                canvas.DrawText(it.Description.Length > 52 ? it.Description[..52] + "..." : it.Description, 70, y, bodyPaint);
                canvas.DrawText($"{it.Quantity:0.##}", 360, y, bodyPaint);
                canvas.DrawText($"{it.UnitPrice:N2}", 410, y, bodyPaint);
                canvas.DrawText($"{it.Amount:N2}", 485, y, bodyPaint);
                y += 18;
                idx++;
            }

            y += 6;
            canvas.DrawLine(340, y, pageW - 36, y, borderPaint);
            y += 16;

            void DrawTotalRow(string label, decimal val, bool isBold = false)
            {
                var p = isBold ? boldPaint : bodyPaint;
                canvas.DrawText(label, 350, y, p);
                canvas.DrawText($"{settings.CurrencySymbol} {val:N2}", 475, y, p);
                y += 15;
            }

            DrawTotalRow("Subtotal:", inv.Subtotal);
            if (inv.Tax > 0) DrawTotalRow($"GST / Tax ({settings.TaxPercent:0.#}%):", inv.Tax);
            if (inv.LateFee > 0) DrawTotalRow("Late Fee:", inv.LateFee);
            if (inv.Discount > 0) DrawTotalRow("Discount / Waiver:", -inv.Discount);
            DrawTotalRow("Invoice Total:", inv.Total, true);
            DrawTotalRow("Paid Amount:", inv.PaidAmount);
            DrawTotalRow("Balance Due:", inv.Balance, true);

            if (!string.IsNullOrWhiteSpace(inv.Notes))
            {
                y += 8;
                canvas.DrawText("Notes: " + inv.Notes, 36, y, bodyPaint);
                y += 18;
            }

            // Payments / Receipt History
            if (inv.Payments.Count > 0)
            {
                y += 10;
                canvas.DrawLine(36, y, pageW - 36, y, borderPaint);
                y += 16;
                canvas.DrawText("PAYMENT RECEIPTS", 36, y, h2Paint);
                y += 16;
                foreach (var pay in inv.Payments)
                {
                    canvas.DrawText($"{pay.ReceiptNo} | {pay.PaidAt:dd MMM yyyy HH:mm} | {pay.Method} ({pay.Reference ?? "-"}) | {settings.CurrencySymbol} {pay.Amount:N2}", 42, y, bodyPaint);
                    y += 14;
                }
            }

            // Footer
            canvas.DrawLine(36, pageH - 48, pageW - 36, pageH - 48, borderPaint);
            canvas.DrawText($"Computer-generated hostel invoice & payment receipt — {settings.HostelName}", 36, pageH - 30, bodyPaint);

            doc.EndPage();
            doc.Close();
            return ms.ToArray();
        }
    }
}
