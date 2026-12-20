using MyFirstProject.Shared.UI;
using Service = MyFirstProject.Commands.CT.TongHopDataShortcuts.TongHopDataShortcutsService;

namespace MyFirstProject.Commands.CT.TongHopDataShortcuts;

internal sealed partial class TongHopDataShortcutsForm : Form
{
    private readonly Func<ShortcutPlan, IProgress<string>, CancellationToken, Task<ShortcutResult>> _execute;
    private ShortcutCatalog? _catalog;
    private ShortcutPlan? _plan;
    private CancellationTokenSource? _operation;
    internal string Summary { get; private set; } = "";

    internal TongHopDataShortcutsForm(Func<ShortcutPlan, IProgress<string>, CancellationToken, Task<ShortcutResult>> execute)
    {
        _execute = execute;
        BuildLayout();
        RestoreLastSettings();
        foreach (var field in new[] { _working, _project, _template, _output })
            field.TextChanged += (_, _) => InvalidatePlan();
        _mode.SelectedIndexChanged += (_, _) => InvalidatePlan();
        _objects.ItemCheck += (_, _) => InvalidatePlan();
        _scan.Click += async (_, _) => await PerformAsync(ScanAsync);
        _preview.Click += async (_, _) => await PerformAsync(PreviewAsync);
        _run.Click += async (_, _) => await PerformAsync(RunAsync);
        _cancel.Click += (_, _) => { if (_operation == null) Close(); else StopOperation(); };
        FormClosing += (_, e) =>
        {
            if (_operation != null) { e.Cancel = true; StopOperation(); }
            else SaveCurrentSettings();
        };
    }

    private void StopOperation()
    {
        _operation?.Cancel();
        _status.Text = "Đang dừng ở bước an toàn. Không đóng Civil 3D.";
    }

    private void InvalidatePlan(bool sources = false)
    {
        _plan = null;
        _run.Enabled = false;
        if (sources)
        {
            if (_catalog != null) _remembered = Selection;
            _catalog = null;
            _objects.Items.Clear();
            _preview.Enabled = false;
        }
        _log.Clear();
        _status.Text = _catalog == null ? "Cần đọc nguồn." : "Chọn đối tượng rồi xem trước.";
    }

    private async Task PerformAsync(Func<IProgress<string>, CancellationToken, Task> action)
    {
        if (_operation != null) return;
        using var cts = new CancellationTokenSource();
        _operation = cts;
        _scan.Enabled = _preview.Enabled = _run.Enabled = _paths.Enabled = _selection.Enabled = false;
        _cancel.Text = "Dừng";
        var progress = new Progress<string>(message =>
        {
            if (!IsDisposed && _operation == cts && !cts.IsCancellationRequested) _status.Text = message;
        });
        try { await action(progress, cts.Token); }
        catch (Exception ex)
        {
            _plan = null;
            _status.Text = ex is OperationCanceledException ? "Đã dừng." : "Không hoàn thành.";
            _log.Text = Summary = ex.Message;
        }
        finally
        {
            _operation = null;
            _cancel.Text = "Đóng";
            _paths.Enabled = _selection.Enabled = _scan.Enabled = true;
            _preview.Enabled = _catalog != null;
            _run.Enabled = _plan != null;
            AcceptButton = _run.Enabled ? _run : _preview.Enabled ? _preview : _scan;
        }
    }

    private async Task ScanAsync(IProgress<string> progress, CancellationToken token)
    {
        InvalidatePlan(true);
        string[] paths = Sources;
        var catalog = await Task.Run(() => Service.Scan(paths, progress, token), token);
        token.ThrowIfCancellationRequested();
        _catalog = catalog;
        foreach (var item in catalog.Items)
            _objects.Items.Add(item.Key, _remembered.Any(k => ShortcutRules.Same(k, item.Key)));
        _status.Text = $"Có {catalog.Items.Length} đối tượng cục bộ từ {paths.Length} bản vẽ.";
    }

    private async Task PreviewAsync(IProgress<string> progress, CancellationToken token)
    {
        InvalidatePlan();
        var job = new ShortcutJob(ReadOptions(), _catalog ?? throw new InvalidOperationException("Hãy đọc nguồn trước."));
        var plan = await Task.Run(() => Service.Preview(job, progress, token), token);
        token.ThrowIfCancellationRequested();
        _plan = plan;
        _status.Text = $"{plan.Steps.Length} mục đã chọn. Dự kiến {plan.Expected.Length} tham chiếu.";
        var lines = new List<string> { (job.Options.Create ? "Tạo dự án: " : "Dự án: ") + job.ProjectPath,
            "Đích: " + job.Options.Output, $"Tham chiếu nền: {plan.Background.Length}" };
        foreach (var step in plan.Steps)
        {
            var action = step.Action switch { ShortcutAction.Publish => "Phát hành và tham chiếu",
                ShortcutAction.Reference => "Tham chiếu", _ => "Giữ" };
            lines.Add($"{action}: {step.Item.Key}");
        }
        _log.Lines = lines.ToArray();
    }

    private async Task RunAsync(IProgress<string> progress, CancellationToken token)
    {
        var plan = _plan ?? throw new InvalidOperationException("Hãy xem trước.");
        var count = plan.Steps.Count(s => s.Action == ShortcutAction.Publish);
        var question = $"{(plan.Job.Options.Create ? "Tạo mới" : "Dùng")} dự án {plan.Job.ProjectPath}\n" +
            $"Phát hành {count} mục. Tạo {plan.Job.Options.Output}\n" +
            "Shortcut đã phát hành có thể còn lại nếu dừng hoặc gặp lỗi. Tiếp tục?";
        if (MessageBox.Show(this, question, "Xác nhận phát hành", MessageBoxButtons.YesNo,
                MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
        _plan = null;
        var result = await _execute(plan, progress, token);
        var message = new List<string>();
        if (result.CreatedProject != null) message.Add("Đã tạo dự án: " + result.CreatedProject);
        message.AddRange(result.Published.Select(k => "Đã phát hành: " + k));
        message.AddRange(result.Unconfirmed.Select(k => "Cần kiểm tra phát hành: " + k));
        if (result.RestoreError != null) message.Add("Lỗi phục hồi dự án: " + result.RestoreError);
        if (result.Error != null) message.Add(result.Error);
        if (result.Output != null) message.Add("DWG: " + result.Output);
        _status.Text = result.Cancelled ? "Đã dừng." : result.Output != null && result.Error == null && result.RestoreError == null
            ? "Đã tạo và kiểm tra bản tổng hợp." : "Chưa hoàn thành. Xem chi tiết bên dưới.";
        _log.Text = Summary = _status.Text + Environment.NewLine + string.Join(Environment.NewLine, message);
    }

    private void PickSources()
    {
        using var dialog = new OpenFileDialog { Filter = "Bản vẽ (*.dwg)|*.dwg", Multiselect = true };
        if (dialog.ShowDialog(this) != DialogResult.OK) return;
        foreach (var path in dialog.FileNames)
            if (!Sources.Contains(path, StringComparer.OrdinalIgnoreCase)) _sources.Items.Add(path);
        InvalidatePlan(true);
    }

    private void RemoveSources()
    {
        foreach (int i in _sources.SelectedIndices.Cast<int>().OrderByDescending(i => i).ToArray()) _sources.Items.RemoveAt(i);
        InvalidatePlan(true);
    }

    private void MarkAll(bool selected)
    {
        for (int i = 0; i < _objects.Items.Count; i++) _objects.SetItemChecked(i, selected);
    }

    private void PickFolder(bool project)
    {
        using var dlg = new FolderBrowserDialog { ShowNewFolderButton = false, Description = project ? "Dự án Data Shortcuts" : "Thư mục làm việc" };
        if (dlg.ShowDialog(this) != DialogResult.OK) return;
        if (!project) { _working.Text = dlg.SelectedPath; return; }
        var dir = new DirectoryInfo(dlg.SelectedPath);
        if (dir.Parent == null) return;
        _working.Text = dir.Parent.FullName;
        _project.Text = dir.Name;
    }

    private void PickTemplate()
    {
        using var dlg = new OpenFileDialog { Filter = "Nền Civil 3D|*.dwg;*.dwt" };
        if (dlg.ShowDialog(this) == DialogResult.OK) _template.Text = dlg.FileName;
    }

    private void PickOutput()
    {
        using var dlg = new SaveFileDialog { Filter = "Bản vẽ mới|*.dwg", DefaultExt = "dwg", OverwritePrompt = false };
        if (dlg.ShowDialog(this) == DialogResult.OK) _output.Text = dlg.FileName;
    }
}
