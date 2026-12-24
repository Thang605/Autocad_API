using MyFirstProject.Shared.UI;
using WinFormsLabel = System.Windows.Forms.Label;

namespace MyFirstProject.Commands.AT.ThongKeThep;

internal sealed partial class ThongKeThepForm
{
    private readonly RebarFields _fields = new();
    private readonly WinFormsLabel _summary = FormBuilder.Label(""), _quantity = FormBuilder.Label("", true);
    private readonly CheckBox _byDia = FormBuilder.CheckBox("Thêm tổng hợp theo từng đường kính", true);

    private void BuildLayout()
    {
        FormBuilder.ApplyStandardStyle(this, "Thống kê khối lượng cốt thép", new Size(570, 450));
        var tips = FormBuilder.CreateToolTip(this);
        FormBuilder.BuildBody(this, RebarFields.Buttons(this, "Chọn điểm đặt bảng", Insert),
            BuildSelectionGroup(tips).Box, _fields.BuildGroup(tips).AddFullRow(_byDia).Box);
    }

    private FieldGroup BuildSelectionGroup(ToolTip tips)
    {
        var pick = FormBuilder.ActionButton("Chọn block thép", minWidth: 155);
        pick.Click += (_, _) => RebarFields.Try(this, Pick);
        return new FieldGroup("Nguồn thống kê", tips)
            .AddRow("Đã chọn:", _summary, pick, "Quét các mặt cắt và dãy thép. Bỏ qua block không có dữ liệu.")
            .AddFullRow(_quantity)
            .AddFullRow(FormBuilder.Label("Hai hình chiếu và bản COPY cùng mã chỉ tính một lần."))
            .AddFullRow(FormBuilder.Label("Dùng số cấu kiện hoặc vẽ bộ mới để tăng khối lượng."))
            .AddFullRow(FormBuilder.Label("Đọc thông số lúc vẽ, không đo lại hình đã chỉnh thủ công."));
    }
}
