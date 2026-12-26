using System.Drawing;
using System.Windows.Forms;
using MyFirstProject.Shared.UI;
using WinFormsLabel = System.Windows.Forms.Label;

namespace MyFirstProject.Commands.CT.CauHinhTroLyAI;
public partial class CauHinhTroLyAIForm
{
    private TextBox _endpoint = null!, _model = null!, _keyVariable = null!, _roots = null!, _host = null!;
    private const int AntigravityIndex = 2;
    private ComboBox _provider = null!;
    private FlowLayoutPanel _loginActions = null!;
    private WinFormsLabel _loginStatus = null!;
    private NumericUpDown _steps = null!, _timeout = null!;
    private ComboBox _reasoning = null!;
    private CheckBox _voiceEnabled = null!, _speakReplies = null!;
    private TextBox _voiceRoot = null!;
    private NumericUpDown _recordingLimit = null!;

    private void BuildLayout()
    {
        FormBuilder.ApplyStandardStyle(this, "Cấu hình trợ lý AI Civil 3D", new Size(680, 640));
        _endpoint = new() { AccessibleName = "Endpoint Chat Completions", PlaceholderText = "https://.../v1/chat/completions" };
        _model = new() { AccessibleName = "Tên model" };
        _keyVariable = new() { AccessibleName = "Biến môi trường chứa API key" };
        _host = new() { AccessibleName = "Đường dẫn Assistant Host", PlaceholderText = "Để trống để dùng host đi kèm plugin" };
        _roots = new() { AccessibleName = "Thư mục tài liệu, mỗi dòng một thư mục", Multiline = true, ScrollBars = ScrollBars.Vertical };
        _steps = new() { AccessibleName = "Giới hạn bước", Minimum = 1, Maximum = 30, Value = 12 };
        _timeout = new() { AccessibleName = "Thời gian chờ AI, giây", Minimum = 30, Maximum = 1800, Value = 300 };
        _reasoning = new() { AccessibleName = "Mức suy luận", DropDownStyle = ComboBoxStyle.DropDownList };
        _reasoning.Items.AddRange(["auto", "minimal", "low", "medium", "high", "xhigh", "max"]);
        _reasoning.SelectedIndex = 0;
        _provider = new() { AccessibleName = "Giao thức nhà cung cấp", DropDownStyle = ComboBoxStyle.DropDownList };
        _provider.Items.AddRange(["OpenAI tương thích (Chat Completions)", "Anthropic (Claude — Messages API)",
            "Antigravity – Đăng nhập Google"]);
        _loginActions = BuildLoginActions();
        _loginStatus = FormBuilder.Label("");
        _loginStatus.AccessibleName = "Trạng thái đăng nhập Antigravity";
        _provider.SelectedIndexChanged += (_, _) => UpdateProviderControls();
        var provider = new FieldGroup("1. Nhà cung cấp AI", _tips)
            .AddRow("Giao thức:", _provider, tooltip: "Anthropic: endpoint để trống dùng https://api.anthropic.com/v1/messages, model dạng claude-…\nAntigravity dùng phiên Google của CLI, không cần API key.")
            .AddFullRow(_loginActions)
            .AddFullRow(_loginStatus)
            .AddRow("Endpoint đầy đủ:", _endpoint, tooltip: "Chỉ gọi khi gửi chat. Hỗ trợ HTTPS hoặc HTTP localhost. Anthropic để trống dùng mặc định.")
            .AddRow("Model:", _model).AddRow("Biến API key:", _keyVariable,
                tooltip: "Chỉ lưu tên biến môi trường. Không nhập API key vào ô này.")
            .AddRow("Mức suy luận:", _reasoning, tooltip: "Chọn mức nhà cung cấp hỗ trợ. Auto không gửi mức cố định; Max dành cho 9Router đã cấu hình.")
            .AddRow("Chờ AI (giây):", _timeout)
            .AddRow("Số bước tối đa:", _steps);
        var library = new FieldGroup("2. Thư viện tài liệu", _tips)
            .AddFullRow(FormBuilder.Label("Mỗi dòng một thư mục. Hiện hỗ trợ UTF-8: .txt, .md, .csv."))
            .AddFullRow(_roots, 100);
        var runtime = new FieldGroup("3. Bộ điều phối", _tips).AddRow("Assistant Host:", _host)
            .AddFullRow(FormBuilder.Label("Khi gửi chat, ngữ cảnh và dữ liệu công cụ được gửi đến nhà cung cấp đã chọn."));
        var save = FormBuilder.ActionButton("Lưu và mở trợ lý", ButtonKind.Primary);
        var cancel = FormBuilder.ActionButton("Đóng"); cancel.DialogResult = DialogResult.Cancel;
        save.Click += Save;
        AcceptButton = save; CancelButton = cancel;
        FormBuilder.BuildBody(this, FormBuilder.ButtonBar(save, cancel), provider.Box, BuildVoiceGroup().Box, library.Box, runtime.Box);
    }

    private FlowLayoutPanel BuildLoginActions()
    {
        var login = FormBuilder.ActionButton("Đăng nhập Google");
        var check = FormBuilder.ActionButton("Kiểm tra đăng nhập");
        login.TabIndex = 0; check.TabIndex = 1;
        _tips.SetToolTip(login, "Mở Antigravity CLI để bạn đăng nhập bằng tài khoản Google.");
        _tips.SetToolTip(check, "Chỉ kiểm tra phiên hiện tại, không mở đăng nhập.");
        login.Click += LoginGoogle;
        check.Click += CheckLoginAsync;
        return FormBuilder.ButtonBar(login, check);
    }

    private FieldGroup BuildVoiceGroup()
    {
        _voiceEnabled = new() { Text = "Bật micro tiếng Việt (chỉ thu khi bấm Nói)", AutoSize = true, UseMnemonic = false };
        _speakReplies = new() { Text = "Đọc câu trả lời bằng tiếng Việt", AutoSize = true, UseMnemonic = false };
        _voiceRoot = new() { AccessibleName = "Thư mục gói voice cục bộ" };
        _recordingLimit = new() { Minimum = 3, Maximum = 60, Value = 30, AccessibleName = "Thời lượng thu âm tối đa, giây" };
        return new FieldGroup("Giọng nói tiếng Việt cục bộ", _tips)
            .AddFullRow(_voiceEnabled).AddFullRow(_speakReplies)
            .AddRow("Thư mục voice:", _voiceRoot, tooltip: "Gói Whisper đa ngôn ngữ và Piper tiếng Việt được cài bằng Install-VietnameseVoice.ps1.")
            .AddRow("Thu tối đa (giây):", _recordingLimit)
            .AddFullRow(FormBuilder.Label("Âm thanh xử lý trên máy. Chỉ văn bản và ngữ cảnh gửi tới AI; thay đổi bản vẽ vẫn cần bấm duyệt."));
    }
}
