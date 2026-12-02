using System;
using System.Collections.Generic;

namespace MyFirstProject.Commands.CTT.TaoKhoiDaoDap.Core
{
    public static partial class CutFillOverlayEngine
    {
        private static void ResolveTJunctions(ZoneAccumulator acc)
        {
            if (acc.Triangles.Count == 0 || acc.Vertices.Count == 0) return;

            double cellSize = EstimateVertexCellSize(acc.Vertices);
            var vGrid = BuildVertexGrid(acc.Vertices, cellSize);
            var candidates = new List<int>(16);
            var seen = new HashSet<int>();

            for (int pass = 0; pass < 8; pass++)
            {
                var directedEdges = new Dictionary<(int From, int To), (int TriIdx, int Opp)>(acc.Triangles.Count * 3);
                for (int t = 0; t < acc.Triangles.Count; t++)
                {
                    PrismTri tri = acc.Triangles[t];
                    directedEdges[(tri.V0, tri.V1)] = (t, tri.V2);
                    directedEdges[(tri.V1, tri.V2)] = (t, tri.V0);
                    directedEdges[(tri.V2, tri.V0)] = (t, tri.V1);
                }

                bool changed = false;
                var splitTri = new HashSet<int>();

                foreach (var kvp in directedEdges)
                {
                    (int u, int v) = kvp.Key;
                    if (directedEdges.ContainsKey((v, u))) continue;

                    (int triIdx, int opp) = kvp.Value;
                    if (splitTri.Contains(triIdx)) continue;

                    int splitVert = FindSplittingVertexOnSegment(acc.Vertices, vGrid, cellSize, u, v, opp, candidates, seen);
                    if (splitVert < 0) continue;

                    PrismVertex vu = acc.Vertices[u];
                    PrismVertex vv = acc.Vertices[v];
                    PrismVertex vw = acc.Vertices[splitVert];
                    PrismVertex vo = acc.Vertices[opp];

                    double c1 = (vw.X - vu.X) * (vo.Y - vu.Y) - (vw.Y - vu.Y) * (vo.X - vu.X);
                    double c2 = (vv.X - vw.X) * (vo.Y - vu.Y) - (vv.Y - vw.Y) * (vo.X - vw.X);
                    if (c1 <= 1e-11 || c2 <= 1e-11) continue;

                    double maxEdge1 = MaxEdge2D(vu, vw, vo);
                    double maxEdge2 = MaxEdge2D(vw, vv, vo);
                    if (maxEdge1 <= 1e-8 || maxEdge2 <= 1e-8 ||
                        (c1 / maxEdge1) <= 1e-5 || (c2 / maxEdge2) <= 1e-5)
                    {
                        continue;
                    }

                    acc.Triangles[triIdx] = new PrismTri(u, splitVert, opp);
                    acc.Triangles.Add(new PrismTri(splitVert, v, opp));
                    splitTri.Add(triIdx);
                    changed = true;
                }

                if (!changed) break;
            }
        }

        private static double EstimateVertexCellSize(List<PrismVertex> vertices)
        {
            double minX = double.MaxValue, maxX = double.MinValue;
            double minY = double.MaxValue, maxY = double.MinValue;
            for (int i = 0; i < vertices.Count; i++)
            {
                if (vertices[i].X < minX) minX = vertices[i].X;
                if (vertices[i].X > maxX) maxX = vertices[i].X;
                if (vertices[i].Y < minY) minY = vertices[i].Y;
                if (vertices[i].Y > maxY) maxY = vertices[i].Y;
            }
            double area = Math.Max(1.0, (maxX - minX) * (maxY - minY));
            return Math.Max(0.5, Math.Sqrt(area / Math.Max(1, vertices.Count)) * 2.0);
        }

        private static Dictionary<(int, int), List<int>> BuildVertexGrid(List<PrismVertex> vertices, double cellSize)
        {
            var grid = new Dictionary<(int, int), List<int>>(vertices.Count);
            for (int i = 0; i < vertices.Count; i++)
            {
                int gx = (int)Math.Floor(vertices[i].X / cellSize);
                int gy = (int)Math.Floor(vertices[i].Y / cellSize);
                var key = (gx, gy);
                if (!grid.TryGetValue(key, out var list))
                {
                    list = new List<int>(4);
                    grid[key] = list;
                }
                list.Add(i);
            }
            return grid;
        }

        private static int FindSplittingVertexOnSegment(
            List<PrismVertex> vertices,
            Dictionary<(int, int), List<int>> vGrid,
            double cellSize,
            int u,
            int v,
            int opp,
            List<int> candidates,
            HashSet<int> seen)
        {
            PrismVertex a = vertices[u];
            PrismVertex b = vertices[v];
            double ux = b.X - a.X;
            double uy = b.Y - a.Y;
            double lenSq = ux * ux + uy * uy;
            if (lenSq <= 1e-10) return -1;
            double len = Math.Sqrt(lenSq);

            double minX = Math.Min(a.X, b.X) - TJunctionTol;
            double maxX = Math.Max(a.X, b.X) + TJunctionTol;
            double minY = Math.Min(a.Y, b.Y) - TJunctionTol;
            double maxY = Math.Max(a.Y, b.Y) + TJunctionTol;

            candidates.Clear();
            seen.Clear();
            int gx0 = (int)Math.Floor(minX / cellSize);
            int gx1 = (int)Math.Floor(maxX / cellSize);
            int gy0 = (int)Math.Floor(minY / cellSize);
            int gy1 = (int)Math.Floor(maxY / cellSize);

            for (int gx = gx0; gx <= gx1; gx++)
            {
                for (int gy = gy0; gy <= gy1; gy++)
                {
                    if (!vGrid.TryGetValue((gx, gy), out var list)) continue;
                    for (int i = 0; i < list.Count; i++)
                    {
                        int idx = list[i];
                        if (idx == u || idx == v || idx == opp || !seen.Add(idx)) continue;
                        candidates.Add(idx);
                    }
                }
            }

            int bestIdx = -1;
            double bestT = double.MaxValue;
            for (int i = 0; i < candidates.Count; i++)
            {
                int w = candidates[i];
                PrismVertex pw = vertices[w];
                if (pw.X < minX || pw.X > maxX || pw.Y < minY || pw.Y > maxY) continue;

                double dx = pw.X - a.X;
                double dy = pw.Y - a.Y;
                double t = (dx * ux + dy * uy) / lenSq;
                if (t * len <= 1e-5 || (1.0 - t) * len <= 1e-5) continue;

                double perpDist = Math.Abs(dx * uy - dy * ux) / len;
                if (perpDist <= TJunctionTol && t < bestT)
                {
                    bestT = t;
                    bestIdx = w;
                }
            }

            return bestIdx;
        }

        private static double MaxEdge2D(PrismVertex a, PrismVertex b, PrismVertex c)
        {
            double d0 = Math.Sqrt((b.X - a.X) * (b.X - a.X) + (b.Y - a.Y) * (b.Y - a.Y));
            double d1 = Math.Sqrt((c.X - b.X) * (c.X - b.X) + (c.Y - b.Y) * (c.Y - b.Y));
            double d2 = Math.Sqrt((a.X - c.X) * (a.X - c.X) + (a.Y - c.Y) * (a.Y - c.Y));
            return Math.Max(d0, Math.Max(d1, d2));
        }
    }
}
