// (C) Copyright 2026 by T27
// Lệnh cắt / clip đối tượng 3D Solid, Body và Surface bằng Polyline / Region khép kín trên mặt bằng (Plan view)
//
using System;
using System.Collections.Generic;
using System.Windows.Forms;
using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Geometry;
using Autodesk.AutoCAD.Runtime;
using MyFirstProject.Acad_Tool;
using MyFirstProject.Shared.Cad;
using Application = Autodesk.AutoCAD.ApplicationServices.Application;
using AcDbSurface = Autodesk.AutoCAD.DatabaseServices.Surface;
using Body = Autodesk.AutoCAD.DatabaseServices.Body;
using Exception = System.Exception;
using Region = Autodesk.AutoCAD.DatabaseServices.Region;

[assembly: CommandClass(typeof(Civil3DCsharp.AT_Clip3dSolidCmd))]

namespace Civil3DCsharp
{
    /// <summary>
    /// Class chứa lệnh cắt 3D Solid theo Polyline / Region khép kín trên mặt bằng.
    /// Lệnh: AT_Clip_3d_Solid
    /// </summary>
    public partial class AT_Clip3dSolidCmd
    {
        private sealed class CutterInfo : IDisposable
        {
            public Solid3d Solid { get; }
            public Extents3d Extents { get; }

            public CutterInfo(Solid3d solid, Extents3d extents)
            {
                Solid = solid;
                Extents = extents;
            }

            public void Dispose()
            {
                if (!Solid.IsDisposed) Solid.Dispose();
            }
        }

        private sealed class ClipStatistics
        {
            public int BoundaryCount;
            public int SolidInputCount;
            public int BodyConvertedCount;
            public int SurfaceInputCount;
            public int CreatedSolidInside;
            public int CreatedSolidOutside;
            public int CreatedSurfaceInside;
            public int CreatedSurfaceOutside;
            public int ErasedOriginalSolid;
            public int ErasedOriginalBody;
            public int ErasedOriginalSurface;
            public int CompletelyInsideErased;
            public int UnaffectedCount;
            public int FailedCount;
            public readonly List<string> FailedHandles = new List<string>();
        }

        [CommandMethod("AT_Clip_3d_Solid")]
        public static void Clip3dSolid()
        {
            CommandGuard.Run("AT_Clip_3d_Solid", (doc, db, ed) =>
            {
                ed.WriteMessage("\n═══════════════════════════════════════════════════════════════");
                ed.WriteMessage("\n  AT_Clip_3d_Solid - CẮT 3D SOLID THEO POLYLINE KHÉP KÍN MẶT BẰNG");
                ed.WriteMessage("\n═══════════════════════════════════════════════════════════════\n");

                using (Clip3dSolidForm form = new Clip3dSolidForm())
                {
                    DialogResult dr = Application.ShowModalDialog(form);
                    if (dr != DialogResult.OK || !form.IsConfirmed)
                    {
                        ed.WriteMessage("\n[Hủy bỏ] Thao tác cắt 3D Solid đã được hủy.");
                        return;
                    }

                    ExecuteClipping(doc, form);
                }
            });
        }

        private static void ExecuteClipping(Document doc, Clip3dSolidForm form)
        {
            Database db = doc.Database;
            Editor ed = doc.Editor;

            ClassifyTargets(
                form.SelectedSolidIds,
                out List<ObjectId> solidIds,
                out List<ObjectId> bodyIds,
                out List<ObjectId> surfaceIds);

            if (solidIds.Count == 0 && bodyIds.Count == 0 && surfaceIds.Count == 0)
            {
                ed.WriteMessage("\n[Lỗi] Không có khối 3D Solid, Body hoặc Surface hợp lệ nào để cắt.");
                return;
            }

            var stats = new ClipStatistics
            {
                SolidInputCount = solidIds.Count,
                SurfaceInputCount = surfaceIds.Count
            };

            List<CutterInfo> cutters = new List<CutterInfo>();
            var fallbackBodyIds = new List<ObjectId>();

            try
            {
                cutters = BuildCutterSolids(db, ed, form, solidIds, bodyIds, surfaceIds);
                if (cutters.Count == 0 || cutters.Count != form.SelectedBoundaryIds.Count)
                {
                    ed.WriteMessage("\n[Lỗi] Không tạo được đầy đủ dao cắt cho các ranh giới đã chọn. Dữ liệu gốc được giữ nguyên.");
                    MessageBox.Show(
                        "Có ranh giới không tạo được dao cắt (Region).\nĐã hủy để giữ nguyên dữ liệu; kiểm tra thông báo trên Command Line.",
                        "Cảnh báo cắt 3D Solid",
                        MessageBoxButtons.OK,
                        MessageBoxIcon.Warning);
                    return;
                }
                stats.BoundaryCount = cutters.Count;

                using (DocumentLock docLock = doc.LockDocument())
                {
                    var unlockedLayers = new HashSet<ObjectId>();
                    try
                    {
                        using (Transaction tr = db.TransactionManager.StartTransaction())
                        {
                            var spaceCache = new Dictionary<ObjectId, BlockTableRecord>();
                            try
                            {
                                if (form.AssignLayer)
                                {
                                    if (form.ClipMode == ClipSolidMode.KeepInside || form.ClipMode == ClipSolidMode.SplitBoth)
                                        EnsureLayerExists(db, tr, form.LayerInside, 3);
                                    if (form.ClipMode == ClipSolidMode.KeepOutside || form.ClipMode == ClipSolidMode.SplitBoth)
                                        EnsureLayerExists(db, tr, form.LayerOutside, 1);
                                }

                                ProcessSolidIds(solidIds, cutters, form, tr, ed, spaceCache, unlockedLayers, stats);
                                ProcessSurfaceIds(surfaceIds, cutters, form, tr, ed, spaceCache, unlockedLayers, stats);
                                ProcessNativeBodies(bodyIds, cutters, form, tr, ed, spaceCache, unlockedLayers, fallbackBodyIds, stats);

                                tr.Commit();
                            }
                            catch (Exception ex)
                            {
                                tr.Abort();
                                ed.WriteMessage($"\n[Lỗi ngoại lệ khi cắt 3D Solid / Body]: {ex.Message}");
                                return;
                            }
                        }
                    }
                    finally
                    {
                        RelockLayers(db, unlockedLayers);
                    }
                }

                if (fallbackBodyIds.Count > 0)
                {
                    ProcessFallbackBodies(doc, fallbackBodyIds, cutters, form, stats);
                }

                PrintReport(ed, form, stats);
            }
            finally
            {
                foreach (CutterInfo c in cutters)
                    c.Dispose();
            }
        }

        private static void ClassifyTargets(
            List<ObjectId> selectedIds,
            out List<ObjectId> solidIds,
            out List<ObjectId> bodyIds,
            out List<ObjectId> surfaceIds)
        {
            solidIds = new List<ObjectId>();
            bodyIds = new List<ObjectId>();
            surfaceIds = new List<ObjectId>();

            RXClass solidClass = RXClass.GetClass(typeof(Solid3d));
            RXClass bodyClass = RXClass.GetClass(typeof(Body));
            RXClass surfClass = RXClass.GetClass(typeof(AcDbSurface));
            var seen = new HashSet<ObjectId>();

            foreach (ObjectId id in selectedIds)
            {
                if (id.IsNull || !id.IsValid || id.IsErased || !seen.Add(id)) continue;
                if (id.ObjectClass.IsDerivedFrom(solidClass)) solidIds.Add(id);
                else if (id.ObjectClass.IsDerivedFrom(bodyClass)) bodyIds.Add(id);
                else if (id.ObjectClass.IsDerivedFrom(surfClass)) surfaceIds.Add(id);
            }
        }

        private static List<CutterInfo> BuildCutterSolids(
            Database db,
            Editor ed,
            Clip3dSolidForm form,
            List<ObjectId> solidIds,
            List<ObjectId> bodyIds,
            List<ObjectId> surfaceIds)
        {
            var cutters = new List<CutterInfo>();

            using (Transaction tr = db.TransactionManager.StartOpenCloseTransaction())
            {
                double minZ = double.MaxValue;
                double maxZ = double.MinValue;

                UpdateMinMaxZForIds(tr, solidIds, ref minZ, ref maxZ);
                UpdateMinMaxZForIds(tr, bodyIds, ref minZ, ref maxZ);
                UpdateMinMaxZForIds(tr, surfaceIds, ref minZ, ref maxZ);

                if (minZ >= maxZ || double.IsInfinity(minZ) || double.IsInfinity(maxZ))
                {
                    minZ = -100.0;
                    maxZ = 100.0;
                }

                double buffer = form.BufferHeight > 0.001 ? form.BufferHeight : 1.0;
                double targetMinZ = minZ - buffer;
                double targetMaxZ = maxZ + buffer;
                double extrusionHeight = Math.Max(0.1, targetMaxZ - targetMinZ);

                foreach (ObjectId bId in form.SelectedBoundaryIds)
                {
                    if (bId.IsNull || !bId.IsValid || bId.IsErased) continue;
                    Entity boundaryEnt = tr.GetObject(bId, OpenMode.ForRead) as Entity;
                    if (boundaryEnt == null) continue;

                    using (Region region = CreateRegionFromEntity(boundaryEnt, tr, ed))
                    {
                        if (region == null) continue;

                        Solid3d cutter = new Solid3d();
                        bool added = false;
                        try
                        {
                            cutter.RecordHistory = false;

                            // Tịnh tiến Region về gốc tọa độ trước khi Extrude để tránh lỗi sai số tọa độ lớn (VN-2000)
                            Vector3d shiftToOrigin = GetOriginShift2d(region);
                            if (shiftToOrigin.Length > 1e-6)
                                region.TransformBy(Matrix3d.Displacement(shiftToOrigin));

                            cutter.Extrude(region, extrusionHeight, 0.0);

                            if (shiftToOrigin.Length > 1e-6)
                                cutter.TransformBy(Matrix3d.Displacement(-shiftToOrigin));

                            Extents3d rawExt = cutter.GeometricExtents;
                            double zShift = targetMinZ - rawExt.MinPoint.Z;
                            if (Math.Abs(zShift) > 1e-7)
                            {
                                cutter.TransformBy(Matrix3d.Displacement(new Vector3d(0, 0, zShift)));
                            }
                            cutters.Add(new CutterInfo(cutter, cutter.GeometricExtents));
                            added = true;
                        }
                        catch (Exception ex)
                        {
                            ed.WriteMessage($"\n[Lỗi khi tạo khối đùn dao cắt]: {ex.Message}");
                        }
                        finally
                        {
                            if (!added && !cutter.IsDisposed) cutter.Dispose();
                        }
                    }
                }

                tr.Commit();
            }

            return cutters;
        }

        private static void UpdateMinMaxZForIds(Transaction tr, List<ObjectId> ids, ref double minZ, ref double maxZ)
        {
            foreach (ObjectId id in ids)
            {
                if (id.IsNull || !id.IsValid || id.IsErased) continue;
                Entity ent = tr.GetObject(id, OpenMode.ForRead) as Entity;
                if (ent != null && !ent.IsErased)
                {
                    UpdateMinMaxZ(ent, ref minZ, ref maxZ);
                }
            }
        }

        #region Report
        private static void PrintReport(Editor ed, Clip3dSolidForm form, ClipStatistics stats)
        {
            ed.WriteMessage("\n=======================================================");
            ed.WriteMessage("\n🎉 HOÀN THÀNH CẮT / CLIP 3D SOLID & BODY THEO POLYLINE MẶT BẰNG!");
            ed.WriteMessage($"\n  • Số đường ranh giới áp dụng:               {stats.BoundaryCount}");
            ed.WriteMessage($"\n  • Tổng 3D Solid đầu vào:                   {stats.SolidInputCount}");
            if (stats.BodyConvertedCount > 0)
                ed.WriteMessage($"\n  • Số Body đã chuyển đổi & xử lý:           {stats.BodyConvertedCount}");
            if (stats.SurfaceInputCount > 0)
                ed.WriteMessage($"\n  • Tổng Surface đầu vào:                    {stats.SurfaceInputCount}");

            int totalInside = stats.CreatedSolidInside + stats.CreatedSurfaceInside;
            int totalOutside = stats.CreatedSolidOutside + stats.CreatedSurfaceOutside;
            if (totalInside > 0)
                ed.WriteMessage($"\n  • Số phần tạo ra bên trong:                {totalInside} ({stats.CreatedSolidInside} Solid, {stats.CreatedSurfaceInside} Surface)" + (form.AssignLayer ? $" (Layer: {form.LayerInside})" : ""));
            if (totalOutside > 0)
                ed.WriteMessage($"\n  • Số phần cắt còn lại bên ngoài:           {totalOutside} ({stats.CreatedSolidOutside} Solid, {stats.CreatedSurfaceOutside} Surface)" + (form.AssignLayer ? $" (Layer: {form.LayerOutside})" : ""));

            int totalErased = stats.ErasedOriginalSolid + stats.ErasedOriginalBody + stats.ErasedOriginalSurface;
            if (totalErased > 0)
                ed.WriteMessage($"\n  • Tổng đối tượng gốc đã xóa:               {totalErased} ({stats.ErasedOriginalSolid} Solid, {stats.ErasedOriginalBody} Body, {stats.ErasedOriginalSurface} Surface)");
            if (stats.CompletelyInsideErased > 0)
                ed.WriteMessage($"\n  • Đối tượng nằm trọn bên trong đã xóa:     {stats.CompletelyInsideErased}");
            if (stats.UnaffectedCount > 0)
                ed.WriteMessage($"\n  • Đối tượng không giao cắt (giữ nguyên):   {stats.UnaffectedCount}");
            if (stats.FailedCount > 0)
            {
                ed.WriteMessage($"\n  • Số đối tượng lỗi (đã giữ nguyên nguồn): {stats.FailedCount}");
                if (stats.FailedHandles.Count > 0)
                {
                    int showCount = Math.Min(20, stats.FailedHandles.Count);
                    string handlesPreview = string.Join(", ", stats.FailedHandles.GetRange(0, showCount));
                    string moreSuffix = stats.FailedHandles.Count > showCount
                        ? $" ... (+{stats.FailedHandles.Count - showCount} nữa)"
                        : "";
                    ed.WriteMessage($"\n    Handle lỗi: {handlesPreview}{moreSuffix}");
                }
            }
            ed.WriteMessage("\n=======================================================\n");
        }
        #endregion
    }
}
