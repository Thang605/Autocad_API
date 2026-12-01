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
    public class AT_Clip3dSolidCmd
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

        #region Process Targets (Solid, Surface, Body)
        private static void ProcessSolidIds(
            List<ObjectId> solidIds,
            List<CutterInfo> cutters,
            Clip3dSolidForm form,
            Transaction tr,
            Editor ed,
            Dictionary<ObjectId, BlockTableRecord> spaceCache,
            HashSet<ObjectId> unlockedLayers,
            ClipStatistics stats)
        {
            foreach (ObjectId solidId in solidIds)
            {
                Solid3d origSolid = tr.GetObject(solidId, OpenMode.ForRead) as Solid3d;
                if (origSolid == null || origSolid.IsErased) continue;
                if (origSolid.IsNull)
                {
                    stats.FailedCount++;
                    stats.FailedHandles.Add(origSolid.Handle.ToString());
                    continue;
                }

                List<CutterInfo> activeCutters = GetIntersectingCutters(origSolid, cutters);
                if (activeCutters.Count == 0)
                {
                    stats.UnaffectedCount++;
                    continue;
                }

                BlockTableRecord space = GetSpace(tr, origSolid.BlockId, spaceCache);
                var createdEntities = new List<Entity>();
                int prevSolidIn = stats.CreatedSolidInside;
                int prevSolidOut = stats.CreatedSolidOutside;
                int prevUnaffected = stats.UnaffectedCount;
                bool shouldErase = false;
                bool isCompletelyInside = false;
                bool hadFailure = false;

                try
                {
                    ClipSolidEntity(
                        origSolid, origSolid, activeCutters, form, space, tr, ed, stats,
                        out shouldErase, out isCompletelyInside, out hadFailure, createdEntities);
                }
                catch (Exception ex)
                {
                    hadFailure = true;
                    ed.WriteMessage($"\n[Cảnh báo cắt Solid H={origSolid.Handle}]: {ex.Message}");
                }

                if (hadFailure)
                {
                    RollbackCreatedEntities(createdEntities);
                    stats.CreatedSolidInside = prevSolidIn;
                    stats.CreatedSolidOutside = prevSolidOut;
                    stats.UnaffectedCount = prevUnaffected;
                    stats.FailedCount++;
                    stats.FailedHandles.Add(origSolid.Handle.ToString());
                    ed.WriteMessage($"\n[Giữ nguyên nguồn] Solid H={origSolid.Handle} gặp lỗi khi cắt; đã hoàn tác kết quả dở dang và giữ nguyên đối tượng gốc.");
                    continue;
                }

                if (shouldErase && form.DeleteOriginal)
                {
                    EraseOriginalEntity(origSolid, tr, unlockedLayers);
                    stats.ErasedOriginalSolid++;
                    if (isCompletelyInside) stats.CompletelyInsideErased++;
                }
            }
        }

        private static void ProcessSurfaceIds(
            List<ObjectId> surfaceIds,
            List<CutterInfo> cutters,
            Clip3dSolidForm form,
            Transaction tr,
            Editor ed,
            Dictionary<ObjectId, BlockTableRecord> spaceCache,
            HashSet<ObjectId> unlockedLayers,
            ClipStatistics stats)
        {
            foreach (ObjectId surfId in surfaceIds)
            {
                AcDbSurface origSurf = tr.GetObject(surfId, OpenMode.ForRead) as AcDbSurface;
                if (origSurf == null || origSurf.IsErased) continue;

                List<CutterInfo> activeCutters = GetIntersectingCutters(origSurf, cutters);
                if (activeCutters.Count == 0)
                {
                    stats.UnaffectedCount++;
                    continue;
                }

                BlockTableRecord space = GetSpace(tr, origSurf.BlockId, spaceCache);
                var createdEntities = new List<Entity>();
                int prevSurfIn = stats.CreatedSurfaceInside;
                int prevSurfOut = stats.CreatedSurfaceOutside;
                int prevUnaffected = stats.UnaffectedCount;
                bool shouldErase = false;
                bool isCompletelyInside = false;
                bool hadFailure = false;

                try
                {
                    ClipSurfaceEntity(
                        origSurf, origSurf, activeCutters, form, space, tr, ed, stats,
                        out shouldErase, out isCompletelyInside, out hadFailure, createdEntities);
                }
                catch (Exception ex)
                {
                    hadFailure = true;
                    ed.WriteMessage($"\n[Cảnh báo cắt Surface H={origSurf.Handle}]: {ex.Message}");
                }

                if (hadFailure)
                {
                    RollbackCreatedEntities(createdEntities);
                    stats.CreatedSurfaceInside = prevSurfIn;
                    stats.CreatedSurfaceOutside = prevSurfOut;
                    stats.UnaffectedCount = prevUnaffected;
                    stats.FailedCount++;
                    stats.FailedHandles.Add(origSurf.Handle.ToString());
                    ed.WriteMessage($"\n[Giữ nguyên nguồn] Surface H={origSurf.Handle} gặp lỗi khi cắt; đã hoàn tác kết quả dở dang và giữ nguyên đối tượng gốc.");
                    continue;
                }

                if (shouldErase && form.DeleteOriginal)
                {
                    EraseOriginalEntity(origSurf, tr, unlockedLayers);
                    stats.ErasedOriginalSurface++;
                    if (isCompletelyInside) stats.CompletelyInsideErased++;
                }
            }
        }

        private static void ProcessNativeBodies(
            List<ObjectId> bodyIds,
            List<CutterInfo> cutters,
            Clip3dSolidForm form,
            Transaction tr,
            Editor ed,
            Dictionary<ObjectId, BlockTableRecord> spaceCache,
            HashSet<ObjectId> unlockedLayers,
            List<ObjectId> fallbackBodyIds,
            ClipStatistics stats)
        {
            foreach (ObjectId bodyId in bodyIds)
            {
                Body origBody = tr.GetObject(bodyId, OpenMode.ForRead) as Body;
                if (origBody == null || origBody.IsErased) continue;

                List<CutterInfo> activeCutters = GetIntersectingCutters(origBody, cutters);
                if (activeCutters.Count == 0)
                {
                    stats.UnaffectedCount++;
                    continue;
                }

                BlockTableRecord space = GetSpace(tr, origBody.BlockId, spaceCache);
                var createdEntities = new List<Entity>();
                int prevSolidIn = stats.CreatedSolidInside;
                int prevSolidOut = stats.CreatedSolidOutside;
                int prevSurfIn = stats.CreatedSurfaceInside;
                int prevSurfOut = stats.CreatedSurfaceOutside;
                int prevUnaffected = stats.UnaffectedCount;
                bool converted = false;
                bool shouldErase = false;
                bool isCompletelyInside = false;
                bool hadFailure = false;

                using (Solid3d convertedSolid = new Solid3d())
                {
                    try
                    {
                        convertedSolid.CreateFrom(origBody);
                        converted = true;
                    }
                    catch { }

                    if (converted)
                    {
                        stats.BodyConvertedCount++;
                        try
                        {
                            ClipSolidEntity(
                                convertedSolid, origBody, activeCutters, form, space, tr, ed, stats,
                                out shouldErase, out isCompletelyInside, out hadFailure, createdEntities);
                        }
                        catch (Exception ex)
                        {
                            hadFailure = true;
                            ed.WriteMessage($"\n[Cảnh báo cắt Body->Solid H={origBody.Handle}]: {ex.Message}");
                        }
                    }
                }

                if (!converted)
                {
                    AcDbSurface convertedSurf = null;
                    try
                    {
                        try
                        {
                            convertedSurf = AcDbSurface.CreateFrom(origBody);
                            converted = convertedSurf != null;
                        }
                        catch { }

                        if (converted)
                        {
                            stats.BodyConvertedCount++;
                            try
                            {
                                ClipSurfaceEntity(
                                    convertedSurf, origBody, activeCutters, form, space, tr, ed, stats,
                                    out shouldErase, out isCompletelyInside, out hadFailure, createdEntities);
                            }
                            catch (Exception ex)
                            {
                                hadFailure = true;
                                ed.WriteMessage($"\n[Cảnh báo cắt Body->Surface H={origBody.Handle}]: {ex.Message}");
                            }
                        }
                    }
                    finally
                    {
                        if (convertedSurf != null && !convertedSurf.IsDisposed)
                            convertedSurf.Dispose();
                    }
                }

                if (!converted)
                {
                    fallbackBodyIds.Add(bodyId);
                    continue;
                }

                if (hadFailure)
                {
                    RollbackCreatedEntities(createdEntities);
                    stats.CreatedSolidInside = prevSolidIn;
                    stats.CreatedSolidOutside = prevSolidOut;
                    stats.CreatedSurfaceInside = prevSurfIn;
                    stats.CreatedSurfaceOutside = prevSurfOut;
                    stats.UnaffectedCount = prevUnaffected;
                    stats.FailedCount++;
                    stats.FailedHandles.Add(origBody.Handle.ToString());
                    ed.WriteMessage($"\n[Giữ nguyên nguồn] Body H={origBody.Handle} gặp lỗi khi cắt; đã hoàn tác kết quả dở dang và giữ nguyên đối tượng gốc.");
                    continue;
                }

                if (shouldErase && form.DeleteOriginal)
                {
                    EraseOriginalEntity(origBody, tr, unlockedLayers);
                    stats.ErasedOriginalBody++;
                    if (isCompletelyInside) stats.CompletelyInsideErased++;
                }
            }
        }

        private static void ProcessFallbackBodies(
            Document doc,
            List<ObjectId> fallbackBodyIds,
            List<CutterInfo> cutters,
            Clip3dSolidForm form,
            ClipStatistics stats)
        {
            Database db = doc.Database;
            Editor ed = doc.Editor;
            RXClass solidClass = RXClass.GetClass(typeof(Solid3d));
            RXClass surfClass = RXClass.GetClass(typeof(AcDbSurface));

            ed.WriteMessage($"\n[Chuyển đổi Body nâng cao]: Đang xử lý {fallbackBodyIds.Count} Body bằng CONVTOSURFACE...");

            foreach (ObjectId origBodyId in fallbackBodyIds)
            {
                if (origBodyId.IsNull || !origBodyId.IsValid || origBodyId.IsErased) continue;

                ObjectId cloneId = ObjectId.Null;
                var unlockedLayers = new HashSet<ObjectId>();

                using (DocumentLock docLock = doc.LockDocument())
                using (Transaction trClone = db.TransactionManager.StartTransaction())
                {
                    Body origBody = trClone.GetObject(origBodyId, OpenMode.ForRead) as Body;
                    if (origBody != null && !origBody.IsErased)
                    {
                        UnlockLayerIfLocked(trClone, origBody.LayerId, unlockedLayers);
                        BlockTableRecord space = (BlockTableRecord)trClone.GetObject(origBody.BlockId, OpenMode.ForWrite);
                        Body clone = (Body)origBody.Clone();
                        cloneId = space.AppendEntity(clone);
                        trClone.AddNewlyCreatedDBObject(clone, true);
                    }
                    trClone.Commit();
                }

                if (cloneId.IsNull)
                {
                    using (DocumentLock relockLock = doc.LockDocument())
                        RelockLayers(db, unlockedLayers);
                    continue;
                }

                var newAppendedIds = new List<ObjectId>();
                void OnAppended(object sender, ObjectEventArgs args)
                {
                    if (args.DBObject is AcDbSurface || args.DBObject is Solid3d)
                        newAppendedIds.Add(args.DBObject.ObjectId);
                }

                db.ObjectAppended += OnAppended;
                try
                {
                    SelectionSet ss = SelectionSet.FromObjectIds(new[] { cloneId });
                    ed.Command("._CONVTOSURFACE", ss, "");
                }
                catch (Exception ex)
                {
                    ed.WriteMessage($"\n[Cảnh báo khi chạy CONVTOSURFACE]: {ex.Message}");
                }
                finally
                {
                    db.ObjectAppended -= OnAppended;
                }

                using (DocumentLock docLock = doc.LockDocument())
                {
                    try
                    {
                        using (Transaction trClip = db.TransactionManager.StartTransaction())
                        {
                            var spaceCache = new Dictionary<ObjectId, BlockTableRecord>();

                            if (cloneId.IsValid && !cloneId.IsErased)
                            {
                                DBObject cloneObj = trClip.GetObject(cloneId, OpenMode.ForWrite);
                                if (cloneObj != null && !cloneObj.IsErased) cloneObj.Erase(true);
                            }

                            Body origBody = trClip.GetObject(origBodyId, OpenMode.ForRead) as Body;
                            if (origBody == null || origBody.IsErased || newAppendedIds.Count == 0)
                            {
                                stats.FailedCount++;
                                ed.WriteMessage("\n[Cảnh báo]: Không chuyển đổi được Body, giữ nguyên đối tượng gốc.");
                                EraseIds(trClip, newAppendedIds);
                                trClip.Commit();
                                continue;
                            }

                            List<CutterInfo> activeCutters = GetIntersectingCutters(origBody, cutters);
                            BlockTableRecord space = GetSpace(trClip, origBody.BlockId, spaceCache);
                            var createdEntities = new List<Entity>();
                            int prevSolidIn = stats.CreatedSolidInside;
                            int prevSolidOut = stats.CreatedSolidOutside;
                            int prevSurfIn = stats.CreatedSurfaceInside;
                            int prevSurfOut = stats.CreatedSurfaceOutside;
                            int prevUnaffected = stats.UnaffectedCount;
                            bool anyShouldErase = false;
                            bool anyCompletelyInside = false;
                            bool hadFailure = false;
                            bool convertedValid = false;

                            foreach (ObjectId newId in newAppendedIds)
                            {
                                if (newId.IsNull || !newId.IsValid || newId.IsErased) continue;

                                if (newId.ObjectClass.IsDerivedFrom(solidClass))
                                {
                                    Solid3d tempSolid = trClip.GetObject(newId, OpenMode.ForWrite) as Solid3d;
                                    if (tempSolid != null && !tempSolid.IsErased)
                                    {
                                        convertedValid = true;
                                        try
                                        {
                                            ClipSolidEntity(
                                                tempSolid, origBody, activeCutters, form, space, trClip, ed, stats,
                                                out bool erasePiece, out bool insidePiece, out bool failPiece, createdEntities);
                                            anyShouldErase |= erasePiece;
                                            anyCompletelyInside |= insidePiece;
                                            hadFailure |= failPiece;
                                        }
                                        catch (Exception ex)
                                        {
                                            hadFailure = true;
                                            ed.WriteMessage($"\n[Cảnh báo cắt Body fallback H={origBody.Handle}]: {ex.Message}");
                                        }
                                        tempSolid.Erase(true);
                                    }
                                }
                                else if (newId.ObjectClass.IsDerivedFrom(surfClass))
                                {
                                    AcDbSurface tempSurf = trClip.GetObject(newId, OpenMode.ForWrite) as AcDbSurface;
                                    if (tempSurf != null && !tempSurf.IsErased)
                                    {
                                        convertedValid = true;
                                        try
                                        {
                                            ClipSurfaceEntity(
                                                tempSurf, origBody, activeCutters, form, space, trClip, ed, stats,
                                                out bool erasePiece, out bool insidePiece, out bool failPiece, createdEntities);
                                            anyShouldErase |= erasePiece;
                                            anyCompletelyInside |= insidePiece;
                                            hadFailure |= failPiece;
                                        }
                                        catch (Exception ex)
                                        {
                                            hadFailure = true;
                                            ed.WriteMessage($"\n[Cảnh báo cắt Body fallback H={origBody.Handle}]: {ex.Message}");
                                        }
                                        tempSurf.Erase(true);
                                    }
                                }
                            }

                            if (convertedValid) stats.BodyConvertedCount++;
                            if (hadFailure)
                            {
                                RollbackCreatedEntities(createdEntities);
                                stats.CreatedSolidInside = prevSolidIn;
                                stats.CreatedSolidOutside = prevSolidOut;
                                stats.CreatedSurfaceInside = prevSurfIn;
                                stats.CreatedSurfaceOutside = prevSurfOut;
                                stats.UnaffectedCount = prevUnaffected;
                                stats.FailedCount++;
                                stats.FailedHandles.Add(origBody.Handle.ToString());
                                ed.WriteMessage($"\n[Giữ nguyên nguồn] Body H={origBody.Handle} gặp lỗi khi cắt; đã hoàn tác kết quả dở dang và giữ nguyên đối tượng gốc.");
                                trClip.Commit();
                                continue;
                            }

                            if (anyShouldErase && form.DeleteOriginal)
                            {
                                EraseOriginalEntity(origBody, trClip, unlockedLayers);
                                stats.ErasedOriginalBody++;
                                if (anyCompletelyInside) stats.CompletelyInsideErased++;
                            }

                            trClip.Commit();
                        }
                    }
                    finally
                    {
                        RelockLayers(db, unlockedLayers);
                    }
                }
            }
        }
        #endregion

        #region Core Boolean Clipping (In-Memory Safe)
        private static void ClipSolidEntity(
            Solid3d solidToClip,
            Entity propertySource,
            List<CutterInfo> activeCutters,
            Clip3dSolidForm form,
            BlockTableRecord space,
            Transaction tr,
            Editor ed,
            ClipStatistics stats,
            out bool shouldEraseOriginal,
            out bool isCompletelyInside,
            out bool hadFailure,
            List<Entity> createdEntities = null)
        {
            shouldEraseOriginal = false;
            isCompletelyInside = false;
            hadFailure = false;

            if (form.ClipMode == ClipSolidMode.KeepInside)
            {
                int created = ClipSolidInside(solidToClip, propertySource, activeCutters, form, space, tr, ed, ref hadFailure, createdEntities);
                stats.CreatedSolidInside += created;
                if (created > 0) shouldEraseOriginal = true;
                else if (!hadFailure) stats.UnaffectedCount++;
                return;
            }

            if (form.ClipMode == ClipSolidMode.KeepOutside)
            {
                ClipSolidOutside(
                    solidToClip, propertySource, activeCutters, form, space, tr, ed, stats,
                    out shouldEraseOriginal, out isCompletelyInside, ref hadFailure, createdEntities);
                return;
            }

            // SplitBoth: chạy Inside trước; chỉ khi có phần giao bên trong mới tạo Outside và xóa gốc
            int createdInside = ClipSolidInside(solidToClip, propertySource, activeCutters, form, space, tr, ed, ref hadFailure, createdEntities);
            if (hadFailure) return;
            if (createdInside == 0)
            {
                stats.UnaffectedCount++;
                return;
            }

            stats.CreatedSolidInside += createdInside;
            shouldEraseOriginal = true;
            CreateSolidOutsideRemainder(solidToClip, propertySource, activeCutters, form, space, tr, ed, stats, ref hadFailure, createdEntities);
        }

        private static int ClipSolidInside(
            Solid3d solidToClip,
            Entity propertySource,
            List<CutterInfo> activeCutters,
            Clip3dSolidForm form,
            BlockTableRecord space,
            Transaction tr,
            Editor ed,
            ref bool hadFailure,
            List<Entity> createdEntities = null)
        {
            int created = 0;

            foreach (CutterInfo cutter in activeCutters)
            {
                Solid3d insideClone = (Solid3d)solidToClip.Clone();
                insideClone.RecordHistory = false;
                bool appended = false;

                try
                {
                    if (!ExecuteBooleanSafe(ref insideClone, cutter.Solid, BooleanOperationType.BoolIntersect, space, tr, out string boolErr))
                    {
                        hadFailure = true;
                        ed.WriteMessage($"\n[Cảnh báo Intersect Solid]: {boolErr}");
                        continue;
                    }

                    if (IsValidSolid(insideClone))
                    {
                        AppendResultEntity(insideClone, propertySource, form.AssignLayer, form.LayerInside, space, tr, createdEntities);
                        appended = true;
                        created++;
                    }
                }
                catch (Exception ex)
                {
                    hadFailure = true;
                    ed.WriteMessage($"\n[Cảnh báo Intersect Solid]: {ex.Message}");
                }
                finally
                {
                    if (!appended) DisposeOrEraseSolid(insideClone);
                }
            }

            return created;
        }

        private static void ClipSolidOutside(
            Solid3d solidToClip,
            Entity propertySource,
            List<CutterInfo> activeCutters,
            Clip3dSolidForm form,
            BlockTableRecord space,
            Transaction tr,
            Editor ed,
            ClipStatistics stats,
            out bool shouldEraseOriginal,
            out bool isCompletelyInside,
            ref bool hadFailure,
            List<Entity> createdEntities = null)
        {
            shouldEraseOriginal = false;
            isCompletelyInside = false;

            double origVolume = GetSolidVolume(solidToClip);
            Solid3d outsideClone = (Solid3d)solidToClip.Clone();
            outsideClone.RecordHistory = false;
            bool appended = false;

            try
            {
                SubtractCuttersFromSolid(ref outsideClone, activeCutters, space, tr, ed, ref hadFailure);
                if (hadFailure) return;

                if (IsValidSolid(outsideClone))
                {
                    double remainingVol = GetSolidVolume(outsideClone);
                    double tolSame = Math.Max(1e-5, origVolume * 1e-7);

                    if (origVolume > 1e-6 && remainingVol <= 1e-6)
                    {
                        isCompletelyInside = true;
                        shouldEraseOriginal = true;
                    }
                    else if (origVolume > 1e-6 && Math.Abs(remainingVol - origVolume) <= tolSame)
                    {
                        stats.UnaffectedCount++;
                    }
                    else
                    {
                        AppendResultEntity(outsideClone, propertySource, form.AssignLayer, form.LayerOutside, space, tr, createdEntities);
                        appended = true;
                        stats.CreatedSolidOutside++;
                        shouldEraseOriginal = true;
                    }
                }
                else
                {
                    // Only a successful subtraction with an empty ACIS body proves removal.
                    isCompletelyInside = !hadFailure && outsideClone.IsNull;
                    if (isCompletelyInside) shouldEraseOriginal = true;
                    else if (!hadFailure) stats.UnaffectedCount++;
                }
            }
            finally
            {
                if (!appended) DisposeOrEraseSolid(outsideClone);
            }
        }

        private static void CreateSolidOutsideRemainder(
            Solid3d solidToClip,
            Entity propertySource,
            List<CutterInfo> activeCutters,
            Clip3dSolidForm form,
            BlockTableRecord space,
            Transaction tr,
            Editor ed,
            ClipStatistics stats,
            ref bool hadFailure,
            List<Entity> createdEntities = null)
        {
            Solid3d outsideClone = (Solid3d)solidToClip.Clone();
            outsideClone.RecordHistory = false;
            bool appended = false;

            try
            {
                SubtractCuttersFromSolid(ref outsideClone, activeCutters, space, tr, ed, ref hadFailure);
                if (hadFailure) return;

                if (IsValidSolid(outsideClone))
                {
                    AppendResultEntity(outsideClone, propertySource, form.AssignLayer, form.LayerOutside, space, tr, createdEntities);
                    appended = true;
                    stats.CreatedSolidOutside++;
                }
            }
            finally
            {
                if (!appended) DisposeOrEraseSolid(outsideClone);
            }
        }

        private static void SubtractCuttersFromSolid(
            ref Solid3d targetSolid,
            List<CutterInfo> activeCutters,
            BlockTableRecord space,
            Transaction tr,
            Editor ed,
            ref bool hadFailure)
        {
            foreach (CutterInfo cutter in activeCutters)
            {
                if (!IsValidSolid(targetSolid)) break;

                try
                {
                    if (!ExecuteBooleanSafe(ref targetSolid, cutter.Solid, BooleanOperationType.BoolSubtract, space, tr, out string boolErr))
                    {
                        hadFailure = true;
                        ed.WriteMessage($"\n[Cảnh báo Subtract Solid]: {boolErr}");
                    }
                }
                catch (Exception ex)
                {
                    hadFailure = true;
                    ed.WriteMessage($"\n[Cảnh báo Subtract Solid]: {ex.Message}");
                }
            }
        }

        private static bool ExecuteBooleanSafe(
            ref Solid3d target,
            Solid3d baseTool,
            BooleanOperationType op,
            BlockTableRecord space,
            Transaction tr,
            out string errorMsg)
        {
            errorMsg = string.Empty;
            Vector3d shiftToOrigin = GetOriginShift3d(target, baseTool);
            Matrix3d dispToOrigin = Matrix3d.Displacement(shiftToOrigin);
            Matrix3d dispToWorld = Matrix3d.Displacement(-shiftToOrigin);

            Solid3d backup = (Solid3d)target.Clone();
            backup.RecordHistory = false;

            try
            {
                // Tầng 1: In-memory tại gốc tọa độ (0, 0, 0)
                Solid3d toolInMem = (Solid3d)baseTool.Clone();
                toolInMem.RecordHistory = false;
                try
                {
                    if (shiftToOrigin.Length > 1e-6)
                    {
                        target.TransformBy(dispToOrigin);
                        toolInMem.TransformBy(dispToOrigin);
                    }

                    target.BooleanOperation(op, toolInMem);

                    if (!target.IsDisposed && !target.IsNull && shiftToOrigin.Length > 1e-6)
                        target.TransformBy(dispToWorld);

                    return true;
                }
                catch (Autodesk.AutoCAD.Runtime.Exception acEx)
                {
                    errorMsg = acEx.Message;
                }
                catch (Exception ex)
                {
                    errorMsg = ex.Message;
                }
                finally
                {
                    if (!toolInMem.IsDisposed) toolInMem.Dispose();
                }

                // Tầng 2 (DB-resident tại gốc) & Tầng 3 (dịch 0.1mm phá mặt đồng phẳng nếu gặp GeneralModelingFailure)
                for (int attempt = 0; attempt < 2; attempt++)
                {
                    DisposeOrEraseSolid(target);
                    target = (Solid3d)backup.Clone();
                    target.RecordHistory = false;

                    Solid3d toolDb = (Solid3d)baseTool.Clone();
                    toolDb.RecordHistory = false;

                    try
                    {
                        space.AppendEntity(target);
                        tr.AddNewlyCreatedDBObject(target, true);
                        space.AppendEntity(toolDb);
                        tr.AddNewlyCreatedDBObject(toolDb, true);

                        Vector3d toolShift = attempt == 1
                            ? shiftToOrigin + new Vector3d(1e-4, 1e-4, 0.0)
                            : shiftToOrigin;

                        if (shiftToOrigin.Length > 1e-6)
                            target.TransformBy(dispToOrigin);
                        if (toolShift.Length > 1e-9)
                            toolDb.TransformBy(Matrix3d.Displacement(toolShift));

                        target.BooleanOperation(op, toolDb);

                        if (!target.IsDisposed && !target.IsErased && !target.IsNull && shiftToOrigin.Length > 1e-6)
                            target.TransformBy(dispToWorld);

                        errorMsg = string.Empty;
                        return true;
                    }
                    catch (Autodesk.AutoCAD.Runtime.Exception acEx)
                    {
                        errorMsg = acEx.Message;
                        if (attempt == 0 && acEx.ErrorStatus == ErrorStatus.GeneralModelingFailure)
                            continue;
                        break;
                    }
                    catch (Exception ex)
                    {
                        errorMsg = ex.Message;
                        break;
                    }
                    finally
                    {
                        DisposeOrEraseSolid(toolDb);
                    }
                }

                // Khôi phục nguyên trạng target nếu mọi tầng đều thất bại
                DisposeOrEraseSolid(target);
                target = (Solid3d)backup.Clone();
                target.RecordHistory = false;
                return false;
            }
            finally
            {
                if (!backup.IsDisposed) backup.Dispose();
            }
        }

        private static void ClipSurfaceEntity(
            AcDbSurface surfToClip,
            Entity propertySource,
            List<CutterInfo> activeCutters,
            Clip3dSolidForm form,
            BlockTableRecord space,
            Transaction tr,
            Editor ed,
            ClipStatistics stats,
            out bool shouldEraseOriginal,
            out bool isCompletelyInside,
            out bool hadFailure,
            List<Entity> createdEntities = null)
        {
            shouldEraseOriginal = false;
            isCompletelyInside = false;
            hadFailure = false;

            if (form.ClipMode == ClipSolidMode.KeepInside)
            {
                int created = ClipSurfaceInside(surfToClip, propertySource, activeCutters, form, space, tr, ed, ref hadFailure, createdEntities);
                stats.CreatedSurfaceInside += created;
                if (created > 0) shouldEraseOriginal = true;
                else if (!hadFailure) stats.UnaffectedCount++;
                return;
            }

            if (form.ClipMode == ClipSolidMode.KeepOutside)
            {
                ClipSurfaceOutside(
                    surfToClip, propertySource, activeCutters, form, space, tr, ed, stats,
                    out shouldEraseOriginal, out isCompletelyInside, ref hadFailure, createdEntities);
                return;
            }

            int createdInside = ClipSurfaceInside(surfToClip, propertySource, activeCutters, form, space, tr, ed, ref hadFailure, createdEntities);
            if (hadFailure) return;
            if (createdInside == 0)
            {
                stats.UnaffectedCount++;
                return;
            }

            stats.CreatedSurfaceInside += createdInside;
            shouldEraseOriginal = true;
            CreateSurfaceOutsideRemainder(surfToClip, propertySource, activeCutters, form, space, tr, ed, stats, ref hadFailure, createdEntities);
        }

        private static int ClipSurfaceInside(
            AcDbSurface surfToClip,
            Entity propertySource,
            List<CutterInfo> activeCutters,
            Clip3dSolidForm form,
            BlockTableRecord space,
            Transaction tr,
            Editor ed,
            ref bool hadFailure,
            List<Entity> createdEntities = null)
        {
            int created = 0;

            foreach (CutterInfo cutter in activeCutters)
            {
                try
                {
                    Vector3d shiftToOrigin = GetOriginShift3d(surfToClip, cutter.Solid);
                    using (AcDbSurface workSurf = (AcDbSurface)surfToClip.Clone())
                    using (Solid3d cutterClone = (Solid3d)cutter.Solid.Clone())
                    {
                        cutterClone.RecordHistory = false;
                        if (shiftToOrigin.Length > 1e-6)
                        {
                            Matrix3d toOrigin = Matrix3d.Displacement(shiftToOrigin);
                            workSurf.TransformBy(toOrigin);
                            cutterClone.TransformBy(toOrigin);
                        }

                        Entity[] insideEntities = workSurf.BooleanIntersect(cutterClone);
                        if (insideEntities == null) continue;

                        Matrix3d toWorld = Matrix3d.Displacement(-shiftToOrigin);
                        foreach (Entity ent in insideEntities)
                        {
                            if (ent == null || ent.IsDisposed) continue;
                            if (ent is Curve)
                            {
                                ent.Dispose();
                                continue;
                            }
                            if (ent is AcDbSurface sf && !IsValidSurface(sf))
                            {
                                sf.Dispose();
                                continue;
                            }

                            if (shiftToOrigin.Length > 1e-6)
                                ent.TransformBy(toWorld);

                            AppendResultEntity(ent, propertySource, form.AssignLayer, form.LayerInside, space, tr, createdEntities);
                            created++;
                        }
                    }
                }
                catch (Exception ex)
                {
                    hadFailure = true;
                    ed.WriteMessage($"\n[Cảnh báo Intersect Surface]: {ex.Message}");
                }
            }

            return created;
        }

        private static void ClipSurfaceOutside(
            AcDbSurface surfToClip,
            Entity propertySource,
            List<CutterInfo> activeCutters,
            Clip3dSolidForm form,
            BlockTableRecord space,
            Transaction tr,
            Editor ed,
            ClipStatistics stats,
            out bool shouldEraseOriginal,
            out bool isCompletelyInside,
            ref bool hadFailure,
            List<Entity> createdEntities = null)
        {
            shouldEraseOriginal = false;
            isCompletelyInside = false;

            bool hasOrigArea = TryGetSurfaceArea(surfToClip, out double origArea);
            AcDbSurface outsideClone = (AcDbSurface)surfToClip.Clone();
            bool appended = false;

            try
            {
                outsideClone = SubtractCuttersFromSurface(outsideClone, activeCutters, ed, ref hadFailure);
                if (hadFailure) return;

                if (outsideClone != null && !outsideClone.IsDisposed && IsValidSurface(outsideClone))
                {
                    bool hasRemArea = TryGetSurfaceArea(outsideClone, out double remainingArea);
                    double tolSame = Math.Max(1e-5, origArea * 1e-7);

                    if (hasOrigArea && origArea > 1e-6 && (!hasRemArea || remainingArea <= 1e-6))
                    {
                        isCompletelyInside = true;
                        shouldEraseOriginal = true;
                    }
                    else if (hasOrigArea && hasRemArea && origArea > 1e-6 && Math.Abs(remainingArea - origArea) <= tolSame)
                    {
                        stats.UnaffectedCount++;
                    }
                    else if (!hasOrigArea && !CheckIfSurfaceIntersectsCutters(surfToClip, activeCutters))
                    {
                        stats.UnaffectedCount++;
                    }
                    else
                    {
                        AppendResultEntity(outsideClone, propertySource, form.AssignLayer, form.LayerOutside, space, tr, createdEntities);
                        appended = true;
                        stats.CreatedSurfaceOutside++;
                        shouldEraseOriginal = true;
                    }
                }
                else
                {
                    isCompletelyInside = CheckIfSurfaceIntersectsCutters(surfToClip, activeCutters);
                    if (isCompletelyInside) shouldEraseOriginal = true;
                    else stats.UnaffectedCount++;
                }
            }
            finally
            {
                if (!appended && outsideClone != null && !outsideClone.IsDisposed)
                    outsideClone.Dispose();
            }
        }

        private static void CreateSurfaceOutsideRemainder(
            AcDbSurface surfToClip,
            Entity propertySource,
            List<CutterInfo> activeCutters,
            Clip3dSolidForm form,
            BlockTableRecord space,
            Transaction tr,
            Editor ed,
            ClipStatistics stats,
            ref bool hadFailure,
            List<Entity> createdEntities = null)
        {
            AcDbSurface outsideClone = (AcDbSurface)surfToClip.Clone();
            bool appended = false;

            try
            {
                outsideClone = SubtractCuttersFromSurface(outsideClone, activeCutters, ed, ref hadFailure);
                if (hadFailure) return;

                if (outsideClone != null && !outsideClone.IsDisposed && IsValidSurface(outsideClone))
                {
                    AppendResultEntity(outsideClone, propertySource, form.AssignLayer, form.LayerOutside, space, tr, createdEntities);
                    appended = true;
                    stats.CreatedSurfaceOutside++;
                }
            }
            finally
            {
                if (!appended && outsideClone != null && !outsideClone.IsDisposed)
                    outsideClone.Dispose();
            }
        }

        private static AcDbSurface SubtractCuttersFromSurface(
            AcDbSurface targetSurf,
            List<CutterInfo> activeCutters,
            Editor ed,
            ref bool hadFailure)
        {
            foreach (CutterInfo cutter in activeCutters)
            {
                if (targetSurf == null || targetSurf.IsDisposed) break;

                Vector3d shiftToOrigin = GetOriginShift3d(targetSurf, cutter.Solid);
                AcDbSurface backup = (AcDbSurface)targetSurf.Clone();
                bool succeeded = false;
                string lastErr = string.Empty;

                try
                {
                    for (int attempt = 0; attempt < 2; attempt++)
                    {
                        AcDbSurface workSurf = (AcDbSurface)backup.Clone();
                        bool workTransferred = false;

                        try
                        {
                            using (Solid3d cutterClone = (Solid3d)cutter.Solid.Clone())
                            {
                                cutterClone.RecordHistory = false;
                                Vector3d toolShift = attempt == 1
                                    ? shiftToOrigin + new Vector3d(1e-4, 1e-4, 0.0)
                                    : shiftToOrigin;

                                if (shiftToOrigin.Length > 1e-6)
                                    workSurf.TransformBy(Matrix3d.Displacement(shiftToOrigin));
                                if (toolShift.Length > 1e-9)
                                    cutterClone.TransformBy(Matrix3d.Displacement(toolShift));

                                AcDbSurface res = workSurf.BooleanSubtract(cutterClone);
                                // AutoCAD .NET Surface.BooleanSubtract(Solid3d) returns null on normal in-place success;
                                // native errors throw via ThrowExceptionForErrorStatus inside acdbmgd.dll.
                                if (res != null && res != workSurf)
                                {
                                    workSurf.Dispose();
                                    workSurf = res;
                                }

                                if (IsValidSurface(workSurf))
                                {
                                    if (shiftToOrigin.Length > 1e-6)
                                        workSurf.TransformBy(Matrix3d.Displacement(-shiftToOrigin));
                                    targetSurf.Dispose();
                                    targetSurf = workSurf;
                                    workTransferred = true;
                                }
                                else
                                {
                                    targetSurf.Dispose();
                                    targetSurf = null;
                                }

                                succeeded = true;
                                break;
                            }
                        }
                        catch (Autodesk.AutoCAD.Runtime.Exception acEx)
                        {
                            lastErr = acEx.Message;
                            if (attempt == 0 && acEx.ErrorStatus == ErrorStatus.GeneralModelingFailure)
                                continue;
                            break;
                        }
                        catch (Exception ex)
                        {
                            lastErr = ex.Message;
                            break;
                        }
                        finally
                        {
                            if (!workTransferred && workSurf != null && !workSurf.IsDisposed)
                                workSurf.Dispose();
                        }
                    }
                }
                finally
                {
                    if (!backup.IsDisposed) backup.Dispose();
                }

                if (!succeeded)
                {
                    hadFailure = true;
                    ed.WriteMessage($"\n[Cảnh báo Subtract Surface]: {lastErr}");
                    break;
                }
            }
            return targetSurf;
        }
        #endregion

        #region Boundary Region Builders
        private struct PolyVertex2d
        {
            public Point2d Point;
            public double Bulge;
        }

        private static Region CreateRegionFromEntity(Entity ent, Transaction tr, Editor ed)
        {
            if (ent == null) return null;

            ed.WriteMessage($"\n[Kiểm tra ranh giới]: Handle = {ent.Handle}, Loại = {ent.GetType().Name}, Layer = {ent.Layer}");

            // Chiến lược 0: Đối tượng là Region sẵn có
            if (ent is Region srcRegion)
            {
                Region reg = TryCreateRegionFromRegion(srcRegion, ed);
                if (reg != null) return reg;
            }

            // Chiến lược 1: Polyline chuẩn hóa & tự động làm sạch (khử đỉnh trùng, cung vi mô, đỉnh gập ngược)
            if (ent is Polyline pl)
            {
                Region reg = TryCreateRegionFromPolyline(pl, ed);
                if (reg != null) return reg;
            }

            // Chiến lược 2: Rã Curve thành Line & Arc phẳng tại Z = 0
            if (ent is Curve curve)
            {
                Region reg = TryCreateRegionFromCurveExplode(curve, ed);
                if (reg != null) return reg;
            }

            // Chiến lược 3: Tái tạo đa giác phẳng đã làm sạch / Circle / Ellipse trong WCS
            Region regWcs = TryCreateRegionFromWcsGeometry(ent, tr, ed);
            if (regWcs != null) return regWcs;

            // Chiến lược 4: Trực tiếp từ bản sao Curve
            if (ent is Curve directCurve)
            {
                return TryCreateRegionFromDirectClone(directCurve, ed);
            }

            return null;
        }

        private static Region TryCreateRegionFromRegion(Region srcRegion, Editor ed)
        {
            try
            {
                if (Math.Abs(srcRegion.Normal.Z) > 0.9999)
                {
                    return (Region)srcRegion.Clone();
                }

                DBObjectCollection exploded = new DBObjectCollection();
                try
                {
                    srcRegion.Explode(exploded);
                    if (exploded.Count > 0)
                    {
                        return CreateRegionFromExplodedCurves(exploded, null, ed);
                    }
                }
                finally
                {
                    DisposeCollection(exploded);
                }
            }
            catch (Exception ex)
            {
                ed.WriteMessage($"\n  • Chiến lược 0 (Region): {ex.Message}");
            }
            return null;
        }

        private static Region TryCreateRegionFromPolyline(Polyline pl, Editor ed)
        {
            Polyline plClone = null;
            try
            {
                plClone = BuildSanitizedPolyline(pl, ed);
                if (plClone != null)
                {
                    return CreateSingleRegion(plClone);
                }
            }
            catch (Exception ex)
            {
                ed.WriteMessage($"\n  • Chiến lược 1 (Polyline làm sạch): {ex.Message}");
            }
            finally
            {
                if (plClone != null && !plClone.IsDisposed) plClone.Dispose();
            }
            return null;
        }

        private static Polyline BuildSanitizedPolyline(Polyline pl, Editor ed)
        {
            if (pl == null || pl.NumberOfVertices < 3) return null;

            double bulgeSign;
            if (pl.Normal.IsEqualTo(Vector3d.ZAxis, new Tolerance(1e-6, 1e-6)))
                bulgeSign = 1.0;
            else if (pl.Normal.Z < -0.9999)
                bulgeSign = -1.0;
            else
                return null;

            var verts = new List<PolyVertex2d>(pl.NumberOfVertices);
            for (int i = 0; i < pl.NumberOfVertices; i++)
            {
                Point3d p = pl.GetPoint3dAt(i);
                verts.Add(new PolyVertex2d
                {
                    Point = new Point2d(p.X, p.Y),
                    Bulge = pl.GetBulgeAt(i) * bulgeSign
                });
            }

            List<PolyVertex2d> cleaned = SanitizeClosedVertices(verts, pl.Handle.ToString(), ed);
            if (cleaned.Count < 3) return null;

            var result = new Polyline { Elevation = 0.0, Normal = Vector3d.ZAxis, Closed = true };
            for (int i = 0; i < cleaned.Count; i++)
            {
                result.AddVertexAt(i, cleaned[i].Point, cleaned[i].Bulge, 0.0, 0.0);
            }
            return result;
        }

        private static List<PolyVertex2d> SanitizeClosedVertices(List<PolyVertex2d> source, string handleText, Editor ed)
        {
            var verts = new List<PolyVertex2d>(source);
            int removedDuplicates = 0;
            int removedSpikes = 0;
            int cleanedMicroBulges = 0;

            if (verts.Count > 2 && verts[0].Point.GetDistanceTo(verts[verts.Count - 1].Point) < 1e-4)
            {
                verts.RemoveAt(verts.Count - 1);
                removedDuplicates++;
            }

            // 1. Khử đỉnh trùng liền kề (chuyển bulge của đỉnh bị gộp sang đỉnh trước)
            int idx = 0;
            while (idx < verts.Count && verts.Count >= 3)
            {
                int next = (idx + 1) % verts.Count;
                if (verts[idx].Point.GetDistanceTo(verts[next].Point) < 1e-4)
                {
                    double nextBulge = verts[next].Bulge;
                    verts[idx] = new PolyVertex2d { Point = verts[idx].Point, Bulge = nextBulge };
                    verts.RemoveAt(next);
                    removedDuplicates++;
                    if (next <= idx && idx > 0) idx--;
                }
                else
                {
                    idx++;
                }
            }

            // 2. Khử cung tròn vi mô (< 1cm có độ võng < 0.1mm) dễ gây lỗi ACIS
            for (int i = 0; i < verts.Count; i++)
            {
                int next = (i + 1) % verts.Count;
                double chord = verts[i].Point.GetDistanceTo(verts[next].Point);
                double bulge = verts[i].Bulge;
                if (Math.Abs(bulge) > 1e-9 && chord < 0.01 && 0.5 * chord * Math.Abs(bulge) < 1e-4)
                {
                    verts[i] = new PolyVertex2d { Point = verts[i].Point, Bulge = 0.0 };
                    cleanedMicroBulges++;
                }
            }

            // 3. Khử đỉnh gập ngược / gai nhọn tự cắt (góc gập > ~174°, cos < -0.995) giữa 2 đoạn thẳng
            for (int pass = 0; pass < 10 && verts.Count >= 4; pass++)
            {
                bool removedInPass = false;
                for (int i = 0; i < verts.Count; i++)
                {
                    int prev = (i - 1 + verts.Count) % verts.Count;
                    int next = (i + 1) % verts.Count;

                    if (Math.Abs(verts[prev].Bulge) >= 1e-4 || Math.Abs(verts[i].Bulge) >= 1e-4)
                        continue;

                    Vector2d v1 = verts[i].Point - verts[prev].Point;
                    Vector2d v2 = verts[next].Point - verts[i].Point;
                    double l1 = v1.Length;
                    double l2 = v2.Length;

                    if (l1 > 1e-9 && l2 > 1e-9)
                    {
                        double cosAngle = (v1.X * v2.X + v1.Y * v2.Y) / (l1 * l2);
                        if (cosAngle < -0.995)
                        {
                            verts.RemoveAt(i);
                            removedSpikes++;
                            removedInPass = true;
                            break;
                        }
                    }
                }
                if (!removedInPass) break;
            }

            // 4. Rút gọn đỉnh thẳng hàng / thừa (dung sai 1 mm) giữ nguyên mọi cung tròn để tránh dao cắt quá nhiều mặt mảnh
            verts = SimplifyStraightRuns(verts, 0.001, out int removedCollinear);

            if (removedDuplicates > 0 || removedSpikes > 0 || cleanedMicroBulges > 0 || removedCollinear > 0)
            {
                ed.WriteMessage($"\n  • [Làm sạch ranh giới H={handleText}]: Loại bỏ {removedDuplicates} đỉnh trùng, {removedSpikes} đỉnh gập ngược, {cleanedMicroBulges} cung vi mô, {removedCollinear} đỉnh thẳng hàng/thừa (còn {verts.Count} đỉnh).");
            }

            return verts;
        }

        private static List<PolyVertex2d> SimplifyStraightRuns(
            List<PolyVertex2d> verts,
            double tolerance,
            out int removedCount)
        {
            removedCount = 0;
            if (verts == null || verts.Count < 4) return verts;

            int n = verts.Count;
            var isAnchor = new bool[n];
            int anchorCount = 0;

            for (int i = 0; i < n; i++)
            {
                if (Math.Abs(verts[i].Bulge) >= 1e-4)
                {
                    int next = (i + 1) % n;
                    if (!isAnchor[i]) { isAnchor[i] = true; anchorCount++; }
                    if (!isAnchor[next]) { isAnchor[next] = true; anchorCount++; }
                }
            }

            if (anchorCount == 0)
            {
                int farthestIdx = 0;
                double maxDist = -1.0;
                for (int i = 1; i < n; i++)
                {
                    double d = verts[0].Point.GetDistanceTo(verts[i].Point);
                    if (d > maxDist)
                    {
                        maxDist = d;
                        farthestIdx = i;
                    }
                }
                if (farthestIdx <= 0) return verts;
                isAnchor[0] = true;
                isAnchor[farthestIdx] = true;
            }

            var anchors = new List<int>();
            for (int i = 0; i < n; i++)
            {
                if (isAnchor[i]) anchors.Add(i);
            }

            var result = new List<PolyVertex2d>();
            for (int k = 0; k < anchors.Count; k++)
            {
                int start = anchors[k];
                int end = anchors[(k + 1) % anchors.Count];

                if (Math.Abs(verts[start].Bulge) >= 1e-4 && (start + 1) % n == end)
                {
                    result.Add(verts[start]);
                    continue;
                }

                var run = new List<PolyVertex2d>();
                int cur = start;
                while (true)
                {
                    run.Add(new PolyVertex2d { Point = verts[cur].Point, Bulge = 0.0 });
                    if (cur == end) break;
                    cur = (cur + 1) % n;
                }

                if (run.Count <= 2)
                {
                    result.Add(run[0]);
                }
                else
                {
                    var keep = new bool[run.Count];
                    keep[0] = true;
                    keep[run.Count - 1] = true;
                    DouglasPeucker2d(run, 0, run.Count - 1, tolerance, keep);

                    for (int r = 0; r < run.Count - 1; r++)
                    {
                        if (keep[r]) result.Add(run[r]);
                    }
                }
            }

            if (result.Count < 3) return verts;
            removedCount = n - result.Count;
            return result;
        }

        private static void DouglasPeucker2d(
            List<PolyVertex2d> pts,
            int firstIdx,
            int lastIdx,
            double tolerance,
            bool[] keep)
        {
            if (lastIdx <= firstIdx + 1) return;

            Point2d a = pts[firstIdx].Point;
            Point2d b = pts[lastIdx].Point;
            double dx = b.X - a.X;
            double dy = b.Y - a.Y;
            double len = Math.Sqrt(dx * dx + dy * dy);

            double maxDist = -1.0;
            int maxIdx = -1;

            for (int i = firstIdx + 1; i < lastIdx; i++)
            {
                Point2d p = pts[i].Point;
                double dist = len > 1e-12
                    ? Math.Abs(dx * (a.Y - p.Y) - dy * (a.X - p.X)) / len
                    : a.GetDistanceTo(p);

                if (dist > maxDist)
                {
                    maxDist = dist;
                    maxIdx = i;
                }
            }

            if (maxDist > tolerance && maxIdx > firstIdx && maxIdx < lastIdx)
            {
                keep[maxIdx] = true;
                DouglasPeucker2d(pts, firstIdx, maxIdx, tolerance, keep);
                DouglasPeucker2d(pts, maxIdx, lastIdx, tolerance, keep);
            }
        }

        private static Region TryCreateRegionFromCurveExplode(Curve curve, Editor ed)
        {
            DBObjectCollection exploded = new DBObjectCollection();
            try
            {
                curve.Explode(exploded);
                if (exploded.Count > 0)
                {
                    return CreateRegionFromExplodedCurves(exploded, curve, ed);
                }
            }
            catch (Exception ex)
            {
                ed.WriteMessage($"\n  • Chiến lược 2 (Explode phân đoạn 2D): {ex.Message}");
            }
            finally
            {
                DisposeCollection(exploded);
            }
            return null;
        }

        private static Region CreateRegionFromExplodedCurves(DBObjectCollection exploded, Curve sourceCurve, Editor ed)
        {
            DBObjectCollection flatCurves = new DBObjectCollection();
            try
            {
                foreach (DBObject obj in exploded)
                {
                    if (obj is Line line)
                    {
                        Line flatLine = new Line(
                            new Point3d(line.StartPoint.X, line.StartPoint.Y, 0.0),
                            new Point3d(line.EndPoint.X, line.EndPoint.Y, 0.0));
                        if (flatLine.Length > 1e-5) flatCurves.Add(flatLine);
                        else flatLine.Dispose();
                    }
                    else if (obj is Arc arc)
                    {
                        if (Math.Abs(arc.Normal.Z) > 0.9999)
                        {
                            Point3d center = new Point3d(arc.Center.X, arc.Center.Y, 0.0);
                            double startAng = arc.StartAngle;
                            double endAng = arc.EndAngle;
                            if (arc.Normal.Z < 0)
                            {
                                startAng = Math.Atan2(arc.EndPoint.Y - arc.Center.Y, arc.EndPoint.X - arc.Center.X);
                                endAng = Math.Atan2(arc.StartPoint.Y - arc.Center.Y, arc.StartPoint.X - arc.Center.X);
                            }
                            flatCurves.Add(new Arc(center, Vector3d.ZAxis, arc.Radius, startAng, endAng));
                        }
                    }
                    else if (obj is Curve otherCurve)
                    {
                        flatCurves.Add((Curve)otherCurve.Clone());
                    }
                }

                if (sourceCurve != null)
                {
                    Point3d flatStart = new Point3d(sourceCurve.StartPoint.X, sourceCurve.StartPoint.Y, 0.0);
                    Point3d flatEnd = new Point3d(sourceCurve.EndPoint.X, sourceCurve.EndPoint.Y, 0.0);
                    if (flatStart.DistanceTo(flatEnd) > 1e-4)
                    {
                        flatCurves.Add(new Line(flatEnd, flatStart));
                    }
                }

                if (flatCurves.Count == 0) return null;

                Vector3d shiftToOrigin = GetOriginShift2d(flatCurves[0] as Entity);
                if (shiftToOrigin.Length > 1e-6)
                {
                    Matrix3d disp = Matrix3d.Displacement(shiftToOrigin);
                    foreach (DBObject c in flatCurves)
                    {
                        if (c is Entity ent) ent.TransformBy(disp);
                    }
                }

                using (DBObjectCollection regions = Region.CreateFromCurves(flatCurves))
                {
                    if (regions != null && regions.Count > 0)
                    {
                        Region reg = (Region)regions[0];
                        for (int i = 1; i < regions.Count; i++) regions[i].Dispose();
                        if (shiftToOrigin.Length > 1e-6)
                            reg.TransformBy(Matrix3d.Displacement(-shiftToOrigin));
                        return reg;
                    }
                }
            }
            catch (Exception ex)
            {
                ed.WriteMessage($"\n  • Chiến lược 2b (Region từ phân đoạn): {ex.Message}");
            }
            finally
            {
                DisposeCollection(flatCurves);
            }
            return null;
        }

        private static Region TryCreateRegionFromWcsGeometry(Entity ent, Transaction tr, Editor ed)
        {
            try
            {
                if (ent is Circle c)
                {
                    using (Circle flatC = new Circle(new Point3d(c.Center.X, c.Center.Y, 0.0), Vector3d.ZAxis, c.Radius))
                        return CreateSingleRegion(flatC);
                }

                if (ent is Ellipse el && el.Closed)
                {
                    Vector3d major2d = new Vector3d(el.MajorAxis.X, el.MajorAxis.Y, 0.0);
                    if (major2d.Length > 1e-6)
                    {
                        using (Ellipse flatEl = new Ellipse(
                            new Point3d(el.Center.X, el.Center.Y, 0.0),
                            Vector3d.ZAxis, major2d, el.RadiusRatio, 0.0, 2.0 * Math.PI))
                        {
                            return CreateSingleRegion(flatEl);
                        }
                    }
                }

                List<Point2d> wcsPoints = ExtractWcsPoints2d(ent, tr);
                var rawVerts = new List<PolyVertex2d>(wcsPoints.Count);
                foreach (Point2d pt in wcsPoints)
                    rawVerts.Add(new PolyVertex2d { Point = pt, Bulge = 0.0 });

                List<PolyVertex2d> cleaned = SanitizeClosedVertices(rawVerts, ent.Handle.ToString(), ed);
                if (cleaned.Count >= 3)
                {
                    using (Polyline polyWcs = new Polyline { Closed = true, Elevation = 0.0, Normal = Vector3d.ZAxis })
                    {
                        for (int i = 0; i < cleaned.Count; i++)
                            polyWcs.AddVertexAt(i, cleaned[i].Point, 0.0, 0.0, 0.0);
                        return CreateSingleRegion(polyWcs);
                    }
                }
            }
            catch (Exception ex)
            {
                ed.WriteMessage($"\n  • Chiến lược 3 (Tái tạo đa giác WCS): {ex.Message}");
            }
            return null;
        }

        private static Region TryCreateRegionFromDirectClone(Curve directCurve, Editor ed)
        {
            Curve cloned = null;
            try
            {
                cloned = (Curve)directCurve.Clone();
                if (cloned is Polyline cPl && !cPl.Closed) cPl.Closed = true;
                return CreateSingleRegion(cloned);
            }
            catch (Exception ex)
            {
                ed.WriteMessage($"\n  • Chiến lược 4 (Trực tiếp từ clone): {ex.Message}");
                return null;
            }
            finally
            {
                if (cloned != null && !cloned.IsDisposed) cloned.Dispose();
            }
        }

        private static Region CreateSingleRegion(DBObject curve)
        {
            Vector3d shiftToOrigin = GetOriginShift2d(curve as Entity);
            if (shiftToOrigin.Length > 1e-6 && curve is Entity ent)
            {
                ent.TransformBy(Matrix3d.Displacement(shiftToOrigin));
            }

            using (DBObjectCollection curves = new DBObjectCollection())
            {
                curves.Add(curve);
                using (DBObjectCollection regions = Region.CreateFromCurves(curves))
                {
                    if (regions != null && regions.Count > 0)
                    {
                        Region reg = (Region)regions[0];
                        for (int i = 1; i < regions.Count; i++) regions[i].Dispose();
                        if (shiftToOrigin.Length > 1e-6)
                            reg.TransformBy(Matrix3d.Displacement(-shiftToOrigin));
                        return reg;
                    }
                }
            }
            return null;
        }

        private static List<Point2d> ExtractWcsPoints2d(Entity ent, Transaction tr)
        {
            var pts = new List<Point2d>();

            if (ent is Polyline pl)
            {
                for (int i = 0; i < pl.NumberOfVertices; i++)
                    AppendDistinct2d(pts, pl.GetPoint3dAt(i));
            }
            else if (ent is Polyline2d p2d)
            {
                foreach (ObjectId vId in p2d)
                {
                    if (tr.GetObject(vId, OpenMode.ForRead) is Vertex2d v)
                        AppendDistinct2d(pts, v.Position);
                }
            }
            else if (ent is Polyline3d p3d)
            {
                foreach (ObjectId vId in p3d)
                {
                    if (tr.GetObject(vId, OpenMode.ForRead) is PolylineVertex3d v)
                        AppendDistinct2d(pts, v.Position);
                }
            }

            return pts;
        }

        private static void AppendDistinct2d(List<Point2d> pts, Point3d p)
        {
            Point2d pt2 = new Point2d(p.X, p.Y);
            if (pts.Count == 0 || pts[pts.Count - 1].GetDistanceTo(pt2) > 1e-4)
                pts.Add(pt2);
        }

        private static void DisposeCollection(DBObjectCollection items)
        {
            foreach (DBObject obj in items)
            {
                if (obj != null && !obj.IsDisposed) obj.Dispose();
            }
        }
        #endregion

        #region Geometry, Caching & Layer Helpers
        private static List<CutterInfo> GetIntersectingCutters(Entity ent, List<CutterInfo> cutters)
        {
            Extents3d entExt;
            try
            {
                entExt = ent.GeometricExtents;
            }
            catch
            {
                return cutters;
            }

            var matching = new List<CutterInfo>();
            foreach (CutterInfo cutter in cutters)
            {
                if (BoundsOverlap2D(entExt, cutter.Extents))
                {
                    matching.Add(cutter);
                }
            }
            return matching;
        }

        private static bool BoundsOverlap2D(Extents3d a, Extents3d b, double tol = 1e-4)
        {
            return a.MaxPoint.X >= b.MinPoint.X - tol && a.MinPoint.X <= b.MaxPoint.X + tol &&
                   a.MaxPoint.Y >= b.MinPoint.Y - tol && a.MinPoint.Y <= b.MaxPoint.Y + tol;
        }

        private static void UpdateMinMaxZ(Entity ent, ref double minZ, ref double maxZ)
        {
            try
            {
                Extents3d ext = ent.GeometricExtents;
                if (!double.IsNaN(ext.MinPoint.Z) && !double.IsInfinity(ext.MinPoint.Z) &&
                    !double.IsNaN(ext.MaxPoint.Z) && !double.IsInfinity(ext.MaxPoint.Z))
                {
                    if (ext.MinPoint.Z < minZ) minZ = ext.MinPoint.Z;
                    if (ext.MaxPoint.Z > maxZ) maxZ = ext.MaxPoint.Z;
                }
            }
            catch { }
        }

        private static bool IsValidSolid(Solid3d solid)
        {
            if (solid == null || solid.IsDisposed || solid.IsErased)
                throw new InvalidOperationException("Solid không hợp lệ; giữ nguyên nguồn.");
            if (solid.IsNull) return false;
            double volume = GetSolidVolume(solid);
            if (!double.IsFinite(volume) || volume <= 0)
                throw new InvalidOperationException("Không xác nhận được thể tích Solid; giữ nguyên nguồn.");
            return true;
        }

        private static double GetSolidVolume(Solid3d solid)
        {
            if (solid == null || solid.IsDisposed || solid.IsNull) return 0.0;
            try
            {
                return solid.MassProperties.Volume;
            }
            catch
            {
                try
                {
                    Extents3d ext = solid.GeometricExtents;
                    Point3d center = new Point3d(
                        0.5 * (ext.MinPoint.X + ext.MaxPoint.X),
                        0.5 * (ext.MinPoint.Y + ext.MaxPoint.Y),
                        0.5 * (ext.MinPoint.Z + ext.MaxPoint.Z));
                    using (Solid3d shifted = (Solid3d)solid.Clone())
                    {
                        shifted.RecordHistory = false;
                        shifted.TransformBy(Matrix3d.Displacement(Point3d.Origin - center));
                        return shifted.MassProperties.Volume;
                    }
                }
                catch
                {
                    return 0.0;
                }
            }
        }

        private static Vector3d GetOriginShift2d(Entity ent)
        {
            if (ent == null) return new Vector3d(0, 0, 0);
            try
            {
                Extents3d ext = ent.GeometricExtents;
                double cx = 0.5 * (ext.MinPoint.X + ext.MaxPoint.X);
                double cy = 0.5 * (ext.MinPoint.Y + ext.MaxPoint.Y);
                if (Math.Abs(cx) > 1000.0 || Math.Abs(cy) > 1000.0)
                    return new Vector3d(-cx, -cy, 0.0);
            }
            catch { }
            return new Vector3d(0, 0, 0);
        }

        private static Vector3d GetOriginShift3d(Entity primary, Entity secondary)
        {
            foreach (Entity ent in new[] { primary, secondary })
            {
                if (ent == null || ent.IsDisposed) continue;
                try
                {
                    Extents3d ext = ent.GeometricExtents;
                    double cx = 0.5 * (ext.MinPoint.X + ext.MaxPoint.X);
                    double cy = 0.5 * (ext.MinPoint.Y + ext.MaxPoint.Y);
                    double cz = 0.5 * (ext.MinPoint.Z + ext.MaxPoint.Z);
                    if (Math.Abs(cx) > 1000.0 || Math.Abs(cy) > 1000.0 || Math.Abs(cz) > 1000.0)
                        return new Vector3d(-cx, -cy, -cz);
                    return new Vector3d(0, 0, 0);
                }
                catch { }
            }
            return new Vector3d(0, 0, 0);
        }

        private static void DisposeOrEraseSolid(Solid3d solid)
        {
            if (solid == null || solid.IsDisposed) return;
            if (!solid.ObjectId.IsNull)
            {
                try
                {
                    if (!solid.IsErased) solid.Erase(true);
                }
                catch { }
            }
            else
            {
                solid.Dispose();
            }
        }

        private static bool IsValidSurface(AcDbSurface surf)
        {
            return TryGetSurfaceArea(surf, out double area) && area > 1e-7;
        }

        private static bool TryGetSurfaceArea(AcDbSurface surf, out double area)
        {
            area = 0.0;
            if (surf == null || surf.IsDisposed) return false;

            try
            {
                double rawArea = surf.GetArea();
                if (double.IsFinite(rawArea) && rawArea > 0)
                {
                    area = rawArea;
                    return true;
                }
            }
            catch { }

            try
            {
                Extents3d ext = surf.GeometricExtents;
                double cx = 0.5 * (ext.MinPoint.X + ext.MaxPoint.X);
                double cy = 0.5 * (ext.MinPoint.Y + ext.MaxPoint.Y);
                double cz = 0.5 * (ext.MinPoint.Z + ext.MaxPoint.Z);
                if (Math.Abs(cx) > 1000.0 || Math.Abs(cy) > 1000.0 || Math.Abs(cz) > 1000.0)
                {
                    using (AcDbSurface shifted = (AcDbSurface)surf.Clone())
                    {
                        shifted.TransformBy(Matrix3d.Displacement(new Vector3d(-cx, -cy, -cz)));
                        double shiftedArea = shifted.GetArea();
                        if (double.IsFinite(shiftedArea) && shiftedArea > 0)
                        {
                            area = shiftedArea;
                            return true;
                        }
                    }
                }
            }
            catch { }

            return false;
        }

        private static double GetSurfaceArea(AcDbSurface surf)
        {
            if (!TryGetSurfaceArea(surf, out double area))
                throw new InvalidOperationException("Không xác nhận được diện tích Surface; giữ nguyên nguồn.");
            return area;
        }

        private static bool CheckIfSolidIntersectsCutters(
            Solid3d solid,
            List<CutterInfo> cutters,
            BlockTableRecord space,
            Transaction tr)
        {
            foreach (CutterInfo cutter in cutters)
            {
                Solid3d testInside = null;
                try
                {
                    testInside = (Solid3d)solid.Clone();
                    testInside.RecordHistory = false;
                    if (ExecuteBooleanSafe(ref testInside, cutter.Solid, BooleanOperationType.BoolIntersect, space, tr, out _))
                    {
                        if (IsValidSolid(testInside) && GetSolidVolume(testInside) > 1e-6)
                            return true;
                    }
                }
                catch { }
                finally
                {
                    DisposeOrEraseSolid(testInside);
                }
            }
            return false;
        }

        private static bool CheckIfSurfaceIntersectsCutters(AcDbSurface surf, List<CutterInfo> cutters)
        {
            foreach (CutterInfo cutter in cutters)
            {
                try
                {
                    Vector3d shiftToOrigin = GetOriginShift3d(surf, cutter.Solid);
                    using (AcDbSurface workSurf = (AcDbSurface)surf.Clone())
                    using (Solid3d testCutter = (Solid3d)cutter.Solid.Clone())
                    {
                        testCutter.RecordHistory = false;
                        if (shiftToOrigin.Length > 1e-6)
                        {
                            Matrix3d toOrigin = Matrix3d.Displacement(shiftToOrigin);
                            workSurf.TransformBy(toOrigin);
                            testCutter.TransformBy(toOrigin);
                        }

                        Entity[] hits = workSurf.BooleanIntersect(testCutter);
                        if (hits == null) continue;

                        bool hasHit = false;
                        foreach (Entity ent in hits)
                        {
                            if (ent == null || ent.IsDisposed) continue;
                            if (ent is Curve)
                            {
                                ent.Dispose();
                                continue;
                            }
                            if (!(ent is AcDbSurface sf) || IsValidSurface(sf))
                                hasHit = true;
                            ent.Dispose();
                        }
                        if (hasHit) return true;
                    }
                }
                catch { }
            }
            return false;
        }

        private static void AppendResultEntity(
            Entity result,
            Entity propertySource,
            bool assignLayer,
            string targetLayer,
            BlockTableRecord space,
            Transaction tr,
            List<Entity> createdTracker = null)
        {
            if (result.ObjectId.IsNull)
            {
                space.AppendEntity(result);
                tr.AddNewlyCreatedDBObject(result, true);
            }
            result.SetPropertiesFrom(propertySource);
            if (assignLayer && !string.IsNullOrWhiteSpace(targetLayer))
                result.Layer = targetLayer;
            createdTracker?.Add(result);
        }

        private static void RollbackCreatedEntities(List<Entity> createdEntities)
        {
            if (createdEntities == null) return;
            foreach (Entity ent in createdEntities)
            {
                if (ent == null || ent.IsDisposed) continue;
                if (!ent.ObjectId.IsNull)
                {
                    try
                    {
                        if (!ent.IsErased) ent.Erase(true);
                    }
                    catch { }
                }
                else
                {
                    ent.Dispose();
                }
            }
        }

        private static BlockTableRecord GetSpace(
            Transaction tr,
            ObjectId blockId,
            Dictionary<ObjectId, BlockTableRecord> spaceCache)
        {
            if (!spaceCache.TryGetValue(blockId, out BlockTableRecord space))
            {
                space = (BlockTableRecord)tr.GetObject(blockId, OpenMode.ForWrite);
                spaceCache[blockId] = space;
            }
            return space;
        }

        private static void EraseOriginalEntity(Entity origEntity, Transaction tr, HashSet<ObjectId> unlockedLayers)
        {
            if (origEntity == null || origEntity.IsErased) return;
            UnlockLayerIfLocked(tr, origEntity.LayerId, unlockedLayers);
            origEntity.UpgradeOpen();
            origEntity.Erase(true);
        }

        private static void EraseIds(Transaction tr, List<ObjectId> ids)
        {
            foreach (ObjectId id in ids)
            {
                if (id.IsNull || !id.IsValid || id.IsErased) continue;
                try
                {
                    DBObject obj = tr.GetObject(id, OpenMode.ForWrite);
                    if (obj != null && !obj.IsErased) obj.Erase(true);
                }
                catch { }
            }
        }

        private static void UnlockLayerIfLocked(Transaction tr, ObjectId layerId, HashSet<ObjectId> unlockedLayers)
        {
            try
            {
                LayerTableRecord ltr = tr.GetObject(layerId, OpenMode.ForRead) as LayerTableRecord;
                if (ltr != null && ltr.IsLocked)
                {
                    ltr.UpgradeOpen();
                    ltr.IsLocked = false;
                    unlockedLayers.Add(layerId);
                }
            }
            catch { }
        }

        private static void RelockLayers(Database db, HashSet<ObjectId> unlockedLayers)
        {
            if (unlockedLayers == null || unlockedLayers.Count == 0) return;

            try
            {
                using (Transaction tr = db.TransactionManager.StartOpenCloseTransaction())
                {
                    foreach (ObjectId layerId in unlockedLayers)
                    {
                        if (layerId.IsNull || !layerId.IsValid || layerId.IsErased) continue;
                        LayerTableRecord ltr = tr.GetObject(layerId, OpenMode.ForWrite) as LayerTableRecord;
                        if (ltr != null && !ltr.IsLocked)
                        {
                            ltr.IsLocked = true;
                        }
                    }
                    tr.Commit();
                }
            }
            catch { }
        }

        private static void EnsureLayerExists(Database db, Transaction tr, string layerName, short colorIndex = 7)
        {
            if (string.IsNullOrWhiteSpace(layerName)) return;

            LayerTable lt = (LayerTable)tr.GetObject(db.LayerTableId, OpenMode.ForRead);
            if (!lt.Has(layerName))
            {
                lt.UpgradeOpen();
                LayerTableRecord ltr = new LayerTableRecord
                {
                    Name = layerName,
                    Color = Autodesk.AutoCAD.Colors.Color.FromColorIndex(Autodesk.AutoCAD.Colors.ColorMethod.ByAci, colorIndex)
                };
                lt.Add(ltr);
                tr.AddNewlyCreatedDBObject(ltr, true);
            }
        }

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
