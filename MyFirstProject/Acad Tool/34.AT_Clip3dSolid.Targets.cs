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

namespace Civil3DCsharp
{
    public partial class AT_Clip3dSolidCmd
    {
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
    }
}
