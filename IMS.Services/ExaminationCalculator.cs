using System;
using System.Collections.Generic;
using System.Linq;
using IMS.Models.ViewModels;

namespace IMS.Services
{
    /// <summary>
    /// Deterministic validation, grading, subject summary, and rank computation helper
    /// used across Examination services and unit tests.
    /// </summary>
    public static class ExaminationCalculator
    {
        public sealed record MarkValidationResult(bool IsValid, string? ErrorMessage, decimal EffectiveTotal);

        public static MarkValidationResult ValidateMarkEntry(
            decimal? marksObtained,
            decimal? theoryMarks,
            decimal? practicalMarks,
            decimal? internalMarks,
            decimal? projectMarks,
            decimal maxMarks,
            decimal? theoryMax,
            decimal? practicalMax,
            decimal? internalMax,
            decimal? projectMax,
            bool isAbsent,
            bool isExempt)
        {
            if (maxMarks < 0)
                return new(false, "Maximum marks cannot be negative.", 0);

            if (isAbsent || isExempt)
                return new(true, null, 0);

            var componentValues = new (string Name, decimal? Value, decimal? Max)[]
            {
                ("Theory", theoryMarks, theoryMax),
                ("Practical", practicalMarks, practicalMax),
                ("Internal", internalMarks, internalMax),
                ("Project", projectMarks, projectMax)
            };

            foreach (var (name, value, cap) in componentValues)
            {
                if (!value.HasValue) continue;
                if (value.Value < 0)
                    return new(false, $"{name} marks cannot be negative.", 0);
                if (cap.HasValue && value.Value > cap.Value)
                    return new(false, $"{name} marks ({value.Value}) exceed {name} max marks ({cap.Value}).", 0);
            }

            bool hasAnyComponent = theoryMarks.HasValue || practicalMarks.HasValue || internalMarks.HasValue || projectMarks.HasValue;
            decimal componentSum = (theoryMarks ?? 0) + (practicalMarks ?? 0) + (internalMarks ?? 0) + (projectMarks ?? 0);
            decimal total = marksObtained ?? (hasAnyComponent ? componentSum : 0);

            if (total < 0)
                return new(false, "Marks cannot be negative.", 0);

            if (total > maxMarks)
                return new(false, $"Marks obtained ({total}) cannot exceed maximum marks ({maxMarks}).", 0);

            if (hasAnyComponent && componentSum > maxMarks + 0.01m)
                return new(false, $"Component marks sum ({componentSum}) cannot exceed subject maximum marks ({maxMarks}).", 0);

            return new(true, null, Math.Round(total, 2));
        }

        public static (string Grade, decimal GradePoint, string Remarks, bool IsPass) ResolveGrade(
            decimal percentage,
            IEnumerable<GradeScaleItemViewModel>? scaleItems)
        {
            var items = (scaleItems ?? Enumerable.Empty<GradeScaleItemViewModel>())
                .OrderByDescending(i => i.MinPercent)
                .ToList();

            if (items.Count > 0)
            {
                var match = items.FirstOrDefault(i => percentage >= i.MinPercent && percentage <= i.MaxPercent);
                if (match != null)
                    return (match.Grade, match.GradePoint, match.Remarks ?? string.Empty, match.IsPass);

                var fallback = percentage >= items.Min(i => i.MinPercent)
                    ? items.OrderBy(i => Math.Abs(i.MinPercent - percentage)).First()
                    : items.Last();
                return (fallback.Grade, fallback.GradePoint, fallback.Remarks ?? string.Empty, fallback.IsPass);
            }

            // Standard WBBSE default fallback when no configurable scale items are loaded
            return percentage switch
            {
                >= 90m => ("AA", 10.0m, "Outstanding", true),
                >= 80m => ("A+", 9.0m, "Excellent", true),
                >= 60m => ("A", 8.0m, "Very Good", true),
                >= 45m => ("B+", 7.0m, "Good", true),
                >= 35m => ("B", 6.0m, "Satisfactory", true),
                >= 25m => ("C", 4.0m, "Marginal", true),
                _ => ("D", 0.0m, "Disqualified", false)
            };
        }

        public static SubjectResultSummaryViewModel ComputeSubjectSummary(
            IEnumerable<StudentBulkMarkEntryViewModel> entries,
            decimal maxMarks,
            decimal passMarks)
        {
            var list = entries.ToList();
            var absentCount = list.Count(e => e.IsAbsent);
            var evaluated = list.Where(e => !e.IsAbsent && !e.IsExempt && e.MarksObtained.HasValue).ToList();
            var passCount = evaluated.Count(e => e.MarksObtained!.Value >= passMarks);
            var failCount = evaluated.Count(e => e.MarksObtained!.Value < passMarks) + absentCount;

            return new SubjectResultSummaryViewModel
            {
                MaxMarks = maxMarks,
                PassMarks = passMarks,
                TotalEvaluated = evaluated.Count + absentCount,
                AbsentCount = absentCount,
                PassCount = passCount,
                FailCount = failCount,
                AvgMarks = evaluated.Count > 0 ? Math.Round(evaluated.Average(e => e.MarksObtained!.Value), 2) : 0,
                HighestMarks = evaluated.Count > 0 ? evaluated.Max(e => e.MarksObtained!.Value) : 0,
                LowestMarks = evaluated.Count > 0 ? evaluated.Min(e => e.MarksObtained!.Value) : 0
            };
        }

        public static List<StudentResultRowViewModel> CalculateStudentResultsWithRanks(
            IEnumerable<(Guid StudentId, string StudentCode, string StudentName, string? RollNumber, IReadOnlyList<(decimal MaxMarks, decimal PassMarks, decimal? Obtained, bool IsAbsent, bool IsExempt)> Papers)> students,
            IEnumerable<GradeScaleItemViewModel>? scaleItems)
        {
            var rows = new List<StudentResultRowViewModel>();

            foreach (var st in students)
            {
                decimal totalMax = st.Papers.Where(p => !p.IsExempt).Sum(p => p.MaxMarks);
                decimal totalObtained = st.Papers.Where(p => !p.IsExempt).Sum(p => p.IsAbsent ? 0m : (p.Obtained ?? 0m));
                decimal pct = totalMax > 0 ? Math.Round(totalObtained / totalMax * 100m, 2) : 0m;
                bool failedAnyPaper = st.Papers.Any(p => !p.IsExempt && (p.IsAbsent || (p.Obtained ?? 0m) < p.PassMarks));
                var (grade, gpa, remarks, gradeIsPass) = ResolveGrade(pct, scaleItems);
                bool isPass = !failedAnyPaper && gradeIsPass && totalMax > 0;

                rows.Add(new StudentResultRowViewModel
                {
                    StudentId = st.StudentId,
                    StudentCode = st.StudentCode,
                    StudentName = st.StudentName,
                    RollNumber = st.RollNumber,
                    TotalMarks = totalMax,
                    MarksObtained = totalObtained,
                    Percentage = pct,
                    Grade = grade,
                    GradePoint = gpa,
                    Division = !isPass ? "Fail" : pct >= 75 ? "Distinction" : pct >= 60 ? "First Division" : pct >= 45 ? "Second Division" : "Pass Division",
                    ResultStatus = isPass ? "Pass" : "Fail",
                    Remarks = isPass ? remarks : "Compartmental / Re-appear required"
                });
            }

            // Dense ranking among passing students ordered by percentage descending
            var orderedPass = rows
                .Where(r => r.ResultStatus == "Pass")
                .OrderByDescending(r => r.Percentage)
                .ThenByDescending(r => r.MarksObtained)
                .ToList();

            int currentRank = 0;
            decimal? lastPct = null;
            foreach (var row in orderedPass)
            {
                if (lastPct == null || row.Percentage != lastPct.Value)
                {
                    currentRank++;
                    lastPct = row.Percentage;
                }
                row.Rank = currentRank;
            }

            return rows
                .OrderBy(r => r.Rank ?? int.MaxValue)
                .ThenByDescending(r => r.Percentage)
                .ThenBy(r => r.StudentName)
                .ToList();
        }
    }
}
