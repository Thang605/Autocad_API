using System;
using System.Collections.Generic;

using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Geometry;
using Autodesk.Civil.DatabaseServices;

using Exception = System.Exception;

namespace MyFirstProject.Commands.CTC.TaoCorridorTheoCauKien
{
    internal static partial class TaoCorridorTheoCauKienService
    {
        private static void ProcessItem(
            Transaction tr,
            Database db,
            Editor ed,
            TaoCorridorTheoCauKienOptions options,
            ClassifiedTargets targets,
            Corridor corridor,
            BaselineItem item,
            RunCounters counters)
        {
            if (item.EntityId.IsNull || !item.EntityId.IsValid || item.EntityId.IsErased)
            {
                ed.WriteMessage($"\n  ⚠ '{item.DisplayName}' đã bị xóa khỏi bản vẽ, bỏ qua.");
                return;
            }

            Baseline? baseline = item.IsExisting ? FindBaselineByName(corridor, item.ExistingBaselineName) : null;
            if (baseline != null)
            {
                SyncAlignmentProfile(ed, baseline, item);
                if (baseline.BaselineRegions.Count == 0)
                {
                    AddFullLengthRegion(tr, ed, options, targets, baseline, item.DisplayName);
                    counters.AddedRegions++;
                    return;
                }

                foreach (BaselineRegion rg in baseline.BaselineRegions)
                {
                    ApplyCommonSettings(tr, ed, options, targets, rg, isNewRegion: false);
                    counters.UpdatedRegions++;
                    ed.WriteMessage($"\n  [=] Region '{rg.Name}' ({rg.StartStation:F2} → {rg.EndStation:F2}m): giữ lý trình, áp mặt cắt/target chung.");
                }
                return;
            }

            baseline = item.SourceType == BaselineSourceType.FeatureLine
                ? AddFeatureLineBaseline(tr, db, ed, corridor, item)
                : AddAlignmentBaseline(tr, ed, corridor, item);
            if (baseline == null) return;

            counters.AddedBaselines++;
            AddFullLengthRegion(tr, ed, options, targets, baseline, item.DisplayName);
            counters.AddedRegions++;
        }

        private static Baseline? FindBaselineByName(Corridor corridor, string name)
        {
            foreach (Baseline bl in corridor.Baselines)
            {
                if (bl.Name.Equals(name, StringComparison.OrdinalIgnoreCase))
                    return bl;
            }
            return null;
        }

        /// <summary>Alignment có sẵn: nếu người dùng đổi Profile trên bảng thì cập nhật cho Baseline.</summary>
        private static void SyncAlignmentProfile(Editor ed, Baseline baseline, BaselineItem item)
        {
            if (item.SourceType != BaselineSourceType.Alignment || baseline.IsFeatureLineBased())
                return;
            if (item.ProfileId.IsNull || (baseline.AlignmentId == item.EntityId && baseline.ProfileId == item.ProfileId))
                return;

            try
            {
                baseline.SetAlignmentAndProfile(item.EntityId, item.ProfileId);
                ed.WriteMessage($"\n  [~] Baseline '{baseline.Name}': đã đổi Profile.");
            }
            catch (Exception ex)
            {
                ed.WriteMessage($"\n  ⚠ Không đổi được Profile cho '{baseline.Name}': {ex.Message}");
            }
        }

        private static Baseline? AddFeatureLineBaseline(
            Transaction tr, Database db, Editor ed, Corridor corridor, BaselineItem item)
        {
            if (tr.GetObject(item.EntityId, OpenMode.ForRead) is not FeatureLine fl)
                return null;

            EnsureFeatureLineHasName(fl);
            string blName = GetUniqueBaselineName(corridor, $"BL_{fl.Name}");
            try
            {
                return corridor.Baselines.Add(blName, fl.ObjectId);
            }
            catch
            {
                // FeatureLine phụ thuộc (VD: trích từ Corridor khác) → tạo bản sao độc lập rồi thêm lại
                ObjectId clonedId = CloneFeatureLineAsIndependent(tr, db, fl, $"FL_Cln_{fl.Handle}");
                if (clonedId.IsNull) throw;
                ed.WriteMessage($"\n  ℹ FeatureLine '{fl.Name}' phụ thuộc → đã tạo bản sao độc lập để làm Baseline.");
                return corridor.Baselines.Add(blName, clonedId);
            }
        }

        private static Baseline? AddAlignmentBaseline(Transaction tr, Editor ed, Corridor corridor, BaselineItem item)
        {
            if (tr.GetObject(item.EntityId, OpenMode.ForRead) is not Alignment align)
                return null;

            ObjectId profileId = !item.ProfileId.IsNull && item.ProfileId.IsValid && !item.ProfileId.IsErased
                ? item.ProfileId
                : SelectDesignProfileId(tr, align);
            if (profileId.IsNull)
            {
                ed.WriteMessage($"\n  ⚠ Tuyến '{align.Name}' chưa có Profile (Trắc dọc), bỏ qua.");
                return null;
            }

            string profName = (tr.GetObject(profileId, OpenMode.ForRead) as Profile)?.Name ?? "";
            string blName = GetUniqueBaselineName(corridor, $"BL_{align.Name}_{profName}");
            return corridor.Baselines.Add(blName, align.ObjectId, profileId);
        }

        private static void EnsureFeatureLineHasName(FeatureLine fl)
        {
            if (!string.IsNullOrWhiteSpace(fl.Name)) return;
            try
            {
                fl.UpgradeOpen();
                fl.Name = $"FL_{fl.Handle}";
            }
            catch { }
        }

        private static ObjectId CloneFeatureLineAsIndependent(Transaction tr, Database db, FeatureLine srcFl, string desiredName)
        {
            try
            {
                Point3dCollection pts = srcFl.GetPoints(Autodesk.Civil.FeatureLinePointType.AllPoints);
                if (pts == null || pts.Count < 2) return ObjectId.Null;

                var bt = (BlockTable)tr.GetObject(db.BlockTableId, OpenMode.ForRead);
                var ms = (BlockTableRecord)tr.GetObject(bt[BlockTableRecord.ModelSpace], OpenMode.ForWrite);

                ObjectId poly3dId;
                using (var poly3d = new Polyline3d(Poly3dType.SimplePoly, pts, false))
                {
                    poly3d.Layer = srcFl.Layer;
                    poly3dId = ms.AppendEntity(poly3d);
                    tr.AddNewlyCreatedDBObject(poly3d, true);
                }

                ObjectId newFlId = FeatureLine.Create(desiredName, poly3dId);
                if (!poly3dId.IsNull && !poly3dId.IsErased)
                    tr.GetObject(poly3dId, OpenMode.ForWrite, false)?.Erase();

                if (!newFlId.IsNull && tr.GetObject(newFlId, OpenMode.ForWrite) is FeatureLine newFl)
                {
                    newFl.Layer = srcFl.Layer;
                    EnsureFeatureLineHasName(newFl);
                }
                return newFlId;
            }
            catch
            {
                return ObjectId.Null;
            }
        }

        /// <summary>Chọn Profile thiết kế mặc định của tuyến (ưu tiên tên DD/TK, sau đó Profile FG).</summary>
        internal static ObjectId SelectDesignProfileId(Transaction tr, Alignment align)
        {
            ObjectIdCollection profileIds = align.GetProfileIds();
            if (profileIds == null || profileIds.Count == 0) return ObjectId.Null;

            ObjectId fgCandidate = ObjectId.Null;
            ObjectId firstValid = ObjectId.Null;
            foreach (ObjectId pid in profileIds)
            {
                if (tr.GetObject(pid, OpenMode.ForRead) is not Profile prof) continue;
                if (firstValid.IsNull) firstValid = pid;

                if (prof.Name.StartsWith("DD", StringComparison.OrdinalIgnoreCase) ||
                    prof.Name.Contains("TK", StringComparison.OrdinalIgnoreCase))
                    return pid;

                if (prof.ProfileType == ProfileType.FG && fgCandidate.IsNull)
                    fgCandidate = pid;
            }
            return !fgCandidate.IsNull ? fgCandidate : firstValid;
        }

        private static string GetUniqueBaselineName(Corridor corridor, string baseName)
        {
            var existingNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (Baseline bl in corridor.Baselines)
                existingNames.Add(bl.Name);

            if (!existingNames.Contains(baseName)) return baseName;
            int index = 2;
            while (existingNames.Contains($"{baseName}_{index}")) index++;
            return $"{baseName}_{index}";
        }
    }
}
