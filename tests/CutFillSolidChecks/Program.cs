using System;
using System.Collections.Generic;
using System.Diagnostics;
using MyFirstProject.Commands.CTT.TaoKhoiDaoDap.Core;

namespace CutFillSolidChecks;

internal static class Program
{
    private static int _passed;
    private static int _failed;

    private static int Main()
    {
        Run("1. Thuần Đắp (10x10, Z=10 vs Z=12 -> 200 m3)", TestPureFill);
        Run("2. Thuần Đào (10x10, Z=15 vs Z=10 -> 500 m3)", TestPureCut);
        Run("3. Hai mặt nghiêng cắt nhau tại x=5 (Cut=125, Fill=125)", TestIntersectingSlopes);
        Run("4. Hai lưới lệch pha nhiều túi Đào/Đắp tại tọa độ VN-2000", TestVn2000MultiPocketOverlay);
        Run("5. Đường bao lõm hình chữ L (75 m2 x 4m = 300 m3)", TestConcaveLBoundary);
        Run("6. Lọc nhiễu đồng phẳng 0.0003m < ngưỡng 0.001m", TestCoplanarNoiseFilter);
        Run("7. Điểm chạm 0 ở nội bộ (chóp ngược chạm đáy tại tâm)", TestInteriorZeroPoint);
        Run("8. Hai túi Đắp chạm nhau dọc cạnh 0-chiều-cao (tách vùng sạch)", TestTwoPocketsTouchZeroEdge);
        Run("9. Chia mảnh lưới lớn (>2500 tam giác, max=200/chunk)", TestLargeMeshChunking);
        Run("10. Hàn đỉnh VN-2000 vượt biên nửa ô (3x3 cell welding)", TestHalfCellBoundaryWelding);
        Run("11. CompileNonPinched (váy 1mm mặt nghiêng, tứ giác đứng đồng phẳng)", TestCompileNonPinched);
        Run("12. SplitChunkIntoSubChunks & lọc thể tích nhiễu MinVolumeTolerance", TestSplitSubChunksAndMicroVolumeFilter);
        Run("13. CoalesceSmallAdjacentChunks gộp mảnh nhỏ liền kề trên lưới", TestCoalesceSmallAdjacentChunks);
        Run("14. ResolvePinchVerticesInPlace giữ nguyên vòng khép kín 1 chunk 2-manifold", TestResolvePinchVerticesInPlaceHandle);
        Run("15. BoundaryEdgeKeys khớp cạnh biên chung giữa các mảnh kề", TestBoundaryEdgeKeysMatchAdjacentChunks);
        Run("16. Stress test hành lang >25.000 tam giác hoàn thành dưới 5s", TestLargeCorridorStressUnder5Seconds);

        Console.WriteLine($"\nTổng kết: {_passed} PASS, {_failed} FAIL.");
        return _failed == 0 ? 0 : 1;
    }

    private static void Run(string name, Action test)
    {
        try
        {
            test();
            _passed++;
            Console.WriteLine($"[PASS] {name}");
        }
        catch (Exception ex)
        {
            _failed++;
            Console.WriteLine($"[FAIL] {name}: {ex.Message}");
        }
    }

    private static void TestPureFill()
    {
        var baseTris = BuildGrid(0, 0, 10, 10, 2, 2, (x, y) => 10.0);
        var compTris = BuildGrid(0, 0, 10, 10, 2, 2, (x, y) => 12.0);
        CutFillAnalysisResult res = CutFillOverlayEngine.Analyze(baseTris, compTris);

        AssertNear(res.TotalCutVolume, 0.0, 1e-9, "CutVolume");
        AssertNear(res.TotalFillVolume, 200.0, 1e-9, "FillVolume");
        AssertTrue(res.FillZones.Count == 1, $"Expected 1 fill zone, got {res.FillZones.Count}");
        ValidateAllChunks(res, 1e-9);
    }

    private static void TestPureCut()
    {
        var baseTris = BuildGrid(0, 0, 10, 10, 2, 2, (x, y) => 15.0);
        var compTris = BuildGrid(0, 0, 10, 10, 2, 2, (x, y) => 10.0);
        CutFillAnalysisResult res = CutFillOverlayEngine.Analyze(baseTris, compTris);

        AssertNear(res.TotalCutVolume, 500.0, 1e-9, "CutVolume");
        AssertNear(res.TotalFillVolume, 0.0, 1e-9, "FillVolume");
        AssertTrue(res.CutZones.Count == 1, $"Expected 1 cut zone, got {res.CutZones.Count}");
        ValidateAllChunks(res, 1e-9);
    }

    private static void TestIntersectingSlopes()
    {
        var baseTris = BuildGrid(0, 0, 10, 10, 1, 1, (x, y) => 10.0);
        var compTris = BuildGrid(0, 0, 10, 10, 1, 1, (x, y) => 5.0 + x);
        CutFillAnalysisResult res = CutFillOverlayEngine.Analyze(baseTris, compTris);

        AssertNear(res.TotalCutVolume, 125.0, 1e-8, "CutVolume");
        AssertNear(res.TotalFillVolume, 125.0, 1e-8, "FillVolume");
        AssertNear(res.TotalCutArea, 50.0, 1e-8, "CutArea");
        AssertNear(res.TotalFillArea, 50.0, 1e-8, "FillArea");
        ValidateAllChunks(res, 1e-8);
    }

    private static void TestVn2000MultiPocketOverlay()
    {
        const double ox = 580000.0;
        const double oy = 1200000.0;
        var baseTris = BuildGrid(ox, oy, 40, 40, 10, 10, (x, y) =>
        {
            double lx = (x - ox) * 0.25;
            double ly = (y - oy) * 0.25;
            return 20.0 + 1.5 * Math.Sin(lx) * Math.Cos(ly);
        });
        var compTris = BuildGrid(ox - 1.5, oy - 1.5, 43, 43, 11, 11, (x, y) =>
        {
            double lx = (x - ox) * 0.2;
            double ly = (y - oy) * 0.2;
            return 20.1 + 1.2 * Math.Cos(lx) * Math.Sin(ly);
        });

        CutFillAnalysisResult res = CutFillOverlayEngine.Analyze(baseTris, compTris);
        AssertTrue(res.CutZones.Count >= 2, $"Expected >=2 cut zones, got {res.CutZones.Count}");
        AssertTrue(res.FillZones.Count >= 2, $"Expected >=2 fill zones, got {res.FillZones.Count}");
        ValidateAllChunks(res, 1e-4);
    }

    private static void TestConcaveLBoundary()
    {
        var baseTris = BuildGrid(0, 0, 12, 12, 3, 3, (x, y) => 10.0);
        var compTris = BuildGrid(0, 0, 12, 12, 3, 3, (x, y) => 14.0);
        var lShape = new List<Pt2>
        {
            new Pt2(0, 0),
            new Pt2(10, 0),
            new Pt2(10, 5),
            new Pt2(5, 5),
            new Pt2(5, 10),
            new Pt2(0, 10)
        };

        CutFillAnalysisResult res = CutFillOverlayEngine.Analyze(
            baseTris, compTris, new List<IReadOnlyList<Pt2>> { lShape });

        AssertNear(res.TotalFillArea, 75.0, 1e-6, "L-shape FillArea");
        AssertNear(res.TotalFillVolume, 300.0, 1e-6, "L-shape FillVolume");
        AssertNear(res.TotalCutVolume, 0.0, 1e-9, "L-shape CutVolume");
        ValidateAllChunks(res, 1e-6);
    }

    private static void TestCoplanarNoiseFilter()
    {
        var baseTris = BuildGrid(0, 0, 10, 10, 2, 2, (x, y) => 10.0);
        var compTris = BuildGrid(0, 0, 10, 10, 2, 2, (x, y) => 10.0 + 0.0003 * Math.Sin(x));
        CutFillAnalysisResult res = CutFillOverlayEngine.Analyze(baseTris, compTris, null, minHeightTolerance: 0.001);

        AssertTrue(res.CutZones.Count == 0 && res.FillZones.Count == 0, "Expected 0 zones after noise filter");
    }

    private static void TestInteriorZeroPoint()
    {
        var baseTris = BuildGrid(0, 0, 10, 10, 2, 2, (x, y) => 10.0);
        var compTris = BuildGrid(0, 0, 10, 10, 2, 2, (x, y) =>
        {
            double dx = Math.Abs(x - 5.0);
            double dy = Math.Abs(y - 5.0);
            return (dx < 1e-6 && dy < 1e-6) ? 10.0 : 12.0;
        });

        CutFillAnalysisResult res = CutFillOverlayEngine.Analyze(baseTris, compTris);
        AssertTrue(res.FillZones.Count == 1, $"Expected 1 fill zone, got {res.FillZones.Count}");
        ValidateAllChunks(res, 1e-2);
    }

    private static void TestTwoPocketsTouchZeroEdge()
    {
        var baseTris = BuildGrid(0, 0, 10, 10, 2, 1, (x, y) => 10.0);
        var compTris = BuildGrid(0, 0, 10, 10, 2, 1, (x, y) =>
            Math.Abs(x - 5.0) < 1e-6 ? 10.0 : 12.0);

        CutFillAnalysisResult res = CutFillOverlayEngine.Analyze(baseTris, compTris);
        AssertTrue(res.FillZones.Count == 2, $"Expected 2 separated fill zones along zero edge, got {res.FillZones.Count}");
        AssertNear(res.TotalFillVolume, 100.0, 1e-8, "Two pockets FillVolume");
        ValidateAllChunks(res, 1e-8);
    }

    private static void TestLargeMeshChunking()
    {
        var baseTris = BuildGrid(0, 0, 100, 100, 36, 36, (x, y) => 10.0);
        var compTris = BuildGrid(0, 0, 100, 100, 36, 36, (x, y) => 10.0 + 3.0 * Math.Sin(x * 0.08) * Math.Cos(y * 0.08));

        CutFillAnalysisResult res = CutFillOverlayEngine.Analyze(baseTris, compTris);
        AssertTrue(res.CutZones.Count > 0 && res.FillZones.Count > 0, "Expected both cut and fill zones");

        int totalChunks = 0;
        double sumCutChunkVol = 0.0;
        for (int i = 0; i < res.CutZones.Count; i++)
        {
            var chunks = CutFillMeshBuilder.BuildChunks(res.CutZones[i], i, maxTrianglesPerChunk: 200);
            totalChunks += chunks.Count;
            foreach (PolyhedronChunk ch in chunks)
            {
                ManifoldValidationResult v = CutFillMeshBuilder.ValidateClosedManifold(ch);
                AssertTrue(v.IsValid, $"Cut chunk invalid: {v.Error}");
                sumCutChunkVol += v.SignedVolume;
            }
        }

        double sumFillChunkVol = 0.0;
        for (int i = 0; i < res.FillZones.Count; i++)
        {
            var chunks = CutFillMeshBuilder.BuildChunks(res.FillZones[i], i, maxTrianglesPerChunk: 200);
            totalChunks += chunks.Count;
            foreach (PolyhedronChunk ch in chunks)
            {
                ManifoldValidationResult v = CutFillMeshBuilder.ValidateClosedManifold(ch);
                AssertTrue(v.IsValid, $"Fill chunk invalid: {v.Error}");
                sumFillChunkVol += v.SignedVolume;
            }
        }

        AssertTrue(totalChunks > 10, $"Expected >10 chunks, got {totalChunks}");
        AssertNear(sumCutChunkVol, res.TotalCutVolume, 1e-4, "Chunked CutVolume sum");
        AssertNear(sumFillChunkVol, res.TotalFillVolume, 1e-4, "Chunked FillVolume sum");
    }

    private static void TestHalfCellBoundaryWelding()
    {
        const double ox = 410750.0;
        const double oy = 1323890.0;
        // Hai ô kề nhau cố ý lệch 1.4e-4 m (vượt qua ranh giới ô 2e-4 m nhưng < WeldEps 2e-4 m)
        var baseTris = new List<Tri3D>();
        var compTris = new List<Tri3D>();

        void AddSquare(List<Tri3D> list, double x0, double y0, double x1, double y1, double z)
        {
            if (Tri3D.TryCreate(new Pt3(x0, y0, z), new Pt3(x1, y0, z), new Pt3(x1, y1, z), out var t1)) list.Add(t1);
            if (Tri3D.TryCreate(new Pt3(x0, y0, z), new Pt3(x1, y1, z), new Pt3(x0, y1, z), out var t2)) list.Add(t2);
        }

        double xMidA = ox + 5.0001001;
        double xMidB = ox + 5.0002400; // chênh 1.399e-4 m, rơi sang ô lưới kế tiếp
        AddSquare(baseTris, ox, oy, ox + 10.0, oy + 5.0, 10.0);
        AddSquare(compTris, ox, oy, xMidA, oy + 5.0, 12.0);
        AddSquare(compTris, xMidB, oy, ox + 10.0, oy + 5.0, 12.0);

        CutFillAnalysisResult res = CutFillOverlayEngine.Analyze(baseTris, compTris);
        AssertTrue(res.FillZones.Count == 1, $"Expected 1 welded fill zone across half-cell boundary, got {res.FillZones.Count}");
        ValidateAllChunks(res, 1e-3);
    }

    private static void TestCompileNonPinched()
    {
        var baseTris = BuildGrid(0, 0, 10, 10, 2, 2, (x, y) => 10.0);
        var compTris = BuildGrid(0, 0, 10, 10, 2, 2, (x, y) => 5.0 + x);
        CutFillAnalysisResult res = CutFillOverlayEngine.Analyze(baseTris, compTris);

        AssertTrue(res.CutZones.Count == 1 && res.FillZones.Count == 1, "Expected 1 cut and 1 fill zone");

        var fillChunk = CutFillMeshBuilder.BuildChunks(res.FillZones[0], 0)[0];
        PolyhedronChunk nonPinched = CutFillMeshBuilder.CompileNonPinched(fillChunk, 0.001);

        int quadCount = 0;
        int idx = 0;
        while (idx < nonPinched.FaceStream.Length)
        {
            int count = nonPinched.FaceStream[idx++];
            AssertTrue(count == 3 || count == 4, $"Expected 3 or 4 vertices per face, got {count}");
            if (count == 4)
            {
                quadCount++;
                Pt3 p0 = nonPinched.LocalVertices[nonPinched.FaceStream[idx]];
                Pt3 p1 = nonPinched.LocalVertices[nonPinched.FaceStream[idx + 1]];
                Pt3 p2 = nonPinched.LocalVertices[nonPinched.FaceStream[idx + 2]];
                Pt3 p3 = nonPinched.LocalVertices[nonPinched.FaceStream[idx + 3]];
                // Mặt bên đứng đồng phẳng: (p0, p1) và (p3, p2) có cùng X, Y
                AssertTrue(Math.Abs(p0.X - p1.X) < 1e-9 && Math.Abs(p0.Y - p1.Y) < 1e-9, "Quad side edge u not vertical");
                AssertTrue(Math.Abs(p3.X - p2.X) < 1e-9 && Math.Abs(p3.Y - p2.Y) < 1e-9, "Quad side edge v not vertical");
            }
            idx += count;
        }
        AssertTrue(quadCount > 0, "Expected vertical quad side faces without X-diagonals");

        ManifoldValidationResult v = CutFillMeshBuilder.ValidateClosedManifold(nonPinched);
        AssertTrue(v.IsValid, $"Non-pinched chunk invalid: {v.Error}");
        double relErr = Math.Abs(v.SignedVolume - res.TotalFillVolume) / res.TotalFillVolume;
        AssertTrue(relErr < 0.005, $"Expected <0.5% diff, got {relErr:P3}");
    }

    private static void TestSplitSubChunksAndMicroVolumeFilter()
    {
        var baseTris = BuildGrid(0, 0, 20, 10, 10, 5, (x, y) => 10.0);
        var compTris = BuildGrid(0, 0, 20, 10, 10, 5, (x, y) =>
        {
            if (x <= 10.0) return 11.0; // Vùng lớn 10x10x1 = 100 m3
            // Túi nhiễu nhỏ ở góc (18..20, 8..10) nhưng rất mỏng -> < 0.01 m3
            if (x >= 18.0 && y >= 8.0) return 10.002;
            return 10.0;
        });

        CutFillAnalysisResult res = CutFillOverlayEngine.Analyze(
            baseTris, compTris, null, minHeightTolerance: 0.001, minVolumeTolerance: 0.03);

        AssertTrue(res.FillZones.Count == 1, $"Expected 1 main fill zone, got {res.FillZones.Count}");
        AssertTrue(res.FilteredMicroZoneCount == 1, $"Expected 1 filtered micro zone, got {res.FilteredMicroZoneCount}");

        var mainChunks = CutFillMeshBuilder.BuildChunks(res.FillZones[0], 0, maxTrianglesPerChunk: 200);
        AssertTrue(mainChunks.Count >= 1, "Expected >= 1 chunk");

        var subChunks = CutFillMeshBuilder.SplitChunkIntoSubChunks(mainChunks[0]);
        AssertTrue(subChunks.Count >= 2, $"Expected >= 2 split sub-chunks, got {subChunks.Count}");

        double splitVolSum = 0.0;
        foreach (PolyhedronChunk sub in subChunks)
        {
            ManifoldValidationResult v = CutFillMeshBuilder.ValidateClosedManifold(sub);
            AssertTrue(v.IsValid, $"Split sub-chunk invalid: {v.Error}");
            splitVolSum += v.SignedVolume;
        }
        AssertNear(splitVolSum, res.TotalFillVolume, 1e-6, "Split sub-chunks sum vs TotalFillVolume");
    }

    private static void TestCoalesceSmallAdjacentChunks()
    {
        // Lưới 20x10 = 400 tam giác; đặt maxTrianglesPerChunk = 120 để phát sinh các mảnh rìa nhỏ
        var baseTris = BuildGrid(0, 0, 40, 20, 14, 14, (x, y) => 10.0);
        var compTris = BuildGrid(0, 0, 40, 20, 14, 14, (x, y) => 12.0 + 0.5 * Math.Sin(x * 0.1));
        CutFillAnalysisResult res = CutFillOverlayEngine.Analyze(baseTris, compTris);

        AssertTrue(res.FillZones.Count == 1, $"Expected 1 fill zone, got {res.FillZones.Count}");
        var chunks = CutFillMeshBuilder.BuildChunks(res.FillZones[0], 0, maxTrianglesPerChunk: 120);

        double volSum = 0.0;
        int microCount = 0;
        foreach (PolyhedronChunk ch in chunks)
        {
            ManifoldValidationResult v = CutFillMeshBuilder.ValidateClosedManifold(ch);
            AssertTrue(v.IsValid, $"Coalesced chunk invalid: {v.Error}");
            volSum += v.SignedVolume;
            if (ch.SourceTriangles.Count < 20) microCount++;
        }

        AssertTrue(microCount == 0, $"Expected 0 tiny chunks (<20 tris) after coalescing, got {microCount}");
        AssertNear(volSum, res.TotalFillVolume, 1e-6, "Coalesced chunks volume sum");
    }

    private static void TestResolvePinchVerticesInPlaceHandle()
    {
        // Tạo vòng chữ U khép thành hình vuông lớn có lỗ hổng giữa nhưng 2 cánh chạm nhau tại đúng 1 đỉnh (pinch vertex) -> 1 vùng có 1 handle
        var verts = new List<PrismVertex>
        {
            new PrismVertex(0, 0, 12, 10),   // 0
            new PrismVertex(10, 0, 12, 10),  // 1
            new PrismVertex(10, 10, 12, 10), // 2
            new PrismVertex(0, 10, 12, 10),  // 3
            new PrismVertex(5, 5, 12, 10),   // 4 (đỉnh kẹp chung giữa quạt dưới và quạt trên)
            new PrismVertex(2, 2, 12, 10),   // 5
            new PrismVertex(8, 2, 12, 10),   // 6
            new PrismVertex(8, 8, 12, 10),   // 7
            new PrismVertex(2, 8, 12, 10)    // 8
        };

        // Hai dải nối qua cạnh không kẹp (trái/phải) đồng thời chạm đỉnh 4 ở cả cạnh dưới (5-6) và cạnh trên (8-7) -> đỉnh 4 là đỉnh kẹp của 1 vùng duy nhất
        var tris = new List<PrismTri>
        {
            // Quạt dưới quanh đỉnh 4 + nối sang trái & phải
            new PrismTri(0, 1, 6),
            new PrismTri(0, 6, 5),
            new PrismTri(5, 6, 4),
            new PrismTri(1, 2, 7),
            new PrismTri(1, 7, 6),
            new PrismTri(0, 5, 3),
            new PrismTri(3, 5, 8),
            // Quạt trên quanh đỉnh 4
            new PrismTri(4, 7, 8),
            new PrismTri(8, 7, 2),
            new PrismTri(8, 2, 3)
        };

        double expectedVol = 0.0;
        for (int i = 0; i < tris.Count; i++)
        {
            PrismTri t = tris[i];
            PrismVertex a = verts[t.V0];
            PrismVertex b = verts[t.V1];
            PrismVertex c = verts[t.V2];
            double area2d = 0.5 * Math.Abs((b.X - a.X) * (c.Y - a.Y) - (b.Y - a.Y) * (c.X - a.X));
            expectedVol += area2d * 2.0;
        }

        var zone = new CutFillZoneMesh
        {
            IsCut = false,
            Vertices = verts,
            Triangles = tris,
            AnalyticalVolume = expectedVol,
            Area2D = expectedVol / 2.0,
            MaxThickness = 2.0
        };

        List<PolyhedronChunk> chunks = CutFillMeshBuilder.BuildChunks(
            zone, 0, maxTrianglesPerChunk: 600, preventZeroPinch: true, minEdgeThickness: 0.001, resolvePinchByVertexSplit: true);

        AssertTrue(chunks.Count == 1, $"Expected 1 closed manifold chunk after pinch split, got {chunks.Count}");
        ManifoldValidationResult v = CutFillMeshBuilder.ValidateClosedManifold(chunks[0]);
        AssertTrue(v.IsValid, $"Pinch-resolved chunk invalid: {v.Error}");
        AssertNear(v.SignedVolume, expectedVol, 5e-3, "Pinch-resolved volume");
    }

    private static void TestBoundaryEdgeKeysMatchAdjacentChunks()
    {
        var baseTris = BuildGrid(410500.0, 1324000.0, 40, 20, 20, 10, (x, y) => 10.0);
        var compTris = BuildGrid(410500.0, 1324000.0, 40, 20, 20, 10, (x, y) => 13.0);
        CutFillAnalysisResult res = CutFillOverlayEngine.Analyze(baseTris, compTris);

        AssertTrue(res.FillZones.Count == 1, $"Expected 1 fill zone, got {res.FillZones.Count}");
        List<PolyhedronChunk> chunks = CutFillMeshBuilder.BuildChunks(
            res.FillZones[0], 0, maxTrianglesPerChunk: 120, preventZeroPinch: true, minEdgeThickness: 0.001, resolvePinchByVertexSplit: true);
        AssertTrue(chunks.Count >= 3, $"Expected >=3 chunks, got {chunks.Count}");

        var owner = new Dictionary<EdgeKey2D, int>();
        int sharedPairs = 0;
        for (int ci = 0; ci < chunks.Count; ci++)
        {
            AssertTrue(chunks[ci].BoundaryEdgeKeys.Length > 0, $"Chunk {ci} missing BoundaryEdgeKeys");
            foreach (EdgeKey2D key in chunks[ci].BoundaryEdgeKeys)
            {
                if (owner.TryGetValue(key, out int prevCi) && prevCi != ci)
                {
                    sharedPairs++;
                }
                else
                {
                    owner[key] = ci;
                }
            }
        }
        AssertTrue(sharedPairs >= chunks.Count - 1, $"Expected shared boundary edges between adjacent chunks, got {sharedPairs}");
    }

    private static void TestLargeCorridorStressUnder5Seconds()
    {
        // Mô phỏng hành lang 1.800m x 40m (~28.800 tam giác chồng xếp) với nhiều túi Đào & Đắp
        const double ox = 410500.0;
        const double oy = 1323500.0;
        var baseTris = BuildGrid(ox, oy, 1800.0, 40.0, 240, 15, (x, y) => 600.0 + 2.0 * Math.Sin((x - ox) * 0.02));
        var compTris = BuildGrid(ox, oy, 1800.0, 40.0, 360, 20, (x, y) => 600.0 + 3.0 * Math.Cos((x - ox) * 0.015) + 0.5 * Math.Sin((y - oy) * 0.15));

        Stopwatch sw = Stopwatch.StartNew();
        CutFillAnalysisResult res = CutFillOverlayEngine.Analyze(baseTris, compTris, null, 0.001, 0.01);

        int totalTris = 0;
        int totalChunks = 0;
        for (int i = 0; i < res.CutZones.Count; i++)
        {
            totalTris += res.CutZones[i].Triangles.Count;
            var chunks = CutFillMeshBuilder.BuildChunks(res.CutZones[i], i, 1500, preventZeroPinch: true, minEdgeThickness: 0.001, resolvePinchByVertexSplit: true);
            totalChunks += chunks.Count;
            foreach (PolyhedronChunk ch in chunks)
            {
                ManifoldValidationResult v = CutFillMeshBuilder.ValidateClosedManifold(ch);
                AssertTrue(v.IsValid, $"Stress cut chunk invalid: {v.Error}");
            }
        }
        for (int i = 0; i < res.FillZones.Count; i++)
        {
            totalTris += res.FillZones[i].Triangles.Count;
            var chunks = CutFillMeshBuilder.BuildChunks(res.FillZones[i], i, 1500, preventZeroPinch: true, minEdgeThickness: 0.001, resolvePinchByVertexSplit: true);
            totalChunks += chunks.Count;
            foreach (PolyhedronChunk ch in chunks)
            {
                ManifoldValidationResult v = CutFillMeshBuilder.ValidateClosedManifold(ch);
                AssertTrue(v.IsValid, $"Stress fill chunk invalid: {v.Error}");
            }
        }
        sw.Stop();

        AssertTrue(totalTris > 20000, $"Expected >20000 zone triangles, got {totalTris}");
        AssertTrue(totalChunks > 0, "Expected >0 stress chunks");
        AssertTrue(sw.Elapsed.TotalSeconds < 5.0, $"Stress test exceeded 5s budget: {sw.Elapsed.TotalSeconds:F2}s");
        Console.WriteLine($"    (Stress: {totalTris:N0} tris -> {totalChunks} valid manifold chunks in {sw.Elapsed.TotalSeconds:F2}s)");
    }

    private static void ValidateAllChunks(CutFillAnalysisResult res, double volumeTol)
    {
        double cutSum = 0.0;
        for (int i = 0; i < res.CutZones.Count; i++)
        {
            var chunks = CutFillMeshBuilder.BuildChunks(res.CutZones[i], i);
            AssertTrue(chunks.Count > 0, $"CutZone {i} produced 0 chunks");
            foreach (PolyhedronChunk ch in chunks)
            {
                ManifoldValidationResult v = CutFillMeshBuilder.ValidateClosedManifold(ch);
                AssertTrue(v.IsValid, $"Cut chunk invalid: {v.Error}");
                cutSum += v.SignedVolume;
            }
        }

        double fillSum = 0.0;
        for (int i = 0; i < res.FillZones.Count; i++)
        {
            var chunks = CutFillMeshBuilder.BuildChunks(res.FillZones[i], i);
            AssertTrue(chunks.Count > 0, $"FillZone {i} produced 0 chunks");
            foreach (PolyhedronChunk ch in chunks)
            {
                ManifoldValidationResult v = CutFillMeshBuilder.ValidateClosedManifold(ch);
                AssertTrue(v.IsValid, $"Fill chunk invalid: {v.Error}");
                fillSum += v.SignedVolume;
            }
        }

        AssertNear(cutSum, res.TotalCutVolume, volumeTol, "Manifold CutVolume vs Analytical");
        AssertNear(fillSum, res.TotalFillVolume, volumeTol, "Manifold FillVolume vs Analytical");
    }

    private static List<Tri3D> BuildGrid(
        double originX,
        double originY,
        double sizeX,
        double sizeY,
        int nx,
        int ny,
        Func<double, double, double> evalZ)
    {
        var tris = new List<Tri3D>(nx * ny * 2);
        double dx = sizeX / nx;
        double dy = sizeY / ny;

        for (int ix = 0; ix < nx; ix++)
        {
            double x0 = originX + ix * dx;
            double x1 = originX + (ix + 1) * dx;
            for (int iy = 0; iy < ny; iy++)
            {
                double y0 = originY + iy * dy;
                double y1 = originY + (iy + 1) * dy;

                var p00 = new Pt3(x0, y0, evalZ(x0, y0));
                var p10 = new Pt3(x1, y0, evalZ(x1, y0));
                var p11 = new Pt3(x1, y1, evalZ(x1, y1));
                var p01 = new Pt3(x0, y1, evalZ(x0, y1));

                if (Tri3D.TryCreate(p00, p10, p11, out Tri3D t1)) tris.Add(t1);
                if (Tri3D.TryCreate(p00, p11, p01, out Tri3D t2)) tris.Add(t2);
            }
        }
        return tris;
    }

    private static void AssertNear(double actual, double expected, double tol, string label)
    {
        if (Math.Abs(actual - expected) > tol)
        {
            throw new Exception($"{label}: expected {expected:F6}, actual {actual:F6} (diff={Math.Abs(actual - expected):E3})");
        }
    }

    private static void AssertTrue(bool cond, string msg)
    {
        if (!cond) throw new Exception(msg);
    }
}

