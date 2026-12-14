using System;
using System.Collections.Generic;
using System.Linq;

using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Geometry;
using Autodesk.Civil.DatabaseServices;

using MyFirstProject.Shared.Civil;
using MyFirstProject.Shared.UI;

using CivAlignment = Autodesk.Civil.DatabaseServices.Alignment;

namespace MyFirstProject.Commands.CTS.GopNhomCoc
{
    /// <summary>Xử lý gộp các nhóm cọc trên tuyến qua các Transaction tách biệt (đọc / ghi / xóa).</summary>
    internal static partial class GopNhomCocService
    {
        private sealed class MergeInputSnapshot
        {
            public string TargetDisplayName { get; init; } = string.Empty;
            public List<(ObjectId Id, string Name)> SourceGroupEntries { get; init; } = new();
            public List<SampleLineGroupInfo> SourceInfos { get; init; } = new();
            public List<SampleLineSnapshot> SourceLines { get; init; } = new();
            public List<SampleLineSnapshot> TargetExistingLines { get; init; } = new();
            public Dictionary<ObjectId, SectionSourceSnapshot> SampledSources { get; init; } = new();
            public ObjectId DefaultSlStyleId { get; init; } = ObjectId.Null;
            public ObjectId DefaultLabelStyleId { get; init; } = ObjectId.Null;
            public List<ObjectId> LabelStyleIds { get; init; } = new();
        }

        public static MergeExecutionResult Execute(Database db, Editor ed, GopNhomCocOptions options)
        {
            if (!PersistentState.IsAlive(options.AlignmentId, db))
                throw new InvalidOperationException("Tuyến đã chọn không còn hợp lệ.");

            MergeInputSnapshot snapshot = CaptureMergeSnapshot(db, options);

            MergePlan plan = GopNhomCocCore.BuildMergePlan(
                snapshot.TargetExistingLines,
                snapshot.SourceLines,
                options.TargetMode,
                snapshot.TargetDisplayName,
                options.DuplicatePolicy,
                options.StationTolerance,
                snapshot.SourceInfos);

            var result = new MergeExecutionResult
            {
                KeptTargetCount = plan.KeptTargetCount,
                CreatedCount = plan.CreatedCount,
                RenamedCount = plan.RenamedCount,
                SkippedCount = plan.SkippedCount
            };
            var createdSampleLineIds = new List<ObjectId>();

            HashSet<ObjectId> failedSourceGroupIds = ExecuteMergeWriteTransaction(
                db, options, snapshot, plan, result, createdSampleLineIds);

            if (options.DeleteSourceGroups)
            {
                ExecuteDeleteSourceGroupsTransaction(
                    db, snapshot.SourceGroupEntries, result.TargetGroupId, failedSourceGroupIds, result);
            }

            if (options.ZoomAfterRun)
            {
                IEnumerable<ObjectId> zoomIds = createdSampleLineIds.Count > 0
                    ? createdSampleLineIds
                    : new[] { options.AlignmentId };
                AlignmentHelpers.ZoomToEntitiesSafe(db, ed, zoomIds, 1.2, false);
            }

            return result;
        }

        private static MergeInputSnapshot CaptureMergeSnapshot(Database db, GopNhomCocOptions options)
        {
            using (Transaction trRead = db.TransactionManager.StartTransaction())
            {
                CivAlignment? alignment = OpenPreferWrite<CivAlignment>(trRead, options.AlignmentId, out _);
                if (alignment == null)
                    throw new InvalidOperationException("Không thể mở tuyến để đọc dữ liệu.");

                var allGroups = LoadAlignmentGroupsStrict(trRead, db, alignment);
                var sourceEntries = ResolveSourceGroupEntries(allGroups, options);
                if (sourceEntries.Count == 0)
                    throw new InvalidOperationException("Không có nhóm cọc nguồn hợp lệ để gộp.");
                var sourceInfos = sourceEntries.Select(e => ReadGroupInfo(trRead, db, e.Group, e.IsForWrite)).ToList();
                var unsafeSources = sourceInfos.Where(info => !info.IsSafeForMerge).ToList();
                if (unsafeSources.Count > 0)
                {
                    string details = string.Join("; ", unsafeSources.Select(info => $"'{info.Name}': {info.SafetyIssue}"));
                    throw new InvalidOperationException($"Hủy gộp vì nhóm nguồn không an toàn: {details}");
                }
                if (options.DeleteSourceGroups)
                {
                    foreach (var entry in sourceEntries)
                    {
                        if (!entry.IsForWrite || entry.Group.IsReadOnlyReferenceObject)
                            throw new InvalidOperationException($"Nhóm cọc nguồn '{entry.Group.Name}' không thể mở để xóa an toàn.");
                    }
                }

                string targetDisplayName;
                List<SampleLineSnapshot> targetExistingLines;
                if (options.TargetMode == MergeTargetMode.ExistingGroup)
                {
                    var tgtEntry = allGroups.FirstOrDefault(g => g.Group.ObjectId == options.TargetGroupId);
                    if (tgtEntry.Group == null)
                        throw new InvalidOperationException("Nhóm cọc đích không tồn tại trên tuyến đã chọn.");
                    if (!tgtEntry.IsForWrite || tgtEntry.Group.IsReadOnlyReferenceObject)
                        throw new InvalidOperationException($"Nhóm cọc đích '{tgtEntry.Group.Name}' là đối tượng tham chiếu chỉ đọc, không thể gộp vào.");

                    targetDisplayName = tgtEntry.Group.Name ?? string.Empty;
                    targetExistingLines = ReadGroupSampleLineSnapshots(trRead, db, tgtEntry.Group);
                }
                else
                {
                    targetDisplayName = (options.NewGroupName ?? string.Empty).Trim();
                    if (string.IsNullOrEmpty(targetDisplayName))
                        throw new InvalidOperationException("Tên nhóm cọc mới không được để trống.");

                    if (allGroups.Any(g => string.Equals(g.Group.Name, targetDisplayName, StringComparison.OrdinalIgnoreCase)))
                        throw new InvalidOperationException($"Tên nhóm cọc '{targetDisplayName}' đã tồn tại trên tuyến '{alignment.Name}'.");

                    targetExistingLines = new List<SampleLineSnapshot>();
                }

                var snapshot = new MergeInputSnapshot
                {
                    TargetDisplayName = targetDisplayName,
                    SourceGroupEntries = sourceEntries.Select(e => (e.Group.ObjectId, e.Group.Name ?? string.Empty)).ToList(),
                    SourceInfos = sourceInfos,
                    SourceLines = CollectSourceSnapshots(trRead, db, sourceEntries.Select(e => e.Group).ToList()),
                    TargetExistingLines = targetExistingLines,
                    SampledSources = CollectSampledSources(sourceEntries),
                    DefaultSlStyleId = sourceEntries[0].Group.DefaultSamplineStyleId,
                    DefaultLabelStyleId = sourceEntries[0].Group.DefaultSamplineLabelStyleId,
                    LabelStyleIds = CollectLabelGroupStyleIds(trRead, db, sourceEntries[0].Group)
                };

                trRead.Commit();
                return snapshot;
            }
        }

        private static HashSet<ObjectId> ExecuteMergeWriteTransaction(
            Database db,
            GopNhomCocOptions options,
            MergeInputSnapshot snapshot,
            MergePlan plan,
            MergeExecutionResult result,
            List<ObjectId> createdSampleLineIds)
        {
            using (Transaction trWrite = db.TransactionManager.StartTransaction())
            {
                if (trWrite.GetObject(options.AlignmentId, OpenMode.ForWrite, false, true) is not CivAlignment)
                    throw new InvalidOperationException("Không thể mở tuyến để ghi dữ liệu.");

                SampleLineGroup targetGroup = OpenOrCreateTargetGroupForWrite(trWrite, db, options, snapshot);
                result.TargetGroupId = targetGroup.ObjectId;
                result.TargetGroupName = targetGroup.Name ?? string.Empty;

                if (options.CopySectionSources && snapshot.SampledSources.Count > 0)
                {
                    result.SyncedSourceCount = SyncSectionSources(db, targetGroup, snapshot.SampledSources);
                }

                // Mọi lỗi ghi đè phải thoát khỏi trWrite trước Commit để khôi phục cả các cọc đã xóa.
                EraseOverwrittenTargetLines(trWrite, db, targetGroup.ObjectId, plan);

                HashSet<ObjectId> failedSourceGroupIds = CreateMergedSampleLines(
                    trWrite, db, targetGroup.ObjectId, plan, result, createdSampleLineIds);

                if (options.TargetMode == MergeTargetMode.NewGroup && options.CopyLabelGroups)
                {
                    result.CreatedLabelGroupCount = CreateLabelGroups(
                        trWrite, db, targetGroup, snapshot.LabelStyleIds, result.Warnings);
                }

                trWrite.Commit();
                return failedSourceGroupIds;
            }
        }

        private static void ExecuteDeleteSourceGroupsTransaction(
            Database db,
            List<(ObjectId Id, string Name)> sourceGroupEntries,
            ObjectId targetGroupId,
            HashSet<ObjectId> failedSourceGroupIds,
            MergeExecutionResult result)
        {
            using (Transaction trDel = db.TransactionManager.StartTransaction())
            {
                foreach ((ObjectId srcId, string srcName) in sourceGroupEntries)
                {
                    if (srcId == targetGroupId) continue;
                    if (!PersistentState.IsAlive(srcId, db))
                    {
                        result.Warnings.Add($"Không xóa nhóm '{srcName}' vì nhóm không còn hợp lệ.");
                        continue;
                    }

                    if (failedSourceGroupIds.Contains(srcId))
                    {
                        result.Warnings.Add($"Giữ lại nhóm '{srcName}' vì có cọc tạo lỗi.");
                        continue;
                    }

                    if (!TryOpenForWrite(trDel, srcId, out SampleLineGroup? srcGroup) || srcGroup == null || srcGroup.IsReadOnlyReferenceObject)
                    {
                        result.Warnings.Add($"Không thể xóa nhóm '{srcName}' (đối tượng tham chiếu chỉ đọc hoặc đang bị khóa).");
                        continue;
                    }

                    try
                    {
                        srcGroup.Erase(true);
                        result.DeletedGroupCount++;
                    }
                    catch (Exception ex)
                    {
                        result.Warnings.Add($"Không thể xóa nhóm '{srcName}': {ex.Message}");
                    }
                }

                trDel.Commit();
            }
        }

        private static List<(SampleLineGroup Group, bool IsForWrite)> LoadAlignmentGroupsStrict(
            Transaction tr,
            Database db,
            CivAlignment alignment)
        {
            var groups = new List<(SampleLineGroup Group, bool IsForWrite)>();
            foreach (ObjectId groupId in alignment.GetSampleLineGroupIds())
            {
                if (!PersistentState.IsAlive(groupId, db))
                    throw new InvalidOperationException("Tuyến chứa nhóm cọc đã bị xóa hoặc không còn hợp lệ.");

                SampleLineGroup? group = OpenPreferWrite<SampleLineGroup>(tr, groupId, out bool isForWrite);
                if (group == null)
                    throw new InvalidOperationException("Không thể mở một nhóm cọc trên tuyến để chụp snapshot an toàn.");

                groups.Add((group, isForWrite));
            }
            return groups;
        }


        private static List<(SampleLineGroup Group, bool IsForWrite)> ResolveSourceGroupEntries(
            List<(SampleLineGroup Group, bool IsForWrite)> allGroups,
            GopNhomCocOptions options)
        {
            var byId = allGroups.ToDictionary(g => g.Group.ObjectId);
            ObjectId excludeId = options.TargetMode == MergeTargetMode.ExistingGroup ? options.TargetGroupId : ObjectId.Null;

            var selected = new List<(SampleLineGroup Group, bool IsForWrite)>();
            var seen = new HashSet<ObjectId>();
            foreach (ObjectId id in options.SourceGroupIds)
            {
                if (id == excludeId || !seen.Add(id)) continue;
                if (!byId.TryGetValue(id, out var entry))
                    throw new InvalidOperationException("Một nhóm cọc nguồn đã chọn không tồn tại hoặc không thể mở trên tuyến.");
                selected.Add(entry);
            }
            return selected;
        }

        private static List<SampleLineSnapshot> CollectSourceSnapshots(Transaction tr, Database db, List<SampleLineGroup> sourceGroups)
        {
            var snapshots = new List<SampleLineSnapshot>();
            foreach (SampleLineGroup grp in sourceGroups)
            {
                snapshots.AddRange(ReadGroupSampleLineSnapshots(tr, db, grp));
            }
            return snapshots;
        }

        private static Dictionary<ObjectId, SectionSourceSnapshot> CollectSampledSources(
            List<(SampleLineGroup Group, bool IsForWrite)> sourceEntries)
        {
            var map = new Dictionary<ObjectId, SectionSourceSnapshot>();
            foreach ((SampleLineGroup grp, bool isForWrite) in sourceEntries)
            {
                if (!isForWrite || grp.IsReadOnlyReferenceObject) continue;
                try
                {
                    foreach (SectionSource src in grp.GetSectionSources())
                    {
                        if (!src.IsSampled || src.SourceType == SectionSourceType.Material || src.SourceId.IsNull)
                            continue;

                        if (!map.ContainsKey(src.SourceId))
                        {
                            map[src.SourceId] = new SectionSourceSnapshot
                            {
                                SourceId = src.SourceId,
                                SourceType = src.SourceType,
                                StyleId = src.StyleId,
                                UpdateMode = src.UpdateMode
                            };
                        }
                    }
                }
                catch { }
            }
            return map;
        }

        private static List<ObjectId> CollectLabelGroupStyleIds(Transaction tr, Database db, SampleLineGroup templateGroup)
        {
            var styleIds = new List<ObjectId>();
            try
            {
                foreach (ObjectId lgId in templateGroup.GetAvailableSampleLineLabelGroupIds())
                {
                    if (!PersistentState.IsAlive(lgId, db)) continue;
                    SampleLineLabelGroup? lg = OpenPreferWrite<SampleLineLabelGroup>(tr, lgId, out _);
                    if (lg != null && PersistentState.IsAlive(lg.StyleId, db))
                    {
                        styleIds.Add(lg.StyleId);
                    }
                }
            }
            catch { }
            return styleIds;
        }

        private static SampleLineGroup OpenOrCreateTargetGroupForWrite(
            Transaction tr,
            Database db,
            GopNhomCocOptions options,
            MergeInputSnapshot snapshot)
        {
            if (options.TargetMode == MergeTargetMode.ExistingGroup)
            {
                if (tr.GetObject(options.TargetGroupId, OpenMode.ForWrite, false, true) is not SampleLineGroup target)
                    throw new InvalidOperationException("Không thể mở nhóm cọc đích để ghi.");
                if (target.IsReadOnlyReferenceObject)
                    throw new InvalidOperationException($"Nhóm cọc đích '{target.Name}' là đối tượng tham chiếu chỉ đọc, không thể gộp vào.");
                return target;
            }

            ObjectId newGroupId = SampleLineGroup.Create(snapshot.TargetDisplayName, options.AlignmentId);
            if (tr.GetObject(newGroupId, OpenMode.ForWrite, false, true) is not SampleLineGroup newGroup)
                throw new InvalidOperationException($"Không thể mở nhóm cọc mới '{snapshot.TargetDisplayName}'.");

            try
            {
                if (PersistentState.IsAlive(snapshot.DefaultSlStyleId, db) && newGroup.DefaultSamplineStyleId != snapshot.DefaultSlStyleId)
                    newGroup.DefaultSamplineStyleId = snapshot.DefaultSlStyleId;
                if (PersistentState.IsAlive(snapshot.DefaultLabelStyleId, db) && newGroup.DefaultSamplineLabelStyleId != snapshot.DefaultLabelStyleId)
                    newGroup.DefaultSamplineLabelStyleId = snapshot.DefaultLabelStyleId;
            }
            catch { }

            return newGroup;
        }

        private static int SyncSectionSources(
            Database db,
            SampleLineGroup targetGroup,
            Dictionary<ObjectId, SectionSourceSnapshot> sampledSources)
        {
            int synced = 0;
            try
            {
                foreach (SectionSource dest in targetGroup.GetSectionSources())
                {
                    if (dest.IsSampled || !sampledSources.TryGetValue(dest.SourceId, out SectionSourceSnapshot? srcInfo))
                        continue;

                    try
                    {
                        dest.IsSampled = true;
                        if (PersistentState.IsAlive(srcInfo.StyleId, db) && dest.StyleId != srcInfo.StyleId)
                        {
                            try { dest.StyleId = srcInfo.StyleId; } catch { }
                        }
                        if (dest.UpdateMode != SectionUpdateType.Dynamic)
                        {
                            try { dest.UpdateMode = SectionUpdateType.Dynamic; } catch { }
                        }
                        synced++;
                    }
                    catch { }
                }
            }
            catch { }
            return synced;
        }

        private static void EraseOverwrittenTargetLines(
            Transaction tr,
            Database db,
            ObjectId targetGroupId,
            MergePlan plan)
        {
            foreach (MergePlanRow row in plan.Rows)
            {
                if (row.Action != MergeActionKind.Overwrite) continue;

                try
                {
                    if (row.SourceSnapshot == null)
                        throw new InvalidOperationException("Thiếu dữ liệu cọc thay thế.");
                    if (!PersistentState.IsAlive(row.OverwriteTargetId, db) ||
                        tr.GetObject(row.OverwriteTargetId, OpenMode.ForWrite, false, true) is not SampleLine oldSl ||
                        oldSl.GroupId != targetGroupId)
                        throw new InvalidOperationException("Cọc cần xóa không còn hợp lệ hoặc không thuộc nhóm đích.");

                    oldSl.Erase(true);
                    if (!oldSl.IsErased)
                        throw new InvalidOperationException("Không thể xóa cọc đích.");
                }
                catch (Exception ex)
                {
                    throw new InvalidOperationException(
                        $"Hủy gộp vì không thể ghi đè cọc tại {GopNhomCocCore.FormatStation(row.Station)}: {ex.Message}", ex);
                }
            }
        }

        private static HashSet<ObjectId> CreateMergedSampleLines(
            Transaction tr,
            Database db,
            ObjectId targetGroupId,
            MergePlan plan,
            MergeExecutionResult result,
            List<ObjectId> createdIds)
        {
            var failedSourceGroupIds = new HashSet<ObjectId>();

            foreach (MergePlanRow row in plan.Rows)
            {
                if (row.SourceSnapshot == null) continue;
                if (row.Action is not (MergeActionKind.AddNew or MergeActionKind.AddRenamed or MergeActionKind.Overwrite))
                    continue;

                SampleLineSnapshot snap = row.SourceSnapshot;
                try
                {
                    ObjectId newSlId = CreateSingleSampleLine(targetGroupId, snap);
                    if (newSlId.IsNull || tr.GetObject(newSlId, OpenMode.ForWrite, false, true) is not SampleLine newSl)
                        throw new InvalidOperationException("Không thể khởi tạo đối tượng SampleLine.");

                    ApplySampleLineProperties(db, newSl, snap, row.ResolvedName);
                    VerifySampleLineReplacement(newSl, snap, row.ResolvedName, targetGroupId);

                    createdIds.Add(newSlId);

                    if (row.Action == MergeActionKind.Overwrite) result.OverwrittenCount++;
                    else result.CreatedCount++;

                    if (row.Action == MergeActionKind.AddRenamed ||
                        !string.Equals(row.ResolvedName, row.OriginalName, StringComparison.OrdinalIgnoreCase))
                    {
                        result.RenamedCount++;
                    }
                }
                catch (Exception ex)
                {
                    if (row.Action == MergeActionKind.Overwrite)
                        throw new InvalidOperationException(
                            $"Hủy gộp vì không thể tạo cọc thay thế '{snap.Name}' tại {GopNhomCocCore.FormatStation(snap.Station)}: {ex.Message}", ex);

                    result.ErrorCount++;
                    failedSourceGroupIds.Add(snap.GroupId);
                    result.Warnings.Add($"Lỗi tạo cọc '{snap.Name}' ({GopNhomCocCore.FormatStation(snap.Station)}): {ex.Message}");
                }
            }

            return failedSourceGroupIds;
        }

        private static void VerifySampleLineReplacement(
            SampleLine sampleLine,
            SampleLineSnapshot snapshot,
            string resolvedName,
            ObjectId targetGroupId)
        {
            if (sampleLine.IsErased || sampleLine.GroupId != targetGroupId)
                throw new InvalidOperationException("Cọc thay thế không tồn tại trong nhóm đích.");
            if (sampleLine.Station != snapshot.Station)
                throw new InvalidOperationException("Không thể xác minh lý trình cọc thay thế.");
            if (!string.Equals(sampleLine.Name, resolvedName, StringComparison.Ordinal))
                throw new InvalidOperationException("Không thể xác minh tên cọc thay thế.");
            if (snapshot.Vertices2d.Count >= 2 && sampleLine.Vertices.Count < 2)
                throw new InvalidOperationException("Không thể xác minh hình dạng cọc thay thế.");
        }

        private static ObjectId CreateSingleSampleLine(ObjectId targetGroupId, SampleLineSnapshot snap)
        {
            string tempName = "__SLM_" + Guid.NewGuid().ToString("N").Substring(0, 8);
            if (snap.Vertices2d.Count >= 2)
            {
                var pts = new Point2dCollection();
                foreach (Point2d pt in snap.Vertices2d) pts.Add(pt);
                try
                {
                    return SampleLine.Create(tempName, targetGroupId, pts);
                }
                catch (Exception ex)
                {
                    throw new InvalidOperationException(
                        "Không thể tạo SampleLine theo hình dạng đỉnh đã chụp; không dùng fallback lý trình để tránh mất hình dạng.", ex);
                }
            }

            return SampleLine.Create(tempName, targetGroupId, snap.Station);
        }

        private static void ApplySampleLineProperties(Database db, SampleLine newSl, SampleLineSnapshot snap, string resolvedName)
        {
            AssignUniqueNameSafe(newSl, resolvedName);
            VerifyProperty("Name", newSl.Name, resolvedName, snap);

            if (!string.Equals(newSl.Description, snap.Description, StringComparison.Ordinal))
                newSl.Description = snap.Description;
            VerifyProperty("Description", newSl.Description, snap.Description, snap);

            if (PersistentState.IsAlive(snap.LayerId, db))
            {
                if (newSl.LayerId != snap.LayerId) newSl.LayerId = snap.LayerId;
                if (newSl.LayerId != snap.LayerId)
                    throw new InvalidOperationException("Không thể xác minh Layer của SampleLine sau khi gán.");
            }
            else if (!snap.LayerId.IsNull)
            {
                throw new InvalidOperationException("Layer nguồn của SampleLine không còn hợp lệ.");
            }

            if (!snap.StyleId.IsNull)
            {
                if (!PersistentState.IsAlive(snap.StyleId, db))
                    throw new InvalidOperationException("Style nguồn của SampleLine không còn hợp lệ.");
                ObjectId currentStyle = ((Autodesk.Civil.DatabaseServices.Entity)newSl).StyleId;
                if (currentStyle != snap.StyleId) newSl.StyleId = snap.StyleId;
                if (((Autodesk.Civil.DatabaseServices.Entity)newSl).StyleId != snap.StyleId)
                    throw new InvalidOperationException("Không thể xác minh Style của SampleLine sau khi gán.");
            }

            if (newSl.LockToStation != snap.LockToStation)
                newSl.LockToStation = snap.LockToStation;
            if (newSl.LockToStation != snap.LockToStation)
                throw new InvalidOperationException("Không thể xác minh LockToStation của SampleLine sau khi gán.");
        }

        private static void VerifyProperty(string propertyName, string actual, string expected, SampleLineSnapshot snap)
        {
            if (!string.Equals(actual, expected, StringComparison.Ordinal))
                throw new InvalidOperationException($"Không thể xác minh {propertyName} của SampleLine '{snap.Name}' sau khi gán.");
        }

        private static void AssignUniqueNameSafe(SampleLine sl, string desiredName)
        {
            try
            {
                sl.Name = desiredName;
                return;
            }
            catch { }

            for (int suffix = 2; suffix <= 999; suffix++)
            {
                try
                {
                    sl.Name = $"{desiredName}_{suffix}";
                    return;
                }
                catch { }
            }

            throw new InvalidOperationException($"Không thể gán tên SampleLine '{desiredName}'.");
        }
        private static int CreateLabelGroups(
            Transaction tr,
            Database db,
            SampleLineGroup targetGroup,
            List<ObjectId> labelStyleIds,
            List<string> warnings)
        {
            var existingStyleIds = new HashSet<ObjectId>();
            try
            {
                foreach (ObjectId lgId in targetGroup.GetAvailableSampleLineLabelGroupIds())
                {
                    if (!PersistentState.IsAlive(lgId, db)) continue;
                    SampleLineLabelGroup? existingLg = OpenPreferWrite<SampleLineLabelGroup>(tr, lgId, out _);
                    if (existingLg != null && !existingLg.StyleId.IsNull)
                        existingStyleIds.Add(existingLg.StyleId);
                }
            }
            catch { }

            int count = 0;
            foreach (ObjectId styleId in labelStyleIds)
            {
                if (!PersistentState.IsAlive(styleId, db) || !existingStyleIds.Add(styleId)) continue;
                try
                {
                    SampleLineLabelGroup.Create(targetGroup.ObjectId, styleId);
                    count++;
                }
                catch (Exception ex)
                {
                    warnings.Add($"Không thể sao chép nhóm nhãn cọc: {ex.Message}");
                }
            }
            return count;
        }
    }
}
