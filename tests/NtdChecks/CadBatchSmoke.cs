using System.Collections;
using System.Reflection;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;

// Kiểm thử thật, chỉ khi chỉ định rõ DLL và danh sách tuyến. Gọi đúng dịch vụ của giao diện.
internal sealed class CadBatchSmoke : IProgress<string>
{
    private sealed record Row(string Route, string CadSource, string CadHandle, bool FullAxis,
        bool VerifyMetres, string Input, bool SplitSteps, string Template, string Output);
    private sealed record Manifest(int Version, Row[] Routes);
    public void Report(string message) => Console.WriteLine(message);

    public static async Task Run(string[] args)
    {
        if (args.Length != 3) throw new ArgumentException("--cad-ntd <DLL> <danh sách JSON>");
        var manifest = JsonSerializer.Deserialize<Manifest>(File.ReadAllText(args[2]), new JsonSerializerOptions
        {
            RespectRequiredConstructorParameters = true, RespectNullableAnnotations = true,
            UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow
        });
        if (manifest is not { Version: 1, Routes.Length: > 0 }) throw new InvalidDataException("Cần danh sách tuyến phiên bản 1.");
        var plugin = Assembly.LoadFrom(Path.GetFullPath(args[1]));
        var type = plugin.GetType("MyFirstProject.Commands.CT.ChuyenNtd.ChuyenNtdOptions", true)!;
        var service = plugin.GetType("MyFirstProject.Commands.CT.ChuyenNtdHangLoat.ChuyenNtdHangLoatService", true)!;
        var rows = Array.CreateInstance(type, manifest.Routes.Length);
        var hashes = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        for (int i = 0; i < rows.Length; i++)
        {
            var r = manifest.Routes[i];
            ArgumentException.ThrowIfNullOrWhiteSpace(r.CadSource);
            foreach (var path in new[] { r.Input, r.CadSource, r.Template }) hashes[path] = Hash(path);
            var opt = Activator.CreateInstance(type, r.Input, r.Template, r.Output, r.Route,
                double.NaN, double.NaN, double.NaN, false, r.SplitSteps)!;
            foreach (string field in new[] { nameof(r.CadSource), nameof(r.CadHandle), nameof(r.FullAxis), nameof(r.VerifyMetres) })
                type.GetProperty(field)!.SetValue(opt, typeof(Row).GetProperty(field)!.GetValue(r));
            rows.SetValue(opt, i);
        }
        using var cancel = new CancellationTokenSource();
        Console.CancelKeyPress += (_, e) => { e.Cancel = true; cancel.Cancel(); };
        var task = (Task)service.GetMethod("RunAsync")!.Invoke(null, [rows, new CadBatchSmoke(), cancel.Token])!;
        await task;
        var results = ((IEnumerable)task.GetType().GetProperty("Result")!.GetValue(task)!).Cast<object>().ToArray();
        foreach (var (path, hash) in hashes)
            if (Hash(path) != hash) throw new IOException($"Tệp nguồn đã đổi: {path}");
        if (results.Length != rows.Length || results.Any(r => r.GetType().GetProperty("Status")!.GetValue(r)!.ToString() != "Published"))
            throw new InvalidDataException("Có hàng chưa qua hậu kiểm. Xem nhật ký từng hàng.");
        foreach (var row in manifest.Routes)
        {
            if (new FileInfo(row.Output).Length < 1024) throw new IOException("Thiếu kết quả.");
            Console.WriteLine($"ĐẠT: {row.Route} • DWG đã mở lại kiểm tra, nguồn và mẫu không đổi. SHA256: {Hash(row.Output)}");
        }
    }

    private static string Hash(string path)
    {
        using var stream = File.OpenRead(path);
        return Convert.ToHexString(SHA256.HashData(stream));
    }
}
