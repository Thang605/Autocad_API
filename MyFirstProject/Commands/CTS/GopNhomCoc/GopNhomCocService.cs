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
    /// <summary>Xử lý gộp các nhóm cọc trên tuyến trong Transaction (OpenMode.ForWrite).</summary>
    internal static partial class GopNhomCocService
    {
        public static MergeExecutionResult Execute(Database db, Editor ed, GopNhomCocOptions options)
        {
            if (!PersistentState.IsAlive(options.AlignmentId, db))
                throw new InvalidOperationException("Tuyến đã chọn không còn hợp lệ.");

            var result = new MergeExecutionResult();
            var createdSampleLineIds = new List<ObjectId>();

            using (Transaction tr = db.TransactionManager.StartTransaction())
            {
                if (tr.GetObject(options.AlignmentId, OpenMode.ForWrite) is not CivAlignment alignment)
                    throw new InvalidOperationException("Không thể mở tuyến để chỉnh sửa.");

                List<SampleLineGroup> allGroups = LoadAlignmentGroupsForWrite(tr, db, alignment);
                List<SampleLineGroup> sourceGroups = ResolveSourceGroups(allGroups, options);
                if (sourceGroups.Count == 0)
                    throw new InvalidOperationException("Không có nhóm cọc nguồn hợp lệ để gộp.");

                List<SampleLineSnapshot> sourceLines = CollectSourceSnapshots(tr, db, sourceGroups);
                Dictionary<ObjectId, SectionSourceSnapshot> sampledSources = CollectSampledSources(sourceGroups);
                ObjectId defaultSlStyleId = sourceGroups[0].DefaultSamplineStyleId;
                ObjectId defaultLabelStyleId = sourceGroups[0].DefaultSamplineLabelStyleId;
                List<ObjectId> labelStyleIds = CollectLabelGroupStyleIds(tr, db, sourceGroups[0]);

                SampleLineGroup targetGroup = PrepareTargetGroup(
                    tr, db, alignment, allGroups, options, defaultSlStyleId, defaultLabelStyleId, out List<SampleLineSnapshot> targetExistingLines);

                result.TargetGroupId = targetGroup.ObjectId;
                result.TargetGroupName = targetGroup.Name ?? string.Empty;

                var sourceInfos = sourceGroups.Select(g => ReadGroupInfo(tr, db, g)).ToList();
                MergePlan plan = GopNhomCocCore.BuildMergePlan(
                    targetExistingLines,
                    sourceLines,
                    options.TargetMode,
                    result.TargetGroupName,
                    options.DuplicatePolicy,
                    options.StationTolerance,
                    sourceInfos);

                result.KeptTargetCount = plan.KeptTargetCount;
                result.SkippedCount = plan.SkippedCount;

                if (options.CopySectionSources && sampledSources.Count > 0)
                    result.SyncedSourceCount = SyncSectionSources(db, targetGroup, sampledSources);

                EraseOverwrittenTargetLines(tr, db, plan, result.Warnings);

                HashSet<ObjectId> failedSourceGroupIds = CreateMergedSampleLines(
                    tr, db, targetGroup.ObjectId, plan, result, createdSampleLineIds);

                if (options.TargetMode == MergeTargetMode.NewGroup && options.CopyLabelGroups)
                    result.CreatedLabelGroupCount = CreateLabelGroups(db, targetGroup.ObjectId, labelStyleIds, result.Warnings);

                if (options.DeleteSourceGroups)
                    DeleteCompletedSourceGroups(sourceGroups, targetGroup.ObjectId, failedSourceGroupIds, result);

                tr.Commit();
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

        private static List<SampleLineGroup> LoadAlignmentGroupsForWrite(Transaction tr, Database db, CivAlignment alignment)
        {
            var groups = new List<SampleLineGroup>();
            foreach (ObjectId grpId in alignment.GetSampleLineGroupIds())
            {
                if (!PersistentState.IsAlive(grpId, db)) continue;
                if (tr.GetObject(grpId, OpenMode.ForWrite) is SampleLineGroup grp) groups.Add(grp);
            }
            return groups;
        }

        private static List<SampleLineGroup> ResolveSourceGroups(List<SampleLineGroup> allGroups, GopNhomCocOptions options)
        {
            var byId = allGroups.ToDictionary(g => g.ObjectId);
            ObjectId excludeId = options.TargetMode == MergeTargetMode.ExistingGroup ? options.TargetGroupId : ObjectId.Null;

            var selected = new List<SampleLineGroup>();
            var seen = new HashSet<ObjectId>();
            foreach (ObjectId id in options.SourceGroupIds)
            {
                if (id == excludeId || !seen.Add(id)) continue;
                if (byId.TryGetValue(id, out SampleLineGroup? grp)) selected.Add(grp);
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

        private static Dictionary<ObjectId, SectionSourceSnapshot> CollectSampledSources(List<SampleLineGroup> sourceGroups)
        {
            var map = new Dictionary<ObjectId, SectionSourceSnapshot>();
            foreach (SampleLineGroup grp in sourceGroups)
            {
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
                    if (tr.GetObject(lgId, OpenMode.ForRead) is SampleLineLabelGroup lg && PersistentState.IsAlive(lg.StyleId, db))
                    {
                        styleIds.Add(lg.StyleId);
                    }
                }
            }
            catch { }
            return styleIds;
        }

        private static SampleLineGroup PrepareTargetGroup(
            Transaction tr,
            Database db,
            CivAlignment alignment,
            List<SampleLineGroup> allGroups,
            GopNhomCocOptions options,
            ObjectId defaultSlStyleId,
            ObjectId defaultLabelStyleId,
            out List<SampleLineSnapshot> targetExistingLines)
        {
            if (options.TargetMode == MergeTargetMode.ExistingGroup)
            {
                SampleLineGroup? target = allGroups.FirstOrDefault(g => g.ObjectId == options.TargetGroupId);
                if (target == null)
                    throw new InvalidOperationException("Nhóm cọc đích không tồn tại trên tuyến đã chọn.");
                if (target.IsReadOnlyReferenceObject)
                    throw new InvalidOperationException($"Nhóm cọc đích '{target.Name}' là đối tượng tham chiếu chỉ đọc, không thể gộp vào.");

                targetExistingLines = ReadGroupSampleLineSnapshots(tr, db, target);
                return target;
            }

            string newName = (options.NewGroupName ?? string.Empty).Trim();
            if (string.IsNullOrEmpty(newName))
                throw new InvalidOperationException("Tên nhóm cọc mới không được để trống.");

            if (allGroups.Any(g => string.Equals(g.Name, newName, StringComparison.OrdinalIgnoreCase)))
                throw new InvalidOperationException($"Tên nhóm cọc '{newName}' đã tồn tại trên tuyến '{alignment.Name}'.");

            ObjectId newGroupId = SampleLineGroup.Create(newName, options.AlignmentId);
            if (tr.GetObject(newGroupId, OpenMode.ForWrite) is not SampleLineGroup newGroup)
                throw new InvalidOperationException($"Không thể mở nhóm cọc mới '{newName}'.");

            try
            {
                if (PersistentState.IsAlive(defaultSlStyleId, db)) newGroup.DefaultSamplineStyleId = defaultSlStyleId;
                if (PersistentState.IsAlive(defaultLabelStyleId, db)) newGroup.DefaultSamplineLabelStyleId = defaultLabelStyleId;
            }
            catch { }

            targetExistingLines = new List<SampleLineSnapshot>();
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
                        if (PersistentState.IsAlive(srcInfo.StyleId, db))
                        {
                            try { dest.StyleId = srcInfo.StyleId; } catch { }
                        }
                        try { dest.UpdateMode = SectionUpdateType.Dynamic; } catch { }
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
            MergePlan plan,
            List<string> warnings)
        {
            foreach (MergePlanRow row in plan.Rows)
            {
                if (row.Action != MergeActionKind.Overwrite || !PersistentState.IsAlive(row.OverwriteTargetId, db))
                    continue;

                try
                {
                    if (tr.GetObject(row.OverwriteTargetId, OpenMode.ForWrite) is SampleLine oldSl)
                    {
                        oldSl.Erase(true);
                    }
                }
                catch (Exception ex)
                {
                    warnings.Add($"Không thể xóa cọc đích tại {GopNhomCocCore.FormatStation(row.Station)}: {ex.Message}");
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
                    if (newSlId.IsNull || tr.GetObject(newSlId, OpenMode.ForWrite) is not SampleLine newSl)
                        throw new InvalidOperationException("Không thể khởi tạo đối tượng SampleLine.");

                    ApplySampleLineProperties(db, newSl, snap, row.ResolvedName);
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
                    result.ErrorCount++;
                    failedSourceGroupIds.Add(snap.GroupId);
                    result.Warnings.Add($"Lỗi tạo cọc '{snap.Name}' ({GopNhomCocCore.FormatStation(snap.Station)}): {ex.Message}");
                }
            }

            return failedSourceGroupIds;
        }

        private static ObjectId CreateSingleSampleLine(ObjectId targetGroupId, SampleLineSnapshot snap)
        {
            string tempName = "__SLM_" + Guid.NewGuid().ToString("N").Substring(0, 8);
            if (snap.Vertices2d.Count >= 2)
            {
                try
                {
                    var pts = new Point2dCollection();
                    foreach (Point2d pt in snap.Vertices2d) pts.Add(pt);
                    return SampleLine.Create(tempName, targetGroupId, pts);
                }
                catch
                {
                    // Fallback dùng lý trình nếu tập đỉnh gốc không hợp lệ khi chuyển nhóm.
                }
            }

            return SampleLine.Create(tempName, targetGroupId, snap.Station);
        }

        private static void ApplySampleLineProperties(Database db, SampleLine newSl, SampleLineSnapshot snap, string resolvedName)
        {
            AssignUniqueNameSafe(newSl, resolvedName);

            try
            {
                if (!string.IsNullOrEmpty(snap.Description)) newSl.Description = snap.Description;
            }
            catch { }

            try
            {
                if (PersistentState.IsAlive(snap.LayerId, db)) newSl.LayerId = snap.LayerId;
            }
            catch { }

            try
            {
                if (PersistentState.IsAlive(snap.StyleId, db)) newSl.StyleId = snap.StyleId;
            }
            catch { }

            try { newSl.LockToStation = snap.LockToStation; }
            catch { }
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
        }

        private static int CreateLabelGroups(
            Database db,
            ObjectId targetGroupId,
            List<ObjectId> labelStyleIds,
            List<string> warnings)
        {
            int count = 0;
            foreach (ObjectId styleId in labelStyleIds)
            {
                if (!PersistentState.IsAlive(styleId, db)) continue;
                try
                {
                    SampleLineLabelGroup.Create(targetGroupId, styleId);
                    count++;
                }
                catch (Exception ex)
                {
                    warnings.Add($"Không thể sao chép nhóm nhãn cọc: {ex.Message}");
                }
            }
            return count;
        }

        private static void DeleteCompletedSourceGroups(
            List<SampleLineGroup> sourceGroups,
            ObjectId targetGroupId,
            HashSet<ObjectId> failedSourceGroupIds,
            MergeExecutionResult result)
        {
            foreach (SampleLineGroup srcGroup in sourceGroups)
            {
                if (srcGroup.ObjectId == targetGroupId) continue;

                if (failedSourceGroupIds.Contains(srcGroup.ObjectId))
                {
                    result.Warnings.Add($"Giữ lại nhóm '{srcGroup.Name}' vì có cọc tạo lỗi.");
                    continue;
                }

                if (srcGroup.IsReadOnlyReferenceObject)
                {
                    result.Warnings.Add($"Không thể xóa nhóm '{srcGroup.Name}' (đối tượng tham chiếu chỉ đọc).");
                    continue;
                }

                try
                {
                    srcGroup.Erase(true);
                    result.DeletedGroupCount++;
                }
                catch (Exception ex)
                {
                    result.Warnings.Add($"Không thể xóa nhóm '{srcGroup.Name}': {ex.Message}");
                }
            }
        }
    }
}
