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
        /// Bước 2: Tạo hatch / 3D solid từ polylines đã được tạo bởi TXTEXP
        /// Xử lý độc lập theo từng nhóm Text để hỗ trợ chọn nhiều Text cùng lúc
        /// </summary>
        [CommandMethod("AT_Text_To_Solid_Step2")]
        public static void AT_TextToSolid_Step2()
        {
            Document doc = Application.DocumentManager.MdiActiveDocument;
            Database db = doc.Database;
            Editor ed = doc.Editor;

            ed.WriteMessage("\n\n→ Đang xử lý các đối tượng sinh ra từ TXTEXP...");

            if (!ReferenceEquals(_stepDatabase, db))
            {
                ed.WriteMessage("\nBước 2 phải chạy trong đúng bản vẽ của Bước 1. Không thay đổi đối tượng.");
                return;
            }
            if (_beforeHandles.Count == 0 || _textSourceInfos.Count == 0)
            {
                ed.WriteMessage("\n✗ Lỗi: Không có dữ liệu từ Bước 1. Vui lòng chạy lại AT_TextToSolid.");
                ResetState();
                return;
            }

            // Tìm các objects mới được tạo bởi TXTEXP
            List<ObjectId> newCurveIds = new List<ObjectId>();

            using (Transaction tr = db.TransactionManager.StartTransaction())
            {
                BlockTable bt = (BlockTable)tr.GetObject(db.BlockTableId, OpenMode.ForRead);
                BlockTableRecord btr = (BlockTableRecord)tr.GetObject(bt[BlockTableRecord.ModelSpace], OpenMode.ForRead);

                foreach (ObjectId objId in _explodedCurveIds)
                {
                    if (objId.Database == db && objId.IsValid && !objId.IsErased && !_beforeHandles.Contains(objId.Handle.Value))
                    {
                        try
                        {
                            Entity ent = tr.GetObject(objId, OpenMode.ForRead) as Entity;
                            if (ent != null && !ent.IsErased)
                            {
                                if (ent is Polyline || ent is Polyline2d || ent is Line ||
                                    ent is Arc || ent is Spline || ent is Circle || ent is Ellipse)
                                {
                                    newCurveIds.Add(objId);
                                }
                            }
                        }
                        catch { }
                    }
                }
                tr.Commit();
            }

            ed.WriteMessage($"\n  Tìm thấy {newCurveIds.Count} đường nét từ TXTEXP.");

            if (newCurveIds.Count == 0)
            {
                ed.WriteMessage("\n✗ Không tìm thấy polylines. TXTEXP có thể đã thất bại hoặc không có đối tượng nào được explode.");
                ResetState();
                return;
            }

            // Nhóm các curves theo từng Text ban đầu dựa vào vị trí hình học
            Dictionary<TextSourceInfo, List<ObjectId>> textToCurvesMap = new Dictionary<TextSourceInfo, List<ObjectId>>();
            foreach (var textInfo in _textSourceInfos)
            {
                textToCurvesMap[textInfo] = new List<ObjectId>();
            }

            using (Transaction tr = db.TransactionManager.StartTransaction())
            {
                foreach (ObjectId curveId in newCurveIds)
                {
                    try
                    {
                        Entity ent = (Entity)tr.GetObject(curveId, OpenMode.ForRead);
                        Extents3d curveExt = ent.GeometricExtents;
                        Point3d curveCenter = new Point3d(
                            (curveExt.MinPoint.X + curveExt.MaxPoint.X) / 2.0,
                            (curveExt.MinPoint.Y + curveExt.MaxPoint.Y) / 2.0,
                            (curveExt.MinPoint.Z + curveExt.MaxPoint.Z) / 2.0
                        );

                        // Tìm text info phù hợp nhất
                        TextSourceInfo bestMatch = null;
                        double minDistance = double.MaxValue;

                        foreach (var textInfo in _textSourceInfos)
                        {
                            // Mở rộng bounding box của text 30% để bao trọn curve
                            double marginX = Math.Max(0.5, (textInfo.Extents.MaxPoint.X - textInfo.Extents.MinPoint.X) * 0.3);
                            double marginY = Math.Max(0.5, (textInfo.Extents.MaxPoint.Y - textInfo.Extents.MinPoint.Y) * 0.3);

                            bool isInside = (curveCenter.X >= textInfo.Extents.MinPoint.X - marginX &&
                                             curveCenter.X <= textInfo.Extents.MaxPoint.X + marginX &&
                                             curveCenter.Y >= textInfo.Extents.MinPoint.Y - marginY &&
                                             curveCenter.Y <= textInfo.Extents.MaxPoint.Y + marginY);

                            double dist = curveCenter.DistanceTo(textInfo.Center);

                            if (isInside)
                            {
                                if (bestMatch == null || dist < minDistance)
                                {
                                    bestMatch = textInfo;
                                    minDistance = dist;
                                }
                            }
                            else if (bestMatch == null && dist < minDistance)
                            {
                                minDistance = dist;
                            }
                        }

                        // Nếu không nằm trọn trong bbox nào, gán cho text gần nhất
                        if (bestMatch == null)
                        {
                            bestMatch = _textSourceInfos.OrderBy(t => curveCenter.DistanceTo(t.Center)).FirstOrDefault();
                        }

                        if (bestMatch != null)
                        {
                            textToCurvesMap[bestMatch].Add(curveId);
                        }
                    }
                    catch { }
                }
                tr.Commit();
            }

            int totalCreatedCount = 0;
            int processedTextCount = 0;

            var successfullyProcessedIds = new List<ObjectId>();
            // Each closed boundary is recorded only after its complete output succeeds.
            foreach (var kvp in textToCurvesMap)
            {
                TextSourceInfo textInfo = kvp.Key;
                List<ObjectId> curveIds = kvp.Value;
                if (curveIds.Count == 0) continue;
                AcadColor color = _useCustomColor && _solidColor != null ? _solidColor : textInfo.Color;
                int count = _create3DSolid
                    ? ProcessPolylinesTo3DSolidBatch(curveIds, db, ed, _extrusionHeight, true, color, successfullyProcessedIds)
                    : ProcessPolylinesToHatchBatch(curveIds, db, ed, true, color, successfullyProcessedIds);
                if (count > 0)
                {
                    totalCreatedCount += count;
                    processedTextCount++;
                }
            }

            // Preserve ambiguous/open and failed sources; never infer consumption from result count.
            using (Transaction tr = db.TransactionManager.StartTransaction())
            {
                foreach (ObjectId id in successfullyProcessedIds.Distinct())
                {
                    try
                    {
                        Entity ent = (Entity)tr.GetObject(id, OpenMode.ForWrite);
                        if (ent != null && !ent.IsErased)
                            ent.Erase();
                    }
                    catch { }
                }
                tr.Commit();
            }

            if (_create3DSolid)
            {
                ed.WriteMessage($"\n\n✓ Hoàn tất: Đã tạo {totalCreatedCount} 3D Solid từ {processedTextCount}/{_textSourceInfos.Count} đối tượng Text (chiều cao: {_extrusionHeight})!");
            }
            else
            {
                ed.WriteMessage($"\n\n✓ Hoàn tất: Đã tạo {totalCreatedCount} Solid Hatch từ {processedTextCount}/{_textSourceInfos.Count} đối tượng Text!");
            }

            ResetState();
        }

        /// <summary>
        /// Tạo Hatch từ các curves (Line, Arc, Polyline...)
        /// </summary>
        private static bool CreateHatchFromCurves(List<ObjectId> curveIds, Database db, Editor ed,
            string layer, bool useCustomColor, AcadColor? solidColor, AcadColor originalColor, out int hatchCount)
        {
            hatchCount = 0;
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

                    // Thử tạo Region từ các curves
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
                                region.SetDatabaseDefaults();
                                ObjectId regionId = btr.AppendEntity(region);
                                tr.AddNewlyCreatedDBObject(region, true);

                                // Tạo Hatch
                                Hatch hatch = new Hatch();
                                hatch.SetDatabaseDefaults();
                                hatch.Layer = layer;

                                if (useCustomColor && solidColor != null)
                                    hatch.Color = solidColor;
                                else
                                    hatch.Color = originalColor;

                                ObjectId hatchId = btr.AppendEntity(hatch);
                                tr.AddNewlyCreatedDBObject(hatch, true);

                                hatch.PatternScale = 1.0;
                                hatch.SetHatchPattern(HatchPatternType.PreDefined, "SOLID");
                                hatch.Associative = false;

                                ObjectIdCollection boundaries = new ObjectIdCollection();
                                boundaries.Add(regionId);

                                hatch.AppendLoop(HatchLoopTypes.Default, boundaries);
                                hatch.EvaluateHatch(true);
                                hatchCount++;

                                // Xóa region sau khi tạo hatch
                                region.Erase();
                            }
                            catch
                            {
                                try { region.Erase(); } catch { }
                            }
                        }

                        tr.Commit();
                        return hatchCount > 0;
                    }
                    else
                    {
                        // Fallback: Tìm closed polylines/curves và tạo hatch trực tiếp
                        List<ObjectId> closedPolyIds = new List<ObjectId>();
                        foreach (ObjectId id in curveIds)
                        {
                            try
                            {
                                Entity ent = (Entity)tr.GetObject(id, OpenMode.ForRead);
                                if (ent is Curve curve && IsCurveClosed(curve))
                                {
                                    closedPolyIds.Add(id);
                                }
                            }
                            catch { }
                        }

                        if (closedPolyIds.Count > 0)
                        {
                            foreach (ObjectId polyId in closedPolyIds)
                            {
                                try
                                {
                                    Hatch hatch = new Hatch();
                                    hatch.SetDatabaseDefaults();
                                    hatch.Layer = layer;

                                    if (useCustomColor && solidColor != null)
                                        hatch.Color = solidColor;
                                    else
                                        hatch.Color = originalColor;

                                    ObjectId hatchId = btr.AppendEntity(hatch);
                                    tr.AddNewlyCreatedDBObject(hatch, true);

                                    hatch.PatternScale = 1.0;
                                    hatch.SetHatchPattern(HatchPatternType.PreDefined, "SOLID");
                                    hatch.Associative = false;

                                    ObjectIdCollection boundaries = new ObjectIdCollection();
                                    boundaries.Add(polyId);
                                    hatch.AppendLoop(HatchLoopTypes.Default, boundaries);
                                    hatch.EvaluateHatch(true);
                                    hatchCount++;
                                }
                                catch { }
                            }

                            tr.Commit();
                            return hatchCount > 0;
                        }

                        tr.Abort();
                        return false;
                    }
                }
                catch (System.Exception ex)
                {
                    ed.WriteMessage($"\n  Lỗi tạo hatch: {ex.Message}");
                    tr.Abort();
                    return false;
                }
            }
        }
    }
}
