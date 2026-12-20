using System.ComponentModel;
using System.Globalization;
using System.Windows.Forms;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using Civil3DCsharp;
using MyFirstProject.Shared.Geometry;
using MyFirstProject.Shared.UI;
using Alignment = Autodesk.Civil.DatabaseServices.Alignment;
using WinFormsComboBox = System.Windows.Forms.ComboBox;

namespace MyFirstProject.Commands.CTA.ThietKeTimTuyen;

public partial class ThietKeTimTuyenForm : Form
{
    private readonly Database _db;
    private readonly Editor _ed;
    private ObjectId _sourceId = ObjectId.Null;
    private RoadVertex[] _source = [];
    private CurvePlan? _reviewed;
    private bool _loading;

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public ThietKeTimTuyenOptions Options { get; private set; } = null!;

    public ThietKeTimTuyenForm(Database db, Editor ed)
    {
        _db = db;
        _ed = ed;
        BuildLayout();
        var (layers, styles, labels) = ThietKeTimTuyenService.Choices(db);
        DrawingComboBoxes.Fill(_layer, layers);
        DrawingComboBoxes.Fill(_style, styles);
        DrawingComboBoxes.Fill(_labels, labels);
        _layer.SelectedIndex = _style.SelectedIndex = _labels.SelectedIndex = -1;
        _standard.Items.AddRange(StandardFactory.GetAllStandards().Select(s => s.StandardName).ToArray());
        _standard.SelectedIndexChanged += (_, _) => LoadSpeeds();
        _speed.SelectedIndexChanged += (_, _) => InvalidateResult();
        _grid.CurrentCellDirtyStateChanged += (_, _) =>
        {
            if (_grid.IsCurrentCellDirty && _grid.CurrentCell is DataGridViewComboBoxCell)
                _grid.CommitEdit(DataGridViewDataErrorContexts.Commit);
        };
        _grid.CellValueChanged += OnCellChanged;
        _pick.Click += (_, _) => RunUi(PickSource);
        _preview.Click += (_, _) => RunUi(Preview);
        _create.Click += (_, _) => RunUi(Confirm);
        RestoreLastSettings();
        FormClosing += (_, _) => SaveCurrentSettings();
    }

    private void LoadSpeeds()
    {
        _speed.Items.Clear();
        var standard = StandardFactory.GetAllStandards().FirstOrDefault(s => s.StandardName == _standard.Text);
        if (standard != null) _speed.Items.AddRange(standard.SupportedSpeeds.Cast<object>().ToArray());
        InvalidateResult();
    }

    private void RunUi(Action action)
    {
        try { action(); }
        catch (Exception ex)
        {
            _result.Text = ex.Message;
            MessageBox.Show(this, ex.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }

    private void PickSource()
    {
        PromptEntityResult result;
        using (_ed.StartUserInteraction(this))
        {
            var prompt = new PromptEntityOptions("\nChọn tim gồm các đoạn thẳng hoặc đa tuyến nhẹ mở: ");
            prompt.SetRejectMessage("\nChỉ nhận Alignment hoặc đa tuyến nhẹ mở.");
            prompt.AddAllowedClass(typeof(Alignment), false);
            prompt.AddAllowedClass(typeof(Polyline), true);
            result = _ed.GetEntity(prompt);
        }
        if (result.Status != PromptStatus.OK) return;
        using var busy = FormBuilder.WaitCursor(this);
        var (vertices, caption) = ThietKeTimTuyenService.ReadSource(_db, result.ObjectId);
        if (_sourceId == result.ObjectId && vertices.SequenceEqual(_source)) return;
        LoadSource(result.ObjectId, vertices, caption, null);
    }

    private void LoadSource(ObjectId id, RoadVertex[] vertices, string caption, InputRow[]? rows)
    {
        _loading = true;
        try
        {
            _sourceId = id;
            _sourceName.Text = caption;
            _source = vertices;
            _grid.Rows.Clear();
            for (int i = 0; i < vertices.Length; i++)
            {
                bool end = i == 0 || i == vertices.Length - 1;
                var p = vertices[i];
                var values = rows?[i] ?? new InputRow(p.X.ToString("R"), p.Y.ToString("R"),
                    end ? LockChoices[2] : null, end ? "0" : "", end ? "0" : "", "0");
                int index = _grid.Rows.Add(i + 1, values.X ?? "", values.Y ?? "", values.Mode!,
                    values.Tolerance ?? "", values.Radius ?? "", values.Ls ?? "");
                var row = _grid.Rows[index];
                if (end) row.ReadOnly = true;
                else SetPermissions(row);
            }
        }
        finally { _loading = false; }
        InvalidateResult();
    }

    private void OnCellChanged(object? sender, DataGridViewCellEventArgs e)
    {
        if (_loading || e.RowIndex < 0 || e.ColumnIndex < 0 || e.ColumnIndex >= _grid.Columns["Delta"]!.Index) return;
        if (_grid.Columns[e.ColumnIndex].Name == "Lock") SetPermissions(_grid.Rows[e.RowIndex]);
        InvalidateResult();
    }

    private void SetPermissions(DataGridViewRow row)
    {
        string? mode = row.Cells["Lock"].Value as string;
        bool locked = mode != LockChoices[0];
        row.Cells["X"].ReadOnly = row.Cells["Y"].ReadOnly = locked;
        row.Cells["Tol"].ReadOnly = mode != LockChoices[2];
        if (!locked) return;
        var p = _source[row.Index];
        row.Cells["X"].Value = p.X.ToString("R");
        row.Cells["Y"].Value = p.Y.ToString("R");
    }

    private void InvalidateResult()
    {
        if (_reviewed != null)
        {
            foreach (DataGridViewRow row in _grid.Rows)
                foreach (string key in new[] { "Delta", "T", "Arc", "Next" }) row.Cells[key].Value = null;
        }
        _reviewed = null;
        _create.Enabled = false;
        _result.Text = "Nhập R, Ls và chọn cách giữ từng PI, sau đó bấm Xem trước. Dùng mét, không nhập dấu nhóm hàng nghìn.";
    }

    private RoadVertex[] ReadVertices()
    {
        if (!PersistentState.IsAlive(_sourceId, _db) || _grid.Rows.Count < 2)
            throw new InvalidOperationException("Hãy chọn lại đường đỉnh trong bản vẽ hiện tại.");
        return _grid.Rows.Cast<DataGridViewRow>().Select(row =>
        {
            string? mode = row.Cells["Lock"].Value as string;
            int choice = Array.IndexOf(LockChoices, mode);
            if (choice < 0) throw new InvalidOperationException($"PI {row.Index + 1}: chọn rõ cách giữ điểm.");
            return new RoadVertex(Number(row, "X"), Number(row, "Y"), Number(row, "R"), Number(row, "Ls"),
                (RoadLock)choice, choice == (int)RoadLock.PassThrough ? Number(row, "Tol") : 0);
        }).ToArray();
    }

    private static double Number(DataGridViewRow row, string column)
    {
        var cell = row.Cells[column];
        string? text = cell.Value?.ToString()?.Trim().Replace(',', '.');
        if (double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out double value) && double.IsFinite(value))
            return value;
        throw new InvalidOperationException($"PI {row.Index + 1}: nhập số hợp lệ tại cột {cell.OwningColumn?.HeaderText ?? column}.");
    }

    private void Preview()
    {
        using var busy = FormBuilder.WaitCursor(this);
        InvalidateResult();
        if (!_grid.EndEdit()) throw new InvalidOperationException("Chưa kết thúc sửa bảng PI.");
        var vertices = ReadVertices();
        var limits = ThietKeTimTuyenService.Limits(_standard.Text, _speed.SelectedItem as int? ?? 0);
        var plan = RoadCurves.Evaluate(vertices, limits);
        _reviewed = plan;
        foreach (var s in plan.Segments)
        {
            var row = _grid.Rows[s.VertexIndex];
            if (!s.IsCurve) row.Cells["Next"].Value = s.Length.ToString("F3");
            else
            {
                row.Cells["Delta"].Value = (s.Delta * 180 / Math.PI).ToString("F5");
                row.Cells["T"].Value = s.Tangent.ToString("F3");
                row.Cells["Arc"].Value = s.ArcLength.ToString("F3");
            }
        }
        string heading = plan.IsValid ? $"Dài {plan.Length:F3} m · {plan.Segments.Count(s => s.IsCurve)} cong" : "Chưa thể tạo tim";
        _result.Lines = new[] { $"{heading} · R giới hạn {limits.MinRadiusLimit} m · {plan.Errors.Count} lỗi · {plan.Warnings.Count} cảnh báo" }
            .Concat(plan.Errors.Select(e => "Lỗi: " + e)).Concat(plan.Warnings.Select(w => "Cảnh báo: " + w)).ToArray();
        _create.Enabled = plan.IsValid;
    }

    private void Confirm()
    {
        if (!_grid.EndEdit() || _reviewed is not { IsValid: true } plan || !plan.Vertices.SequenceEqual(ReadVertices()))
            throw new InvalidOperationException("Bảng đã đổi. Hãy xem trước lại.");
        var options = new ThietKeTimTuyenOptions(_sourceId, _source, plan, _standard.Text, _speed.SelectedItem as int? ?? 0,
            _name.Text.Trim(), Selected(_layer), Selected(_style), Selected(_labels));
        using (FormBuilder.WaitCursor(this)) ThietKeTimTuyenService.CheckBeforeCreate(_db, options);
        if (MessageBox.Show(this, $"Tạo tim mới “{options.Name}” trên lớp {_layer.Text} trong {_db.Filename}?\n" +
            $"Dài {plan.Length:F3} m, {plan.Warnings.Count} cảnh báo. Kết quả chỉ dùng sàng lọc, không thay thẩm tra thiết kế.",
            Text, MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
        Options = options;
        DialogResult = DialogResult.OK;
        Close();
    }

    private static ObjectId Selected(WinFormsComboBox combo) => DrawingComboBoxes.GetSelectedId(combo);
}
