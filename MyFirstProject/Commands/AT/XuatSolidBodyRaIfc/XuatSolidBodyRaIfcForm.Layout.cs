using System.Drawing;
using System.Windows.Forms;
using MyFirstProject.Shared.UI;
using FlowDirection = System.Windows.Forms.FlowDirection;
using WinFormsButton = System.Windows.Forms.Button;
using WinFormsComboBox = System.Windows.Forms.ComboBox;
using WinFormsLabel = System.Windows.Forms.Label;
using WinFormsTextBox = System.Windows.Forms.TextBox;

namespace MyFirstProject.Commands.AT.XuatSolidBodyRaIfc
{
    /// <summary>
    /// Form lệnh AT_Xuat_Solid_Body_Ra_Ifc - phần BỐ CỤC.
    /// </summary>
    public partial class XuatSolidBodyRaIfcForm
    {
        private WinFormsComboBox cboScope = null!;
        private WinFormsLabel lblSourceSummary = null!;
        private WinFormsButton btnPickSource = null!;
        private CheckBox chkSolid3d = null!;
        private CheckBox chkBody = null!;
        private CheckBox chkOtherMeshes = null!;
        private CheckBox chkBlocks = null!;
        private CheckBox chkSkipHiddenLayers = null!;

        private WinFormsComboBox cboSchema = null!;
        private WinFormsComboBox cboIfcClass = null!;
        private WinFormsComboBox cboMeshQuality = null!;
        private WinFormsComboBox cboOutputUnit = null!;
        private WinFormsComboBox cboCoordMode = null!;
        private WinFormsComboBox cboGroupingMode = null!;

        private CheckBox chkAecPropertySets = null!;
        private CheckBox chkCadMetadataPset = null!;
        private CheckBox chkExportColors = null!;
        private WinFormsTextBox txtProjectName = null!;
        private WinFormsTextBox txtBuildingName = null!;

        private WinFormsTextBox txtOutputPath = null!;
        private WinFormsButton btnBrowseOutput = null!;
        private CheckBox chkOpenFolder = null!;

        private WinFormsButton btnExecute = null!;
        private WinFormsButton btnCancel = null!;

        private void BuildLayout()
        {
            FormBuilder.ApplyStandardStyle(this, "Xuất 3D Solid / Body ra file IFC", new Size(700, 680));
            ToolTip toolTip = FormBuilder.CreateToolTip(this);

            FieldGroup grpSource = BuildSourceGroup(toolTip);
            FieldGroup grpIfc = BuildIfcFormatGroup(toolTip);
            FieldGroup grpProps = BuildPropertyAndMetaGroup(toolTip);
            FieldGroup grpOutput = BuildOutputGroup(toolTip);

            btnExecute = FormBuilder.ActionButton("Xuất IFC", ButtonKind.Primary, 140);
            btnExecute.Click += BtnExecute_Click;
            btnCancel = FormBuilder.ActionButton("Hủy", ButtonKind.Normal, 110);
            btnCancel.DialogResult = DialogResult.Cancel;
            AcceptButton = btnExecute;
            CancelButton = btnCancel;

            FormBuilder.BuildBody(
                this,
                FormBuilder.ButtonBar(btnExecute, btnCancel),
                grpSource.Box,
                grpIfc.Box,
                grpProps.Box,
                grpOutput.Box);
        }

        private FieldGroup BuildSourceGroup(ToolTip toolTip)
        {
            cboScope = CreateDropDown(
                "Toàn bộ Solid / Body trong ModelSpace",
                "Chỉ đối tượng đã chọn trên bản vẽ");
            cboScope.SelectedIndexChanged += (s, e) => UpdateScopeState();

            lblSourceSummary = FormBuilder.Label("Đang quét bản vẽ...");
            btnPickSource = FormBuilder.ActionButton("Chọn trên bản vẽ...", ButtonKind.Normal, 165);
            btnPickSource.Click += BtnPickSource_Click;

            chkSolid3d = FormBuilder.CheckBox("3D Solid", true);
            chkBody = FormBuilder.CheckBox("Body (AcDbBody)", true);
            chkOtherMeshes = FormBuilder.CheckBox("Surface / Mesh / 3DFace", false);
            chkBlocks = FormBuilder.CheckBox("Quét trong Block", true);
            chkSkipHiddenLayers = FormBuilder.CheckBox("Bỏ qua Layer ẩn / đóng băng", true);

            var filterFlow = new FlowLayoutPanel
            {
                Dock = DockStyle.Fill,
                FlowDirection = FlowDirection.LeftToRight,
                WrapContents = true,
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                Margin = new Padding(0)
            };
            filterFlow.Controls.AddRange(new Control[]
            {
                chkSolid3d, chkBody, chkOtherMeshes, chkBlocks, chkSkipHiddenLayers
            });

            return new FieldGroup("1. Đối tượng nguồn", toolTip)
                .AddRow("Phạm vi xuất:", cboScope, btnPickSource, "Chọn xuất toàn bộ ModelSpace hoặc chỉ các đối tượng pick từ bản vẽ")
                .AddRow("Thống kê:", lblSourceSummary, null, "Số lượng đối tượng hình học 3D hiện có")
                .AddFullRow(filterFlow, "Chọn loại đối tượng hình học cần trích xuất ra IFC");
        }

        private FieldGroup BuildIfcFormatGroup(ToolTip toolTip)
        {
            cboSchema = CreateDropDown(
                "IFC4 (Khuyến nghị)",
                "IFC4X3_ADD2 (Hạ tầng / Giao thông)",
                "IFC2X3 (Tương thích phần mềm cũ)");

            cboIfcClass = new WinFormsComboBox
            {
                DropDownStyle = ComboBoxStyle.DropDownList,
                Width = 260
            };
            cboIfcClass.Items.AddRange(XuatSolidBodyRaIfcOptions.SupportedIfcClasses);
            cboIfcClass.SelectedIndex = 0;

            cboMeshQuality = CreateDropDown(
                "Thô / Nhẹ (File nhỏ)",
                "Tiêu chuẩn (Khuyến nghị)",
                "Mịn / Chi tiết",
                "Rất mịn (Mặt cong tròn)");

            cboOutputUnit = CreateDropDown(
                "Mét (m)",
                "Milimét (mm)",
                "Tự động theo đơn vị bản vẽ (INSUNITS)");

            cboCoordMode = CreateDropDown(
                "Tự động dịch tâm + MapConversion (Khuyến nghị cho VN-2000)",
                "Giữ nguyên tọa độ tuyệt đối",
                "Dịch về gốc (0,0,0) (Không ghi MapConversion)");

            cboGroupingMode = CreateDropDown(
                "1 tầng (Default Storey) + Nhóm IfcGroup theo Layer",
                "Tách tầng IfcBuildingStorey theo từng Layer");

            return new FieldGroup("2. Định dạng & Hình học IFC", toolTip)
                .AddRow("Phiên bản IFC:", cboSchema, null, "IFC4 dùng IfcTriangulatedFaceSet nhẹ và hiện đại; IFC2X3 dùng FacetedBrep cho phần mềm cũ")
                .AddRow("IFC Class mặc định:", cboIfcClass, null, "Loại thực thể BIM mặc định gán cho các khối Solid/Body")
                .AddRow("Độ mịn lưới:", cboMeshQuality, null, "Kiểm soát độ chia lưới tam giác cho các mặt cong của Solid/Body")
                .AddRow("Đơn vị xuất:", cboOutputUnit, null, "Đơn vị độ dài ghi vào file IFC")
                .AddRow("Xử lý tọa độ lớn:", cboCoordMode, null, "Tọa độ lớn (>10km) nên dịch về tâm để tránh giật hình trên BIM viewer mà vẫn giữ tọa độ thực qua IfcMapConversion")
                .AddRow("Cấu trúc tầng/Layer:", cboGroupingMode, null, "Cách tổ chức cây không gian Spatial Hierarchy theo Layer CAD");
        }

        private FieldGroup BuildPropertyAndMetaGroup(ToolTip toolTip)
        {
            chkAecPropertySets = FormBuilder.CheckBox("Xuất toàn bộ AEC Property Sets đã gắn trên đối tượng", true);
            chkCadMetadataPset = FormBuilder.CheckBox("Xuất Pset_CadMetadata (Layer, Handle, Thể tích m³, Kích thước)", true);
            chkExportColors = FormBuilder.CheckBox("Xuất màu sắc & độ trong suốt (Entity / ByLayer)", true);

            txtProjectName = new WinFormsTextBox { Width = 280 };
            txtBuildingName = new WinFormsTextBox { Width = 280, Text = "Model" };

            return new FieldGroup("3. Thuộc tính BIM & Dự án", toolTip)
                .AddFullRow(chkAecPropertySets, "Đọc các Property Set Civil 3D / AutoCAD Architecture gắn trên Solid/Body và xuất sang IfcPropertySet")
                .AddFullRow(chkCadMetadataPset, "Tạo thêm Pset_CadMetadata chứa Layer, Handle, Thể tích (m3) và kích thước bao")
                .AddFullRow(chkExportColors, "Giữ màu hiển thị và độ trong suốt của từng đối tượng hoặc Layer")
                .AddRow("Tên dự án:", txtProjectName, null, "Ghi vào thuộc tính Name của IfcProject")
                .AddRow("Tên công trình:", txtBuildingName, null, "Ghi vào thuộc tính Name của IfcBuilding");
        }

        private FieldGroup BuildOutputGroup(ToolTip toolTip)
        {
            txtOutputPath = new WinFormsTextBox { Width = 360 };
            btnBrowseOutput = FormBuilder.ActionButton("Chọn nơi lưu...", ButtonKind.Normal, 145);
            btnBrowseOutput.Click += BtnBrowseOutput_Click;
            chkOpenFolder = FormBuilder.CheckBox("Mở thư mục chứa file IFC sau khi xuất", true);

            return new FieldGroup("4. File IFC đầu ra", toolTip)
                .AddRow("Đường dẫn file:", txtOutputPath, btnBrowseOutput, "Đường dẫn file .ifc kết quả")
                .AddFullRow(chkOpenFolder);
        }

        private static WinFormsComboBox CreateDropDown(params string[] items)
        {
            var cbo = new WinFormsComboBox
            {
                DropDownStyle = ComboBoxStyle.DropDownList,
                Width = 300
            };
            cbo.Items.AddRange(items);
            if (cbo.Items.Count > 0) cbo.SelectedIndex = 0;
            return cbo;
        }
    }
}
