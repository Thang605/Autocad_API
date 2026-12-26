using System.Security.Cryptography;
using System.Text.RegularExpressions;
using MyFirstProject.Shared.Cad;

namespace MyFirstProject.Commands.CT.ChuyenNtdHangLoat;

internal sealed record RoadBatchRow(string Input, string Template, string Output, string Route,
    double East, double North, double Azimuth, bool Local, string CadSource = "");

internal enum BatchStatus { Published, Failed, Cancelled }

internal sealed record BatchResult(int Row, string Route, string Output, BatchStatus Status, string Message)
{
    public string Label => Status switch
    {
        BatchStatus.Published => "Đã giao",
        BatchStatus.Cancelled => "Đã hủy",
        _ => "Lỗi"
    };

    public override string ToString() => $"Hàng {Row} • {Route} • {Label}: {Message}\nĐích: {Output}";
}

// Lớp điều phối không gọi Autodesk. Mỗi lần dựng chỉ được trả về một bản đã mở lại và đối soát.
internal static class RoadBatch
{
    private sealed record Snapshot(string InputHash, string TemplateHash, string CadHash);

    public static async Task<IReadOnlyList<BatchResult>> RunAsync(IReadOnlyList<RoadBatchRow> rows,
        Func<int, string, Task<string>> buildReviewed, IProgress<string> progress, CancellationToken token)
    {
        var errors = FindConflicts(rows);
        var snapshots = new Snapshot?[rows.Count];
        var results = new List<BatchResult>(rows.Count);
        for (int i = 0; i < rows.Count && !token.IsCancellationRequested; i++)
        {
            if (errors[i] != null) continue;
            var row = rows[i];
            progress.Report($"Hàng {i + 1} • {row.Route}: kiểm tra nguồn và đích…");
            try
            {
                Validate(row);
                snapshots[i] = ReadSnapshot(row, token);
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested) { break; }
            catch (Exception ex) { errors[i] = ex.Message; }
        }

        for (int i = 0; i < rows.Count; i++)
        {
            var row = rows[i];
            BatchResult result;
            try
            {
                if (errors[i] is { } error) throw new InvalidDataException(error);
                token.ThrowIfCancellationRequested();
                var message = await PublishAsync(row, snapshots[i]!, i, buildReviewed, token).ConfigureAwait(false);
                result = new(i + 1, row.Route, row.Output, BatchStatus.Published, message);
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested)
            {
                result = new(i + 1, row.Route, row.Output, BatchStatus.Cancelled, "Chưa giao DWG.");
            }
            catch (Exception ex)
            {
                result = new(i + 1, row.Route, row.Output, BatchStatus.Failed, ex.Message);
            }
            results.Add(result);
            progress.Report(result.ToString());
        }
        return results;
    }

    private static string?[] FindConflicts(IReadOnlyList<RoadBatchRow> rows)
    {
        var errors = new string?[rows.Count];
        var drawings = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var templates = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var sources = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        var outputs = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        var codes = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        for (int i = 0; i < rows.Count; i++)
        {
            var r = rows[i];
            Register(codes, r.Route.Trim().Normalize(), i, "mã tuyến");
            Register(sources, Key(r.Input), i, "nguồn NTD");
            Register(outputs, Key(r.Output), i, "đích DWG");
            templates.Add(Key(r.Template));
            if (!string.IsNullOrWhiteSpace(r.CadSource)) drawings.Add(Key(r.CadSource));
        }
        for (int i = 0; i < rows.Count; i++)
            if (templates.Contains(Key(rows[i].Output)) && !string.IsNullOrWhiteSpace(rows[i].Output))
                errors[i] ??= "Đích trùng DWG mẫu.";
            else if (drawings.Contains(Key(rows[i].Output))) errors[i] ??= "Đích trùng DWG tim.";
        return errors;

        static string Key(string path)
        {
            try { return Path.IsPathFullyQualified(path) ? Path.GetFullPath(path).Normalize() : path; }
            catch (ArgumentException) { return path; } // Validate báo riêng đường dẫn hỏng.
        }

        void Register(Dictionary<string, int> map, string key, int index, string field)
        {
            if (string.IsNullOrWhiteSpace(key) || map.TryAdd(key, index)) return;
            int other = map[key];
            errors[other] ??= $"Trùng {field} với hàng {index + 1}: {key}";
            errors[index] ??= $"Trùng {field} với hàng {other + 1}: {key}";
        }
    }

    private static void Validate(RoadBatchRow row)
    {
        if (!Regex.IsMatch(row.Route.Trim(), @"^[\p{L}\p{M}0-9_ -]{1,64}\z"))
            throw new InvalidDataException("Mã tuyến: 1–64 chữ, số, dấu cách, gạch dưới hoặc gạch ngang.");
        if (row.Local && (row.East != 0 || row.North != 0 || row.Azimuth != 90))
            throw new InvalidDataException("Hệ cục bộ cần gốc (0, 0) và phương vị 90°.");
        if (row.CadSource.Length > 0)
        {
            if (row.Local) throw new InvalidDataException("Không ghép tim CAD với chế độ cục bộ.");
            Extension(row.CadSource, ".dwg", "tim CAD");
            if (string.Equals(Path.GetFullPath(row.CadSource), Path.GetFullPath(row.Template), StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("DWG tim phải khác mẫu.");
        }
        else if (!double.IsFinite(row.East) || !double.IsFinite(row.North))
            throw new InvalidDataException("Nhập tọa độ Đông, Bắc hữu hạn theo mét hoặc chọn Cục bộ.");
        else if (!double.IsFinite(row.Azimuth) || row.Azimuth is < 0 or >= 360)
            throw new InvalidDataException("Nhập phương vị từ 0 đến dưới 360° tính từ Bắc theo chiều kim đồng hồ.");
        Extension(row.Input, ".ntd", "NTD nguồn");
        Extension(row.Template, ".dwg", "DWG mẫu");
        Extension(row.Output, ".dwg", "DWG đích");
        OutputPaths.RequireNew(row.Output);
        if (!Directory.Exists(Path.GetDirectoryName(row.Output)))
            throw new DirectoryNotFoundException("Chọn thư mục đích đã có.");

        static void Extension(string path, string ext, string field)
        {
            if (!string.Equals(Path.GetExtension(path), ext, StringComparison.OrdinalIgnoreCase) ||
                string.IsNullOrWhiteSpace(Path.GetFileNameWithoutExtension(path)))
                throw new InvalidDataException($"Cần đường dẫn {field} có đuôi {ext}: {path}");
        }
    }

    private static Snapshot ReadSnapshot(RoadBatchRow row, CancellationToken token) =>
        new(Hash(row.Input, token), Hash(row.Template, token), row.CadSource.Length == 0 ? "" : Hash(row.CadSource, token));

    private static string Hash(string file, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        string path = OutputPaths.CheckedPath(file);
        OutputPaths.RequireUnlocked(path);
        using var stream = File.Open(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        if (stream.Length == 0) throw new InvalidDataException($"Tệp nguồn rỗng: {file}");
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        byte[] buffer = new byte[81920];
        int count;
        while ((count = stream.Read(buffer)) > 0)
        {
            token.ThrowIfCancellationRequested();
            hash.AppendData(buffer, 0, count);
        }
        return Convert.ToHexString(hash.GetHashAndReset());
    }

    private static async Task<string> PublishAsync(RoadBatchRow row, Snapshot expected, int index,
        Func<int, string, Task<string>> buildReviewed, CancellationToken token)
    {
        VerifySources();
        OutputPaths.RequireNew(row.Output);
        string stage = OutputPaths.Child(Path.GetDirectoryName(row.Output)!, $".ntd-batch-{Guid.NewGuid():N}.dwg");
        OutputPaths.RequireNew(stage);
        try
        {
            string message = await buildReviewed(index, stage).ConfigureAwait(false);
            token.ThrowIfCancellationRequested();
            OutputPaths.CheckedPath(stage);
            OutputPaths.RequireUnlocked(stage);
            if (!File.Exists(stage) || new FileInfo(stage).Length == 0)
                throw new InvalidDataException("Không nhận được tệp sau đối soát.");
            VerifySources();
            OutputPaths.RequireNew(row.Output);
            token.ThrowIfCancellationRequested();
            File.Move(stage, row.Output, overwrite: false);
            return message;
        }
        finally
        {
            try { File.Delete(stage); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            { System.Diagnostics.Trace.WriteLine($"Không dọn được {stage}: {ex.Message}"); }
        }

        void VerifySources()
        {
            if (ReadSnapshot(row, token) != expected)
                throw new IOException($"NTD, tim CAD hoặc mẫu đã thay đổi: {row.Input} / {row.Template}. Hãy kiểm tra lại.");
        }
    }
}
