using System.Drawing;
using System.Windows.Forms;
using MyFirstProject.Shared.UI;
using WinFormsButton = System.Windows.Forms.Button;
using WinFormsComboBox = System.Windows.Forms.ComboBox;
using WinFormsTextBox = System.Windows.Forms.TextBox;

namespace MyFirstProject.Commands.CTA.ThietKeTimTuyen;

public partial class ThietKeTimTuyenForm
{
    private readonly WinFormsTextBox _sourceName = new() { ReadOnly = true, TabStop = false, Text = "Chưa chọn nguồn" };
    private readonly WinFormsComboBox _standard = DrawingComboBoxes.CreateDropDown();
    private readonly WinFormsComboBox _speed = DrawingComboBoxes.CreateDropDown();
    private readonly WinFormsTextBox _name = new();
    private readonly WinFormsComboBox _layer = DrawingComboBoxes.CreateDropDown();
    private readonly WinFormsComboBox _style = DrawingComboBoxes.CreateDropDown();
    private readonly WinFormsComboBox _labels = DrawingComboBoxes.CreateDropDown();
    private readonly DataGridView _grid = new();
    private readonly WinFormsTextBox _result = new() { Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical };
    private readonly WinFormsButton _pick = FormBuilder.ActionButton("Chọn nguồn…");
    private readonly WinFormsButton _preview = FormBuilder.ActionButton("Xem trước");
    private readonly WinFormsButton _create = FormBuilder.ActionButton("Tạo tim mới", ButtonKind.Primary);
    private readonly WinFormsButton _cancel = FormBuilder.ActionButton("Hủy");
    private static readonly string[] LockChoices = ["Tự do", "Khóa PI", "Phải đi qua"];

    private void BuildLayout()
    {
        FormBuilder.ApplyStandardStyle(this, "Thiết kế tim tuyến độc lập", new Size(790, 575));
        Size = new Size(1120, 855);
        var tips = FormBuilder.CreateToolTip(this);
        var source = BuildSourceGroup(tips);
        var destination = BuildDestinationGroup(tips);
        var inputs = new TableLayoutPanel { AutoSize = true, ColumnCount = 2, RowCount = 1, TabIndex = 0 };
        inputs.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 52));
        inputs.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 48));
        source.Dock = destination.Dock = DockStyle.Fill;
        inputs.Controls.Add(source, 0, 0);
        inputs.Controls.Add(destination, 1, 0);
        _cancel.DialogResult = DialogResult.Cancel;
        _create.Enabled = false;
        _preview.TabIndex = 0;
        _create.TabIndex = 1;
        _cancel.TabIndex = 2;
        AcceptButton = _preview;
        CancelButton = _cancel;
        tips.SetToolTip(_preview, "Tính lại các cạnh và cong, chưa ghi bản vẽ.");
        tips.SetToolTip(_create, "Xác nhận tạo tim độc lập theo bảng vừa xem.");
        tips.SetToolTip(_cancel, "Đóng mà không tạo tim (Esc).");
        FormBuilder.BuildBody(this, FormBuilder.ButtonBar(_preview, _create, _cancel), inputs, BuildGridGroup(tips));
    }

    private GroupBox BuildSourceGroup(ToolTip tips)
    {
        _pick.TabIndex = 0;
        _standard.TabIndex = 1;
        _speed.TabIndex = 2;
        var group = new FieldGroup("1. Đường đỉnh và ngưỡng sàng lọc", tips)
            .AddRow("Nguồn", _sourceName, _pick, "Chọn Alignment thẳng, kể cả tham chiếu hợp lệ, hoặc đa tuyến nhẹ mở.")
            .AddRow("Tiêu chuẩn", _standard, tooltip: "Chọn theo hồ sơ công trình.")
            .AddRow("V (km/h)", _speed, tooltip: "Vận tốc thiết kế có trong tiêu chuẩn đang chọn.");
        group.Box.TabIndex = 0;
        return group.Box;
    }

    private GroupBox BuildDestinationGroup(ToolTip tips)
    {
        _name.TabIndex = 0;
        _layer.TabIndex = 1;
        _style.TabIndex = 2;
        _labels.TabIndex = 3;
        var group = new FieldGroup("2. Tim thiết kế trong bản vẽ hiện tại", tips)
            .AddRow("Tên mới", _name, tooltip: "Không dùng tên tim hiện có.")
            .AddRow("Lớp", _layer, tooltip: "Chọn lớp cục bộ, đang bật, không khóa hoặc đóng băng.")
            .AddRow("Kiểu tim", _style, tooltip: "Kiểu hiển thị Alignment của bản vẽ.")
            .AddRow("Bộ nhãn", _labels, tooltip: "Bộ nhãn áp dụng khi tạo tim.");
        group.Box.TabIndex = 1;
        return group.Box;
    }

    private GroupBox BuildGridGroup(ToolTip tips)
    {
        _grid.TabIndex = 0;
        _grid.AccessibleName = "Bảng đỉnh theo chiều tiến, đơn vị mét";
        _grid.AllowUserToAddRows = _grid.AllowUserToDeleteRows = _grid.AllowUserToOrderColumns = false;
        _grid.RowHeadersVisible = false;
        _grid.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill;
        _grid.ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.AutoSize;
        _grid.EditMode = DataGridViewEditMode.EditOnEnter;
        void TextColumn(string key, string caption, int min, bool edit = false) => _grid.Columns.Add(new DataGridViewTextBoxColumn
        {
            Name = key, HeaderText = caption, MinimumWidth = min, FillWeight = min, ReadOnly = !edit,
            SortMode = DataGridViewColumnSortMode.NotSortable
        });
        TextColumn("PI", "PI", 40);
        TextColumn("X", "X (Đông)", 105, true);
        TextColumn("Y", "Y (Bắc)", 105, true);
        _grid.Columns.Add(new DataGridViewComboBoxColumn
        {
            Name = "Lock", HeaderText = "Giữ điểm", DataSource = LockChoices, MinimumWidth = 116, FillWeight = 116,
            SortMode = DataGridViewColumnSortMode.NotSortable
        });
        TextColumn("Tol", "Dung sai", 70, true);
        TextColumn("R", "R", 65, true);
        TextColumn("Ls", "Ls/đầu", 65, true);
        TextColumn("Delta", "Δ (°)", 72);
        TextColumn("T", "Tiếp tuyến", 78);
        TextColumn("Arc", "Phần tròn", 78);
        TextColumn("Next", "Thẳng sau", 84);
        _result.TabIndex = 1;
        _result.AccessibleName = "Kết quả và cảnh báo";
        var group = new FieldGroup("3. Bảng PI (m) · Không đổi thứ tự · Δ dương: trái, âm: phải", tips)
            .AddFullRow(FormBuilder.Label("Chọn cách giữ từng PI. R = 0 giữ góc gãy; Ls = 0 không chuyển tiếp. Thẳng sau là chiều dài còn lại tới cong kế tiếp."))
            .AddFullRow(_grid, 285, "Chỉ sửa tọa độ PI tự do. Khóa PI giữ giao điểm; Phải đi qua kiểm tra độ lệch theo dung sai.")
            .AddFullRow(_result, 105, "Đọc các lỗi và cảnh báo trước khi xác nhận tạo tim.");
        group.Box.TabIndex = 1;
        return group.Box;
    }
}
