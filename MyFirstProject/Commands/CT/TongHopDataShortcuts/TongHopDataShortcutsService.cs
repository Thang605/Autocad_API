using System.Diagnostics;
using System.Security.Cryptography;
using MyFirstProject.Shared.Cad;
using static MyFirstProject.Commands.CT.TongHopDataShortcuts.ShortcutRules;

namespace MyFirstProject.Commands.CT.TongHopDataShortcuts;

/// <summary>Điều phối ngoài CAD. Không đưa Document, ObjectId hay Transaction vào tác vụ nền.</summary>
internal static partial class TongHopDataShortcutsService
{
    private static void Need(bool ok, string message)
    {
        if (!ok) throw new InvalidDataException(message);
    }

    private static bool Eq(string? a, string? b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

    private static ShortcutInput Snapshot(string file, bool template = false)
    {
        var path = OutputPaths.CheckedPath(file);
        Need(Eq(Path.GetExtension(path), ".dwg") || (template && Eq(Path.GetExtension(path), ".dwt")),
            "Chọn đúng định dạng bản vẽ: " + file);
        Need(File.Exists(path), "Không tìm thấy: " + path);
        OutputPaths.RequireUnlocked(path);
        try
        {
            using var stream = File.Open(path, FileMode.Open, FileAccess.Read, FileShare.None);
            var stamp = File.GetLastWriteTimeUtc(stream.SafeFileHandle).Ticks + ":" + Convert.ToHexString(SHA256.HashData(stream));
            return new(path, stamp);
        }
        catch (IOException ex) { throw new IOException("Không thể đọc độc quyền; kiểm tra khóa: " + path, ex); }
    }

    private static void CheckFiles(IEnumerable<ShortcutInput> inputs, string? output = null)
    {
        if (output != null) OutputPaths.RequireNew(output);
        foreach (var input in inputs)
            CheckInput(input.Path, input.Stamp, Snapshot(input.Path, true).Stamp, false, false);
    }

    private static string ProjectStamp(ShortcutJob job)
    {
        var folder = OutputPaths.CheckedPath(Path.Combine(job.ProjectPath, "_Shortcuts"), true);
        Need(Directory.Exists(folder), "Không có thư mục Data Shortcuts: " + folder);
        // Chỉ lấy dấu vân tay để phát hiện thay đổi đồng thời; không phân tích hay chỉnh XML.
        var paths = Directory.EnumerateFiles(folder, "*.xml", SearchOption.AllDirectories).Order(StringComparer.OrdinalIgnoreCase);
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        foreach (var path in paths)
        {
            using var stream = File.OpenRead(OutputPaths.CheckedPath(path));
            hash.AppendData(System.Text.Encoding.UTF8.GetBytes(path));
            hash.AppendData(SHA256.HashData(stream));
        }
        return Convert.ToHexString(hash.GetHashAndReset());
    }

    private static void CheckJob(ShortcutJob job)
    {
        var opt = job.Options;
        OutputPaths.CheckName(opt.Project);
        OutputPaths.Child(opt.Working, opt.Project);
        Need(Directory.Exists(opt.Working), "Không có thư mục làm việc.");
        if (opt.Create) OutputPaths.RequireNew(job.ProjectPath);
        else Need(Directory.Exists(job.ProjectPath), "Chưa có dự án: " + job.ProjectPath);
        Need(Eq(Path.GetExtension(opt.Output), ".dwg") && Directory.Exists(Path.GetDirectoryName(opt.Output)),
            "Chọn DWG mới trong thư mục đã có.");
        Need(opt.Selection.Length > 0, "Đánh dấu ít nhất một đối tượng.");
        Need(opt.Sources.SequenceEqual(job.Catalog.Inputs.Select(i => i.Path), StringComparer.OrdinalIgnoreCase),
            "Danh sách nguồn đã đổi. Đọc nguồn lại.");
        CheckFiles(job.Catalog.Inputs, opt.Output);
    }

    internal static ShortcutCatalog Scan(string[] files, IProgress<string> progress, CancellationToken token)
    {
        Need(files.Length > 0, "Chọn ít nhất một DWG nguồn.");
        var inputs = files.Select(path => Snapshot(path)).ToArray();
        Need(inputs.Select(i => i.Path).Distinct(StringComparer.OrdinalIgnoreCase).Count() == inputs.Length,
            "DWG nguồn bị lặp.");
        List<ShortcutItem> items = [];
        string? zone = null;
        foreach (var input in inputs)
        {
            progress.Report("Đọc DWG: " + input.Path);
            var scan = ConsoleStep(new(ShortcutPhase.Scan, input.Path, input), new(), token);
            zone ??= scan.Zone;
            Need(Eq(zone, scan.Zone), "Khác hệ tọa độ: " + input.Path);
            items.AddRange(scan.Items);
        }
        CheckFiles(inputs);
        return new(inputs, items.ToArray(), zone!);
    }

    internal static ShortcutPlan Preview(ShortcutJob job) => Preview(job, new Progress<string>(), default);

    internal static ShortcutPlan Preview(ShortcutJob job, IProgress<string> progress, CancellationToken token)
    {
        CheckJob(job);
        var opt = job.Options;
        var inputs = job.Catalog.Inputs.ToList();
        var template = Snapshot(opt.Template, true);
        Need(!inputs.Any(i => SamePath(i.Path, template.Path)), "Nền không được trùng DWG nguồn.");
        inputs.Add(template);
        var selected = opt.Selection.Select(k => job.Catalog.Items.Single(i => Same(i.Key, k))).ToArray();
        var stamp = opt.Create ? "" : ProjectStamp(job);
        var plan = new ShortcutPlan(job, "", inputs.ToArray(), [], [], stamp);
        progress.Report("Kiểm tra nền, dự án và khóa DREF trên bản sao…");
        using var stage = new Staging(template, opt.Output);
        var check = ConsoleStep(new(ShortcutPhase.Inspect, stage.FileName, template, plan, selected), new(), token);
        var background = check.Items;
        foreach (var path in background.Select(b => b.Key.Source).Distinct(StringComparer.OrdinalIgnoreCase))
        {
            var source = job.Catalog;
            if (!source.Inputs.Any(i => SamePath(i.Path, path)))
            {
                source = Scan([path], progress, token);
                Need(Eq(source.Zone, job.Catalog.Zone), "Nền khác hệ tọa độ nguồn: " + path);
                inputs.AddRange(source.Inputs);
            }
            var refs = background.Where(b => SamePath(b.Key.Source, path)).ToArray();
            Compare(refs, source.Items.Where(i => refs.Any(b => Same(i.Key, b.Key))).ToArray());
        }
        var steps = Order(selected, background).Select(item => new ShortcutStep(item,
            Decide(item.Key, check.Published, background.Select(b => b.Key).ToArray()))).ToArray();
        plan = new(job, check.ProjectId, inputs.ToArray(), background, steps, stamp);
        if (!opt.Create) Preflight(plan, progress, new(), token);
        CheckFiles(plan.Inputs, opt.Output);
        return plan;
    }

    internal static Task<ShortcutResult> RunAsync(ShortcutPlan plan, IProgress<string> progress, CancellationToken token)
        => Task.Run(() => Execute(plan, progress, token));

    private static ShortcutResult Execute(ShortcutPlan plan, IProgress<string> progress, CancellationToken token)
    {
        var journal = new ShortcutJournal();
        try
        {
            journal.Checkpoint(token);
            CheckJob(plan.Job);
            var opt = plan.Job.Options;
            CheckFiles(plan.Inputs, opt.Output);
            var template = plan.Inputs.Single(i => SamePath(i.Path, opt.Template));
            using var stage = new Staging(template, opt.Output);
            if (opt.Create)
            {
                progress.Report("Tạo dự án: " + plan.Job.ProjectPath);
                var created = ConsoleStep(new(ShortcutPhase.Create, stage.FileName, template, plan), journal, token);
                plan = plan with { ProjectId = created.ProjectId, ProjectStamp = ProjectStamp(plan.Job) };
            }
            Preflight(plan, progress, journal, token);
            foreach (var file in plan.Steps.Where(s => s.Action == ShortcutAction.Publish)
                         .Select(s => s.Item.Key.Source).Distinct(StringComparer.OrdinalIgnoreCase))
            {
                journal.Checkpoint(token);
                CheckFiles(plan.Inputs, opt.Output);
                var input = plan.Inputs.Single(i => SamePath(i.Path, file));
                progress.Report("Phát hành: " + file);
                ConsoleStep(new(ShortcutPhase.Publish, file, input, plan), journal, token);
                plan = plan with { ProjectStamp = ProjectStamp(plan.Job) };
            }
            CheckFiles(plan.Inputs, opt.Output);
            progress.Report("Dựng DREF trên bản sao…");
            ConsoleStep(new(ShortcutPhase.Compose, stage.FileName, template, plan), journal, token);
            progress.Report("Mở lại; kiểm tra dự án, liên kết và hình học…");
            ConsoleStep(new(ShortcutPhase.Verify, stage.FileName, template, plan), journal, token);
            CheckFiles(plan.Inputs, opt.Output);
            Need(plan.ProjectStamp == ProjectStamp(plan.Job), "Dự án đã thay đổi khi đối soát.");
            journal.Checkpoint(token);
            OutputPaths.RequireNew(opt.Output);
            File.Move(stage.FileName, opt.Output, overwrite: false);
            return journal.Finish(opt.Output, null);
        }
        catch (Exception ex) { return journal.Finish(null, ex); }
    }

    private static void Preflight(ShortcutPlan plan, IProgress<string> progress, ShortcutJournal journal, CancellationToken token)
    {
        foreach (var input in plan.Inputs.Where(i => !SamePath(i.Path, plan.Job.Options.Template)))
        {
            progress.Report("Đối chiếu lựa chọn xuất: " + input.Path);
            ConsoleStep(new(ShortcutPhase.Validate, input.Path, input, plan), journal, token);
        }
    }

    // Đặt cạnh đích để đường dẫn tương đối của DREF không đổi khi đổi tên DWG.
    private sealed class Staging : IDisposable
    {
        internal string FileName { get; }
        internal Staging(ShortcutInput template, string output)
        {
            FileName = OutputPaths.Child(Path.GetDirectoryName(output)!, $".civil-ds-{Guid.NewGuid():N}.dwg");
            OutputPaths.RequireNew(FileName);
            File.Copy(template.Path, FileName, false);
            try { File.SetAttributes(FileName, FileAttributes.Normal); }
            catch { Dispose(); throw; }
        }

        public void Dispose()
        {
            foreach (var path in new[] { FileName, Path.ChangeExtension(FileName, ".bak") })
                try { File.Delete(path); }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Trace.WriteLine(ex); }
        }
    }
}
