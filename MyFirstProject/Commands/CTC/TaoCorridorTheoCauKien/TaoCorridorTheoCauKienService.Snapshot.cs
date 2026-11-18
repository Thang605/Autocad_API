using System;
using System.Collections.Generic;

using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.Civil.DatabaseServices;

using DBObject = Autodesk.AutoCAD.DatabaseServices.DBObject;

namespace MyFirstProject.Commands.CTC.TaoCorridorTheoCauKien
{
    /// <summary>Đọc Corridor có sẵn (chỉ ForRead) để nạp danh sách Baseline và thiết lập chung lên Form.</summary>
    internal static partial class TaoCorridorTheoCauKienService
    {
        internal static CorridorSnapshot ReadCorridorSnapshot(Database db, ObjectId corridorId)
        {
            var snap = new CorridorSnapshot();
            if (!IsAlive(corridorId)) return snap;

            using (Transaction tr = db.TransactionManager.StartOpenCloseTransaction())
            {
                if (tr.GetObject(corridorId, OpenMode.ForRead) is not Corridor corridor)
                    return snap;

                var offsetSet = new HashSet<ObjectId>();
                foreach (Baseline bl in corridor.Baselines)
                {
                    BaselineItem? item = DescribeBaseline(tr, bl);
                    if (item != null) snap.Items.Add(item);

                    foreach (BaselineRegion rg in bl.BaselineRegions)
                        ReadRegionSettings(rg, snap, offsetSet);
                }
                tr.Commit();
            }
            return snap;
        }

        private static BaselineItem? DescribeBaseline(Transaction tr, Baseline bl)
        {
            if (bl.IsFeatureLineBased())
            {
                ObjectId flId = bl.FeatureLineId;
                return new BaselineItem
                {
                    SourceType = BaselineSourceType.FeatureLine,
                    EntityId = flId,
                    DisplayName = IsAlive(flId) ? DescribeEntity(tr, flId) : $"{bl.Name} (FL đã xóa)",
                    ExistingBaselineName = bl.Name
                };
            }

            ObjectId alId = bl.AlignmentId;
            return new BaselineItem
            {
                SourceType = BaselineSourceType.Alignment,
                EntityId = alId,
                ProfileId = bl.ProfileId,
                DisplayName = IsAlive(alId) ? DescribeEntity(tr, alId) : $"{bl.Name} (Tuyến đã xóa)",
                ExistingBaselineName = bl.Name
            };
        }

        /// <summary>Lấy Mặt cắt / Bước cọc / Target từ Region đầu tiên có dữ liệu (gộp Target mở rộng của mọi Region).</summary>
        private static void ReadRegionSettings(BaselineRegion rg, CorridorSnapshot snap, HashSet<ObjectId> offsetSet)
        {
            if (!snap.HasRegionSettings)
            {
                snap.HasRegionSettings = true;
                snap.AssemblyId = rg.AssemblyId;
                try
                {
                    var setting = rg.AppliedAssemblySetting;
                    if (setting != null)
                    {
                        snap.FreqTangent = setting.FrequencyAlongTangents;
                        snap.FreqCurve = setting.FrequencyAlongCurves;
                    }
                }
                catch { }
            }

            try
            {
                SubassemblyTargetInfoCollection infos = rg.GetTargets();
                if (infos == null) return;
                foreach (SubassemblyTargetInfo ti in infos)
                {
                    bool isSurface = ti.TargetType.ToString().Contains("Surface", StringComparison.OrdinalIgnoreCase);
                    foreach (ObjectId id in ti.TargetIds)
                    {
                        if (!IsAlive(id)) continue;
                        if (isSurface)
                        {
                            if (snap.SurfaceId.IsNull) snap.SurfaceId = id;
                        }
                        else if (offsetSet.Add(id))
                        {
                            snap.OffsetTargetIds.Add(id);
                        }
                    }
                }
            }
            catch { }
        }

        /// <summary>Tên hiển thị của FeatureLine / Alignment.</summary>
        internal static string DescribeEntity(Transaction tr, ObjectId id)
        {
            DBObject obj = tr.GetObject(id, OpenMode.ForRead);
            if (obj is Alignment al)
                return $"{al.Name} ({al.StartingStation:F1} → {al.EndingStation:F1}m)";
            if (obj is FeatureLine fl)
            {
                string name = string.IsNullOrWhiteSpace(fl.Name) ? $"FL#{fl.Handle}" : fl.Name;
                return $"{name} (L={fl.Length2D:F2}m)";
            }
            return id.Handle.ToString();
        }

        /// <summary>Danh sách Profile của tuyến (tên, Id).</summary>
        internal static List<(string Name, ObjectId Id)> GetProfiles(Transaction tr, Alignment align)
        {
            var list = new List<(string, ObjectId)>();
            foreach (ObjectId pid in align.GetProfileIds())
            {
                if (tr.GetObject(pid, OpenMode.ForRead) is Profile prof)
                    list.Add((prof.Name, pid));
            }
            return list;
        }
    }
}
