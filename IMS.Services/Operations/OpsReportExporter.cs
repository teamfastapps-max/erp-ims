using System;
using System.IO;
using ClosedXML.Excel;
using IMS.Models.Operations;
using SkiaSharp;

namespace IMS.Services.Operations
{
    public static class OpsReportExporter
    {
        public static byte[] BuildExcelWorkbook(OpsReportBundle bundle)
        {
            using var wb = new XLWorkbook();

            // 1. Summary & P&L
            var wsPnl = wb.Worksheets.Add("Income vs Expense");
            wsPnl.Cell(1, 1).Value = "Financial Summary (Income vs Expense / P&L)";
            wsPnl.Cell(1, 1).Style.Font.Bold = true;
            wsPnl.Cell(1, 1).Style.Font.FontSize = 14;
            wsPnl.Cell(2, 1).Value = $"Period: {bundle.FromDate:dd MMM yyyy} to {bundle.ToDate:dd MMM yyyy}";

            wsPnl.Cell(4, 1).Value = "Metric";
            wsPnl.Cell(4, 2).Value = "Amount (INR)";
            StyleHeader(wsPnl.Range(4, 1, 4, 2));

            wsPnl.Cell(5, 1).Value = "Total Fee Collections (incl. Store Sales)";
            wsPnl.Cell(5, 2).Value = bundle.TotalFeeCollections;
            wsPnl.Cell(6, 1).Value = "Of which Saleable Store Counter Sales";
            wsPnl.Cell(6, 2).Value = bundle.TotalCounterSales;
            wsPnl.Cell(7, 1).Value = "Total Net Expenses Paid (after reversals)";
            wsPnl.Cell(7, 2).Value = bundle.TotalExpensesPaid;
            wsPnl.Cell(8, 1).Value = "Net Surplus / (Deficit)";
            wsPnl.Cell(8, 2).FormulaA1 = "=B5-B7";
            wsPnl.Range(8, 1, 8, 2).Style.Font.Bold = true;
            wsPnl.Range(5, 2, 8, 2).Style.NumberFormat.Format = "#,##0.00";

            wsPnl.Cell(10, 1).Value = "Monthly Trend";
            wsPnl.Cell(10, 1).Style.Font.Bold = true;
            wsPnl.Cell(11, 1).Value = "Month";
            wsPnl.Cell(11, 2).Value = "Income";
            wsPnl.Cell(11, 3).Value = "Expense";
            wsPnl.Cell(11, 4).Value = "Net";
            StyleHeader(wsPnl.Range(11, 1, 11, 4));
            int row = 12;
            foreach (var m in bundle.MonthlyTrend)
            {
                wsPnl.Cell(row, 1).Value = m.MonthLabel;
                wsPnl.Cell(row, 2).Value = m.Income;
                wsPnl.Cell(row, 3).Value = m.Expense;
                wsPnl.Cell(row, 4).FormulaA1 = $"=B{row}-C{row}";
                wsPnl.Range(row, 2, row, 4).Style.NumberFormat.Format = "#,##0.00";
                row++;
            }
            wsPnl.Columns().AdjustToContents();

            // 2. Expense Register
            var wsExp = wb.Worksheets.Add("Expenses");
            string[] expHeaders = { "Expense No", "Date", "Category", "Department", "Vendor / Payee", "Mode", "Bill No", "Amount", "Tax", "Total", "Status" };
            WriteHeaderRow(wsExp, expHeaders);
            row = 2;
            foreach (var e in bundle.Expenses)
            {
                wsExp.Cell(row, 1).Value = e.EXP_ExpenseNumber;
                wsExp.Cell(row, 2).Value = e.EXP_ExpenseDate;
                wsExp.Cell(row, 2).Style.DateFormat.Format = "dd-MMM-yyyy";
                wsExp.Cell(row, 3).Value = e.CategoryName;
                wsExp.Cell(row, 4).Value = e.DepartmentName ?? "-";
                wsExp.Cell(row, 5).Value = e.VendorName ?? e.PayeeName ?? "-";
                wsExp.Cell(row, 6).Value = e.EXP_PaymentModeCode ?? "-";
                wsExp.Cell(row, 7).Value = e.BillNumber ?? "-";
                wsExp.Cell(row, 8).Value = e.EXP_Amount;
                wsExp.Cell(row, 9).Value = e.EXP_TaxAmount;
                wsExp.Cell(row, 10).Value = e.EXP_TotalAmount;
                wsExp.Cell(row, 11).Value = e.EXP_Status;
                wsExp.Range(row, 8, row, 10).Style.NumberFormat.Format = "#,##0.00";
                row++;
            }
            wsExp.Columns().AdjustToContents();

            // 3. Budget vs Actual
            var wsBud = wb.Worksheets.Add("Budget vs Actual");
            WriteHeaderRow(wsBud, new[] { "Budget Head", "Session", "Category", "Department", "Allocated", "Spent", "Utilization %" });
            row = 2;
            foreach (var b in bundle.BudgetActuals)
            {
                wsBud.Cell(row, 1).Value = b.BH_Name;
                wsBud.Cell(row, 2).Value = b.SessionName ?? "-";
                wsBud.Cell(row, 3).Value = b.CategoryName ?? "All";
                wsBud.Cell(row, 4).Value = b.DepartmentName ?? "All";
                wsBud.Cell(row, 5).Value = b.BH_AllocatedAmount;
                wsBud.Cell(row, 6).Value = b.SpentAmount;
                wsBud.Cell(row, 7).Value = b.UsedPercent;
                wsBud.Range(row, 5, row, 6).Style.NumberFormat.Format = "#,##0.00";
                row++;
            }
            wsBud.Columns().AdjustToContents();

            // 4. Stock Valuation
            var wsStk = wb.Worksheets.Add("Stock Valuation");
            WriteHeaderRow(wsStk, new[] { "SKU", "Item Name", "Category", "Type", "Unit", "Current Stock", "Reorder Level", "Unit Cost", "Valuation" });
            row = 2;
            foreach (var it in bundle.StockValuation)
            {
                wsStk.Cell(row, 1).Value = it.II_Sku;
                wsStk.Cell(row, 2).Value = it.II_Name;
                wsStk.Cell(row, 3).Value = it.CategoryName ?? "-";
                wsStk.Cell(row, 4).Value = it.II_ItemType;
                wsStk.Cell(row, 5).Value = it.UnitName ?? "-";
                wsStk.Cell(row, 6).Value = it.CurrentStock;
                wsStk.Cell(row, 7).Value = it.II_ReorderLevel;
                wsStk.Cell(row, 8).Value = it.II_PurchasePrice;
                wsStk.Cell(row, 9).Value = it.StockValuation;
                wsStk.Range(row, 8, row, 9).Style.NumberFormat.Format = "#,##0.00";
                row++;
            }
            wsStk.Columns().AdjustToContents();

            // 5. Vendor Ledger
            var wsVen = wb.Worksheets.Add("Vendor Ledger");
            WriteHeaderRow(wsVen, new[] { "Code", "Vendor Name", "GSTIN", "Phone", "Total Purchased", "Total Paid", "Outstanding" });
            row = 2;
            foreach (var v in bundle.VendorLedger)
            {
                wsVen.Cell(row, 1).Value = v.V_Code;
                wsVen.Cell(row, 2).Value = v.V_Name;
                wsVen.Cell(row, 3).Value = v.V_TaxNumber ?? "-";
                wsVen.Cell(row, 4).Value = v.V_Phone ?? "-";
                wsVen.Cell(row, 5).Value = v.TotalPurchased;
                wsVen.Cell(row, 6).Value = v.TotalPaid;
                wsVen.Cell(row, 7).FormulaA1 = $"=E{row}-F{row}";
                wsVen.Range(row, 5, row, 7).Style.NumberFormat.Format = "#,##0.00";
                row++;
            }
            wsVen.Columns().AdjustToContents();

            // 6. Fixed Asset Register
            var wsAst = wb.Worksheets.Add("Asset Register");
            WriteHeaderRow(wsAst, new[] { "Asset Tag", "Item Name", "Store", "Custodian", "Location", "Condition", "Purchase Date", "Cost", "Book Value", "Status" });
            row = 2;
            foreach (var a in bundle.Assets)
            {
                wsAst.Cell(row, 1).Value = a.FA_AssetTag;
                wsAst.Cell(row, 2).Value = a.ItemName;
                wsAst.Cell(row, 3).Value = a.StoreName;
                wsAst.Cell(row, 4).Value = a.FA_CustodianName ?? "-";
                wsAst.Cell(row, 5).Value = a.FA_Location ?? "-";
                wsAst.Cell(row, 6).Value = a.FA_Condition;
                wsAst.Cell(row, 7).Value = a.FA_PurchaseDate;
                wsAst.Cell(row, 7).Style.DateFormat.Format = "dd-MMM-yyyy";
                wsAst.Cell(row, 8).Value = a.FA_PurchaseCost;
                wsAst.Cell(row, 9).Value = a.BookValue;
                wsAst.Cell(row, 10).Value = a.FA_Status;
                wsAst.Range(row, 8, row, 9).Style.NumberFormat.Format = "#,##0.00";
                row++;
            }
            wsAst.Columns().AdjustToContents();

            // 7. Cash & Bank Book
            var wsCb = wb.Worksheets.Add("Cash & Bank Book");
            WriteHeaderRow(wsCb, new[] { "Date", "Account", "Mode", "Debit (+)", "Credit (-)", "Description" });
            row = 2;
            foreach (var c in bundle.CashBankBook)
            {
                wsCb.Cell(row, 1).Value = c.Date;
                wsCb.Cell(row, 1).Style.DateFormat.Format = "dd-MMM-yyyy";
                wsCb.Cell(row, 2).Value = c.Account;
                wsCb.Cell(row, 3).Value = c.Mode;
                wsCb.Cell(row, 4).Value = c.Debit;
                wsCb.Cell(row, 5).Value = c.Credit;
                wsCb.Cell(row, 6).Value = c.Description;
                wsCb.Range(row, 4, row, 5).Style.NumberFormat.Format = "#,##0.00";
                row++;
            }
            wsCb.Columns().AdjustToContents();

            using var ms = new MemoryStream();
            wb.SaveAs(ms);
            return ms.ToArray();
        }

        private static void StyleHeader(IXLRange range)
        {
            range.Style.Font.Bold = true;
            range.Style.Fill.BackgroundColor = XLColor.FromHtml("#1e293b");
            range.Style.Font.FontColor = XLColor.White;
        }

        private static void WriteHeaderRow(IXLWorksheet ws, string[] headers)
        {
            for (int i = 0; i < headers.Length; i++)
                ws.Cell(1, i + 1).Value = headers[i];
            StyleHeader(ws.Range(1, 1, 1, headers.Length));
        }

        public static byte[] BuildPdfReport(OpsReportBundle bundle)
        {
            using var ms = new MemoryStream();
            using var doc = SKDocument.CreatePdf(ms);
            float pageW = 595f, pageH = 842f; // A4

            using var titlePaint = new SKPaint { Color = SKColor.Parse("#0f172a"), TextSize = 16, IsAntialias = true, Typeface = SKTypeface.FromFamilyName("Arial", SKFontStyle.Bold) };
            using var h2Paint = new SKPaint { Color = SKColor.Parse("#1e40af"), TextSize = 11, IsAntialias = true, Typeface = SKTypeface.FromFamilyName("Arial", SKFontStyle.Bold) };
            using var textPaint = new SKPaint { Color = SKColor.Parse("#334155"), TextSize = 9, IsAntialias = true, Typeface = SKTypeface.FromFamilyName("Arial", SKFontStyle.Normal) };
            using var boldPaint = new SKPaint { Color = SKColor.Parse("#0f172a"), TextSize = 9, IsAntialias = true, Typeface = SKTypeface.FromFamilyName("Arial", SKFontStyle.Bold) };
            using var linePaint = new SKPaint { Color = SKColor.Parse("#cbd5e1"), StrokeWidth = 0.8f };

            var canvas = doc.BeginPage(pageW, pageH);
            float y = 42f;

            void NewPageIfNeeded(float needed = 28f)
            {
                if (y + needed > pageH - 40f)
                {
                    doc.EndPage();
                    canvas = doc.BeginPage(pageW, pageH);
                    y = 42f;
                }
            }

            canvas.DrawText("IMS Expenses, Inventory & Financial P&L Report", 36, y, titlePaint);
            y += 16;
            canvas.DrawText($"Period: {bundle.FromDate:dd MMM yyyy} - {bundle.ToDate:dd MMM yyyy}   |   Generated: {DateTime.Now:dd MMM yyyy HH:mm}", 36, y, textPaint);
            y += 14;
            canvas.DrawLine(36, y, pageW - 36, y, linePaint);
            y += 18;

            // KPI Summary
            canvas.DrawText("1. Income vs Expense Summary (P&L)", 36, y, h2Paint);
            y += 16;
            canvas.DrawText($"Fee & Store Collections: INR {bundle.TotalFeeCollections:N2}   (Store Sales: INR {bundle.TotalCounterSales:N2})", 42, y, boldPaint);
            y += 14;
            canvas.DrawText($"Net Expenses Paid:       INR {bundle.TotalExpensesPaid:N2}", 42, y, boldPaint);
            y += 14;
            canvas.DrawText($"Net Surplus / (Deficit): INR {bundle.NetProfitLoss:N2}", 42, y, boldPaint);
            y += 20;

            // Budgets
            canvas.DrawText("2. Budget vs Actuals", 36, y, h2Paint);
            y += 14;
            foreach (var b in bundle.BudgetActuals)
            {
                NewPageIfNeeded();
                canvas.DrawText($"- {b.BH_Name}: Allocated {b.BH_AllocatedAmount:N2} | Spent {b.SpentAmount:N2} ({b.UsedPercent:0.#}%)", 42, y, textPaint);
                y += 13;
            }
            y += 12;

            // Vendor Ledger
            NewPageIfNeeded(40);
            canvas.DrawText("3. Vendor Ledger Summary", 36, y, h2Paint);
            y += 14;
            foreach (var v in bundle.VendorLedger)
            {
                NewPageIfNeeded();
                canvas.DrawText($"- {v.V_Name} ({v.V_Code}): Purchased {v.TotalPurchased:N2} | Paid {v.TotalPaid:N2} | Due {v.Outstanding:N2}", 42, y, textPaint);
                y += 13;
            }
            y += 12;

            // Stock Valuation Top Rows
            NewPageIfNeeded(40);
            canvas.DrawText($"4. Inventory Stock Valuation ({bundle.StockValuation.Count} items)", 36, y, h2Paint);
            y += 14;
            decimal totalStockVal = 0m;
            foreach (var item in bundle.StockValuation)
            {
                totalStockVal += item.StockValuation;
                NewPageIfNeeded();
                canvas.DrawText($"- [{item.II_Sku}] {item.II_Name} ({item.II_ItemType}): Qty {item.CurrentStock:0.##} | Val INR {item.StockValuation:N2}", 42, y, textPaint);
                y += 12;
            }
            NewPageIfNeeded();
            canvas.DrawText($"Total Closing Stock Valuation: INR {totalStockVal:N2}", 42, y, boldPaint);
            y += 18;

            // Expense Rows
            NewPageIfNeeded(40);
            canvas.DrawText($"5. Expense Register ({bundle.Expenses.Count} records)", 36, y, h2Paint);
            y += 14;
            foreach (var e in bundle.Expenses)
            {
                NewPageIfNeeded();
                canvas.DrawText($"- {e.EXP_ExpenseNumber} | {e.EXP_ExpenseDate:dd-MMM-yy} | {e.CategoryName} | {e.VendorName ?? e.PayeeName ?? "-"} | INR {e.EXP_TotalAmount:N2} [{e.EXP_Status}]", 42, y, textPaint);
                y += 12;
            }

            doc.EndPage();
            doc.Close();
            return ms.ToArray();
        }
    }
}
