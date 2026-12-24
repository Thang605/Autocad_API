using System.Drawing;
using System.Windows.Forms;
using MyFirstProject.Shared.UI;

namespace MyFirstProject.Assistant;

public sealed partial class AssistantControl
{
    private Label _status = null!, _planTitle = null!;
    private RichTextBox _history = null!;
    private RichTextBox _details = null!;
    private TextBox _input = null!;
    private ComboBox _operations = null!;
    private TabControl _tabs = null!;
    private DataGridView _grid = null!;
    private Button _send = null!, _stop = null!, _approve = null!, _reject = null!,
        _refresh = null!, _reconnect = null!, _reconcile = null!, _configureButton = null!;

    private void BuildLayout()
    {
        SuspendLayout();
        Font = StandardFonts.Regular;
        AutoScaleMode = AutoScaleMode.Dpi;
        Padding = new Padding(6);
        MinimumSize = new Size(280, 320);
        _status = new Label { Dock = DockStyle.Top, AutoSize = true, UseMnemonic = false,
            MaximumSize = new Size(1200, 0), Padding = new Padding(3, 4, 3, 8), AccessibleName = "Trạng thái trợ lý" };
        var toolbar = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, WrapContents = true };
        _reconnect = FormBuilder.ActionButton("Kết nối lại", minWidth: 110);
        _refresh = FormBuilder.ActionButton("Ngữ cảnh", minWidth: 95);
        _configureButton = FormBuilder.ActionButton("Cấu hình", minWidth: 95);
        toolbar.Controls.AddRange([_reconnect, _refresh, _configureButton, BuildReasoningButton()]);
        _reconnect.Click += async (_, _) => { ReloadConfiguration(); await SendAsync("connect"); };
        _refresh.Click += async (_, _) => await SendAsync("context");
        _configureButton.Click += (_, _) => _configure();
        _tips.SetToolTip(_refresh, "Đọc các đối tượng đang chọn. Bản vẽ được khóa vào phiên chat khi kết nối.");
        _tips.SetToolTip(_reconnect, "Bắt đầu hội thoại mới với bản vẽ đang active; lịch sử hiển thị vẫn giữ.");

        _history = new RichTextBox { Dock = DockStyle.Fill, ReadOnly = true, DetectUrls = false,
            BackColor = SystemColors.Window, BorderStyle = BorderStyle.FixedSingle, AccessibleName = "Lịch sử hội thoại" };
        _input = new TextBox { Dock = DockStyle.Bottom, Multiline = true, Height = 80,
            ScrollBars = ScrollBars.Vertical, AccessibleName = "Yêu cầu cho trợ lý", PlaceholderText = "Nhập yêu cầu... Ctrl+Enter để gửi" };
        _input.TextChanged += (_, _) => _lastInput = _input.Text;
        _input.KeyDown += async (_, e) =>
        {
            if (e.Control && e.KeyCode == Keys.Enter && !_busy && !_hasPlan)
            { e.SuppressKeyPress = true; await SendAsync("chat", _input.Text); }
        };
        _send = FormBuilder.ActionButton("Gửi", ButtonKind.Primary, 80);
        _stop = FormBuilder.ActionButton("Dừng", minWidth: 80);
        _send.Click += async (_, _) => await SendAsync("chat", _input.Text);
        _stop.Click += async (_, _) => await SendAsync("cancel");
        var chat = new TabPage("Hội thoại");
        chat.Controls.Add(_history); chat.Controls.Add(_input);
        chat.Controls.Add(FormBuilder.ButtonBar(_send, BuildMicrophoneButton(), _stop));

        _planTitle = new Label { Dock = DockStyle.Top, AutoSize = true, UseMnemonic = false,
            Text = "Chưa có kế hoạch.", Padding = new Padding(4), AccessibleName = "Mô tả kế hoạch" };
        _grid = new DataGridView { Dock = DockStyle.Fill, ReadOnly = true, AllowUserToAddRows = false,
            AllowUserToDeleteRows = false, AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill,
            RowHeadersVisible = false, AccessibleName = "PVI trước và sau thay đổi" };
        foreach (string title in new[] { "PVI", "Lý trình", "Trước", "Sau" }) _grid.Columns.Add(title, title);
        _approve = FormBuilder.ActionButton("Duyệt thay đổi", ButtonKind.Primary, 130);
        _reject = FormBuilder.ActionButton("Bỏ kế hoạch", minWidth: 115);
        _approve.Click += async (_, _) => await SendAsync("approve");
        _reject.Click += async (_, _) => await SendAsync("reject");
        var preview = new TabPage("Kế hoạch");
        preview.Controls.Add(_grid); preview.Controls.Add(_planTitle);
        preview.Controls.Add(FormBuilder.ButtonBar(_approve, _reject));
        _tabs = new TabControl { Dock = DockStyle.Fill, AccessibleName = "Hội thoại và kế hoạch" };
        _tabs.TabPages.AddRange([chat, preview]);
        _details = new RichTextBox { Dock = DockStyle.Fill, ReadOnly = true, DetectUrls = false,
            BackColor = SystemColors.Window, AccessibleName = "Chi tiết công cụ và kiểm chứng" };
        var details = new TabPage("Chi tiết"); details.Controls.Add(_details); _tabs.TabPages.Add(details);

        var recovery = new TableLayoutPanel { Dock = DockStyle.Bottom, AutoSize = true, ColumnCount = 2 };
        recovery.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        recovery.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        _operations = new ComboBox { Dock = DockStyle.Fill, DropDownStyle = ComboBoxStyle.DropDown,
            AccessibleName = "Mã thao tác cần đối soát" };
        _reconcile = FormBuilder.ActionButton("Đối soát", minWidth: 95);
        _reconcile.Click += async (_, _) => await SendAsync("reconcile");
        recovery.Controls.Add(_operations, 0, 0); recovery.Controls.Add(_reconcile, 1, 0);
        _tips.SetToolTip(_reconcile, "Tra journal sau timeout hoặc mất kết nối; không gửi lại thao tác ghi.");
        Controls.Add(_tabs); Controls.Add(recovery); Controls.Add(BuildPermissionBar()); Controls.Add(_status); Controls.Add(toolbar);
        Resize += (_, _) => WrapLabels();
        WrapLabels();
        ResumeLayout(true);
    }

    private void WrapLabels()
    {
        _status.MaximumSize = new Size(Math.Max(100, ClientSize.Width - 16), 0);
        _planTitle.MaximumSize = new Size(Math.Max(100, ClientSize.Width - 30), 0);
    }
}
