using System.Globalization;
using Autodesk.AutoCAD.EditorInput;
using MyFirstProject.Shared.UI;

namespace MyFirstProject.Commands.CT.ChuyenNtd;

internal sealed partial class ChuyenNtdForm : Form
{
    private readonly Editor _ed;
    private CancellationTokenSource? _running;
    internal string Result { get; private set; } = "";

    internal ChuyenNtdForm(Editor ed)
    {
        _ed = ed;
        BuildLayout();
        RestoreLastSettings();
        FormClosing += (_, e) =>
        {
            if (_running != null) { e.Cancel = true; _running.Cancel(); return; }
            SaveCurrentSettings();
        };
    }

    private void ChooseInput()
    {
        using var dlg = new OpenFileDialog { Filter = "Số liệu tuyến (*.ntd)|*.ntd", FileName = _input.Text, RestoreDirectory = true };
        if (dlg.ShowDialog(this) != DialogResult.OK) return;
        if (!dlg.FileName.Equals(_input.Text, StringComparison.OrdinalIgnoreCase))
        {
            _split.Checked = false;
            _east.Clear(); _north.Clear(); _azimuth.Clear();
        }
        _input.Text = dlg.FileName;
        _route.Text = Path.GetFileNameWithoutExtension(dlg.FileName);
        _output.Text = Path.Combine(Path.GetDirectoryName(dlg.FileName)!, _route.Text + "_Civil3D.dwg");
        _status.Text = "Kiểm tra tên tuyến, vị trí và DWG đích. Nhấn Tạo DWG mới để xem tóm tắt trước khi chạy.";
    }

    private void ChooseTemplate()
    {
        using var dlg = new OpenFileDialog { Filter = "Mẫu khảo sát (*.dwg)|*.dwg", FileName = _template.Text, RestoreDirectory = true };
        if (dlg.ShowDialog(this) == DialogResult.OK) _template.Text = dlg.FileName;
    }

    private void ChooseOutput()
    {
        using var dlg = new SaveFileDialog { Filter = "Civil 3D (*.dwg)|*.dwg", FileName = _output.Text,
            DefaultExt = "dwg", RestoreDirectory = true, OverwritePrompt = false };
        if (dlg.ShowDialog(this) == DialogResult.OK) _output.Text = dlg.FileName;
    }

    private void UpdateOrigin() => _east.Enabled = _north.Enabled = _azimuth.Enabled = _pick.Enabled = !_local.Checked;

    private void Pick(object? sender, EventArgs e)
    {
        try
        {
            var db = _ed.Document.Database;
            if (!db.TileMode || db.Insunits != Autodesk.AutoCAD.DatabaseServices.UnitsValue.Meters)
                throw new InvalidDataException("Chọn điểm ở thẻ Model của bình đồ đơn vị mét (INSUNITS=6), hoặc nhập tay theo mét.");
            using var interaction = _ed.StartUserInteraction(this);
            var first = _ed.GetPoint("\nChọn đầu tuyến: ");
            if (first.Status != PromptStatus.OK) return;
            var next = _ed.GetPoint(new PromptPointOptions("\nChọn điểm theo hướng đoạn đầu: ")
                { UseBasePoint = true, BasePoint = first.Value });
            if (next.Status != PromptStatus.OK) return;
            var p = first.Value.TransformBy(_ed.CurrentUserCoordinateSystem);
            var d = next.Value.TransformBy(_ed.CurrentUserCoordinateSystem) - p;
            if (Math.Abs(d.X) + Math.Abs(d.Y) < 1e-6) throw new InvalidDataException("Hai điểm trùng nhau trên mặt bằng.");
            _east.Text = p.X.ToString("G16");
            _north.Text = p.Y.ToString("G16");
            _azimuth.Text = ((Math.Atan2(d.X, d.Y) * 180 / Math.PI + 360) % 360).ToString("G16");
        }
        catch (Exception ex) { _status.Text = ex.Message; }
    }

    private ChuyenNtdOptions ReadOptions()
    {
        double Number(TextBox box) => double.TryParse(box.Text.Trim().Replace(',', '.'), NumberStyles.Float,
            CultureInfo.InvariantCulture, out double v) && double.IsFinite(v) ? v :
            throw new InvalidDataException($"Nhập {box.AccessibleName} hợp lệ, không phân tách hàng nghìn.");
        bool local = _local.Checked;
        return new(_input.Text, _template.Text, _output.Text, _route.Text.Trim(), local ? 0 : Number(_east),
            local ? 0 : Number(_north), local ? 90 : Number(_azimuth), local, _split.Checked);
    }

    private async void ConvertClick(object? sender, EventArgs e)
    {
        if (_running != null) return;
        using var cancel = new CancellationTokenSource();
        _running = cancel;
        _run.Enabled = false;
        foreach (var group in _inputs) group.Enabled = false;
        try
        {
            var opt = ReadOptions();
            _status.Text = "Kiểm tra NTD…";
            var model = await Task.Run(() => opt.Prepare(cancel.Token), cancel.Token);
            cancel.Token.ThrowIfCancellationRequested();
            var summary = $"{model.Name}  •  {model.Profile[^1][0]:N2} m  •  {model.Profile.Length} PVI  •  {model.Sections.Length} mặt cắt";
            var position = opt.Local ? "Cục bộ (0,0), hướng Đông" : $"Đông {opt.East}, Bắc {opt.North}, phương vị {opt.Azimuth}°";
            _status.Text = string.Join(Environment.NewLine, model.Warnings.Prepend(summary));
            var prompt = $"{summary}\n{position}\n\n{string.Join("\n", model.Warnings.Take(8))}\n" +
                (model.Warnings.Length > 8 ? "Xem các cảnh báo còn lại ở ô kiểm tra.\n" : "") +
                $"\nChỉ lấy mẫu và style, không lấy mô hình minh họa.\nTạo tệp mới: {opt.Output}?";
            if (MessageBox.Show(this, prompt, "Xác nhận chuyển tuyến", MessageBoxButtons.YesNo,
                MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
            var progress = new Progress<string>(s => { if (!IsDisposed && _running == cancel) _status.AppendText("\r\n" + s); });
            Result = await ChuyenNtdService.ExecuteAsync(opt, model, progress, cancel.Token);
        }
        catch (OperationCanceledException) { _status.Text = "Đã hủy. Không xuất DWG."; }
        catch (Exception ex) { _status.Text = "Chưa xuất DWG: " + ex.Message; }
        finally
        {
            _running = null;
            _run.Enabled = true;
            foreach (var group in _inputs) group.Enabled = true;
        }
        if (Result.Length > 0)
        {
            MessageBox.Show(this, Result, "Đã tạo và kiểm tra DWG", MessageBoxButtons.OK, MessageBoxIcon.Information);
            DialogResult = DialogResult.OK;
        }
    }
}
