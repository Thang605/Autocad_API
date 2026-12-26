using System.Diagnostics;
using System.Text;
using System.Text.Json;

namespace MyFirstProject.Commands.CT.ChuyenNtd;

// This part runs without a CAD document or any Autodesk API call. Each child only sees a disposable copy.
internal static class ChuyenNtdService
{
    internal const string JobKey = "CIVIL3D_NTD_JOB";
    internal const string AssemblyKey = "CIVIL3D_NTD_PLUGIN";
    private const string Prepare = """
        (setvar "TILEMODE" 1)
        (command "_.UCS" "_W")
        (command "_.-LAYER" "_THAW" "*" "_ON" "*" "_UNLOCK" "*" "_S" "0" "")
        (command "_.ERASE" "_ALL" "")
        (command "_.ERASE" "_ALL" "")
        (command "_.QSAVE")
        """;
    private const string Finish = """
        (setvar "HPSCALE" 1.0)
        (setvar "MLEADERSCALE" 1.0)
        (command "_.REGENALL")
        (command "_.ZOOM" "_E")
        (command "_.QSAVE")
        """;

    internal static async Task<NtdModel> PrepareAsync(ChuyenNtdOptions options, IProgress<string> progress, CancellationToken token)
    {
        if (options.CadSource.Length == 0) return options.Prepare(token);
        if (options.Local) throw new InvalidDataException("Không thể dùng tim CAD ở chế độ cục bộ.");
        var dir = Directory.CreateTempSubdirectory("CivilNTD-");
        try
        {
            progress.Report("Đọc gốc và hướng trên bản sao DWG tim…");
            token.ThrowIfCancellationRequested();
            var source = Path.Combine(dir.FullName, "axis.dwg");
            File.Copy(options.CadSource, source);
            File.SetAttributes(source, FileAttributes.Normal);
            var request = new NtdCadRequest(options.CadHandle.Trim(), options.FullAxis);
            File.WriteAllText(Path.Combine(dir.FullName, "request.json"), JsonSerializer.Serialize(request));
            await RunAsync("axis", source, "", token).ConfigureAwait(false);
            var cad = JsonSerializer.Deserialize<NtdCadAxis>(File.ReadAllText(Path.Combine(dir.FullName, "axis.json")))
                ?? throw new InvalidDataException("Thiếu dữ liệu tim CAD.");
            return cad.Bind(options.Input, options.Route.Trim(), options.SplitSteps, options.FullAxis, options.VerifyMetres, token);
        }
        finally
        {
            try { dir.Delete(true); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Trace.WriteLine(e); }
        }
    }

    internal static async Task<string> ExecuteAsync(ChuyenNtdOptions options, NtdModel model,
        IProgress<string> progress, CancellationToken token)
    {
        options.CheckOutput();
        var dir = Directory.CreateTempSubdirectory("CivilNTD-");
        string work = Path.Combine(dir.FullName, "build.dwg");
        string stage = Path.Combine(Path.GetDirectoryName(options.Output)!, $".ntd-{Guid.NewGuid():N}.tmp");
        try
        {
            token.ThrowIfCancellationRequested();
            File.Copy(options.Template, work);
            File.SetAttributes(work, FileAttributes.Normal);
            await File.WriteAllTextAsync(Path.Combine(dir.FullName, "input.json"),
                JsonSerializer.Serialize(new NtdJob(model, options.Local)), token).ConfigureAwait(false);
            progress.Report("Đối chiếu style và loại mô hình minh họa trên bản sao…");
            await RunAsync("template", work, Prepare, token).ConfigureAwait(false);
            progress.Report("Dựng tim, trắc dọc, bề mặt TIN và mặt cắt…");
            await RunAsync("build", work, "(command \"_.REGENALL\")\n(command \"_.QSAVE\")", token).ConfigureAwait(false);
            progress.Report("Xếp nhóm trắc ngang theo kích thước khung sau khi mở lại…");
            await RunAsync("layout", work, Finish, token).ConfigureAwait(false);
            string review = Path.Combine(dir.FullName, "review.dwg");
            File.Copy(work, review);
            progress.Report("Mở lại DWG, kiểm tra cao độ, nhãn và liên kết bảng…");
            await RunAsync("review", review, "", token).ConfigureAwait(false);
            token.ThrowIfCancellationRequested();
            options.CheckOutput();
            File.Copy(work, stage);
            token.ThrowIfCancellationRequested();
            File.Move(stage, options.Output, overwrite: false);
            return $"{options.Output}\n{model.Name}: {model.Profile[^1][0]:N2} m • {model.Sections.Length} mặt cắt • " +
                $"{model.Points.Length} điểm kiểm tra TIN." + (options.Local ? "\nHệ tọa độ cục bộ." : "");
        }
        finally
        {
            try { File.Delete(stage); dir.Delete(true); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Trace.WriteLine(e); }
        }

    }

    private static async Task RunAsync(string phase, string drawing, string commands, CancellationToken token)
    {
        string dll = typeof(ChuyenNtdService).Assembly.Location;
        if (!File.Exists(dll)) throw new FileNotFoundException("Nạp lại DLL plugin từ ổ đĩa trước khi chuyển.");
        string console = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
            "Autodesk", "AutoCAD 2027", "accoreconsole.exe");
        if (!File.Exists(console)) throw new FileNotFoundException("Không tìm thấy Civil 3D 2027 Core Console.");
        var dir = new FileInfo(drawing).Directory!;
        string script = Path.Combine(dir.FullName, phase + ".scr");
        string result = Path.Combine(dir.FullName, phase + ".result");
        // Paths are passed as data, never interpolated into LISP. The script has no user-supplied code.
        string load = $"(command \"_.NETLOAD\" (getenv \"{AssemblyKey}\"))";
        File.WriteAllLines(script, ["(setvar \"FILEDIA\" 0)", load, commands, "_.QUIT", "_Y", ""], Encoding.ASCII);
        var start = new ProcessStartInfo(console)
        {
            UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = dir.FullName,
            RedirectStandardOutput = true, RedirectStandardError = true,
            ArgumentList = { "/product", "C3D", "/i", drawing, "/s", script, "/l", "en-US" }
        };
        start.Environment[JobKey] = script;
        start.Environment[AssemblyKey] = dll.Replace('\\', '/');
        token.ThrowIfCancellationRequested();
        using var child = Process.Start(start) ?? throw new IOException("Không khởi động được Civil 3D.");
        var stdout = child.StandardOutput.ReadToEndAsync();
        var stderr = child.StandardError.ReadToEndAsync();
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
        deadline.CancelAfter(TimeSpan.FromMinutes(12));
        try { await child.WaitForExitAsync(deadline.Token).ConfigureAwait(false); }
        catch (OperationCanceledException)
        {
            if (!child.HasExited) child.Kill(entireProcessTree: true);
            await child.WaitForExitAsync().ConfigureAwait(false);
            token.ThrowIfCancellationRequested();
            throw new TimeoutException("Civil 3D quá thời gian tại bước " + phase);
        }
        string log = ((await stdout.ConfigureAwait(false)) + (await stderr.ConfigureAwait(false))).Replace("\0", "");
        string status = File.Exists(result) ? File.ReadAllText(result) : "";
        if (status != "OK" || child.ExitCode != 0 || log.Contains("INTERNAL ERROR", StringComparison.OrdinalIgnoreCase))
        {
            string reason = status is "" or "OK" ? "Kiểm tra NETLOAD, đường dẫn DLL tin cậy và Civil 3D 2027. " +
                log[Math.Max(0, log.Length - 550)..].Trim() : status;
            throw new InvalidDataException($"Civil 3D ({phase}, mã {child.ExitCode}): {reason}");
        }
    }
}

internal sealed record NtdCadRequest(string Handle, bool FullAxis);
internal sealed record NtdJob(NtdModel Model, bool Local);
