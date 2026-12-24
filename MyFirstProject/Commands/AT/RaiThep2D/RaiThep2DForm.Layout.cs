using MyFirstProject.Shared.UI;
using static MyFirstProject.Shared.UI.RebarFields;
using WinFormsLabel = System.Windows.Forms.Label;
using WinFormsComboBox = System.Windows.Forms.ComboBox;
using WinFormsTextBox = System.Windows.Forms.TextBox;

namespace MyFirstProject.Commands.AT.RaiThep2D;

internal sealed partial class RaiThep2DForm
{
    private readonly RebarFields _fields = new();
    private readonly WinFormsTextBox _name = new() { MaxLength = 24 }, _mark = new() { MaxLength = 24 };
    private readonly NumericUpDown _members = Integer(1), _dia = Integer(12, 1, 100),
        _count = Integer(5, 2, 5000), _step = Integer(150), _extra = Integer(0, 0);
    private readonly WinFormsComboBox _mode = new() { DropDownStyle = ComboBoxStyle.DropDownList };
    private readonly WinFormsLabel _sourceLabel = FormBuilder.Label("");

    private void BuildLayout()
    {
        FormBuilder.ApplyStandardStyle(this, "Rải thép 2D theo thanh mẫu", new Size(505, 445));
        Size = new Size(570, 675);
        var tips = FormBuilder.CreateToolTip(this);
        FormBuilder.BuildBody(this, Buttons(this, "Chọn hai tim biên", Insert),
            BuildSourceGroup(tips).Box, BuildDistributionGroup(tips).Box, _fields.BuildGroup(tips).Box);
    }

    private FieldGroup BuildSourceGroup(ToolTip tips)
    {
        var pick = FormBuilder.ActionButton("Chọn thanh mẫu", minWidth: 150);
        pick.Click += (_, _) => Try(this, Pick);
        return new FieldGroup("1. Thanh đại diện", tips)
            .AddRow("Đường tim:", _sourceLabel, pick, "Line hoặc Polyline 2D. Giữ nguyên đường nguồn, đo cả đoạn cong.")
            .AddRow("Ký hiệu cấu kiện:", _name).AddRow("Số hiệu thanh:", _mark)
            .AddRow("Số cấu kiện:", _members).AddRow("Đường kính (mm):", _dia)
            .AddRow("Cộng dài (mm/thanh):", _extra, tooltip: "Chỉ nhập phần móc, neo, nối còn thiếu trên đường tim.");
    }

    private FieldGroup BuildDistributionGroup(ToolTip tips)
    {
        _mode.Items.AddRange(["Theo bước tối đa", "Theo số thanh"]);
        return new FieldGroup("2. Rải đều trên đoạn thẳng", tips)
            .AddRow("Cách rải:", _mode).AddRow("Bước tối đa (mm):", _step).AddRow("Số thanh/CK:", _count)
            .AddFullRow(FormBuilder.Label("Hai điểm chọn đã là tim thanh, không trừ thêm bảo vệ."));
    }
}
