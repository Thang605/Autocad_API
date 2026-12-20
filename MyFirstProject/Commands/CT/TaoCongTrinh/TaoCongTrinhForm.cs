using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using MyFirstProject.Shared.UI;

namespace MyFirstProject.Commands.CT.TaoCongTrinh;

internal sealed partial class TaoCongTrinhForm : Form
{
    private readonly Action<TaoCongTrinhOptions?> _checkDrawing;
    private readonly List<string> _log = new();
    private CancellationTokenSource? _operation;
    private ProjectPlan? _plan;
    public IReadOnlyList<string> Log => _log;

    public TaoCongTrinhForm(Action<TaoCongTrinhOptions?> checkDrawing)
    {
        _checkDrawing = checkDrawing;
        _checkDrawing(null);
        BuildLayout();
        RestoreLastSettings();
        _parent.TextChanged += (_, _) => ClearPreview();
        _name.TextChanged += (_, _) => ClearPreview();
        _groups.TextChanged += (_, _) =>
        {
            DrawingComboBoxes.Fill(_group, GroupNames(), DrawingComboBoxes.GetSelectedName(_group));
            ClearPreview();
        };
        _preview.Click += (_, _) => RunOperation(false);
        _apply.Click += (_, _) => RunOperation(true);
        _close.Click += (_, _) =>
        {
            if (_operation != null) RequestStop();
            else DialogResult = _log.Count > 0 ? DialogResult.OK : DialogResult.Cancel;
        };
        FormClosing += (_, e) =>
        {
            if (_operation == null) SaveCurrentSettings();
            else
            {
                e.Cancel = true;
                DialogResult = DialogResult.None;
                RequestStop();
            }
        };
    }

    private void ChooseParent()
    {
        using var picker = new FolderBrowserDialog
        {
            Description = "Chọn thư mục cha của công trình", UseDescriptionForTitle = true,
            ShowNewFolderButton = false, SelectedPath = _parent.Text
        };
        if (picker.ShowDialog(this) == DialogResult.OK) _parent.Text = picker.SelectedPath;
    }

    private void AddFiles()
    {
        string group = DrawingComboBoxes.GetSelectedName(_group);
        if (string.IsNullOrWhiteSpace(group))
        {
            MessageBox.Show(this, "Nhập danh sách nhóm và chọn nhóm đích trước.", Text);
            return;
        }
        using var picker = new OpenFileDialog
        {
            Title = $"Chọn tệp cho nhóm {group}", Filter = "Tất cả tệp (*.*)|*.*", Multiselect = true,
            RestoreDirectory = true, CheckFileExists = true, DereferenceLinks = false
        };
        if (picker.ShowDialog(this) != DialogResult.OK) return;
        foreach (string file in picker.FileNames) AddRow(new(file, group));
        ClearPreview();
        _files.Items[^1].EnsureVisible();
    }

    private void AddRow(ProjectInput input)
    {
        var row = new ListViewItem(input.Group) { Tag = input, ToolTipText = input.Source };
        row.SubItems.Add(input.Source);
        _files.Items.Add(row);
    }

    private void RemoveFiles()
    {
        foreach (var row in _files.SelectedItems.Cast<ListViewItem>().ToArray()) row.Remove();
        ClearPreview();
    }

    private void ClearPreview()
    {
        _plan = null;
        _apply.Enabled = false;
        _report.Clear();
        _status.Text = $"Đã chọn {_files.Items.Count} tệp. Nhấn Xem trước để đối chiếu.";
    }

    private void RequestStop()
    {
        _operation?.Cancel();
        _status.Text = "Đang dừng… Các mục đã ghi sẽ được giữ lại.";
        _close.Enabled = false;
    }

    private void RunOperation(bool write)
    {
        if (_operation != null) return;
        var plan = _plan;
        try
        {
            if (write && (plan == null || plan.HasConflicts || !Confirm(plan))) return;
            var options = ReadOptionsFromControls();
            _checkDrawing(options);
            ClearPreview();
            _operation = new CancellationTokenSource();
            var token = _operation.Token;
            SetBusy(true);
            _status.Text = write ? "Đang đối chiếu lại và ghi hồ sơ…" : "Đang kiểm tra thư mục và nội dung tệp…";
            // Trả về đúng luồng cửa sổ kể cả khi host dùng SynchronizationContext riêng.
            if (write) RunWorker(() => TaoCongTrinhService.Apply(plan!, token), ShowResult);
            else RunWorker(() => TaoCongTrinhService.Preview(options, token), ShowPlan);
        }
        catch (Exception ex) { FinishOperation(() => ShowError(ex)); }
    }

    private void RunWorker<T>(Func<T> work, Action<T> display)
    {
        _ = Task.Run(work).ContinueWith(task => BeginInvoke((Action)(() =>
            FinishOperation(() => display(task.GetAwaiter().GetResult())))), TaskScheduler.Default);
    }

    private void FinishOperation(Action display)
    {
        try { display(); }
        catch (OperationCanceledException) { _status.Text = "Đã hủy xem trước. Chưa ghi hồ sơ."; }
        catch (Exception ex) { ShowError(ex); }
        finally
        {
            _operation?.Dispose();
            _operation = null;
            SetBusy(false);
            _report.Select(0, 0);
            _report.ScrollToCaret();
            _report.Focus();
        }
    }

    private void SetBusy(bool busy)
    {
        _projectBox.Enabled = _inputBox.Enabled = _preview.Enabled = !busy;
        _apply.Enabled = !busy && _plan is { HasConflicts: false };
        _close.Text = busy ? "Hủy xử lý" : "Đóng";
        _close.Enabled = true;
        _projectBox.UseWaitCursor = _inputBox.UseWaitCursor = busy;
    }

    private void ShowError(Exception ex)
    {
        ClearPreview();
        _status.Text = "Chưa thể tiếp tục. Kiểm tra lại thông tin bên dưới.";
        _report.Text = ex.Message;
    }

    private bool Confirm(ProjectPlan plan)
    {
        int warnings = plan.Items.Count(i => i.Warning != null);
        string text = $"{plan.Root}\n\nTạo {plan.CreateCount} nhóm, chép {plan.CopyCount} tệp. " +
            $"Có {warnings} cảnh báo.\nKhông ghi đè. Nếu hủy, các mục đã ghi vẫn còn.\n\nTiếp tục?";
        return MessageBox.Show(this, text, "Xác nhận hồ sơ", MessageBoxButtons.YesNo,
            MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) == DialogResult.Yes;
    }

    private void ShowPlan(ProjectPlan plan)
    {
        int conflicts = plan.Items.Count(i => i.Kind == ProjectAction.Conflict);
        int warnings = plan.Items.Count(i => i.Warning != null);
        _status.Text = $"Tạo {plan.CreateCount} nhóm · Chép {plan.CopyCount} tệp · {warnings} cảnh báo · {conflicts} xung đột";
        var text = new StringBuilder().AppendLine(plan.Root);
        foreach (var item in plan.Items)
        {
            string prefix = item.Kind == ProjectAction.Conflict ? "XUNG ĐỘT: " : "";
            if (item.Source == null) text.AppendLine($"  ├─ {Path.GetFileName(item.Target)}: {prefix}{item.Description}");
            else
            {
                text.AppendLine($"  {item.Location}");
                text.AppendLine($"      {prefix}{item.Description}");
                if (item.Warning != null) text.AppendLine($"      CẢNH BÁO: {item.Warning}");
                if (item.Hash != null) text.AppendLine($"      SHA-256: {item.Hash}");
            }
        }
        _report.Text = text.ToString();
        _plan = plan;
    }

    private void ShowResult(ProjectResult result)
    {
        _status.Text = result.Summary;
        var lines = new List<string> { result.Summary };
        if (result.Error != null) lines.Add(result.Error);
        foreach (var item in result.Completed) lines.Add($"{item.Location} — {item.Description}");
        _report.Lines = lines.ToArray();
        _log.AddRange(lines);
    }
}
