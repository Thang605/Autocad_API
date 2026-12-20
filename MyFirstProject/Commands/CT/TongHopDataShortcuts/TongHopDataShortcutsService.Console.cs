using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using MyFirstProject.Shared.Cad;
using static MyFirstProject.Commands.CT.TongHopDataShortcuts.ShortcutRules;
using App = Autodesk.AutoCAD.ApplicationServices.Application;

namespace MyFirstProject.Commands.CT.TongHopDataShortcuts;

internal static partial class TongHopDataShortcutsService
{
    private const string JobKey = "CIVIL3D_DS_JOB";
    private const string AssemblyKey = "CIVIL3D_DS_PLUGIN";
    private const string FingerprintKey = "CIVIL3D_DS_INPUT";
    private const string Prefix = "CivilShortcuts-";
    internal static bool IsChild => Environment.GetEnvironmentVariable(JobKey) != null &&
        Eq(Path.GetFileName(Environment.ProcessPath), "accoreconsole.exe");

    private static ShortcutResponse ConsoleStep(ShortcutRequest request, ShortcutJournal journal, CancellationToken token)
    {
        journal.Checkpoint(token);
        CheckFiles([request.Input], request.Plan?.Job.Options.Output);
        if (!SamePath(request.Drawing, request.Input.Path)) OutputPaths.RequireUnlocked(request.Drawing);
        var dir = Directory.CreateTempSubdirectory(Prefix);
        try
        {
            var start = PrepareConsole(dir.FullName, request);
            journal.Checkpoint(token);
            using var child = Process.Start(start) ?? throw new IOException("Không mở được Civil 3D Core Console.");
            var stdout = child.StandardOutput.ReadToEndAsync();
            var stderr = child.StandardError.ReadToEndAsync();
            // Không giết tiến trình giữa SaveDataShortcutManager hay khi đang phục hồi dự án.
            using var stop = token.Register(() =>
            {
                try { File.WriteAllText(Path.Combine(dir.FullName, "cancel"), "1"); }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Trace.WriteLine(ex); }
            });
            if (!child.WaitForExit(12 * 60 * 1000))
            {
                File.WriteAllText(Path.Combine(dir.FullName, "cancel"), "1");
                if (!child.WaitForExit(60000))
                {
                    if (!child.HasExited) child.Kill(entireProcessTree: true);
                    child.WaitForExit();
                    RecordEffects(dir.FullName, request, journal);
                    journal.RestoreError = "Core Console quá thời gian. Kiểm tra lại Working Folder và dự án ban đầu.";
                    throw new TimeoutException(journal.RestoreError);
                }
                RecordEffects(dir.FullName, request, journal);
                throw new TimeoutException("Core Console quá thời gian: " + request.Phase);
            }
            RecordEffects(dir.FullName, request, journal);
            var log = (stdout.GetAwaiter().GetResult() + stderr.GetAwaiter().GetResult()).Replace("\0", "");
            var file = Path.Combine(dir.FullName, "response.json");
            if (!File.Exists(file) && File.Exists(Path.Combine(dir.FullName, "switch")))
                journal.RestoreError = "Không xác nhận phục hồi: " + File.ReadAllText(Path.Combine(dir.FullName, "switch"));
            journal.Checkpoint(token);
            Need(File.Exists(file), "Thiếu phản hồi Core Console. Kiểm tra NETLOAD, DLL tin cậy và Civil 3D 2027.");
            var result = JsonSerializer.Deserialize<ShortcutResponse>(File.ReadAllText(file))!;
            journal.RestoreError = result.RestoreError;
            journal.Checkpoint(token);
            if (result.Error != null) throw new InvalidDataException($"{request.Phase} — {request.Drawing}: {result.Error}");
            Need(child.ExitCode == 0 && !log.Contains("INTERNAL ERROR", StringComparison.OrdinalIgnoreCase) &&
                !log.Contains("FATAL ERROR", StringComparison.OrdinalIgnoreCase), "Core Console lỗi: " + request.Phase);
            CheckFiles([request.Input], request.Plan?.Job.Options.Output);
            return result;
        }
        finally
        {
            try { dir.Delete(true); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Trace.WriteLine(ex); }
        }
    }

    private static ProcessStartInfo PrepareConsole(string dir, ShortcutRequest request)
    {
        string dll = typeof(TongHopDataShortcutsService).Assembly.Location;
        string console = Path.Combine(Path.GetDirectoryName(Environment.ProcessPath!)!, "accoreconsole.exe");
        Need(File.Exists(dll) && File.Exists(console), "Không tìm thấy DLL plugin hoặc Core Console cạnh AutoCAD.");
        var bytes = JsonSerializer.SerializeToUtf8Bytes(request);
        var path = Path.Combine(dir, request.Phase + ".json");
        File.WriteAllBytes(path, bytes);
        var script = Path.ChangeExtension(path, ".scr");
        List<string> lines = ["(setvar \"FILEDIA\" 0)", "(setvar \"CMDDIA\" 0)",
            $"(command \"_.NETLOAD\" (getenv \"{AssemblyKey}\"))"];
        if (request.Phase == ShortcutPhase.Compose)
            lines.Add("(if (findfile (getenv \"CIVIL3D_DS_READY\")) (command \"_.QSAVE\"))");
        lines.AddRange(["_.QUIT", "_Y", ""]);
        File.WriteAllLines(script, lines, Encoding.ASCII);
        var start = new ProcessStartInfo(console)
        {
            UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = dir,
            RedirectStandardError = true, RedirectStandardOutput = true,
            ArgumentList = { "/product", "C3D", "/i", request.Drawing, "/s", script, "/l", "en-US" }
        };
        start.Environment[JobKey] = path;
        start.Environment[AssemblyKey] = dll.Replace('\\', '/');
        start.Environment[FingerprintKey] = Convert.ToHexString(SHA256.HashData(bytes));
        start.Environment["CIVIL3D_DS_READY"] = Path.Combine(dir, "ready.ok").Replace('\\', '/');
        start.Environment.Remove("CIVIL3D_NTD_JOB");
        return start;
    }

    private static void RecordEffects(string dir, ShortcutRequest request, ShortcutJournal journal)
    {
        if (request.Phase == ShortcutPhase.Create && File.Exists(Path.Combine(dir, "creating")) &&
            Directory.Exists(request.Plan!.Job.ProjectPath)) journal.CreatedProject = request.Plan.Job.ProjectPath;
        if (request.Phase == ShortcutPhase.Publish && File.Exists(Path.Combine(dir, "saving")))
        {
            var keys = Pending(request.Plan!, request.Drawing);
            if (File.Exists(Path.Combine(dir, "saved"))) journal.Published.AddRange(keys);
            else journal.Unconfirmed = keys;
        }
        var restore = Path.Combine(dir, "restore.error");
        if (File.Exists(restore)) journal.RestoreError = File.ReadAllText(restore);
    }

    private static void ChildCheckpoint(string dir)
    {
        if (File.Exists(Path.Combine(dir, "cancel"))) throw new OperationCanceledException("Đã yêu cầu hủy.");
    }

    internal static void RunChild()
    {
        if (!IsChild || !Eq(typeof(TongHopDataShortcutsService).Assembly.Location.Replace('\\', '/'),
            Environment.GetEnvironmentVariable(AssemblyKey))) return;
        var path = Environment.GetEnvironmentVariable(JobKey)!;
        if (!Path.IsPathFullyQualified(path) || !File.Exists(path)) return;
        var folder = new DirectoryInfo(Path.GetDirectoryName(path)!);
        if (!folder.Name.StartsWith(Prefix, StringComparison.Ordinal) || folder.Parent == null ||
            !SamePath(folder.Parent.FullName, Path.GetTempPath()) || folder.LinkTarget != null) return;
        var dir = folder.FullName;
        var reply = Path.Combine(dir, "response.json");
        if (File.Exists(reply) || File.Exists(Path.Combine(dir, "started"))) return;
        var response = new ShortcutResponse();
        try
        {
            var bytes = File.ReadAllBytes(path);
            Need(Eq(Convert.ToHexString(SHA256.HashData(bytes)), Environment.GetEnvironmentVariable(FingerprintKey)),
                "Dữ liệu yêu cầu không khớp.");
            var request = JsonSerializer.Deserialize<ShortcutRequest>(bytes)!;
            Need(Enum.IsDefined(request.Phase) && Eq(Path.GetFileName(path), request.Phase + ".json"), "Sai giai đoạn.");
            var docs = App.DocumentManager;
            var doc = docs.MdiActiveDocument;
            Need(docs.Count == 1 && doc != null && !doc.IsReadOnly && SamePath(doc.Database.Filename, request.Drawing),
                "Không đúng DWG đã chọn hoặc DWG bị khóa.");
            CheckBinding(request);
            using (File.Open(Path.Combine(dir, "started"), FileMode.CreateNew, FileAccess.Write)) { }
            ChildCheckpoint(dir);
            ProcessDrawing(doc!.Database, request, response, dir);
            ChildCheckpoint(dir);
            if (request.Phase == ShortcutPhase.Compose && response.RestoreError == null)
                File.WriteAllText(Path.Combine(dir, "ready.ok"), "1");
        }
        catch (Exception ex) { response.Error = ex.Message; }
        File.WriteAllText(reply, JsonSerializer.Serialize(response));
    }

    private static void CheckBinding(ShortcutRequest request)
    {
        var plan = request.Plan;
        if (request.Phase is ShortcutPhase.Scan or ShortcutPhase.Publish or ShortcutPhase.Validate)
        {
            Need(SamePath(request.Input.Path, request.Drawing) && Eq(Path.GetExtension(request.Drawing), ".dwg"), "Sai nguồn.");
            Need(request.Input.Stamp.StartsWith(File.GetLastWriteTimeUtc(request.Drawing).Ticks + ":", StringComparison.Ordinal),
                "DWG thay đổi trước khi mở.");
            if (request.Phase == ShortcutPhase.Scan) return;
            Need(plan!.Inputs.Contains(request.Input) && !SamePath(request.Drawing, plan.Job.Options.Template), "Sai tệp nguồn.");
        }
        else
        {
            var name = Path.GetFileNameWithoutExtension(request.Drawing);
            Need(name.StartsWith(".civil-ds-", StringComparison.Ordinal) && Guid.TryParseExact(name[10..], "N", out _) &&
                Eq(Path.GetExtension(request.Drawing), ".dwg") && SamePath(request.Input.Path, plan!.Job.Options.Template) &&
                SamePath(Path.GetDirectoryName(request.Drawing)!, Path.GetDirectoryName(plan.Job.Options.Output)!) &&
                !plan.Inputs.Any(i => SamePath(i.Path, request.Drawing)), "Không phải bản sao tạm được giao.");
        }
        OutputPaths.RequireNew(plan!.Job.Options.Output);
        Need(plan.Inputs.Contains(request.Input), "Đầu vào không có trong kế hoạch.");
        if (request.Phase == ShortcutPhase.Create)
            Need(plan.Job.Options.Create && plan.ProjectId.Length == 0, "Không có chỉ định tạo dự án.");
        if (plan.ProjectStamp.Length > 0) Need(ProjectStamp(plan.Job) == plan.ProjectStamp, "Dự án đã thay đổi. Xem trước lại.");
    }
}
