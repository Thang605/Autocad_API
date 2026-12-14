// (C) Copyright 2015 by  
//
using System;
using System.Collections.Generic;
using System.Windows.Forms;
using System.Linq;
using System.Drawing;
using System.IO;

using Autodesk.AutoCAD.Runtime;
using Acad = Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.Geometry;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.Colors;
using Application = Autodesk.AutoCAD.ApplicationServices.Application;
using MyFirstProject.Extensions;
using WinFormsLabel = System.Windows.Forms.Label;
using AcadColor = Autodesk.AutoCAD.Colors.Color;
using AcadRegion = Autodesk.AutoCAD.DatabaseServices.Region;

namespace Civil3DCsharp
{
    public partial class AT_TextToSolid_Commands
    {
        /// <summary>
        /// Xử lý chữ có lỗ rỗng (ví dụ: O, A, B, D, P, R, 0, 8, ...)
        /// Bằng cách trừ (BoolSubtract) các Region con nằm trong Region mẹ
        /// </summary>
        private static List<AcadRegion> ProcessRegionsWithHoles(DBObjectCollection rawRegions)
        {
            List<AcadRegion> regionList = new List<AcadRegion>();
            foreach (DBObject obj in rawRegions)
            {
                if (obj is AcadRegion r)
                    regionList.Add(r);
            }

            if (regionList.Count <= 1)
                return regionList;

            // Sắp xếp các region theo diện tích BoundingBox giảm dần (vùng mẹ lớn nhất đứng trước)
            regionList.Sort((a, b) =>
            {
                double areaA = GetRegionExtentsArea(a);
                double areaB = GetRegionExtentsArea(b);
                return areaB.CompareTo(areaA);
            });

            List<AcadRegion> finalRegions = new List<AcadRegion>();
            HashSet<AcadRegion> innerRegions = new HashSet<AcadRegion>();

            for (int i = 0; i < regionList.Count; i++)
            {
                AcadRegion outer = regionList[i];
                if (innerRegions.Contains(outer)) continue;

                Extents3d outerExt = outer.GeometricExtents;

                for (int j = i + 1; j < regionList.Count; j++)
                {
                    AcadRegion inner = regionList[j];
                    if (innerRegions.Contains(inner)) continue;

                    Extents3d innerExt = inner.GeometricExtents;

                    // Nếu inner nằm hoàn toàn bên trong outer
                    if (IsExtentsInside(innerExt, outerExt))
                    {
                        try
                        {
                            outer.BooleanOperation(BooleanOperationType.BoolSubtract, inner);
                            innerRegions.Add(inner);
                        }
                        catch
                        {
                            // Nếu lỗi boolean thì bỏ qua
                        }
                    }
                }

                finalRegions.Add(outer);
            }

            // Dispose các inner regions đã bị trừ vào outer
            foreach (AcadRegion inReg in innerRegions)
            {
                try { inReg.Dispose(); } catch { }
            }

            return finalRegions;
        }

        private static double GetRegionExtentsArea(AcadRegion r)
        {
            try
            {
                Extents3d ext = r.GeometricExtents;
                return Math.Abs((ext.MaxPoint.X - ext.MinPoint.X) * (ext.MaxPoint.Y - ext.MinPoint.Y));
            }
            catch
            {
                return 0;
            }
        }

        private static bool IsExtentsInside(Extents3d inner, Extents3d outer)
        {
            double tol = 1e-4;
            return inner.MinPoint.X >= outer.MinPoint.X - tol &&
                   inner.MaxPoint.X <= outer.MaxPoint.X + tol &&
                   inner.MinPoint.Y >= outer.MinPoint.Y - tol &&
                   inner.MaxPoint.Y <= outer.MaxPoint.Y + tol;
        }

        /// <summary>
        /// Tạo 3D Solid từ các curves bằng cách extruding Region
        /// </summary>
        private static bool Create3DSolidFromCurves(List<ObjectId> curveIds, Database db, Editor ed,
            string layer, bool useCustomColor, AcadColor? solidColor, AcadColor originalColor, double extrusionHeight, out int solidCount)
        {
            solidCount = 0;
            using (Transaction tr = db.TransactionManager.StartTransaction())
            {
                try
                {
                    BlockTable bt = (BlockTable)tr.GetObject(db.BlockTableId, OpenMode.ForRead);
                    BlockTableRecord btr = (BlockTableRecord)tr.GetObject(bt[BlockTableRecord.ModelSpace], OpenMode.ForWrite);

                    // Thu thập tất cả các curves
                    DBObjectCollection curves = new DBObjectCollection();
                    foreach (ObjectId id in curveIds)
                    {
                        try
                        {
                            Entity ent = (Entity)tr.GetObject(id, OpenMode.ForRead);
                            if (ent is Curve curve)
                            {
                                curves.Add(curve);
                            }
                        }
                        catch { }
                    }

                    if (curves.Count == 0)
                    {
                        tr.Abort();
                        return false;
                    }

                    // Tạo Region từ các curves
                    DBObjectCollection rawRegions = new DBObjectCollection();
                    try
                    {
                        rawRegions = AcadRegion.CreateFromCurves(curves);
                    }
                    catch { }

                    if (rawRegions.Count > 0)
                    {
                        // Xử lý trừ lỗ rỗng
                        List<AcadRegion> processedRegions = ProcessRegionsWithHoles(rawRegions);

                        foreach (AcadRegion region in processedRegions)
                        {
                            try
                            {
                                Solid3d solid = new Solid3d();
                                solid.SetDatabaseDefaults();
                                solid.Layer = layer;

                                if (useCustomColor && solidColor != null)
                                    solid.Color = solidColor;
                                else
                                    solid.Color = originalColor;

                                // Extrude region theo chiều cao
                                solid.Extrude(region, extrusionHeight, 0.0);

                                btr.AppendEntity(solid);
                                tr.AddNewlyCreatedDBObject(solid, true);

                                solidCount++;
                            }
                            catch (System.Exception ex)
                            {
                                ed.WriteMessage($"\n  Lỗi extrude: {ex.Message}");
                            }
                            finally
                            {
                                try { region.Dispose(); } catch { }
                            }
                        }

                        tr.Commit();
                        return solidCount > 0;
                    }
                    else
                    {
                        // Fallback: Tìm closed polylines
                        foreach (ObjectId id in curveIds)
                        {
                            try
                            {
                                Entity ent = (Entity)tr.GetObject(id, OpenMode.ForRead);
                                Curve closedCurve = null;

                                if (ent is Polyline pline && pline.Closed)
                                    closedCurve = pline;
                                else if (ent is Circle || ent is Ellipse)
                                    closedCurve = ent as Curve;

                                if (closedCurve != null)
                                {
                                    DBObjectCollection singleCurve = new DBObjectCollection();
                                    singleCurve.Add(closedCurve);

                                    DBObjectCollection singleRegion = AcadRegion.CreateFromCurves(singleCurve);

                                    if (singleRegion.Count > 0 && singleRegion[0] is AcadRegion reg)
                                    {
                                        Solid3d solid = new Solid3d();
                                        solid.SetDatabaseDefaults();
                                        solid.Layer = layer;

                                        if (useCustomColor && solidColor != null)
                                            solid.Color = solidColor;
                                        else
                                            solid.Color = originalColor;

                                        solid.Extrude(reg, extrusionHeight, 0.0);

                                        btr.AppendEntity(solid);
                                        tr.AddNewlyCreatedDBObject(solid, true);

                                        reg.Dispose();
                                        solidCount++;
                                    }
                                }
                            }
                            catch { }
                        }

                        if (solidCount > 0)
                        {
                            tr.Commit();
                            return true;
                        }

                        tr.Abort();
                        return false;
                    }
                }
                catch (System.Exception ex)
                {
                    ed.WriteMessage($"\n  Lỗi tạo 3D Solid: {ex.Message}");
                    tr.Abort();
                    return false;
                }
            }
        }

        /// <summary>
        /// Xử lý các đường nét rời (Lines, Arcs...) để tạo Region và Hatch
        /// </summary>
        private static int ProcessUnclosedCurvesToHatch(List<ObjectId> unclosedCurveIds, Database db, Editor ed,
            bool useCustomColor, AcadColor? customColor, List<ObjectId> processedCurveIds)
        {
            int count = 0;
            using (Transaction tr = db.TransactionManager.StartTransaction())
            {
                try
                {
                    BlockTableRecord btr = (BlockTableRecord)tr.GetObject(db.CurrentSpaceId, OpenMode.ForWrite);

                    DBObjectCollection curves = new DBObjectCollection();
                    foreach (ObjectId id in unclosedCurveIds)
                    {
                        try
                        {
                            Entity ent = (Entity)tr.GetObject(id, OpenMode.ForRead);
                            if (ent is Curve c) curves.Add(c);
                        }
                        catch { }
                    }

                    if (curves.Count > 0)
                    {
                        DBObjectCollection regions = new DBObjectCollection();
                        try
                        {
                            regions = AcadRegion.CreateFromCurves(curves);
                        }
                        catch { }

                        foreach (DBObject obj in regions)
                        {
                            if (obj is AcadRegion region)
                            {
                                try
                                {
                                    Hatch hatch = new Hatch();
                                    hatch.SetDatabaseDefaults();
                                    hatch.Layer = region.Layer;
                                    if (useCustomColor && customColor != null)
                                        hatch.Color = customColor;

                                    ObjectId regId = btr.AppendEntity(region);
                                    tr.AddNewlyCreatedDBObject(region, true);

                                    ObjectId hatchId = btr.AppendEntity(hatch);
                                    tr.AddNewlyCreatedDBObject(hatch, true);

                                    hatch.PatternScale = 1.0;
                                    hatch.SetHatchPattern(HatchPatternType.PreDefined, "SOLID");
                                    hatch.Associative = false;

                                    ObjectIdCollection boundaries = new ObjectIdCollection { regId };
                                    hatch.AppendLoop(HatchLoopTypes.Default, boundaries);
                                    hatch.EvaluateHatch(true);
                                    count++;

                                    region.Erase();
                                }
                                catch
                                {
                                    try { region.Dispose(); } catch { }
                                }
                            }
                        }

                        if (count > 0)
                        {
                            ed.WriteMessage("\nGiữ nét rời nguồn: chưa xác định chắc chắn từng nét đã được Region sử dụng.");
                        }
                    }
                    tr.Commit();
                }
                catch
                {
                    tr.Abort();
                }
            }
            return count;
        }

        /// <summary>
        /// Xử lý các đường nét rời (Lines, Arcs...) để tạo Region và Extrude thành 3D Solid
        /// </summary>
        private static int ProcessUnclosedCurvesTo3DSolid(List<ObjectId> unclosedCurveIds, Database db, Editor ed,
            double extrusionHeight, bool useCustomColor, AcadColor? customColor, List<ObjectId> processedCurveIds)
        {
            int count = 0;
            using (Transaction tr = db.TransactionManager.StartTransaction())
            {
                try
                {
                    BlockTableRecord btr = (BlockTableRecord)tr.GetObject(db.CurrentSpaceId, OpenMode.ForWrite);

                    DBObjectCollection curves = new DBObjectCollection();
                    foreach (ObjectId id in unclosedCurveIds)
                    {
                        try
                        {
                            Entity ent = (Entity)tr.GetObject(id, OpenMode.ForRead);
                            if (ent is Curve c) curves.Add(c);
                        }
                        catch { }
                    }

                    if (curves.Count > 0)
                    {
                        DBObjectCollection regions = new DBObjectCollection();
                        try
                        {
                            regions = AcadRegion.CreateFromCurves(curves);
                        }
                        catch { }

                        foreach (DBObject obj in regions)
                        {
                            if (obj is AcadRegion region)
                            {
                                try
                                {
                                    Solid3d solid = new Solid3d();
                                    solid.SetDatabaseDefaults();
                                    solid.Layer = region.Layer;
                                    if (useCustomColor && customColor != null)
                                        solid.Color = customColor;

                                    solid.Extrude(region, extrusionHeight, 0.0);
                                    btr.AppendEntity(solid);
                                    tr.AddNewlyCreatedDBObject(solid, true);
                                    count++;
                                }
                                catch { }
                                finally
                                {
                                    try { region.Dispose(); } catch { }
                                }
                            }
                        }

                        if (count > 0)
                        {
                            ed.WriteMessage("\nGiữ nét rời nguồn: chưa xác định chắc chắn từng nét đã được Region sử dụng.");
                        }
                    }
                    tr.Commit();
                }
                catch
                {
                    tr.Abort();
                }
            }
            return count;
        }
    }
}
