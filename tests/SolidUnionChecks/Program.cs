using System;
using System.Collections.Generic;
using System.Linq;

using MyFirstProject.Commands.AT.Gop3DSolid.Core;

internal static class Program
{
    private static int _checks;

    private static int Main()
    {
        try
        {
            VerifyComputeGroupShift();
            VerifyComputePairShift();
            VerifyFindTouchingMatching();
            VerifyFindDisjointAndFallbackBinaryTree100();
            VerifyFindFallbackMatching();
            VerifyPartitionGroups();

            Console.WriteLine($"PASS: {_checks} SolidUnionPlanner checks.");
            return 0;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"FAIL: {ex}");
            return 1;
        }
    }

    private static void VerifyComputeGroupShift()
    {
        var vn2000 = new[]
        {
            new SolidBounds3D(606940.4, 1389480.8, 518.2, 606960.4, 1389500.8, 522.2),
            new SolidBounds3D(606945.4, 1389485.8, 519.2, 606955.4, 1389495.8, 521.2)
        };
        ShiftVector3D shift = SolidUnionPlanner.ComputeGroupShift(vn2000);
        Check(Math.Abs(shift.X - (-606950.0)) < 1e-6, "VN-2000 group shift X");
        Check(Math.Abs(shift.Y - (-1389491.0)) < 1e-6, "VN-2000 group shift Y");
        Check(Math.Abs(shift.Z - (-520.0)) < 1e-6, "VN-2000 group shift Z");

        var local = new[]
        {
            new SolidBounds3D(5, 15, 2, 15, 25, 8)
        };
        ShiftVector3D noShift = SolidUnionPlanner.ComputeGroupShift(local);
        Check(noShift.IsZero, "Local small coordinates keep zero group shift");
    }

    private static void VerifyComputePairShift()
    {
        var a = new SolidBounds3D(4990, -10, 0, 5000, 10, 5);
        var b = new SolidBounds3D(5000, -10, 0, 5010, 10, 5);
        ShiftVector3D pairShift = SolidUnionPlanner.ComputePairShift(a, b, threshold: 500.0);
        Check(!pairShift.IsZero, "Long corridor far pair triggers pair shift");
        Check(Math.Abs(pairShift.X - (-5000.0)) < 1e-6, "Pair shift centers X around 0");
        Check(Math.Abs(pairShift.Y) < 1e-6, "Pair shift centers Y around 0");
        Check(Math.Abs(pairShift.Z - (-2.5)) < 1e-6, "Pair shift centers Z around 0");

        var nearA = new SolidBounds3D(0, 0, 0, 10, 10, 5);
        var nearB = new SolidBounds3D(10, 0, 0, 20, 10, 5);
        Check(SolidUnionPlanner.ComputePairShift(nearA, nearB, threshold: 500.0).IsZero, "Near pair skips extra shift");
    }

    private static void VerifyFindTouchingMatching()
    {
        var bounds = new[]
        {
            new SolidBounds3D(0, 0, 0, 10, 10, 5),      // 0: nhẹ (w=5) chạm 1
            new SolidBounds3D(10.005, 0, 0, 20, 10, 5), // 1: nặng (w=100) chạm 0 và 2
            new SolidBounds3D(20, 0, 0, 30, 10, 5),     // 2: nhẹ (w=10) chạm 1
            new SolidBounds3D(20, 0, 0, 30, 10, 5)      // 3: nhẹ (w=8) chồng 2
        };
        var weights = new[] { 5.0, 100.0, 10.0, 8.0 };
        var ids = new[] { 10, 11, 12, 13 };
        var failed = new HashSet<(int, int)>
        {
            SolidUnionPlanner.PairKey(12, 13)
        };

        List<MergePairCandidate> pairs = SolidUnionPlanner.FindTouchingMatching(bounds, weights, ids, failed, touchTol: 0.01);
        Check(pairs.Count == 1, $"Expected 1 non-overlapping pair after blocking (2,3), got {pairs.Count}");
        Check((pairs[0].IndexA == 0 && pairs[0].IndexB == 1) || (pairs[0].IndexA == 1 && pairs[0].IndexB == 0),
            "Lowest weight valid touching pair (0,1) chosen");

        List<MergePairCandidate> twoPairs = SolidUnionPlanner.FindTouchingMatching(
            bounds, weights, ids, new HashSet<(int, int)>(), touchTol: 0.01);
        Check(twoPairs.Count == 2, "Two disjoint touching pairs selected in one round");
        var used = new HashSet<int>();
        foreach (var p in twoPairs)
        {
            Check(used.Add(p.IndexA) && used.Add(p.IndexB), "No duplicate node index in same round");
        }
    }

    private static void VerifyFindDisjointAndFallbackBinaryTree100()
    {
        const int n = 100;
        var bounds = new List<SolidBounds3D>(n);
        var weights = new List<double>(n);
        var ids = new List<int>(n);
        for (int i = 0; i < n; i++)
        {
            double x = i * 50.0;
            bounds.Add(new SolidBounds3D(x, 0, 0, x + 5.0, 5.0, 2.0));
            weights.Add(1.0);
            ids.Add(i + 1);
        }

        var failed = new HashSet<(int, int)>();
        int nextId = n + 1;
        int rounds = 0;

        // Vòng đầu Pha 2 phải ghép ngay được 50 cặp (100 -> 50)
        List<MergePairCandidate> firstRound = SolidUnionPlanner.FindDisjointMatching(bounds, weights, ids, failed, gapTol: 0.01);
        Check(firstRound.Count == 50, $"First disjoint round of 100 pockets must pair 50 pairs, got {firstRound.Count}");

        // Chạy tuần tự Pha 2 (rời nhau) rồi Pha 3 (fallback khi AABB lồng nhau)
        bool inFallback = false;
        while (bounds.Count > 1 && rounds < 20)
        {
            List<MergePairCandidate> pairs = inFallback
                ? SolidUnionPlanner.FindFallbackMatching(bounds, weights, ids, failed)
                : SolidUnionPlanner.FindDisjointMatching(bounds, weights, ids, failed, gapTol: 0.01);

            if (pairs.Count == 0)
            {
                if (inFallback) break;
                inFallback = true;
                continue;
            }

            var used = new bool[bounds.Count];
            var nextBounds = new List<SolidBounds3D>();
            var nextWeights = new List<double>();
            var nextIds = new List<int>();

            foreach (var p in pairs)
            {
                used[p.IndexA] = true;
                used[p.IndexB] = true;
                nextBounds.Add(bounds[p.IndexA].UnionWith(bounds[p.IndexB]));
                nextWeights.Add(weights[p.IndexA] + weights[p.IndexB]);
                nextIds.Add(nextId++);
            }
            for (int i = 0; i < bounds.Count; i++)
            {
                if (!used[i])
                {
                    nextBounds.Add(bounds[i]);
                    nextWeights.Add(weights[i]);
                    nextIds.Add(ids[i]);
                }
            }

            bounds = nextBounds;
            weights = nextWeights;
            ids = nextIds;
            rounds++;
        }

        Check(bounds.Count == 1, $"100 pockets merged to 1 solid via Phase 2 + Phase 3, got {bounds.Count}");
        Check(rounds <= 8, $"Expected <= 8 rounds across Phase 2 + Phase 3, got {rounds}");

        // Kiểm chứng thuần cây nhị phân cân bằng không bị giới hạn AABB: đúng ceil(log2(100)) = 7 vòng
        var fbBounds = Enumerable.Range(0, n)
            .Select(i => new SolidBounds3D(i * 50.0, 0, 0, i * 50.0 + 5.0, 5.0, 2.0))
            .ToList();
        var fbWeights = Enumerable.Repeat(1.0, n).ToList();
        var fbIds = Enumerable.Range(1, n).ToList();
        int fbRounds = 0;
        while (fbBounds.Count > 1 && fbRounds < 20)
        {
            List<MergePairCandidate> pairs = SolidUnionPlanner.FindFallbackMatching(fbBounds, fbWeights, fbIds, failed);
            var used = new bool[fbBounds.Count];
            var nb = new List<SolidBounds3D>();
            var nw = new List<double>();
            var ni = new List<int>();
            foreach (var p in pairs)
            {
                used[p.IndexA] = true;
                used[p.IndexB] = true;
                nb.Add(fbBounds[p.IndexA].UnionWith(fbBounds[p.IndexB]));
                nw.Add(fbWeights[p.IndexA] + fbWeights[p.IndexB]);
                ni.Add(nextId++);
            }
            for (int i = 0; i < fbBounds.Count; i++)
            {
                if (!used[i]) { nb.Add(fbBounds[i]); nw.Add(fbWeights[i]); ni.Add(fbIds[i]); }
            }
            fbBounds = nb;
            fbWeights = nw;
            fbIds = ni;
            fbRounds++;
        }
        Check(fbBounds.Count == 1 && fbRounds == 7, $"Pure binary tree 100 -> 1 in 7 rounds, got {fbBounds.Count} in {fbRounds}");
    }

    private static void VerifyFindFallbackMatching()
    {
        var bounds = new[]
        {
            new SolidBounds3D(0, 0, 0, 10, 10, 10),
            new SolidBounds3D(0, 0, 0, 10, 10, 10),
            new SolidBounds3D(0, 0, 0, 10, 10, 10)
        };
        var weights = new[] { 3.0, 1.0, 2.0 };
        var ids = new[] { 1, 2, 3 };
        var failed = new HashSet<(int, int)> { SolidUnionPlanner.PairKey(2, 3) };

        List<MergePairCandidate> pairs = SolidUnionPlanner.FindFallbackMatching(bounds, weights, ids, failed);
        Check(pairs.Count == 1, "Fallback returns 1 pair");
        Check(SolidUnionPlanner.PairKey(ids[pairs[0].IndexA], ids[pairs[0].IndexB]) == (1, 2),
            "Fallback respects failedPairs and picks next smallest (id 2 + id 1)");
    }

    private static void VerifyPartitionGroups()
    {
        var layers = new[] { "DAP_3D_SOLID", "dao_3d_solid", "DAO_3D_SOLID", "DAP_3D_SOLID" };

        List<SolidGroupPartition> single = SolidUnionPlanner.PartitionGroups(layers, groupByLayer: false);
        Check(single.Count == 1 && single[0].ItemIndices.Count == 4, "AllIntoOne groups all 4 items");

        List<SolidGroupPartition> byLayer = SolidUnionPlanner.PartitionGroups(layers, groupByLayer: true);
        Check(byLayer.Count == 2, "Case-insensitive ByLayer produces 2 groups");
        Check(byLayer[0].GroupName.Equals("DAO_3D_SOLID", StringComparison.OrdinalIgnoreCase), "Sorted group 0 = DAO");
        Check(byLayer[0].ItemIndices.SequenceEqual(new[] { 1, 2 }), "DAO indices [1,2]");
        Check(byLayer[1].GroupName.Equals("DAP_3D_SOLID", StringComparison.OrdinalIgnoreCase), "Sorted group 1 = DAP");
        Check(byLayer[1].ItemIndices.SequenceEqual(new[] { 0, 3 }), "DAP indices [0,3]");
    }

    private static void Check(bool condition, string message)
    {
        _checks++;
        if (!condition) throw new InvalidOperationException($"Check #{_checks} failed: {message}");
    }
}
