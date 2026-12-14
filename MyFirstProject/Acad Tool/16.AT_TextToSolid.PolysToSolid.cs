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
        /// Xử lý tạo Solid Hatch hàng loạt cho danh sách Curves/Polylines với hiệu năng cao và độ tin cậy tuyệt đối
        /// </summary>
        private static int ProcessPolylinesToHatchBatch(List<ObjectId> curveIds, Database db, Editor ed,
            bool useCustomColor, AcadColor? customColor, List<ObjectId> processedCurveIds)
        {
            int totalCreated = 0;
            List<PolyBoundaryNode> closedNodes = new List<PolyBoundaryNode>();
            List<ObjectId> unclosedCurveIds = new List<ObjectId>();

            // Bước 1: Quét và phân loại đối tượng, trích xuất hình học
            using (Transaction tr = db.TransactionManager.StartTransaction())
            {
                foreach (ObjectId id in curveIds)
                {
                    try
                    {
                        Entity ent = (Entity)tr.GetObject(id, OpenMode.ForRead);
                        if (ent is Curve curve)
                        {
                            // Đảm bảo polyline khép kín nếu đỉnh đầu trùng đỉnh cuối
                            if (curve is Polyline pline)
                            {
                                if (!pline.Closed && pline.NumberOfVertices >= 3 && pline.StartPoint.DistanceTo(pline.EndPoint) < 1e-4)
                                {
                                    pline.UpgradeOpen();
                                    pline.Closed = true;
                                }
                            }

                            if (IsCurveClosed(curve))
                            {
                                Extents3d ext = curve.GeometricExtents;
                                List<Point2d> poly = SampleCurveToPolygon(curve);
                                double area = CalculatePolygonArea(poly);
                                if (area <= 1e-6)
                                {
                                    area = Math.Abs((ext.MaxPoint.X - ext.MinPoint.X) * (ext.MaxPoint.Y - ext.MinPoint.Y));
                                }

                                Point2d samplePt = poly.Count > 0 ? poly[0] : new Point2d(ext.MinPoint.X, ext.MinPoint.Y);
                                if (poly.Count >= 3)
                                {
                                    double cx = 0, cy = 0;
                                    foreach (var p in poly) { cx += p.X; cy += p.Y; }
                                    Point2d centroid = new Point2d(cx / poly.Count, cy / poly.Count);
                                    if (IsPointInPolygon(centroid, poly))
                                        samplePt = centroid;
                                }

                                Vector3d normal = Vector3d.ZAxis;
                                double elev = 0.0;
                                try
                                {
                                    if (curve is Polyline pl) { normal = pl.Normal; elev = pl.Elevation; }
                                    else if (curve is Polyline2d p2) { normal = p2.Normal; elev = p2.Elevation; }
                                    else if (curve is Circle c) { normal = c.Normal; }
                                }
                                catch { }

                                closedNodes.Add(new PolyBoundaryNode
                                {
                                    Id = id,
                                    Layer = ent.Layer,
                                    Color = ent.Color,
                                    Extents = ext,
                                    Area = area,
                                    Polygon = poly,
                                    SamplePoint = samplePt,
                                    Normal = normal,
                                    Elevation = elev,
                                    Depth = 0
                                });
                            }
                            else
                            {
                                unclosedCurveIds.Add(id);
                            }
                        }
                    }
                    catch { }
                }
                tr.Commit();
            }

            // Bước 2: Xây dựng cấu trúc lồng nhau (islands/holes) bằng Point-in-Polygon & Spatial Grid
            List<PolyBoundaryNode> rootNodes = BuildBoundaryHierarchy(closedNodes);

            // Bước 3: Tạo Hatch hàng loạt theo batch 200
            ProgressMeter? pm = null;
            try
            {
                pm = new ProgressMeter();
                pm.Start("Đang tạo Solid Hatch...");
                pm.SetLimit(rootNodes.Count);
            }
            catch { pm = null; }

            int batchSize = 200;
            for (int i = 0; i < rootNodes.Count; i += batchSize)
            {
                int currentBatchCount = Math.Min(batchSize, rootNodes.Count - i);
                using (Transaction tr = db.TransactionManager.StartTransaction())
                {
                    BlockTableRecord btr = (BlockTableRecord)tr.GetObject(db.CurrentSpaceId, OpenMode.ForWrite);

                    for (int j = i; j < i + currentBatchCount; j++)
                    {
                        pm?.MeterProgress();
                        PolyBoundaryNode root = rootNodes[j];
                        using Transaction rootTr = db.TransactionManager.StartTransaction();
                        bool created = false;

                        // Tầng 1: Thử tạo Hatch phức hợp (Root + Holes)
                        if (root.Holes.Count > 0)
                        {
                            try
                            {
                                Hatch hatch = new Hatch();
                                hatch.SetDatabaseDefaults();
                                hatch.Layer = root.Layer;
                                hatch.Color = (useCustomColor && customColor != null) ? customColor : root.Color;
                                hatch.Normal = root.Normal;
                                hatch.Elevation = root.Elevation;

                                btr.AppendEntity(hatch);
                                rootTr.AddNewlyCreatedDBObject(hatch, true);

                                hatch.SetHatchPattern(HatchPatternType.PreDefined, "SOLID");
                                hatch.Associative = false;

                                ObjectIdCollection outerLoop = new ObjectIdCollection { root.Id };
                                hatch.AppendLoop(HatchLoopTypes.External, outerLoop);

                                foreach (var hole in root.Holes)
                                {
                                    ObjectIdCollection holeLoop = new ObjectIdCollection { hole.Id };
                                    hatch.AppendLoop(HatchLoopTypes.Default, holeLoop);
                                }

                                hatch.EvaluateHatch(true);
                                totalCreated++;
                                created = true;

                                processedCurveIds.Add(root.Id);
                                foreach (var hole in root.Holes)
                                {
                                    processedCurveIds.Add(hole.Id);
                                }
                            }
                            catch { }
                        }

                        if (!created && root.Holes.Count > 0)
                        {
                            ed.WriteMessage("\nKhông tạo được Hatch đầy đủ lỗ; giữ nguyên nhóm nguồn.");
                            continue;
                        }
                        // Tầng 2: Fallback tạo hatch đơn lẻ cho root nếu không có holes hoặc hatch phức hợp lỗi
                        if (!created)
                        {
                            try
                            {
                                Hatch singleHatch = new Hatch();
                                singleHatch.SetDatabaseDefaults();
                                singleHatch.Layer = root.Layer;
                                singleHatch.Color = (useCustomColor && customColor != null) ? customColor : root.Color;
                                singleHatch.Normal = root.Normal;
                                singleHatch.Elevation = root.Elevation;

                                btr.AppendEntity(singleHatch);
                                rootTr.AddNewlyCreatedDBObject(singleHatch, true);

                                singleHatch.SetHatchPattern(HatchPatternType.PreDefined, "SOLID");
                                singleHatch.Associative = false;

                                ObjectIdCollection loop = new ObjectIdCollection { root.Id };
                                singleHatch.AppendLoop(HatchLoopTypes.Default, loop);
                                singleHatch.EvaluateHatch(true);

                                totalCreated++;
                                processedCurveIds.Add(root.Id);
                                created = true;
                            }
                            catch
                            {
                                // Tầng 3: Fallback qua Region nếu AppendLoop với entity thất bại
                                try
                                {
                                    Entity ent = (Entity)rootTr.GetObject(root.Id, OpenMode.ForRead);
                                    DBObjectCollection coll = new DBObjectCollection { ent };
                                    DBObjectCollection regColl = AcadRegion.CreateFromCurves(coll);
                                    if (regColl.Count > 0 && regColl[0] is AcadRegion reg)
                                    {
                                        ObjectId regId = btr.AppendEntity(reg);
                                        rootTr.AddNewlyCreatedDBObject(reg, true);

                                        Hatch regHatch = new Hatch();
                                        regHatch.SetDatabaseDefaults();
                                        regHatch.Layer = root.Layer;
                                        regHatch.Color = (useCustomColor && customColor != null) ? customColor : root.Color;

                                        btr.AppendEntity(regHatch);
                                        rootTr.AddNewlyCreatedDBObject(regHatch, true);

                                        regHatch.SetHatchPattern(HatchPatternType.PreDefined, "SOLID");
                                        regHatch.Associative = false;

                                        ObjectIdCollection regLoop = new ObjectIdCollection { regId };
                                        regHatch.AppendLoop(HatchLoopTypes.Default, regLoop);
                                        regHatch.EvaluateHatch(true);

                                        reg.Erase();
                                        totalCreated++;
                                        processedCurveIds.Add(root.Id);
                                        created = true;
                                    }
                                }
                                catch { }
                            }

                            // Nếu hatch phức hợp thất bại, xử lý từng lỗ con độc lập để KHÔNG BAO GIỜ làm mất đối tượng
                            if (root.Holes.Count > 0)
                            {
                                foreach (var hole in root.Holes)
                                {
                                    try
                                    {
                                        Hatch holeHatch = new Hatch();
                                        holeHatch.SetDatabaseDefaults();
                                        holeHatch.Layer = hole.Layer;
                                        holeHatch.Color = (useCustomColor && customColor != null) ? customColor : hole.Color;
                                        holeHatch.Normal = hole.Normal;
                                        holeHatch.Elevation = hole.Elevation;

                                        btr.AppendEntity(holeHatch);
                                        rootTr.AddNewlyCreatedDBObject(holeHatch, true);

                                        holeHatch.SetHatchPattern(HatchPatternType.PreDefined, "SOLID");
                                        holeHatch.Associative = false;

                                        ObjectIdCollection loop = new ObjectIdCollection { hole.Id };
                                        holeHatch.AppendLoop(HatchLoopTypes.Default, loop);
                                        holeHatch.EvaluateHatch(true);

                                        totalCreated++;
                                        processedCurveIds.Add(hole.Id);
                                    }
                                    catch { }
                                }
                            }
                        }
                        if (created) rootTr.Commit();
                    }

                    tr.Commit();
                }
            }

            try { pm?.Stop(); } catch { }

            // Bước 4: Xử lý các đường hở (Lines, Arcs...) tạo thành chu trình khép kín
            if (unclosedCurveIds.Count > 0)
            {
                int unclosedCreated = ProcessUnclosedCurvesToHatch(unclosedCurveIds, db, ed, useCustomColor, customColor, processedCurveIds);
                totalCreated += unclosedCreated;
            }

            return totalCreated;
        }

        /// <summary>
        /// Lệnh tối ưu: Chuyển đổi hàng loạt Polyline/Curves thành Solid Hatch hoặc 3D Solid
        /// Xử lý mượt mà hàng nghìn đối tượng, tự động đục lỗ lồng nhau và giữ nguyên Layer/Color
        /// </summary>
        [CommandMethod("AT_Polys_To_Solid")]
        public static void AT_PolysToSolid()
        {
            Document doc = Application.DocumentManager.MdiActiveDocument;
            Database db = doc.Database;
            Editor ed = doc.Editor;

            // 1. Chọn các đối tượng đường nét
            TypedValue[] filterList = new TypedValue[]
            {
                new TypedValue((int)DxfCode.Operator, "<OR"),
                new TypedValue((int)DxfCode.Start, "LWPOLYLINE"),
                new TypedValue((int)DxfCode.Start, "POLYLINE"),
                new TypedValue((int)DxfCode.Start, "LINE"),
                new TypedValue((int)DxfCode.Start, "ARC"),
                new TypedValue((int)DxfCode.Start, "CIRCLE"),
                new TypedValue((int)DxfCode.Start, "ELLIPSE"),
                new TypedValue((int)DxfCode.Start, "SPLINE"),
                new TypedValue((int)DxfCode.Operator, "OR>")
            };
            SelectionFilter filter = new SelectionFilter(filterList);

            PromptSelectionOptions opts = new PromptSelectionOptions();
            opts.MessageForAdding = "\nChọn các Polylines/Curves để chuyển thành Solid: ";

            PromptSelectionResult result = ed.GetSelection(opts, filter);
            if (result.Status != PromptStatus.OK || result.Value.Count == 0)
            {
                ed.WriteMessage("\nKhông có đối tượng nào được chọn.");
                return;
            }

            List<ObjectId> curveIds = result.Value.GetObjectIds().Distinct().ToList();
            ed.WriteMessage($"\nĐã chọn {curveIds.Count} đối tượng.");

            // 2. Hỏi kiểu đầu ra: Solid Hatch (2D) hay 3D Solid
            PromptKeywordOptions modeOpts = new PromptKeywordOptions("\nChọn kiểu Solid cần tạo [Hatch-2D/3DSolid] <Hatch>: ");
            modeOpts.Keywords.Add("Hatch");
            modeOpts.Keywords.Add("3DSolid");
            modeOpts.Keywords.Default = "Hatch";
            PromptResult modeResult = ed.GetKeywords(modeOpts);
            if (modeResult.Status != PromptStatus.OK) return;

            bool is3DSolid = modeResult.StringResult == "3DSolid";
            double extrusionHeight = 1.0;

            if (is3DSolid)
            {
                PromptDistanceOptions distOpts = new PromptDistanceOptions("\nNhập chiều cao extrude 3D <1.0>: ");
                distOpts.DefaultValue = 1.0;
                distOpts.AllowZero = false;
                distOpts.AllowNegative = false;
                PromptDoubleResult distRes = ed.GetDistance(distOpts);
                if (distRes.Status == PromptStatus.OK && distRes.Value > 0)
                {
                    extrusionHeight = distRes.Value;
                }
            }

            // 3. Hỏi màu sắc
            PromptKeywordOptions colorOpts = new PromptKeywordOptions("\nSử dụng màu tùy chỉnh? [Yes/No] <No>: ");
            colorOpts.Keywords.Add("Yes");
            colorOpts.Keywords.Add("No");
            colorOpts.Keywords.Default = "No";
            PromptResult colorResult = ed.GetKeywords(colorOpts);

            bool useCustomColor = colorResult.StringResult == "Yes";
            AcadColor? customColor = null;

            if (useCustomColor)
            {
                PromptIntegerOptions colorIndexOpts = new PromptIntegerOptions("\nNhập mã màu ACI color index (1-255) <1>: ");
                colorIndexOpts.LowerLimit = 1;
                colorIndexOpts.UpperLimit = 255;
                colorIndexOpts.DefaultValue = 1;
                PromptIntegerResult colorIndexResult = ed.GetInteger(colorIndexOpts);
                if (colorIndexResult.Status == PromptStatus.OK)
                {
                    customColor = AcadColor.FromColorIndex(ColorMethod.ByAci, (short)colorIndexResult.Value);
                }
            }

            // 4. Thực hiện xử lý hàng loạt bằng engine tối ưu
            ed.WriteMessage($"\n→ Đang phân tích và xử lý {curveIds.Count} đối tượng...");
            int createdCount = 0;
            List<ObjectId> successfullyProcessedCurveIds = new List<ObjectId>();

            if (!is3DSolid)
            {
                createdCount = ProcessPolylinesToHatchBatch(curveIds, db, ed, useCustomColor, customColor, successfullyProcessedCurveIds);
            }
            else
            {
                createdCount = ProcessPolylinesTo3DSolidBatch(curveIds, db, ed, extrusionHeight, useCustomColor, customColor, successfullyProcessedCurveIds);
            }

            if (createdCount > 0)
            {
                string typeName = is3DSolid ? "3D Solid" : "Solid Hatch";
                ed.WriteMessage($"\n✓ Thành công: Đã tạo {createdCount} {typeName} từ {successfullyProcessedCurveIds.Count}/{curveIds.Count} đối tượng!");

                // 5. Hỏi xóa đối tượng gốc
                PromptKeywordOptions deleteOpts = new PromptKeywordOptions("\nXóa các curves/polylines gốc đã xử lý? [Yes/No] <Yes>: ");
                deleteOpts.Keywords.Add("Yes");
                deleteOpts.Keywords.Add("No");
                deleteOpts.Keywords.Default = "Yes";
                PromptResult deleteResult = ed.GetKeywords(deleteOpts);

                if (deleteResult.StringResult == "Yes")
                {
                    using (Transaction tr = db.TransactionManager.StartTransaction())
                    {
                        foreach (ObjectId id in successfullyProcessedCurveIds)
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
                    ed.WriteMessage($"\n✓ Đã xóa {successfullyProcessedCurveIds.Count} đường nét gốc.");
                }
            }
            else
            {
                ed.WriteMessage("\n✗ Không tạo được đối tượng Solid nào từ các đường nét đã chọn.");
            }
        }
    }
}
