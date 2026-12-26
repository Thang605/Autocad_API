using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using MyFirstProject.Commands.CT.ChuyenNtd;
using MyFirstProject.Shared.UI;
using Application = Autodesk.AutoCAD.ApplicationServices.Application;
using Document = Autodesk.AutoCAD.ApplicationServices.Document;

namespace MyFirstProject.Commands.CT.ChuyenNtdHangLoat;

internal sealed partial class ChuyenNtdHangLoatForm : Form
{
    private readonly Editor _ed;
    private readonly Func<IReadOnlyList<ChuyenNtdOptions>, IProgress<string>, CancellationToken,
        Task<IReadOnlyList<BatchResult>>> _convert;
    private CancellationTokenSource? _running;
    internal IReadOnlyList<BatchResult> Results { get; private set; } = [];

    internal ChuyenNtdHangLoatForm(Editor ed, Func<IReadOnlyList<ChuyenNtdOptions>, IProgress<string>,
        CancellationToken, Task<IReadOnlyList<BatchResult>>> convert)
    {
        _ed = ed;
        _convert = convert;
        BuildLayout();
        RestoreLastSettings();
        FormClosing += (_, e) =>
        {
            if (_running != null) { e.Cancel = true; CancelRun(); return; }
            SaveCurrentSettings();
        };
    }

    private DataGridViewRow Current => _grid.CurrentRow ?? throw new InvalidOperationException("Hãy chọn một hàng NTD.");

    private void AddInputs()
    {
        using var dlg = new OpenFileDialog { Filter = "Số liệu tuyến (*.ntd)|*.ntd", Multiselect = true, RestoreDirectory = true };
        if (dlg.ShowDialog(this) != DialogResult.OK) return;
        string template = DrawingComboBoxes.GetSelectedName(_template);
        int start = _grid.Rows.Count;
        foreach (string input in dlg.FileNames)
            AddRow(new(input, Path.GetFileNameWithoutExtension(input), template, Path.ChangeExtension(input, ".dwg"),
                "", "", "", false, false));
        _grid.CurrentCell = _grid.Rows[start].Cells["Route"];
    }

    private void RemoveRow()
    {
        _grid.Rows.Remove(Current);
        foreach (DataGridViewRow row in _grid.Rows) row.HeaderCell.Value = (row.Index + 1).ToString();
    }

    private void BrowseTemplate() => SelectTemplate();

    private bool SelectTemplate()
    {
        using var dlg = new OpenFileDialog { Filter = "Mẫu khảo sát Civil 3D (*.dwg)|*.dwg", RestoreDirectory = true };
        if (dlg.ShowDialog(this) != DialogResult.OK) return false;
        if (!_template.Items.Contains(dlg.FileName)) _template.Items.Add(dlg.FileName);
        _template.SelectedItem = dlg.FileName;
        return true;
    }

    private void ApplyTemplate(bool all)
    {
        if (_template.SelectedIndex < 0 && !SelectTemplate()) return;
        string path = DrawingComboBoxes.GetSelectedName(_template);
        if (!all) Current.Cells["Template"].Value = path;
        else foreach (DataGridViewRow row in _grid.Rows) row.Cells["Template"].Value = path;
    }

    private void ChooseCad()
    {
        var row = Current;
        using var dlg = new OpenFileDialog { Filter = "Bình đồ tim tuyến (*.dwg)|*.dwg", RestoreDirectory = true };
        if (dlg.ShowDialog(this) == DialogResult.OK) row.Cells["Cad"].Value = dlg.FileName;
    }

    private void ChooseOutput()
    {
        var cell = Current.Cells["Output"];
        using var dlg = new SaveFileDialog { Filter = "Bản vẽ mới (*.dwg)|*.dwg", DefaultExt = "dwg",
            FileName = cell.Value?.ToString() ?? "", RestoreDirectory = true, OverwritePrompt = false };
        if (dlg.ShowDialog(this) == DialogResult.OK) cell.Value = dlg.FileName;
    }

    private void BrowseCell(object? sender, DataGridViewCellEventArgs e)
    {
        if (e.RowIndex < 0 || e.ColumnIndex < 0 || _running != null) return;
        try
        {
            if (!_grid.EndEdit()) return;
            switch (_grid.Columns[e.ColumnIndex].Name)
            {
                case "Template": if (SelectTemplate()) ApplyTemplate(false); break;
                case "Cad": ChooseCad(); break;
                case "Output": ChooseOutput(); break;
                case "Input":
                {
                    using var dlg = new OpenFileDialog { Filter = "Số liệu tuyến (*.ntd)|*.ntd", RestoreDirectory = true };
                    if (dlg.ShowDialog(this) == DialogResult.OK) Current.Cells["Input"].Value = dlg.FileName;
                    break;
                }
            }
        }
        catch (Exception ex) { ShowIssue(ex.Message); }
    }

    private void CellChanged(object? sender, DataGridViewCellEventArgs e)
    {
        if (e.RowIndex < 0 || e.ColumnIndex < 0) return;
        var field = _grid.Columns[e.ColumnIndex].Name;
        if (field == "Status") return;
        var row = _grid.Rows[e.RowIndex];
        row.Cells["Status"].Value = "Chưa chạy";
        row.Cells["Status"].ToolTipText = "";
        if (field is "Cad" or "Input")
        {
            if (field == "Input") row.Cells["Cad"].Value = "";
            row.Cells["Handle"].Value = "";
            row.Cells["Full"].Value = row.Cells["Verify"].Value = row.Cells["Local"].Value = false;
            foreach (string name in new[] { "East", "North", "Azimuth" }) row.Cells[name].Value = "";
            row.Tag = null;
        }
        if (field is "Handle" or "Full") row.Cells["Verify"].Value = false;
        if (field is "Cad" or "Full" or "Local" or "Input") UpdateOrigin(row);
        if (field == "Input") row.Cells["Split"].Value = false;
    }

    private static void UpdateOrigin(DataGridViewRow row)
    {
        bool cad = !string.IsNullOrWhiteSpace(row.Cells["Cad"].Value?.ToString());
        row.Cells["Local"].ReadOnly = cad;
        row.Cells["Handle"].ReadOnly = row.Cells["Full"].ReadOnly = !cad;
        row.Cells["Verify"].ReadOnly = !cad || row.Cells["Full"].Value is not true;
        bool local = cad || row.Cells["Local"].Value is true;
        foreach (string name in new[] { "East", "North", "Azimuth" })
        {
            row.Cells[name].ReadOnly = local;
            row.Cells[name].Style.BackColor = local ? SystemColors.Control : SystemColors.Window;
        }
    }

    private void Pick()
    {
        var row = Current;
        if (!string.IsNullOrWhiteSpace(row.Cells["Cad"].Value?.ToString()))
            throw new InvalidOperationException("Xóa ô DWG tim nếu muốn chọn hai điểm thủ công.");
        var db = _ed.Document.Database;
        if (!db.TileMode || db.Insunits != UnitsValue.Meters)
            throw new InvalidDataException("Chọn trên thẻ Model, đơn vị mét (INSUNITS=6), hoặc nhập tay theo mét.");
        ObjectId space = db.CurrentSpaceId;
        using (Transaction tr = db.TransactionManager.StartTransaction())
        {
            if (tr.GetObject(space, OpenMode.ForRead) is not BlockTableRecord record || !record.IsLayout)
                throw new InvalidDataException("Không thể chọn trong chế độ sửa khối.");
            tr.Commit();
        }
        using var interaction = _ed.StartUserInteraction(this);
        var first = _ed.GetPoint("\nChọn đầu tuyến: ");
        if (first.Status != PromptStatus.OK) return;
        var next = _ed.GetPoint(new PromptPointOptions("\nChọn điểm theo hướng đoạn đầu: ")
            { UseBasePoint = true, BasePoint = first.Value });
        if (next.Status != PromptStatus.OK) return;
        var origin = first.Value.TransformBy(_ed.CurrentUserCoordinateSystem);
        var d = next.Value.TransformBy(_ed.CurrentUserCoordinateSystem) - origin;
        if (double.Hypot(d.X, d.Y) < 1e-6) throw new InvalidDataException("Hai điểm trùng nhau trên mặt bằng.");
        row.Cells["Local"].Value = false;
        row.Cells["East"].Value = origin.X.ToString("R");
        row.Cells["North"].Value = origin.Y.ToString("R");
        row.Cells["Azimuth"].Value = ((Math.Atan2(d.X, d.Y) * 180 / Math.PI + 360) % 360).ToString("R");
        row.Tag = space;
    }

    private ChuyenNtdOptions[] ReadOptions()
    {
        if (!_grid.EndEdit() || _grid.Rows.Count == 0) throw new InvalidDataException("Thêm ít nhất một NTD.");
        if (_ed.Document != Application.DocumentManager.MdiActiveDocument)
            throw new InvalidOperationException("Bản vẽ đang hoạt động đã thay đổi, hãy gọi lại lệnh.");
        var open = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (Document doc in Application.DocumentManager)
            if (!doc.IsDisposed && Path.IsPathFullyQualified(doc.Name)) open.Add(Path.GetFullPath(doc.Name));
        var options = new List<ChuyenNtdOptions>();
        foreach (DataGridViewRow row in _grid.Rows)
        {
            var item = ReadRow(row).ToOptions();
            if (!item.Local && row.Tag is ObjectId id && !id.IsNull && !PersistentState.IsAlive(id, _ed.Document.Database))
                throw new InvalidDataException($"Hàng {row.Index + 1}: hãy chọn lại hai điểm.");
            foreach (var path in new[] { item.Template, item.Output, item.CadSource })
                if (Path.IsPathFullyQualified(path) && open.Contains(Path.GetFullPath(path)))
                    throw new InvalidDataException($"Hàng {row.Index + 1}: bản vẽ đang mở, cần đóng trước khi chạy: {path}");
            options.Add(item);
        }
        return options.ToArray();
    }

    private async void RunClick(object? sender, EventArgs e)
    {
        if (_running != null) return;
        using var cancel = new CancellationTokenSource();
        try
        {
            var options = ReadOptions();
            if (!Confirm(options)) return;
            _running = cancel;
            SetBusy(true);
            SaveCurrentSettings();
            foreach (DataGridViewRow row in _grid.Rows) row.Cells["Status"].Value = "Đang chờ";
            _log.Clear();
            var progress = new Progress<string>(message =>
            {
                if (!IsDisposed && _running == cancel) _log.AppendText(message.ReplaceLineEndings() + Environment.NewLine);
            });
            Results = await _convert(options, progress, cancel.Token);
            foreach (var r in Results)
            {
                var status = _grid.Rows[r.Row - 1].Cells["Status"];
                status.Value = r.Label;
                status.ToolTipText = r.Message;
            }
            _log.Text = $"Đã giao {Results.Count(r => r.Status == BatchStatus.Published)}/{Results.Count} DWG.\r\n" +
                string.Join("\r\n", Results.Select(r => r.ToString().ReplaceLineEndings()));
        }
        catch (Exception ex) { ShowIssue(ex.Message); }
        finally
        {
            _running = null;
            SetBusy(false);
        }
    }

    private bool Confirm(ChuyenNtdOptions[] rows)
    {
        string summary = $"{rows.Length} hàng • cục bộ: {rows.Count(o => o.Local)} • cho tách bậc: {rows.Count(o => o.SplitSteps)}";
        string preview = string.Join("\n", rows.Take(6).Select(o => $"{o.Route}{(o.Local ? " (cục bộ)" : "")} → {o.Output}"));
        if (rows.Any(o => o.CadSource.Length != 0))
            summary += $"\nTheo DWG: {rows.Count(o => o.CadSource.Length > 0)} • toàn tim: {rows.Count(o => o.FullAxis)} • kiểm mét khi sai đơn vị: {rows.Count(o => o.VerifyMetres)}. Kiểm tra chiều đối tượng từ đầu đến cuối.";
        if (rows.Length > 6) preview += $"\n… và {rows.Length - 6} hàng tiếp theo trong bảng.";
        return MessageBox.Show(this, $"{summary}\n{preview}\n\nGiữ cao độ tim của mọi cọc hợp lệ cho trắc dọc và TIN. Chỉ dựng trắc ngang tại cọc có số liệu hai phía.\n" +
            "Tạo DWG mới cho từng hàng hợp lệ, bỏ qua hàng lỗi và không ghi đè?", Text, MessageBoxButtons.YesNo,
            MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) == DialogResult.Yes;
    }

    private void SetBusy(bool busy)
    {
        foreach (var group in _inputs) group.Enabled = !busy;
        _run.Enabled = !busy;
        _cancel.Text = busy ? "Hủy chuyển" : "Đóng";
        _cancel.Enabled = true;
        if (busy) _cancel.Focus();
    }

    private void CancelRun()
    {
        _cancel.Enabled = false;
        _log.AppendText("\r\nĐang hủy, giữ nguyên các DWG đã giao…\r\n");
        _running?.Cancel();
    }

    private void ShowIssue(string message) => MessageBox.Show(this, message, Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
}
