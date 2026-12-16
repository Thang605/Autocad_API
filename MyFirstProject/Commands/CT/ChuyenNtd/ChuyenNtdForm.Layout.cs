using MyFirstProject.Shared.UI;
using WinFormsButton = System.Windows.Forms.Button;
using WinFormsTextBox = System.Windows.Forms.TextBox;

namespace MyFirstProject.Commands.CT.ChuyenNtd;

internal sealed partial class ChuyenNtdForm
{
    private readonly WinFormsTextBox _input = new() { ReadOnly = true };
    private readonly WinFormsTextBox _template = new() { ReadOnly = true };
    private readonly WinFormsTextBox _output = new() { ReadOnly = true };
    private readonly WinFormsTextBox _route = new() { MaxLength = 64 };
    private readonly WinFormsTextBox _east = new();
    private readonly WinFormsTextBox _north = new();
    private readonly WinFormsTextBox _azimuth = new();
    private readonly CheckBox _local = FormBuilder.CheckBox("Hệ cục bộ: đầu (0, 0), hướng Đông • không dùng để định vị thực địa");
    private readonly CheckBox _split = FormBuilder.CheckBox("Cho phép tách 2 mm tại bậc đứng trùng lý trình có điểm liền kề xác nhận");
    private readonly WinFormsButton _pick = FormBuilder.ActionButton("Chọn 2 điểm…");
    private readonly WinFormsButton _run = FormBuilder.ActionButton("Tạo DWG mới", ButtonKind.Primary);
    private readonly WinFormsButton _cancel = FormBuilder.ActionButton("Hủy");
    private readonly WinFormsTextBox _status = new() { Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical,
        AccessibleName = "Kết quả và tiến độ chuyển đổi", Text = "Chọn NTD 3.5 và khai báo vị trí đầu tuyến. Không sửa mẫu hoặc bản vẽ đang mở." };
    private GroupBox[] _inputs = [];

    private void BuildLayout()
    {
        FormBuilder.ApplyStandardStyle(this, "NTD → Civil 3D  |  Địa hình khảo sát", new Size(680, 460));
        Size = new Size(820, 675);
        var tip = FormBuilder.CreateToolTip(this);
        _inputs = [BuildFilesGroup(tip), BuildOriginGroup(tip)];
        _run.Click += ConvertClick;
        _cancel.Click += (_, _) => { if (_running != null) _running.Cancel(); else DialogResult = DialogResult.Cancel; };
        AcceptButton = _run;
        CancelButton = _cancel;
        _cancel.DialogResult = DialogResult.None;
        FormBuilder.BuildBody(this, FormBuilder.ButtonBar(_run, _cancel), _inputs[0], _inputs[1],
            new FieldGroup("3. Kiểm tra và chuyển đổi", tip).AddFullRow(_status, 86).Box);
    }

    private GroupBox BuildFilesGroup(ToolTip tip)
    {
        var input = FormBuilder.ActionButton("Chọn NTD…");
        var template = FormBuilder.ActionButton("Chọn mẫu…");
        var output = FormBuilder.ActionButton("Lưu tại…");
        input.Click += (_, _) => ChooseInput();
        template.Click += (_, _) => ChooseTemplate();
        output.Click += (_, _) => ChooseOutput();
        return new FieldGroup("1. Tệp và tên tuyến", tip)
            .AddRow("Số liệu:", _input, input, "TDN Version 3.5 • lý trình và cao độ tuyệt đối, đơn vị mét")
            .AddRow("Tên tuyến:", _route, null, "Tên Alignment và các đối tượng khảo sát")
            .AddRow("DWG mẫu:", _template, template, "Mẫu giao thông 1:1000 có đầy đủ style khảo sát. Chỉ sử dụng bản sao.")
            .AddRow("DWG mới:", _output, output, "Chỉ tạo tệp mới sau khi kiểm tra lại bằng Civil 3D")
            .AddFullRow(_split, "Mặc định dừng nếu hai cao độ khác nhau tại cùng lý trình. Kiểm tra thông báo trước khi duyệt.").Box;
    }

    private GroupBox BuildOriginGroup(ToolTip tip)
    {
        _local.CheckedChanged += (_, _) => UpdateOrigin();
        _pick.Click += Pick;
        return new FieldGroup("2. Định vị tim tuyến • tọa độ WCS, mét", tip)
            .AddFullRow(_local)
            .AddRow("Đông (X CAD):", _east, _pick, "Chọn điểm đầu và một điểm theo hướng đoạn thẳng đầu tiên")
            .AddRow("Bắc (Y CAD):", _north)
            .AddRow("Phương vị (°):", _azimuth, null, "Từ Bắc theo chiều kim đồng hồ: Bắc 0°, Đông 90°, Nam 180°, Tây 270°").Box;
    }
}
