using System.Drawing;
using System.Windows.Forms;

using MyFirstProject.Shared.UI;

using FlowDirection = System.Windows.Forms.FlowDirection;
using WinFormsButton = System.Windows.Forms.Button;
using WinFormsComboBox = System.Windows.Forms.ComboBox;
using WinFormsLabel = System.Windows.Forms.Label;

namespace MyFirstProject.Commands.AT.Gop3DSolid
{
    /// <summary>
    /// Form lệnh AT_Gop_3D_Solid - phần BỐ CỤC giao diện.
    /// </summary>
    public partial class Gop3DSolidForm
    {
        private WinFormsComboBox cboSourceScope = null!;
        private WinFormsButton btnPickSource = null!;
        private WinFormsComboBox cboFilterLayer = null!;
        private CheckBox chkIncludeBodies = null!;
        private CheckBox chkSkipHiddenLayers = null!;
        private WinFormsLabel lblSourceSummary = null!;
        private WinFormsButton btnRefreshPreview = null!;

        private WinFormsComboBox cboGroupingMode = null!;
        private CheckBox chkShiftToLocalOrigin = null!;
        private NumericUpDown nudTouchTolerance = null!;
        private NumericUpDown nudMaxMergeSeconds = null!;

        private WinFormsComboBox cboTargetLayerMode = null!;
        private WinFormsComboBox cboTargetLayer = null!;
        private WinFormsComboBox cboTargetColorMode = null!;
        private CheckBox chkDeleteOriginals = null!;
        private CheckBox chkUnlockLockedLayers = null!;
        private CheckBox chkCopyPropertySets = null!;
        private CheckBox chkSelectAfterRun = null!;
        private CheckBox chkZoomAfterRun = null!;

        private WinFormsButton btnExecute = null!;
        private WinFormsButton btnCancel = null!;

        private void BuildLayout()
        {
            FormBuilder.ApplyStandardStyle(this, "Gộp nhiều 3D Solid thành 1 khối (AT_Gop_3D_Solid)", new Size(680, 680));
            Size = new Size(720, 740);
            ToolTip toolTip = FormBuilder.CreateToolTip(this);

            FieldGroup grpSource = BuildSourceGroup(toolTip);
            FieldGroup grpMerge = BuildMergeGroup(toolTip);
            FieldGroup grpOutput = BuildOutputGroup(toolTip);

            btnExecute = FormBuilder.ActionButton("Gộp 3D Solid", ButtonKind.Primary, 160);
            btnExecute.Click += BtnExecute_Click;
            btnCancel = FormBuilder.ActionButton("Hủy", ButtonKind.Normal, 110);
            btnCancel.DialogResult = DialogResult.Cancel;
            AcceptButton = btnExecute;
            CancelButton = btnCancel;

            FormBuilder.BuildBody(
                this,
                FormBuilder.ButtonBar(btnExecute, btnCancel),
                grpSource.Box,
                grpMerge.Box,
                grpOutput.Box);
        }

        private FieldGroup BuildSourceGroup(ToolTip toolTip)
        {
            cboSourceScope = DrawingComboBoxes.CreateDropDown(320);
            cboSourceScope.AccessibleName = "Phạm vi đối tượng nguồn";
            cboSourceScope.Items.AddRange(new object[]
            {
                "Toàn bộ 3D Solid / Body trong ModelSpace",
                "Chỉ các đối tượng đã chọn trên bản vẽ",
                "Lọc theo 1 Layer cụ thể trong ModelSpace"
            });
            cboSourceScope.SelectedIndex = 0;
            cboSourceScope.SelectedIndexChanged += OnSourceOptionChanged;

            btnPickSource = FormBuilder.ActionButton("Chọn trên CAD...", ButtonKind.Normal, 165);
            btnPickSource.Click += BtnPickSource_Click;

            cboFilterLayer = DrawingComboBoxes.CreateDropDown(320);
            cboFilterLayer.AccessibleName = "Layer nguồn cần lọc";
            cboFilterLayer.SelectedIndexChanged += OnSourceOptionChanged;

            chkIncludeBodies = FormBuilder.CheckBox("Bao gồm cả AcDbBody (tự chuyển sang 3D Solid trước khi gộp)", true);
            chkIncludeBodies.CheckedChanged += OnSourceOptionChanged;

            chkSkipHiddenLayers = FormBuilder.CheckBox("Bỏ qua đối tượng ẩn hoặc ở Layer đang tắt / đóng băng", true);
            chkSkipHiddenLayers.CheckedChanged += OnSourceOptionChanged;

            lblSourceSummary = FormBuilder.Label("Đang quét đối tượng trên bản vẽ...");
            btnRefreshPreview = FormBuilder.ActionButton("Quét lại", ButtonKind.Normal, 120);
            btnRefreshPreview.Click += (s, e) => RefreshPreview();

            return new FieldGroup("1. Đối tượng nguồn", toolTip)
                .AddRow("Phạm vi quét:", cboSourceScope, btnPickSource, "Chọn phạm vi lấy các khối 3D Solid / Body đầu vào")
                .AddRow("Layer nguồn:", cboFilterLayer, null, "Chỉ lọc các đối tượng thuộc Layer này khi chọn phạm vi 'Lọc theo 1 Layer'")
                .AddFullRow(chkIncludeBodies, "Tự động chuyển đổi đối tượng Body sang 3D Solid rồi gộp chung")
                .AddFullRow(chkSkipHiddenLayers, "Áp dụng khi quét tự động toàn bộ ModelSpace hoặc theo Layer")
                .AddRow("Thống kê nhanh:", lblSourceSummary, btnRefreshPreview, "Số lượng khối tìm thấy và tổng thể tích ước tính");
        }

        private FieldGroup BuildMergeGroup(ToolTip toolTip)
        {
            cboGroupingMode = DrawingComboBoxes.CreateDropDown(360);
            cboGroupingMode.AccessibleName = "Chế độ gộp 3D Solid";
            cboGroupingMode.Items.AddRange(new object[]
            {
                "Gộp TẤT CẢ thành 1 khối 3D Solid duy nhất (Khuyến nghị)",
                "Gộp thành 1 khối theo từng Layer (VD: 1 Đào, 1 Đắp)",
                "Chỉ ghép các khối chạm nhau thành từng khối liền mạch"
            });
            cboGroupingMode.SelectedIndex = 0;

            chkShiftToLocalOrigin = FormBuilder.CheckBox(
                "Tự động dịch tọa độ lớn (VN-2000) về gần gốc (0,0,0) khi Boolean để chống lỗi ACIS",
                true);

            nudTouchTolerance = FormBuilder.Number(0.000m, 5.000m, 0.010m, 3, 0.005m);
            nudTouchTolerance.AccessibleName = "Dung sai nhận diện tiếp xúc (m)";

            nudMaxMergeSeconds = FormBuilder.Number(0m, 3600m, 180m, 0, 30m);
            nudMaxMergeSeconds.AccessibleName = "Giới hạn thời gian ghép tối đa (giây)";

            return new FieldGroup("2. Chế độ gộp & Bảo vệ ACIS", toolTip)
                .AddRow("Chế độ gộp:", cboGroupingMode, null, "Chọn gộp tất cả thành 1 Solid duy nhất, gộp theo từng Layer, hoặc chỉ ghép các mảnh chạm nhau")
                .AddFullRow(chkShiftToLocalOrigin, "Tọa độ lớn (> 1 km) được dịch tạm về gốc cục bộ trước khi Boolean Union rồi hoàn trả đúng tọa độ gốc")
                .AddRow("Dung sai tiếp xúc (m):", nudTouchTolerance, null, "Khoảng hở tối đa giữa hộp bao 2 khối để ưu tiên ghép chạm trước ở Pha 1")
                .AddRow("Giới hạn thời gian (giây):", nudMaxMergeSeconds, null, "Đặt 0 = không giới hạn thời gian; nếu hết giờ sẽ dừng an toàn và bảo toàn mọi khối đã tạo");
        }

        private FieldGroup BuildOutputGroup(ToolTip toolTip)
        {
            cboTargetLayerMode = DrawingComboBoxes.CreateDropDown(320);
            cboTargetLayerMode.AccessibleName = "Chế độ Layer đầu ra";
            cboTargetLayerMode.Items.AddRange(new object[]
            {
                "Giữ theo Layer của khối chính (thể tích lớn nhất)",
                "Chỉ định 1 Layer đích chung"
            });
            cboTargetLayerMode.SelectedIndex = 0;
            cboTargetLayerMode.SelectedIndexChanged += (s, e) => UpdateControlStates();

            cboTargetLayer = new WinFormsComboBox
            {
                DropDownStyle = ComboBoxStyle.DropDown,
                AutoCompleteMode = AutoCompleteMode.SuggestAppend,
                AutoCompleteSource = AutoCompleteSource.ListItems,
                Width = 320,
                MaxDropDownItems = 20,
                IntegralHeight = false,
                Anchor = AnchorStyles.Left | AnchorStyles.Right,
                AccessibleName = "Tên Layer đích"
            };

            cboTargetColorMode = DrawingComboBoxes.CreateDropDown(320);
            cboTargetColorMode.AccessibleName = "Chế độ màu sắc đầu ra";
            cboTargetColorMode.Items.AddRange(new object[]
            {
                "Đặt màu ByLayer (Khuyến nghị)",
                "Giữ màu của khối nguồn lớn nhất"
            });
            cboTargetColorMode.SelectedIndex = 0;

            chkDeleteOriginals = FormBuilder.CheckBox("Xóa các khối 3D Solid / Body nguồn sau khi gộp thành công", true);
            chkDeleteOriginals.CheckedChanged += (s, e) => UpdateControlStates();

            chkUnlockLockedLayers = FormBuilder.CheckBox("Tạm mở khóa Layer đang Lock để gộp & xóa nguồn (tự khóa lại sau khi xong)", false);
            chkCopyPropertySets = FormBuilder.CheckBox("Sao chép BIM Property Sets từ khối chính sang khối gộp", true);
            chkSelectAfterRun = FormBuilder.CheckBox("Chọn các khối 3D Solid kết quả sau khi hoàn thành", true);
            chkZoomAfterRun = FormBuilder.CheckBox("Zoom tới vùng khối 3D Solid kết quả", false);

            var selectZoomFlow = new FlowLayoutPanel
            {
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                FlowDirection = FlowDirection.LeftToRight,
                WrapContents = true,
                Margin = new Padding(0)
            };
            selectZoomFlow.Controls.AddRange(new Control[] { chkSelectAfterRun, chkZoomAfterRun });

            return new FieldGroup("3. Đầu ra, Layer & Thuộc tính", toolTip)
                .AddRow("Layer kết quả:", cboTargetLayerMode, null, "Chọn giữ Layer khối lớn nhất hoặc đưa toàn bộ sang 1 Layer chung")
                .AddRow("Layer đích:", cboTargetLayer, null, "Chọn từ danh sách hoặc nhập tên Layer mới (hệ thống tự tạo nếu chưa có)")
                .AddRow("Màu sắc:", cboTargetColorMode, null, "Chuẩn BIM khuyến nghị đặt màu ByLayer")
                .AddFullRow(chkDeleteOriginals)
                .AddFullRow(chkUnlockLockedLayers)
                .AddFullRow(chkCopyPropertySets)
                .AddFullRow(selectZoomFlow);
        }
    }
}
