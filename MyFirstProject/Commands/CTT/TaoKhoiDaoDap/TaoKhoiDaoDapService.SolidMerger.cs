using System;
using System.Collections.Generic;
using System.Diagnostics;

using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.Runtime;

using MyFirstProject.Commands.CTT.TaoKhoiDaoDap.Core;

namespace MyFirstProject.Commands.CTT.TaoKhoiDaoDap
{
    internal static partial class TaoKhoiDaoDapService
    {
        private const double HeavyPairCutoffSeconds = 3.5;
        private const double MaxPredictedPairSeconds = 12.0;

        private sealed class SolidNode
        {
            public int Id;
            public Solid3d Solid;
            public Extents3d Bounds;
            public int ZoneIndex;
            public int TriCount;
            public bool LockedFromMerge;
            public double BoxMeasure;
            public HashSet<EdgeKey2D> BoundaryEdges;
            public HashSet<int> ExactNeighbors = new HashSet<int>();

            public SolidNode(
                int id,
                Solid3d solid,
                int zoneIndex,
                int triCount,
                EdgeKey2D[]? edgeKeys = null,
                HashSet<EdgeKey2D>? existingEdgeSet = null,
                bool lockedFromMerge = false)
            {
                Id = id;
                Solid = solid;
                ZoneIndex = zoneIndex;
                TriCount = triCount;
                LockedFromMerge = lockedFromMerge;
                Bounds = SafeGetExtents(solid);
                BoundaryEdges = existingEdgeSet ?? (edgeKeys != null && edgeKeys.Length > 0
                    ? new HashSet<EdgeKey2D>(edgeKeys)
                    : new HashSet<EdgeKey2D>());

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
            PhaseTelemetry telemetry,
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
                nodes.Add(new SolidNode(nextId++, items[i].Solid, items[i].ZoneIndex, items[i].TriangleCount, items[i].BoundaryEdgeKeys));
            }

            BuildExactNeighborGraph(nodes);

            var failedPairs = new HashSet<(int, int)>();
            int rejectedCount = 0;
            int effectiveMaxTris = Math.Max(600, maxMergedTriangles);
            double maxSecPerTriSq = 0.0;

            for (int round = 0; round < 48 && nodes.Count > 1; round++)
            {
                if (IsUserCancelled())
                {
                    cancelledByUser = true;
                    break;
                }
                double remainingSec = maxMergeSeconds - totalSw.Elapsed.TotalSeconds;
                if (remainingSec <= 0.05)
                {
                    timeLimitReached = true;
                    break;
                }

                List<(int A, int B, bool IsExactEdge)> candidatePairs = FindAdjacentCandidatePairs(
                    nodes, touchTol, effectiveMaxTris, failedPairs);
                if (candidatePairs.Count == 0) break;

                // Ưu tiên tuyệt đối các cặp chia sẻ cạnh biên chung (IsExactEdge = true) và ghép cặp nhỏ trước để cây Boolean cân bằng.
                candidatePairs.Sort((p1, p2) =>
                {
                    int exactCmp = p2.IsExactEdge.CompareTo(p1.IsExactEdge);
                    if (exactCmp != 0) return exactCmp;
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
                var mergedOriginals = new List<(SolidNode Merged, SolidNode OldA, SolidNode OldB)>();
                bool anyMerged = false;

                for (int pi = 0; pi < candidatePairs.Count; pi++)
                {
                    if (IsUserCancelled())
                    {
                        cancelledByUser = true;
                        break;
                    }
                    remainingSec = maxMergeSeconds - totalSw.Elapsed.TotalSeconds;
                    if (remainingSec <= 0.05)
                    {
                        timeLimitReached = true;
                        break;
                    }

                    (int idxA, int idxB, bool isExactEdge) = candidatePairs[pi];
                    if (used[idxA] || used[idxB]) continue;

                    SolidNode a = nodes[idxA];
                    SolidNode b = nodes[idxB];
                    int combinedTris = a.TriCount + b.TriCount;
                    if (combinedTris > effectiveMaxTris) continue;

                    // Bộ bảo vệ dự báo bậc 2 O(F^2): chặn trước khi rơi vào 1 phép ACIS BoolUnite đơn lẻ kéo dài quá ngưỡng.
                    if (combinedTris > 1500 && maxSecPerTriSq > 0.0)
                    {
                        double estSec = maxSecPerTriSq * combinedTris * combinedTris;
                        if (estSec > MaxPredictedPairSeconds || estSec > remainingSec * 1.5)
                        {
                            failedPairs.Add(PairKey(a.Id, b.Id));
                            telemetry.MergeSkippedByGuardCount++;
                            continue;
                        }
                    }

                    used[idxA] = true;
                    used[idxB] = true;

                    bool checkSingle = !isExactEdge && requireSingleBody && a.ZoneIndex != b.ZoneIndex;
                    if (TryUnionNodes(
                        a, b, checkSingle, backupInputs: true, ref nextId,
                        out SolidNode? merged, out SolidNode keepA, out SolidNode keepB, out double pairElapsedSec))
                    {
                        if (pairElapsedSec > telemetry.MaxSingleMergeSeconds)
                        {
                            telemetry.MaxSingleMergeSeconds = pairElapsedSec;
                        }
                        if (combinedTris >= 400 && pairElapsedSec >= 0.25)
                        {
                            double coeff = pairElapsedSec / ((double)combinedTris * combinedTris);
                            if (coeff > maxSecPerTriSq) maxSecPerTriSq = coeff;
                        }
                        if (pairElapsedSec > HeavyPairCutoffSeconds)
                        {
                            merged!.LockedFromMerge = true;
                            effectiveMaxTris = Math.Min(effectiveMaxTris, combinedTris);
                        }

                        telemetry.MergeSuccessCount++;
                        nextRound.Add(merged!);
                        mergedOriginals.Add((merged!, a, b));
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

                UpdateExactNeighborsAfterMerge(nextRound, mergedOriginals);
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
            PhaseTelemetry telemetry,
            ref bool cancelledByUser,
            ref bool timeLimitReached,
            ProgressMeter? progress = null)
        {
            if (items.Count <= 1) return items;

            Stopwatch totalSw = Stopwatch.StartNew();
            double adjacentBudget = Math.Max(1.0, maxMergeSeconds * 0.8);
            bool adjTimeLimit = false;
            List<BuiltSolidItem> current = UnionAdjacentSolids(
                items, 0.01, requireSingleBody: true, maxMergedTriangles, adjacentBudget,
                warnings, telemetry, ref cancelledByUser, ref adjTimeLimit, progress);

            if (cancelledByUser || current.Count <= 1) return current;

            int nextId = 1;
            var nodes = new List<SolidNode>(current.Count);
            for (int i = 0; i < current.Count; i++)
            {
                nodes.Add(new SolidNode(nextId++, current[i].Solid, current[i].ZoneIndex, current[i].TriangleCount, current[i].BoundaryEdgeKeys));
            }

            // Pha B1: Ghép các khối rời nhau hoàn toàn (AABB không giao nhau) -> ACIS BoolUnite chạy O(1) ~1ms, không giới hạn tam giác.
            nodes = MergeDisjointNodesFast(nodes, ref nextId, telemetry, ref cancelledByUser, progress);
            if (cancelledByUser || nodes.Count <= 1) return NodesToBuiltItems(nodes);

            double remainingSec = maxMergeSeconds - totalSw.Elapsed.TotalSeconds;
            if (remainingSec <= 0.05)
            {
                if (adjTimeLimit) timeLimitReached = true;
                return NodesToBuiltItems(nodes);
            }

            // Pha B2: Với các khối còn lại (chạm AABB nhưng chưa ghép được), thử ghép thêm theo cặp nhỏ có bộ bảo vệ tốc độ.
            var failedPairs = new HashSet<(int, int)>();
            int failures = 0;
            double maxSecPerTriSq = 0.0;

            for (int round = 0; round < 24 && nodes.Count > 1; round++)
            {
                if (IsUserCancelled())
                {
                    cancelledByUser = true;
                    break;
                }
                remainingSec = maxMergeSeconds - totalSw.Elapsed.TotalSeconds;
                if (remainingSec <= 0.05)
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
                    remainingSec = maxMergeSeconds - totalSw.Elapsed.TotalSeconds;
                    if (remainingSec <= 0.05)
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
                        int combinedTris = a.TriCount + nodes[j].TriCount;
                        if (combinedTris > maxMergedTriangles) continue;
                        if (failedPairs.Contains(PairKey(a.Id, nodes[j].Id))) continue;

                        if (combinedTris > 1500 && maxSecPerTriSq > 0.0 && BoundsTouchXYZ(a.Bounds, nodes[j].Bounds, 0.01))
                        {
                            double estSec = maxSecPerTriSq * combinedTris * combinedTris;
                            if (estSec > MaxPredictedPairSeconds || estSec > remainingSec * 1.5)
                            {
                                telemetry.MergeSkippedByGuardCount++;
                                continue;
                            }
                        }

                        partnerIdx = j;
                        break;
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
                    int combined = a.TriCount + b.TriCount;

                    if (TryUnionNodes(
                        a, b, requireSingleBody: false, backupInputs: true, ref nextId,
                        out SolidNode? merged, out SolidNode keepA, out SolidNode keepB, out double pairElapsedSec))
                    {
                        if (pairElapsedSec > telemetry.MaxSingleMergeSeconds)
                        {
                            telemetry.MaxSingleMergeSeconds = pairElapsedSec;
                        }
                        if (combined >= 400 && pairElapsedSec >= 0.25 && BoundsTouchXYZ(a.Bounds, b.Bounds, 0.01))
                        {
                            double coeff = pairElapsedSec / ((double)combined * combined);
                            if (coeff > maxSecPerTriSq) maxSecPerTriSq = coeff;
                        }
                        if (pairElapsedSec > HeavyPairCutoffSeconds)
                        {
                            merged!.LockedFromMerge = true;
                        }

                        telemetry.MergeSuccessCount++;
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
                warnings.Add($"Có {failures} cặp không thể Boolean Union; hệ thống giữ nguyên các phần còn lại.");
            }

            return NodesToBuiltItems(nodes);
        }

        private static List<SolidNode> MergeDisjointNodesFast(
            List<SolidNode> nodes,
            ref int nextId,
            PhaseTelemetry telemetry,
            ref bool cancelledByUser,
            ProgressMeter? progress)
        {
            const double disjointGapTol = 0.01;
            var failedPairs = new HashSet<(int, int)>();

            for (int round = 0; round < 32 && nodes.Count > 1; round++)
            {
                if (IsUserCancelled())
                {
                    cancelledByUser = true;
                    break;
                }

                nodes.Sort((x, y) => x.TriCount.CompareTo(y.TriCount));
                var used = new bool[nodes.Count];
                var nextRound = new List<SolidNode>((nodes.Count + 1) / 2);
                bool anyMerged = false;

                for (int i = 0; i < nodes.Count; i++)
                {
                    if (used[i]) continue;
                    if (IsUserCancelled())
                    {
                        cancelledByUser = true;
                        break;
                    }

                    SolidNode a = nodes[i];
                    int partnerIdx = -1;
                    for (int j = i + 1; j < nodes.Count; j++)
                    {
                        if (used[j]) continue;
                        SolidNode cand = nodes[j];
                        if (BoundsTouchXYZ(a.Bounds, cand.Bounds, disjointGapTol)) continue;
                        if (failedPairs.Contains(PairKey(a.Id, cand.Id))) continue;

                        partnerIdx = j;
                        break;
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

                    if (TryUnionNodes(
                        a, b, requireSingleBody: false, backupInputs: true, ref nextId,
                        out SolidNode? merged, out SolidNode keepA, out SolidNode keepB, out double pairElapsedSec))
                    {
                        if (pairElapsedSec > telemetry.MaxSingleMergeSeconds)
                        {
                            telemetry.MaxSingleMergeSeconds = pairElapsedSec;
                        }
                        telemetry.MergeDisjointFastCount++;
                        nextRound.Add(merged!);
                        anyMerged = true;
                    }
                    else
                    {
                        failedPairs.Add(PairKey(a.Id, b.Id));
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
                if (cancelledByUser || !anyMerged) break;
            }

            return nodes;
        }

        private static void BuildExactNeighborGraph(List<SolidNode> nodes)
        {
            var edgeOwners = new Dictionary<EdgeKey2D, List<int>>(nodes.Count * 16);
            for (int ni = 0; ni < nodes.Count; ni++)
            {
                SolidNode node = nodes[ni];
                foreach (EdgeKey2D edge in node.BoundaryEdges)
                {
                    if (!edgeOwners.TryGetValue(edge, out var list))
                    {
                        list = new List<int>(2);
                        edgeOwners[edge] = list;
                    }
                    else
                    {
                        for (int k = 0; k < list.Count; k++)
                        {
                            int otherIdx = list[k];
                            if (otherIdx == ni) continue;
                            node.ExactNeighbors.Add(nodes[otherIdx].Id);
                            nodes[otherIdx].ExactNeighbors.Add(node.Id);
                        }
                    }
                    list.Add(ni);
                }
            }
        }

        private static void UpdateExactNeighborsAfterMerge(
            List<SolidNode> nextRound,
            List<(SolidNode Merged, SolidNode OldA, SolidNode OldB)> mergedOriginals)
        {
            if (mergedOriginals.Count == 0) return;

            var idToNode = new Dictionary<int, SolidNode>(nextRound.Count);
            for (int i = 0; i < nextRound.Count; i++)
            {
                idToNode[nextRound[i].Id] = nextRound[i];
            }

            foreach (var (merged, oldA, oldB) in mergedOriginals)
            {
                merged.ExactNeighbors.Clear();

                void Absorb(SolidNode oldNode)
                {
                    foreach (int nbId in oldNode.ExactNeighbors)
                    {
                        if (nbId == oldA.Id || nbId == oldB.Id || nbId == merged.Id) continue;
                        if (idToNode.TryGetValue(nbId, out SolidNode? nbNode))
                        {
                            nbNode.ExactNeighbors.Remove(oldA.Id);
                            nbNode.ExactNeighbors.Remove(oldB.Id);
                            nbNode.ExactNeighbors.Add(merged.Id);
                            merged.ExactNeighbors.Add(nbId);
                        }
                    }
                }

                Absorb(oldA);
                Absorb(oldB);
            }
        }

        private static List<(int A, int B, bool IsExactEdge)> FindAdjacentCandidatePairs(
            List<SolidNode> nodes,
            double touchTol,
            int maxMergedTriangles,
            HashSet<(int, int)> failedPairs)
        {
            var idToIdx = new Dictionary<int, int>(nodes.Count);
            for (int i = 0; i < nodes.Count; i++)
            {
                idToIdx[nodes[i].Id] = i;
            }

            var seen = new HashSet<(int, int)>();
            var pairs = new List<(int A, int B, bool IsExactEdge)>(nodes.Count);

            // 1. Mọi cặp có cạnh biên chung thực sự (cùng vùng bị tách chunk hoặc 2 vùng chạm nhau theo cạnh).
            for (int i = 0; i < nodes.Count; i++)
            {
                SolidNode a = nodes[i];
                if (a.LockedFromMerge) continue;

                foreach (int nbId in a.ExactNeighbors)
                {
                    if (!idToIdx.TryGetValue(nbId, out int j) || j <= i) continue;
                    SolidNode b = nodes[j];
                    if (b.LockedFromMerge) continue;
                    if (a.TriCount + b.TriCount > maxMergedTriangles) continue;
                    var key = PairKey(a.Id, b.Id);
                    if (failedPairs.Contains(key) || !seen.Add(key)) continue;

                    pairs.Add((i, j, true));
                }
            }

            // 2. Fallback Sweep-and-Prune X chỉ cho các cặp KHÁC vùng (tránh thử sai các chunk cùng vùng không kề cạnh).
            var sortedIndices = new List<int>(nodes.Count);
            for (int i = 0; i < nodes.Count; i++)
            {
                if (!nodes[i].LockedFromMerge) sortedIndices.Add(i);
            }
            sortedIndices.Sort((ia, ib) => nodes[ia].Bounds.MinPoint.X.CompareTo(nodes[ib].Bounds.MinPoint.X));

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

                    if (a.ZoneIndex >= 0 && a.ZoneIndex == b.ZoneIndex) continue;
                    if (a.TriCount + b.TriCount > maxMergedTriangles) continue;
                    if (!BoundsTouchYZ(a.Bounds, b.Bounds, touchTol)) continue;

                    var key = PairKey(a.Id, b.Id);
                    if (failedPairs.Contains(key) || !seen.Add(key)) continue;

                    pairs.Add((idxA, idxB, false));
                }
            }

            return pairs;
        }

        private static bool TryUnionNodes(
            SolidNode a,
            SolidNode b,
            bool requireSingleBody,
            bool backupInputs,
            ref int nextId,
            out SolidNode? merged,
            out SolidNode keepA,
            out SolidNode keepB,
            out double elapsedSeconds)
        {
            merged = null;
            keepA = a;
            keepB = b;
            elapsedSeconds = 0.0;

            Solid3d? aBackup = null;
            Solid3d? bBackup = null;
            Stopwatch pairSw = Stopwatch.StartNew();

            try
            {
                if (backupInputs)
                {
                    aBackup = a.Solid.Clone() as Solid3d;
                    bBackup = b.Solid.Clone() as Solid3d;
                    if (aBackup == null || bBackup == null)
                    {
                        aBackup?.Dispose();
                        bBackup?.Dispose();
                        return false;
                    }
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
                        if (aBackup != null && bBackup != null)
                        {
                            keepA = new SolidNode(a.Id, aBackup, a.ZoneIndex, a.TriCount, existingEdgeSet: a.BoundaryEdges, lockedFromMerge: a.LockedFromMerge);
                            keepB = new SolidNode(b.Id, bBackup, b.ZoneIndex, b.TriCount, existingEdgeSet: b.BoundaryEdges, lockedFromMerge: b.LockedFromMerge);
                            keepA.ExactNeighbors = new HashSet<int>(a.ExactNeighbors);
                            keepB.ExactNeighbors = new HashSet<int>(b.ExactNeighbors);
                        }
                        return false;
                    }
                }

                pairSw.Stop();
                elapsedSeconds = pairSw.Elapsed.TotalSeconds;
                int combinedTris = a.TriCount + b.TriCount;
                int mergedZone = a.ZoneIndex == b.ZoneIndex ? a.ZoneIndex : -1;

                var mergedEdges = new HashSet<EdgeKey2D>(a.BoundaryEdges.Count + b.BoundaryEdges.Count);
                foreach (EdgeKey2D e in a.BoundaryEdges)
                {
                    if (!b.BoundaryEdges.Contains(e)) mergedEdges.Add(e);
                }
                foreach (EdgeKey2D e in b.BoundaryEdges)
                {
                    if (!a.BoundaryEdges.Contains(e)) mergedEdges.Add(e);
                }

                b.Solid.Dispose();
                aBackup?.Dispose();
                bBackup?.Dispose();
                merged = new SolidNode(nextId++, a.Solid, mergedZone, combinedTris, existingEdgeSet: mergedEdges);
                return true;
            }
            catch
            {
                pairSw.Stop();
                elapsedSeconds = pairSw.Elapsed.TotalSeconds;
                try { a.Solid.Dispose(); } catch { }
                try { b.Solid.Dispose(); } catch { }
                if (aBackup != null && bBackup != null)
                {
                    keepA = new SolidNode(a.Id, aBackup, a.ZoneIndex, a.TriCount, existingEdgeSet: a.BoundaryEdges, lockedFromMerge: a.LockedFromMerge);
                    keepB = new SolidNode(b.Id, bBackup, b.ZoneIndex, b.TriCount, existingEdgeSet: b.BoundaryEdges, lockedFromMerge: b.LockedFromMerge);
                    keepA.ExactNeighbors = new HashSet<int>(a.ExactNeighbors);
                    keepB.ExactNeighbors = new HashSet<int>(b.ExactNeighbors);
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

        private static bool BoundsTouchXYZ(Extents3d a, Extents3d b, double tol)
        {
            return a.MinPoint.X <= b.MaxPoint.X + tol && a.MaxPoint.X >= b.MinPoint.X - tol &&
                   BoundsTouchYZ(a, b, tol);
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
