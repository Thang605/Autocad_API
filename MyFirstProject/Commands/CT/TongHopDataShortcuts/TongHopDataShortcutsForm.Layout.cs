using MyFirstProject.Shared.UI;
using WinFormsButton = System.Windows.Forms.Button;
using WinFormsTextBox = System.Windows.Forms.TextBox;
using WinFormsComboBox = System.Windows.Forms.ComboBox;
using WinFormsLabel = System.Windows.Forms.Label;

namespace MyFirstProject.Commands.CT.TongHopDataShortcuts;

internal sealed partial class TongHopDataShortcutsForm
{
    private readonly WinFormsTextBox _working = new(), _project = new(), _template = new(), _output = new();
    private readonly WinFormsComboBox _mode = DrawingComboBoxes.CreateDropDown();
    private readonly ListBox _sources = new() { HorizontalScrollbar = true, SelectionMode = SelectionMode.MultiExtended };
    private readonly CheckedListBox _objects = new() { HorizontalScrollbar = true, CheckOnClick = true };
    private readonly WinFormsTextBox _log = new()
    {
        Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Both, WordWrap = false,
        AccessibleName = "Thao tác dự kiến và kết quả"
    };
    private readonly WinFormsLabel _status = FormBuilder.Label("Chọn nguồn đã lưu, đóng và không bị khóa.");
    private readonly WinFormsButton _scan = FormBuilder.ActionButton("Đọc nguồn");
    private readonly WinFormsButton _preview = FormBuilder.ActionButton("Xem trước");
    private readonly WinFormsButton _run = FormBuilder.ActionButton("Tạo tổng hợp", ButtonKind.Primary, 145);
    private readonly WinFormsButton _cancel = FormBuilder.ActionButton("Đóng");
    private GroupBox _paths = null!, _selection = null!;

    private void BuildLayout()
    {
        FormBuilder.ApplyStandardStyle(this, "Tổng hợp Data Shortcuts", new Size(720, 560));
        Size = new Size(900, 810);
        var tip = FormBuilder.CreateToolTip(this);
        _paths = BuildPathsGroup(tip).Box;
        _selection = BuildSelectionGroup(tip).Box;
        var review = BuildReviewGroup(tip).Box;
        _paths.TabIndex = 0;
        _selection.TabIndex = 1;
        review.TabIndex = 2;
        var bar = FormBuilder.ButtonBar(_scan, _preview, _run, _cancel);
        bar.TabIndex = 3;
        _scan.TabIndex = 0;
        _preview.TabIndex = 1;
        _run.TabIndex = 2;
        _cancel.TabIndex = 3;
        tip.SetToolTip(_scan, "Đọc lại các DWG bằng Core Console. Không lưu nguồn.");
        tip.SetToolTip(_preview, "Kiểm tra khóa, phụ thuộc, nền và dự án. Không phát hành.");
        tip.SetToolTip(_run, "Xác nhận danh sách thay đổi trước khi tạo DWG mới.");
        tip.SetToolTip(_cancel, "Esc: yêu cầu dừng an toàn hoặc đóng biểu mẫu.");
        AcceptButton = _scan;
        CancelButton = _cancel;
        _cancel.DialogResult = DialogResult.None;
        _preview.Enabled = _run.Enabled = false;
        FormBuilder.BuildBody(this, bar, _paths, _selection, review);
    }

    private FieldGroup BuildPathsGroup(ToolTip tip)
    {
        _mode.Items.AddRange(["Dùng dự án có sẵn", "Tạo dự án mới"]);
        _mode.SelectedIndex = 0;
        _working.TabIndex = 0;
        _mode.TabIndex = 2;
        _project.TabIndex = 3;
        _template.TabIndex = 5;
        _output.TabIndex = 7;
        var choose = Pick("Chọn dự án…", 4, () => PickFolder(true));
        _mode.SelectedIndexChanged += (_, _) => choose.Enabled = _mode.SelectedIndex == 0;
        return new FieldGroup("1. Dự án và bản vẽ đích", tip)
            .AddRow("Working Folder:", _working, Pick("Thư mục…", 1, () => PickFolder(false)), "Thư mục cha của dự án.")
            .AddRow("Thao tác:", _mode, tooltip: "Không tự động dùng dự án hiện hành.")
            .AddRow("Tên dự án:", _project, choose, "Một tên thư mục con, không phải đường dẫn.")
            .AddRow("Mẫu hoặc nền:", _template, Pick("Chọn nền…", 6, PickTemplate), "DWT/DWG sạch hoặc DWG chỉ có DREF cùng dự án.")
            .AddRow("DWG mới:", _output, Pick("Lưu tại…", 8, PickOutput), "Không ghi đè tệp có sẵn.");
    }

    private FieldGroup BuildSelectionGroup(ToolTip tip)
    {
        _sources.AccessibleName = "Các DWG nguồn";
        _objects.AccessibleName = "Đối tượng được phát hành hoặc tham chiếu";
        var actions = new FlowLayoutPanel { AutoSize = true, WrapContents = true, TabIndex = 0 };
        actions.Controls.AddRange([Pick("Thêm DWG…", 0, PickSources), Pick("Bỏ nguồn", 1, RemoveSources),
            Pick("Chọn hết", 2, () => MarkAll(true)), Pick("Bỏ chọn hết", 3, () => MarkAll(false))]);
        _sources.TabIndex = 1;
        _objects.TabIndex = 2;
        return new FieldGroup("2. Đọc nguồn → đánh dấu đối tượng (chọn cả tim mẹ của profile và nhóm cọc)", tip)
            .AddFullRow(actions, "Có thể thêm nhiều tệp từ các thư mục khác nhau.")
            .AddFullRow(_sources, 58, "Chọn dòng rồi bấm Bỏ nguồn để loại khỏi danh sách.")
            .AddFullRow(_objects, 145, "Chỉ liệt kê đối tượng cục bộ. Khóa gồm loại, tên, handle và đường dẫn nguồn.");
    }

    private FieldGroup BuildReviewGroup(ToolTip tip) => new FieldGroup("3. Xem trước và kết quả", tip)
        .AddFullRow(_status).AddFullRow(_log, 140, "Có thể sao chép bằng Ctrl+A và Ctrl+C.");

    private static WinFormsButton Pick(string caption, int index, Action action)
    {
        var button = FormBuilder.ActionButton(caption, ButtonKind.Normal, 135);
        button.TabIndex = index;
        button.Click += (_, _) => action();
        return button;
    }
}
