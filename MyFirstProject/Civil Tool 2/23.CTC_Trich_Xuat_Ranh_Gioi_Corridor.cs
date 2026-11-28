using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Forms;

using Autodesk.AutoCAD.Runtime;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Geometry;
using Autodesk.AutoCAD.Colors;
using Autodesk.Civil.DatabaseServices;

using Application = Autodesk.AutoCAD.ApplicationServices.Application;
using CadEntity = Autodesk.AutoCAD.DatabaseServices.Entity;
using CadColor = Autodesk.AutoCAD.Colors.Color;
using AcRegion = Autodesk.AutoCAD.DatabaseServices.Region;
using DBObject = Autodesk.AutoCAD.DatabaseServices.DBObject;
using Exception = System.Exception;

[assembly: CommandClass(typeof(Civil3DCsharp.CTC_Trich_Xuat_Ranh_Gioi_Corridor_Command))]

namespace Civil3DCsharp
{
    public class CTC_Trich_Xuat_Ranh_Gioi_Corridor_Command
    {
        [CommandMethod("CTC_Trich_Xuat_Ranh_Gioi_Corridor")]
        public static void Execute()
        {
            var doc = Application.DocumentManager.MdiActiveDocument;
            if (doc == null) return;

            var db = doc.Database;
            var ed = doc.Editor;

            ed.WriteMessage("\n=======================================================");
            ed.WriteMessage("\n  [CTC] TRÍCH XUẤT ĐƯỜNG RANH GIỚI CORRIDOR (BOUNDARIES)");
            ed.WriteMessage("\n=======================================================\n");

            using (var form = new MyFirstProject.Civil_Tool_2.TrichXuatRanhGioiCorridorForm(db, ed))
            {
                var dialogResult = Application.ShowModalDialog(form);

                if (dialogResult != DialogResult.OK || !form.FormAccepted)
                {
                    ed.WriteMessage("\n[Hủy bỏ] Thao tác trích xuất ranh giới đã được hủy.");
                    return;
                }

                if (form.SelectedRegions.Count == 0)
                {
                    ed.WriteMessage("\n⚠️ Không có Region nào được chọn để trích xuất.");
                    return;
                }

                using (Transaction tr = db.TransactionManager.StartTransaction())
                {
                    try
                    {
                        var bt = tr.GetObject(db.BlockTableId, OpenMode.ForRead) as BlockTable;
                        if (bt == null) return;
                        var btr = tr.GetObject(db.CurrentSpaceId, OpenMode.ForWrite) as BlockTableRecord;
                        if (btr == null) return;

                        // Đảm bảo Layer tồn tại
                        EnsureLayer(db, tr, form.TargetLayerName, form.SelectedColorIndex);

                        int mode = form.ExtractionMode;
                        bool is2D = form.Is2D;
                        bool isClosed = form.IsClosed;
                        string layerName = form.TargetLayerName;
                        short colorIdx = form.SelectedColorIndex;

                        ed.WriteMessage($"\n🔄 Bắt đầu xử lý {form.SelectedRegions.Count} Region...");
                        ed.WriteMessage($"\n  • Chế độ xuất: {(mode == 0 ? "Ranh giới từng Region (Region Boundaries)" : mode == 1 ? "Hợp nhất ranh giới ngoài tổng thể (Corridor Outer Boundary)" : "Xuất 2 đường mép ngoài (Left & Right Lines)")}");
                        ed.WriteMessage($"\n  • Định dạng:   {(is2D ? "2D Polyline (Z = 0)" : "3D Polyline (Z thực tế)")}");
                        ed.WriteMessage($"\n  • Layer:       '{layerName}' (Màu ACI: {colorIdx})");

                        // Gom nhóm các Region theo Corridor và Baseline
                        var groupedRegions = form.SelectedRegions
                            .GroupBy(r => new { r.CorridorId, r.BaselineIndex })
                            .ToList();

                        int totalEntitiesCreated = 0;
                        int totalHatchCreated = 0;
                        int totalLabelsCreated = 0;
                        double totalCalculatedArea = 0.0;

                        List<Polyline> created2DPolylinesForUnion = new List<Polyline>();

                        foreach (var group in groupedRegions)
                        {
                            var corridor = tr.GetObject(group.Key.CorridorId, OpenMode.ForRead) as Corridor;
                            if (corridor == null) continue;

                            if (group.Key.BaselineIndex < 0 || group.Key.BaselineIndex >= corridor.Baselines.Count) continue;
                            var baseline = corridor.Baselines[group.Key.BaselineIndex];

                            bool isFeatureLine = false;
                            try { isFeatureLine = baseline.IsFeatureLineBased(); } catch { }

                            Alignment? alignment = null;
                            if (!isFeatureLine)
                            {
                                try
                                {
                                    ObjectId alignId = baseline.AlignmentId;
                                    if (!alignId.IsNull && alignId.IsValid && !alignId.IsErased)
                                    {
                                        alignment = tr.GetObject(alignId, OpenMode.ForRead) as Alignment;
                                    }
                                }
                                catch { alignment = null; }
                            }

                            foreach (var regItem in group)
                            {
                                if (regItem.RegionIndex < 0 || regItem.RegionIndex >= baseline.BaselineRegions.Count) continue;
                                var baselineRegion = baseline.BaselineRegions[regItem.RegionIndex];

                                // Trích xuất các điểm mép trái và mép phải của Region
                                var boundaryPoints = ExtractRegionBoundaryPoints(baseline, baselineRegion, alignment, is2D);
                                if (boundaryPoints == null || boundaryPoints.LeftPoints.Count < 2 || boundaryPoints.RightPoints.Count < 2)
                                {
                                    ed.WriteMessage($"\n  ⚠️ Bỏ qua Region '{regItem.RegionName}': Không đủ điểm mặt cắt.");
                                    continue;
                                }

                                if (mode == 2)
                                {
                                    // ── CHẾ ĐỘ 2: XUẤT 2 ĐƯỜNG MÉP NGOÀI (LEFT & RIGHT LINES) ──
                                    ObjectId leftId = CreatePolylineEntity(btr, tr, boundaryPoints.LeftPoints, is2D, false, layerName, colorIdx);
                                    ObjectId rightId = CreatePolylineEntity(btr, tr, boundaryPoints.RightPoints, is2D, false, layerName, colorIdx);

                                    if (leftId.IsValid) totalEntitiesCreated++;
                                    if (rightId.IsValid) totalEntitiesCreated++;

                                    ed.WriteMessage($"\n  ✅ Region '{regItem.RegionName}': Đã xuất 2 đường mép ({boundaryPoints.LeftPoints.Count} đỉnh mỗi bên).");
                                }
                                else
                                {
                                    // ── TẠO DANH SÁCH ĐIỂM CHU VI KHÉP KÍN CỦA REGION ──
                                    // Mép phải từ đầu đến cuối -> Mép trái từ cuối quay về đầu
                                    var perimeterPoints = new List<Point3d>();

                                    for (int i = 0; i < boundaryPoints.RightPoints.Count; i++)
                                    {
                                        perimeterPoints.Add(boundaryPoints.RightPoints[i]);
                                    }

                                    for (int i = boundaryPoints.LeftPoints.Count - 1; i >= 0; i--)
                                    {
                                        perimeterPoints.Add(boundaryPoints.LeftPoints[i]);
                                    }

                                    if (mode == 0)
                                    {
                                        // ── CHẾ ĐỘ 0: XUẤT TỪNG REGION BOUNDARY ──
                                        ObjectId polyId = CreatePolylineEntity(btr, tr, perimeterPoints, is2D, isClosed, layerName, colorIdx);
                                        if (polyId.IsValid)
                                        {
                                            totalEntitiesCreated++;

                                            double area = 0.0;
                                            var ent = tr.GetObject(polyId, OpenMode.ForRead) as CadEntity;
                                            if (ent is Polyline pl2d)
                                            {
                                                try { area = pl2d.Area; } catch { }
                                            }

                                            totalCalculatedArea += area;

                                            // Tạo Hatch nếu được chọn
                                            if (form.CreateHatch && is2D && isClosed)
                                            {
                                                ObjectId hatchId = CreateHatchForPolyline(btr, tr, polyId, form.HatchPattern, form.HatchScale, layerName, colorIdx);
                                                if (hatchId.IsValid) totalHatchCreated++;
                                            }

                                            // Tạo MText nhãn nếu được chọn
                                            if (form.CreateAnnotation && ent != null)
                                            {
                                                ObjectId textId = CreateAnnotationText(btr, tr, ent, regItem.RegionName, area, form.TextHeight, layerName, colorIdx);
                                                if (textId.IsValid) totalLabelsCreated++;
                                            }

                                            ed.WriteMessage($"\n  ✅ Region '{regItem.RegionName}': Đã xuất ranh giới ({perimeterPoints.Count} đỉnh, S = {area:N2} m²).");
                                        }
                                    }
                                    else if (mode == 1)
                                    {
                                        // ── CHẾ ĐỘ 1: THU THẬP ĐỂ HỢP NHẤT TOÀN TUYẾN ──
                                        Polyline tempPoly = Build2DPolyline(perimeterPoints, true, layerName, colorIdx);
                                        created2DPolylinesForUnion.Add(tempPoly);
                                    }
                                }
                            }
                        }

                        // ── XỬ LÝ HỢP NHẤT (MODE 1: OUTER BOUNDARY UNION) ──
                        if (mode == 1 && created2DPolylinesForUnion.Count > 0)
                        {
                            ed.WriteMessage($"\n🔄 Đang thực hiện hợp nhất (Boolean Union) {created2DPolylinesForUnion.Count} vùng Region...");

                            bool unionSuccess = false;
                            List<AcRegion> acRegions = new List<AcRegion>();

                            foreach (var pl in created2DPolylinesForUnion)
                            {
                                if (pl.NumberOfVertices < 3) continue;
                                try
                                {
                                    using var curves = new DBObjectCollection();
                                    curves.Add(pl);
                                    using var regions = AcRegion.CreateFromCurves(curves);
                                    bool tookFirst = false;
                                    foreach (DBObject obj in regions)
                                    {
                                        if (obj is AcRegion reg)
                                        {
                                            if (!tookFirst)
                                            {
                                                acRegions.Add(reg);
                                                tookFirst = true;
                                            }
                                            else
                                            {
                                                reg.Dispose();
                                            }
                                        }
                                        else
                                        {
                                            obj.Dispose();
                                        }
                                    }
                                }
                                catch { }
                            }

                            if (acRegions.Count > 0)
                            {
                                AcRegion unionReg = acRegions[0];
                                for (int i = 1; i < acRegions.Count; i++)
                                {
                                    try
                                    {
                                        unionReg.BooleanOperation(BooleanOperationType.BoolUnite, acRegions[i]);
                                    }
                                    catch
                                    {
                                        // Nếu không giao hoặc lỗi, tiếp tục
                                    }
                                }

                                List<CadEntity> outerEntities = ExtractPolylinesFromRegion(unionReg, layerName, colorIdx);
                                if (outerEntities.Count > 0)
                                {
                                    unionSuccess = true;
                                    double unionArea = 0.0;
                                    try { unionArea = unionReg.Area; } catch { }
                                    totalCalculatedArea = unionArea;

                                    Extents3d? combinedExtents = null;

                                    foreach (CadEntity expEnt in outerEntities)
                                    {
                                        expEnt.Layer = layerName;
                                        if (colorIdx == 256) expEnt.ColorIndex = 256;
                                        else expEnt.Color = CadColor.FromColorIndex(ColorMethod.ByAci, colorIdx);

                                        btr.AppendEntity(expEnt);
                                        tr.AddNewlyCreatedDBObject(expEnt, true);
                                        totalEntitiesCreated++;

                                        try
                                        {
                                            Extents3d entExt = expEnt.GeometricExtents;
                                            if (!combinedExtents.HasValue)
                                            {
                                                combinedExtents = entExt;
                                            }
                                            else
                                            {
                                                Extents3d merged = combinedExtents.Value;
                                                merged.AddExtents(entExt);
                                                combinedExtents = merged;
                                            }
                                        }
                                        catch { }

                                        // Tạo Hatch cho đối tượng hợp nhất nếu là Polyline kín
                                        if (form.CreateHatch && expEnt is Polyline expPl && expPl.Closed)
                                        {
                                            ObjectId hId = CreateHatchForPolyline(btr, tr, expEnt.ObjectId, form.HatchPattern, form.HatchScale, layerName, colorIdx);
                                            if (hId.IsValid) totalHatchCreated++;
                                        }
                                    }

                                    // Tạo nhãn tổng thể tại tâm Extents tổng hợp
                                    if (form.CreateAnnotation)
                                    {
                                        ObjectId textId = combinedExtents.HasValue
                                            ? CreateAnnotationTextAtPoint(btr, tr, combinedExtents.Value, "Corridor Boundary", unionArea, form.TextHeight, layerName, colorIdx)
                                            : CreateAnnotationText(btr, tr, outerEntities[0], "Corridor Boundary", unionArea, form.TextHeight, layerName, colorIdx);
                                        if (textId.IsValid) totalLabelsCreated++;
                                    }

                                    ed.WriteMessage($"\n  ✅ Hợp nhất thành công: Tạo được {outerEntities.Count} đối tượng đường bao ngoài (S = {unionArea:N2} m²).");
                                }

                                // Dọn dẹp Region tạm
                                foreach (var reg in acRegions)
                                {
                                    reg.Dispose();
                                }
                            }

                            // Fallback nếu Boolean Union không thành công (ví dụ Region bị hở)
                            if (!unionSuccess)
                            {
                                ed.WriteMessage("\n  ⚠️ Không hợp nhất được Region thành đường bao, tự động chuyển sang vẽ từng đường ranh riêng biệt.");
                                foreach (var pl in created2DPolylinesForUnion)
                                {
                                    btr.AppendEntity(pl);
                                    tr.AddNewlyCreatedDBObject(pl, true);
                                    totalEntitiesCreated++;

                                    if (form.CreateHatch && pl.Closed)
                                    {
                                        ObjectId hId = CreateHatchForPolyline(btr, tr, pl.ObjectId, form.HatchPattern, form.HatchScale, layerName, colorIdx);
                                        if (hId.IsValid) totalHatchCreated++;
                                    }
                                }
                            }
                            else
                            {
                                // Hợp nhất thành công thì giải phóng các polyline tạm
                                foreach (var pl in created2DPolylinesForUnion)
                                {
                                    pl.Dispose();
                                }
                            }
                        }

                        tr.Commit();

                        ed.WriteMessage("\n-------------------------------------------------------");
                        ed.WriteMessage($"\n🎉 HOÀN TẤT TRÍCH XUẤT:");
                        ed.WriteMessage($"\n  • Tổng số đối tượng ranh giới đã tạo: {totalEntitiesCreated}");
                        if (totalHatchCreated > 0) ed.WriteMessage($"\n  • Tổng số Hatch đã tạo:                {totalHatchCreated}");
                        if (totalLabelsCreated > 0) ed.WriteMessage($"\n  • Tổng số Nhãn MText đã tạo:           {totalLabelsCreated}");
                        if (totalCalculatedArea > 0) ed.WriteMessage($"\n  • Tổng diện tích ranh giới:            {totalCalculatedArea:N2} m²");
                        ed.WriteMessage("\n=======================================================\n");
                    }
                    catch (Autodesk.AutoCAD.Runtime.Exception aEx)
                    {
                        ed.WriteMessage($"\n❌ Lỗi AutoCAD: {aEx.Message}");
                        tr.Abort();
                    }
                    catch (Exception ex)
                    {
                        ed.WriteMessage($"\n❌ Lỗi hệ thống: {ex.Message}");
                        tr.Abort();
                    }
                }
            }
        }

        // ═══════════════════════════════════════════════════════════════
        //  HELPER: TRÍCH XUẤT ĐIỂM MÉP CỦA BASELINE REGION
        // ═══════════════════════════════════════════════════════════════
        public class ExtractedRegionBoundary
        {
            public List<Point3d> LeftPoints { get; set; } = new List<Point3d>();
            public List<Point3d> RightPoints { get; set; } = new List<Point3d>();
        }

        private static ExtractedRegionBoundary? ExtractRegionBoundaryPoints(
            Baseline baseline,
            BaselineRegion region,
            Alignment? alignment,
            bool is2D)
        {
            var appliedAssemblies = region.AppliedAssemblies;
            if (appliedAssemblies == null || appliedAssemblies.Count < 2) return null;

            int count = appliedAssemblies.Count;
            IReadOnlyList<double>? sortedStations = null;
            try { sortedStations = region.SortedStations(); } catch { }
            bool hasSortedStations = sortedStations != null && sortedStations.Count == count;

            double regionStart = 0.0;
            double regionEnd = 0.0;
            try { regionStart = region.StartStation; regionEnd = region.EndStation; } catch { }

            const double offsetTol = 1e-6;
            var result = new ExtractedRegionBoundary();

            for (int i = 0; i < count; i++)
            {
                var aa = appliedAssemblies[i];
                var subs = aa.GetAppliedSubassemblies();

                Point3d? minPt = null;
                Point3d? maxPt = null;
                double minOffset = double.MaxValue;
                double maxOffset = double.MinValue;

                bool hasFrame = false;
                bool frameTried = false;
                Point3d frameCenter = Point3d.Origin;
                Vector2d frameRightNormal = Vector2d.XAxis;

                foreach (AppliedSubassembly sub in subs)
                {
                    var pts = sub.Points;
                    if (pts == null || pts.Count == 0) continue;

                    foreach (CalculatedPoint cp in pts)
                    {
                        Point3d wPt = cp.XYZ;
                        double off = double.NaN;

                        try
                        {
                            // Điểm tọa độ tương đối với tim tuyến (X = Station, Y = Offset, Z = Elev)
                            Point3d bPt = cp.StationOffsetElevationToBaseline;
                            if (double.IsFinite(bPt.Y))
                            {
                                off = bPt.Y;
                            }
                        }
                        catch { }

                        if (!double.IsFinite(off) && alignment != null)
                        {
                            try
                            {
                                double st = 0.0;
                                double alOff = 0.0;
                                alignment.StationOffset(wPt.X, wPt.Y, ref st, ref alOff);
                                if (double.IsFinite(alOff)) off = alOff;
                            }
                            catch { }
                        }

                        if (!double.IsFinite(off))
                        {
                            if (!frameTried)
                            {
                                frameTried = true;
                                double st = hasSortedStations
                                    ? sortedStations![i]
                                    : (count > 1 ? regionStart + (regionEnd - regionStart) * i / (double)(count - 1) : regionStart);
                                hasFrame = TryGetBaselineRightFrame(baseline, st, out frameCenter, out frameRightNormal);
                            }

                            if (hasFrame)
                            {
                                off = (wPt.X - frameCenter.X) * frameRightNormal.X +
                                      (wPt.Y - frameCenter.Y) * frameRightNormal.Y;
                            }
                        }

                        if (!double.IsFinite(off))
                        {
                            try
                            {
                                double subOff = cp.StationOffsetElevationToSubassembly.Y;
                                if (double.IsFinite(subOff)) off = subOff;
                            }
                            catch { }
                        }

                        if (!double.IsFinite(off))
                        {
                            off = 0.0;
                        }

                        if (!minPt.HasValue ||
                            off < minOffset - offsetTol ||
                            (Math.Abs(off - minOffset) <= offsetTol && wPt.Z > minPt.Value.Z))
                        {
                            minOffset = off;
                            minPt = wPt;
                        }

                        if (!maxPt.HasValue ||
                            off > maxOffset + offsetTol ||
                            (Math.Abs(off - maxOffset) <= offsetTol && wPt.Z > maxPt.Value.Z))
                        {
                            maxOffset = off;
                            maxPt = wPt;
                        }
                    }
                }

                if (minPt.HasValue && maxPt.HasValue)
                {
                    // Lọc bớt các điểm trùng lặp liên tiếp sát nhau (< 1mm)
                    if (result.LeftPoints.Count == 0 || PointDistance(result.LeftPoints[result.LeftPoints.Count - 1], minPt.Value, is2D) > 0.001)
                    {
                        result.LeftPoints.Add(minPt.Value);
                    }

                    if (result.RightPoints.Count == 0 || PointDistance(result.RightPoints[result.RightPoints.Count - 1], maxPt.Value, is2D) > 0.001)
                    {
                        result.RightPoints.Add(maxPt.Value);
                    }
                }
            }

            return result;
        }

        private static double PointDistance(Point3d a, Point3d b, bool is2D)
        {
            if (is2D)
            {
                double dx = a.X - b.X;
                double dy = a.Y - b.Y;
                return Math.Sqrt(dx * dx + dy * dy);
            }
            return a.DistanceTo(b);
        }

        private static bool TryGetBaselineRightFrame(Baseline baseline, double station, out Point3d centerPt, out Vector2d rightNormal)
        {
            centerPt = Point3d.Origin;
            rightNormal = Vector2d.XAxis;

            try
            {
                double minSt = station;
                double maxSt = station;
                try
                {
                    minSt = baseline.StartStation;
                    maxSt = baseline.EndStation;
                }
                catch { }

                double stClamped = Math.Clamp(station, Math.Min(minSt, maxSt), Math.Max(minSt, maxSt));
                centerPt = baseline.StationOffsetElevationToXYZ(new Point3d(stClamped, 0.0, 0.0));

                const double delta = 0.05;
                double s0 = Math.Max(Math.Min(minSt, maxSt), stClamped - delta);
                double s1 = Math.Min(Math.Max(minSt, maxSt), stClamped + delta);
                if (s1 - s0 < 1e-4)
                {
                    return false;
                }

                Point3d p0 = baseline.StationOffsetElevationToXYZ(new Point3d(s0, 0.0, 0.0));
                Point3d p1 = baseline.StationOffsetElevationToXYZ(new Point3d(s1, 0.0, 0.0));

                double tx = p1.X - p0.X;
                double ty = p1.Y - p0.Y;
                double len = Math.Sqrt(tx * tx + ty * ty);
                if (len < 1e-6)
                {
                    return false;
                }

                // Vector pháp tuyến sang phải theo chiều tăng lý trình
                rightNormal = new Vector2d(ty / len, -tx / len);
                return true;
            }
            catch
            {
                return false;
            }
        }

        // ═══════════════════════════════════════════════════════════════
        //  HELPER: TẠO ĐỐI TƯỢNG POLYLINE (2D HOẶC 3D)
        // ═══════════════════════════════════════════════════════════════
        private static ObjectId CreatePolylineEntity(BlockTableRecord btr, Transaction tr, List<Point3d> points, bool is2D, bool isClosed, string layerName, short colorIdx)
        {
            if (points == null || points.Count < 2) return ObjectId.Null;

            CadEntity ent;

            if (is2D)
            {
                ent = Build2DPolyline(points, isClosed, layerName, colorIdx);
            }
            else
            {
                var ptCol = new Point3dCollection();
                foreach (var pt in points)
                {
                    ptCol.Add(pt);
                }

                var pl3d = new Polyline3d(Poly3dType.SimplePoly, ptCol, isClosed);
                pl3d.Layer = layerName;
                if (colorIdx == 256) pl3d.ColorIndex = 256;
                else pl3d.Color = CadColor.FromColorIndex(ColorMethod.ByAci, colorIdx);
                ent = pl3d;
            }

            ObjectId id = btr.AppendEntity(ent);
            tr.AddNewlyCreatedDBObject(ent, true);
            return id;
        }

        private static Polyline Build2DPolyline(List<Point3d> points, bool isClosed, string layerName, short colorIdx)
        {
            var cleanPts = new List<Point2d>(points.Count);
            foreach (var pt in points)
            {
                var p2 = new Point2d(pt.X, pt.Y);
                if (cleanPts.Count == 0 || cleanPts[cleanPts.Count - 1].GetDistanceTo(p2) > 1e-4)
                {
                    cleanPts.Add(p2);
                }
            }

            if (isClosed && cleanPts.Count > 2 && cleanPts[0].GetDistanceTo(cleanPts[cleanPts.Count - 1]) <= 1e-4)
            {
                cleanPts.RemoveAt(cleanPts.Count - 1);
            }

            var pl2d = new Polyline();
            for (int i = 0; i < cleanPts.Count; i++)
            {
                pl2d.AddVertexAt(i, cleanPts[i], 0, 0, 0);
            }
            pl2d.Closed = isClosed;
            pl2d.Layer = layerName;
            if (colorIdx == 256) pl2d.ColorIndex = 256;
            else pl2d.Color = CadColor.FromColorIndex(ColorMethod.ByAci, colorIdx);

            return pl2d;
        }

        private static List<CadEntity> ExtractPolylinesFromRegion(AcRegion region, string layerName, short colorIdx)
        {
            var results = new List<CadEntity>();
            using var exploded = new DBObjectCollection();
            try
            {
                region.Explode(exploded);
            }
            catch
            {
                return results;
            }

            var subRegions = new List<AcRegion>();
            var directEntities = new List<CadEntity>();

            foreach (DBObject obj in exploded)
            {
                if (obj is AcRegion subReg)
                {
                    subRegions.Add(subReg);
                }
                else if (obj is CadEntity ent)
                {
                    directEntities.Add(ent);
                }
                else
                {
                    obj.Dispose();
                }
            }

            if (subRegions.Count > 0)
            {
                foreach (var ent in directEntities)
                {
                    ent.Dispose();
                }

                foreach (var subReg in subRegions)
                {
                    using (subReg)
                    {
                        results.AddRange(ExtractPolylinesFromRegion(subReg, layerName, colorIdx));
                    }
                }
                return results;
            }

            if (directEntities.Count == 0)
            {
                return results;
            }

            if (directEntities.All(e => e is Line))
            {
                var lines = directEntities.Cast<Line>().ToList();
                var stitched = TryStitchLinesToClosedPolylines(lines, layerName, colorIdx);
                if (stitched.Count > 0)
                {
                    foreach (var ln in lines)
                    {
                        ln.Dispose();
                    }
                    results.AddRange(stitched);
                    return results;
                }
            }

            results.AddRange(directEntities);
            return results;
        }

        private static List<Polyline> TryStitchLinesToClosedPolylines(List<Line> lines, string layerName, short colorIdx)
        {
            var polylines = new List<Polyline>();
            if (lines.Count < 3) return polylines;

            const double tol = 1e-3;
            var used = new bool[lines.Count];

            for (int startIdx = 0; startIdx < lines.Count; startIdx++)
            {
                if (used[startIdx]) continue;
                used[startIdx] = true;

                var firstLine = lines[startIdx];
                var loopPts = new List<Point3d> { firstLine.StartPoint, firstLine.EndPoint };
                Point3d startPt = firstLine.StartPoint;
                Point3d curPt = firstLine.EndPoint;
                bool closed = false;

                while (true)
                {
                    if (loopPts.Count >= 3 && PointDistance(curPt, startPt, true) <= tol)
                    {
                        closed = true;
                        break;
                    }

                    int nextIdx = -1;
                    bool reverse = false;
                    double bestDist = tol;

                    for (int i = 0; i < lines.Count; i++)
                    {
                        if (used[i]) continue;
                        double dStart = PointDistance(curPt, lines[i].StartPoint, true);
                        if (dStart <= bestDist)
                        {
                            bestDist = dStart;
                            nextIdx = i;
                            reverse = false;
                        }
                        double dEnd = PointDistance(curPt, lines[i].EndPoint, true);
                        if (dEnd <= bestDist)
                        {
                            bestDist = dEnd;
                            nextIdx = i;
                            reverse = true;
                        }
                    }

                    if (nextIdx < 0) break;

                    used[nextIdx] = true;
                    Point3d nextPt = reverse ? lines[nextIdx].StartPoint : lines[nextIdx].EndPoint;
                    loopPts.Add(nextPt);
                    curPt = nextPt;
                }

                if (!closed || loopPts.Count < 4)
                {
                    foreach (var pl in polylines) pl.Dispose();
                    polylines.Clear();
                    return polylines;
                }

                var pl2d = Build2DPolyline(loopPts, true, layerName, colorIdx);
                if (pl2d.NumberOfVertices >= 3)
                {
                    polylines.Add(pl2d);
                }
                else
                {
                    pl2d.Dispose();
                }
            }

            return polylines;
        }

        // ═══════════════════════════════════════════════════════════════
        //  HELPER: TẠO HATCH CHO POLYLINE
        // ═══════════════════════════════════════════════════════════════
        private static ObjectId CreateHatchForPolyline(BlockTableRecord btr, Transaction tr, ObjectId polyId, string patternName, double scale, string layerName, short colorIdx)
        {
            ObjectId hatchId = ObjectId.Null;
            try
            {
                using (var hatch = new Hatch())
                {
                    hatch.SetDatabaseDefaults();
                    hatch.Layer = layerName;
                    if (colorIdx == 256) hatch.ColorIndex = 256;
                    else hatch.Color = CadColor.FromColorIndex(ColorMethod.ByAci, colorIdx);

                    hatch.SetHatchPattern(HatchPatternType.PreDefined, string.IsNullOrEmpty(patternName) ? "ANSI31" : patternName);
                    hatch.PatternScale = scale > 0 ? scale : 1.0;

                    hatchId = btr.AppendEntity(hatch);
                    tr.AddNewlyCreatedDBObject(hatch, true);

                    var loopIds = new ObjectIdCollection { polyId };
                    hatch.AppendLoop(HatchLoopTypes.Default, loopIds);
                    hatch.EvaluateHatch(true);

                    return hatchId;
                }
            }
            catch
            {
                if (!hatchId.IsNull && hatchId.IsValid && !hatchId.IsErased)
                {
                    try
                    {
                        var badHatch = tr.GetObject(hatchId, OpenMode.ForWrite, false);
                        badHatch?.Erase();
                    }
                    catch { }
                }
                return ObjectId.Null;
            }
        }

        // ═══════════════════════════════════════════════════════════════
        //  HELPER: TẠO NHÃN MTEXT THÔNG TIN REGION
        // ═══════════════════════════════════════════════════════════════
        private static ObjectId CreateAnnotationText(BlockTableRecord btr, Transaction tr, CadEntity boundaryEnt, string regionName, double area, double textHeight, string layerName, short colorIdx)
        {
            try
            {
                return CreateAnnotationTextAtPoint(btr, tr, boundaryEnt.GeometricExtents, regionName, area, textHeight, layerName, colorIdx);
            }
            catch
            {
                return ObjectId.Null;
            }
        }

        private static ObjectId CreateAnnotationTextAtPoint(BlockTableRecord btr, Transaction tr, Extents3d ext, string regionName, double area, double textHeight, string layerName, short colorIdx)
        {
            try
            {
                Point3d center = new Point3d(
                    (ext.MinPoint.X + ext.MaxPoint.X) / 2.0,
                    (ext.MinPoint.Y + ext.MaxPoint.Y) / 2.0,
                    0
                );

                using (var mtext = new MText())
                {
                    mtext.SetDatabaseDefaults();
                    mtext.Layer = layerName;
                    if (colorIdx == 256) mtext.ColorIndex = 256;
                    else mtext.Color = CadColor.FromColorIndex(ColorMethod.ByAci, colorIdx);

                    mtext.TextHeight = textHeight > 0 ? textHeight : 2.0;
                    mtext.Attachment = AttachmentPoint.MiddleCenter;
                    mtext.Location = center;

                    string content = $"{regionName}";
                    if (area > 0)
                    {
                        content += $"\\P\\C2;S = {area:N2} m²";
                    }
                    mtext.Contents = content;

                    ObjectId id = btr.AppendEntity(mtext);
                    tr.AddNewlyCreatedDBObject(mtext, true);
                    return id;
                }
            }
            catch
            {
                return ObjectId.Null;
            }
        }

        // ═══════════════════════════════════════════════════════════════
        //  HELPER: ĐẢM BẢO LAYER TỒN TẠI
        // ═══════════════════════════════════════════════════════════════
        public static void EnsureLayer(Database db, Transaction tr, string layerName, short colorIndex)
        {
            if (string.IsNullOrWhiteSpace(layerName)) layerName = "C-CORR-BOUNDARY";
            var lt = tr.GetObject(db.LayerTableId, OpenMode.ForRead) as LayerTable;
            if (lt != null && !lt.Has(layerName))
            {
                lt.UpgradeOpen();
                var ltr = new LayerTableRecord { Name = layerName };
                if (colorIndex > 0 && colorIndex <= 255)
                {
                    ltr.Color = CadColor.FromColorIndex(ColorMethod.ByAci, colorIndex);
                }
                lt.Add(ltr);
                tr.AddNewlyCreatedDBObject(ltr, true);
            }
        }
    }
}
