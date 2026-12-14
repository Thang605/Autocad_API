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
        #region Geometry, Caching & Layer Helpers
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
        #endregion
    }
}
