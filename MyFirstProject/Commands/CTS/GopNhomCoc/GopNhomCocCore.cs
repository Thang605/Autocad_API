using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.Geometry;
using Autodesk.Civil.DatabaseServices;

namespace MyFirstProject.Commands.CTS.GopNhomCoc
{
    internal sealed class AlignmentSummaryItem
    {
        public ObjectId Id { get; init; }
        public string Name { get; init; } = string.Empty;
        public int GroupCount { get; init; }

        public override string ToString() => $"{Name} ({GroupCount} nhóm cọc)";
    }

    internal sealed class SampleLineGroupInfo
    {
        public ObjectId Id { get; init; }
        public string Name { get; init; } = string.Empty;
        public int SampleLineCount { get; init; }
        public double? MinStation { get; init; }
        public double? MaxStation { get; init; }
        public int SectionViewCount { get; init; }
        public int MaterialListCount { get; init; }
        public int SampledSourceCount { get; init; }
        public bool IsReadOnly { get; init; }
    }

    internal sealed class SampleLineSnapshot
    {
        public ObjectId Id { get; init; }
        public ObjectId GroupId { get; init; }
        public string GroupName { get; init; } = string.Empty;
        public string Name { get; init; } = string.Empty;
        public string Description { get; init; } = string.Empty;
        public double Station { get; init; }
        public bool LockToStation { get; init; }
        public ObjectId LayerId { get; init; }
        public ObjectId StyleId { get; init; }
        public IReadOnlyList<Point2d> Vertices2d { get; init; } = Array.Empty<Point2d>();
        public double LeftWidth { get; init; }
        public double RightWidth { get; init; }
        public bool HasSectionViews { get; init; }
    }

    internal sealed class SectionSourceSnapshot
    {
        public ObjectId SourceId { get; init; }
        public SectionSourceType SourceType { get; init; }
        public ObjectId StyleId { get; init; }
        public SectionUpdateType UpdateMode { get; init; }
    }

    internal sealed class MergePlanRow
    {
        public string SourceGroupName { get; init; } = string.Empty;
        public string OriginalName { get; init; } = string.Empty;
        public string ResolvedName { get; set; } = string.Empty;
        public double Station { get; init; }
        public double LeftWidth { get; init; }
        public double RightWidth { get; init; }
        public MergeActionKind Action { get; set; }
        public string Note { get; set; } = string.Empty;
        public SampleLineSnapshot? SourceSnapshot { get; init; }
        public ObjectId OverwriteTargetId { get; init; } = ObjectId.Null;
    }

    internal sealed class MergePlan
    {
        public List<MergePlanRow> Rows { get; init; } = new();
        public int KeptTargetCount { get; set; }
        public int AddNewCount { get; set; }
        public int RenamedCount { get; set; }
        public int OverwriteCount { get; set; }
        public int SkippedCount { get; set; }
        public int TotalResultCount { get; set; }
        public string TargetDisplayName { get; init; } = string.Empty;
        public List<SampleLineGroupInfo> SourceGroupsToDelete { get; init; } = new();
    }

    internal sealed class MergeExecutionResult
    {
        public ObjectId TargetGroupId { get; set; } = ObjectId.Null;
        public string TargetGroupName { get; set; } = string.Empty;
        public int KeptTargetCount { get; set; }
        public int CreatedCount { get; set; }
        public int OverwrittenCount { get; set; }
        public int RenamedCount { get; set; }
        public int SkippedCount { get; set; }
        public int SyncedSourceCount { get; set; }
        public int CreatedLabelGroupCount { get; set; }
        public int DeletedGroupCount { get; set; }
        public int ErrorCount { get; set; }
        public List<string> Warnings { get; } = new();
    }

    /// <summary>Thuật toán thuần C# lập kế hoạch gộp nhóm cọc và xử lý trùng lý trình / trùng tên.</summary>
    internal static class GopNhomCocCore
    {
        private sealed class KeptEntry
        {
            public double Station { get; set; }
            public string ResolvedName { get; set; } = string.Empty;
            public string GroupName { get; set; } = string.Empty;
            public bool IsTargetExisting { get; set; }
            public ObjectId TargetObjectId { get; set; } = ObjectId.Null;
            public bool HasSectionViews { get; set; }
            public MergePlanRow PlannedRow { get; set; } = null!;
        }

        public static MergePlan BuildMergePlan(
            IReadOnlyList<SampleLineSnapshot> targetExistingLines,
            IReadOnlyList<SampleLineSnapshot> sourceLinesOrdered,
            MergeTargetMode targetMode,
            string targetDisplayName,
            DuplicateStationPolicy duplicatePolicy,
            double stationTolerance,
            IReadOnlyList<SampleLineGroupInfo> sourceGroupsToDelete)
        {
            double tol = Math.Max(0.0, stationTolerance);
            var rows = new List<MergePlanRow>(targetExistingLines.Count + sourceLinesOrdered.Count);
            var keptEntries = new List<KeptEntry>(targetExistingLines.Count + sourceLinesOrdered.Count);
            var usedNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            SeedTargetEntries(targetExistingLines, rows, keptEntries, usedNames);

            foreach (SampleLineSnapshot src in sourceLinesOrdered)
            {
                KeptEntry? conflict = FindConflict(keptEntries, src.Station, tol);
                if (conflict == null)
                {
                    AddNonConflictingSource(src, rows, keptEntries, usedNames);
                }
                else
                {
                    HandleConflict(src, conflict, duplicatePolicy, rows, keptEntries, usedNames);
                }
            }

            return FinalizePlan(rows, targetDisplayName, sourceGroupsToDelete);
        }

        private static void SeedTargetEntries(
            IReadOnlyList<SampleLineSnapshot> targetLines,
            List<MergePlanRow> rows,
            List<KeptEntry> keptEntries,
            HashSet<string> usedNames)
        {
            foreach (SampleLineSnapshot tgt in targetLines.OrderBy(x => x.Station).ThenBy(x => x.Name, StringComparer.OrdinalIgnoreCase))
            {
                string resolved = ResolveUniqueName(tgt.Name, usedNames);
                var row = new MergePlanRow
                {
                    SourceGroupName = tgt.GroupName,
                    OriginalName = tgt.Name,
                    ResolvedName = resolved,
                    Station = tgt.Station,
                    LeftWidth = tgt.LeftWidth,
                    RightWidth = tgt.RightWidth,
                    Action = MergeActionKind.KeepTarget,
                    Note = "Giữ nguyên (nhóm đích)",
                    SourceSnapshot = tgt
                };
                rows.Add(row);
                keptEntries.Add(new KeptEntry
                {
                    Station = tgt.Station,
                    ResolvedName = resolved,
                    GroupName = tgt.GroupName,
                    IsTargetExisting = true,
                    TargetObjectId = tgt.Id,
                    HasSectionViews = tgt.HasSectionViews,
                    PlannedRow = row
                });
            }
        }

        private static KeptEntry? FindConflict(List<KeptEntry> entries, double station, double tol)
        {
            for (int i = 0; i < entries.Count; i++)
            {
                if (Math.Abs(entries[i].Station - station) <= tol)
                {
                    return entries[i];
                }
            }
            return null;
        }

        private static void AddNonConflictingSource(
            SampleLineSnapshot src,
            List<MergePlanRow> rows,
            List<KeptEntry> keptEntries,
            HashSet<string> usedNames)
        {
            string resolved = ResolveUniqueName(src.Name, usedNames);
            bool renamed = !string.Equals(resolved, src.Name, StringComparison.OrdinalIgnoreCase);
            var row = CreateSourceRow(
                src,
                resolved,
                renamed ? MergeActionKind.AddRenamed : MergeActionKind.AddNew,
                renamed ? $"Đổi tên từ '{src.Name}' để tránh trùng" : "Thêm mới");

            rows.Add(row);
            keptEntries.Add(CreateEntry(src, resolved, row));
        }

        private static void HandleConflict(
            SampleLineSnapshot src,
            KeptEntry conflict,
            DuplicateStationPolicy policy,
            List<MergePlanRow> rows,
            List<KeptEntry> keptEntries,
            HashSet<string> usedNames)
        {
            if (policy == DuplicateStationPolicy.Skip)
            {
                rows.Add(CreateSourceRow(
                    src,
                    "-",
                    MergeActionKind.SkipDuplicate,
                    $"Bỏ qua (trùng lý trình với '{conflict.ResolvedName}' tại {FormatStation(conflict.Station)})"));
                return;
            }

            if (policy == DuplicateStationPolicy.KeepBoth)
            {
                string resolved = ResolveUniqueName(src.Name, usedNames);
                bool renamed = !string.Equals(resolved, src.Name, StringComparison.OrdinalIgnoreCase);
                var row = CreateSourceRow(
                    src,
                    resolved,
                    renamed ? MergeActionKind.AddRenamed : MergeActionKind.AddNew,
                    renamed ? $"Trùng lý trình — giữ cả hai, đổi tên từ '{src.Name}'" : "Trùng lý trình — giữ cả hai");
                rows.Add(row);
                keptEntries.Add(CreateEntry(src, resolved, row));
                return;
            }

            ApplyOverwriteConflict(src, conflict, rows, usedNames);
        }

        private static void ApplyOverwriteConflict(
            SampleLineSnapshot src,
            KeptEntry conflict,
            List<MergePlanRow> rows,
            HashSet<string> usedNames)
        {
            usedNames.Remove(conflict.ResolvedName);
            string resolved = ResolveUniqueName(src.Name, usedNames);
            bool renamed = !string.Equals(resolved, src.Name, StringComparison.OrdinalIgnoreCase);

            if (conflict.IsTargetExisting)
            {
                rows.Remove(conflict.PlannedRow);
                string note = conflict.HasSectionViews
                    ? "Ghi đè cọc đích (lưu ý cọc cũ đang có SectionView)"
                    : $"Ghi đè cọc đích '{conflict.ResolvedName}'";
                if (renamed) note += $" — đổi tên từ '{src.Name}'";

                var row = CreateSourceRow(src, resolved, MergeActionKind.Overwrite, note, conflict.TargetObjectId);
                rows.Add(row);
                UpdateEntry(conflict, src, resolved, row);
            }
            else
            {
                conflict.PlannedRow.Action = MergeActionKind.SkipDuplicate;
                conflict.PlannedRow.ResolvedName = "-";
                conflict.PlannedRow.Note = $"Bị ghi đè bởi nhóm '{src.GroupName}'";

                string note = $"Ghi đè cọc từ nhóm '{conflict.GroupName}'";
                if (renamed) note += $" — đổi tên từ '{src.Name}'";

                var row = CreateSourceRow(src, resolved, renamed ? MergeActionKind.AddRenamed : MergeActionKind.AddNew, note);
                rows.Add(row);
                UpdateEntry(conflict, src, resolved, row);
            }
        }

        private static MergePlanRow CreateSourceRow(
            SampleLineSnapshot src,
            string resolvedName,
            MergeActionKind action,
            string note,
            ObjectId overwriteTargetId = default)
        {
            return new MergePlanRow
            {
                SourceGroupName = src.GroupName,
                OriginalName = src.Name,
                ResolvedName = resolvedName,
                Station = src.Station,
                LeftWidth = src.LeftWidth,
                RightWidth = src.RightWidth,
                Action = action,
                Note = note,
                SourceSnapshot = src,
                OverwriteTargetId = overwriteTargetId
            };
        }

        private static KeptEntry CreateEntry(SampleLineSnapshot src, string resolved, MergePlanRow row) =>
            new()
            {
                Station = src.Station,
                ResolvedName = resolved,
                GroupName = src.GroupName,
                IsTargetExisting = false,
                TargetObjectId = ObjectId.Null,
                HasSectionViews = false,
                PlannedRow = row
            };

        private static void UpdateEntry(KeptEntry entry, SampleLineSnapshot src, string resolved, MergePlanRow row)
        {
            entry.Station = src.Station;
            entry.ResolvedName = resolved;
            entry.GroupName = src.GroupName;
            entry.IsTargetExisting = false;
            entry.TargetObjectId = ObjectId.Null;
            entry.HasSectionViews = false;
            entry.PlannedRow = row;
        }

        private static MergePlan FinalizePlan(
            List<MergePlanRow> rows,
            string targetDisplayName,
            IReadOnlyList<SampleLineGroupInfo> sourceGroupsToDelete)
        {
            rows.Sort((a, b) =>
            {
                int cmp = a.Station.CompareTo(b.Station);
                return cmp != 0 ? cmp : string.Compare(a.ResolvedName, b.ResolvedName, StringComparison.OrdinalIgnoreCase);
            });

            int kept = 0, addNew = 0, renamed = 0, overwrite = 0, skipped = 0;
            foreach (MergePlanRow r in rows)
            {
                switch (r.Action)
                {
                    case MergeActionKind.KeepTarget: kept++; break;
                    case MergeActionKind.AddNew: addNew++; break;
                    case MergeActionKind.AddRenamed: renamed++; break;
                    case MergeActionKind.Overwrite: overwrite++; break;
                    case MergeActionKind.SkipDuplicate: skipped++; break;
                }
            }

            return new MergePlan
            {
                Rows = rows,
                KeptTargetCount = kept,
                AddNewCount = addNew,
                RenamedCount = renamed,
                OverwriteCount = overwrite,
                SkippedCount = skipped,
                TotalResultCount = kept + addNew + renamed + overwrite,
                TargetDisplayName = targetDisplayName,
                SourceGroupsToDelete = sourceGroupsToDelete.ToList()
            };
        }

        public static string ResolveUniqueName(string desiredName, HashSet<string> usedNames)
        {
            string baseName = string.IsNullOrWhiteSpace(desiredName) ? "SL" : desiredName.Trim();
            if (usedNames.Add(baseName)) return baseName;

            int suffix = 2;
            while (true)
            {
                string candidate = $"{baseName}_{suffix}";
                if (usedNames.Add(candidate)) return candidate;
                suffix++;
            }
        }

        public static List<Point2d> DeduplicatePoints2d(IReadOnlyList<Point2d> points, double eps = 1e-6)
        {
            var result = new List<Point2d>(points.Count);
            foreach (Point2d pt in points)
            {
                if (result.Count == 0 || result[result.Count - 1].GetDistanceTo(pt) > eps)
                {
                    result.Add(pt);
                }
            }
            return result;
        }

        public static string FormatStation(double station)
        {
            string sign = station < 0 ? "-" : string.Empty;
            double abs = Math.Abs(station);
            int km = (int)Math.Floor(abs / 1000.0 + 1e-9);
            double remainder = abs - km * 1000.0;
            if (remainder < 0) remainder = 0;
            return string.Create(CultureInfo.InvariantCulture, $"{sign}{km}+{remainder:000.00}");
        }

        public static string SuggestMergedGroupName(string alignmentName, IEnumerable<string> existingNames)
        {
            string baseName = string.IsNullOrWhiteSpace(alignmentName) ? "Tuyen" : alignmentName.Trim();
            var used = new HashSet<string>(existingNames, StringComparer.OrdinalIgnoreCase);

            string first = $"{baseName}_Gop";
            if (!used.Contains(first)) return first;

            int suffix = 2;
            while (true)
            {
                string candidate = $"{baseName}_Gop_{suffix}";
                if (!used.Contains(candidate)) return candidate;
                suffix++;
            }
        }
    }
}
