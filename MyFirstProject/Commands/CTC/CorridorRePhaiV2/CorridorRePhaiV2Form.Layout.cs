using System.Drawing;
using System.Windows.Forms;
using MyFirstProject.Shared.UI;
using WinFormsButton = System.Windows.Forms.Button;
using WinFormsComboBox = System.Windows.Forms.ComboBox;
using WinFormsLabel = System.Windows.Forms.Label;
using WinFormsTextBox = System.Windows.Forms.TextBox;

namespace MyFirstProject.Commands.CTC.CorridorRePhaiV2;

internal sealed partial class CorridorRePhaiV2Form
{
    private readonly WinFormsComboBox _corridor = DrawingComboBoxes.CreateDropDown();
    private readonly WinFormsComboBox _assembly = DrawingComboBoxes.CreateDropDown();
    private readonly WinFormsComboBox _surface = DrawingComboBoxes.CreateDropDown();
    private readonly CheckBox _update = FormBuilder.CheckBox("Cho phép cập nhật góc rẽ đã có");
    private readonly NumericUpDown _maxOffset = FormBuilder.Number(.001m, 1000000m, 20m, 3);
    private readonly NumericUpDown _maxSidewalk = FormBuilder.Number(.001m, 1000000m, 10m, 3);
    private readonly NumericUpDown _crossSlope = FormBuilder.Number(-100m, 100m, -2m, 3, .1m);
    private readonly WinFormsTextBox _widthTarget = new() { Text = "MepDuong" };
    private readonly WinFormsTextBox _elevationTarget = new() { Text = "CaoDoMepDuong" };
    private readonly WinFormsTextBox _edgeTarget = new() { Text = "OffsetMepLe", PlaceholderText = "Không dùng" };
    private readonly WinFormsLabel _curbSummary = FormBuilder.Label("Chưa chọn");
    private readonly WinFormsLabel _edgeSummary = FormBuilder.Label("Chưa chọn");
    private readonly WinFormsButton _pickCurbs = FormBuilder.ActionButton("Chọn bó vỉa…", minWidth: 144);
    private readonly WinFormsButton _pickEdges = FormBuilder.ActionButton("Chọn mép ngoài hè…", minWidth: 144);
    private readonly WinFormsButton _clearCurbs = FormBuilder.ActionButton("Bỏ chọn", minWidth: 88);
    private readonly WinFormsButton _clearEdges = FormBuilder.ActionButton("Bỏ chọn", minWidth: 88);
    private readonly CheckedListBox _profiles = Checklist("Đường đỏ ưu tiên theo tim");
    private readonly CheckedListBox _results = Checklist("Góc rẽ cần thực hiện");
    private readonly WinFormsLabel _summary = FormBuilder.Label("Nhấn Xem trước, sau đó tích các góc rẽ cần thực hiện.");
    private readonly WinFormsButton _preview = FormBuilder.ActionButton("Xem trước");
    private readonly WinFormsButton _execute = FormBuilder.ActionButton("Thực hiện", ButtonKind.Primary);

    private static CheckedListBox Checklist(string name) => new()
    {
        AccessibleName = name, CheckOnClick = true, HorizontalScrollbar = true,
        IntegralHeight = false, BorderStyle = BorderStyle.FixedSingle
    };

    private void BuildLayout()
    {
        FormBuilder.ApplyStandardStyle(this, "Tạo Corridor đường đô thị rẽ phải V2", new Size(820, 520));
        var tips = FormBuilder.CreateToolTip(this);
        var inputs = new TableLayoutPanel
        {
            ColumnCount = 2, RowCount = 2, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, TabIndex = 0
        };
        inputs.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        inputs.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        inputs.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        inputs.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        inputs.Controls.Add(BuildDrawingGroup(tips), 0, 0);
        inputs.Controls.Add(BuildGeometryGroup(tips), 1, 0);
        inputs.Controls.Add(BuildSelectionGroup(tips), 0, 1);
        inputs.Controls.Add(BuildTargetsGroup(tips), 1, 1);
        var profiles = BuildProfilesGroup(tips);
        var results = BuildResultsGroup(tips);
        profiles.TabIndex = 1;
        results.TabIndex = 2;
        _execute.Enabled = false;
        var cancel = FormBuilder.ActionButton("Hủy");
        cancel.DialogResult = DialogResult.Cancel;
        AcceptButton = _preview;
        CancelButton = cancel;
        _preview.TabIndex = 0;
        _execute.TabIndex = 1;
        cancel.TabIndex = 2;
        tips.SetToolTip(_preview, "Tìm góc rẽ theo dữ liệu hiện tại. Chưa ghi gì vào bản vẽ.");
        tips.SetToolTip(_execute, "Chỉ thực hiện các góc hợp lệ đã tích trong lần xem trước này.");
        var bar = FormBuilder.ButtonBar(_preview, _execute, cancel);
        bar.TabIndex = 1;
        FormBuilder.BuildBody(this, bar, inputs, profiles, results);

        // Giữ thanh lệnh cố định; ưu tiên chiều cao còn lại cho danh sách kết quả.
        var body = inputs.Parent!;
        body.TabIndex = 0;
        void FitResults()
        {
            int spare = body.ClientSize.Height - inputs.Height - profiles.Height - results.Height;
            _results.Height = Math.Max(LogicalToDeviceUnits(100), _results.Height + spare);
        }
        body.Resize += (_, _) => FitResults();
        Shown += (_, _) => FitResults();
    }

    private GroupBox BuildDrawingGroup(ToolTip tips)
    {
        return new FieldGroup("1. Đối tượng Civil 3D", tips)
            .AddRow("Corridor", _corridor, tooltip: "Chọn Corridor đích trong bản vẽ hiện tại.")
            .AddRow("Assembly", _assembly, tooltip: "Chọn Assembly dùng cho góc rẽ.")
            .AddRow("Surface", _surface, tooltip: "Có thể chọn Không dùng nếu không cần mặt địa hình.")
            .AddFullRow(_update, "Bỏ tích để không cập nhật các góc rẽ đã tồn tại.").Box;
    }

    private GroupBox BuildGeometryGroup(ToolTip tips)
    {
        return new FieldGroup("2. Giới hạn và độ dốc", tips)
            .AddRow("Khoảng cách tối đa tới tim (m)", _maxOffset, tooltip: "Giới hạn tìm tim đường từ bó vỉa.")
            .AddRow("Bề rộng hè tối đa (m)", _maxSidewalk, tooltip: "Giới hạn tìm mép ngoài hè từ bó vỉa.")
            .AddRow("Dốc từ tim ra bó vỉa (%)", _crossSlope, tooltip: "Nhập phần trăm có dấu. Ví dụ: -2 là dốc xuống 2%.")
            .AddFullRow(FormBuilder.Label("Dốc âm: thấp dần từ tim ra bó vỉa.")).Box;
    }

    private GroupBox BuildSelectionGroup(ToolTip tips)
    {
        tips.SetToolTip(_pickCurbs, "Chọn ARC hoặc LWPOLYLINE có cung. Esc giữ nhóm cũ.");
        tips.SetToolTip(_pickEdges, "Chọn nhóm LWPOLYLINE riêng cho mép ngoài hè. Esc giữ nhóm cũ.");
        _clearCurbs.AccessibleName = "Bỏ chọn bó vỉa";
        _clearEdges.AccessibleName = "Bỏ chọn mép ngoài hè";
        var grid = new TableLayoutPanel { Dock = DockStyle.Top, ColumnCount = 3, RowCount = 2, AutoSize = true };
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        grid.Controls.Add(_pickCurbs, 0, 0);
        grid.Controls.Add(_curbSummary, 1, 0);
        grid.Controls.Add(_clearCurbs, 2, 0);
        grid.Controls.Add(_pickEdges, 0, 1);
        grid.Controls.Add(_edgeSummary, 1, 1);
        grid.Controls.Add(_clearEdges, 2, 1);
        return new FieldGroup("3. Chọn trên bản vẽ", tips).AddFullRow(grid).Box;
    }

    private GroupBox BuildTargetsGroup(ToolTip tips)
    {
        return new FieldGroup("4. Tên đích trong PKT (LogicalName)", tips)
            .AddRow("Bề rộng theo hai tim", _widthTarget, tooltip: "Tên đích hình học bề rộng theo hai tim đường.")
            .AddRow("Dẫn cao độ 3D", _elevationTarget, tooltip: "Tên đích nhận đường dẫn cao độ 3D.")
            .AddRow("Mép ngoài hè", _edgeTarget, tooltip: "Để trống nếu không dùng đích mép hè.")
            .AddFullRow(FormBuilder.Label("Để trống tên mép hè nếu không dùng.")).Box;
    }

    private GroupBox BuildProfilesGroup(ToolTip tips)
    {
        _profiles.Height = 76;
        _profiles.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
        return new FieldGroup("5. Đường đỏ ưu tiên (không bắt buộc)", tips)
            .AddRow("Tự tìm tim trong toàn DWG.\nChỉ tích khi một tim có\nnhiều đường đỏ.", _profiles,
                tooltip: "Danh sách theo dạng tim / tên đường đỏ. Không cần tích nếu tim chỉ có một đường đỏ.").Box;
    }

    private GroupBox BuildResultsGroup(ToolTip tips)
    {
        return new FieldGroup("6. Xem trước góc rẽ", tips)
            .AddFullRow(_summary)
            .AddFullRow(_results, 100, "Bấm hoặc nhấn phím cách để chọn từng góc hợp lệ. Dòng lỗi chỉ để đối chiếu.").Box;
    }
}
