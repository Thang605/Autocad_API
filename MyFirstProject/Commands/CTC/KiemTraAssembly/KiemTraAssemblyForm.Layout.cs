using MyFirstProject.Shared.UI;
using WinFormsButton = System.Windows.Forms.Button;
using WinFormsLabel = System.Windows.Forms.Label;
using WinFormsComboBox = System.Windows.Forms.ComboBox;

namespace MyFirstProject.Commands.CTC.KiemTraAssembly;

internal sealed partial class KiemTraAssemblyForm
{
    private readonly WinFormsComboBox _source = DrawingComboBoxes.CreateDropDown();
    private readonly WinFormsComboBox _mode = DrawingComboBoxes.CreateDropDown();
    private readonly NumericUpDown _tolerance = FormBuilder.Number(.00000001m, .1m, .000001m, 8, .000001m);
    private readonly WinFormsButton _pick = FormBuilder.ActionButton("Chọn trên bản vẽ");
    private readonly WinFormsButton _run = FormBuilder.ActionButton("Kiểm tra", ButtonKind.Primary);
    private readonly WinFormsButton _export = FormBuilder.ActionButton("Xuất báo cáo…");
    private readonly WinFormsButton _close = FormBuilder.ActionButton("Đóng");
    private readonly WinFormsLabel _summary = FormBuilder.Label("Chọn Assembly và nhấn Kiểm tra.", true);
    private readonly CheckBox _problems = FormBuilder.CheckBox("Chỉ hiện lỗi và mục chưa đối chiếu");
    private readonly DataGridView _specs = Grid(false);
    private readonly DataGridView _results = Grid(true);
    private ToolTip _tips = null!;
    private GroupBox _criteria = null!;

    private static DataGridView Grid(bool readOnly) => new()
    {
        ReadOnly = readOnly, RowHeadersVisible = false, AllowUserToAddRows = false, AllowUserToDeleteRows = false,
        AllowUserToResizeRows = false, AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill,
        ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.AutoSize,
        BackgroundColor = SystemColors.Window, BorderStyle = BorderStyle.FixedSingle,
        SelectionMode = readOnly ? DataGridViewSelectionMode.FullRowSelect : DataGridViewSelectionMode.CellSelect,
        MultiSelect = false, StandardTab = readOnly, DefaultCellStyle = new() { WrapMode = DataGridViewTriState.True },
        AutoSizeRowsMode = DataGridViewAutoSizeRowsMode.DisplayedCells
    };

    private void BuildLayout()
    {
        FormBuilder.ApplyStandardStyle(this, "Kiểm tra Assembly • Chỉ đọc", new Size(810, 620));
        _tips = FormBuilder.CreateToolTip(this);
        var source = BuildSourceGroup();
        _criteria = BuildCriteriaGroup();
        var results = BuildResultsGroup();
        _run.TabIndex = 0; _export.TabIndex = 1; _close.TabIndex = 2;
        _tips.SetToolTip(_run, "Đọc lại Assembly và kiểm tra, không chạy lại cấu kiện.");
        _tips.SetToolTip(_export, "Lưu toàn bộ báo cáo UTF-8 dưới tên mới, không ghi đè.");
        _tips.SetToolTip(_close, "Esc: dừng kiểm tra hoặc đóng cửa sổ.");
        AcceptButton = _run;
        CancelButton = _close;
        _close.DialogResult = DialogResult.None;
        _export.Enabled = false;
        var bar = FormBuilder.ButtonBar(_run, _export, _close);
        bar.TabIndex = 1;
        FormBuilder.BuildBody(this, bar, source, _criteria, results);
        source.Parent!.TabIndex = 0;
    }

    private GroupBox BuildSourceGroup()
    {
        _source.TabIndex = 0; _pick.TabIndex = 1; _mode.TabIndex = 2; _tolerance.TabIndex = 3;
        _tolerance.Width = 160;
        _tips.SetToolTip(_pick, "Chọn đường gốc Assembly trên bản vẽ; Esc giữ lựa chọn cũ.");
        _mode.Items.AddRange(["Cấu trúc chung", "Theo quy cách • mặt đường → lề → taluy"]);
        var group = new FieldGroup("1. Đối tượng và phạm vi", _tips)
            .AddRow("Assembly:", _source, _pick, "Chọn theo tên và định danh trong DWG hiện tại.")
            .AddRow("Chế độ:", _mode, tooltip: "Theo quy cách kiểm tra hai nhóm, ba cấu kiện mỗi phía.")
            .AddRow("Dung sai:", _tolerance, tooltip: "Ngưỡng tuyệt đối cho tọa độ, bề rộng và tỉ số dốc; diện tích dùng bình phương ngưỡng.");
        group.Box.TabIndex = 0;
        return group.Box;
    }

    private GroupBox BuildCriteriaGroup()
    {
        _specs.AccessibleName = "Quy cách trái và phải";
        foreach (string title in new[] { "Phía", "B mặt", "i mặt", "B lề", "i lề", "i đắp", "i đào" })
            _specs.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = title, SortMode = DataGridViewColumnSortMode.NotSortable });
        _specs.Columns[0].ReadOnly = true;
        _specs.Rows.Add("Trái"); _specs.Rows.Add("Phải");
        var group = new FieldGroup("2. Quy cách hai phía • không tự quy đổi đơn vị", _tips)
            .AddFullRow(_specs, 90, "Nhập đủ hai hàng. Dùng dấu phẩy hoặc dấu chấm thập phân, không dùng dấu phân nhóm.")
            .AddFullRow(FormBuilder.Label("B theo đơn vị bản vẽ. i là tỉ số: −2% nhập -0,02. Taluy nhập trị số dương, ví dụ 0,66666667."));
        group.Box.TabIndex = 1;
        return group.Box;
    }

    private GroupBox BuildResultsGroup()
    {
        _results.AccessibleName = "Chi tiết kiểm tra theo cấu kiện";
        _results.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Cấu kiện", FillWeight = 25 });
        _results.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Mức", FillWeight = 16 });
        _results.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Kết quả", FillWeight = 59 });
        _results.TabIndex = 1; _problems.TabIndex = 0;
        var group = new FieldGroup("Báo cáo theo cấu kiện", _tips)
            .AddFullRow(_summary, "Chưa đối chiếu không có nghĩa là đạt.")
            .AddFullRow(_problems, "Chỉ lọc trên màn hình. Tệp xuất vẫn chứa đầy đủ kết quả.")
            .AddFullRow(_results, 230, "X, Y tính từ gốc Assembly; bề rộng đo ra ngoài theo phía cấu kiện.");
        group.Box.TabIndex = 2;
        return group.Box;
    }
}
