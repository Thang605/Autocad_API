using System;
using System.Drawing;
using System.Windows.Forms;
using MyFirstProject.Shared.UI;

namespace MyFirstProject.Commands.CTC.ThuVienSubassembly;

public sealed partial class ThuVienSubassemblyForm
{
    private TextBox _root = null!, _search = null!, _details = null!, _drawingReport = null!, _sourceReport = null!;
    private ComboBox _units = null!, _drawing = null!;
    private ListView _entries = null!, _codes = null!;
    private TabControl _tabs = null!;
    private System.Windows.Forms.Label _status = null!;
    private Button _load = null!, _xaml = null!;

    private void BuildLayout()
    {
        FormBuilder.ApplyStandardStyle(this, "Thư viện Subassembly — tra cứu và nhập PKT Autodesk", new Size(1040, 760));
        AutoScaleDimensions = new SizeF(96F, 96F);
        AutoScaleMode = AutoScaleMode.Dpi;
        var tips = FormBuilder.CreateToolTip(this);
        _root = new TextBox { AccessibleName = "Thư mục tài nguyên enu" };
        _search = new TextBox { AccessibleName = "Tìm tên, mô tả, tham số hoặc mã" };
        _units = DrawingComboBoxes.CreateDropDown();
        _units.Items.AddRange(new object[] { "Metric", "Imperial", "Tất cả" });
        var browse = FormBuilder.ActionButton("Chọn thư mục…");
        browse.Click += (_, _) => ChooseFolder();
        _load = FormBuilder.ActionButton("Nạp lại thư viện", ButtonKind.Primary);
        _load.Click += async (_, _) => await LoadCatalogAsync();
        var source = new FieldGroup("1. Nguồn tài nguyên và tìm kiếm", tips)
            .AddRow("Thư mục enu:", _root, browse, "Chọn thư mục chứa Subassemblies, XamlSubassemblies và file .codes. Không sửa nguồn.")
            .AddRow("Nhánh thư viện:", _units, _load, "Lọc theo thư mục Metric/Imperial. Đơn vị ATC hiển thị riêng, cảnh báo khi không khớp; không quy đổi.")
            .AddRow("Tìm kiếm:", _search);
        _tabs = new TabControl { Dock = DockStyle.Fill, AccessibleName = "Các trang tra cứu" };
        BuildLibraryTab();
        BuildCodeTab();
        BuildDrawingTab(tips);
        BuildImportTab(tips);
        var sourcePage = new TabPage("Nguồn và cảnh báo");
        _sourceReport = ReadOnlyText("Nguồn đã nạp và cảnh báo");
        sourcePage.Controls.Add(_sourceReport);
        _tabs.TabPages.Add(sourcePage);
        _status = FormBuilder.Label("Chọn nguồn tài nguyên rồi nạp thư viện.");
        _status.Dock = DockStyle.Bottom;
        var close = FormBuilder.ActionButton("Đóng");
        close.DialogResult = DialogResult.Cancel;
        CancelButton = close;
        AcceptButton = _load;
        var bar = FormBuilder.ButtonBar(close);
        var notice = FormBuilder.Label("Tra cứu chỉ đọc. Nhập PKT chỉ sau đối chiếu SHA256 và xác nhận; không tự rebuild Corridor.");
        notice.Dock = DockStyle.Bottom;
        Controls.Add(_tabs);
        Controls.Add(source.Box);
        Controls.Add(notice);
        Controls.Add(_status);
        Controls.Add(bar);
        ResumeLayout(true);
    }

    private void BuildLibraryTab()
    {
        var page = new TabPage("Subassembly và tham số");
        _entries = CreateList("Tên", "Nhánh / Units ATC", "Loại", "Nguồn");
        _entries.Columns[0].Width = 240;
        _entries.Columns[1].Width = 175;
        _entries.Columns[3].Width = 460;
        _details = ReadOnlyText("Chi tiết Subassembly và tham số");
        var split = new SplitContainer { Dock = DockStyle.Fill, Orientation = Orientation.Horizontal,
            Size = new Size(980, 450), SplitterDistance = 195, Panel1MinSize = 80, Panel2MinSize = 80 };
        split.Panel1.Controls.Add(_entries);
        split.Panel2.Controls.Add(_details);
        _xaml = FormBuilder.ActionButton("Đọc biểu thức mã XAML");
        _xaml.Click += async (_, _) => await ReadXamlAsync();
        var copy = FormBuilder.ActionButton("Sao chép đường dẫn");
        copy.Click += (_, _) => Guard(() => { if (SelectedEntry is { } e) Clipboard.SetText(e.Source); });
        page.Controls.Add(split);
        page.Controls.Add(FormBuilder.ButtonBar(_xaml, copy));
        _tabs.TabPages.Add(page);
    }

    private void BuildCodeTab()
    {
        var page = new TabPage("Mã chuẩn tham khảo");
        _codes = CreateList("Mã", "Mã gốc", "Mô tả / cờ CSV nguyên bản", "Nguồn");
        _codes.Columns[0].Width = 160;
        _codes.Columns[1].Width = 160;
        _codes.Columns[2].Width = 480;
        page.Controls.Add(_codes);
        _tabs.TabPages.Add(page);
    }

    private void BuildDrawingTab(ToolTip tips)
    {
        var page = new TabPage("Assembly / Corridor trong bản vẽ");
        _drawing = DrawingComboBoxes.CreateDropDown();
        var pick = FormBuilder.ActionButton("Chọn trên bản vẽ");
        pick.Click += (_, _) => Guard(PickDrawingObject);
        var inspect = FormBuilder.ActionButton("Đọc và đối chiếu");
        inspect.Click += (_, _) => Guard(InspectDrawing);
        var refresh = FormBuilder.ActionButton("Nạp lại đối tượng");
        refresh.Click += (_, _) => Guard(RefreshDrawingObjects);
        var copy = FormBuilder.ActionButton("Sao chép báo cáo");
        copy.Click += (_, _) => Guard(() => { if (_drawingReport.Text.Length > 0) Clipboard.SetText(_drawingReport.Text); });
        var group = new FieldGroup("2. Đối tượng hiện có", tips).AddRow("Assembly / Corridor:", _drawing, pick,
            "Đọc cấu trúc Assembly, mã Link/Shape và Assembly theo Region. Không thay đổi bản vẽ.");
        _drawingReport = ReadOnlyText("Báo cáo Assembly hoặc Corridor");
        page.Controls.Add(_drawingReport);
        page.Controls.Add(group.Box);
        page.Controls.Add(FormBuilder.ButtonBar(refresh, inspect, copy));
        _tabs.TabPages.Add(page);
    }

    private static ListView CreateList(params string[] columns)
    {
        var list = new ListView { Dock = DockStyle.Fill, View = View.Details, FullRowSelect = true,
            MultiSelect = false, HideSelection = false, AccessibleName = string.Join(", ", columns) };
        foreach (string column in columns) list.Columns.Add(column, 100);
        return list;
    }

    private static TextBox ReadOnlyText(string name) => new()
    {
        Dock = DockStyle.Fill, Multiline = true, ReadOnly = true, WordWrap = false,
        ScrollBars = ScrollBars.Both, AccessibleName = name, BackColor = SystemColors.Window
    };
}
