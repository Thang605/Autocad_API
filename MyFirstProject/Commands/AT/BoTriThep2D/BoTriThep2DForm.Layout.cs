using MyFirstProject.Shared.UI;
using static MyFirstProject.Shared.UI.RebarFields;
using WinFormsLabel = System.Windows.Forms.Label;
using WinFormsTextBox = System.Windows.Forms.TextBox;

namespace MyFirstProject.Commands.AT.BoTriThep2D;

internal sealed partial class BoTriThep2DForm
{
    private readonly RebarFields _fields = new();
    private readonly WinFormsTextBox _name = new() { MaxLength = 24 };
    private readonly NumericUpDown _members = Integer(1), _width = Integer(300), _height = Integer(500),
        _length = Integer(6000, 1, 1000000), _cover = Integer(25, 1, 10000),
        _topCount = Integer(2, 2, 5000), _topDia = Integer(16, 1, 100),
        _bottomCount = Integer(3, 2, 5000), _bottomDia = Integer(20, 1, 100),
        _tieDia = Integer(8, 1, 100), _step = Integer(150), _tieExtra = Integer(0, 0),
        _topExtra = Integer(0, 0), _bottomExtra = Integer(0, 0);
    private readonly CheckBox _auto = FormBuilder.CheckBox("Đặt mặt dọc bên phải mặt ngang", true);
    private readonly WinFormsLabel _summary = FormBuilder.Label("", true);

    private void BuildLayout()
    {
        FormBuilder.ApplyStandardStyle(this, "Bố trí thép 2D — Tiết diện chữ nhật", new Size(540, 480));
        Size = new Size(625, 810);
        var tips = FormBuilder.CreateToolTip(this);
        FormBuilder.BuildBody(this, Buttons(this, "Chọn điểm và vẽ", Insert),
            BuildMemberGroup(tips).Box, BuildBarsGroup(tips).Box, BuildTiesGroup(tips).Box,
            _fields.BuildGroup(tips).AddFullRow(_auto).AddFullRow(_summary).Box);
    }

    private FieldGroup BuildMemberGroup(ToolTip tips) => new FieldGroup("1. Cấu kiện (mm)", tips)
        .AddRow("Ký hiệu:", _name, tooltip: "Ví dụ D1. Dùng cùng ký hiệu cho các cấu kiện cùng loại.")
        .AddRow("Số cấu kiện giống nhau:", _members, tooltip: "Chỉ vẽ một bộ, nhân số lượng khi thống kê.")
        .AddRow("Rộng B / cao H:", _width, _height, "Bên trái: bề rộng. Bên phải: chiều cao.")
        .AddRow("Dài L:", _length).AddRow("Bảo vệ đến mép ngoài đai:", _cover, tooltip: "Cũng áp dụng tại hai đầu.");

    private FieldGroup BuildBarsGroup(ToolTip tips) => new FieldGroup("2. Thép chủ — số thanh / Ø (mm)", tips)
        .AddRow("01  Lớp trên:", _topCount, _topDia, "Số thanh bên trái, đường kính bên phải.")
        .AddRow("02  Lớp dưới:", _bottomCount, _bottomDia, "Số thanh bên trái, đường kính bên phải.")
        .AddRow("Cộng dài trên / dưới (mm):", _topExtra, _bottomExtra, "Tổng neo, nối mỗi thanh theo thiết kế. Chỉ cộng vào thống kê.");

    private FieldGroup BuildTiesGroup(ToolTip tips) => new FieldGroup("3. Đai chữ nhật — tính theo tim (mm)", tips)
        .AddRow("03  Ø đai / bước tối đa:", _tieDia, _step, "Chia đều, tính đủ đai đầu và cuối.")
        .AddRow("Cộng móc cho một đai:", _tieExtra, tooltip: "Tổng hai móc theo thiết kế. Không tự tính bù uốn.")
        .AddFullRow(FormBuilder.Label("Phần cộng thêm chỉ tính khối lượng, không vẽ móc hoặc nối."));
}
