// (C) Copyright 2026 by T27
using System;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Geometry;
using AcadException = Autodesk.AutoCAD.Runtime.Exception;

namespace Civil3DCsharp
{
    /// <summary>Boolean riêng của Clip3dSolid: chỉ tính trên bản sao, không sửa nguồn.</summary>
    internal static class Clip3dSolidBoolean
    {
        internal static bool Apply(ref Solid3d target, Solid3d cutter,
            BooleanOperationType operation, BlockTableRecord space, Transaction tr,
            Editor ed, string context)
        {
            // An unsuccessful kernel operation may damage BOTH operands. Every attempt
            // starts from pristine clones; never retry on the failed ShapeManager body.
            Vector3d offset = GetLocalOffset(target.GeometricExtents);
            Solid3d result;
            try
            {
                result = Calculate(target, cutter, operation, offset);
            }
            catch (AcadException localError) when (
                localError.ErrorStatus == Autodesk.AutoCAD.Runtime.ErrorStatus.GeneralModelingFailure)
            {
                ed.WriteMessage($"\n[Boolean {context}, {operation}] Hệ cục bộ: " +
                    $"{localError.ErrorStatus}; thử lại WCS bằng bản sao mới.");
                try
                {
                    result = Calculate(target, cutter, operation, new Vector3d(0, 0, 0));
                }
                catch (System.Exception worldError)
                {
                    throw new InvalidOperationException(
                        $"Boolean {operation}, {context}: cục bộ = {localError.Message}; " +
                        $"WCS = {worldError.Message}. Không xác định được kết quả; giữ nguyên nguồn.",
                        worldError);
                }
            }

            if (result.IsNull)
            {
                result.Dispose();
                target.Erase();
                if (!cutter.IsErased) cutter.Erase();
                return false;
            }
            // Publishing is outside the retry block. Any append/erase failure must abort
            // the caller's transaction, not trigger another modeling attempt.
            try
            {
                space.AppendEntity(result);
                tr.AddNewlyCreatedDBObject(result, true);
                target.Erase();
                if (!cutter.IsErased) cutter.Erase();
                target = result;
                return true;
            }
            catch
            {
                if (result.ObjectId.IsNull) result.Dispose();
                throw;
            }
        }

        private static Solid3d Calculate(Solid3d source, Solid3d cutter,
            BooleanOperationType operation, Vector3d offset)
        {
            Solid3d result = (Solid3d)source.Clone();
            try
            {
                using (Solid3d tool = (Solid3d)cutter.Clone())
                {
                    result.RecordHistory = false;
                    tool.RecordHistory = false;
                    if (offset != new Vector3d(0, 0, 0))
                    {
                        Matrix3d toLocal = Matrix3d.Displacement(offset);
                        result.TransformBy(toLocal);
                        tool.TransformBy(toLocal);
                    }
                    result.BooleanOperation(operation, tool);
                    // IsNull after SUCCESS is a valid empty result. An exception is not.
                    if (!result.IsNull)
                    {
                        double volume = result.MassProperties.Volume;
                        if (!double.IsFinite(volume) || volume <= 0)
                            throw new InvalidOperationException("Không xác nhận được thể tích sau Boolean.");
                        if (offset != new Vector3d(0, 0, 0))
                            result.TransformBy(Matrix3d.Displacement(-offset));
                    }
                }
                return result;
            }
            catch
            {
                result.Dispose();
                throw;
            }
        }

        private static Vector3d GetLocalOffset(Extents3d extents)
        {
            Point3d min = extents.MinPoint;
            Point3d max = extents.MaxPoint;
            double x = min.X + (max.X - min.X) * 0.5;
            double y = min.Y + (max.Y - min.Y) * 0.5;
            double z = min.Z + (max.Z - min.Z) * 0.5;
            if (!double.IsFinite(x) || !double.IsFinite(y) || !double.IsFinite(z))
                throw new InvalidOperationException("Extents không hữu hạn; không thực hiện Boolean.");
            return new Vector3d(-x, -y, -z);
        }
    }
}
