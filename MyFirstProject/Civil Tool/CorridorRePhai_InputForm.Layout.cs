using System.Drawing;
using System.Windows.Forms;
using MyFirstProject.Shared.UI;

namespace MyFirstProject.Civil_Tool
{
    public partial class CorridorRePhai_InputForm
    {
        private void InitializeComponent()
        {
            FormBuilder.ApplyStandardStyle(
                this,
                "Tạo Corridor Rẽ Phải - Đường Đô Thị",
                new Size(660, 500));

            _toolTip = FormBuilder.CreateToolTip(this);

            lblTitle = FormBuilder.Label("THIẾT LẬP THÔNG SỐ TẠO CORRIDOR RẼ PHẢI", bold: true);
            lblTitle.Font = StandardFonts.Title;
            lblTitle.ForeColor = Color.DarkBlue;

            // Nhóm 1: Cấu hình đối tượng
            cmbCorridor = DrawingComboBoxes.CreateDropDown(290);
            FormBuilder.SetAccessible(cmbCorridor, "Corridor chính");

            btnPickCorridor = FormBuilder.ActionButton("Chọn trên CAD...", ButtonKind.Normal, 145);
            btnPickCorridor.Click += BtnPickCorridor_Click;
            FormBuilder.SetAccessible(btnPickCorridor, "Chọn Corridor chính trên bản vẽ");

            cmbTargetAlignment1 = DrawingComboBoxes.CreateDropDown(290);
            FormBuilder.SetAccessible(cmbTargetAlignment1, "Target Alignment 1 (Trái)");

            btnPickAlignment1 = FormBuilder.ActionButton("Chọn trên CAD...", ButtonKind.Normal, 145);
            btnPickAlignment1.Click += BtnPickAlignment1_Click;
            FormBuilder.SetAccessible(btnPickAlignment1, "Chọn Target Alignment 1 trên bản vẽ");

            cmbTargetAlignment2 = DrawingComboBoxes.CreateDropDown(290);
            FormBuilder.SetAccessible(cmbTargetAlignment2, "Target Alignment 2 (Phải)");

            btnPickAlignment2 = FormBuilder.ActionButton("Chọn trên CAD...", ButtonKind.Normal, 145);
            btnPickAlignment2.Click += BtnPickAlignment2_Click;
            FormBuilder.SetAccessible(btnPickAlignment2, "Chọn Target Alignment 2 trên bản vẽ");

            cmbAssembly = DrawingComboBoxes.CreateDropDown(290);
            FormBuilder.SetAccessible(cmbAssembly, "Assembly");

            btnPickAssembly = FormBuilder.ActionButton("Chọn trên CAD...", ButtonKind.Normal, 145);
            btnPickAssembly.Click += BtnPickAssembly_Click;
            FormBuilder.SetAccessible(btnPickAssembly, "Chọn Assembly trên bản vẽ");

            numNumberOfAlignments = FormBuilder.Number(1m, 50m, _lastNumberOfAlignments > 0 ? _lastNumberOfAlignments : 1m, decimalPlaces: 0, increment: 1m);
            FormBuilder.SetAccessible(numNumberOfAlignments, "Số Alignment rẽ phải");

            var grpBasicSettings = new FieldGroup("1. Cấu hình cơ bản", _toolTip)
                .AddFullRow(lblTitle)
                .AddRow("Corridor chính:", cmbCorridor, btnPickCorridor, "Chọn Corridor chính để thêm Baseline rẽ phải")
                .AddRow("Target Alignment 1 (Trái):", cmbTargetAlignment1, btnPickAlignment1, "Chỉ cần khi tạo mới Region. Chọn tuyến mục tiêu thứ nhất.")
                .AddRow("Target Alignment 2 (Phải):", cmbTargetAlignment2, btnPickAlignment2, "Chỉ cần khi tạo mới Region. Chọn tuyến mục tiêu thứ hai (khác tuyến 1).")
                .AddRow("Assembly:", cmbAssembly, btnPickAssembly, "Chọn mặt cắt ngang áp dụng cho nhánh rẽ phải")
                .AddRow("Số Alignment rẽ phải:", numNumberOfAlignments, tooltip: "Mỗi Alignment có thể có nhiều Region, mỗi Region chọn một Polyline riêng.");

            // Nhóm 2: Hướng dẫn
            var lblInfo = FormBuilder.Label(
                "Chọn mỗi Alignment một lần. Chọn riêng Polyline cho từng Region đúng Assembly.\n" +
                "Region mới lấy từ đầu đến cuối cung tròn đầu tiên. Enter bỏ qua Region cũ. Esc hủy.");
            lblInfo.Font = StandardFonts.Small;
            lblInfo.ForeColor = Color.DarkGreen;

            var grpGuide = new FieldGroup("2. Hướng dẫn", _toolTip)
                .AddFullRow(lblInfo);

            // Thanh nút đáy
            btnOK = FormBuilder.ActionButton("Thực hiện", ButtonKind.Primary, 130);
            btnOK.Click += BtnOK_Click;
            FormBuilder.SetAccessible(btnOK, "Xác nhận và tiếp tục chọn Polyline cho từng Region");

            btnCancel = FormBuilder.ActionButton("Hủy", ButtonKind.Normal, 110);
            btnCancel.DialogResult = DialogResult.Cancel;
            btnCancel.Click += BtnCancel_Click;
            FormBuilder.SetAccessible(btnCancel, "Hủy tạo Corridor rẽ phải");

            var buttonBar = FormBuilder.ButtonBar(btnOK, btnCancel);
            FormBuilder.BuildBody(this, buttonBar, grpBasicSettings.Box, grpGuide.Box);

            AcceptButton = btnOK;
            CancelButton = btnCancel;
            FormClosing += (s, e) => SaveCurrentSettings();
        }
    }
}
