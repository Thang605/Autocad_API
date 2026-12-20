using System.Drawing;
using System.Windows.Forms;
using MyFirstProject.Shared.UI;
using WinFormsButton = System.Windows.Forms.Button;
using WinFormsLabel = System.Windows.Forms.Label;
using WinFormsTextBox = System.Windows.Forms.TextBox;
using WinFormsComboBox = System.Windows.Forms.ComboBox;

namespace MyFirstProject.Commands.CT.TaoCongTrinh;

internal sealed partial class TaoCongTrinhForm
{
    private readonly WinFormsTextBox _parent = new() { TabIndex = 0 };
    private readonly WinFormsTextBox _name = new() { TabIndex = 2 };
    private readonly WinFormsTextBox _groups = new()
    {
        Multiline = true, AcceptsReturn = true, WordWrap = false, ScrollBars = ScrollBars.Both,
        AccessibleName = "Tên thư mục, một nhóm mỗi dòng", TabIndex = 0
    };
    private readonly WinFormsComboBox _group = DrawingComboBoxes.CreateDropDown();
    private readonly ListView _files = new()
    {
        View = View.Details, FullRowSelect = true, HideSelection = false, MultiSelect = true,
        ShowItemToolTips = true, AccessibleName = "Tệp được chọn để sao chép", TabIndex = 3
    };
    private readonly WinFormsTextBox _report = new()
    {
        Multiline = true, ScrollBars = ScrollBars.Both, WordWrap = false, ReadOnly = true,
        BackColor = SystemColors.Window, AccessibleName = "Cây thư mục và chi tiết đối chiếu", TabIndex = 1
    };
    private readonly WinFormsLabel _status = FormBuilder.Label("Chưa xem trước.", true);
    private readonly WinFormsButton _preview = FormBuilder.ActionButton("Xem trước");
    private readonly WinFormsButton _apply = FormBuilder.ActionButton("Tạo hồ sơ", ButtonKind.Primary);
    private readonly WinFormsButton _close = FormBuilder.ActionButton("Đóng");
    private GroupBox _projectBox = null!;
    private GroupBox _inputBox = null!;

    private void BuildLayout()
    {
        FormBuilder.ApplyStandardStyle(this, "Tạo hồ sơ công trình", new Size(700, 530));
        Size = new Size(850, 800);
        ToolTip tips = FormBuilder.CreateToolTip(this);
        _projectBox = BuildProjectGroup(tips).Box;
        _inputBox = BuildInputGroup(tips).Box;
        var results = BuildResultsGroup(tips).Box;
        _projectBox.TabIndex = 0;
        _inputBox.TabIndex = 1;
        results.TabIndex = 2;
        _preview.TabIndex = 0;
        _apply.TabIndex = 1;
        _close.TabIndex = 2;
        _apply.Enabled = false;
        tips.SetToolTip(_preview, "Đối chiếu SHA-256 và kiểm tra xung đột, chưa tạo thư mục hoặc tệp.");
        tips.SetToolTip(_apply, "Chỉ ghi theo nội dung vừa xem và xác nhận. Không ghi đè.");
        tips.SetToolTip(_close, "Esc: đóng hộp thoại hoặc yêu cầu dừng khi đang xử lý.");
        AcceptButton = _preview;
        CancelButton = _close;
        _close.DialogResult = DialogResult.None;
        var buttons = FormBuilder.ButtonBar(_preview, _apply, _close);
        buttons.TabIndex = 1;
        FormBuilder.BuildBody(this, buttons, _projectBox, _inputBox, results);
    }

    private FieldGroup BuildProjectGroup(ToolTip tips)
    {
        var browse = FormBuilder.ActionButton("Chọn thư mục…");
        browse.TabIndex = 1;
        browse.Click += (_, _) => ChooseParent();
        tips.SetToolTip(browse, "Mở hộp thoại chọn thư mục cha đã có.");
        return new FieldGroup("1. Vị trí công trình", tips)
            .AddRow("Thư mục cha:", _parent, browse, "Đường dẫn đầy đủ tới thư mục đang tồn tại.")
            .AddRow("Tên công trình:", _name, null, "Một tên duy nhất, không nhập cả đường dẫn.");
    }

    private FieldGroup BuildInputGroup(ToolTip tips)
    {
        var add = FormBuilder.ActionButton("Thêm tệp…");
        var remove = FormBuilder.ActionButton("Bỏ dòng chọn");
        _group.TabIndex = 1;
        add.TabIndex = 2;
        remove.TabIndex = 4;
        add.Click += (_, _) => AddFiles();
        remove.Click += (_, _) => RemoveFiles();
        tips.SetToolTip(add, "Chọn một hoặc nhiều tệp cho nhóm đích hiện tại.");
        tips.SetToolTip(remove, "Chỉ bỏ khỏi danh sách, không xóa tệp gốc.");
        _files.Columns.Add("Nhóm đích", 200);
        _files.Columns.Add("Đường dẫn nguồn", 520);
        return new FieldGroup("2. Nhóm hồ sơ (mỗi dòng một tên) và tệp tùy chọn", tips)
            .AddFullRow(_groups, 100, "Có thể thêm, bỏ hoặc sửa tên. Khi đổi nhóm, bỏ và chọn lại tệp thuộc nhóm đó.")
            .AddRow("Nhóm đích:", _group, add, "Chọn nơi chép trước khi thêm tệp. Để trống danh sách tệp nếu chỉ tạo thư mục.")
            .AddFullRow(_files, 96, "Mọi dòng trong danh sách đều được xét. Dùng Ctrl hoặc Shift để chọn nhiều dòng cần bỏ.")
            .AddFullRow(remove);
    }

    private FieldGroup BuildResultsGroup(ToolTip tips) => new FieldGroup("3. Xem trước và kết quả", tips)
        .AddFullRow(_status)
        .AddFullRow(_report, 158, "Xem từng nhóm, nguồn, đích, dấu vân tay, cảnh báo và xung đột. Có thể sao chép nội dung.");
}
