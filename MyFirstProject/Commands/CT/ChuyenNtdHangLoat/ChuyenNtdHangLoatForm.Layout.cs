using MyFirstProject.Shared.UI;
using WinFormsButton = System.Windows.Forms.Button;
using WinFormsComboBox = System.Windows.Forms.ComboBox;
using WinFormsTextBox = System.Windows.Forms.TextBox;

namespace MyFirstProject.Commands.CT.ChuyenNtdHangLoat;

internal sealed partial class ChuyenNtdHangLoatForm
{
    private readonly DataGridView _grid = new();
    private readonly WinFormsComboBox _template = DrawingComboBoxes.CreateDropDown();
    private readonly WinFormsTextBox _log = new() { Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical };
    private readonly WinFormsButton _run = FormBuilder.ActionButton("Chuyển các tuyến", ButtonKind.Primary);
    private readonly WinFormsButton _cancel = FormBuilder.ActionButton("Đóng");
    private readonly List<GroupBox> _inputs = [];
    private ToolTip _tip = null!;

    private void BuildLayout()
    {
        FormBuilder.ApplyStandardStyle(this, "Chuyển NTD hàng loạt", new Size(860, 570));
        _tip = FormBuilder.CreateToolTip(this);
        _inputs.Add(BuildFilesGroup());
        _inputs.Add(BuildRoutesGroup());
        var results = BuildResultsGroup();
        _inputs[0].TabIndex = 0;
        _inputs[1].TabIndex = 1;
        results.TabIndex = 2;
        _run.TabIndex = 0;
        _cancel.TabIndex = 1;
        _run.Click += RunClick;
        _cancel.Click += (_, _) => { if (_running != null) CancelRun(); else Close(); };
        _tip.SetToolTip(_run, "Kiểm tra từng hàng, sau đó dựng và mở lại từng DWG trên bản sao.");
        _tip.SetToolTip(_cancel, "Esc: hủy phần còn lại hoặc đóng cửa sổ. Tệp đã giao được giữ lại.");
        AcceptButton = _run;
        CancelButton = _cancel;
        _cancel.DialogResult = DialogResult.None;
        var bar = FormBuilder.ButtonBar(_run, _cancel);
        bar.TabIndex = 3;
        FormBuilder.BuildBody(this, bar, _inputs[0], _inputs[1], results);
    }

    private GroupBox BuildFilesGroup()
    {
        var group = new FieldGroup("1. Nguồn và mẫu khảo sát", _tip);
        var choose = Action("Duyệt mẫu…", "Chọn DWG Civil 3D hệ mét, độc lập, đã đóng.", BrowseTemplate);
        _template.TabIndex = 0;
        choose.TabIndex = 1;
        group.AddRow("Mẫu cho hàng mới:", _template, choose, "Danh sách mẫu đã chọn trong phiên. Không thay tự động các hàng cũ.");
        var actions = new FlowLayoutPanel { AutoSize = true, WrapContents = true, TabIndex = 2 };
        actions.Controls.AddRange([
            Action("Thêm NTD…", "Chọn một hoặc nhiều NTD 3.5.", AddInputs),
            Action("DWG tim…", "Chọn bình đồ riêng, đọc trên bản sao theo hàng NTD.", ChooseCad),
            Action("Áp mẫu cho hàng", "Gán mẫu phía trên cho hàng đang chọn.", () => ApplyTemplate(false)),
            Action("Áp mẫu cho tất cả", "Gán mẫu phía trên cho mọi hàng.", () => ApplyTemplate(true)),
            Action("Đích của hàng…", "Chọn DWG mới cho hàng hiện tại.", ChooseOutput),
            Action("Bỏ hàng", "Chỉ bỏ hàng trong bảng, không xóa tệp.", RemoveRow)
        ]);
        group.AddFullRow(actions);
        return group.Box;
    }

    private GroupBox BuildRoutesGroup()
    {
        var group = new FieldGroup("2. Kiểm tra từng hàng • nhấp đúp vào đường dẫn để chọn tệp", _tip);
        var pick = Action("Chọn hai điểm…", "Chọn gốc và điểm trên hướng đầu tuyến tại Model (m).", Pick);
        var help = FormBuilder.Label("Có DWG tim: lấy gốc và phương đầu. Chọn Toàn tim CAD để giữ hình học.");
        group.AddRow("Hàng hiện tại:", help, pick);
        _grid.AllowUserToAddRows = _grid.AllowUserToDeleteRows = _grid.AllowUserToResizeRows = false;
        _grid.MultiSelect = false;
        _grid.RowHeadersWidth = 55;
        _grid.TabIndex = 1;
        _grid.RowTemplate.Height = 28;
        _grid.ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.AutoSize;
        _grid.BackgroundColor = SystemColors.Window;
        _grid.AccessibleName = "Các tuyến cần chuyển";
        AddColumn("Route", "Mã tuyến", 104, "Tên tim riêng, tối đa 64 ký tự.");
        AddColumn("Status", "Trạng thái", 96, "Xem chi tiết trong nhật ký.");
        _grid.Columns["Status"]!.Frozen = _grid.Columns["Route"]!.Frozen = true;
        _grid.Columns["Status"]!.ReadOnly = true;
        AddColumn("Input", "NTD nguồn", 168, "NTD 3.5, UTF-8, TYPEINPUT 0.");
        AddColumn("Cad", "DWG tim", 174, "Nhấp đúp để chọn DWG riêng. Xóa đường dẫn để nhập gốc thủ công.");
        AddColumn("Handle", "Handle", 82, "Mã đối tượng trong Model (LIST). Chỉ được để trống khi có duy nhất một ứng viên.");
        AddColumn("Full", "Toàn tim CAD", 82, "Bỏ chọn: lấy gốc và phương đầu, góc sau theo NTD. Chọn: dùng toàn tim CAD.", true);
        AddColumn("Verify", "Kiểm mét", 78, "Chỉ khi INSUNITS=0 hoặc 1 nhưng tọa độ thực là mét: phải khớp mọi đỉnh tim gãy và NTD. Không đổi tỷ lệ.", true);
        AddColumn("Local", "Cục bộ", 68, "Không sử dụng ba cột tọa độ khi chọn cục bộ.", true);
        AddColumn("East", "Đông (m)", 112, "Tọa độ X đầu tuyến theo mét, không phân nhóm hàng nghìn.");
        AddColumn("North", "Bắc (m)", 112, "Tọa độ Y đầu tuyến theo mét, không phân nhóm hàng nghìn.");
        AddColumn("Azimuth", "Phương vị (°)", 114, "Từ 0 đến dưới 360 độ.");
        AddColumn("Split", "Tách bậc", 84, "Cho phép kiểm tra tách bậc 0,002 m với hai cặp đối ứng, không có đỉnh hoặc mặt cắt.", true);
        AddColumn("Template", "DWG mẫu", 228, "Mẫu Civil 3D hệ mét có style khảo sát.");
        AddColumn("Output", "DWG đích mới", 260, "Chọn tệp mới trong thư mục đã có, không ghi đè.");
        _grid.CellDoubleClick += BrowseCell;
        _grid.CellValueChanged += CellChanged;
        _grid.CurrentCellDirtyStateChanged += (_, _) =>
        {
            if (_grid.IsCurrentCellDirty && _grid.CurrentCell is DataGridViewCheckBoxCell)
                _grid.CommitEdit(DataGridViewDataErrorContexts.Commit);
        };
        group.AddFullRow(_grid, 220, "Cuộn ngang để xem DWG mẫu và đích. Không suy gốc từ tên hay thứ tự tệp.");
        return group.Box;
    }

    private GroupBox BuildResultsGroup()
    {
        var group = new FieldGroup("3. Tiến độ và kết quả", _tip);
        _log.AccessibleName = "Nhật ký theo hàng";
        _log.Text = "Thêm NTD, kiểm tra mã và đích. Giữ cả cọc chỉ có cao độ tim. Mỗi tuyến cần ít nhất một mặt cắt đủ hai phía.";
        group.AddFullRow(_log, 105, "Có thể chọn và sao chép nội dung nhật ký.");
        return group.Box;
    }

    private WinFormsButton Action(string text, string help, Action handler)
    {
        var button = FormBuilder.ActionButton(text);
        _tip.SetToolTip(button, help);
        button.Click += (_, _) =>
        {
            try { if (_running == null && _grid.EndEdit()) handler(); }
            catch (Exception ex) { ShowIssue(ex.Message); }
        };
        return button;
    }

    private void AddColumn(string name, string label, int width, string help, bool check = false)
    {
        DataGridViewColumn column = check ? new DataGridViewCheckBoxColumn() : new DataGridViewTextBoxColumn();
        column.Name = name;
        column.HeaderText = label;
        column.ToolTipText = help;
        column.Width = width;
        column.SortMode = DataGridViewColumnSortMode.NotSortable;
        _grid.Columns.Add(column);
    }
}
