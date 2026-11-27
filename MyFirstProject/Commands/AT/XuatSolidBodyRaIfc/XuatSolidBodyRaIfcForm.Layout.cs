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
        private CheckBox chkSurface = null!;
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
        private WinFormsComboBox cboPsetDotMode = null!;
        private WinFormsTextBox txtProjectName = null!;
        private WinFormsTextBox txtBuildingName = null!;

        private WinFormsTextBox txtOutputPath = null!;
        private WinFormsButton btnBrowseOutput = null!;
        private CheckBox chkOpenFolder = null!;

        private WinFormsButton btnExecute = null!;
        private WinFormsButton btnCancel = null!;

        private void BuildLayout()
        {
            FormBuilder.ApplyStandardStyle(this, "Xuất 3D Solid / Body ra file IFC", new Size(780, 700));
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

            chkSolid3d = CompactCheckBox("3D Solid", true);
            chkBody = CompactCheckBox("Body (AcDbBody)", true);
            chkSurface = CompactCheckBox("Surface (AcDbSurface)", true);
            chkOtherMeshes = CompactCheckBox("Mesh / 3DFace", false);
            chkBlocks = CompactCheckBox("Quét trong Block", true);
            chkSkipHiddenLayers = CompactCheckBox("Bỏ qua Layer ẩn / đóng băng", true);

            var filterFlow = CreateHorizontalFlow(
                chkSolid3d, chkBody, chkSurface, chkOtherMeshes, chkBlocks, chkSkipHiddenLayers);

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
                Anchor = AnchorStyles.Left | AnchorStyles.Right,
                Margin = new Padding(0, 3, 0, 3)
            };
            cboIfcClass.Items.AddRange(XuatSolidBodyRaIfcOptions.SupportedIfcClasses);
            cboIfcClass.SelectedIndex = 0;

            cboMeshQuality = CreateDropDown(
                "Thô / Nhẹ (File nhỏ)",
                "Tiêu chuẩn (Khuyến nghị)",
                "Mịn / Chi tiết",
                "Rất mịn (Mặt cong tròn)");

            cboOutputUnit = CreateDropDown(
                "Giữ 1:1 — Xuất đơn vị Mét (m) (Khuyến nghị)",
                "Giữ 1:1 — Xuất đơn vị Milimét (mm)",
                "Quy đổi theo INSUNITS bản vẽ → Mét (m)",
                "Quy đổi theo INSUNITS bản vẽ → Milimét (mm)");

            TableLayoutPanel twoColGrid = CreateTwoPairGrid(toolTip,
                "Phiên bản IFC:", cboSchema, "IFC4 dùng IfcTriangulatedFaceSet nhẹ và hiện đại; IFC2X3 dùng FacetedBrep cho phần mềm cũ",
                "IFC Class:", cboIfcClass, "Loại thực thể BIM mặc định gán cho các khối Solid/Body",
                "Độ mịn lưới:", cboMeshQuality, "Kiểm soát độ chia lưới tam giác cho các mặt cong của Solid/Body",
                "Đơn vị xuất:", cboOutputUnit, "Giữ nguyên 1:1 giá trị tọa độ bản vẽ hoặc nhân hệ số quy đổi theo INSUNITS");

            cboCoordMode = CreateDropDown(
                "Giữ nguyên tọa độ tuyệt đối bản vẽ (Khuyến nghị)",
                "Đặt tọa độ lớn tại IfcSite LocalPlacement (Đúng tọa độ + chống rung)",
                "Dịch về tâm + ghi IfcMapConversion (GIS / IFC4)",
                "Dịch về gốc (0,0,0) (Bỏ tọa độ gốc bản vẽ)");

            cboGroupingMode = CreateDropDown(
                "1 tầng (Default Storey) + Nhóm IfcGroup theo Layer",
                "Tách tầng IfcBuildingStorey theo từng Layer");

            return new FieldGroup("2. Định dạng & Hình học IFC", toolTip)
                .AddFullRow(twoColGrid)
                .AddRow("Xử lý tọa độ lớn:", cboCoordMode, null, "Tọa độ lớn (>10km) nên dịch về tâm để tránh giật hình trên BIM viewer mà vẫn giữ tọa độ thực qua IfcMapConversion")
                .AddRow("Cấu trúc tầng/Layer:", cboGroupingMode, null, "Cách tổ chức cây không gian Spatial Hierarchy theo Layer CAD");
        }

        private FieldGroup BuildPropertyAndMetaGroup(ToolTip toolTip)
        {
            chkAecPropertySets = CompactCheckBox("AEC Property Sets", true);
            chkCadMetadataPset = CompactCheckBox("Pset_CadMetadata (Layer, Thể tích)", true);
            chkExportColors = CompactCheckBox("Màu sắc & độ trong suốt", true);

            toolTip.SetToolTip(chkAecPropertySets, "Đọc các Property Set Civil 3D / AutoCAD Architecture gắn trên Solid/Body và xuất sang IfcPropertySet");
            toolTip.SetToolTip(chkCadMetadataPset, "Tạo thêm Pset_CadMetadata chứa Layer, Handle, Thể tích (m3) và kích thước bao");
            toolTip.SetToolTip(chkExportColors, "Giữ màu hiển thị và độ trong suốt của từng đối tượng hoặc Layer");

            FlowLayoutPanel propsFlow = CreateHorizontalFlow(
                chkAecPropertySets, chkCadMetadataPset, chkExportColors);

            cboPsetDotMode = CreateDropDown(
                "Thay '.' thành '-' (VD: '1 - Thông tin dự án' — Sửa lỗi Navisworks, Khuyến nghị)",
                "Thay '.' thành ')' (VD: '1) Thông tin dự án' — Sửa lỗi Navisworks)",
                "Thay '.' thành '·' (VD: '1· Thông tin dự án' — Sửa lỗi Navisworks)",
                "Giữ nguyên dấu '.' gốc (Có thể bị lặp tên PSet trên Navisworks ATF)");

            txtProjectName = new WinFormsTextBox { Anchor = AnchorStyles.Left | AnchorStyles.Right, Margin = new Padding(0, 3, 12, 3) };
            txtBuildingName = new WinFormsTextBox { Text = "Model", Anchor = AnchorStyles.Left | AnchorStyles.Right, Margin = new Padding(0, 3, 0, 3) };

            TableLayoutPanel nameGrid = CreateSinglePairRow(toolTip,
                "Tên dự án:", txtProjectName, "Ghi vào thuộc tính Name của IfcProject",
                "Tên công trình:", txtBuildingName, "Ghi vào thuộc tính Name của IfcBuilding");

            return new FieldGroup("3. Thuộc tính BIM & Dự án", toolTip)
                .AddFullRow(propsFlow)
                .AddRow("Tên PSet (Navisworks):", cboPsetDotMode, null, "Navisworks 2027 cắt tên thuộc tính ở dấu '.' trong tên nhóm PropertySet; đổi '.' sang '-' giúp hiển thị sạch tên thuộc tính")
                .AddFullRow(nameGrid);
        }

        private FieldGroup BuildOutputGroup(ToolTip toolTip)
        {
            txtOutputPath = new WinFormsTextBox { Anchor = AnchorStyles.Left | AnchorStyles.Right };
            btnBrowseOutput = FormBuilder.ActionButton("Chọn nơi lưu...", ButtonKind.Normal, 145);
            btnBrowseOutput.Click += BtnBrowseOutput_Click;
            chkOpenFolder = CompactCheckBox("Mở thư mục chứa file IFC sau khi xuất", true);
            chkOpenFolder.Margin = new Padding(3, 4, 3, 4);

            return new FieldGroup("4. File IFC đầu ra", toolTip)
                .AddRow("Đường dẫn file:", txtOutputPath, btnBrowseOutput, "Đường dẫn file .ifc kết quả")
                .AddFullRow(chkOpenFolder);
        }

        private static WinFormsComboBox CreateDropDown(params string[] items)
        {
            var cbo = new WinFormsComboBox
            {
                DropDownStyle = ComboBoxStyle.DropDownList,
                Anchor = AnchorStyles.Left | AnchorStyles.Right,
                Margin = new Padding(0, 3, 0, 3)
            };
            cbo.Items.AddRange(items);
            if (cbo.Items.Count > 0) cbo.SelectedIndex = 0;
            return cbo;
        }

        private static CheckBox CompactCheckBox(string text, bool isChecked)
        {
            CheckBox chk = FormBuilder.CheckBox(text, isChecked);
            chk.Margin = new Padding(0, 2, 12, 2);
            return chk;
        }

        private static FlowLayoutPanel CreateHorizontalFlow(params Control[] controls)
        {
            var flow = new FlowLayoutPanel
            {
                Dock = DockStyle.Fill,
                FlowDirection = FlowDirection.LeftToRight,
                WrapContents = true,
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                Margin = new Padding(0, 2, 0, 2)
            };
            flow.Controls.AddRange(controls);
            return flow;
        }

        private static TableLayoutPanel CreateTwoPairGrid(
            ToolTip toolTip,
            string l1, Control c1, string tip1,
            string l2, Control c2, string tip2,
            string l3, Control c3, string tip3,
            string l4, Control c4, string tip4)
        {
            TableLayoutPanel grid = CreateFourColTable();
            AddPairToRow(grid, 0, toolTip, l1, c1, tip1, l2, c2, tip2);
            AddPairToRow(grid, 1, toolTip, l3, c3, tip3, l4, c4, tip4);
            return grid;
        }

        private static TableLayoutPanel CreateSinglePairRow(
            ToolTip toolTip,
            string l1, Control c1, string tip1,
            string l2, Control c2, string tip2)
        {
            TableLayoutPanel grid = CreateFourColTable();
            AddPairToRow(grid, 0, toolTip, l1, c1, tip1, l2, c2, tip2);
            return grid;
        }

        private static TableLayoutPanel CreateFourColTable()
        {
            var grid = new TableLayoutPanel
            {
                Dock = DockStyle.Top,
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                ColumnCount = 4,
                Margin = new Padding(0)
            };
            grid.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50F));
            grid.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50F));
            return grid;
        }

        private static void AddPairToRow(
            TableLayoutPanel grid, int row, ToolTip toolTip,
            string labelA, Control ctrlA, string tipA,
            string labelB, Control ctrlB, string tipB)
        {
            grid.RowCount = System.Math.Max(grid.RowCount, row + 1);
            grid.RowStyles.Add(new RowStyle(SizeType.AutoSize));

            WinFormsLabel la = FormBuilder.Label(labelA);
            la.Margin = new Padding(3, 5, 6, 5);
            ctrlA.Anchor = AnchorStyles.Left | AnchorStyles.Right;
            ctrlA.Margin = new Padding(0, 3, 14, 3);

            WinFormsLabel lb = FormBuilder.Label(labelB);
            lb.Margin = new Padding(3, 5, 6, 5);
            ctrlB.Anchor = AnchorStyles.Left | AnchorStyles.Right;
            ctrlB.Margin = new Padding(0, 3, 0, 3);

            grid.Controls.Add(la, 0, row);
            grid.Controls.Add(ctrlA, 1, row);
            grid.Controls.Add(lb, 2, row);
            grid.Controls.Add(ctrlB, 3, row);

            toolTip.SetToolTip(la, tipA);
            toolTip.SetToolTip(ctrlA, tipA);
            toolTip.SetToolTip(lb, tipB);
            toolTip.SetToolTip(ctrlB, tipB);
        }
    }
}
