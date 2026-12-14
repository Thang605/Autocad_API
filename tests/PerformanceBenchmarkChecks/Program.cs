// (C) Copyright 2026 by T27
// Benchmark tổng hợp N=1.000 vs N=10.000 & kiểm tra bất biến tối ưu hiệu năng (Milestone M8)
using System.Diagnostics;
using System.Text.Json;
using System.Text.RegularExpressions;
using Autodesk.AutoCAD.DatabaseServices;
using MyFirstProject.Commands.CTS.DichChuyenCoc;
using MyFirstProject.Commands.CTS.GopNhomCoc;
using MyFirstProject.Shared.Mcp;

internal static class Program
{
    private static int _passed;
    private static readonly List<string> _failures = new();

    private static int Main()
    {
        Console.WriteLine("=== [1] Synthetic Benchmarks (N = 1,000 vs N = 10,000) ===");
        RunBenchmark(
            "1. Entities: McpEntityFilterSpec + SpatialSummary + Paging",
            BenchmarkEntitiesAndSpatial,
            maxScaleRatio: 25.0);

        RunBenchmark(
            "2. Table Rows: McpBridgeContractCore.ValidateTableRequestSpec",
            BenchmarkTableValidation,
            maxScaleRatio: 25.0);

        RunBenchmark(
            "3. SampleLines Shift: DichChuyenCocCore.Calculate",
            BenchmarkSampleLineShift,
            maxScaleRatio: 25.0);

        RunBenchmark(
            "4. SampleLines Merge: GopNhomCocCore.BuildMergePlan",
            BenchmarkSampleLineMerge,
            maxScaleRatio: 25.0);

        RunBenchmark(
            "5. Parcels Paging & Summary: McpPagingHelper + SpatialSummary",
            BenchmarkParcelsPagingAndSummary,
            maxScaleRatio: 25.0);

        Console.WriteLine("\n=== [2] M8 Source-Invariant Optimization Checks ===");
        RunSourceInvariantChecks();

        Console.WriteLine($"\n=========================================");
        Console.WriteLine($"TỔNG KẾT PerformanceBenchmarkChecks: {_passed} PASS, {_failures.Count} FAIL");
        Console.WriteLine($"=========================================");
        if (_failures.Count > 0)
        {
            foreach (string f in _failures) Console.Error.WriteLine(" - " + f);
            return 1;
        }
        return 0;
    }

    private static void Check(bool condition, string name)
    {
        if (!condition)
        {
            Console.Error.WriteLine("FAIL: " + name);
            _failures.Add(name);
            return;
        }
        Console.WriteLine("PASS: " + name);
        _passed++;
    }

    private static (double Ms, long Bytes) Measure(Action<int> workload, int n)
    {
        workload(Math.Min(200, n)); // warm-up JIT & caches

        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();

        var timings = new List<double>(5);
        var allocs = new List<long>(5);
        for (int run = 0; run < 5; run++)
        {
            long memBefore = GC.GetAllocatedBytesForCurrentThread();
            var sw = Stopwatch.StartNew();
            workload(n);
            sw.Stop();
            long memAfter = GC.GetAllocatedBytesForCurrentThread();
            timings.Add(sw.Elapsed.TotalMilliseconds);
            allocs.Add(Math.Max(0, memAfter - memBefore));
        }

        timings.Sort();
        allocs.Sort();
        return (timings[2], allocs[2]);
    }

    private static void RunBenchmark(string label, Action<int> workload, double maxScaleRatio)
    {
        var (ms1k, bytes1k) = Measure(workload, 1_000);
        var (ms10k, bytes10k) = Measure(workload, 10_000);
        double ratio = ms10k / Math.Max(ms1k, 1.0);
        Console.WriteLine($"[BENCH] {label}");
        Console.WriteLine($"        N=1,000 : {ms1k,7:F3} ms | {bytes1k,11:N0} bytes");
        Console.WriteLine($"        N=10,000: {ms10k,7:F3} ms | {bytes10k,11:N0} bytes | Ratio={ratio:F2}x (< {maxScaleRatio:F1}x)");
        Check(ratio < maxScaleRatio, $"{label} giữ độ phức tạp gần tuyến tính (ratio {ratio:F2}x < {maxScaleRatio:F1}x)");
    }

    private static void BenchmarkEntitiesAndSpatial(int n)
    {
        var items = new List<McpEntitySummaryItem>(n);
        string[] types = { "LINE", "INSERT", "LWPOLYLINE", "TEXT" };
        string[] layers = { "01_TEXT", "12_KY_HIEU_BLOCK", "04_BAO_BT", "07_TRUC" };
        for (int i = 0; i < n; i++)
        {
            double x = (i % 100) * 100.0;
            double y = (i / 100) * 100.0;
            items.Add(new McpEntitySummaryItem
            {
                Handle = (i + 1).ToString("X"),
                Type = types[i % 4],
                Layer = layers[i % 4],
                Color = (i % 7) + 1,
                Space = "model",
                MinX = x,
                MinY = y,
                MaxX = x + 10.0,
                MaxY = y + 10.0,
                HasExtents = true
            });
        }

        using JsonDocument doc = JsonDocument.Parse("{\"types\":[\"INSERT\"],\"layers\":[\"12_KY_HIEU_BLOCK\"],\"bbox\":[0,0,5000,10000]}");
        var filter = McpEntityFilterSpec.Parse(doc.RootElement, "model", allowEmpty: false);

        var matched = new List<McpEntitySummaryItem>(n / 4);
        for (int i = 0; i < items.Count; i++)
        {
            if (filter.Matches(items[i])) matched.Add(items[i]);
        }

        var summary = McpSpatialSummaryBuilder.Build(matched, gridRows: 10, gridCols: 10, topN: 10);
        int pagedCount = 0;
        int offset = 0;
        while (true)
        {
            var slice = McpPagingHelper.Slice(matched, offset, 200);
            pagedCount += slice.Items.Count;
            if (!slice.Truncated || !slice.NextOffset.HasValue) break;
            offset = slice.NextOffset.Value;
        }

        int expected = matched.Count;
        if (expected == 0 || summary.TotalEntities != expected || pagedCount != expected)
            throw new InvalidOperationException($"Entities benchmark mismatch at N={n}: matched={expected}, summary={summary.TotalEntities}, paged={pagedCount}");
    }

    private static void BenchmarkTableValidation(int n)
    {
        var headers = new[] { "STT", "TenCoc", "LyTrinh", "X", "Y", "Z_TN", "Z_TK", "ChenhCao" };
        var rows = new List<IReadOnlyList<string>>(n);
        for (int i = 0; i < n; i++)
        {
            string note = (i % 5 == 0) ? " " : "OK";
            rows.Add(new[]
            {
                (i + 1).ToString(),
                $"C{i + 1}",
                $"Km0+{i * 10:000}",
                "512345.678",
                "2345678.901",
                "10.500",
                note,
                $"=F{i + 3}-G{i + 3}"
            });
        }

        var spec = McpBridgeContractCore.ValidateTableRequestSpec(
            "Bang thong ke coc",
            headers,
            rows,
            new[] { 10.0, 18.0, 20.0, 24.0, 24.0, 16.0, 16.0, 18.0 },
            3.5,
            1.4);

        if (!spec.Ok || spec.RowCount != n + 2 || spec.ColumnCount != 8 ||
            spec.FormulaCellCount != n || spec.BlankCellCount != n / 5)
            throw new InvalidOperationException($"Table benchmark mismatch at N={n}: ok={spec.Ok}, rows={spec.RowCount}, formula={spec.FormulaCellCount}, blank={spec.BlankCellCount}");
    }

    private static void BenchmarkSampleLineShift(int n)
    {
        var stations = new double[n];
        for (int i = 0; i < n; i++) stations[i] = i * 10.0;

        double[] shifted = DichChuyenCocCore.Calculate(
            MoveMode.RelativeValue, stations, 1.25, 0, 0, 0, n * 10.0 + 10.0);

        if (shifted.Length != n || Math.Abs(shifted[0] - 1.25) > 1e-9 ||
            Math.Abs(shifted[n - 1] - ((n - 1) * 10.0 + 1.25)) > 1e-9)
            throw new InvalidOperationException($"SampleLine shift mismatch at N={n}");
    }

    private static void BenchmarkSampleLineMerge(int n)
    {
        int half = n / 2;
        var targets = new List<SampleLineSnapshot>(half);
        var sources = new List<SampleLineSnapshot>(half);
        for (int i = 0; i < half; i++)
        {
            targets.Add(new SampleLineSnapshot
            {
                Id = new ObjectId(i + 1),
                GroupName = "G_Target",
                Name = $"T_{i + 1}",
                Station = i * 20.0,
                HasSectionViews = (i % 10 == 0)
            });

            // 10% trùng lý trình để kích hoạt Overwrite + StationIndex lookup
            double station = (i % 10 == 0) ? (i * 20.0 + 0.1) : (i * 20.0 + 10.0);
            sources.Add(new SampleLineSnapshot
            {
                Id = new ObjectId(half + i + 1),
                GroupName = "G_Src",
                Name = $"S_{i + 1}",
                Station = station
            });
        }

        MergePlan plan = GopNhomCocCore.BuildMergePlan(
            targets, sources, MergeTargetMode.ExistingGroup, "Dich",
            DuplicateStationPolicy.Overwrite, 0.25, Array.Empty<SampleLineGroupInfo>());

        int expectedOverwrite = half / 10;
        if (plan.OverwriteCount != expectedOverwrite ||
            plan.Rows.Count != half + plan.KeptTargetCount ||
            plan.TotalResultCount != half + plan.KeptTargetCount)
            throw new InvalidOperationException($"SampleLine merge mismatch at N={n}: overwrite={plan.OverwriteCount}, total={plan.TotalResultCount}");
    }

    private static void BenchmarkParcelsPagingAndSummary(int n)
    {
        var parcels = new List<McpEntitySummaryItem>(n);
        for (int i = 0; i < n; i++)
        {
            double x = (i % 50) * 40.0;
            double y = (i / 50) * 40.0;
            parcels.Add(new McpEntitySummaryItem
            {
                Handle = (10000 + i).ToString("X"),
                Type = "AECC_PARCEL",
                Layer = (i % 3 == 0) ? "10_RANH_GIOI" : "PARCEL_SUB",
                Space = "model",
                TextContent = $"Lo_{i + 1}",
                MinX = x,
                MinY = y,
                MaxX = x + 35.0,
                MaxY = y + 35.0,
                HasExtents = true
            });
        }

        var summary = McpSpatialSummaryBuilder.Build(parcels, gridRows: 20, gridCols: 20, topN: 5);
        int collected = 0;
        int offset = 0;
        while (true)
        {
            var page = McpPagingHelper.Slice(parcels, offset, 50);
            collected += page.Items.Count;
            if (!page.Truncated || !page.NextOffset.HasValue) break;
            offset = page.NextOffset.Value;
        }

        if (summary.TotalEntities != n || collected != n)
            throw new InvalidOperationException($"Parcels benchmark mismatch at N={n}: summary={summary.TotalEntities}, collected={collected}");
    }

    private static void RunSourceInvariantChecks()
    {
        string? root = FindRepoRoot();
        Check(root != null, "Tìm thấy thư mục gốc repository cho kiểm tra bất biến M8");
        if (root == null) return;

        // 1. SuppressRegenerateTable(true) -> try..finally { SuppressRegenerateTable(false) } trước GenerateLayout()
        VerifySuppressRegeneratePattern(
            Path.Combine(root, "MyFirstProject", "Acad Tool", "38.AT_McpBridge_NativeTable.cs"),
            "CreateNativeTable",
            "tb");

        VerifySuppressRegeneratePattern(
            Path.Combine(root, "MyFirstProject", "Acad Tool", "38.AT_McpBridge_CivilMutations.cs"),
            "DrawStakeTableInModelSpace",
            "tb");

        string utilPath = Path.Combine(root, "MyFirstProject", "Extensions", "02.UtilitiesCAD.cs");
        VerifySuppressRegeneratePattern(utilPath, "CreateTableCoordinate", "table");
        VerifySuppressRegeneratePattern(utilPath, "CreateTableCoordinate2", "table");

        // 2. Loại bỏ quét toàn bộ ModelSpace trong 17.CTSV & DieuChinhDuongTuNhienService
        string xuatKlSrc = File.ReadAllText(Path.Combine(root, "MyFirstProject", "Civil Tool", "17.CTSV_XuatKhoiLuongRaExcel.cs"));
        string getAlignMethod = ExtractMethodBlock(xuatKlSrc, "GetAllAlignmentsWithSampleLineGroups");
        Check(getAlignMethod.Contains("CivilDocument.GetCivilDocument(", StringComparison.Ordinal) &&
              getAlignMethod.Contains("GetAlignmentIds()", StringComparison.Ordinal) &&
              !getAlignMethod.Contains("ModelSpace", StringComparison.Ordinal),
            "17.CTSV GetAllAlignmentsWithSampleLineGroups dùng CivilDocument.GetAlignmentIds(), không quét ModelSpace");

        string dieuChinhSrc = File.ReadAllText(Path.Combine(root, "MyFirstProject", "Commands", "CTS", "DieuChinhDuongTuNhien", "DieuChinhDuongTuNhienService.cs"));
        string findSvMethod = ExtractMethodBlock(dieuChinhSrc, "FindTargetSectionViewContext");
        Check(findSvMethod.Contains("CivilDocument.GetCivilDocument(", StringComparison.Ordinal) &&
              findSvMethod.Contains("GetAlignmentIds()", StringComparison.Ordinal) &&
              !findSvMethod.Contains("ModelSpace", StringComparison.Ordinal) &&
              dieuChinhSrc.Contains("SectionViewGroups", StringComparison.Ordinal) &&
              dieuChinhSrc.Contains("IndividualSectionViewGroup", StringComparison.Ordinal),
            "DieuChinhDuongTuNhienService dùng GetAlignmentIds + SectionViewGroups + IndividualSectionViewGroup, không quét ModelSpace");

        // 3. 07.Sampleline.Tables.cs không quét double GetSampleLineIds() và dùng OpenMode.ForRead cho SampleLine
        string slTablesSrc = File.ReadAllText(Path.Combine(root, "MyFirstProject", "Civil Tool", "07.Sampleline.Tables.cs"));
        int getSlCount = Regex.Matches(slTablesSrc, @"\.GetSampleLineIds\(\)").Count;
        Check(getSlCount == 3 && !slTablesSrc.Contains("tr.GetObject(sampleLineId, OpenMode.ForWrite)", StringComparison.Ordinal),
            $"07.Sampleline.Tables.cs gọi GetSampleLineIds() đúng 1 lần/lệnh (count={getSlCount}) và đọc SampleLine bằng ForRead");

        // 4. InspectAllCivil3DData & InspectParcels: cache Dictionary<ObjectId, string> + không lặp parcel_segments trong từng parcel
        string inspectSrc = File.ReadAllText(Path.Combine(root, "MyFirstProject", "Acad Tool", "38.AT_McpBridge_CivilInspection.cs"));
        string inspectHelpersSrc = File.ReadAllText(Path.Combine(root, "MyFirstProject", "Acad Tool", "38.AT_McpBridge_CivilInspectionHelpers.cs"));
        Check(inspectSrc.Contains("Dictionary<ObjectId, string>", StringComparison.Ordinal) &&
              inspectSrc.Contains("CivilInspectNameCache", StringComparison.Ordinal) &&
              inspectHelpersSrc.Contains("CivilInspectNameCache.ResolveName", StringComparison.Ordinal),
            "InspectAllCivil3DData cache ObjectId -> Name bằng Dictionary<ObjectId, string>");
        Check(inspectSrc.Contains("parcel_segments =", StringComparison.Ordinal) &&
              !ExtractMethodBlock(inspectHelpersSrc, "InspectParcels").Contains("parcel_segments =", StringComparison.Ordinal) &&
              inspectHelpersSrc.Contains("parcel_segments_count =", StringComparison.Ordinal),
            "InspectParcels chỉ xuất parcel_segments một lần ở top-level, không lặp O(P x S) trong từng parcel");
    }

    private static void VerifySuppressRegeneratePattern(string filePath, string methodName, string tableVar)
    {
        string src = File.ReadAllText(filePath);
        string body = ExtractMethodBlock(src, methodName);
        int idxTrue = body.IndexOf($"{tableVar}.SuppressRegenerateTable(true)", StringComparison.Ordinal);
        int idxTry = idxTrue >= 0 ? body.IndexOf("try", idxTrue, StringComparison.Ordinal) : -1;
        int idxFinally = idxTry >= 0 ? body.IndexOf("finally", idxTry, StringComparison.Ordinal) : -1;
        int idxFalse = idxFinally >= 0 ? body.IndexOf($"{tableVar}.SuppressRegenerateTable(false)", idxFinally, StringComparison.Ordinal) : -1;
        int idxLayout = idxFalse >= 0 ? body.IndexOf($"{tableVar}.GenerateLayout()", idxFalse, StringComparison.Ordinal) : -1;

        Check(idxTrue >= 0 && idxTry > idxTrue && idxFinally > idxTry && idxFalse > idxFinally && idxLayout > idxFalse,
            $"{Path.GetFileName(filePath)}::{methodName} bọc SuppressRegenerateTable(true/false) trong try/finally trước GenerateLayout()");
    }

    private static string ExtractMethodBlock(string source, string methodName)
    {
        var match = Regex.Match(
            source,
            $@"(?:private|public|internal|protected)\s+(?:static\s+)?[^\r\n;{{}}=]*?\b{Regex.Escape(methodName)}\s*\(");
        if (!match.Success) return "";
        int parenStart = match.Index + match.Length - 1;
        int pDepth = 0;
        int parenEnd = -1;
        for (int i = parenStart; i < source.Length; i++)
        {
            if (source[i] == '(') pDepth++;
            else if (source[i] == ')' && --pDepth == 0) { parenEnd = i; break; }
        }
        if (parenEnd < 0) return "";
        int braceStart = source.IndexOf('{', parenEnd);
        if (braceStart < 0) return "";
        int depth = 0;
        for (int i = braceStart; i < source.Length; i++)
        {
            if (source[i] == '{') depth++;
            else if (source[i] == '}' && --depth == 0)
                return source.Substring(match.Index, i - match.Index + 1);
        }
        return "";
    }

    private static string? FindRepoRoot()
    {
        foreach (string seed in new[] { Directory.GetCurrentDirectory(), AppContext.BaseDirectory })
        {
            DirectoryInfo? dir = new(seed);
            while (dir != null)
            {
                if (File.Exists(Path.Combine(dir.FullName, "MyFirstProject", "Extensions", "02.UtilitiesCAD.cs")))
                    return dir.FullName;
                dir = dir.Parent;
            }
        }
        return null;
    }
}
