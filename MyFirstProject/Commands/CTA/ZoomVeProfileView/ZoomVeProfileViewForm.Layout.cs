using System.Drawing;
using System.Windows.Forms;

using MyFirstProject.Shared.UI;

using FlowDirection = System.Windows.Forms.FlowDirection;
using WinFormsButton = System.Windows.Forms.Button;
using WinFormsComboBox = System.Windows.Forms.ComboBox;
using WinFormsLabel = System.Windows.Forms.Label;

namespace MyFirstProject.Commands.CTA.ZoomVeProfileView
{
    /// <summary>
    /// Form lệnh CTA_Zoom_Ve_ProfileView - phần BỐ CỤC.
    /// </summary>
    public partial class ZoomVeProfileViewForm
    {
        private WinFormsComboBox cboAlignment = null!;
        private WinFormsButton btnPickAlignment = null!;
        private WinFormsButton btnZoomAlignment = null!;
        private WinFormsLabel lblAlignmentInfo = null!;

        private WinFormsButton btnPrev = null!;
        private WinFormsButton btnNext = null!;
        private WinFormsButton btnZoomSelected = null!;
        private WinFormsButton btnZoomAll = null!;

        private DataGridView dgvProfileViews = null!;
        private DataGridViewTextBoxColumn colStt = null!;
        private DataGridViewTextBoxColumn colName = null!;
        private DataGridViewTextBoxColumn colStation = null!;
        private DataGridViewTextBoxColumn colElevation = null!;
        private DataGridViewButtonColumn colZoom = null!;

        private NumericUpDown nudMargin = null!;
        private CheckBox chkSelectAfterZoom = null!;
        private CheckBox chkCloseAfterZoom = null!;

        private WinFormsLabel lblStatus = null!;
        private WinFormsButton btnClose = null!;

        private void BuildLayout()
        {
            FormBuilder.ApplyStandardStyle(this, "Zoom nhanh tới ProfileView của Alignment", new Size(720, 560));
            ToolTip toolTip = FormBuilder.CreateToolTip(this);

            FieldGroup grpAlignment = BuildAlignmentGroup(toolTip);
            GroupBox grpProfileViews = BuildProfileViewsGroup(toolTip);
            FieldGroup grpOptions = BuildOptionsGroup(toolTip);
            grpOptions.Box.Dock = DockStyle.Bottom;

            lblStatus = FormBuilder.Label("Sẵn sàng. Bấm nút Zoom ở dòng tương ứng hoặc nháy đúp để zoom nhanh.");
            lblStatus.Dock = DockStyle.Bottom;
            lblStatus.Padding = new Padding(4, 6, 4, 2);

            btnClose = FormBuilder.ActionButton("Đóng", ButtonKind.Normal, 110);
            btnClose.DialogResult = DialogResult.Cancel;
            FlowLayoutPanel buttonBar = FormBuilder.ButtonBar(btnClose);

            AcceptButton = btnZoomSelected;
            CancelButton = btnClose;

            Controls.Add(grpProfileViews);
            Controls.Add(grpAlignment.Box);
            Controls.Add(grpOptions.Box);
            Controls.Add(lblStatus);
            Controls.Add(buttonBar);
            grpProfileViews.BringToFront();

            AutoScaleDimensions = new SizeF(96F, 96F);
            AutoScaleMode = AutoScaleMode.Dpi;
            ResumeLayout(false);
            PerformLayout();
        }

        private FieldGroup BuildAlignmentGroup(ToolTip toolTip)
        {
            cboAlignment = DrawingComboBoxes.CreateDropDown(260);
            cboAlignment.SelectedIndexChanged += CboAlignment_SelectedIndexChanged;

            btnPickAlignment = FormBuilder.ActionButton("Chọn trên bản vẽ...", ButtonKind.Normal, 155);
            btnPickAlignment.Click += BtnPickAlignment_Click;

            btnZoomAlignment = FormBuilder.ActionButton("Zoom về tuyến", ButtonKind.Normal, 130);
            btnZoomAlignment.Click += BtnZoomAlignment_Click;

            var pnlAlignBtns = new FlowLayoutPanel
            {
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                FlowDirection = FlowDirection.LeftToRight,
                WrapContents = false,
                Margin = Padding.Empty
            };
            pnlAlignBtns.Controls.Add(btnPickAlignment);
            pnlAlignBtns.Controls.Add(btnZoomAlignment);

            lblAlignmentInfo = FormBuilder.Label("Chưa có tuyến nào trong bản vẽ.");

            return new FieldGroup("1. Tuyến (Alignment)", toolTip)
                .AddRow("Tuyến:", cboAlignment, pnlAlignBtns, "Chọn tuyến Alignment hoặc bấm nút để chọn trực tiếp trên bản vẽ")
                .AddFullRow(lblAlignmentInfo);
        }

        private GroupBox BuildProfileViewsGroup(ToolTip toolTip)
        {
            var grp = new GroupBox
            {
                Text = "2. Danh sách ProfileView của tuyến",
                Dock = DockStyle.Fill,
                Padding = new Padding(10, 8, 10, 8),
                Margin = new Padding(0, 0, 0, 8),
                Font = StandardFonts.Bold
            };

            btnPrev = FormBuilder.ActionButton("◀ Trước", ButtonKind.Normal, 95);
            btnPrev.Click += BtnPrev_Click;

            btnNext = FormBuilder.ActionButton("Tiếp ▶", ButtonKind.Normal, 95);
            btnNext.Click += BtnNext_Click;

            btnZoomSelected = FormBuilder.ActionButton("Zoom đang chọn", ButtonKind.Primary, 145);
            btnZoomSelected.Click += BtnZoomSelected_Click;

            btnZoomAll = FormBuilder.ActionButton("Zoom tất cả ProfileView", ButtonKind.Normal, 185);
            btnZoomAll.Click += BtnZoomAll_Click;

            var pnlQuickBar = new FlowLayoutPanel
            {
                Dock = DockStyle.Top,
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                FlowDirection = FlowDirection.LeftToRight,
                WrapContents = true,
                Font = StandardFonts.Regular,
                Padding = new Padding(0, 0, 0, 6)
            };
            pnlQuickBar.Controls.Add(btnPrev);
            pnlQuickBar.Controls.Add(btnNext);
            pnlQuickBar.Controls.Add(btnZoomSelected);
            pnlQuickBar.Controls.Add(btnZoomAll);

            toolTip.SetToolTip(btnPrev, "Chuyển và zoom tới ProfileView liền trước");
            toolTip.SetToolTip(btnNext, "Chuyển và zoom tới ProfileView liền sau");
            toolTip.SetToolTip(btnZoomSelected, "Zoom nhanh tới ProfileView đang chọn trong danh sách");
            toolTip.SetToolTip(btnZoomAll, "Zoom bao trùm toàn bộ ProfileView của tuyến");

            BuildProfileViewGrid();
            toolTip.SetToolTip(dgvProfileViews, "Bấm nút Zoom trên từng dòng hoặc nháy đúp vào dòng để zoom nhanh");

            grp.Controls.Add(dgvProfileViews);
            grp.Controls.Add(pnlQuickBar);
            dgvProfileViews.BringToFront();

            return grp;
        }

        private void BuildProfileViewGrid()
        {
            colStt = new DataGridViewTextBoxColumn
            {
                Name = "colStt",
                HeaderText = "#",
                FillWeight = 8,
                MinimumWidth = 36,
                SortMode = DataGridViewColumnSortMode.NotSortable
            };
            colStt.DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleCenter;

            colName = new DataGridViewTextBoxColumn
            {
                Name = "colName",
                HeaderText = "Tên ProfileView",
                FillWeight = 34,
                MinimumWidth = 150,
                SortMode = DataGridViewColumnSortMode.NotSortable
            };

            colStation = new DataGridViewTextBoxColumn
            {
                Name = "colStation",
                HeaderText = "Lý trình",
                FillWeight = 24,
                MinimumWidth = 140,
                SortMode = DataGridViewColumnSortMode.NotSortable
            };
            colStation.DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleCenter;

            colElevation = new DataGridViewTextBoxColumn
            {
                Name = "colElevation",
                HeaderText = "Cao độ (m)",
                FillWeight = 18,
                MinimumWidth = 105,
                SortMode = DataGridViewColumnSortMode.NotSortable
            };
            colElevation.DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleCenter;

            colZoom = new DataGridViewButtonColumn
            {
                Name = "colZoom",
                HeaderText = "Thao tác",
                Text = "Zoom",
                UseColumnTextForButtonValue = true,
                FillWeight = 16,
                MinimumWidth = 85,
                FlatStyle = FlatStyle.Standard
            };

            dgvProfileViews = new DataGridView
            {
                Dock = DockStyle.Fill,
                Font = StandardFonts.Regular,
                ReadOnly = true,
                AllowUserToAddRows = false,
                AllowUserToDeleteRows = false,
                AllowUserToResizeRows = false,
                MultiSelect = false,
                SelectionMode = DataGridViewSelectionMode.FullRowSelect,
                RowHeadersVisible = false,
                BackgroundColor = SystemColors.Window,
                BorderStyle = BorderStyle.FixedSingle,
                AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill,
                EnableHeadersVisualStyles = true,
                ColumnHeadersHeight = 32
            };
            dgvProfileViews.RowTemplate.Height = 36;
            dgvProfileViews.Columns.AddRange(colStt, colName, colStation, colElevation, colZoom);

            dgvProfileViews.CellContentClick += DgvProfileViews_CellContentClick;
            dgvProfileViews.CellDoubleClick += DgvProfileViews_CellDoubleClick;
            dgvProfileViews.SelectionChanged += DgvProfileViews_SelectionChanged;
            dgvProfileViews.KeyDown += DgvProfileViews_KeyDown;
        }

        private FieldGroup BuildOptionsGroup(ToolTip toolTip)
        {
            nudMargin = FormBuilder.Number(1.05m, 3.00m, 1.25m, 2, 0.10m);
            chkSelectAfterZoom = FormBuilder.CheckBox("Chọn (Highlight) đối tượng sau khi zoom", true);
            chkCloseAfterZoom = FormBuilder.CheckBox("Tự động đóng Form sau khi zoom", false);

            var pnlChecks = new FlowLayoutPanel
            {
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                FlowDirection = FlowDirection.LeftToRight,
                WrapContents = true,
                Anchor = AnchorStyles.Left | AnchorStyles.Right,
                Margin = Padding.Empty
            };
            pnlChecks.Controls.Add(chkSelectAfterZoom);
            pnlChecks.Controls.Add(chkCloseAfterZoom);

            return new FieldGroup("3. Tùy chọn", toolTip)
                .AddRow("Hệ số lề khung nhìn:", nudMargin, null, "Hệ số mở rộng khung nhìn xung quanh đối tượng khi zoom (mặc định 1.25)")
                .AddFullRow(pnlChecks);
        }
    }
}
