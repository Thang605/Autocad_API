using System;
using System.Drawing;
using System.Windows.Forms;
using MyFirstProject.Shared.UI;

namespace MyFirstProject.Commands.CTS.DichChuyenCoc;

/// <summary>Bố cục co giãn và bảng xem trước chỉ đọc.</summary>
public partial class DichChuyenCocForm
{
    private ComboBox _mode = null!;
    private NumericUpDown _value = null!;
    private Label _targets = null!, _reference1 = null!, _reference2 = null!, _points = null!, _status = null!;
    private Button _execute = null!;
    private DataGridView _grid = null!;
    private GroupBox _valueGroup = null!, _referenceGroup = null!, _pointsGroup = null!;
    private Button _pickSecond = null!;

    /// <summary>Dựng các nhóm đầu vào và nút cao tối thiểu 40px.</summary>
    private void BuildLayout()
    {
        FormBuilder.ApplyStandardStyle(this, "Dịch chuyển cọc — xem trước", new Size(820, 720));
        _mode = DrawingComboBoxes.CreateDropDown();
        _mode.Items.AddRange(new object[] { "Tịnh tiến theo giá trị", "Tịnh tiến theo hai điểm", "Theo khoảng cách hai cọc tham chiếu", "Cọc mốc + 20", "Cọc mốc + 40" });
        _mode.SelectedIndexChanged += (_, _) => ChangeMode();
        _targets = FormBuilder.Label("Chưa chọn cọc");
        var input = new FieldGroup("1. Chế độ và cọc đích", _toolTip)
            .AddRow("Chế độ:", _mode)
            .AddRow("Cọc đích:", _targets, PickButton("Chọn cọc đích", PickTargets));
        _value = new NumericUpDown { Minimum = -1000000000, Maximum = 1000000000, DecimalPlaces = 3, Width = 220, AccessibleName = "Giá trị dịch hoặc khoảng cách yêu cầu" };
        _value.ValueChanged += (_, _) => { if (!_restoring) InvalidatePreview(); };
        _valueGroup = new FieldGroup("2. Giá trị (âm/dương: dịch; khoảng cách: không âm)", _toolTip)
            .AddRow("Giá trị:", _value).Box;
        _reference1 = FormBuilder.Label("Chưa chọn"); _reference2 = FormBuilder.Label("Chưa chọn");
        _pickSecond = PickButton("Chọn cọc thứ hai", () => PickReference(true));
        _referenceGroup = new FieldGroup("3. Cọc tham chiếu / cọc mốc", _toolTip)
            .AddRow("Cọc thứ nhất / mốc:", _reference1, PickButton("Chọn cọc mốc", () => PickReference(false)))
            .AddRow("Cọc thứ hai:", _reference2, _pickSecond).Box;
        _points = FormBuilder.Label("Chưa chọn hai điểm");
        _pointsGroup = new FieldGroup("4. Hai điểm chiếu lên tuyến cọc đích", _toolTip)
            .AddRow("Điểm:", _points, PickButton("Chọn hai điểm", PickPoints)).Box;
        _grid = new DataGridView { ReadOnly = true, AllowUserToAddRows = false, AllowUserToDeleteRows = false,
            AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill, RowHeadersVisible = false, AccessibleName = "Bảng xem trước dịch cọc" };
        foreach (string title in new[] { "Tên cọc", "Lý trình cũ", "Lý trình mới", "Trạng thái" })
            _grid.Columns.Add(title, title);
        foreach (DataGridViewColumn column in _grid.Columns) column.SortMode = DataGridViewColumnSortMode.NotSortable;
        _status = FormBuilder.Label("Chưa xem trước.");
        var preview = new FieldGroup("5. Xem trước (không sửa bản vẽ)", _toolTip).AddFullRow(_grid, 210).AddFullRow(_status);
        var show = PickButton("Xem trước", ShowPreview);
        _execute = PickButton("Thực hiện", ExecutePreview); _execute.Enabled = false;
        var cancel = FormBuilder.ActionButton("Đóng"); cancel.DialogResult = DialogResult.Cancel;
        AcceptButton = show; CancelButton = cancel;
        FormBuilder.BuildBody(this, FormBuilder.ButtonBar(cancel, _execute, show), input.Box, _valueGroup, _referenceGroup, _pointsGroup, preview.Box);
    }

    /// <summary>Tạo nút có nhãn tiếp cận và callback dùng chung.</summary>
    private static Button PickButton(string text, Action action)
    {
        var button = FormBuilder.ActionButton(text, minWidth: 165);
        button.AccessibleName = text;
        button.Click += (_, _) => action();
        return button;
    }

    /// <summary>Hiển thị tóm tắt và chỉ bật nhóm áp dụng cho chế độ hiện tại.</summary>
    private void UpdateSummary()
    {
        _targets.Text = $"{_state.SourceIds.Length} cọc đích";
        _reference1.Text = _state.Reference1.IsNull ? "Chưa chọn" : _state.Reference1.ToString();
        _reference2.Text = _state.Reference2.IsNull ? "Chưa chọn" : _state.Reference2.ToString();
        _points.Text = _state.HasPoints ? $"P1 {_state.Point1}; P2 {_state.Point2}" : "Chưa chọn hai điểm";
        _valueGroup.Enabled = _state.Mode is MoveMode.RelativeValue or MoveMode.RelativeReferenceDistance;
        _referenceGroup.Enabled = _state.Mode is MoveMode.RelativeReferenceDistance or MoveMode.Anchor20 or MoveMode.Anchor40;
        _pickSecond.Enabled = _state.Mode == MoveMode.RelativeReferenceDistance;
        _pointsGroup.Enabled = _state.Mode == MoveMode.RelativeTwoPoints;
    }
}
