using System.Drawing;
using System.Windows.Forms;

using MyFirstProject.Shared.UI;

using FlowDirection = System.Windows.Forms.FlowDirection;
using WinFormsButton = System.Windows.Forms.Button;
using WinFormsComboBox = System.Windows.Forms.ComboBox;
using WinFormsLabel = System.Windows.Forms.Label;

namespace MyFirstProject.Commands.CTT.TaoKhoiDaoDap
{
    /// <summary>Form lệnh CTT_Tao_Khoi_Dao_Dap_3D_Solid - phần BỐ CỤC giao diện.</summary>
    public partial class TaoKhoiDaoDapForm
    {
        private WinFormsComboBox cboBaseSurface = null!;
        private WinFormsButton btnPickBase = null!;
        private WinFormsComboBox cboCompSurface = null!;
        private WinFormsButton btnPickComp = null!;
        private WinFormsButton btnSwapSurfaces = null!;

        private WinFormsLabel lblBoundarySummary = null!;
        private WinFormsButton btnPickBoundary = null!;
        private WinFormsButton btnClearBoundary = null!;

        private CheckBox chkCreateCut = null!;
        private WinFormsComboBox cboCutLayer = null!;
        private CheckBox chkCreateFill = null!;
        private WinFormsComboBox cboFillLayer = null!;
        private WinFormsComboBox cboMergeMode = null!;
        private NumericUpDown nudMinHeight = null!;
        private NumericUpDown nudMinVolume = null!;
        private NumericUpDown nudMaxTrisPerChunk = null!;
        private NumericUpDown nudMaxMergedTris = null!;
        private NumericUpDown nudMaxMergeSeconds = null!;
        private CheckBox chkEnsureLayerColor = null!;
        private CheckBox chkClearExistingSolids = null!;
        private CheckBox chkInsertSummaryTable = null!;
        private CheckBox chkZoomAfterRun = null!;

        private WinFormsLabel lblPreviewResult = null!;
        private WinFormsButton btnPreview = null!;

        private WinFormsButton btnExecute = null!;
        private WinFormsButton btnCancel = null!;

        private void BuildLayout()
        {
            FormBuilder.ApplyStandardStyle(this, "Tạo khối đào đắp 3D Solid giữa 2 mặt phẳng", new Size(710, 720));
            Size = new Size(760, 800);
            ToolTip toolTip = FormBuilder.CreateToolTip(this);

            FieldGroup grpSurfaces = BuildSurfacesGroup(toolTip);
            FieldGroup grpBoundary = BuildBoundaryGroup(toolTip);
            FieldGroup grpOptions = BuildOptionsGroup(toolTip);
            FieldGroup grpPreview = BuildPreviewGroup(toolTip);

            btnExecute = FormBuilder.ActionButton("Tạo khối 3D Solid", ButtonKind.Primary, 175);
            btnExecute.Click += BtnExecute_Click;
            btnCancel = FormBuilder.ActionButton("Hủy", ButtonKind.Normal, 110);
            btnCancel.DialogResult = DialogResult.Cancel;
            AcceptButton = btnExecute;
            CancelButton = btnCancel;

            FormBuilder.BuildBody(
                this,
                FormBuilder.ButtonBar(btnExecute, btnCancel),
                grpSurfaces.Box,
                grpBoundary.Box,
                grpOptions.Box,
                grpPreview.Box);
        }

        private FieldGroup BuildSurfacesGroup(ToolTip toolTip)
        {
            cboBaseSurface = DrawingComboBoxes.CreateDropDown(320);
            cboBaseSurface.AccessibleName = "Mặt gốc / Tự nhiên (Base Surface)";
            btnPickBase = FormBuilder.ActionButton("Chọn trên CAD...", ButtonKind.Normal, 160);
            btnPickBase.Click += (s, e) => PickSurfaceOnCanvas(cboBaseSurface, "\nChọn mặt phẳng Gốc / Tự nhiên (Base Surface): ");

            cboCompSurface = DrawingComboBoxes.CreateDropDown(320);
            cboCompSurface.AccessibleName = "Mặt so sánh / Thiết kế (Comparison Surface)";
            btnPickComp = FormBuilder.ActionButton("Chọn trên CAD...", ButtonKind.Normal, 160);
            btnPickComp.Click += (s, e) => PickSurfaceOnCanvas(cboCompSurface, "\nChọn mặt phẳng So sánh / Thiết kế (Comparison Surface): ");

            WinFormsLabel lblConvention = FormBuilder.Label(
                "Quy ước: Đắp = Mặt so sánh cao hơn Mặt gốc; Đào = Mặt gốc cao hơn Mặt so sánh.");
            lblConvention.ForeColor = Color.FromArgb(64, 64, 64);

            btnSwapSurfaces = FormBuilder.ActionButton("Đảo 2 mặt phẳng", ButtonKind.Normal, 160);
            btnSwapSurfaces.Click += BtnSwapSurfaces_Click;

            return new FieldGroup("1. Hai bề mặt tính toán (TIN / Grid Surface)", toolTip)
                .AddRow("Mặt gốc (Tự nhiên):", cboBaseSurface, btnPickBase, "Bề mặt gốc (Base Surface, ví dụ EG / Tự nhiên)")
                .AddRow("Mặt so sánh (Thiết kế):", cboCompSurface, btnPickComp, "Bề mặt so sánh (Comparison Surface, ví dụ TK / Thiết kế)")
                .AddRow("Quy ước:", lblConvention, btnSwapSurfaces, "Đảo nhanh vai trò giữa 2 mặt phẳng");
        }

        private FieldGroup BuildBoundaryGroup(ToolTip toolTip)
        {
            lblBoundarySummary = FormBuilder.Label("Toàn bộ vùng chồng lấn của 2 mặt phẳng (chưa chọn đường bao)");
            btnPickBoundary = FormBuilder.ActionButton("Chọn Polyline bao...", ButtonKind.Normal, 165);
            btnPickBoundary.Click += BtnPickBoundary_Click;

            btnClearBoundary = FormBuilder.ActionButton("Xóa ranh giới", ButtonKind.Normal, 125);
            btnClearBoundary.Click += BtnClearBoundary_Click;

            var btnBar = new FlowLayoutPanel
            {
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                FlowDirection = FlowDirection.LeftToRight,
                WrapContents = false,
                Margin = new Padding(0)
            };
            btnBar.Controls.AddRange(new Control[] { btnPickBoundary, btnClearBoundary });

            return new FieldGroup("2. Phạm vi giới hạn mặt bằng (Tùy chọn)", toolTip)
                .AddRow("Đường bao kín:", lblBoundarySummary, btnBar, "Chọn các Polyline/Circle/Ellipse kín để cắt giới hạn khối đào đắp");
        }

        private FieldGroup BuildOptionsGroup(ToolTip toolTip)
        {
            chkCreateCut = FormBuilder.CheckBox("Tạo khối Đào", true);
            chkCreateCut.CheckedChanged += (s, e) => UpdateLayerControlsState();
            cboCutLayer = CreateEditableLayerComboBox();
            cboCutLayer.AccessibleName = "Layer khối 3D Solid Đào";

            chkCreateFill = FormBuilder.CheckBox("Tạo khối Đắp", true);
            chkCreateFill.CheckedChanged += (s, e) => UpdateLayerControlsState();
            cboFillLayer = CreateEditableLayerComboBox();
            cboFillLayer.AccessibleName = "Layer khối 3D Solid Đắp";

            cboMergeMode = DrawingComboBoxes.CreateDropDown(320);
            cboMergeMode.Items.AddRange(new object[]
            {
                "Ghép các khối cùng loại liền nhau thành 1 khối (Khuyến nghị)",
                "Gộp toàn bộ Đào thành 1 Solid & toàn bộ Đắp thành 1 Solid (kể cả túi rời)",
                "Giữ theo từng mảnh lớn (Không Boolean Union)"
            });
            cboMergeMode.SelectedIndex = 0;
            cboMergeMode.SelectedIndexChanged += (s, e) => UpdateMergeControlsState();

            nudMinHeight = FormBuilder.Number(0.000m, 10.000m, 0.001m, 3, 0.001m);
            nudMinHeight.AccessibleName = "Chiều dày tối thiểu lọc nhiễu (m)";

            nudMinVolume = FormBuilder.Number(0.000m, 10000.000m, 0.010m, 3, 0.010m);
            nudMinVolume.AccessibleName = "Thể tích vùng tối thiểu lọc nhiễu (m³)";

            nudMaxTrisPerChunk = FormBuilder.Number(100m, 5000m, 1500m, 0, 250m);
            nudMaxTrisPerChunk.AccessibleName = "Số tam giác tối đa mỗi mảnh Solid";

            nudMaxMergedTris = FormBuilder.Number(500m, 200000m, 25000m, 0, 1000m);
            nudMaxMergedTris.AccessibleName = "Số tam giác tối đa mỗi khối sau khi ghép";

            nudMaxMergeSeconds = FormBuilder.Number(5m, 600m, 45m, 0, 10m);
            nudMaxMergeSeconds.AccessibleName = "Giới hạn thời gian ghép tối đa (giây)";

            chkEnsureLayerColor = FormBuilder.CheckBox(
                "Tự tạo Layer nếu chưa có & đặt màu chuẩn (Đào: Đỏ [1], Đắp: Xanh lá [3])", true);
            chkClearExistingSolids = FormBuilder.CheckBox(
                "Xóa các khối 3D Solid cũ trên Layer đích trước khi tạo mới", false);
            chkInsertSummaryTable = FormBuilder.CheckBox(
                "Chèn bảng thống kê khối lượng Đào / Đắp ra bản vẽ", false);
            chkZoomAfterRun = FormBuilder.CheckBox(
                "Chọn và Zoom tới các khối 3D Solid sau khi tạo", true);

            return new FieldGroup("3. Cấu hình khối 3D Solid & Layer", toolTip)
                .AddRow("Layer khối Đào (Cut):", cboCutLayer, chkCreateCut, "Layer chứa khối 3D Solid Đào (có thể chọn hoặc nhập tên mới)")
                .AddRow("Layer khối Đắp (Fill):", cboFillLayer, chkCreateFill, "Layer chứa khối 3D Solid Đắp (có thể chọn hoặc nhập tên mới)")
                .AddRow("Chế độ ghép Solid:", cboMergeMode, null, "Ghép các mảnh chạm nhau thành khối liền mạch, gộp tất cả, hoặc giữ nguyên mảnh lớn")
                .AddRow("Chiều dày tối thiểu (m):", nudMinHeight, null, "Bỏ qua vùng có độ chênh cao cực đại nhỏ hơn ngưỡng này")
                .AddRow("Thể tích vùng tối thiểu (m³):", nudMinVolume, null, "Loại bỏ các hạt nhiễu li ti ở đường giao 0 có thể tích nhỏ hơn ngưỡng này")
                .AddRow("Tam giác tối đa / mảnh:", nudMaxTrisPerChunk, null, "Kích thước mỗi mảnh khi chuyển từ lưới sang 3D Solid (mặc định 1500)")
                .AddRow("Tam giác tối đa / khối sau ghép:", nudMaxMergedTris, null, "Giới hạn kích thước khối khi ghép chạm (mặc định 25000, có tự bảo vệ tốc độ O(F²))")
                .AddRow("Giới hạn thời gian ghép (giây):", nudMaxMergeSeconds, null, "Tự dừng ghép thêm khi quá thời gian này (mặc định 45s), giữ nguyên đủ 100% khối đã tạo")
                .AddFullRow(chkEnsureLayerColor)
                .AddFullRow(chkClearExistingSolids)
                .AddFullRow(chkInsertSummaryTable)
                .AddFullRow(chkZoomAfterRun);
        }

        private FieldGroup BuildPreviewGroup(ToolTip toolTip)
        {
            lblPreviewResult = FormBuilder.Label(
                "Nhấn 'Tính thử khối lượng' để kiểm tra nhanh diện tích và khối lượng Đào/Đắp trước khi dựng 3D Solid.");
            btnPreview = FormBuilder.ActionButton("Tính thử khối lượng", ButtonKind.Normal, 175);
            btnPreview.Click += BtnPreview_Click;

            return new FieldGroup("4. Xem trước khối lượng đào đắp", toolTip)
                .AddRow("Kết quả ước tính:", lblPreviewResult, btnPreview, "Tính toán hình học chính xác trên lưới tam giác (không chỉnh sửa bản vẽ)");
        }

        private static WinFormsComboBox CreateEditableLayerComboBox()
        {
            return new WinFormsComboBox
            {
                DropDownStyle = ComboBoxStyle.DropDown,
                AutoCompleteMode = AutoCompleteMode.SuggestAppend,
                AutoCompleteSource = AutoCompleteSource.ListItems,
                Width = 280,
                MaxDropDownItems = 20,
                IntegralHeight = false,
                Anchor = AnchorStyles.Left | AnchorStyles.Right
            };
        }
    }
}
