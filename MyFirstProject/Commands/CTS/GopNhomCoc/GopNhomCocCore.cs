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
        public bool IsSafeForMerge { get; init; } = true;
        public string SafetyIssue { get; init; } = string.Empty;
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
        public ObjectId OverwriteTargetId { get; set; } = ObjectId.Null;
    }

    internal sealed class MergePlan
    {
        public List<MergePlanRow> Rows { get; init; } = new();
        public int KeptTargetCount { get; set; }
        public int AddNewCount { get; set; }
        public int CreatedCount { get; set; }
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
            public int Order { get; init; }
            public SampleLineSnapshot? OriginalTarget { get; init; }
            public MergePlanRow PlannedRow { get; set; } = null!;
        }

        /// <summary>Tra theo lý trình nhưng vẫn ưu tiên cọc được giữ trước, kể cả khi ghi đè dịch vị trí.</summary>
        private sealed class StationIndex
        {
            private readonly List<KeptEntry> entries = new();
            private readonly SortedSet<(double Station, int Order)> positions = new();

            public void Add(MergePlanRow row, SampleLineSnapshot? target = null)
            {
                int order = entries.Count;
                entries.Add(new KeptEntry { Order = order, PlannedRow = row, OriginalTarget = target });
                positions.Add((row.Station, order));
            }

            public void Replace(KeptEntry entry, MergePlanRow row)
            {
                if (entry.PlannedRow.Station != row.Station)
                {
                    positions.Remove((entry.PlannedRow.Station, entry.Order));
                    positions.Add((row.Station, entry.Order));
                }
                entry.PlannedRow = row;
            }

            public KeptEntry? FindConflict(double station, double tol, bool anyMatch)
            {
                if (double.IsNaN(station) || double.IsNaN(tol)) return null;

                // Nới biên tìm kiếm cho sai số làm tròn của cả phép trừ và phép tính cận.
                // Quyết định trùng vẫn dùng đúng phép so sánh cũ, không làm tròn lý trình.
                double margin = Math.BitIncrement(tol);
                double low = double.IsFinite(margin) ? Math.BitDecrement(station - margin) : double.NegativeInfinity;
                double high = double.IsFinite(margin) ? Math.BitIncrement(station + margin) : double.PositiveInfinity;
                int first = int.MaxValue;
                foreach (var pos in positions.GetViewBetween((low, 0), (high, int.MaxValue)))
                {
                    if (pos.Order < first && Math.Abs(pos.Station - station) <= tol)
                    {
                        first = pos.Order;
                        if (anyMatch || first == 0) break;
                    }
                }
                return first == int.MaxValue ? null : entries[first];
            }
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
            var keptEntries = new StationIndex();
            var usedNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            SeedTargetEntries(targetExistingLines, rows, keptEntries, usedNames);

            foreach (SampleLineSnapshot src in sourceLinesOrdered)
            {
                // Giữ cả hai chỉ cần biết có trùng, không sử dụng thông tin cọc được ưu tiên.
                bool anyMatch = duplicatePolicy == DuplicateStationPolicy.KeepBoth;
                KeptEntry? conflict = keptEntries.FindConflict(src.Station, tol, anyMatch);
                if (conflict == null)
                {
                    AddNonConflictingSource(src, rows, keptEntries, usedNames);
                }
                else
                {
                    HandleConflict(src, conflict, duplicatePolicy, rows, keptEntries, usedNames);
                }
            }

            // Loại các dòng đích đã ghi đè một lần, không dịch cả danh sách sau mỗi lần thay.
            rows.RemoveAll(r => r.SourceSnapshot == null && r.Action == MergeActionKind.SkipDuplicate);
            return FinalizePlan(rows, targetDisplayName, sourceGroupsToDelete);
        }

        private static void SeedTargetEntries(
            IReadOnlyList<SampleLineSnapshot> targetLines,
            List<MergePlanRow> rows,
            StationIndex keptEntries,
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
                    Note = "Giữ nguyên (nhóm đích)"
                };
                rows.Add(row);
                keptEntries.Add(row, tgt);
            }
        }

        private static void AddNonConflictingSource(
            SampleLineSnapshot src,
            List<MergePlanRow> rows,
            StationIndex keptEntries,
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
            keptEntries.Add(row);
        }

        private static void HandleConflict(
            SampleLineSnapshot src,
            KeptEntry conflict,
            DuplicateStationPolicy policy,
            List<MergePlanRow> rows,
            StationIndex keptEntries,
            HashSet<string> usedNames)
        {
            if (policy == DuplicateStationPolicy.Skip)
            {
                rows.Add(CreateSourceRow(
                    src,
                    "-",
                    MergeActionKind.SkipDuplicate,
                    $"Bỏ qua (trùng lý trình với '{conflict.PlannedRow.ResolvedName}' tại {FormatStation(conflict.PlannedRow.Station)})"));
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
                keptEntries.Add(row);
                return;
            }

            ApplyOverwriteConflict(src, conflict, rows, keptEntries, usedNames);
        }

        private static void ApplyOverwriteConflict(
            SampleLineSnapshot src,
            KeptEntry conflict,
            List<MergePlanRow> rows,
            StationIndex keptEntries,
            HashSet<string> usedNames)
        {
            MergePlanRow previous = conflict.PlannedRow;
            usedNames.Remove(previous.ResolvedName);
            string resolved = ResolveUniqueName(src.Name, usedNames);
            bool renamed = !string.Equals(resolved, src.Name, StringComparison.OrdinalIgnoreCase);
            var action = renamed ? MergeActionKind.AddRenamed : MergeActionKind.AddNew;
            string note = $"Ghi đè cọc từ nhóm '{previous.SourceGroupName}'";

            // Đích thật thuộc về vị trí được giữ, không chỉ thuộc về nguồn ghi đè đầu tiên.
            if (conflict.OriginalTarget is SampleLineSnapshot target)
            {
                action = MergeActionKind.Overwrite;
                string targetNote = target.HasSectionViews
                    ? "Ghi đè cọc đích (lưu ý cọc cũ đang có SectionView)"
                    : $"Ghi đè cọc đích '{target.Name}'";
                note = previous.SourceSnapshot == null ? targetNote : $"{note} — {targetNote}";
            }
            if (renamed) note += $" — đổi tên từ '{src.Name}'";

            previous.Action = MergeActionKind.SkipDuplicate;
            previous.OverwriteTargetId = ObjectId.Null;
            previous.ResolvedName = "-";
            previous.Note = $"Bị ghi đè bởi nhóm '{src.GroupName}'";
            var row = CreateSourceRow(src, resolved, action, note, conflict.OriginalTarget?.Id ?? ObjectId.Null);
            rows.Add(row);
            keptEntries.Replace(conflict, row);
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

            int kept = 0, addNew = 0, created = 0, renamed = 0, overwrite = 0, skipped = 0, totalResultCount = 0;
            foreach (MergePlanRow r in rows)
            {
                switch (r.Action)
                {
                    case MergeActionKind.KeepTarget:
                        kept++;
                        totalResultCount++;
                        break;
                    case MergeActionKind.AddNew:
                        addNew++;
                        created++;
                        totalResultCount++;
                        break;
                    case MergeActionKind.AddRenamed:
                        renamed++;
                        created++;
                        totalResultCount++;
                        break;
                    case MergeActionKind.Overwrite:
                        overwrite++;
                        totalResultCount++;
                        if (!string.Equals(r.ResolvedName, r.OriginalName, StringComparison.OrdinalIgnoreCase))
                            renamed++;
                        break;
                    case MergeActionKind.SkipDuplicate:
                        skipped++;
                        break;
                }
            }

            return new MergePlan
            {
                Rows = rows,
                KeptTargetCount = kept,
                AddNewCount = addNew,
                CreatedCount = created,
                RenamedCount = renamed,
                OverwriteCount = overwrite,
                SkippedCount = skipped,
                TotalResultCount = totalResultCount,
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
