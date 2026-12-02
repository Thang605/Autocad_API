using System;
using System.Collections.Generic;

namespace MyFirstProject.Commands.CTT.TaoKhoiDaoDap.Core
{
    /// <summary>
    /// Bộ xử lý chồng xếp 2D chính xác giữa 2 bề mặt tam giác (và đa giác đường bao tùy chọn),
    /// tách theo đường đồng mức chênh cao 0, sửa T-junction và phân vùng Đào/Đắp liên thông.
    /// </summary>
    public static partial class CutFillOverlayEngine
    {
        private const double WeldEps = 2e-4; // 0.2 mm
        private const double WeldEpsSq = WeldEps * WeldEps;
        private const double MinPolyArea2D = 1e-6;
        private const double ZeroSnapEps = 1e-5;
        private const double TJunctionTol = 2e-4;

        private readonly struct TriBox
        {
            public readonly double MinX;
            public readonly double MinY;
            public readonly double MaxX;
            public readonly double MaxY;

            public TriBox(double minX, double minY, double maxX, double maxY)
            {
                MinX = minX;
                MinY = minY;
                MaxX = maxX;
                MaxY = maxY;
            }
        }

        private sealed class SpatialBoxGrid2D
        {
            private readonly Dictionary<(int, int), List<int>> _cells = new Dictionary<(int, int), List<int>>();
            private readonly double _cellSize;
            private readonly double _minX, _minY, _maxX, _maxY;

            public SpatialBoxGrid2D(IReadOnlyList<TriBox> boxes)
            {
                if (boxes.Count == 0)
                {
                    _cellSize = 10.0;
                    _minX = _minY = 0.0;
                    _maxX = _maxY = -1.0;
                    return;
                }

                double gMinX = double.MaxValue, gMinY = double.MaxValue;
                double gMaxX = double.MinValue, gMaxY = double.MinValue;
                double spanSum = 0.0;

                for (int i = 0; i < boxes.Count; i++)
                {
                    TriBox b = boxes[i];
                    if (b.MinX < gMinX) gMinX = b.MinX;
                    if (b.MinY < gMinY) gMinY = b.MinY;
                    if (b.MaxX > gMaxX) gMaxX = b.MaxX;
                    if (b.MaxY > gMaxY) gMaxY = b.MaxY;
                    spanSum += (b.MaxX - b.MinX) + (b.MaxY - b.MinY);
                }

                _minX = gMinX;
                _minY = gMinY;
                _maxX = gMaxX;
                _maxY = gMaxY;
                _cellSize = Math.Max(1.0, (spanSum / (2.0 * boxes.Count)) * 2.0);

                for (int i = 0; i < boxes.Count; i++)
                {
                    TriBox b = boxes[i];
                    int x0 = (int)Math.Floor((b.MinX - 1e-4) / _cellSize);
                    int x1 = (int)Math.Floor((b.MaxX + 1e-4) / _cellSize);
                    int y0 = (int)Math.Floor((b.MinY - 1e-4) / _cellSize);
                    int y1 = (int)Math.Floor((b.MaxY + 1e-4) / _cellSize);

                    for (int gx = x0; gx <= x1; gx++)
                    {
                        for (int gy = y0; gy <= y1; gy++)
                        {
                            var key = (gx, gy);
                            if (!_cells.TryGetValue(key, out var list))
                            {
                                list = new List<int>(4);
                                _cells[key] = list;
                            }
                            list.Add(i);
                        }
                    }
                }
            }

            public void Query(double minX, double minY, double maxX, double maxY, List<int> results, HashSet<int> visitedStamp)
            {
                results.Clear();
                visitedStamp.Clear();
                if (maxX < _minX - 1e-4 || minX > _maxX + 1e-4 || maxY < _minY - 1e-4 || minY > _maxY + 1e-4)
                    return;

                int x0 = (int)Math.Floor((minX - 1e-4) / _cellSize);
                int x1 = (int)Math.Floor((maxX + 1e-4) / _cellSize);
                int y0 = (int)Math.Floor((minY - 1e-4) / _cellSize);
                int y1 = (int)Math.Floor((maxY + 1e-4) / _cellSize);

                for (int gx = x0; gx <= x1; gx++)
                {
                    for (int gy = y0; gy <= y1; gy++)
                    {
                        if (!_cells.TryGetValue((gx, gy), out var list)) continue;
                        for (int i = 0; i < list.Count; i++)
                        {
                            int id = list[i];
                            if (visitedStamp.Add(id)) results.Add(id);
                        }
                    }
                }
            }
        }

        private sealed class ZoneAccumulator
        {
            public readonly List<PrismVertex> Vertices = new List<PrismVertex>();
            public readonly List<PrismTri> Triangles = new List<PrismTri>();
            private readonly Dictionary<(int, int), List<int>> _vertexGrid = new Dictionary<(int, int), List<int>>();

            public void AddConvexPolygon(IReadOnlyList<OverlayVertex> poly, bool isCut, double cellMinHeight)
            {
                if (poly.Count < 3) return;
                if (PolygonClipper2D.ComputePolygonArea2D(poly) <= MinPolyArea2D) return;

                double maxH = 0.0;
                for (int i = 0; i < poly.Count; i++)
                {
                    double h = isCut ? (poly[i].ZBase - poly[i].ZComp) : (poly[i].ZComp - poly[i].ZBase);
                    if (h > maxH) maxH = h;
                }
                if (maxH <= cellMinHeight) return;

                var ring = new List<int>(poly.Count);
                for (int i = 0; i < poly.Count; i++)
                {
                    OverlayVertex ov = poly[i];
                    double zTop = isCut ? Math.Max(ov.ZBase, ov.ZComp) : Math.Max(ov.ZComp, ov.ZBase);
                    double zBot = isCut ? Math.Min(ov.ZBase, ov.ZComp) : Math.Min(ov.ZComp, ov.ZBase);
                    int idx = GetOrAddVertex(ov.X, ov.Y, zTop, zBot);
                    if (ring.Count == 0 || ring[ring.Count - 1] != idx)
                    {
                        ring.Add(idx);
                    }
                }
                if (ring.Count > 1 && ring[0] == ring[ring.Count - 1])
                {
                    ring.RemoveAt(ring.Count - 1);
                }
                if (ring.Count < 3) return;

                double signedArea2 = 0.0;
                for (int i = 0; i < ring.Count; i++)
                {
                    PrismVertex a = Vertices[ring[i]];
                    PrismVertex b = Vertices[ring[(i + 1) % ring.Count]];
                    signedArea2 += a.X * b.Y - b.X * a.Y;
                }
                if (signedArea2 <= 1e-9) return;

                int pivot = FindNonDegeneratePivot(ring);
                if (pivot >= 0)
                {
                    int m = ring.Count;
                    for (int k = 1; k + 1 < m; k++)
                    {
                        int i0 = ring[pivot];
                        int i1 = ring[(pivot + k) % m];
                        int i2 = ring[(pivot + k + 1) % m];
                        TryAddCcwTriangle(i0, i1, i2);
                    }
                    return;
                }

                // Không có đỉnh nào tránh được cạnh thẳng hàng -> chèn điểm tâm để bảo toàn mọi cạnh biên.
                double sx = 0.0, sy = 0.0, szTop = 0.0, szBot = 0.0;
                for (int i = 0; i < ring.Count; i++)
                {
                    PrismVertex v = Vertices[ring[i]];
                    sx += v.X;
                    sy += v.Y;
                    szTop += v.ZTop;
                    szBot += v.ZBot;
                }
                double inv = 1.0 / ring.Count;
                int centerIdx = GetOrAddVertex(sx * inv, sy * inv, szTop * inv, szBot * inv);
                for (int i = 0; i < ring.Count; i++)
                {
                    TryAddCcwTriangle(centerIdx, ring[i], ring[(i + 1) % ring.Count]);
                }
            }

            private int FindNonDegeneratePivot(List<int> ring)
            {
                int m = ring.Count;
                for (int p = 0; p < m; p++)
                {
                    bool ok = true;
                    PrismVertex vp = Vertices[ring[p]];
                    for (int k = 1; k + 1 < m; k++)
                    {
                        PrismVertex v1 = Vertices[ring[(p + k) % m]];
                        PrismVertex v2 = Vertices[ring[(p + k + 1) % m]];
                        if (!IsValidCcwTriangle(vp, v1, v2, minHeightOverBase: 5e-5))
                        {
                            ok = false;
                            break;
                        }
                    }
                    if (ok) return p;
                }
                return -1;
            }

            private int GetOrAddVertex(double x, double y, double zTop, double zBot)
            {
                int gx = (int)Math.Floor(x / WeldEps);
                int gy = (int)Math.Floor(y / WeldEps);

                int bestIdx = -1;
                double bestDistSq = WeldEpsSq;

                for (int dx = -1; dx <= 1; dx++)
                {
                    for (int dy = -1; dy <= 1; dy++)
                    {
                        if (!_vertexGrid.TryGetValue((gx + dx, gy + dy), out var cell)) continue;
                        for (int i = 0; i < cell.Count; i++)
                        {
                            int idx = cell[i];
                            PrismVertex v = Vertices[idx];
                            double vx = v.X - x;
                            double vy = v.Y - y;
                            double d2 = vx * vx + vy * vy;
                            if (d2 <= bestDistSq)
                            {
                                bestDistSq = d2;
                                bestIdx = idx;
                            }
                        }
                    }
                }

                if (bestIdx >= 0) return bestIdx;

                int newIdx = Vertices.Count;
                Vertices.Add(new PrismVertex(x, y, zTop, zBot));
                var key = (gx, gy);
                if (!_vertexGrid.TryGetValue(key, out var list))
                {
                    list = new List<int>(4);
                    _vertexGrid[key] = list;
                }
                list.Add(newIdx);
                return newIdx;
            }

            private void TryAddCcwTriangle(int i0, int i1, int i2)
            {
                if (i0 == i1 || i1 == i2 || i2 == i0) return;

                PrismVertex a = Vertices[i0];
                PrismVertex b = Vertices[i1];
                PrismVertex c = Vertices[i2];
                if (!IsValidCcwTriangle(a, b, c, minHeightOverBase: 2e-5)) return;

                Triangles.Add(new PrismTri(i0, i1, i2));
            }

            private static bool IsValidCcwTriangle(PrismVertex a, PrismVertex b, PrismVertex c, double minHeightOverBase)
            {
                double cross = (b.X - a.X) * (c.Y - a.Y) - (b.Y - a.Y) * (c.X - a.X);
                if (cross <= 1e-10) return false;

                double d0 = Math.Sqrt((b.X - a.X) * (b.X - a.X) + (b.Y - a.Y) * (b.Y - a.Y));
                double d1 = Math.Sqrt((c.X - b.X) * (c.X - b.X) + (c.Y - b.Y) * (c.Y - b.Y));
                double d2 = Math.Sqrt((a.X - c.X) * (a.X - c.X) + (a.Y - c.Y) * (a.Y - c.Y));
                double maxEdge = Math.Max(d0, Math.Max(d1, d2));
                return maxEdge > 1e-8 && (cross / maxEdge) > minHeightOverBase;
            }
        }

        public static CutFillAnalysisResult Analyze(
            IReadOnlyList<Tri3D> baseTris,
            IReadOnlyList<Tri3D> compTris,
            IReadOnlyList<IReadOnlyList<Pt2>>? boundaryPolygons = null,
            double minHeightTolerance = 0.001,
            double minVolumeTolerance = 1e-4)
        {
            if (baseTris.Count == 0 || compTris.Count == 0)
            {
                return new CutFillAnalysisResult();
            }

            List<(Pt2 A, Pt2 B, Pt2 C)> boundaryTris = BuildBoundaryTriangles(boundaryPolygons, out TriBox? boundaryBox);
            if (boundaryPolygons != null && boundaryPolygons.Count > 0 && boundaryTris.Count == 0)
            {
                return new CutFillAnalysisResult();
            }

            SpatialBoxGrid2D? boundaryGrid = null;
            if (boundaryTris.Count > 0)
            {
                var bBoxes = new List<TriBox>(boundaryTris.Count);
                for (int i = 0; i < boundaryTris.Count; i++)
                {
                    var t = boundaryTris[i];
                    bBoxes.Add(new TriBox(
                        Math.Min(t.A.X, Math.Min(t.B.X, t.C.X)),
                        Math.Min(t.A.Y, Math.Min(t.B.Y, t.C.Y)),
                        Math.Max(t.A.X, Math.Max(t.B.X, t.C.X)),
                        Math.Max(t.A.Y, Math.Max(t.B.Y, t.C.Y))));
                }
                boundaryGrid = new SpatialBoxGrid2D(bBoxes);
            }

            var compBoxes = new List<TriBox>(compTris.Count);
            for (int i = 0; i < compTris.Count; i++)
            {
                Tri3D c = compTris[i];
                compBoxes.Add(new TriBox(c.MinX, c.MinY, c.MaxX, c.MaxY));
            }
            var compGrid = new SpatialBoxGrid2D(compBoxes);

            double cellMinH = Math.Max(CutFillMeshBuilder.ZeroHeightEps, minHeightTolerance * 0.25);
            var fillAcc = new ZoneAccumulator();
            var cutAcc = new ZoneAccumulator();

            var candidateCompIds = new List<int>(16);
            var candidateBoundIds = new List<int>(16);
            var stamp = new HashSet<int>();
            var boundStamp = new HashSet<int>();
            var clippedPoly = new List<OverlayVertex>(8);
            var boundClipped = new List<OverlayVertex>(8);
            var fillPoly = new List<OverlayVertex>(8);
            var cutPoly = new List<OverlayVertex>(8);
            int overlapPairs = 0;

            for (int bi = 0; bi < baseTris.Count; bi++)
            {
                Tri3D bTri = baseTris[bi];
                if (boundaryBox.HasValue && !BoxesOverlap(bTri.MinX, bTri.MinY, bTri.MaxX, bTri.MaxY, boundaryBox.Value))
                    continue;

                compGrid.Query(bTri.MinX, bTri.MinY, bTri.MaxX, bTri.MaxY, candidateCompIds, stamp);
                for (int k = 0; k < candidateCompIds.Count; k++)
                {
                    Tri3D cTri = compTris[candidateCompIds[k]];
                    if (!BoxesOverlap(bTri.MinX, bTri.MinY, bTri.MaxX, bTri.MaxY, cTri.MinX, cTri.MinY, cTri.MaxX, cTri.MaxY))
                        continue;

                    PolygonClipper2D.ClipTriangleByTriangle(bTri, cTri, clippedPoly);
                    if (clippedPoly.Count < 3) continue;
                    overlapPairs++;

                    if (boundaryGrid == null)
                    {
                        EmitSplitPolygons(clippedPoly, cellMinH, fillPoly, cutPoly, fillAcc, cutAcc);
                        continue;
                    }

                    double minX = Math.Max(bTri.MinX, cTri.MinX);
                    double minY = Math.Max(bTri.MinY, cTri.MinY);
                    double maxX = Math.Min(bTri.MaxX, cTri.MaxX);
                    double maxY = Math.Min(bTri.MaxY, cTri.MaxY);
                    boundaryGrid.Query(minX, minY, maxX, maxY, candidateBoundIds, boundStamp);

                    for (int m = 0; m < candidateBoundIds.Count; m++)
                    {
                        var bt = boundaryTris[candidateBoundIds[m]];
                        PolygonClipper2D.ClipOverlayByTriangle2D(clippedPoly, bt.A, bt.B, bt.C, boundClipped);
                        if (boundClipped.Count >= 3)
                        {
                            EmitSplitPolygons(boundClipped, cellMinH, fillPoly, cutPoly, fillAcc, cutAcc);
                        }
                    }
                }
            }

            ResolveTJunctions(fillAcc);
            ResolveTJunctions(cutAcc);

            List<CutFillZoneMesh> fillZones = PartitionConnectedZones(
                fillAcc, isCut: false, minHeightTolerance, minVolumeTolerance,
                out int filteredFillCount, out double filteredFillVol);
            List<CutFillZoneMesh> cutZones = PartitionConnectedZones(
                cutAcc, isCut: true, minHeightTolerance, minVolumeTolerance,
                out int filteredCutCount, out double filteredCutVol);

            double totalCutV = 0.0, totalCutA = 0.0;
            for (int i = 0; i < cutZones.Count; i++)
            {
                totalCutV += cutZones[i].AnalyticalVolume;
                totalCutA += cutZones[i].Area2D;
            }

            double totalFillV = 0.0, totalFillA = 0.0;
            for (int i = 0; i < fillZones.Count; i++)
            {
                totalFillV += fillZones[i].AnalyticalVolume;
                totalFillA += fillZones[i].Area2D;
            }

            return new CutFillAnalysisResult
            {
                CutZones = cutZones,
                FillZones = fillZones,
                TotalCutVolume = totalCutV,
                TotalFillVolume = totalFillV,
                TotalCutArea = totalCutA,
                TotalFillArea = totalFillA,
                OverlapTrianglePairs = overlapPairs,
                FilteredMicroZoneCount = filteredCutCount + filteredFillCount,
                FilteredMicroVolume = filteredCutVol + filteredFillVol
            };
        }

        private static void EmitSplitPolygons(
            IReadOnlyList<OverlayVertex> poly,
            double cellMinH,
            List<OverlayVertex> fillPoly,
            List<OverlayVertex> cutPoly,
            ZoneAccumulator fillAcc,
            ZoneAccumulator cutAcc)
        {
            PolygonClipper2D.SplitByZeroDeltaZ(poly, ZeroSnapEps, fillPoly, cutPoly);
            if (fillPoly.Count >= 3) fillAcc.AddConvexPolygon(fillPoly, isCut: false, cellMinH);
            if (cutPoly.Count >= 3) cutAcc.AddConvexPolygon(cutPoly, isCut: true, cellMinH);
        }

        private static List<(Pt2 A, Pt2 B, Pt2 C)> BuildBoundaryTriangles(
            IReadOnlyList<IReadOnlyList<Pt2>>? boundaryPolygons,
            out TriBox? overallBox)
        {
            overallBox = null;
            var allTris = new List<(Pt2 A, Pt2 B, Pt2 C)>();
            if (boundaryPolygons == null || boundaryPolygons.Count == 0) return allTris;

            double minX = double.MaxValue, minY = double.MaxValue;
            double maxX = double.MinValue, maxY = double.MinValue;

            for (int i = 0; i < boundaryPolygons.Count; i++)
            {
                List<(Pt2 A, Pt2 B, Pt2 C)> tris = PolygonClipper2D.TriangulateSimplePolygon2D(boundaryPolygons[i]);
                allTris.AddRange(tris);

                for (int j = 0; j < tris.Count; j++)
                {
                    UpdateBounds(tris[j].A, ref minX, ref minY, ref maxX, ref maxY);
                    UpdateBounds(tris[j].B, ref minX, ref minY, ref maxX, ref maxY);
                    UpdateBounds(tris[j].C, ref minX, ref minY, ref maxX, ref maxY);
                }
            }

            if (allTris.Count > 0)
            {
                overallBox = new TriBox(minX, minY, maxX, maxY);
            }
            return allTris;
        }

        private static void UpdateBounds(Pt2 p, ref double minX, ref double minY, ref double maxX, ref double maxY)
        {
            if (p.X < minX) minX = p.X;
            if (p.Y < minY) minY = p.Y;
            if (p.X > maxX) maxX = p.X;
            if (p.Y > maxY) maxY = p.Y;
        }

        private static bool BoxesOverlap(double aMinX, double aMinY, double aMaxX, double aMaxY, in TriBox b) =>
            BoxesOverlap(aMinX, aMinY, aMaxX, aMaxY, b.MinX, b.MinY, b.MaxX, b.MaxY);

        private static bool BoxesOverlap(
            double aMinX, double aMinY, double aMaxX, double aMaxY,
            double bMinX, double bMinY, double bMaxX, double bMaxY)
        {
            const double pad = 1e-6;
            return aMinX <= bMaxX + pad && aMaxX >= bMinX - pad &&
                   aMinY <= bMaxY + pad && aMaxY >= bMinY - pad;
        }


        private static List<CutFillZoneMesh> PartitionConnectedZones(
            ZoneAccumulator acc,
            bool isCut,
            double minHeightTolerance,
            double minVolumeTolerance,
            out int filteredMicroCount,
            out double filteredMicroVolume)
        {
            filteredMicroCount = 0;
            filteredMicroVolume = 0.0;
            var zones = new List<CutFillZoneMesh>();
            int triCount = acc.Triangles.Count;
            if (triCount == 0) return zones;

            var edgeToTris = new Dictionary<(int A, int B), List<int>>(triCount * 2);
            void RegisterEdge(int a, int b, int tIdx)
            {
                // Không nối liên thông qua cạnh có cả 2 đầu đều bằng 0 để tránh tạo cạnh non-manifold 4 mặt.
                if (acc.Vertices[a].Height <= CutFillMeshBuilder.ZeroHeightEps &&
                    acc.Vertices[b].Height <= CutFillMeshBuilder.ZeroHeightEps)
                    return;

                var key = a <= b ? (a, b) : (b, a);
                if (!edgeToTris.TryGetValue(key, out var list))
                {
                    list = new List<int>(2);
                    edgeToTris[key] = list;
                }
                list.Add(tIdx);
            }

            for (int i = 0; i < triCount; i++)
            {
                PrismTri t = acc.Triangles[i];
                RegisterEdge(t.V0, t.V1, i);
                RegisterEdge(t.V1, t.V2, i);
                RegisterEdge(t.V2, t.V0, i);
            }

            var visited = new bool[triCount];
            var queue = new Queue<int>();

            void EnqueueNeighbors(int a, int b)
            {
                var key = a <= b ? (a, b) : (b, a);
                if (!edgeToTris.TryGetValue(key, out var list)) return;
                for (int i = 0; i < list.Count; i++)
                {
                    int nb = list[i];
                    if (!visited[nb])
                    {
                        visited[nb] = true;
                        queue.Enqueue(nb);
                    }
                }
            }

            for (int i = 0; i < triCount; i++)
            {
                if (visited[i]) continue;
                visited[i] = true;
                queue.Enqueue(i);

                var comp = new List<int>();
                while (queue.Count > 0)
                {
                    int cur = queue.Dequeue();
                    comp.Add(cur);
                    PrismTri t = acc.Triangles[cur];
                    EnqueueNeighbors(t.V0, t.V1);
                    EnqueueNeighbors(t.V1, t.V2);
                    EnqueueNeighbors(t.V2, t.V0);
                }

                CutFillZoneMesh? zone = BuildZoneMesh(
                    acc, comp, isCut, minHeightTolerance, minVolumeTolerance,
                    out bool filteredByVolume, out double rawVolume);
                if (zone != null)
                {
                    zones.Add(zone);
                }
                else if (filteredByVolume)
                {
                    filteredMicroCount++;
                    filteredMicroVolume += rawVolume;
                }
            }

            return zones;
        }

        private static CutFillZoneMesh? BuildZoneMesh(
            ZoneAccumulator acc,
            List<int> triIndices,
            bool isCut,
            double minHeightTolerance,
            double minVolumeTolerance,
            out bool filteredByVolume,
            out double rawVolume)
        {
            filteredByVolume = false;
            rawVolume = 0.0;
            var globalToLocal = new Dictionary<int, int>(triIndices.Count);
            var localVerts = new List<PrismVertex>(triIndices.Count);
            var localTris = new List<PrismTri>(triIndices.Count);

            int Map(int g)
            {
                if (globalToLocal.TryGetValue(g, out int l)) return l;
                l = localVerts.Count;
                globalToLocal[g] = l;
                localVerts.Add(acc.Vertices[g]);
                return l;
            }

            double areaSum = 0.0;
            double volSum = 0.0;
            double maxH = 0.0;

            for (int i = 0; i < triIndices.Count; i++)
            {
                PrismTri g = acc.Triangles[triIndices[i]];
                int l0 = Map(g.V0);
                int l1 = Map(g.V1);
                int l2 = Map(g.V2);
                localTris.Add(new PrismTri(l0, l1, l2));

                PrismVertex a = localVerts[l0];
                PrismVertex b = localVerts[l1];
                PrismVertex c = localVerts[l2];

                double area2d = 0.5 * Math.Abs((b.X - a.X) * (c.Y - a.Y) - (b.Y - a.Y) * (c.X - a.X));
                areaSum += area2d;
                volSum += area2d * ((a.Height + b.Height + c.Height) / 3.0);

                if (a.Height > maxH) maxH = a.Height;
                if (b.Height > maxH) maxH = b.Height;
                if (c.Height > maxH) maxH = c.Height;
            }

            if (areaSum <= MinPolyArea2D || maxH < minHeightTolerance)
                return null;

            if (volSum < minVolumeTolerance)
            {
                filteredByVolume = true;
                rawVolume = volSum;
                return null;
            }

            return new CutFillZoneMesh
            {
                IsCut = isCut,
                Vertices = localVerts,
                Triangles = localTris,
                AnalyticalVolume = volSum,
                Area2D = areaSum,
                MaxThickness = maxH
            };
        }
    }
}
