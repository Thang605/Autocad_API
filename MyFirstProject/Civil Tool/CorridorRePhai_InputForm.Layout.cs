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
            FormBuilder.SetAccessible(numNumberOfAlignments, "Số lượng đường rẽ phải");

            var grpBasicSettings = new FieldGroup("1. Cấu hình cơ bản", _toolTip)
                .AddFullRow(lblTitle)
                .AddRow("Corridor chính:", cmbCorridor, btnPickCorridor, "Chọn Corridor chính để thêm Baseline rẽ phải")
                .AddRow("Target Alignment 1 (Trái):", cmbTargetAlignment1, btnPickAlignment1, "Chọn tuyến mục tiêu thứ nhất")
                .AddRow("Target Alignment 2 (Phải):", cmbTargetAlignment2, btnPickAlignment2, "Chọn tuyến mục tiêu thứ hai (khác tuyến 1)")
                .AddRow("Assembly:", cmbAssembly, btnPickAssembly, "Chọn mặt cắt ngang áp dụng cho nhánh rẽ phải")
                .AddRow("Số lượng đường rẽ phải:", numNumberOfAlignments, tooltip: "Số lượng cặp Alignment - Polyline rẽ phải sẽ chọn sau khi nhấn Thực hiện");

            // Nhóm 2: Hướng dẫn
            var lblInfo = FormBuilder.Label(
                "Nhấn nút 'Chọn trên CAD...' để chọn trực tiếp đối tượng trên bản vẽ.\n" +
                "Sau khi nhấn Thực hiện, bạn sẽ chọn từng cặp Alignment - Polyline và ghi nhớ các giá trị cho lần chạy sau.");
            lblInfo.Font = StandardFonts.Small;
            lblInfo.ForeColor = Color.DarkGreen;

            var grpGuide = new FieldGroup("2. Hướng dẫn", _toolTip)
                .AddFullRow(lblInfo);

            // Thanh nút đáy
            btnOK = FormBuilder.ActionButton("Thực hiện", ButtonKind.Primary, 130);
            btnOK.Click += BtnOK_Click;
            FormBuilder.SetAccessible(btnOK, "Xác nhận và tiếp tục chọn cặp Alignment - Polyline");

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
