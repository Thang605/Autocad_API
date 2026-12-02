using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;

using Autodesk.AutoCAD.Colors;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Geometry;
using Autodesk.AutoCAD.Runtime;
using Autodesk.Civil.ApplicationServices;
using Autodesk.Civil.DatabaseServices;

using MyFirstProject.Commands.CTT.TaoKhoiDaoDap.Core;
using MyFirstProject.Shared.Cad;
using MyFirstProject.Shared.UI;

using CadColor = Autodesk.AutoCAD.Colors.Color;
using CadDBObject = Autodesk.AutoCAD.DatabaseServices.DBObject;
using CadEntity = Autodesk.AutoCAD.DatabaseServices.Entity;
using CivGridSurface = Autodesk.Civil.DatabaseServices.GridSurface;
using CivSurface = Autodesk.Civil.DatabaseServices.Surface;
using CivTinSurface = Autodesk.Civil.DatabaseServices.TinSurface;

namespace MyFirstProject.Commands.CTT.TaoKhoiDaoDap
{
    /// <summary>
    /// Service điều phối đọc bề mặt TIN/Grid, phân tích Đào/Đắp và sinh khối 3D Solid.
    /// </summary>
    internal static partial class TaoKhoiDaoDapService
    {
        private const double BoundaryArcMidOrdinate = 0.05;
        private const double BoundaryCloseSnapTol = 0.05;

        public static List<NamedObjectItem> GetElevationSurfaces(Database db)
        {
            var items = new List<NamedObjectItem>();
            CivilDocument? civDoc = CivilDocument.GetCivilDocument(db);
            if (civDoc == null) return items;

            using (Transaction tr = db.TransactionManager.StartOpenCloseTransaction())
            {
                foreach (ObjectId id in civDoc.GetSurfaceIds())
                {
                    if (id.IsNull || id.IsErased) continue;
                    if (tr.GetObject(id, OpenMode.ForRead) is not CivSurface surf) continue;
                    if (surf.IsVolumeSurface) continue;
                    if (surf is CivTinSurface || surf is CivGridSurface)
                    {
                        items.Add(new NamedObjectItem(surf.Name, id));
                    }
                }
                tr.Commit();
            }

            return items.OrderBy(x => x.Name, StringComparer.OrdinalIgnoreCase).ToList();
        }

        public static CutFillPreviewStats AnalyzePreview(Database db, TaoKhoiDaoDapOptions options)
        {
            if (!TryLoadInputs(db, options, out List<Tri3D> baseTris, out List<Tri3D> compTris,
                    out List<IReadOnlyList<Pt2>>? boundaries, out string error))
            {
                return new CutFillPreviewStats { Success = false, Message = error };
            }

            CutFillAnalysisResult analysis = CutFillOverlayEngine.Analyze(
                baseTris,
                compTris,
                boundaries,
                options.MinHeightTolerance,
                options.MinVolumeTolerance);

            return new CutFillPreviewStats
            {
                Success = true,
                Message = analysis.OverlapTrianglePairs == 0
                    ? "Hai mặt phẳng không có vùng chồng lấn trong phạm vi đã chọn."
                    : "Đã tính toán xong.",
                CutVolume = analysis.TotalCutVolume,
                FillVolume = analysis.TotalFillVolume,
                CutArea = analysis.TotalCutArea,
                FillArea = analysis.TotalFillArea,
                CutZoneCount = analysis.CutZones.Count,
                FillZoneCount = analysis.FillZones.Count,
                FilteredMicroZoneCount = analysis.FilteredMicroZoneCount,
                FilteredMicroVolume = analysis.FilteredMicroVolume
            };
        }

        public static CutFillExecutionResult Execute(
            Database db,
            Editor ed,
            TaoKhoiDaoDapOptions options,
            Point3d? tableInsertPoint = null)
        {
            Stopwatch sw = Stopwatch.StartNew();
            Stopwatch loadSw = Stopwatch.StartNew();
            if (!TryLoadInputs(db, options, out List<Tri3D> baseTris, out List<Tri3D> compTris,
                    out List<IReadOnlyList<Pt2>>? boundaries, out string error))
            {
                return new CutFillExecutionResult { Success = false, Message = error };
            }
            loadSw.Stop();

            Stopwatch overlaySw = Stopwatch.StartNew();
            CutFillAnalysisResult analysis = CutFillOverlayEngine.Analyze(
                baseTris,
                compTris,
                boundaries,
                options.MinHeightTolerance,
                options.MinVolumeTolerance);
            overlaySw.Stop();

            if (analysis.CutZones.Count == 0 && analysis.FillZones.Count == 0)
            {
                return new CutFillExecutionResult
                {
                    Success = false,
                    Message = "Không phát hiện khối Đào hoặc Đắp nào vượt ngưỡng chiều dày / thể tích tối thiểu trong vùng chồng lấn.",
                    LoadSeconds = loadSw.Elapsed.TotalSeconds,
                    OverlaySeconds = overlaySw.Elapsed.TotalSeconds
                };
            }

            var cutIds = new List<ObjectId>();
            var fillIds = new List<ObjectId>();
            var warnings = new List<string>();
            var telemetry = new PhaseTelemetry();
            int failedChunks = 0;
            int preMergeCutCount = 0;
            int preMergeFillCount = 0;
            int clearedOldCount = 0;
            double actualCutVol = 0.0;
            double actualFillVol = 0.0;
            ObjectId tableId = ObjectId.Null;
            bool cancelledInBuild = false;
            bool cancelledInMerge = false;
            bool mergeTimeLimitReached = false;

            using var pm = new ProgressMeter();
            pm.SetLimit(Math.Max(10, (analysis.CutZones.Count + analysis.FillZones.Count) * 4));
            pm.Start("Đang dựng và ghép các khối 3D Solid Đào/Đắp (nhấn ESC để dừng)...");

            try
            {
                using (Transaction tr = db.TransactionManager.StartTransaction())
                {
                    var layerTable = (LayerTable)tr.GetObject(db.LayerTableId, OpenMode.ForWrite);
                    var bt = (BlockTable)tr.GetObject(db.BlockTableId, OpenMode.ForRead);
                    var modelSpace = (BlockTableRecord)tr.GetObject(bt[BlockTableRecord.ModelSpace], OpenMode.ForWrite);

                    ObjectId cutLayerId = ObjectId.Null;
                    ObjectId fillLayerId = ObjectId.Null;

                    if (options.CreateCutSolids && analysis.CutZones.Count > 0)
                    {
                        cutLayerId = EnsureLayer(db, tr, layerTable, options.CutLayerName, 1, options.EnsureLayerColor);
                    }
                    if (options.CreateFillSolids && analysis.FillZones.Count > 0)
                    {
                        fillLayerId = EnsureLayer(db, tr, layerTable, options.FillLayerName, 3, options.EnsureLayerColor);
                    }

                    if (options.ClearExistingSolidsOnTargetLayers)
                    {
                        var targetLayerIds = new HashSet<ObjectId>();
                        if (!cutLayerId.IsNull) targetLayerIds.Add(cutLayerId);
                        if (!fillLayerId.IsNull) targetLayerIds.Add(fillLayerId);
                        clearedOldCount = ClearSolidsOnLayers(tr, modelSpace, targetLayerIds);
                    }

                    double totalMergeBudgetSec = Math.Max(1.0, options.MaxMergeSeconds);
                    double usedMergeBudgetSec = 0.0;

                    if (!cutLayerId.IsNull)
                    {
                        double cutBudget = !fillLayerId.IsNull ? totalMergeBudgetSec * 0.5 : totalMergeBudgetSec;
                        actualCutVol = BuildAndAppendTypeSolids(
                            db, tr, modelSpace, analysis.CutZones, cutLayerId,
                            options.MaxTrianglesPerChunk, options.MergeMode, options.MaxTrianglesPerMergedSolid, cutBudget,
                            cutIds, warnings, telemetry, ref failedChunks, out preMergeCutCount,
                            out cancelledInBuild, ref cancelledInMerge, ref mergeTimeLimitReached,
                            out double cutMergeSec, pm);
                        usedMergeBudgetSec += cutMergeSec;
                    }

                    if (!cancelledInBuild && !fillLayerId.IsNull)
                    {
                        double remainingSec = Math.Max(1.0, totalMergeBudgetSec - usedMergeBudgetSec);
                        if (!cutLayerId.IsNull && cancelledInMerge) remainingSec = 0.0;
                        actualFillVol = BuildAndAppendTypeSolids(
                            db, tr, modelSpace, analysis.FillZones, fillLayerId,
                            options.MaxTrianglesPerChunk, options.MergeMode, options.MaxTrianglesPerMergedSolid, remainingSec,
                            fillIds, warnings, telemetry, ref failedChunks, out preMergeFillCount,
                            out cancelledInBuild, ref cancelledInMerge, ref mergeTimeLimitReached,
                            out _, pm);
                    }

                    if (cancelledInBuild)
                    {
                        tr.Abort();
                        return new CutFillExecutionResult
                        {
                            Success = false,
                            CancelledByUser = true,
                            Message = "Đã hủy tạo khối 3D Solid theo yêu cầu (nhấn ESC); bản vẽ giữ nguyên.",
                            ElapsedSeconds = sw.Elapsed.TotalSeconds,
                            LoadSeconds = loadSw.Elapsed.TotalSeconds,
                            OverlaySeconds = overlaySw.Elapsed.TotalSeconds,
                            BuildMeshSeconds = telemetry.BuildMeshSeconds,
                            ConvertSolidSeconds = telemetry.ConvertSolidSeconds,
                            MergeSeconds = telemetry.MergeSeconds,
                            AppendSeconds = telemetry.AppendSeconds,
                            ConvertCallCount = telemetry.ConvertCallCount,
                            ConvertFallbackSplitCount = telemetry.ConvertFallbackSplitCount,
                            MaxSingleConvertSeconds = telemetry.MaxSingleConvertSeconds
                        };
                    }

                    var result = new CutFillExecutionResult
                    {
                        Success = cutIds.Count + fillIds.Count > 0,
                        CreatedCutSolidIds = cutIds,
                        CreatedFillSolidIds = fillIds,
                        PreMergeCutSolidCount = preMergeCutCount,
                        PreMergeFillSolidCount = preMergeFillCount,
                        AnalyticalCutVolume = analysis.TotalCutVolume,
                        AnalyticalFillVolume = analysis.TotalFillVolume,
                        ActualSolidCutVolume = actualCutVol,
                        ActualSolidFillVolume = actualFillVol,
                        CutArea = analysis.TotalCutArea,
                        FillArea = analysis.TotalFillArea,
                        CutZoneCount = analysis.CutZones.Count,
                        FillZoneCount = analysis.FillZones.Count,
                        FilteredMicroZoneCount = analysis.FilteredMicroZoneCount,
                        FilteredMicroVolume = analysis.FilteredMicroVolume,
                        ClearedOldSolidCount = clearedOldCount,
                        FailedChunkCount = failedChunks,
                        CancelledByUser = cancelledInMerge,
                        MergeTimeLimitReached = mergeTimeLimitReached,
                        Warnings = warnings,
                        ElapsedSeconds = sw.Elapsed.TotalSeconds
                    };

                    if (options.InsertSummaryTable && tableInsertPoint.HasValue && result.Success)
                    {
                        tableId = InsertVolumeSummaryTable(db, tr, modelSpace, layerTable, tableInsertPoint.Value, options, result);
                    }

                    tr.Commit();
                }
            }
            finally
            {
                pm.Stop();
            }

            if (cancelledInMerge)
            {
                warnings.Add("Người dùng nhấn ESC trong pha ghép khối: đã dừng ghép thêm và giữ nguyên toàn bộ khối đã dựng.");
            }
            if (mergeTimeLimitReached)
            {
                warnings.Add($"Đã chạm giới hạn thời gian ghép ({options.MaxMergeSeconds}s): đã dừng ghép thêm để tránh treo Civil 3D và giữ nguyên đủ 100% khối lượng.");
            }

            sw.Stop();
            var allCreated = new List<ObjectId>(cutIds.Count + fillIds.Count + (tableId.IsNull ? 0 : 1));
            allCreated.AddRange(cutIds);
            allCreated.AddRange(fillIds);
            if (!tableId.IsNull) allCreated.Add(tableId);

            if (options.ZoomAndSelectAfterRun && allCreated.Count > 0)
            {
                SelectionHelper.SelectAndOptionallyZoom(db, ed, allCreated, zoom: true).WriteSummary(ed, "CTT_Tao_Khoi_Dao_Dap_3D_Solid");
            }

            return new CutFillExecutionResult
            {
                Success = allCreated.Count > 0,
                Message = allCreated.Count > 0
                    ? $"Đã tạo {cutIds.Count} khối 3D Solid Đào và {fillIds.Count} khối 3D Solid Đắp ({sw.Elapsed.TotalSeconds:F2}s)."
                    : "Không tạo được khối 3D Solid nào từ các vùng Đào/Đắp.",
                CreatedCutSolidIds = cutIds,
                CreatedFillSolidIds = fillIds,
                PreMergeCutSolidCount = preMergeCutCount,
                PreMergeFillSolidCount = preMergeFillCount,
                AnalyticalCutVolume = analysis.TotalCutVolume,
                AnalyticalFillVolume = analysis.TotalFillVolume,
                ActualSolidCutVolume = actualCutVol,
                ActualSolidFillVolume = actualFillVol,
                CutArea = analysis.TotalCutArea,
                FillArea = analysis.TotalFillArea,
                CutZoneCount = analysis.CutZones.Count,
                FillZoneCount = analysis.FillZones.Count,
                FilteredMicroZoneCount = analysis.FilteredMicroZoneCount,
                FilteredMicroVolume = analysis.FilteredMicroVolume,
                ClearedOldSolidCount = clearedOldCount,
                SummaryTableId = tableId,
                FailedChunkCount = failedChunks,
                CancelledByUser = cancelledInMerge,
                MergeTimeLimitReached = mergeTimeLimitReached,
                Warnings = warnings,
                ElapsedSeconds = sw.Elapsed.TotalSeconds,
                LoadSeconds = loadSw.Elapsed.TotalSeconds,
                OverlaySeconds = overlaySw.Elapsed.TotalSeconds,
                BuildMeshSeconds = telemetry.BuildMeshSeconds,
                ConvertSolidSeconds = telemetry.ConvertSolidSeconds,
                MergeSeconds = telemetry.MergeSeconds,
                AppendSeconds = telemetry.AppendSeconds,
                ConvertCallCount = telemetry.ConvertCallCount,
                ConvertFallbackSplitCount = telemetry.ConvertFallbackSplitCount,
                MaxSingleConvertSeconds = telemetry.MaxSingleConvertSeconds,
                MergeSuccessCount = telemetry.MergeSuccessCount,
                MergeDisjointFastCount = telemetry.MergeDisjointFastCount,
                MergeSkippedByGuardCount = telemetry.MergeSkippedByGuardCount,
                MaxSingleMergeSeconds = telemetry.MaxSingleMergeSeconds
            };
        }

        private static int ClearSolidsOnLayers(Transaction tr, BlockTableRecord modelSpace, HashSet<ObjectId> layerIds)
        {
            if (layerIds.Count == 0) return 0;
            int removed = 0;
            foreach (ObjectId id in modelSpace)
            {
                if (id.IsNull || id.IsErased) continue;
                if (tr.GetObject(id, OpenMode.ForRead) is not Solid3d solid) continue;
                if (!layerIds.Contains(solid.LayerId)) continue;

                solid.UpgradeOpen();
                solid.Erase();
                removed++;
            }
            return removed;
        }

        private static bool TryLoadInputs(
            Database db,
            TaoKhoiDaoDapOptions options,
            out List<Tri3D> baseTris,
            out List<Tri3D> compTris,
            out List<IReadOnlyList<Pt2>>? boundaries,
            out string error)
        {
            baseTris = new List<Tri3D>();
            compTris = new List<Tri3D>();
            boundaries = null;
            error = string.Empty;

            if (!PersistentState.IsAlive(options.BaseSurfaceId, db) || !PersistentState.IsAlive(options.ComparisonSurfaceId, db))
            {
                error = "Mặt phẳng nguồn không hợp lệ hoặc đã bị xóa khỏi bản vẽ.";
                return false;
            }
            if (options.BaseSurfaceId == options.ComparisonSurfaceId)
            {
                error = "Mặt gốc (Base) và mặt so sánh (Comparison) phải là hai mặt phẳng khác nhau.";
                return false;
            }

            baseTris = ExtractSurfaceTriangles(db, options.BaseSurfaceId);
            compTris = ExtractSurfaceTriangles(db, options.ComparisonSurfaceId);

            if (baseTris.Count == 0)
            {
                error = $"Mặt gốc '{options.BaseSurfaceName}' không có tam giác hiển thị nào.";
                return false;
            }
            if (compTris.Count == 0)
            {
                error = $"Mặt so sánh '{options.ComparisonSurfaceName}' không có tam giác hiển thị nào.";
                return false;
            }

            List<ObjectId> aliveBoundaries = PersistentState.FilterAlive(options.BoundaryIds, db);
            if (aliveBoundaries.Count > 0)
            {
                List<IReadOnlyList<Pt2>> extracted = ExtractBoundaryPolygons(db, aliveBoundaries);
                if (extracted.Count == 0)
                {
                    error = "Không đọc được đường bao mặt bằng khép kín hợp lệ nào.";
                    return false;
                }
                boundaries = extracted;
            }

            return true;
        }

        private static List<Tri3D> ExtractSurfaceTriangles(Database db, ObjectId surfaceId)
        {
            var tris = new List<Tri3D>();
            using (Transaction tr = db.TransactionManager.StartOpenCloseTransaction())
            {
                CadDBObject obj = tr.GetObject(surfaceId, OpenMode.ForRead);
                if (obj is CivTinSurface tin)
                {
                    foreach (TinSurfaceTriangle? t in tin.GetTriangles(false))
                    {
                        if (t == null || !t.IsVisible) continue;
                        AddTri(tris, t.Vertex1.Location, t.Vertex2.Location, t.Vertex3.Location);
                    }
                }
                else if (obj is CivGridSurface grid)
                {
                    foreach (GridSurfaceCell? cell in grid.GetCells(false))
                    {
                        if (cell == null) continue;
                        try
                        {
                            Point3d bl = cell.BottomLeftVertex.Location;
                            Point3d br = cell.BottomRightVertex.Location;
                            Point3d trP = cell.TopRightVertex.Location;
                            Point3d tl = cell.TopLeftVertex.Location;
                            AddTri(tris, bl, br, trP);
                            AddTri(tris, bl, trP, tl);
                        }
                        catch { }
                    }
                }
                tr.Commit();
            }
            return tris;
        }

        private static void AddTri(List<Tri3D> list, Point3d a, Point3d b, Point3d c)
        {
            if (Tri3D.TryCreate(
                new Pt3(a.X, a.Y, a.Z),
                new Pt3(b.X, b.Y, b.Z),
                new Pt3(c.X, c.Y, c.Z),
                out Tri3D tri))
            {
                list.Add(tri);
            }
        }

        private static List<IReadOnlyList<Pt2>> ExtractBoundaryPolygons(Database db, List<ObjectId> boundaryIds)
        {
            var rings = new List<IReadOnlyList<Pt2>>();
            using (Transaction tr = db.TransactionManager.StartOpenCloseTransaction())
            {
                foreach (ObjectId id in boundaryIds)
                {
                    if (tr.GetObject(id, OpenMode.ForRead) is not CadEntity ent) continue;
                    List<Pt2>? ring = ent switch
                    {
                        Polyline pl => ExtractFromLwPolyline(pl),
                        Polyline2d p2 => ExtractFromPolyline2d(tr, p2),
                        Polyline3d p3 => ExtractFromPolyline3d(tr, p3),
                        Circle cir => ExtractFromCircle(cir),
                        Ellipse el => ExtractFromEllipse(el),
                        _ => null
                    };
                    if (ring != null && ring.Count >= 3) rings.Add(ring);
                }
                tr.Commit();
            }
            return rings;
        }

        private static List<Pt2>? ExtractFromLwPolyline(Polyline pl)
        {
            int n = pl.NumberOfVertices;
            if (n < 3) return null;

            var pts = new List<Pt2>(n * 2);
            for (int i = 0; i < n; i++)
            {
                Point2d p = pl.GetPoint2dAt(i);
                pts.Add(new Pt2(p.X, p.Y));

                if (i == n - 1 && !pl.Closed) continue;
                if (pl.GetSegmentType(i) == SegmentType.Arc)
                {
                    CircularArc2d arc = pl.GetArcSegment2dAt(i);
                    double sweep = Math.Abs(arc.EndAngle - arc.StartAngle);
                    if (sweep > Math.PI * 2.0) sweep %= Math.PI * 2.0;
                    int segs = ComputeArcSegments(arc.Radius, sweep);
                    for (int s = 1; s < segs; s++)
                    {
                        double param = arc.StartAngle + (arc.IsClockWise ? -1.0 : 1.0) * sweep * ((double)s / segs);
                        Point2d ap = arc.EvaluatePoint(param);
                        pts.Add(new Pt2(ap.X, ap.Y));
                    }
                }
            }

            return IsClosedEnough(pts, pl.Closed) ? pts : null;
        }

        private static List<Pt2>? ExtractFromPolyline2d(Transaction tr, Polyline2d pl)
        {
            var pts = new List<Pt2>();
            foreach (ObjectId vId in pl)
            {
                if (tr.GetObject(vId, OpenMode.ForRead) is Vertex2d v)
                {
                    pts.Add(new Pt2(v.Position.X, v.Position.Y));
                }
            }
            return IsClosedEnough(pts, pl.Closed) ? pts : null;
        }

        private static List<Pt2>? ExtractFromPolyline3d(Transaction tr, Polyline3d pl)
        {
            var pts = new List<Pt2>();
            foreach (ObjectId vId in pl)
            {
                if (tr.GetObject(vId, OpenMode.ForRead) is PolylineVertex3d v)
                {
                    pts.Add(new Pt2(v.Position.X, v.Position.Y));
                }
            }
            return IsClosedEnough(pts, pl.Closed) ? pts : null;
        }

        private static List<Pt2> ExtractFromCircle(Circle cir)
        {
            int segs = ComputeArcSegments(cir.Radius, Math.PI * 2.0);
            var pts = new List<Pt2>(segs);
            for (int i = 0; i < segs; i++)
            {
                double ang = (Math.PI * 2.0 * i) / segs;
                pts.Add(new Pt2(cir.Center.X + cir.Radius * Math.Cos(ang), cir.Center.Y + cir.Radius * Math.Sin(ang)));
            }
            return pts;
        }

        private static List<Pt2>? ExtractFromEllipse(Ellipse el)
        {
            if (!el.Closed) return null;
            const int segs = 64;
            var pts = new List<Pt2>(segs);
            double span = el.EndParam - el.StartParam;
            for (int i = 0; i < segs; i++)
            {
                Point3d p = el.GetPointAtParameter(el.StartParam + span * i / segs);
                pts.Add(new Pt2(p.X, p.Y));
            }
            return pts;
        }

        private static int ComputeArcSegments(double radius, double sweepRad)
        {
            if (radius <= 1e-4 || sweepRad <= 1e-4) return 4;
            double cosHalf = Math.Clamp(1.0 - BoundaryArcMidOrdinate / radius, -1.0, 1.0);
            double maxStep = Math.Max(0.05, 2.0 * Math.Acos(cosHalf));
            return Math.Clamp((int)Math.Ceiling(sweepRad / maxStep), 4, 64);
        }

        private static bool IsClosedEnough(List<Pt2> pts, bool closedFlag)
        {
            if (pts.Count < 3) return false;
            if (closedFlag) return true;
            double dx = pts[0].X - pts[pts.Count - 1].X;
            double dy = pts[0].Y - pts[pts.Count - 1].Y;
            return (dx * dx + dy * dy) <= BoundaryCloseSnapTol * BoundaryCloseSnapTol;
        }

        private static ObjectId EnsureLayer(
            Database db,
            Transaction tr,
            LayerTable layerTable,
            string rawName,
            short aciColor,
            bool updateExistingColor)
        {
            string layerName = string.IsNullOrWhiteSpace(rawName) ? "0" : rawName.Trim();
            try
            {
                SymbolUtilityServices.ValidateSymbolName(layerName, false);
            }
            catch
            {
                layerName = "DAO_DAP_3D_SOLID";
            }

            if (layerTable.Has(layerName))
            {
                ObjectId id = layerTable[layerName];
                if (tr.GetObject(id, OpenMode.ForWrite) is LayerTableRecord ltr)
                {
                    if (ltr.IsLocked) ltr.IsLocked = false;
                    if (ltr.IsOff) ltr.IsOff = false;
                    if (ltr.IsFrozen) { try { ltr.IsFrozen = false; } catch { } }
                    if (updateExistingColor && !string.Equals(layerName, "0", StringComparison.Ordinal))
                    {
                        ltr.Color = CadColor.FromColorIndex(ColorMethod.ByAci, aciColor);
                    }
                }
                return id;
            }

            var newLayer = new LayerTableRecord
            {
                Name = layerName,
                Color = CadColor.FromColorIndex(ColorMethod.ByAci, aciColor)
            };
            ObjectId newId = layerTable.Add(newLayer);
            tr.AddNewlyCreatedDBObject(newLayer, true);
            return newId;
        }
    }
}
