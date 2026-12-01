using System;
using System.Collections.Generic;
using System.Linq;

using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.Geometry;
using Autodesk.Civil.DatabaseServices;

using MyFirstProject.Shared.UI;

using CivAlignment = Autodesk.Civil.DatabaseServices.Alignment;
using CivEntity = Autodesk.Civil.DatabaseServices.Entity;
using CivilDocument = Autodesk.Civil.ApplicationServices.CivilDocument;

namespace MyFirstProject.Commands.CTS.GopNhomCoc
{
    /// <summary>Phần truy vấn chỉ-đọc cho giao diện và bảng xem trước.</summary>
    internal static partial class GopNhomCocService
    {
        public static List<AlignmentSummaryItem> GetAlignments(Database db)
        {
            var result = new List<AlignmentSummaryItem>();
            CivilDocument? civDoc = CivilDocument.GetCivilDocument(db);
            if (civDoc == null) return result;

            using (Transaction tr = db.TransactionManager.StartOpenCloseTransaction())
            {
                foreach (ObjectId alignId in civDoc.GetAlignmentIds())
                {
                    if (!PersistentState.IsAlive(alignId, db)) continue;
                    if (tr.GetObject(alignId, OpenMode.ForRead) is not CivAlignment alignment) continue;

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

            using (Transaction tr = db.TransactionManager.StartOpenCloseTransaction())
            {
                if (tr.GetObject(alignmentId, OpenMode.ForRead) is CivAlignment alignment)
                {
                    foreach (ObjectId groupId in alignment.GetSampleLineGroupIds())
                    {
                        if (!PersistentState.IsAlive(groupId, db)) continue;
                        if (tr.GetObject(groupId, OpenMode.ForRead) is not SampleLineGroup group) continue;
                        list.Add(ReadGroupInfo(tr, db, group));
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

            using (Transaction tr = db.TransactionManager.StartOpenCloseTransaction())
            {
                foreach (ObjectId id in PersistentState.FilterAlive(pickedIds, db))
                {
                    Autodesk.AutoCAD.DatabaseServices.DBObject obj = tr.GetObject(id, OpenMode.ForRead);
                    ObjectId resolvedAlignId = ObjectId.Null;

                    if (obj is CivAlignment al)
                    {
                        resolvedAlignId = al.ObjectId;
                    }
                    else if (obj is SampleLine sl && PersistentState.IsAlive(sl.GroupId, db))
                    {
                        if (tr.GetObject(sl.GroupId, OpenMode.ForRead) is SampleLineGroup slg)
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

            using (Transaction tr = db.TransactionManager.StartOpenCloseTransaction())
            {
                if (tr.GetObject(options.AlignmentId, OpenMode.ForRead) is not CivAlignment alignment)
                {
                    tr.Commit();
                    return new MergePlan();
                }

                var validGroupSet = new HashSet<ObjectId>();
                foreach (ObjectId gId in alignment.GetSampleLineGroupIds())
                {
                    if (PersistentState.IsAlive(gId, db)) validGroupSet.Add(gId);
                }

                var targetLines = new List<SampleLineSnapshot>();
                string targetDisplayName = options.TargetMode == MergeTargetMode.NewGroup
                    ? options.NewGroupName.Trim()
                    : options.TargetGroupName;

                ObjectId excludeTargetId = ObjectId.Null;
                if (options.TargetMode == MergeTargetMode.ExistingGroup
                    && validGroupSet.Contains(options.TargetGroupId)
                    && tr.GetObject(options.TargetGroupId, OpenMode.ForRead) is SampleLineGroup tgtGroup)
                {
                    excludeTargetId = tgtGroup.ObjectId;
                    targetDisplayName = tgtGroup.Name ?? string.Empty;
                    targetLines = ReadGroupSampleLineSnapshots(tr, db, tgtGroup);
                }

                var sourceLines = new List<SampleLineSnapshot>();
                var sourceGroupInfos = new List<SampleLineGroupInfo>();
                var seenSource = new HashSet<ObjectId>();

                foreach (ObjectId srcGroupId in options.SourceGroupIds)
                {
                    if (!validGroupSet.Contains(srcGroupId) || srcGroupId == excludeTargetId || !seenSource.Add(srcGroupId))
                        continue;

                    if (tr.GetObject(srcGroupId, OpenMode.ForRead) is not SampleLineGroup srcGroup) continue;
                    sourceGroupInfos.Add(ReadGroupInfo(tr, db, srcGroup));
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

        private static SampleLineGroupInfo ReadGroupInfo(Transaction tr, Database db, SampleLineGroup group)
        {
            double? minSt = null, maxSt = null;
            int slCount = 0;

            foreach (ObjectId slId in group.GetSampleLineIds())
            {
                if (!PersistentState.IsAlive(slId, db)) continue;
                if (tr.GetObject(slId, OpenMode.ForRead) is not SampleLine sl) continue;

                slCount++;
                if (!minSt.HasValue || sl.Station < minSt.Value) minSt = sl.Station;
                if (!maxSt.HasValue || sl.Station > maxSt.Value) maxSt = sl.Station;
            }

            int sectionViewCount = CountSectionViews(group);
            int materialListCount = CountMaterialLists(group);
            int sampledSourceCount = CountSampledSources(group);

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
                IsReadOnly = group.IsReadOnlyReferenceObject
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
                if (!PersistentState.IsAlive(slId, db)) continue;
                if (tr.GetObject(slId, OpenMode.ForRead) is not SampleLine sl) continue;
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
