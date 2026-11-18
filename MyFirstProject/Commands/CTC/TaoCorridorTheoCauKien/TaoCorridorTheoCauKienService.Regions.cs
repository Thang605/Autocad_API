using System;
using System.Collections.Generic;

using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.Civil.DatabaseServices;

using DBObject = Autodesk.AutoCAD.DatabaseServices.DBObject;
using Exception = System.Exception;

namespace MyFirstProject.Commands.CTC.TaoCorridorTheoCauKien
{
    /// <summary>Target chung đã phân loại theo kiểu đối tượng Civil 3D chấp nhận.</summary>
    internal sealed class ClassifiedTargets
    {
        public ObjectId SurfaceId { get; set; } = ObjectId.Null;
        public List<ObjectId> OffsetIds { get; } = new List<ObjectId>();
        public List<ObjectId> ElevationIds { get; } = new List<ObjectId>();
    }

    internal static partial class TaoCorridorTheoCauKienService
    {
        private static ClassifiedTargets ClassifyTargets(Transaction tr, TaoCorridorTheoCauKienOptions options)
        {
            var result = new ClassifiedTargets();
            if (IsAlive(options.TargetSurfaceId))
                result.SurfaceId = options.TargetSurfaceId;

            foreach (ObjectId id in options.OffsetTargetIds)
            {
                if (!IsAlive(id)) continue;
                DBObject obj = tr.GetObject(id, OpenMode.ForRead);

                // Offset / Width: Alignment, FeatureLine, Polyline 2D/3D
                if (obj is Alignment || obj is FeatureLine || obj is Polyline || obj is Polyline2d || obj is Polyline3d)
                    result.OffsetIds.Add(id);

                // Elevation: FeatureLine, Profile, Polyline 3D
                if (obj is FeatureLine || obj is Profile || obj is Polyline3d)
                    result.ElevationIds.Add(id);
            }
            return result;
        }

        private static bool IsAlive(ObjectId id) => !id.IsNull && id.IsValid && !id.IsErased;

        private static void AddFullLengthRegion(
            Transaction tr,
            Editor ed,
            TaoCorridorTheoCauKienOptions options,
            ClassifiedTargets targets,
            Baseline baseline,
            string displayName)
        {
            double start = baseline.StartStation;
            double end = baseline.EndStation;
            string regName = GetUniqueRegionName(baseline, $"RG_{displayName}");
            BaselineRegion region = baseline.BaselineRegions.Add(regName, options.AssemblyId, start, end);

            ApplyCommonSettings(tr, ed, options, targets, region, isNewRegion: true);
            ed.WriteMessage($"\n  [+] '{baseline.Name}' → Region '{region.Name}' ({start:F2} → {end:F2}m)");
        }

        /// <summary>Áp Mặt cắt + Bước cọc + Target chung cho 1 Region (KHÔNG đổi lý trình).</summary>
        private static void ApplyCommonSettings(
            Transaction tr,
            Editor ed,
            TaoCorridorTheoCauKienOptions options,
            ClassifiedTargets targets,
            BaselineRegion region,
            bool isNewRegion)
        {
            if (!isNewRegion && region.AssemblyId != options.AssemblyId)
            {
                try
                {
                    region.AssemblyId = options.AssemblyId;
                }
                catch (Exception ex)
                {
                    ed.WriteMessage($"\n  ⚠ Không đổi được Mặt cắt cho Region '{region.Name}': {ex.Message}");
                }
            }

            ApplyRegionFrequency(region, options.FreqTangent, options.FreqCurve);
            ApplyTargets(region, targets, ed);
        }

        private static void ApplyRegionFrequency(BaselineRegion region, double tangentFreq, double curveFreq)
        {
            try
            {
                var setting = region.AppliedAssemblySetting;
                if (setting == null) return;

                setting.FrequencyAlongTangents = Math.Max(0.5, tangentFreq);
                setting.FrequencyAlongCurves = Math.Max(0.5, curveFreq);
                setting.FrequencyAlongSpirals = Math.Max(0.5, curveFreq);
                setting.FrequencyAlongProfileCurves = Math.Max(1.0, curveFreq);
                setting.FrequencyAlongTargetCurves = Math.Max(1.0, curveFreq);
                setting.AppliedAtHorizontalGeometryPoints = true;
                setting.AppliedAtProfileGeometryPoints = true;
                setting.AppliedAtSuperelevationCriticalPoints = true;
                setting.AppliedAtOffsetTargetGeometryPoints = true;
            }
            catch { }
        }

        private static void ApplyTargets(BaselineRegion region, ClassifiedTargets targets, Editor ed)
        {
            try
            {
                var result = TryApplyTargets(region, targets, includeOffsets: true);
                ReportSurfaceTargets(region, targets, result, ed);
            }
            catch (Exception ex)
            {
                // Target mở rộng / cao độ không hợp lệ làm SetTargets lỗi → thử lại chỉ với bề mặt
                ed.WriteMessage($"\n    ⚠ Gán Target mở rộng/cao độ cho Region '{region.Name}' lỗi: {ex.Message}. Thử lại chỉ với bề mặt...");
                try
                {
                    var result = TryApplyTargets(region, targets, includeOffsets: false);
                    ReportSurfaceTargets(region, targets, result, ed);
                }
                catch (Exception ex2)
                {
                    ed.WriteMessage($"\n    ❌ Không gán được bề mặt cho Region '{region.Name}': {ex2.Message}");
                }
            }
        }

        /// <summary>Gán Target cho Region, trả về (số ô Target Surface của Mặt cắt, số ô đã gán bề mặt).</summary>
        private static (int Slots, int Assigned) TryApplyTargets(BaselineRegion region, ClassifiedTargets targets, bool includeOffsets)
        {
            SubassemblyTargetInfoCollection infos = region.GetTargets();
            if (infos == null || infos.Count == 0) return (0, 0);

            bool modified = false;
            int surfaceSlots = 0;
            int surfaceCount = 0;
            foreach (SubassemblyTargetInfo ti in infos)
            {
                string type = ti.TargetType.ToString();
                bool isSurface = type.Contains("Surface", StringComparison.OrdinalIgnoreCase);
                ObjectIdCollection? ids = null;
                if (isSurface) surfaceSlots++;

                if (isSurface)
                    ids = IsAlive(targets.SurfaceId) ? new ObjectIdCollection { targets.SurfaceId } : new ObjectIdCollection();
                else if (!includeOffsets)
                    continue;
                else if (type.Contains("Elevation", StringComparison.OrdinalIgnoreCase))
                    ids = ToCollection(targets.ElevationIds);
                else if (type.Contains("Offset", StringComparison.OrdinalIgnoreCase) ||
                         type.Contains("Width", StringComparison.OrdinalIgnoreCase))
                    ids = ToCollection(targets.OffsetIds);

                if (ids == null) continue;

                // Bỏ qua nếu không có gì thay đổi (Target đang rỗng và không gán mới)
                if (ids.Count == 0 && (ti.TargetIds == null || ti.TargetIds.Count == 0)) continue;

                ti.TargetIds = ids;
                modified = true;
                if (isSurface && ids.Count > 0) surfaceCount++;

                // TargetToOption chỉ áp dụng khi có ≥ 2 Target; với 1 bề mặt sẽ ném lỗi → KHÔNG được làm hỏng việc gán
                if (ids.Count >= 2)
                {
                    try { ti.TargetToOption = SubassemblyTargetToOption.Nearest; }
                    catch { }
                }
            }

            if (modified)
                region.SetTargets(infos);
            return (surfaceSlots, surfaceCount);
        }

        private static void ReportSurfaceTargets(BaselineRegion region, ClassifiedTargets targets, (int Slots, int Assigned) r, Editor ed)
        {
            if (r.Assigned > 0)
                ed.WriteMessage($"\n    ✓ Region '{region.Name}': đã gán bề mặt cho {r.Assigned}/{r.Slots} Target Surface.");
            else if (r.Slots > 0 && !IsAlive(targets.SurfaceId))
                ed.WriteMessage($"\n    ⚠ Region '{region.Name}': Mặt cắt có {r.Slots} Target Surface nhưng chưa chọn bề mặt trên Form.");
        }

        private static ObjectIdCollection ToCollection(List<ObjectId> ids)
        {
            var col = new ObjectIdCollection();
            foreach (ObjectId id in ids)
            {
                if (IsAlive(id)) col.Add(id);
            }
            return col;
        }

        private static string GetUniqueRegionName(Baseline baseline, string baseName)
        {
            var existingNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (BaselineRegion rg in baseline.BaselineRegions)
                existingNames.Add(rg.Name);

            if (!existingNames.Contains(baseName)) return baseName;
            int index = 2;
            while (existingNames.Contains($"{baseName}_{index}")) index++;
            return $"{baseName}_{index}";
        }
    }
}
