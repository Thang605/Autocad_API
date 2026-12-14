using System;
using System.Collections.Generic;
using System.Linq;

using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.Geometry;
using Autodesk.Civil.DatabaseServices;

using MyFirstProject.Shared.UI;

using CadDBObject = Autodesk.AutoCAD.DatabaseServices.DBObject;
using CivAlignment = Autodesk.Civil.DatabaseServices.Alignment;
using CivEntity = Autodesk.Civil.DatabaseServices.Entity;
using CivilDocument = Autodesk.Civil.ApplicationServices.CivilDocument;

namespace MyFirstProject.Commands.CTS.GopNhomCoc
{
    /// <summary>Phần truy vấn dữ liệu cho giao diện và bảng xem trước.</summary>
    internal static partial class GopNhomCocService
    {
        private static bool TryOpenForWrite<T>(Transaction tr, ObjectId id, out T? obj) where T : CadDBObject
        {
            obj = null;
            try
            {
                obj = tr.GetObject(id, OpenMode.ForWrite, false, true) as T;
                return obj != null;
            }
            catch
            {
                return false;
            }
        }

        private static T? OpenPreferWrite<T>(Transaction tr, ObjectId id, out bool isForWrite) where T : CadDBObject
        {
            if (TryOpenForWrite(tr, id, out T? writable))
            {
                isForWrite = true;
                return writable;
            }

            isForWrite = false;
            try
            {
                return tr.GetObject(id, OpenMode.ForRead, false, true) as T;
            }
            catch
            {
                return null;
            }
        }

        public static List<AlignmentSummaryItem> GetAlignments(Database db)
        {
            var result = new List<AlignmentSummaryItem>();
            CivilDocument? civDoc = CivilDocument.GetCivilDocument(db);
            if (civDoc == null) return result;

            using (Transaction tr = db.TransactionManager.StartTransaction())
            {
                foreach (ObjectId alignId in civDoc.GetAlignmentIds())
                {
                    if (!PersistentState.IsAlive(alignId, db)) continue;
                    CivAlignment? alignment = OpenPreferWrite<CivAlignment>(tr, alignId, out _);
                    if (alignment == null) continue;

                    int groupCount = 0;
                    foreach (ObjectId grpId in alignment.GetSampleLineGroupIds())
                    {
                        if (PersistentState.IsAlive(grpId, db)) groupCount++;
                    }

                    result.Add(new AlignmentSummaryItem
                    {
                        Id = alignId,
                        Name = alignment.Name ?? string.Empty,
                        GroupCount = groupCount
                    });
                }
                tr.Commit();
            }

            return result
                .OrderByDescending(a => a.GroupCount >= 2)
                .ThenBy(a => a.Name, StringComparer.OrdinalIgnoreCase)
                .ToList();
        }

        public static List<SampleLineGroupInfo> GetGroupsForAlignment(Database db, ObjectId alignmentId)
        {
            var list = new List<SampleLineGroupInfo>();
            if (!PersistentState.IsAlive(alignmentId, db)) return list;

            using (Transaction tr = db.TransactionManager.StartTransaction())
            {
                CivAlignment? alignment = OpenPreferWrite<CivAlignment>(tr, alignmentId, out _);
                if (alignment != null)
                {
                    foreach (ObjectId groupId in alignment.GetSampleLineGroupIds())
                    {
                        if (!PersistentState.IsAlive(groupId, db)) continue;
                        SampleLineGroup? group = OpenPreferWrite<SampleLineGroup>(tr, groupId, out bool isForWrite);
                        if (group == null) continue;
                        list.Add(ReadGroupInfo(tr, db, group, isForWrite));
                    }
                }
                tr.Commit();
            }

            return list;
        }

        public static (ObjectId AlignmentId, List<ObjectId> GroupIds, string? ErrorMessage) ResolveFromPickedEntities(
            Database db,
            IEnumerable<ObjectId> pickedIds)
        {
            ObjectId alignmentId = ObjectId.Null;
            var groupIds = new List<ObjectId>();
            var seenGroups = new HashSet<ObjectId>();

            using (Transaction tr = db.TransactionManager.StartTransaction())
            {
                foreach (ObjectId id in PersistentState.FilterAlive(pickedIds, db))
                {
                    CadDBObject? obj = OpenPreferWrite<CadDBObject>(tr, id, out _);
                    if (obj == null) continue;

                    ObjectId resolvedAlignId = ObjectId.Null;
                    if (obj is CivAlignment al)
                    {
                        resolvedAlignId = al.ObjectId;
                    }
                    else if (obj is SampleLine sl && PersistentState.IsAlive(sl.GroupId, db))
                    {
                        SampleLineGroup? slg = OpenPreferWrite<SampleLineGroup>(tr, sl.GroupId, out _);
                        if (slg != null)
                        {
                            resolvedAlignId = slg.ParentAlignmentId;
                            if (seenGroups.Add(slg.ObjectId))
                            {
                                groupIds.Add(slg.ObjectId);
                            }
                        }
                    }

                    if (!PersistentState.IsAlive(resolvedAlignId, db)) continue;
                    if (alignmentId.IsNull)
                    {
                        alignmentId = resolvedAlignId;
                    }
                    else if (alignmentId != resolvedAlignId)
                    {
                        tr.Commit();
                        return (ObjectId.Null, new List<ObjectId>(),
                            "Các đối tượng đã chọn thuộc nhiều tuyến khác nhau. Vui lòng chọn các cọc trên cùng một tuyến.");
                    }
                }
                tr.Commit();
            }

            return (alignmentId, groupIds, null);
        }

        public static MergePlan BuildPreview(Database db, GopNhomCocOptions options)
        {
            if (!PersistentState.IsAlive(options.AlignmentId, db))
            {
                return new MergePlan { TargetDisplayName = string.Empty };
            }

            using (Transaction tr = db.TransactionManager.StartTransaction())
            {
                CivAlignment? alignment = OpenPreferWrite<CivAlignment>(tr, options.AlignmentId, out _);
                if (alignment == null)
                    throw new InvalidOperationException("Không thể mở tuyến để xem trước dữ liệu.");

                var allGroups = new List<(SampleLineGroup Group, bool IsForWrite)>();
                foreach (ObjectId groupId in alignment.GetSampleLineGroupIds())
                {
                    if (!PersistentState.IsAlive(groupId, db))
                        throw new InvalidOperationException("Tuyến chứa nhóm cọc không còn hợp lệ.");
                    SampleLineGroup? group = OpenPreferWrite<SampleLineGroup>(tr, groupId, out bool isForWrite);
                    if (group == null)
                        throw new InvalidOperationException("Không thể mở nhóm cọc để xem trước an toàn.");
                    allGroups.Add((group, isForWrite));
                }
                var validGroupSet = allGroups.Select(x => x.Group.ObjectId).ToHashSet();

                var targetLines = new List<SampleLineSnapshot>();
                string targetDisplayName = options.TargetMode == MergeTargetMode.NewGroup
                    ? options.NewGroupName.Trim()
                    : options.TargetGroupName;

                ObjectId excludeTargetId = ObjectId.Null;
                if (options.TargetMode == MergeTargetMode.ExistingGroup)
                {
                    if (!validGroupSet.Contains(options.TargetGroupId))
                        throw new InvalidOperationException("Nhóm cọc đích không tồn tại hoặc không thể mở.");
                    SampleLineGroup tgtGroup = allGroups.First(x => x.Group.ObjectId == options.TargetGroupId).Group;
                    excludeTargetId = tgtGroup.ObjectId;
                    targetDisplayName = tgtGroup.Name ?? string.Empty;
                    targetLines = ReadGroupSampleLineSnapshots(tr, db, tgtGroup);
                }

                var sourceLines = new List<SampleLineSnapshot>();
                var sourceGroupInfos = new List<SampleLineGroupInfo>();
                var seenSource = new HashSet<ObjectId>();

                foreach (ObjectId srcGroupId in options.SourceGroupIds)
                {
                    if (srcGroupId == excludeTargetId || !seenSource.Add(srcGroupId))
                        continue;
                    if (!validGroupSet.Contains(srcGroupId))
                        throw new InvalidOperationException("Một nhóm cọc nguồn đã chọn không tồn tại hoặc không thể mở.");

                    SampleLineGroup srcGroup = allGroups.First(x => x.Group.ObjectId == srcGroupId).Group;
                    bool srcIsForWrite = allGroups.First(x => x.Group.ObjectId == srcGroupId).IsForWrite;
                    sourceGroupInfos.Add(ReadGroupInfo(tr, db, srcGroup, srcIsForWrite));
                    sourceLines.AddRange(ReadGroupSampleLineSnapshots(tr, db, srcGroup));
                }

                tr.Commit();
                return GopNhomCocCore.BuildMergePlan(
                    targetLines,
                    sourceLines,
                    options.TargetMode,
                    targetDisplayName,
                    options.DuplicatePolicy,
                    options.StationTolerance,
                    sourceGroupInfos);
            }
        }

        private static SampleLineGroupInfo ReadGroupInfo(Transaction tr, Database db, SampleLineGroup group, bool isGroupOpenForWrite)
        {
            double? minSt = null, maxSt = null;
            int slCount = 0;
            bool sampleLineReadFailed = false;

            foreach (ObjectId slId in group.GetSampleLineIds())
            {
                if (!PersistentState.IsAlive(slId, db))
                {
                    sampleLineReadFailed = true;
                    continue;
                }
                SampleLine? sl = OpenPreferWrite<SampleLine>(tr, slId, out _);
                if (sl == null)
                {
                    sampleLineReadFailed = true;
                    continue;
                }

                slCount++;
                if (!minSt.HasValue || sl.Station < minSt.Value) minSt = sl.Station;
                if (!maxSt.HasValue || sl.Station > maxSt.Value) maxSt = sl.Station;
            }

            bool canMutateInternals = isGroupOpenForWrite && !group.IsReadOnlyReferenceObject;
            int sectionViewCount = CountSectionViews(group);
            int materialListCount = canMutateInternals ? CountMaterialLists(group) : 0;
            int sampledSourceCount = canMutateInternals ? CountSampledSources(group) : 0;
            bool safe = isGroupOpenForWrite && !group.IsReadOnlyReferenceObject && !sampleLineReadFailed;
            string safetyIssue = !isGroupOpenForWrite
                ? "Không mở được nhóm để ghi."
                : group.IsReadOnlyReferenceObject
                    ? "Nhóm là đối tượng tham chiếu chỉ đọc."
                    : sampleLineReadFailed ? "Không đọc được một hoặc nhiều SampleLine." : string.Empty;

            return new SampleLineGroupInfo
            {
                Id = group.ObjectId,
                Name = group.Name ?? string.Empty,
                SampleLineCount = slCount,
                MinStation = minSt,
                MaxStation = maxSt,
                SectionViewCount = sectionViewCount,
                MaterialListCount = materialListCount,
                SampledSourceCount = sampledSourceCount,
                IsReadOnly = group.IsReadOnlyReferenceObject,
                IsSafeForMerge = safe,
                SafetyIssue = safetyIssue
            };
        }

        private static int CountSectionViews(SampleLineGroup group)
        {
            int count = 0;
            try
            {
                foreach (SectionViewGroup svg in group.SectionViewGroups)
                {
                    count += svg.GetSectionViewIds().Count;
                }
            }
            catch { }

            try
            {
                if (group.IndividualSectionViewGroup != null)
                {
                    count += group.IndividualSectionViewGroup.GetSectionViewIds().Count;
                }
            }
            catch { }

            return count;
        }

        private static int CountMaterialLists(SampleLineGroup group)
        {
            try { return group.MaterialLists.Count; }
            catch { return 0; }
        }

        private static int CountSampledSources(SampleLineGroup group)
        {
            int count = 0;
            try
            {
                foreach (SectionSource src in group.GetSectionSources())
                {
                    if (src.IsSampled) count++;
                }
            }
            catch { }
            return count;
        }

        private static List<SampleLineSnapshot> ReadGroupSampleLineSnapshots(Transaction tr, Database db, SampleLineGroup group)
        {
            var list = new List<SampleLineSnapshot>();
            string groupName = group.Name ?? string.Empty;

            foreach (ObjectId slId in group.GetSampleLineIds())
            {
                if (!PersistentState.IsAlive(slId, db))
                    throw new InvalidOperationException($"Nhóm cọc '{groupName}' chứa SampleLine đã bị xóa hoặc không còn hợp lệ.");

                SampleLine? sl = OpenPreferWrite<SampleLine>(tr, slId, out _);
                if (sl == null)
                    throw new InvalidOperationException($"Không thể mở SampleLine trong nhóm cọc '{groupName}' để chụp snapshot.");

                list.Add(ReadSampleLineSnapshot(sl, group.ObjectId, groupName));
            }

            list.Sort((a, b) =>
            {
                int cmp = a.Station.CompareTo(b.Station);
                return cmp != 0 ? cmp : string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase);
            });
            return list;
        }

        internal static SampleLineSnapshot ReadSampleLineSnapshot(SampleLine sl, ObjectId groupId, string groupName)
        {
            var rawPts = new List<(Point2d Pt, SampleLineVertexSideType Side)>();
            Point2d? centerPt = null;

            foreach (SampleLineVertex vertex in sl.Vertices)
            {
                var p2d = new Point2d(vertex.Location.X, vertex.Location.Y);
                rawPts.Add((p2d, vertex.Side));
                if (vertex.Side == SampleLineVertexSideType.Center)
                {
                    centerPt = p2d;
                }
            }

            if (rawPts.Count >= 2 &&
                rawPts[0].Side == SampleLineVertexSideType.Right &&
                rawPts[rawPts.Count - 1].Side == SampleLineVertexSideType.Left)
            {
                rawPts.Reverse();
            }

            double leftWidth = 0.0, rightWidth = 0.0;
            if (centerPt.HasValue)
            {
                foreach ((Point2d pt, SampleLineVertexSideType side) in rawPts)
                {
                    double dist = centerPt.Value.GetDistanceTo(pt);
                    if (side == SampleLineVertexSideType.Left && dist > leftWidth) leftWidth = dist;
                    else if (side == SampleLineVertexSideType.Right && dist > rightWidth) rightWidth = dist;
                }
            }

            ObjectId styleId = ObjectId.Null;
            try { styleId = ((CivEntity)sl).StyleId; }
            catch { }

            bool hasSectionViews = false;
            try { hasSectionViews = sl.GetSectionViewIds().Count > 0; }
            catch { }

            List<Point2d> vertices2d = GopNhomCocCore.DeduplicatePoints2d(rawPts.Select(x => x.Pt).ToList());

            return new SampleLineSnapshot
            {
                Id = sl.ObjectId,
                GroupId = groupId,
                GroupName = groupName,
                Name = sl.Name ?? string.Empty,
                Description = sl.Description ?? string.Empty,
                Station = sl.Station,
                LockToStation = sl.LockToStation,
                LayerId = sl.LayerId,
                StyleId = styleId,
                Vertices2d = vertices2d,
                LeftWidth = leftWidth,
                RightWidth = rightWidth,
                HasSectionViews = hasSectionViews
            };
        }
    }
}
