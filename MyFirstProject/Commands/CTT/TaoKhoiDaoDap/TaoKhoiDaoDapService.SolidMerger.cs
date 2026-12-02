using System;
using System.Collections.Generic;
using System.Diagnostics;

using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.Runtime;

namespace MyFirstProject.Commands.CTT.TaoKhoiDaoDap
{
    internal static partial class TaoKhoiDaoDapService
    {
        private const double HeavyPairCutoffSeconds = 2.0;

        private sealed class SolidNode
        {
            public int Id;
            public Solid3d Solid;
            public Extents3d Bounds;
            public int ZoneIndex;
            public int TriCount;
            public bool LockedFromMerge;
            public double BoxMeasure;

            public SolidNode(int id, Solid3d solid, int zoneIndex, int triCount, bool lockedFromMerge = false)
            {
                Id = id;
                Solid = solid;
                ZoneIndex = zoneIndex;
                TriCount = triCount;
                LockedFromMerge = lockedFromMerge;
                Bounds = SafeGetExtents(solid);

                double dx = Math.Max(0.01, Bounds.MaxPoint.X - Bounds.MinPoint.X);
                double dy = Math.Max(0.01, Bounds.MaxPoint.Y - Bounds.MinPoint.Y);
                double dz = Math.Max(0.01, Bounds.MaxPoint.Z - Bounds.MinPoint.Z);
                BoxMeasure = dx * dy * dz;
            }
        }

        private static List<BuiltSolidItem> UnionAdjacentSolids(
            List<BuiltSolidItem> items,
            double touchTol,
            bool requireSingleBody,
            int maxMergedTriangles,
            double maxMergeSeconds,
            List<string> warnings,
            ref bool cancelledByUser,
            ref bool timeLimitReached,
            ProgressMeter? progress = null)
        {
            if (items.Count <= 1) return items;

            Stopwatch totalSw = Stopwatch.StartNew();
            int nextId = 1;
            var nodes = new List<SolidNode>(items.Count);
            for (int i = 0; i < items.Count; i++)
            {
                nodes.Add(new SolidNode(nextId++, items[i].Solid, items[i].ZoneIndex, items[i].TriangleCount));
            }

            var failedPairs = new HashSet<(int, int)>();
            int rejectedCount = 0;

            for (int round = 0; round < 48 && nodes.Count > 1; round++)
            {
                if (IsUserCancelled())
                {
                    cancelledByUser = true;
                    break;
                }
                if (totalSw.Elapsed.TotalSeconds >= maxMergeSeconds)
                {
                    timeLimitReached = true;
                    break;
                }

                List<(int A, int B)> candidatePairs = FindAdjacentCandidatePairsSweepX(
                    nodes, touchTol, maxMergedTriangles, failedPairs);
                if (candidatePairs.Count == 0) break;

                // Ưu tiên ghép các cặp nhỏ trước để cây Boolean cân bằng và tránh khối quá nặng
                candidatePairs.Sort((p1, p2) =>
                {
                    int t1 = nodes[p1.A].TriCount + nodes[p1.B].TriCount;
                    int t2 = nodes[p2.A].TriCount + nodes[p2.B].TriCount;
                    int cmp = t1.CompareTo(t2);
                    if (cmp != 0) return cmp;
                    double m1 = nodes[p1.A].BoxMeasure + nodes[p1.B].BoxMeasure;
                    double m2 = nodes[p2.A].BoxMeasure + nodes[p2.B].BoxMeasure;
                    return m1.CompareTo(m2);
                });

                var used = new bool[nodes.Count];
                var nextRound = new List<SolidNode>(nodes.Count);
                bool anyMerged = false;

                for (int pi = 0; pi < candidatePairs.Count; pi++)
                {
                    if (IsUserCancelled())
                    {
                        cancelledByUser = true;
                        break;
                    }
                    if (totalSw.Elapsed.TotalSeconds >= maxMergeSeconds)
                    {
                        timeLimitReached = true;
                        break;
                    }

                    (int idxA, int idxB) = candidatePairs[pi];
                    if (used[idxA] || used[idxB]) continue;

                    used[idxA] = true;
                    used[idxB] = true;
                    SolidNode a = nodes[idxA];
                    SolidNode b = nodes[idxB];

                    bool checkSingle = requireSingleBody && a.ZoneIndex != b.ZoneIndex;
                    if (TryUnionNodes(a, b, checkSingle, ref nextId, out SolidNode? merged, out SolidNode keepA, out SolidNode keepB))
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

                for (int i = 0; i < nodes.Count; i++)
                {
                    if (!used[i]) nextRound.Add(nodes[i]);
                }

                nodes = nextRound;
                if (cancelledByUser || timeLimitReached || !anyMerged) break;
            }

            if (rejectedCount > 0 && requireSingleBody)
            {
                warnings.Add($"Có {rejectedCount} cặp không tiếp xúc thực hoặc vượt ngưỡng ACIS khi ghép liền; đã giữ nguyên khối tách biệt để bảo toàn 100% thể tích.");
            }

            return NodesToBuiltItems(nodes);
        }

        private static List<BuiltSolidItem> UnionAllSolids(
            List<BuiltSolidItem> items,
            int maxMergedTriangles,
            double maxMergeSeconds,
            List<string> warnings,
            ref bool cancelledByUser,
            ref bool timeLimitReached,
            ProgressMeter? progress = null)
        {
            if (items.Count <= 1) return items;

            Stopwatch totalSw = Stopwatch.StartNew();
            List<BuiltSolidItem> current = UnionAdjacentSolids(
                items, 0.01, requireSingleBody: true, maxMergedTriangles, maxMergeSeconds,
                warnings, ref cancelledByUser, ref timeLimitReached, progress);
            if (current.Count <= 1 || cancelledByUser || timeLimitReached) return current;

            int nextId = 1;
            var nodes = new List<SolidNode>(current.Count);
            for (int i = 0; i < current.Count; i++)
            {
                bool locked = current[i].TriangleCount >= maxMergedTriangles;
                nodes.Add(new SolidNode(nextId++, current[i].Solid, current[i].ZoneIndex, current[i].TriangleCount, locked));
            }

            var failedPairs = new HashSet<(int, int)>();
            int failures = 0;

            for (int round = 0; round < 32 && nodes.Count > 1; round++)
            {
                if (IsUserCancelled())
                {
                    cancelledByUser = true;
                    break;
                }
                if (totalSw.Elapsed.TotalSeconds >= maxMergeSeconds)
                {
                    timeLimitReached = true;
                    break;
                }

                nodes.Sort((x, y) => x.TriCount.CompareTo(y.TriCount));
                var nextRound = new List<SolidNode>((nodes.Count + 1) / 2);
                var used = new bool[nodes.Count];
                bool anyMerged = false;

                for (int i = 0; i < nodes.Count; i++)
                {
                    if (used[i]) continue;
                    if (IsUserCancelled())
                    {
                        cancelledByUser = true;
                        break;
                    }
                    if (totalSw.Elapsed.TotalSeconds >= maxMergeSeconds)
                    {
                        timeLimitReached = true;
                        break;
                    }

                    SolidNode a = nodes[i];
                    if (a.LockedFromMerge)
                    {
                        used[i] = true;
                        nextRound.Add(a);
                        continue;
                    }

                    int partnerIdx = -1;
                    for (int j = i + 1; j < nodes.Count; j++)
                    {
                        if (used[j] || nodes[j].LockedFromMerge) continue;
                        if (a.TriCount + nodes[j].TriCount > maxMergedTriangles) continue;
                        if (!failedPairs.Contains(PairKey(a.Id, nodes[j].Id)))
                        {
                            partnerIdx = j;
                            break;
                        }
                    }

                    if (partnerIdx < 0)
                    {
                        used[i] = true;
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

                for (int i = 0; i < nodes.Count; i++)
                {
                    if (!used[i]) nextRound.Add(nodes[i]);
                }

                nodes = nextRound;
                if (cancelledByUser || timeLimitReached || !anyMerged) break;
            }

            if (failures > 0)
            {
                warnings.Add($"Có {failures} cặp vùng rời không thể Boolean Union; hệ thống giữ nguyên các phần còn lại.");
            }

            return NodesToBuiltItems(nodes);
        }

        private static List<(int A, int B)> FindAdjacentCandidatePairsSweepX(
            List<SolidNode> nodes,
            double touchTol,
            int maxMergedTriangles,
            HashSet<(int, int)> failedPairs)
        {
            var sortedIndices = new List<int>(nodes.Count);
            for (int i = 0; i < nodes.Count; i++)
            {
                if (!nodes[i].LockedFromMerge) sortedIndices.Add(i);
            }

            sortedIndices.Sort((ia, ib) => nodes[ia].Bounds.MinPoint.X.CompareTo(nodes[ib].Bounds.MinPoint.X));

            var pairs = new List<(int A, int B)>(sortedIndices.Count);
            for (int i = 0; i < sortedIndices.Count; i++)
            {
                int idxA = sortedIndices[i];
                SolidNode a = nodes[idxA];
                double aMaxX = a.Bounds.MaxPoint.X + touchTol;

                for (int j = i + 1; j < sortedIndices.Count; j++)
                {
                    int idxB = sortedIndices[j];
                    SolidNode b = nodes[idxB];
                    if (b.Bounds.MinPoint.X > aMaxX) break;

                    if (a.TriCount + b.TriCount > maxMergedTriangles) continue;
                    if (!BoundsTouchYZ(a.Bounds, b.Bounds, touchTol)) continue;
                    if (failedPairs.Contains(PairKey(a.Id, b.Id))) continue;

                    pairs.Add((idxA, idxB));
                }
            }

            return pairs;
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
            Stopwatch pairSw = Stopwatch.StartNew();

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
                        keepA = new SolidNode(a.Id, aBackup, a.ZoneIndex, a.TriCount, a.LockedFromMerge);
                        keepB = new SolidNode(b.Id, bBackup, b.ZoneIndex, b.TriCount, b.LockedFromMerge);
                        return false;
                    }
                }

                pairSw.Stop();
                bool lockHeavy = pairSw.Elapsed.TotalSeconds > HeavyPairCutoffSeconds;
                int combinedTris = a.TriCount + b.TriCount;
                int mergedZone = a.ZoneIndex == b.ZoneIndex ? a.ZoneIndex : -1;

                b.Solid.Dispose();
                aBackup.Dispose();
                bBackup.Dispose();
                merged = new SolidNode(nextId++, a.Solid, mergedZone, combinedTris, lockHeavy);
                return true;
            }
            catch
            {
                try { a.Solid.Dispose(); } catch { }
                try { b.Solid.Dispose(); } catch { }
                if (aBackup != null && bBackup != null)
                {
                    keepA = new SolidNode(a.Id, aBackup, a.ZoneIndex, a.TriCount, a.LockedFromMerge);
                    keepB = new SolidNode(b.Id, bBackup, b.ZoneIndex, b.TriCount, b.LockedFromMerge);
                }
                else
                {
                    aBackup?.Dispose();
                    bBackup?.Dispose();
                }
                return false;
            }
        }

        private static List<BuiltSolidItem> NodesToBuiltItems(List<SolidNode> nodes)
        {
            var result = new List<BuiltSolidItem>(nodes.Count);
            for (int i = 0; i < nodes.Count; i++)
            {
                result.Add(new BuiltSolidItem(nodes[i].Solid, nodes[i].ZoneIndex, nodes[i].TriCount));
            }
            return result;
        }

        private static bool BoundsTouchYZ(Extents3d a, Extents3d b, double tol)
        {
            return a.MinPoint.Y <= b.MaxPoint.Y + tol && a.MaxPoint.Y >= b.MinPoint.Y - tol &&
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
