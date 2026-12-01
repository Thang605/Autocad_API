using System.Drawing;
using System.Windows.Forms;

using MyFirstProject.Shared.UI;

using FlowDirection = System.Windows.Forms.FlowDirection;
using WinFormsButton = System.Windows.Forms.Button;
using WinFormsComboBox = System.Windows.Forms.ComboBox;
using WinFormsLabel = System.Windows.Forms.Label;
using WinFormsTextBox = System.Windows.Forms.TextBox;

namespace MyFirstProject.Commands.CTS.GopNhomCoc
{
    /// <summary>Form lệnh CTS_Gop_Nhom_Coc - phần BỐ CỤC giao diện.</summary>
    public partial class GopNhomCocForm
    {
        private WinFormsComboBox cboAlignment = null!;
        private WinFormsButton btnPickAlignment = null!;

        private DataGridView dgvGroups = null!;
        private WinFormsButton btnSelectAll = null!;
        private WinFormsButton btnUnselectAll = null!;
        private WinFormsButton btnPickGroups = null!;

        private RadioButton rbTargetExisting = null!;
        private RadioButton rbTargetNew = null!;
        private WinFormsComboBox cboTargetGroup = null!;
        private WinFormsTextBox txtNewGroupName = null!;

        private WinFormsComboBox cboDuplicatePolicy = null!;
        private NumericUpDown nudTolerance = null!;
        private CheckBox chkCopySources = null!;
        private CheckBox chkCopyLabels = null!;
        private CheckBox chkDeleteSources = null!;
        private CheckBox chkZoomAfterRun = null!;
        private WinFormsLabel lblDeleteWarning = null!;

        private WinFormsLabel lblPreviewSummary = null!;
        private DataGridView dgvPreview = null!;

        private WinFormsButton btnExecute = null!;
        private WinFormsButton btnCancel = null!;

        private void BuildLayout()
        {
            FormBuilder.ApplyStandardStyle(this, "Gộp các nhóm cọc trên tuyến", new Size(800, 620));
            Size = new Size(880, 760);
            ToolTip toolTip = FormBuilder.CreateToolTip(this);

            FieldGroup grpAlign = BuildAlignmentGroup(toolTip);
            FieldGroup grpSources = BuildSourceGroupsGroup(toolTip);
            FieldGroup grpTarget = BuildTargetGroup(toolTip);
            FieldGroup grpOptions = BuildOptionsGroup(toolTip);
            FieldGroup grpPreview = BuildPreviewGroup(toolTip);

            btnExecute = FormBuilder.ActionButton("Thực hiện gộp", ButtonKind.Primary, 150);
            btnCancel = FormBuilder.ActionButton("Hủy", ButtonKind.Normal, 110);
            btnCancel.DialogResult = DialogResult.Cancel;
            AcceptButton = btnExecute;
            CancelButton = btnCancel;

            FormBuilder.BuildBody(
                this,
                FormBuilder.ButtonBar(btnExecute, btnCancel),
                grpAlign.Box,
                grpSources.Box,
                grpTarget.Box,
                grpOptions.Box,
                grpPreview.Box);
        }

        private FieldGroup BuildAlignmentGroup(ToolTip toolTip)
        {
            cboAlignment = DrawingComboBoxes.CreateDropDown(380);
            cboAlignment.AccessibleName = "Chọn tuyến Alignment";

            btnPickAlignment = FormBuilder.ActionButton("Chọn trên CAD...", ButtonKind.Normal, 160);
            btnPickAlignment.AccessibleName = "Chọn tuyến hoặc cọc trên bản vẽ CAD";

            return new FieldGroup("1. Chọn tuyến (Alignment)", toolTip)
                .AddRow("Tuyến đường:", cboAlignment, btnPickAlignment, "Chọn tuyến cần gộp nhóm cọc hoặc bấm để pick trên CAD");
        }

        private FieldGroup BuildSourceGroupsGroup(ToolTip toolTip)
        {
            dgvGroups = new DataGridView
            {
                AllowUserToAddRows = false,
                AllowUserToDeleteRows = false,
                AllowUserToResizeRows = false,
                RowHeadersVisible = false,
                SelectionMode = DataGridViewSelectionMode.FullRowSelect,
                MultiSelect = false,
                BackgroundColor = SystemColors.Window,
                AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.None,
                Font = StandardFonts.Regular,
                AccessibleName = "Danh sách nhóm cọc trên tuyến"
            };

            var colCheck = new DataGridViewCheckBoxColumn { Name = "colCheck", HeaderText = "Chọn", Width = 48, ReadOnly = false };
            var colName = new DataGridViewTextBoxColumn
            {
                Name = "colName",
                HeaderText = "Nhóm cọc",
                AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill,
                MinimumWidth = 160,
                ReadOnly = true
            };
            var colCount = new DataGridViewTextBoxColumn { Name = "colCount", HeaderText = "Số cọc", Width = 70, ReadOnly = true };
            colCount.DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleRight;

            var colRange = new DataGridViewTextBoxColumn { Name = "colRange", HeaderText = "Phạm vi lý trình", Width = 180, ReadOnly = true };
            var colViews = new DataGridViewTextBoxColumn { Name = "colViews", HeaderText = "Trắc ngang", Width = 90, ReadOnly = true };
            colViews.DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleRight;

            var colSources = new DataGridViewTextBoxColumn { Name = "colSources", HeaderText = "Nguồn cắt", Width = 85, ReadOnly = true };
            colSources.DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleRight;

            dgvGroups.Columns.AddRange(colCheck, colName, colCount, colRange, colViews, colSources);
            foreach (DataGridViewColumn col in dgvGroups.Columns) col.SortMode = DataGridViewColumnSortMode.NotSortable;

            btnSelectAll = FormBuilder.ActionButton("Chọn tất cả", ButtonKind.Normal, 120);
            btnUnselectAll = FormBuilder.ActionButton("Bỏ chọn", ButtonKind.Normal, 110);
            btnPickGroups = FormBuilder.ActionButton("Pick cọc trên CAD...", ButtonKind.Normal, 175);

            var actionBar = new FlowLayoutPanel
            {
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                FlowDirection = FlowDirection.LeftToRight,
                WrapContents = true,
                Margin = new Padding(0, 4, 0, 0)
            };
            actionBar.Controls.AddRange(new Control[] { btnSelectAll, btnUnselectAll, btnPickGroups });

            return new FieldGroup("2. Chọn các nhóm cọc cần gộp", toolTip)
                .AddFullRow(dgvGroups, 145, "Tick các nhóm cọc tham gia gộp")
                .AddFullRow(actionBar);
        }

        private FieldGroup BuildTargetGroup(ToolTip toolTip)
        {
            rbTargetExisting = FormBuilder.Radio("Gộp vào nhóm có sẵn", true);
            rbTargetNew = FormBuilder.Radio("Tạo nhóm cọc mới", false);

            var modePanel = new FlowLayoutPanel
            {
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                FlowDirection = FlowDirection.LeftToRight,
                WrapContents = true,
                Margin = new Padding(0)
            };
            modePanel.Controls.AddRange(new Control[] { rbTargetExisting, rbTargetNew });

            cboTargetGroup = DrawingComboBoxes.CreateDropDown(340);
            cboTargetGroup.AccessibleName = "Nhóm cọc đích có sẵn";

            txtNewGroupName = new WinFormsTextBox
            {
                Anchor = AnchorStyles.Left | AnchorStyles.Right,
                AccessibleName = "Tên nhóm cọc mới"
            };

            return new FieldGroup("3. Nhóm cọc đích", toolTip)
                .AddFullRow(modePanel)
                .AddRow("Nhóm đích:", cboTargetGroup, null, "Giữ nguyên các cọc & trắc ngang sẵn có trong nhóm đích này")
                .AddRow("Tên nhóm mới:", txtNewGroupName, null, "Tên nhóm SampleLineGroup mới sẽ tạo trên tuyến");
        }

        private FieldGroup BuildOptionsGroup(ToolTip toolTip)
        {
            cboDuplicatePolicy = DrawingComboBoxes.CreateDropDown(340);
            cboDuplicatePolicy.Items.AddRange(new object[]
            {
                "Bỏ qua cọc trùng (giữ cọc đã có)",
                "Ghi đè cọc trùng",
                "Giữ cả hai cọc (tự đổi tên nếu trùng)"
            });
            cboDuplicatePolicy.SelectedIndex = 0;

            nudTolerance = FormBuilder.Number(0m, 10m, 0.01m, 3, 0.01m);
            nudTolerance.AccessibleName = "Sai số trùng lý trình theo mét";

            chkCopySources = FormBuilder.CheckBox("Đồng bộ nguồn dữ liệu mặt cắt (Surface, Corridor...) sang nhóm đích", true);
            chkCopyLabels = FormBuilder.CheckBox("Sao chép kiểu nhãn cọc khi tạo nhóm mới", true);
            chkDeleteSources = FormBuilder.CheckBox("Xóa các nhóm cọc nguồn sau khi gộp xong", false);
            chkZoomAfterRun = FormBuilder.CheckBox("Zoom tới các cọc sau khi hoàn thành", false);

            lblDeleteWarning = FormBuilder.Label(string.Empty, true);
            lblDeleteWarning.ForeColor = Color.FromArgb(180, 40, 20);
            lblDeleteWarning.Visible = false;

            return new FieldGroup("4. Tùy chọn gộp & Xử lý trùng", toolTip)
                .AddRow("Khi trùng lý trình:", cboDuplicatePolicy, null, "Quy tắc xử lý khi phát hiện hai cọc cùng lý trình")
                .AddRow("Sai số trùng lý trình (m):", nudTolerance, null, "Hai cọc có chênh lệch lý trình nhỏ hơn hoặc bằng giá trị này được coi là trùng")
                .AddFullRow(chkCopySources)
                .AddFullRow(chkCopyLabels)
                .AddFullRow(chkDeleteSources)
                .AddFullRow(chkZoomAfterRun)
                .AddFullRow(lblDeleteWarning);
        }

        private FieldGroup BuildPreviewGroup(ToolTip toolTip)
        {
            lblPreviewSummary = FormBuilder.Label("Chọn tuyến và các nhóm cọc để xem trước.", true);

            dgvPreview = new DataGridView
            {
                ReadOnly = true,
                AllowUserToAddRows = false,
                AllowUserToDeleteRows = false,
                AllowUserToResizeRows = false,
                RowHeadersVisible = false,
                SelectionMode = DataGridViewSelectionMode.FullRowSelect,
                BackgroundColor = SystemColors.Window,
                AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.None,
                Font = StandardFonts.Regular,
                AccessibleName = "Bảng xem trước kết quả gộp nhóm cọc"
            };

            var colStt = new DataGridViewTextBoxColumn { Name = "colStt", HeaderText = "STT", Width = 45 };
            colStt.DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleRight;
            var colSrcGroup = new DataGridViewTextBoxColumn { Name = "colSrcGroup", HeaderText = "Nhóm nguồn", Width = 130 };
            var colOrigName = new DataGridViewTextBoxColumn { Name = "colOrigName", HeaderText = "Tên gốc", Width = 95 };
            var colNewName = new DataGridViewTextBoxColumn { Name = "colNewName", HeaderText = "Tên sau gộp", Width = 100 };
            var colStation = new DataGridViewTextBoxColumn { Name = "colStation", HeaderText = "Lý trình", Width = 95 };
            var colWidth = new DataGridViewTextBoxColumn { Name = "colWidth", HeaderText = "Bề rộng T/P", Width = 105 };
            var colNote = new DataGridViewTextBoxColumn
            {
                Name = "colNote",
                HeaderText = "Trạng thái",
                AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill,
                MinimumWidth = 170
            };

            dgvPreview.Columns.AddRange(colStt, colSrcGroup, colOrigName, colNewName, colStation, colWidth, colNote);
            foreach (DataGridViewColumn col in dgvPreview.Columns) col.SortMode = DataGridViewColumnSortMode.NotSortable;

            return new FieldGroup("5. Xem trước kết quả gộp", toolTip)
                .AddFullRow(lblPreviewSummary)
                .AddFullRow(dgvPreview, 160, "Danh sách cọc dự kiến sau khi gộp");
        }
    }
}
