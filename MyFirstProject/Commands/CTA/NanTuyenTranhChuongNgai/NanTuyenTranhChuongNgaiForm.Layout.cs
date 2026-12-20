using System.Drawing;
using System.Windows.Forms;
using MyFirstProject.Shared.UI;
using WinFormsButton = System.Windows.Forms.Button;
using WinFormsComboBox = System.Windows.Forms.ComboBox;
using WinFormsTextBox = System.Windows.Forms.TextBox;

namespace MyFirstProject.Commands.CTA.NanTuyenTranhChuongNgai;

internal partial class NanTuyenTranhChuongNgaiForm
{
    private readonly TabControl _tabs = new() { Height = 570, TabIndex = 0 };
    private readonly WinFormsButton _pick = FormBuilder.ActionButton("Chọn tim…");
    private readonly WinFormsButton _closed = FormBuilder.ActionButton("Đa giác kín…");
    private readonly WinFormsButton _banks = FormBuilder.ActionButton("Hai mép…");
    private readonly WinFormsButton _preview = FormBuilder.ActionButton("Xem trước");
    private readonly WinFormsButton _create = FormBuilder.ActionButton("Tạo tim mới", ButtonKind.Primary);
    private readonly WinFormsButton _cancel = FormBuilder.ActionButton("Hủy");
    private readonly WinFormsTextBox _sourceName = new() { ReadOnly = true, TabStop = false, Text = "Chưa chọn tim" };
    private readonly WinFormsTextBox _boundary = new() { ReadOnly = true, TabStop = false, Text = "Chưa chọn vật cản" };
    private readonly WinFormsTextBox _name = new();
    private readonly WinFormsTextBox _from = new(), _to = new(), _step = new(), _limit = new();
    private readonly WinFormsTextBox _error = new() { Text = "0,01" }, _cap = new() { Text = "100" };
    private readonly WinFormsComboBox _side = DrawingComboBoxes.CreateDropDown();
    private readonly WinFormsComboBox _standard = DrawingComboBoxes.CreateDropDown();
    private readonly WinFormsComboBox _speed = DrawingComboBoxes.CreateDropDown();
    private readonly WinFormsComboBox _layer = DrawingComboBoxes.CreateDropDown();
    private readonly WinFormsComboBox _style = DrawingComboBoxes.CreateDropDown();
    private readonly WinFormsComboBox _labels = DrawingComboBoxes.CreateDropDown();
    private readonly WinFormsComboBox _choices = DrawingComboBoxes.CreateDropDown();
    private readonly DataGridView _pi = Grid("Điểm giữ và thông số cong, đơn vị mét");
    private readonly DataGridView _width = Grid("Bề rộng bảo vệ từng bên");
    private readonly WinFormsTextBox _summary = new() { Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical };
    private readonly WinFormsTextBox _detail = new() { Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Both, WordWrap = false };
    private static readonly string[] Modes = ["Tự do", "Khóa PI", "Phải đi qua"];

    private void BuildLayout()
    {
        FormBuilder.ApplyStandardStyle(this, "Nắn tuyến tránh chướng ngại · phương án độc lập", new Size(850, 550));
        Size = new Size(1080, 700);
        var tips = FormBuilder.CreateToolTip(this);
        var tab1 = new TabPage("1  Tim, vật cản và PI") { AutoScroll = true };
        var tab2 = new TabPage("2  Khoảng thử và bề rộng") { AutoScroll = true };
        var tab3 = new TabPage("3  Xem trước và tạo tim") { AutoScroll = true };
        tab1.Controls.Add(BuildPiGroup(tips));
        tab1.Controls.Add(BuildSourceGroup(tips));
        tab2.Controls.Add(BuildWidthGroup(tips));
        var pair = new TableLayoutPanel { AutoSize = true, ColumnCount = 2, RowCount = 1, Dock = DockStyle.Top };
        pair.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        pair.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        pair.Controls.Add(BuildRangeGroup(tips), 0, 0);
        pair.Controls.Add(BuildSearchGroup(tips), 1, 0);
        tab2.Controls.Add(pair);
        tab3.Controls.Add(BuildDestinationGroup(tips));
        tab3.Controls.Add(BuildResultsGroup(tips));
        _tabs.TabPages.AddRange([tab1, tab2, tab3]);
        _create.Enabled = false;
        _preview.TabIndex = 0;
        _create.TabIndex = 1;
        _cancel.TabIndex = 2;
        tips.SetToolTip(_preview, "Tìm phương án trên dữ liệu đã chọn; không ghi bản vẽ.");
        tips.SetToolTip(_create, "Xác nhận riêng để ghi một tim mới theo phương án đã xem.");
        tips.SetToolTip(_cancel, "Esc: dừng tính hoặc đóng mà không ghi.");
        AcceptButton = _preview;
        CancelButton = _cancel;
        _cancel.DialogResult = DialogResult.None;
        var bar = FormBuilder.ButtonBar(_preview, _create, _cancel);
        FormBuilder.BuildBody(this, bar, _tabs);
        bar.TabIndex = 1;
        _tabs.Dock = DockStyle.Fill;
    }

    private GroupBox BuildSourceGroup(ToolTip tips)
    {
        _pick.TabIndex = 0;
        _closed.TabIndex = 1;
        _banks.TabIndex = 2;
        var actions = new FlowLayoutPanel { AutoSize = true, WrapContents = true, TabIndex = 1 };
        actions.Controls.AddRange([_closed, _banks]);
        tips.SetToolTip(_pick, "Chọn Alignment thiết kế hoặc đa tuyến nhẹ mở chứa các đỉnh PI.");
        tips.SetToolTip(_closed, "Đa tuyến nhẹ kín, không cung, không tự cắt.");
        tips.SetToolTip(_banks, "Hai đa tuyến mở. Kiểm tra hướng và hai đoạn nối đầu, cuối.");
        return new FieldGroup("Nguồn chỉ đọc · đơn vị mét", tips)
            .AddRow("Tim / đường đỉnh", _sourceName, _pick, "Giữ nguyên đầu cuối và thứ tự đỉnh.")
            .AddRow("Vật cản", _boundary, actions, "Chọn ranh ngoài của một vật cản.").Box;
    }

    private static DataGridView Grid(string title) => new()
    {
        AccessibleName = title, AllowUserToAddRows = false, AllowUserToDeleteRows = false,
        AllowUserToOrderColumns = false, AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill,
        RowHeadersVisible = false, ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.AutoSize,
        EditMode = DataGridViewEditMode.EditOnEnter, TabIndex = 0
    };

    private static void Column(DataGridView grid, string header, int min, bool edit = false) =>
        grid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = header, ReadOnly = !edit, MinimumWidth = min,
            FillWeight = min, SortMode = DataGridViewColumnSortMode.NotSortable });

    private GroupBox BuildPiGroup(ToolTip tips)
    {
        Column(_pi, "PI", 38);
        Column(_pi, "LT gốc", 74);
        Column(_pi, "X Đông", 95);
        Column(_pi, "Y Bắc", 95);
        _pi.Columns.Add(new DataGridViewComboBoxColumn { HeaderText = "Giữ điểm", DataSource = Modes,
            MinimumWidth = 120, FillWeight = 120, SortMode = DataGridViewColumnSortMode.NotSortable });
        Column(_pi, "Dung sai", 68, true);
        Column(_pi, "R", 65, true);
        Column(_pi, "Ls/đầu", 68, true);
        var group = new FieldGroup("Bảng đỉnh · chọn rõ cách giữ từng PI giữa", tips)
            .AddFullRow(FormBuilder.Label("Khóa PI giữ giao điểm tiếp tuyến. Phải đi qua kiểm tra trên tim cong theo dung sai nhập."))
            .AddFullRow(FormBuilder.Label("LT tại PI cong lấy giữa cụm cong. R = 0 giữ góc gãy; Ls = 0 không có chuyển tiếp."))
            .AddFullRow(_pi, 300, "Chỉ chỉnh R, Ls trong khoảng thử. Chọn Tự do để cho phép dịch.");
        group.Box.TabIndex = 1;
        return group.Box;
    }

    private GroupBox BuildRangeGroup(ToolTip tips)
    {
        _from.TabIndex = 0; _to.TabIndex = 1; _standard.TabIndex = 2; _speed.TabIndex = 3;
        return new FieldGroup("Phạm vi gốc và tiêu chuẩn sàng lọc", tips)
            .AddRow("Từ LT (m)", _from, tooltip: "Lý trình tim gốc, đa tuyến tính từ 0.")
            .AddRow("Đến LT (m)", _to, tooltip: "Chọn PI theo lý trình, kiểm vật cản toàn tuyến.")
            .AddRow("Tiêu chuẩn", _standard, tooltip: "Chọn theo hồ sơ thiết kế.")
            .AddRow("V (km/h)", _speed, tooltip: "Vận tốc được tiêu chuẩn hỗ trợ.").Box;
    }

    private GroupBox BuildSearchGroup(ToolTip tips)
    {
        _side.Items.AddRange(["Thử cả hai phía", "Trái", "Phải"]);
        _side.SelectedIndex = 0;
        _side.TabIndex = 0; _step.TabIndex = 1; _limit.TabIndex = 2; _error.TabIndex = 3; _cap.TabIndex = 4;
        var group = new FieldGroup("Dịch cụm PI theo pháp tuyến", tips)
            .AddRow("Phía dịch", _side, tooltip: "Theo chiều tăng lý trình; trái dương.")
            .AddRow("Bước (m)", _step, tooltip: "Bước dịch dương, không vượt giới hạn.")
            .AddRow("Giới hạn (m)", _limit, tooltip: "Mức dịch tối đa của mỗi PI tự do.")
            .AddRow("Sai số dây (m)", _error, tooltip: "Giới hạn sai số khi chia cong; trừ dự phòng khỏi khoảng hở.")
            .AddRow("Số lượt tối đa", _cap, tooltip: "Từ 1 đến 10000, mỗi phía tính một lượt.");
        group.Box.TabIndex = 1;
        return group.Box;
    }

    private GroupBox BuildWidthGroup(ToolTip tips)
    {
        Column(_width, "Bên", 60);
        foreach (var caption in new[] { "Nửa nền", "Mở rộng", "Rãnh", "ΔH", "Ngang/đứng", "Bảo vệ" })
            Column(_width, caption, 75, true);
        _width.Rows.Add("Trái");
        _width.Rows.Add("Phải");
        var group = new FieldGroup("Kịch bản từng bên (m) · không phải số liệu địa hình", tips)
            .AddFullRow(FormBuilder.Label("Từ tim tới ranh bảo vệ = nửa nền + mở rộng + rãnh + |ΔH| × ngang/đứng + bảo vệ."))
            .AddFullRow(FormBuilder.Label("Nhập 0 nếu không xét thành phần. Không để trống; không dùng dấu phân cách hàng nghìn."))
            .AddFullRow(_width, 100, "ΔH là chênh cao đào hoặc đắp giả định. Hệ số là số mét ngang trên 1 m đứng.");
        group.Box.TabIndex = 1;
        return group.Box;
    }

    private GroupBox BuildResultsGroup(ToolTip tips)
    {
        _summary.TabIndex = 0; _choices.TabIndex = 1; _detail.TabIndex = 2;
        _summary.AccessibleName = "Kết quả tìm và vị trí vướng";
        _detail.AccessibleName = "Thông số phương án và cảnh báo";
        return new FieldGroup("Kết quả theo kịch bản · chưa kiểm địa hình, trắc dọc hay hành lang thực", tips)
            .AddFullRow(_summary, 88, "Lý trình vướng trên tim gốc, số lượt đã thử và lý do loại.")
            .AddRow("Phương án", _choices, tooltip: "Xếp theo độ dịch tăng, cùng độ dịch chọn hở lớn trước.")
            .AddFullRow(_detail, 145, "Xem PI, thông số cong và các cảnh báo trước khi tạo tim.").Box;
    }

    private GroupBox BuildDestinationGroup(ToolTip tips)
    {
        _name.TabIndex = 0; _layer.TabIndex = 1; _style.TabIndex = 2; _labels.TabIndex = 3;
        var group = new FieldGroup("Tim mới trong bản vẽ hiện tại", tips)
            .AddRow("Tên mới", _name, tooltip: "Không trùng tên tim đã có.")
            .AddRow("Lớp", _layer, tooltip: "Lớp cục bộ đang bật, không khóa hay đóng băng.")
            .AddRow("Kiểu tim", _style, tooltip: "Kiểu hiển thị của Alignment mới.")
            .AddRow("Bộ nhãn", _labels, tooltip: "Chọn bộ nhãn trong bản vẽ đích.");
        group.Box.TabIndex = 1;
        return group.Box;
    }
}
