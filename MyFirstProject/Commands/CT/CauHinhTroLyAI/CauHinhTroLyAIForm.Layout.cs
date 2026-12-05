using System.Drawing;
using System.Windows.Forms;
using MyFirstProject.Shared.UI;

namespace MyFirstProject.Commands.CT.CauHinhTroLyAI;
public partial class CauHinhTroLyAIForm
{
    private TextBox _endpoint = null!, _model = null!, _keyVariable = null!, _roots = null!, _host = null!;
    private NumericUpDown _steps = null!;

    private void BuildLayout()
    {
        FormBuilder.ApplyStandardStyle(this, "Cấu hình trợ lý AI Civil 3D", new Size(680, 560));
        _endpoint = new() { AccessibleName = "Endpoint Chat Completions", PlaceholderText = "https://.../v1/chat/completions" };
        _model = new() { AccessibleName = "Tên model" };
        _keyVariable = new() { AccessibleName = "Biến môi trường chứa API key" };
        _host = new() { AccessibleName = "Đường dẫn Assistant Host", PlaceholderText = "Để trống để dùng host đi kèm plugin" };
        _roots = new() { AccessibleName = "Thư mục tài liệu, mỗi dòng một thư mục", Multiline = true, ScrollBars = ScrollBars.Vertical };
        _steps = new() { AccessibleName = "Giới hạn bước", Minimum = 1, Maximum = 30, Value = 12 };
        var provider = new FieldGroup("1. Nhà cung cấp AI (Chat Completions tương thích OpenAI)", _tips)
            .AddRow("Endpoint đầy đủ:", _endpoint, tooltip: "Chỉ gọi khi gửi chat. Hỗ trợ HTTPS hoặc HTTP localhost.")
            .AddRow("Model:", _model).AddRow("Biến API key:", _keyVariable,
                tooltip: "Chỉ lưu tên biến môi trường. Không nhập API key vào ô này.")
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
        FormBuilder.BuildBody(this, FormBuilder.ButtonBar(save, cancel), provider.Box, library.Box, runtime.Box);
    }
}
