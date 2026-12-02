using System;
using System.Collections.Generic;

using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.Runtime;

namespace MyFirstProject.Commands.CTT.TaoKhoiDaoDap
{
    internal static partial class TaoKhoiDaoDapService
    {
        private sealed class SolidNode
        {
            public int Id;
            public Solid3d Solid;
            public Extents3d Bounds;
            public double BoxMeasure;

            public SolidNode(int id, Solid3d solid)
            {
                Id = id;
                Solid = solid;
                Bounds = SafeGetExtents(solid);
                double dx = Math.Max(0.01, Bounds.MaxPoint.X - Bounds.MinPoint.X);
                double dy = Math.Max(0.01, Bounds.MaxPoint.Y - Bounds.MinPoint.Y);
                double dz = Math.Max(0.01, Bounds.MaxPoint.Z - Bounds.MinPoint.Z);
                BoxMeasure = dx * dy * dz;
            }
        }

        private static List<Solid3d> UnionAdjacentSolids(
            List<Solid3d> solids,
            double touchTol,
            bool requireSingleBody,
            List<string> warnings,
            ProgressMeter? progress = null)
        {
            if (solids.Count <= 1) return solids;

            int nextId = 1;
            var nodes = new List<SolidNode>(solids.Count);
            for (int i = 0; i < solids.Count; i++)
            {
                nodes.Add(new SolidNode(nextId++, solids[i]));
            }

            List<List<SolidNode>> clusters = PartitionTouchingClusters(nodes, touchTol);
            var mergedAll = new List<Solid3d>(clusters.Count);
            int totalRejected = 0;

            for (int c = 0; c < clusters.Count; c++)
            {
                List<SolidNode> cluster = clusters[c];
                if (cluster.Count <= 1)
                {
                    if (cluster.Count == 1) mergedAll.Add(cluster[0].Solid);
                    continue;
                }

                List<SolidNode> mergedCluster = MergeClusterSpatialTree(
                    cluster, touchTol, requireSingleBody, ref nextId, ref totalRejected, progress);
                for (int i = 0; i < mergedCluster.Count; i++)
                {
                    mergedAll.Add(mergedCluster[i].Solid);
                }
            }

            if (totalRejected > 0 && requireSingleBody)
            {
                warnings.Add($"Có {totalRejected} cặp không tiếp xúc thực hoặc lỗi ACIS khi ghép liền; đã tự giữ nguyên khối tách biệt để bảo toàn 100% thể tích.");
            }
            return mergedAll;
        }

        private static List<Solid3d> UnionAllSolids(
            List<Solid3d> solids,
            List<string> warnings,
            ProgressMeter? progress = null)
        {
            if (solids.Count <= 1) return solids;

            List<Solid3d> current = UnionAdjacentSolids(solids, 0.01, requireSingleBody: true, warnings, progress);
            if (current.Count <= 1) return current;

            int nextId = 1;
            var nodes = new List<SolidNode>(current.Count);
            for (int i = 0; i < current.Count; i++) nodes.Add(new SolidNode(nextId++, current[i]));

            var failedPairs = new HashSet<(int, int)>();
            int failures = 0;

            for (int round = 0; round < 32 && nodes.Count > 1; round++)
            {
                nodes.Sort((x, y) => x.BoxMeasure.CompareTo(y.BoxMeasure));
                var nextRound = new List<SolidNode>((nodes.Count + 1) / 2);
                var used = new bool[nodes.Count];
                bool anyMerged = false;

                for (int i = 0; i < nodes.Count; i++)
                {
                    if (used[i]) continue;
                    SolidNode a = nodes[i];
                    int partnerIdx = -1;

                    for (int j = i + 1; j < nodes.Count; j++)
                    {
                        if (used[j]) continue;
                        var key = PairKey(a.Id, nodes[j].Id);
                        if (!failedPairs.Contains(key))
                        {
                            partnerIdx = j;
                            break;
                        }
                    }

                    if (partnerIdx < 0)
                    {
                        nextRound.Add(a);
                        continue;
                    }

                    used[i] = true;
                    used[partnerIdx] = true;
                    SolidNode b = nodes[partnerIdx];

                    if (TryUnionNodes(a, b, requireSingleBody: false, ref nextId, out SolidNode? merged, out SolidNode keepA, out SolidNode keepB))
                    {
                        nextRound.Add(merged!);
                        anyMerged = true;
                    }
                    else
                    {
                        failedPairs.Add(PairKey(a.Id, b.Id));
                        failures++;
                        nextRound.Add(keepA);
                        nextRound.Add(keepB);
                    }
                    progress?.MeterProgress();
                }

                nodes = nextRound;
                if (!anyMerged) break;
            }

            if (failures > 0)
            {
                warnings.Add($"Có {failures} cặp vùng rời không thể Boolean Union; hệ thống giữ nguyên các phần còn lại.");
            }

            var output = new List<Solid3d>(nodes.Count);
            for (int i = 0; i < nodes.Count; i++) output.Add(nodes[i].Solid);
            return output;
        }

        private static List<SolidNode> MergeClusterSpatialTree(
            List<SolidNode> cluster,
            double touchTol,
            bool requireSingleBody,
            ref int nextId,
            ref int rejectedCount,
            ProgressMeter? progress)
        {
            var nodes = new List<SolidNode>(cluster);
            var failedPairs = new HashSet<(int, int)>();

            for (int round = 0; round < 64 && nodes.Count > 1; round++)
            {
                nodes.Sort((x, y) => x.BoxMeasure.CompareTo(y.BoxMeasure));
                double cellSize = EstimateGridCellSize(nodes, touchTol);
                Dictionary<(int, int), List<int>> grid = BuildNodeGrid(nodes, cellSize, touchTol);

                var used = new bool[nodes.Count];
                var nextRound = new List<SolidNode>(nodes.Count);
                var candidateSeen = new HashSet<int>();
                bool anyMerged = false;

                for (int i = 0; i < nodes.Count; i++)
                {
                    if (used[i]) continue;
                    SolidNode a = nodes[i];

                    int bestPartner = FindBestTouchingPartner(
                        nodes, i, used, grid, cellSize, touchTol, failedPairs, candidateSeen);
                    if (bestPartner < 0)
                    {
                        used[i] = true;
                        nextRound.Add(a);
                        continue;
                    }

                    used[i] = true;
                    used[bestPartner] = true;
                    SolidNode b = nodes[bestPartner];

                    if (TryUnionNodes(a, b, requireSingleBody, ref nextId, out SolidNode? merged, out SolidNode keepA, out SolidNode keepB))
                    {
                        nextRound.Add(merged!);
                        anyMerged = true;
                    }
                    else
                    {
                        failedPairs.Add(PairKey(a.Id, b.Id));
                        rejectedCount++;
                        nextRound.Add(keepA);
                        nextRound.Add(keepB);
                    }
                    progress?.MeterProgress();
                }

                nodes = nextRound;
                if (!anyMerged) break;
            }

            return nodes;
        }

        private static int FindBestTouchingPartner(
            List<SolidNode> nodes,
            int selfIdx,
            bool[] used,
            Dictionary<(int, int), List<int>> grid,
            double cellSize,
            double touchTol,
            HashSet<(int, int)> failedPairs,
            HashSet<int> candidateSeen)
        {
            SolidNode a = nodes[selfIdx];
            candidateSeen.Clear();

            int gx0 = (int)Math.Floor((a.Bounds.MinPoint.X - touchTol) / cellSize);
            int gx1 = (int)Math.Floor((a.Bounds.MaxPoint.X + touchTol) / cellSize);
            int gy0 = (int)Math.Floor((a.Bounds.MinPoint.Y - touchTol) / cellSize);
            int gy1 = (int)Math.Floor((a.Bounds.MaxPoint.Y + touchTol) / cellSize);

            int bestIdx = -1;
            double bestMeasure = double.MaxValue;

            for (int gx = gx0; gx <= gx1; gx++)
            {
                for (int gy = gy0; gy <= gy1; gy++)
                {
                    if (!grid.TryGetValue((gx, gy), out var bucket)) continue;
                    for (int k = 0; k < bucket.Count; k++)
                    {
                        int j = bucket[k];
                        if (j == selfIdx || used[j] || !candidateSeen.Add(j)) continue;

                        SolidNode b = nodes[j];
                        if (!BoundsTouch3D(a.Bounds, b.Bounds, touchTol)) continue;
                        if (failedPairs.Contains(PairKey(a.Id, b.Id))) continue;

                        if (b.BoxMeasure < bestMeasure)
                        {
                            bestMeasure = b.BoxMeasure;
                            bestIdx = j;
                        }
                    }
                }
            }

            return bestIdx;
        }

        private static bool TryUnionNodes(
            SolidNode a,
            SolidNode b,
            bool requireSingleBody,
            ref int nextId,
            out SolidNode? merged,
            out SolidNode keepA,
            out SolidNode keepB)
        {
            merged = null;
            keepA = a;
            keepB = b;

            Solid3d? aBackup = null;
            Solid3d? bBackup = null;

            try
            {
                aBackup = a.Solid.Clone() as Solid3d;
                bBackup = b.Solid.Clone() as Solid3d;
                if (aBackup == null || bBackup == null)
                {
                    aBackup?.Dispose();
                    bBackup?.Dispose();
                    return false;
                }

                a.Solid.BooleanOperation(BooleanOperationType.BoolUnite, b.Solid);

                if (requireSingleBody)
                {
                    Solid3d[] extras = a.Solid.SeparateBody();
                    if (extras != null && extras.Length > 0)
                    {
                        foreach (Solid3d ex in extras) ex?.Dispose();
                        a.Solid.Dispose();
                        b.Solid.Dispose();
                        keepA = new SolidNode(a.Id, aBackup);
                        keepB = new SolidNode(b.Id, bBackup);
                        return false;
                    }
                }

                b.Solid.Dispose();
                aBackup.Dispose();
                bBackup.Dispose();
                merged = new SolidNode(nextId++, a.Solid);
                return true;
            }
            catch
            {
                try { a.Solid.Dispose(); } catch { }
                try { b.Solid.Dispose(); } catch { }
                if (aBackup != null && bBackup != null)
                {
                    keepA = new SolidNode(a.Id, aBackup);
                    keepB = new SolidNode(b.Id, bBackup);
                }
                else
                {
                    aBackup?.Dispose();
                    bBackup?.Dispose();
                }
                return false;
            }
        }

        private static List<List<SolidNode>> PartitionTouchingClusters(List<SolidNode> nodes, double touchTol)
        {
            int n = nodes.Count;
            var parent = new int[n];
            for (int i = 0; i < n; i++) parent[i] = i;

            int Find(int x)
            {
                while (parent[x] != x)
                {
                    parent[x] = parent[parent[x]];
                    x = parent[x];
                }
                return x;
            }

            void Union(int x, int y)
            {
                int rx = Find(x), ry = Find(y);
                if (rx != ry) parent[ry] = rx;
            }

            double cellSize = EstimateGridCellSize(nodes, touchTol);
            Dictionary<(int, int), List<int>> grid = BuildNodeGrid(nodes, cellSize, touchTol);

            foreach (List<int> bucket in grid.Values)
            {
                for (int i = 0; i < bucket.Count; i++)
                {
                    int idxA = bucket[i];
                    for (int j = i + 1; j < bucket.Count; j++)
                    {
                        int idxB = bucket[j];
                        if (Find(idxA) == Find(idxB)) continue;
                        if (BoundsTouch3D(nodes[idxA].Bounds, nodes[idxB].Bounds, touchTol))
                        {
                            Union(idxA, idxB);
                        }
                    }
                }
            }

            var groups = new Dictionary<int, List<SolidNode>>();
            for (int i = 0; i < n; i++)
            {
                int root = Find(i);
                if (!groups.TryGetValue(root, out var list))
                {
                    list = new List<SolidNode>();
                    groups[root] = list;
                }
                list.Add(nodes[i]);
            }

            return new List<List<SolidNode>>(groups.Values);
        }

        private static double EstimateGridCellSize(List<SolidNode> nodes, double touchTol)
        {
            double sum = 0.0;
            for (int i = 0; i < nodes.Count; i++)
            {
                Extents3d b = nodes[i].Bounds;
                sum += (b.MaxPoint.X - b.MinPoint.X) + (b.MaxPoint.Y - b.MinPoint.Y);
            }
            double avg = nodes.Count > 0 ? sum / (2.0 * nodes.Count) : 5.0;
            return Math.Clamp(avg * 2.0 + touchTol * 4.0, 1.0, 100.0);
        }

        private static Dictionary<(int, int), List<int>> BuildNodeGrid(
            List<SolidNode> nodes,
            double cellSize,
            double touchTol)
        {
            var grid = new Dictionary<(int, int), List<int>>(nodes.Count);
            for (int i = 0; i < nodes.Count; i++)
            {
                Extents3d b = nodes[i].Bounds;
                int x0 = (int)Math.Floor((b.MinPoint.X - touchTol) / cellSize);
                int x1 = (int)Math.Floor((b.MaxPoint.X + touchTol) / cellSize);
                int y0 = (int)Math.Floor((b.MinPoint.Y - touchTol) / cellSize);
                int y1 = (int)Math.Floor((b.MaxPoint.Y + touchTol) / cellSize);

                if ((long)(x1 - x0 + 1) * (y1 - y0 + 1) > 400)
                {
                    x0 = x1 = (int)Math.Floor(0.5 * (b.MinPoint.X + b.MaxPoint.X) / cellSize);
                    y0 = y1 = (int)Math.Floor(0.5 * (b.MinPoint.Y + b.MaxPoint.Y) / cellSize);
                }

                for (int gx = x0; gx <= x1; gx++)
                {
                    for (int gy = y0; gy <= y1; gy++)
                    {
                        var key = (gx, gy);
                        if (!grid.TryGetValue(key, out var list))
                        {
                            list = new List<int>(4);
                            grid[key] = list;
                        }
                        list.Add(i);
                    }
                }
            }
            return grid;
        }

        private static bool BoundsTouch3D(Extents3d a, Extents3d b, double tol)
        {
            return a.MinPoint.X <= b.MaxPoint.X + tol && a.MaxPoint.X >= b.MinPoint.X - tol &&
                   a.MinPoint.Y <= b.MaxPoint.Y + tol && a.MaxPoint.Y >= b.MinPoint.Y - tol &&
                   a.MinPoint.Z <= b.MaxPoint.Z + tol && a.MaxPoint.Z >= b.MinPoint.Z - tol;
        }

        private static Extents3d SafeGetExtents(Solid3d solid)
        {
            try
            {
                return solid.GeometricExtents;
            }
            catch
            {
                return new Extents3d();
            }
        }

        private static (int, int) PairKey(int a, int b) => a <= b ? (a, b) : (b, a);
    }
}
