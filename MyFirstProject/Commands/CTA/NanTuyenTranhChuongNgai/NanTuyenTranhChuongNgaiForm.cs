using System.ComponentModel;
using System.Globalization;
using System.Windows.Forms;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using Civil3DCsharp;
using MyFirstProject.Shared.Geometry;
using MyFirstProject.Shared.UI;
using Alignment = Autodesk.Civil.DatabaseServices.Alignment;
using Design = MyFirstProject.Commands.CTA.ThietKeTimTuyen.ThietKeTimTuyenService;
using Service = MyFirstProject.Commands.CTA.NanTuyenTranhChuongNgai.NanTuyenTranhChuongNgaiService;

namespace MyFirstProject.Commands.CTA.NanTuyenTranhChuongNgai;

internal partial class NanTuyenTranhChuongNgaiForm : Form
{
    private readonly Database _db;
    private readonly Editor _ed;
    private RoadSource? _source;
    private Obstacle? _obstacle;
    private AvoidanceOptions? _search;
    private AvoidanceResult? _result;
    private CancellationTokenSource? _busy;

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal NanTuyenTranhChuongNgaiOptions Options { get; private set; } = null!;

    internal NanTuyenTranhChuongNgaiForm(Database db, Editor ed)
    {
        _db = db;
        _ed = ed;
        BuildLayout();
        var (layers, styles, labels) = Design.Choices(db);
        DrawingComboBoxes.Fill(_layer, layers);
        DrawingComboBoxes.Fill(_style, styles);
        DrawingComboBoxes.Fill(_labels, labels);
        _layer.SelectedIndex = _style.SelectedIndex = _labels.SelectedIndex = -1;
        _standard.Items.AddRange(StandardFactory.GetAllStandards().Select(s => s.StandardName).ToArray());
        _standard.SelectedIndexChanged += (_, _) =>
        {
            ResetPreview();
            _speed.Items.Clear();
            var s = StandardFactory.GetAllStandards().FirstOrDefault(x => x.StandardName == _standard.Text);
            if (s != null) _speed.Items.AddRange(s.SupportedSpeeds.Cast<object>().ToArray());
        };
        _speed.SelectedIndexChanged += (_, _) => ResetPreview();
        _side.SelectedIndexChanged += (_, _) => ResetPreview();
        foreach (var field in new[] { _from, _to, _step, _limit, _error, _cap })
            field.TextChanged += (_, _) => ResetPreview();
        _width.CellValueChanged += (_, _) => ResetPreview();
        _pi.CellValueChanged += (_, _) => ResetPreview();
        _pi.CurrentCellDirtyStateChanged += (_, _) =>
        {
            if (_pi.IsCurrentCellDirty && _pi.CurrentCell is DataGridViewComboBoxCell)
                _pi.CommitEdit(DataGridViewDataErrorContexts.Commit);
        };
        _pick.Click += (_, _) => RunUi(PickSource);
        _closed.Click += (_, _) => RunUi(() => PickObstacle(false));
        _banks.Click += (_, _) => RunUi(() => PickObstacle(true));
        _preview.Click += async (_, _) => await PreviewAsync();
        _choices.SelectedIndexChanged += (_, _) => ShowChoice();
        _tabs.SelectedIndexChanged += (_, _) => EnableCreate();
        _create.Click += (_, _) => RunUi(Confirm);
        _cancel.Click += (_, _) => { if (_busy != null) _busy.Cancel(); else DialogResult = DialogResult.Cancel; };
        FormClosing += (_, e) =>
        {
            if (_busy != null) { e.Cancel = true; _busy.Cancel(); return; }
            SaveCurrentSettings();
        };
        RestoreLastSettings();
    }

    private void RunUi(Action action)
    {
        try { action(); }
        catch (Exception ex) { ShowError(ex); }
    }

    private void ShowError(Exception ex) =>
        MessageBox.Show(this, ex.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);

    private ObjectId Pick(string question, bool allowAlignment = false)
    {
        var prompt = new PromptEntityOptions("\n" + question + ": ");
        prompt.SetRejectMessage(allowAlignment ? "\nChọn Alignment hoặc đa tuyến nhẹ mở." : "\nChọn đa tuyến nhẹ.");
        if (allowAlignment) prompt.AddAllowedClass(typeof(Alignment), false);
        prompt.AddAllowedClass(typeof(Polyline), true);
        using (_ed.StartUserInteraction(this))
        {
            var result = _ed.GetEntity(prompt);
            return result.Status == PromptStatus.OK ? result.ObjectId : ObjectId.Null;
        }
    }

    private void PickSource()
    {
        var id = Pick("Chọn tim thiết kế hoặc đường đỉnh mở", true);
        if (id.IsNull) return;
        using var busy = FormBuilder.WaitCursor(this);
        var source = Service.ReadSource(_db, id);
        if (_source?.SameAs(source) != true) LoadSource(source);
    }

    private void LoadSource(RoadSource source)
    {
        var plan = RoadCurves.Evaluate(source.Vertices, new());
        var stations = RoadClearance.Stations(plan);
        ResetPreview();
        _source = source;
        _sourceName.Text = $"{source.Name} [{source.Id.Handle}] · {stations.Length} PI · L = {plan.Length:F3} m";
        _from.Text = source.Start.ToString("R");
        _to.Text = (source.Start + plan.Length).ToString("R");
        _pi.Rows.Clear();
        for (int i = 0; i < stations.Length; i++)
        {
            var v = source.Vertices[i];
            bool end = i == 0 || i == stations.Length - 1;
            int index = _pi.Rows.Add(i + 1, (source.Start + stations[i]).ToString("G15"), v.X.ToString("G15"),
                v.Y.ToString("G15"), end ? Modes[2] : null!, end ? "0" : "", v.Radius.ToString("R"), v.Ls.ToString("R"));
            if (end) _pi.Rows[index].ReadOnly = true;
        }
    }

    private void PickObstacle(bool pair)
    {
        var first = Pick(pair ? "Chọn mép thứ nhất" : "Chọn ranh kín");
        if (first.IsNull) return;
        var a = Service.ReadBoundary(_db, first, !pair);
        if (!pair) { LoadObstacle(new(a, null, false, a.Points)); return; }
        var second = Pick("Chọn mép thứ hai");
        if (second.IsNull) return;
        if (second == first) throw new InvalidOperationException("Cần hai mép khác nhau.");
        ConfirmBanks(a, Service.ReadBoundary(_db, second, false));
    }

    private void ConfirmBanks(Boundary a, Boundary b)
    {
        static string XY(RoadPoint p) => $"({p.X:G15}; {p.Y:G15})";
        string directions = $"Mép 1: {XY(a.Points[0])} → {XY(a.Points[^1])}\nMép 2: {XY(b.Points[0])} → {XY(b.Points[^1])}";
        var flip = MessageBox.Show(this, directions + "\n\nĐảo hướng mép 2 trước khi nối đầu–đầu và cuối–cuối?\nCó: đảo; Không: giữ hướng; Hủy: bỏ chọn.",
            Text, MessageBoxButtons.YesNoCancel, MessageBoxIcon.Question, MessageBoxDefaultButton.Button3);
        if (flip == DialogResult.Cancel) return;
        bool reverse = flip == DialogResult.Yes;
        var start = reverse ? b.Points[^1] : b.Points[0];
        var end = reverse ? b.Points[0] : b.Points[^1];
        string closing = $"Cạnh đầu: {XY(a.Points[0])} ↔ {XY(start)}\nCạnh cuối: {XY(a.Points[^1])} ↔ {XY(end)}";
        if (MessageBox.Show(this, closing + "\nXác nhận hướng và cả hai cạnh khép này?", Text,
            MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
        LoadObstacle(new(a, b, reverse, RoadClearance.JoinBanks(a.Points, b.Points, reverse, confirmed: true)));
    }

    private void LoadObstacle(Obstacle obstacle)
    {
        ResetPreview();
        _obstacle = obstacle;
        _boundary.Text = obstacle.Second is { } b
            ? $"Mép [{obstacle.First.Id.Handle}] + [{b.Id.Handle}] · {(obstacle.ReverseSecond ? "đảo mép 2" : "giữ hướng")}"
            : $"Ranh [{obstacle.First.Id.Handle}] · {obstacle.Polygon.Length} cạnh";
    }

    private static double Number(string? text, string label)
    {
        if (double.TryParse(text?.Trim().Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture,
            out double value) && double.IsFinite(value)) return value;
        throw new ArgumentException($"{label}: cần nhập số hữu hạn.");
    }

    private static double Value(DataGridViewRow row, int col) => Number(row.Cells[col].Value?.ToString(),
        $"Hàng {row.Cells[0].Value} · {row.Cells[col].OwningColumn?.HeaderText}");

    private double WidthAt(int i)
    {
        var r = _width.Rows[i];
        return RoadClearance.Width(Value(r,1), Value(r,2), Value(r,3), Value(r,4), Value(r,5), Value(r,6));
    }

    private AvoidanceOptions ReadSearch(RoadSource source, Obstacle obstacle)
    {
        if (!_pi.EndEdit() || !_width.EndEdit()) throw new ArgumentException("Hãy kết thúc chỉnh sửa bảng.");
        if (!int.TryParse(_cap.Text, out int cap)) throw new ArgumentException("Số lượt phải là số nguyên.");
        var vertices = _pi.Rows.Cast<DataGridViewRow>().Select(row =>
        {
            int mode = Array.IndexOf(Modes, row.Cells[4].Value as string);
            if (mode < 0) throw new ArgumentException($"PI {row.Index + 1}: chọn rõ cách giữ điểm.");
            var v = source.Vertices[row.Index];
            return v with { Lock = (RoadLock)mode, Tolerance = mode == 2 ? Value(row, 5) : 0,
                Radius = Value(row, 6), Ls = Value(row, 7) };
        }).ToArray();
        return new(Number(_from.Text, "Từ LT") - source.Start, Number(_to.Text, "Đến LT") - source.Start,
            obstacle.Polygon, WidthAt(0), WidthAt(1), Number(_step.Text, "Bước"), Number(_limit.Text, "Giới hạn"),
            Number(_error.Text, "Sai số dây"), cap, (AvoidSide)_side.SelectedIndex, vertices);
    }

    private void ResetPreview()
    {
        _result = null;
        _search = null;
        _choices.Items.Clear();
        _create.Enabled = false;
        _summary.Text = "Chọn nguồn và nhập thông số ở trang 1, 2 rồi nhấn Xem trước.";
        _detail.Clear();
    }

    private async Task PreviewAsync()
    {
        if (_busy != null) return;
        ResetPreview();
        using var cancel = new CancellationTokenSource();
        try
        {
            if (_source == null || _obstacle == null) throw new ArgumentException("Chọn tim và vật cản ở trang 1.");
            var o = ReadSearch(_source, _obstacle);
            var limits = Design.Limits(_standard.Text, _speed.SelectedItem as int? ?? 0);
            var original = RoadCurves.Evaluate(_source.Vertices, limits);
            double start = _source.Start;
            _busy = cancel;
            _tabs.Enabled = _preview.Enabled = false;
            _cancel.Text = "Dừng tính";
            _summary.Text = "Đang thử dịch cụm đỉnh…";
            _tabs.SelectedIndex = 2;
            var token = cancel.Token;
            var result = await Task.Run(() => RoadClearance.Search(original, o, token), token);
            token.ThrowIfCancellationRequested();
            _search = o;
            _result = result;
            var hit = result.Original;
            _summary.Text = $"Gốc: {(hit.Clear ? "không vướng" : "vướng")} tại LT ≈ {hit.Distance + start:F3} m; " +
                $"hở {hit.Gap:G6} m. Bề rộng trái/phải {o.Left:G6}/{o.Right:G6} m. Sai số dây ≤ {o.ChordError:G6} m.\r\n" +
                $"Thử {result.Tried} lượt. {(result.Capped ? "Đã chạm giới hạn, chưa thử hết. " : "")}" +
                (result.Choices.Count == 0 ? "Không tìm thấy trong các lượt đã thử. " : $"Còn {result.Choices.Count} phương án. ") + result.Diagnostic;
            _choices.Items.AddRange(result.Choices.Select(c => $"{(c.Offset > 0 ? "Trái" : "Phải")} {Math.Abs(c.Offset):G8} m · " +
                $"hở {c.Reading.Gap:G6} m · L = {c.Plan.Length:F3} m").ToArray());
            if (result.Choices.Count != 0) _choices.SelectedIndex = 0;
        }
        catch (OperationCanceledException) { ResetPreview(); _summary.Text = "Đã dừng tính. Không ghi tim."; }
        catch (Exception ex) { ResetPreview(); _summary.Text = ex.Message; ShowError(ex); }
        finally
        {
            _busy = null;
            _tabs.Enabled = _preview.Enabled = true;
            _cancel.Text = "Hủy";
            EnableCreate();
        }
    }

    private void EnableCreate() => _create.Enabled = _busy == null && _tabs.SelectedIndex == 2 &&
        _result != null && _choices.SelectedIndex >= 0;

    private void ShowChoice()
    {
        EnableCreate();
        if (_result == null || _choices.SelectedIndex < 0) return;
        var c = _result.Choices[_choices.SelectedIndex];
        var info = new List<string> { $"Điểm gần nhất cách đầu tim thử ≈ {c.Reading.Distance:F3} m. Cảnh báo: {c.Plan.Warnings.Count}." };
        info.AddRange(c.Plan.Warnings);
        info.AddRange(c.Plan.Vertices.Select((v,i) => $"PI {i + 1}: {Modes[(int)v.Lock]} · X={v.X:G15}; Y={v.Y:G15} · " +
            $"dịch {v.Point.DistanceTo(_source!.Vertices[i].Point):G6} m · R={v.Radius:G9}; Ls={v.Ls:G9}"));
        _detail.Lines = info.ToArray();
    }

    private void Confirm()
    {
        if (!_create.Enabled || _result == null || _source == null || _obstacle == null || _search == null) return;
        var choice = _result.Choices[_choices.SelectedIndex];
        var options = new NanTuyenTranhChuongNgaiOptions(_source, _obstacle, _standard.Text,
            _speed.SelectedItem as int? ?? 0, _search, choice, _name.Text.Trim(), DrawingComboBoxes.GetSelectedId(_layer),
            DrawingComboBoxes.GetSelectedId(_style), DrawingComboBoxes.GetSelectedId(_labels));
        Service.ValidateTarget(_db, options);
        string question = $"Tạo tim mới “{options.Name}” trên lớp {_layer.Text}?\n{_choices.Text}\n" +
            $"{choice.Plan.Warnings.Count} cảnh báo. Chỉ kiểm theo kịch bản, không thay thế kiểm tra thực địa.\nKhông sửa tim nguồn và vật cản.";
        if (MessageBox.Show(this, question, Text, MessageBoxButtons.YesNo, MessageBoxIcon.Question,
            MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
        Options = options;
        DialogResult = DialogResult.OK;
    }
}
