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
        #region Surface Boolean Clipping (In-Memory Safe)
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
    }
}
