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
        #endregion
    }
}
