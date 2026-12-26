using MyFirstProject.Commands.CT.ChuyenNtdHangLoat;

// Chỉ thử điều phối và xuất tệp bằng dữ liệu văn bản, không mô phỏng kết quả Civil.
internal static class BatchChecks
{
    public static void Run()
    {
        var dir = Directory.CreateTempSubdirectory("Kiểm tra NTD-");
        try
        {
            string PathOf(string file) => Path.Combine(dir.FullName, file);
            var a = new RoadBatchRow(PathOf("A.ntd"), PathOf("Mẫu.dwg"), PathOf("KQ.dwg"), "T1", 1, 2, 30, false);
            var b = a with { Input = PathOf("B.ntd"), Route = "T2", Output = PathOf("B.dwg") };
            File.WriteAllText(a.Template, "Mẫu");
            File.WriteAllText(a.Input, "Đo A");
            File.WriteAllText(b.Input, "Đo B");
            CheckCad(a);
            CheckInvalidRows(a, b);
            CheckSafety(a, b);
            CheckCancellation(a, b);
        }
        finally { dir.Delete(true); }
    }

    private static void CheckCad(RoadBatchRow a)
    {
        string path = Path.ChangeExtension(a.Input, ".dwg");
        var cad = a with { CadSource = path, East = double.NaN, North = double.NaN, Azimuth = double.NaN };
        File.WriteAllText(path, "Tim");
        Reject([cad with { Local = true }], "cục bộ");
        Reject([cad with { Output = path }], "tim");
        string side = Path.ChangeExtension(path, ".dwl2");
        File.WriteAllText(side, "khóa");
        Reject([cad], ".dwl2");
        File.Delete(side);
        bool called = false;
        var result = RunRows([cad], (_, stage) =>
        {
            called = true; File.Copy(a.Input, stage); File.AppendAllText(path, " đổi"); return "";
        });
        Check(called && result[0].Status == BatchStatus.Failed && !File.Exists(a.Output), "Tim đổi phải chặn giao");
        File.Delete(path);
    }

    private static void CheckInvalidRows(RoadBatchRow a, RoadBatchRow b)
    {
        Reject([a, b with { Output = a.Output.ToUpperInvariant() }], "đích");
        Reject([a, b with { Input = a.Input.ToUpperInvariant() }], "nguồn");
        Reject([a, b with { Route = " t1 " }], "mã");
        Reject([a with { Output = a.Template }], "mẫu");
        Reject([a with { East = double.NaN }], "tọa độ");
        Reject([a with { Azimuth = 360 }], "phương vị");
        Reject([a with { Local = true }], "cục bộ");
        Reject([a with { Output = "kq.dwg" }], "đường dẫn");
        Reject([a with { Route = "?" }], "mã");
        using (File.Open(a.Input, FileMode.Open, FileAccess.Read, FileShare.None)) Reject([a], "A.ntd");
        string sidecar = Path.ChangeExtension(a.Template, ".dwl2");
        File.WriteAllText(sidecar, "khóa");
        Reject([a], ".dwl2");
        File.Delete(sidecar);
    }

    private static void Reject(RoadBatchRow[] rows, string reason)
    {
        int calls = 0;
        var result = RunRows(rows, (i, path) => { calls++; return ""; });
        Check(calls == 0 && result.Count == rows.Length && result.All(r => r.Status == BatchStatus.Failed &&
            r.Message.Contains(reason, StringComparison.OrdinalIgnoreCase)),
            $"Phải chặn tất cả hàng vì {reason}: {string.Join("; ", result.Select(r => r.Message))}");
    }

    private static void CheckSafety(RoadBatchRow a, RoadBatchRow b)
    {
        var result = RunRows([a, b], (i, path) =>
        {
            File.WriteAllText(path, "Dữ liệu");
            if (i == 0) File.WriteAllText(a.Output, "Có trước");
            else File.WriteAllText(Path.ChangeExtension(b.Output, ".dwl"), "khóa");
            return "";
        });
        Check(result.All(r => r.Status == BatchStatus.Failed) && File.ReadAllText(a.Output) == "Có trước" &&
            !File.Exists(b.Output), "Không ghi nếu đích xuất hiện hoặc bị khóa trong lúc chạy");
        File.Delete(Path.ChangeExtension(b.Output, ".dwl"));
        File.Delete(a.Output);
        result = RunRows([a, b], (i, path) =>
        {
            File.WriteAllText(path, "Tạm");
            if (i == 0) File.WriteAllText(a.Input, "Đo C");
            return "";
        });
        Check(result[0].Status == BatchStatus.Failed && !File.Exists(a.Output) && result[1].Status == BatchStatus.Published &&
            File.ReadAllText(b.Output) == "Tạm", "Nguồn đổi nội dung cùng kích thước phải chặn, hàng sau vẫn chạy");
        File.Delete(b.Output);
        result = RunRows([a], (_, _) => "Không có tệp");
        Check(result[0].Status == BatchStatus.Failed && !File.Exists(a.Output), "Thiếu kết quả không được báo đạt");
    }

    private static void CheckCancellation(RoadBatchRow a, RoadBatchRow b)
    {
        using var stop = new CancellationTokenSource();
        int calls = 0;
        var result = RunRows([a, b with { Local = true, East = 0, North = 0, Azimuth = 90 }], (i, stage) =>
        {
            calls++;
            File.Copy(a.Input, stage);
            return "Đã sao chép";
        }, new OnReport(() => { if (File.Exists(a.Output)) stop.Cancel(); }), stop.Token);
        Check(stop.IsCancellationRequested && calls == 1 && result[0].Status == BatchStatus.Published &&
            result[1].Status == BatchStatus.Cancelled && File.ReadAllText(a.Output) == File.ReadAllText(a.Input) &&
            !File.Exists(b.Output), "Hủy sau hàng đầu phải giữ tệp đạt và không chạy hàng sau");
        File.Delete(a.Output);
        using var mid = new CancellationTokenSource();
        result = RunRows([a], (_, stage) => { File.Copy(a.Input, stage); mid.Cancel(); return ""; }, token: mid.Token);
        Check(result[0].Status == BatchStatus.Cancelled && !File.Exists(a.Output) &&
            Directory.GetFiles(Path.GetDirectoryName(a.Input)!).Length == 3, "Hủy trước giao tệp phải dọn bản tạm");
    }

    private static IReadOnlyList<BatchResult> RunRows(RoadBatchRow[] rows, Func<int, string, string> write,
        IProgress<string>? progress = null, CancellationToken token = default) =>
        RoadBatch.RunAsync(rows, (i, stage) => Task.FromResult(write(i, stage)), progress ?? new OnReport(() => { }), token)
            .GetAwaiter().GetResult();

    private sealed class OnReport(Action notify) : IProgress<string>
    {
        public void Report(string value) => notify();
    }

    private static void Check(bool ok, string message)
    {
        if (!ok) throw new InvalidOperationException(message);
    }
}
