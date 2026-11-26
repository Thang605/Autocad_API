using System;
using System.Drawing;
using System.Windows.Forms;

using MyFirstProject.Shared.UI;

using Font = System.Drawing.Font;
using FlowDirection = System.Windows.Forms.FlowDirection;
using WinFormsButton = System.Windows.Forms.Button;
using WinFormsComboBox = System.Windows.Forms.ComboBox;
using WinFormsLabel = System.Windows.Forms.Label;
using WinFormsTextBox = System.Windows.Forms.TextBox;

namespace MyFirstProject.Civil_Tool_2
{
    public partial class ExtractCorridorSolidsForm
    {
        private Panel pnlSidebar = null!;
        private ListBox lstSteps = null!;
        private Panel pnlMainContainer = null!;

        private Panel pnlStepCodes = null!;
        private Panel pnlStepProperty = null!;
        private Panel pnlStepOutput = null!;

        private WinFormsComboBox cmbCorridor = null!;
        private WinFormsButton btnPickCorridor = null!;
        private WinFormsLabel lblCorridorInfo = null!;
        private Panel pnlStep1Path = null!;
        private WinFormsTextBox txtStep1FilePath = null!;
        private WinFormsButton btnStep1Browse = null!;
        private WinFormsLabel lblStep1CurrentHint = null!;

        private CheckBox chkExportShapes = null!;
        private CheckBox chkExportLinks = null!;
        private RadioButton radAllCodes = null!;
        private RadioButton radSelectedCodes = null!;
        private WinFormsButton btnReloadCodes = null!;
        private TabControl tabCodes = null!;
        private CheckedListBox chkListShapes = null!;
        private CheckedListBox chkListLinks = null!;
        private WinFormsButton btnSelectAllShapes = null!;
        private WinFormsButton btnDeselectAllShapes = null!;
        private WinFormsButton btnSelectAllLinks = null!;
        private WinFormsButton btnDeselectAllLinks = null!;

        private CheckBox chkAttachXData = null!;

        private TableLayoutPanel tblDestination = null!;
        private Panel pnlDestPath = null!;
        private WinFormsComboBox cmbObjectType = null!;
        private RadioButton radInsertCurrent = null!;
        private RadioButton radAddExisting = null!;
        private RadioButton radAddNew = null!;
        private WinFormsTextBox txtFilePath = null!;
        private WinFormsButton btnBrowse = null!;
        private CheckBox chkOverwrite = null!;
        private CheckBox chkOpenAfterExport = null!;
        private CheckBox chkOpenFolderAfterExport = null!;

        private WinFormsLabel lblStatus = null!;
        private WinFormsButton btnPrevious = null!;
        private WinFormsButton btnNext = null!;
        private WinFormsButton btnExtract = null!;
        private WinFormsButton btnResetDefaults = null!;
        private WinFormsButton btnCancel = null!;
        private WinFormsButton btnHelp = null!;

        private void InitializeComponent()
        {
            this.SuspendLayout();
            this.Text = "Xuất Solid Từ Corridor — Extract Corridor Solids";
            this.Font = StandardFonts.Regular;
            this.StartPosition = FormStartPosition.CenterParent;
            this.FormBorderStyle = FormBorderStyle.Sizable;
            this.MinimizeBox = false;
            this.MaximizeBox = true;
            this.ShowInTaskbar = false;
            this.ShowIcon = false;
            this.MinimumSize = new Size(940, 640);
            this.Size = new Size(980, 680);
            this.BackColor = Color.FromArgb(245, 245, 248);

            BuildSidebar();
            BuildBottomBar();

            pnlMainContainer = new Panel
            {
                Dock = DockStyle.Fill,
                BackColor = Color.FromArgb(248, 248, 250),
                Padding = new Padding(14, 10, 14, 10)
            };

            InitializeStep1_Codes();
            InitializeStep2_Property();
            InitializeStep3_Output();

            pnlMainContainer.Controls.AddRange(new Control[]
            {
                pnlStepCodes, pnlStepProperty, pnlStepOutput
            });

            this.Controls.Add(pnlMainContainer);
            this.Controls.Add(pnlSidebar);
            this.Controls.Add(pnlBottomRef);
            pnlBottomRef.SendToBack();
            pnlSidebar.SendToBack();
            pnlMainContainer.BringToFront();

            this.AcceptButton = btnExtract;
            this.CancelButton = btnCancel;
            this.FormClosing += (s, e) => SaveCurrentSettings();

            this.AutoScaleDimensions = new SizeF(96F, 96F);
            this.AutoScaleMode = AutoScaleMode.Dpi;
            this.ResumeLayout(false);
            this.PerformLayout();
        }

        private Panel pnlBottomRef = null!;

        private void BuildSidebar()
        {
            pnlSidebar = new Panel
            {
                Dock = DockStyle.Left,
                Width = 195,
                BackColor = Color.White,
                Padding = new Padding(12, 16, 8, 16)
            };

            var lblWizardTitle = new WinFormsLabel
            {
                Text = "Xuất Solid Corridor",
                Font = StandardFonts.Bold,
                ForeColor = Color.FromArgb(40, 40, 40),
                Dock = DockStyle.Top,
                Height = 32,
                UseMnemonic = false
            };

            lstSteps = new ListBox
            {
                Dock = DockStyle.Fill,
                BorderStyle = BorderStyle.None,
                DrawMode = DrawMode.OwnerDrawFixed,
                ItemHeight = 38,
                Font = StandardFonts.Regular,
                Cursor = Cursors.Hand
            };
            lstSteps.Items.Add("Codes to Extract");
            lstSteps.Items.Add("Property Data");
            lstSteps.Items.Add("Output Options");
            lstSteps.DrawItem += LstSteps_DrawItem;
            lstSteps.SelectedIndexChanged += (s, e) => SwitchStep(lstSteps.SelectedIndex);

            pnlSidebar.Controls.Add(lstSteps);
            pnlSidebar.Controls.Add(lblWizardTitle);
        }

        private void BuildBottomBar()
        {
            pnlBottomRef = new Panel
            {
                Dock = DockStyle.Bottom,
                Height = 60,
                BackColor = Color.FromArgb(240, 240, 244),
                Padding = new Padding(12, 8, 12, 8)
            };

            var pnlRightButtons = new FlowLayoutPanel
            {
                Dock = DockStyle.Right,
                FlowDirection = FlowDirection.LeftToRight,
                WrapContents = false,
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                Margin = Padding.Empty
            };

            btnPrevious = FormBuilder.ActionButton("< Quay lại", ButtonKind.Normal, 96);
            btnPrevious.Click += (s, e) => SwitchStep(lstSteps.SelectedIndex - 1);

            btnNext = FormBuilder.ActionButton("Tiếp theo >", ButtonKind.Normal, 96);
            btnNext.Click += (s, e) => SwitchStep(lstSteps.SelectedIndex + 1);

            btnExtract = FormBuilder.ActionButton("Xuất 3D Solids", ButtonKind.Primary, 138);
            btnExtract.Click += BtnExtract_Click;

            btnResetDefaults = FormBuilder.ActionButton("Mặc định", ButtonKind.Normal, 92);
            btnResetDefaults.Click += (s, e) => ResetToDefaults();

            btnCancel = FormBuilder.ActionButton("Hủy", ButtonKind.Normal, 80);
            btnCancel.DialogResult = DialogResult.Cancel;

            btnHelp = FormBuilder.ActionButton("Trợ giúp", ButtonKind.Normal, 88);
            btnHelp.Click += (s, e) => ShowHelpDialog();

            pnlRightButtons.Controls.AddRange(new Control[]
            {
                btnPrevious, btnNext, btnExtract, btnResetDefaults, btnCancel, btnHelp
            });

            lblStatus = new WinFormsLabel
            {
                Text = "Sẵn sàng",
                Dock = DockStyle.Fill,
                TextAlign = ContentAlignment.MiddleLeft,
                ForeColor = Color.DarkSlateGray,
                Font = StandardFonts.Regular,
                UseMnemonic = false,
                AutoEllipsis = true
            };

            pnlBottomRef.Controls.Add(lblStatus);
            pnlBottomRef.Controls.Add(pnlRightButtons);
            pnlRightButtons.BringToFront();
            lblStatus.SendToBack();
        }

        private void InitializeStep1_Codes()
        {
            pnlStepCodes = new Panel { Dock = DockStyle.Fill, Visible = true };

            var grpCorridor = new GroupBox
            {
                Text = "Corridor nguồn & Vị trí xuất",
                Dock = DockStyle.Top,
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                Padding = new Padding(10, 8, 10, 10),
                Margin = new Padding(0, 0, 0, 10)
            };

            var tblCorridor = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                AutoSize = true,
                ColumnCount = 3,
                RowCount = 3
            };
            tblCorridor.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            tblCorridor.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            tblCorridor.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));

            var lblSel = FormBuilder.Label("Corridor:", bold: true);
            cmbCorridor = new WinFormsComboBox
            {
                Dock = DockStyle.Fill,
                DropDownStyle = ComboBoxStyle.DropDownList,
                Anchor = AnchorStyles.Left | AnchorStyles.Right,
                Margin = new Padding(4, 10, 8, 6)
            };
            cmbCorridor.SelectedIndexChanged += (s, e) => OnCorridorChanged();

            btnPickCorridor = FormBuilder.ActionButton("🎯 Pick trên bản vẽ", ButtonKind.Normal, 150);
            btnPickCorridor.Font = StandardFonts.Bold;
            btnPickCorridor.Click += BtnPickCorridor_Click;

            lblCorridorInfo = new WinFormsLabel
            {
                Text = "Thông tin: Chưa chọn Corridor",
                AutoSize = true,
                UseMnemonic = false,
                ForeColor = Color.DarkSlateGray,
                Font = StandardFonts.Small,
                Margin = new Padding(3, 4, 3, 6)
            };

            var lblQuickFile = FormBuilder.Label("File xuất:", bold: true);

            var pnlStep1PathCell = new Panel { Dock = DockStyle.Fill, Height = 46, Margin = Padding.Empty };
            pnlStep1Path = new Panel { Dock = DockStyle.Fill };

            btnStep1Browse = FormBuilder.ActionButton("📂 Chọn file...", ButtonKind.Normal, 128);
            btnStep1Browse.Dock = DockStyle.Right;
            btnStep1Browse.Margin = new Padding(8, 2, 0, 2);
            btnStep1Browse.Click += BtnBrowse_Click;

            var pnlStep1TextWrap = new Panel { Dock = DockStyle.Fill, Padding = new Padding(0, 9, 8, 0) };
            txtStep1FilePath = new WinFormsTextBox { Dock = DockStyle.Fill, Font = StandardFonts.Regular };
            txtStep1FilePath.TextChanged += OnFilePathTextChanged;
            pnlStep1TextWrap.Controls.Add(txtStep1FilePath);

            pnlStep1Path.Controls.Add(pnlStep1TextWrap);
            pnlStep1Path.Controls.Add(btnStep1Browse);
            btnStep1Browse.BringToFront();
            pnlStep1TextWrap.SendToBack();

            lblStep1CurrentHint = new WinFormsLabel
            {
                Text = "ℹ Đang chọn chèn trực tiếp vào bản vẽ hiện tại (đổi ở Bước 3 Output Options).",
                Dock = DockStyle.Fill,
                TextAlign = ContentAlignment.MiddleLeft,
                ForeColor = Color.DarkSlateGray,
                UseMnemonic = false,
                Visible = false
            };

            pnlStep1PathCell.Controls.Add(pnlStep1Path);
            pnlStep1PathCell.Controls.Add(lblStep1CurrentHint);

            tblCorridor.Controls.Add(lblSel, 0, 0);
            tblCorridor.Controls.Add(cmbCorridor, 1, 0);
            tblCorridor.Controls.Add(btnPickCorridor, 2, 0);
            tblCorridor.Controls.Add(lblCorridorInfo, 0, 1);
            tblCorridor.SetColumnSpan(lblCorridorInfo, 3);
            tblCorridor.Controls.Add(lblQuickFile, 0, 2);
            tblCorridor.Controls.Add(pnlStep1PathCell, 1, 2);
            tblCorridor.SetColumnSpan(pnlStep1PathCell, 2);
            grpCorridor.Controls.Add(tblCorridor);

            var grpCodes = BuildCodesGroup();
            pnlStepCodes.Controls.Add(grpCodes);
            pnlStepCodes.Controls.Add(grpCorridor);
            grpCorridor.SendToBack();
            grpCodes.BringToFront();
        }

        private GroupBox BuildCodesGroup()
        {
            var grpCodes = new GroupBox
            {
                Text = "Lọc mã Code (Codes to Extract)",
                Dock = DockStyle.Fill,
                Padding = new Padding(10, 8, 10, 10)
            };

            var tblCodes = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 1,
                RowCount = 4
            };
            tblCodes.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            tblCodes.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            tblCodes.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            tblCodes.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));

            chkExportShapes = FormBuilder.CheckBox("Trích xuất Shapes (Khối kết cấu áo đường, vỉa hè, bó vỉa)", isChecked: true);
            chkExportShapes.Font = StandardFonts.Bold;
            chkExportShapes.CheckedChanged += (s, e) => ValidateForm();

            chkExportLinks = FormBuilder.CheckBox("Trích xuất Links (Bề mặt liên kết, taluy, khuôn đường)", isChecked: true);
            chkExportLinks.Font = StandardFonts.Bold;
            chkExportLinks.CheckedChanged += (s, e) => ValidateForm();

            var pnlFilterMode = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                AutoSize = true,
                ColumnCount = 3,
                Margin = new Padding(0, 2, 0, 4)
            };
            pnlFilterMode.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            pnlFilterMode.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            pnlFilterMode.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));

            radAllCodes = FormBuilder.Radio("Trích xuất toàn bộ mã Code trong Corridor", isChecked: true);
            radAllCodes.CheckedChanged += (s, e) => { if (radAllCodes.Checked) UpdateCodeFilterState(); };

            radSelectedCodes = FormBuilder.Radio("Chỉ trích xuất các mã Code được đánh dấu:", isChecked: false);
            radSelectedCodes.CheckedChanged += (s, e) => { if (radSelectedCodes.Checked) UpdateCodeFilterState(); };

            btnReloadCodes = FormBuilder.ActionButton("🔄 Tải / Làm mới mã", ButtonKind.Normal, 148);
            btnReloadCodes.Click += (s, e) => EnsureCodesLoadedForCurrentCorridor(forceReload: true);

            pnlFilterMode.Controls.Add(radAllCodes, 0, 0);
            pnlFilterMode.Controls.Add(radSelectedCodes, 1, 0);
            pnlFilterMode.Controls.Add(btnReloadCodes, 2, 0);

            tabCodes = new TabControl { Dock = DockStyle.Fill, Enabled = false };
            tabCodes.TabPages.Add(BuildCodeTabPage("Shape Codes", out chkListShapes, out btnSelectAllShapes, out btnDeselectAllShapes));
            tabCodes.TabPages.Add(BuildCodeTabPage("Link Codes", out chkListLinks, out btnSelectAllLinks, out btnDeselectAllLinks));

            tblCodes.Controls.Add(chkExportShapes, 0, 0);
            tblCodes.Controls.Add(chkExportLinks, 0, 1);
            tblCodes.Controls.Add(pnlFilterMode, 0, 2);
            tblCodes.Controls.Add(tabCodes, 0, 3);
            grpCodes.Controls.Add(tblCodes);
            return grpCodes;
        }

        private TabPage BuildCodeTabPage(
            string title,
            out CheckedListBox listBox,
            out WinFormsButton btnSelectAll,
            out WinFormsButton btnDeselectAll)
        {
            var page = new TabPage(title) { Padding = new Padding(8) };
            var tbl = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 2,
                RowCount = 1
            };
            tbl.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            tbl.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));

            var localList = new CheckedListBox
            {
                Dock = DockStyle.Fill,
                CheckOnClick = true,
                IntegralHeight = false
            };
            localList.ItemCheck += (s, e) => QueueValidateForm();

            var pnlActions = new FlowLayoutPanel
            {
                Dock = DockStyle.Fill,
                FlowDirection = FlowDirection.TopDown,
                WrapContents = false,
                AutoSize = true,
                Padding = new Padding(8, 0, 0, 0)
            };

            btnSelectAll = FormBuilder.ActionButton("Chọn tất cả", ButtonKind.Normal, 132);
            btnSelectAll.Margin = new Padding(0, 0, 0, 8);
            btnSelectAll.Click += (s, e) => SetAllChecked(localList, true);

            btnDeselectAll = FormBuilder.ActionButton("Bỏ chọn tất cả", ButtonKind.Normal, 132);
            btnDeselectAll.Margin = Padding.Empty;
            btnDeselectAll.Click += (s, e) => SetAllChecked(localList, false);

            pnlActions.Controls.Add(btnSelectAll);
            pnlActions.Controls.Add(btnDeselectAll);

            tbl.Controls.Add(localList, 0, 0);
            tbl.Controls.Add(pnlActions, 1, 0);
            page.Controls.Add(tbl);

            listBox = localList;
            return page;
        }

        private void InitializeStep2_Property()
        {
            pnlStepProperty = new Panel { Dock = DockStyle.Fill, Visible = false };

            var grpBim = new GroupBox
            {
                Text = "Dữ liệu thuộc tính BIM (Property Sets & Extended Entity Data)",
                Dock = DockStyle.Top,
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                Padding = new Padding(12, 10, 12, 14)
            };

            var tbl = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                AutoSize = true,
                ColumnCount = 1,
                RowCount = 2
            };

            chkAttachXData = FormBuilder.CheckBox(
                "Đính kèm Property Set mặc định (Corridor Shape/Model Info) & Metadata vào 3D Solid",
                isChecked: false);
            chkAttachXData.Font = StandardFonts.Bold;

            var lblBimDesc = new WinFormsLabel
            {
                Text =
                    "• Không tick (Mặc định): Tự động loại bỏ Property Set sinh ra kèm theo các 3D Solid/Body mới xuất; " +
                    "các Property Set sẵn có trên bản vẽ hiện hành vẫn được bảo toàn.\n\n" +
                    "• Có tick: Giữ nguyên các bộ Property Set mặc định của Civil 3D và đính kèm XData (Corridor, Code, EntityType, ExportTime).",
                AutoSize = true,
                MaximumSize = new Size(680, 0),
                ForeColor = Color.DarkSlateGray,
                UseMnemonic = false,
                Margin = new Padding(22, 6, 6, 4)
            };

            tbl.Controls.Add(chkAttachXData, 0, 0);
            tbl.Controls.Add(lblBimDesc, 0, 1);
            grpBim.Controls.Add(tbl);
            pnlStepProperty.Controls.Add(grpBim);
        }

        private void InitializeStep3_Output()
        {
            pnlStepOutput = new Panel { Dock = DockStyle.Fill, Visible = false, AutoScroll = true };

            var grpObjType = new GroupBox
            {
                Text = "Output object type",
                Dock = DockStyle.Top,
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                Padding = new Padding(12, 8, 12, 12)
            };

            cmbObjectType = new WinFormsComboBox
            {
                Dock = DockStyle.Top,
                DropDownStyle = ComboBoxStyle.DropDownList
            };
            cmbObjectType.Items.AddRange(new object[]
            {
                "AutoCAD 3D Solids (based on corridor sampling)",
                "AutoCAD 3D Solids (swept solids)",
                "AutoCAD 3D Bodies"
            });
            cmbObjectType.SelectedIndex = 0;
            cmbObjectType.SelectedIndexChanged += (s, e) => ValidateForm();
            grpObjType.Controls.Add(cmbObjectType);

            var grpDestination = new GroupBox
            {
                Text = "Output destination options",
                Dock = DockStyle.Top,
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                Padding = new Padding(12, 8, 12, 12)
            };

            tblDestination = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                AutoSize = true,
                ColumnCount = 1,
                RowCount = 5
            };
            for (int r = 0; r < 5; r++)
                tblDestination.RowStyles.Add(new RowStyle(SizeType.AutoSize));

            radInsertCurrent = FormBuilder.Radio("Insert into current drawing");
            radInsertCurrent.CheckedChanged += (s, e) => { if (radInsertCurrent.Checked) UpdateDestinationState(); };

            radAddExisting = FormBuilder.Radio("Add to an existing drawing");
            radAddExisting.CheckedChanged += (s, e) => { if (radAddExisting.Checked) UpdateDestinationState(); };

            radAddNew = FormBuilder.Radio("Add to a new drawing", isChecked: true);
            radAddNew.CheckedChanged += (s, e) => { if (radAddNew.Checked) UpdateDestinationState(); };

            pnlDestPath = new Panel
            {
                Dock = DockStyle.Fill,
                Height = 46,
                Padding = new Padding(20, 0, 0, 0)
            };

            btnBrowse = FormBuilder.ActionButton("📂 Chọn file...", ButtonKind.Normal, 128);
            btnBrowse.Dock = DockStyle.Right;
            btnBrowse.Margin = new Padding(8, 2, 0, 2);
            btnBrowse.Click += BtnBrowse_Click;

            var pnlDestTextWrap = new Panel { Dock = DockStyle.Fill, Padding = new Padding(0, 9, 8, 0) };
            txtFilePath = new WinFormsTextBox { Dock = DockStyle.Fill, Font = StandardFonts.Regular };
            txtFilePath.TextChanged += OnFilePathTextChanged;
            pnlDestTextWrap.Controls.Add(txtFilePath);

            pnlDestPath.Controls.Add(pnlDestTextWrap);
            pnlDestPath.Controls.Add(btnBrowse);
            btnBrowse.BringToFront();
            pnlDestTextWrap.SendToBack();

            var pnlExtraFlags = new FlowLayoutPanel
            {
                Dock = DockStyle.Fill,
                AutoSize = true,
                FlowDirection = FlowDirection.LeftToRight,
                WrapContents = true,
                Margin = new Padding(0, 6, 0, 0)
            };

            chkOverwrite = FormBuilder.CheckBox("Ghi đè file nếu đã tồn tại", isChecked: true);
            chkOpenAfterExport = FormBuilder.CheckBox("Mở file sau khi xuất để kiểm tra", isChecked: true);
            chkOpenFolderAfterExport = FormBuilder.CheckBox("Mở thư mục chứa file");
            pnlExtraFlags.Controls.AddRange(new Control[] { chkOverwrite, chkOpenAfterExport, chkOpenFolderAfterExport });

            tblDestination.Controls.Add(radInsertCurrent, 0, 0);
            tblDestination.Controls.Add(radAddExisting, 0, 1);
            tblDestination.Controls.Add(radAddNew, 0, 2);
            tblDestination.Controls.Add(pnlDestPath, 0, 3);
            tblDestination.Controls.Add(pnlExtraFlags, 0, 4);
            grpDestination.Controls.Add(tblDestination);

            pnlStepOutput.Controls.Add(grpDestination);
            pnlStepOutput.Controls.Add(grpObjType);
            grpObjType.SendToBack();
            grpDestination.BringToFront();
        }

        private void LstSteps_DrawItem(object? sender, DrawItemEventArgs e)
        {
            if (e.Index < 0 || e.Index >= lstSteps.Items.Count) return;

            bool isSelected = (e.State & DrawItemState.Selected) == DrawItemState.Selected;
            Color backColor = isSelected ? Color.FromArgb(235, 243, 252) : Color.White;
            Color textColor = isSelected ? Color.FromArgb(0, 120, 215) : Color.FromArgb(0, 102, 204);

            using (var b = new SolidBrush(backColor))
            {
                e.Graphics.FillRectangle(b, e.Bounds);
            }

            string text = lstSteps.Items[e.Index].ToString() ?? string.Empty;
            Font font = isSelected ? StandardFonts.Bold : StandardFonts.Regular;
            if (isSelected)
            {
                using var arrowBrush = new SolidBrush(Color.FromArgb(0, 120, 215));
                float cy = e.Bounds.Top + (e.Bounds.Height / 2f);
                float ax = e.Bounds.Left + 4;
                PointF[] points =
                {
                    new PointF(ax, cy - 5),
                    new PointF(ax + 6, cy),
                    new PointF(ax, cy + 5)
                };
                e.Graphics.FillPolygon(arrowBrush, points);
            }

            TextRenderer.DrawText(
                e.Graphics,
                text,
                font,
                new Rectangle(e.Bounds.Left + 16, e.Bounds.Top, e.Bounds.Width - 20, e.Bounds.Height),
                textColor,
                TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.NoPrefix);

            e.DrawFocusRectangle();
        }

        private void SwitchStep(int index)
        {
            if (index < 0) index = 0;
            if (index > 2) index = 2;

            if (lstSteps.SelectedIndex != index)
                lstSteps.SelectedIndex = index;

            pnlStepCodes.Visible = (index == 0);
            pnlStepProperty.Visible = (index == 1);
            pnlStepOutput.Visible = (index == 2);

            btnPrevious.Enabled = (index > 0);
            btnNext.Enabled = (index < 2);

            lstSteps.Invalidate();
            ValidateForm();
        }

        private void UpdateDestinationState()
        {
            tblDestination.SuspendLayout();
            try
            {
                if (radInsertCurrent.Checked)
                {
                    tblDestination.SetRow(radAddExisting, 1);
                    tblDestination.SetRow(radAddNew, 2);
                    tblDestination.SetRow(pnlDestPath, 3);
                    pnlDestPath.Visible = false;

                    chkOverwrite.Enabled = false;
                    chkOpenAfterExport.Enabled = false;
                    chkOpenFolderAfterExport.Enabled = false;

                    pnlStep1Path.Visible = false;
                    lblStep1CurrentHint.Visible = true;
                }
                else if (radAddExisting.Checked)
                {
                    tblDestination.SetRow(radAddExisting, 1);
                    tblDestination.SetRow(pnlDestPath, 2);
                    tblDestination.SetRow(radAddNew, 3);
                    pnlDestPath.Visible = true;

                    chkOverwrite.Enabled = false;
                    chkOpenAfterExport.Enabled = true;
                    chkOpenFolderAfterExport.Enabled = true;

                    pnlStep1Path.Visible = true;
                    lblStep1CurrentHint.Visible = false;
                }
                else
                {
                    tblDestination.SetRow(radAddExisting, 1);
                    tblDestination.SetRow(radAddNew, 2);
                    tblDestination.SetRow(pnlDestPath, 3);
                    pnlDestPath.Visible = true;

                    chkOverwrite.Enabled = true;
                    chkOpenAfterExport.Enabled = true;
                    chkOpenFolderAfterExport.Enabled = true;

                    pnlStep1Path.Visible = true;
                    lblStep1CurrentHint.Visible = false;
                }
            }
            finally
            {
                tblDestination.ResumeLayout(true);
            }

            ValidateForm();
        }

        private void UpdateCodeFilterState()
        {
            bool filterSelected = radSelectedCodes.Checked;
            tabCodes.Enabled = filterSelected;

            if (_isUpdatingUi) return;

            if (filterSelected)
            {
                EnsureCodesLoadedForCurrentCorridor(forceReload: false);
            }
            else if (cmbCorridor.SelectedItem is ExtractCorridorComboItem item)
            {
                if (!TryGetCachedCodes(_db, item.Id, out _, out _))
                {
                    string hint = item.IsOutOfDate ? " | ⚠ Corridor chưa cập nhật (Out of date)" : string.Empty;
                    lblCorridorInfo.Text =
                        $"Thông tin: {item.BaselineCount} Baseline, {item.RegionCount} Phân đoạn{hint} — " +
                        "Chế độ xuất toàn bộ mã (chọn lọc mã hoặc bấm 'Tải / Làm mới mã' để nạp danh sách).";
                }
                ValidateForm();
            }
            else
            {
                ValidateForm();
            }
        }

        private void ShowHelpDialog()
        {
            MessageBox.Show(
                "LỆNH TRÍCH XUẤT 3D SOLID TỪ CORRIDOR (CTC_Xuat_Solid_Tu_Corridor):\n\n" +
                "1. Codes to Extract:\n" +
                "   • Chọn Corridor nguồn từ danh sách hoặc Pick trực tiếp trên bản vẽ.\n" +
                "   • Mặc định trích xuất toàn bộ mã để mở hộp thoại nhanh tức thì; chọn lọc mã hoặc bấm 'Tải / Làm mới mã' để nạp danh sách Shape/Link Codes.\n" +
                "   • Khi xuất ra file DWG, có thể chọn đường dẫn ngay tại bước này hoặc ở Bước 3.\n\n" +
                "2. Property Data:\n" +
                "   • Tự động tạo Layer theo định dạng <Tên cấu kiện>_<Mã Code> (hoặc <Mã Code>).\n" +
                "   • Không tick (mặc định): dọn Property Set phát sinh trên đối tượng xuất, vẫn giữ nguyên các Property Set sẵn có của bản vẽ.\n" +
                "   • Có tick: giữ Property Set mặc định của Civil 3D và gắn thêm XData (Corridor, Code, EntityType, ExportTime).\n\n" +
                "3. Output Options:\n" +
                "   • Chọn kiểu thực thể: 3D Solids (Sampling), 3D Solids (Swept) hoặc 3D Bodies.\n" +
                "   • Chọn đích đến: chèn vào bản vẽ hiện tại, thêm vào file DWG có sẵn, hoặc lưu ra file DWG mới (mặc định tự động mở file vừa xuất để kiểm tra).",
                "Trợ giúp — Xuất Solid Từ Corridor",
                MessageBoxButtons.OK,
                MessageBoxIcon.Information);
        }
    }
}
