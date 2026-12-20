using System.Globalization;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using MyFirstProject.Shared.Geometry;
using MyFirstProject.Shared.UI;
using CivilAssembly = Autodesk.Civil.DatabaseServices.Assembly;

namespace MyFirstProject.Commands.CTC.KiemTraAssembly;

internal sealed partial class KiemTraAssemblyForm : Form
{
    private readonly Database _db;
    private readonly Editor _ed;
    private CancellationTokenSource? _busy;
    private KiemTraAssemblyReport? _report;

    public KiemTraAssemblyForm(Database db, Editor ed, NamedObjectItem[] assemblies)
    {
        _db = db;
        _ed = ed;
        BuildLayout();
        DrawingComboBoxes.Fill(_source, assemblies);
        RestoreLastSettings();
        _source.SelectedIndexChanged += (_, _) => ResetReport();
        _mode.SelectedIndexChanged += (_, _) => { _criteria.Visible = _mode.SelectedIndex == 1; ResetReport(); };
        _specs.CellValueChanged += (_, _) => ResetReport();
        _tolerance.ValueChanged += (_, _) => ResetReport();
        _problems.CheckedChanged += (_, _) => DisplayReport();
        _pick.Click += (_, _) => PickAssembly();
        _run.Click += async (_, _) => await RunCheckAsync();
        _export.Click += (_, _) => ExportReport();
        _close.Click += (_, _) => { if (_busy == null) Close(); else _busy.Cancel(); };
        FormClosing += (_, e) =>
        {
            if (_busy != null) { e.Cancel = true; _busy.Cancel(); return; }
            SaveCurrentSettings();
        };
        if (assemblies.Length == 0)
        {
            _summary.Text = "Bản vẽ hiện tại chưa có Assembly để kiểm tra.";
            _pick.Enabled = _run.Enabled = false;
        }
    }

    private void PickAssembly()
    {
        try
        {
            var options = new PromptEntityOptions("\nChọn đường gốc Assembly: ");
            options.SetRejectMessage("\nCần chọn Assembly, không chọn riêng cấu kiện.");
            options.AddAllowedClass(typeof(CivilAssembly), true);
            PromptEntityResult picked;
            using (_ed.StartUserInteraction(this)) picked = _ed.GetEntity(options);
            if (picked.Status != PromptStatus.OK) return;
            if (!PersistentState.IsAlive(picked.ObjectId, _db) || !DrawingComboBoxes.SelectById(_source, picked.ObjectId))
                throw new InvalidOperationException("Assembly không thuộc danh sách của bản vẽ này.");
        }
        catch (Exception ex) { Alert(ex); }
    }

    private KiemTraAssemblyOptions Options()
    {
        if (!_specs.EndEdit()) throw new InvalidOperationException("Hãy hoàn tất nhập quy cách.");
        var id = DrawingComboBoxes.GetSelectedId(_source);
        if (!PersistentState.IsAlive(id, _db)) throw new InvalidOperationException("Chọn lại Assembly hợp lệ.");
        var requirements = _mode.SelectedIndex == 1 ? new AssemblyRequirements(ReadSide(0), ReadSide(1)) : new();
        return new(id, (double)_tolerance.Value, requirements);
    }

    private AssemblySideSpec ReadSide(int row)
    {
        double Value(int col, bool positive)
        {
            var cell = _specs[col, row];
            string text = cell.Value?.ToString()?.Trim().Replace(',', '.').Replace('−', '-') ?? "";
            if (double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out double value) &&
                double.IsFinite(value) && (!positive || value > 0)) return value;
            _specs.CurrentCell = cell;
            _specs.Focus();
            throw new ArgumentException($"{_specs[0, row].Value} • {_specs.Columns[col].HeaderText}: " +
                (positive ? "nhập một số dương." : "nhập tỉ số có dấu, ví dụ -0,02."));
        }
        return new(Value(1, true), Value(2, false), Value(3, true), Value(4, false), Value(5, true), Value(6, true));
    }

    private async Task RunCheckAsync()
    {
        if (_busy != null) return;
        ResetReport();
        try
        {
            var options = Options();
            SaveCurrentSettings();
            _busy = new CancellationTokenSource();
            SetBusy(true);
            _summary.Text = "Đang đọc hình học Assembly…";
            _summary.Refresh();
            AssemblySnapshot data;
            using (FormBuilder.WaitCursor(this)) data = KiemTraAssemblyService.Read(_db, options);
            _summary.Text = "Đang kiểm tra… Nhấn Esc để hủy.";
            var token = _busy.Token;
            var spec = options.Requirements;
            double tolerance = options.Tolerance;
            var report = await Task.Run(() => KiemTraAssemblyService.Analyze(data, spec, tolerance, token), token);
            token.ThrowIfCancellationRequested();
            _report = report;
            _summary.Text = report.Summary;
            DisplayReport();
            _ed.WriteMessage("\n[CTC_Kiem_Tra_Assembly] " + report.Summary);
        }
        catch (OperationCanceledException) { _summary.Text = "Đã hủy kiểm tra."; }
        catch (Exception ex) { _summary.Text = "Chưa hoàn tất kiểm tra."; Alert(ex); }
        finally
        {
            _busy?.Dispose();
            _busy = null;
            SetBusy(false);
        }
    }

    private void SetBusy(bool busy)
    {
        _source.Enabled = _mode.Enabled = _criteria.Enabled = _pick.Enabled = _run.Enabled = !busy;
        _tolerance.Enabled = _problems.Enabled = !busy;
        _export.Enabled = !busy && _report != null;
        _close.Text = busy ? "Hủy kiểm tra" : "Đóng";
    }

    private void ResetReport()
    {
        _report = null;
        _results.Rows.Clear();
        _export.Enabled = false;
        _summary.Text = "Nhấn Kiểm tra để đọc lại dữ liệu.";
    }

    private void DisplayReport()
    {
        _results.Rows.Clear();
        if (_report == null) return;
        _results.SuspendLayout();
        try
        {
            foreach (var f in _report.Findings)
            {
                if (_problems.Checked && f.Level == AssemblyLevel.Info) continue;
                int row = _results.Rows.Add(_report.Part(f.Key), KiemTraAssemblyReport.Level(f.Level), f.Message);
                _results.Rows[row].DefaultCellStyle.ForeColor = f.Level switch
                {
                    AssemblyLevel.Error => Color.DarkRed, AssemblyLevel.Unchecked => Color.SaddleBrown, _ => SystemColors.ControlText
                };
            }
        }
        finally { _results.ResumeLayout(); }
    }

    private void ExportReport()
    {
        if (_report == null) return;
        try
        {
            using var dialog = new SaveFileDialog
            {
                Title = "Xuất báo cáo vào tệp mới", Filter = "Văn bản UTF-8 (*.txt)|*.txt", DefaultExt = "txt",
                AddExtension = true, RestoreDirectory = true, FileName = $"KiemTraAssembly_{DateTime.Now:yyyyMMdd_HHmmss}.txt"
            };
            if (dialog.ShowDialog(this) != DialogResult.OK) return;
            if (File.Exists(dialog.FileName)) throw new IOException("Tệp đã tồn tại. Hãy chọn tên mới.");
            using (FormBuilder.WaitCursor(this)) KiemTraAssemblyService.Export(dialog.FileName, _report);
            MessageBox.Show(this, "Đã xuất đầy đủ báo cáo:\n" + dialog.FileName, Text, MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
        catch (Exception ex) { Alert(ex); }
    }

    private void Alert(Exception ex) => MessageBox.Show(this, ex.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
}
