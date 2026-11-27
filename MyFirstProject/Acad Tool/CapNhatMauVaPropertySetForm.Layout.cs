// (C) Copyright 2026 by T27
//
using System;
using System.Drawing;
using System.Windows.Forms;
using MyFirstProject.Shared.UI;
using DrawingColor = System.Drawing.Color;

namespace Civil3DCsharp
{
    public partial class CapNhatMauVaPropertySetForm
    {
        private ToolTip _toolTip = null!;
        private TabControl tabControlMain = null!;
        private TabPage tabMainCoordination = null!;
        private TabPage tabPresetReference = null!;

        // Nhóm 1: Thông tin dự án
        private TextBox txtTenCongTrinh = null!;
        private TextBox txtViTri = null!;
        private TextBox txtNhomCauKien = null!;
        private TextBox txtHangMuc = null!;

        // Nhóm 2: Toolbar & Bảng Layer
        private TextBox txtSearch = null!;
        private CheckBox chkOnlyWithEntities = null!;
        private Button btnPickObject = null!;
        private Button btnAutoMatchAll = null!;
        private Button btnSelectAll = null!;
        private Button btnDeselectAll = null!;
        private Button btnImportExcel = null!;
        private Button btnExportExcel = null!;
        private DataGridView dgvLayers = null!;

        // Nhóm 3: Tùy chọn
        private CheckBox chkUpdateColor = null!;
        private CheckBox chkApplyByLayer = null!;
        private CheckBox chkUpdatePropertySet = null!;
        private CheckBox chkOnlyMissing = null!;

        // Tab 2: Bảng mẫu màu vật liệu
        private Button btnAddPreset = null!;
        private Button btnDeletePreset = null!;
        private Button btnSavePresets = null!;
        private Button btnImportPresetExcel = null!;
        private Button btnExportPresetExcel = null!;
        private Button btnResetPresets = null!;
        private Label lblPresetStats = null!;
        private DataGridView dgvPresets = null!;

        // Footer
        private Label lblSummary = null!;
        private Button btnExecute = null!;
        private Button btnClose = null!;

        private void InitializeComponent()
        {
            SuspendLayout();
            Text = "Cập Nhật Màu & Property Set (ĐƯỜNG GIAO THÔNG)";
            MinimumSize = new Size(980, 600);
            StartPosition = FormStartPosition.CenterScreen;
            Font = StandardFonts.Regular;
            BackColor = DrawingColor.FromArgb(246, 248, 250);
            ShowInTaskbar = false;
            MinimizeBox = false;
            _toolTip = FormBuilder.CreateToolTip(this);

            tabControlMain = new TabControl
            {
                Dock = DockStyle.Fill,
                Font = StandardFonts.Bold,
                Padding = new Point(12, 6)
            };

            tabMainCoordination = new TabPage { Text = "1. Cập nhật Layer & Property Set", BackColor = DrawingColor.White };
            tabPresetReference = new TabPage { Text = "2. Bảng mẫu màu (Cấu kiện / Vật liệu)", BackColor = DrawingColor.White };
            tabControlMain.TabPages.Add(tabMainCoordination);
            tabControlMain.TabPages.Add(tabPresetReference);
            tabControlMain.SelectedIndexChanged += (s, e) =>
            {
                if (tabControlMain.SelectedTab == tabMainCoordination)
                {
                    dgvPresets.EndEdit();
                    SyncGridToPresetsList();
                    SyncPresetsToMainTab();
                }
            };

            BuildTabMainCoordination();
            BuildTabPresetReference();

            var footer = BuildFooter();
            Controls.Add(tabControlMain);
            Controls.Add(footer);

            AcceptButton = btnExecute;
            CancelButton = btnClose;
            AutoScaleDimensions = new SizeF(96F, 96F);
            AutoScaleMode = AutoScaleMode.Dpi;
            FormClosing += CapNhatMauVaPropertySetForm_FormClosing;

            ResumeLayout(false);
            PerformLayout();
            PersistentState.RestoreFormSize(this, _lastFormSize);
        }

        private void BuildTabMainCoordination()
        {
            var layout = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 1,
                RowCount = 3,
                Padding = new Padding(8)
            };
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));

            layout.Controls.Add(BuildProjectInfoGroup(), 0, 0);
            layout.Controls.Add(BuildLayersGroup(), 0, 1);
            layout.Controls.Add(BuildOptionsGroup(), 0, 2);

            tabMainCoordination.Controls.Add(layout);
        }

        private GroupBox BuildProjectInfoGroup()
        {
            var grp = new GroupBox
            {
                Text = "1. Thông tin chung (Property Set)",
                Dock = DockStyle.Fill,
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                Font = StandardFonts.Bold,
                Padding = new Padding(8, 4, 8, 6),
                Margin = new Padding(0, 0, 0, 6)
            };

            var tbl = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                ColumnCount = 4,
                RowCount = 2,
                Font = StandardFonts.Regular
            };
            tbl.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            tbl.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50F));
            tbl.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            tbl.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50F));
            tbl.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            tbl.RowStyles.Add(new RowStyle(SizeType.AutoSize));

            txtTenCongTrinh = new TextBox { Anchor = AnchorStyles.Left | AnchorStyles.Right, Margin = new Padding(4, 4, 12, 4) };
            txtViTri = new TextBox { Anchor = AnchorStyles.Left | AnchorStyles.Right, Margin = new Padding(4, 4, 4, 4) };
            txtNhomCauKien = new TextBox
            {
                Anchor = AnchorStyles.Left | AnchorStyles.Right,
                Margin = new Padding(4, 4, 12, 4),
                Text = CapNhatMauVaPropertySetCmd.FixedComponentGroup,
                ReadOnly = true,
                TabStop = false,
                BackColor = SystemColors.Control
            };
            _toolTip.SetToolTip(txtNhomCauKien, "Nhóm cấu kiện được khóa cứng theo chuẩn CÔNG TRÌNH GIAO THÔNG.");

            txtHangMuc = new TextBox
            {
                Anchor = AnchorStyles.Left | AnchorStyles.Right,
                Margin = new Padding(4, 4, 4, 4),
                Text = _lastHangMuc
            };
            txtHangMuc.TextChanged += TxtHangMuc_TextChanged;

            tbl.Controls.Add(FormBuilder.Label("Tên công trình:"), 0, 0);
            tbl.Controls.Add(txtTenCongTrinh, 1, 0);
            tbl.Controls.Add(FormBuilder.Label("Vị trí:"), 2, 0);
            tbl.Controls.Add(txtViTri, 3, 0);
            tbl.Controls.Add(FormBuilder.Label("Nhóm cấu kiện:"), 0, 1);
            tbl.Controls.Add(txtNhomCauKien, 1, 1);
            tbl.Controls.Add(FormBuilder.Label("Hạng mục mặc định:"), 2, 1);
            tbl.Controls.Add(txtHangMuc, 3, 1);

            grp.Controls.Add(tbl);
            return grp;
        }

        private GroupBox BuildLayersGroup()
        {
            var grp = new GroupBox
            {
                Text = "2. Danh sách Layer, Cấu kiện & Vật liệu",
                Dock = DockStyle.Fill,
                Font = StandardFonts.Bold,
                Padding = new Padding(8, 4, 8, 6),
                Margin = new Padding(0, 0, 0, 6)
            };

            var container = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 1,
                RowCount = 2,
                Font = StandardFonts.Regular
            };
            container.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            container.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            container.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));

            var toolbar = new FlowLayoutPanel
            {
                Dock = DockStyle.Fill,
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                WrapContents = true,
                Margin = new Padding(0, 0, 0, 4)
            };

            var lblSearch = FormBuilder.Label("Tìm:");
            txtSearch = new TextBox { Width = 150, Margin = new Padding(0, 7, 8, 4) };
            txtSearch.TextChanged += (s, e) => FilterLayersGrid();

            chkOnlyWithEntities = FormBuilder.CheckBox("Chỉ Layer có Solid/Surface", _lastOnlyWithEntities);
            chkOnlyWithEntities.Margin = new Padding(3, 8, 10, 4);
            chkOnlyWithEntities.CheckedChanged += (s, e) => FilterLayersGrid();

            btnPickObject = CreateToolbarButton("Pick CAD...", DrawingColor.FromArgb(111, 66, 193));
            btnPickObject.Click += BtnPickObject_Click;

            btnAutoMatchAll = CreateToolbarButton("Nhận diện màu", DrawingColor.FromArgb(25, 135, 84));
            btnAutoMatchAll.Click += BtnAutoMatchAll_Click;
            _toolTip.SetToolTip(btnAutoMatchAll, "Tự động tra màu chuẩn dựa trên cột Tên cấu kiện hoặc Loại vật liệu.");

            btnSelectAll = CreateToolbarButton("Chọn hết", DrawingColor.FromArgb(70, 80, 95));
            btnSelectAll.Click += (s, e) => SetVisibleLayersChecked(true);

            btnDeselectAll = CreateToolbarButton("Bỏ chọn", DrawingColor.FromArgb(108, 117, 125));
            btnDeselectAll.Click += (s, e) => SetVisibleLayersChecked(false);

            btnImportExcel = CreateToolbarButton("Nhập Excel...", DrawingColor.FromArgb(13, 110, 253));
            btnImportExcel.Click += BtnImportExcel_Click;

            btnExportExcel = CreateToolbarButton("Xuất Excel...", DrawingColor.FromArgb(20, 108, 67));
            btnExportExcel.Click += BtnExportExcel_Click;

            toolbar.Controls.AddRange(new Control[]
            {
                lblSearch, txtSearch, chkOnlyWithEntities,
                btnPickObject, btnAutoMatchAll, btnSelectAll, btnDeselectAll, btnImportExcel, btnExportExcel
            });

            BuildLayersDataGrid();
            container.Controls.Add(toolbar, 0, 0);
            container.Controls.Add(dgvLayers, 0, 1);
            grp.Controls.Add(container);
            return grp;
        }

        private void BuildLayersDataGrid()
        {
            dgvLayers = new DataGridView
            {
                Dock = DockStyle.Fill,
                AllowUserToAddRows = false,
                AllowUserToDeleteRows = false,
                AllowUserToResizeRows = false,
                RowHeadersVisible = false,
                SelectionMode = DataGridViewSelectionMode.FullRowSelect,
                AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill,
                EditMode = DataGridViewEditMode.EditOnEnter,
                BackgroundColor = DrawingColor.White,
                BorderStyle = BorderStyle.FixedSingle,
                GridColor = DrawingColor.FromArgb(228, 232, 238),
                RowTemplate = { Height = 28 },
                Font = StandardFonts.Regular,
                EnableHeadersVisualStyles = false
            };

            dgvLayers.ColumnHeadersDefaultCellStyle.BackColor = DrawingColor.FromArgb(238, 242, 248);
            dgvLayers.ColumnHeadersDefaultCellStyle.ForeColor = DrawingColor.FromArgb(20, 35, 60);
            dgvLayers.ColumnHeadersDefaultCellStyle.Font = StandardFonts.Bold;
            dgvLayers.ColumnHeadersHeight = 32;

            dgvLayers.Columns.Add(new DataGridViewCheckBoxColumn
            {
                Name = "colCheck",
                HeaderText = "Chọn",
                AutoSizeMode = DataGridViewAutoSizeColumnMode.None,
                Width = 48
            });
            dgvLayers.Columns.Add(new DataGridViewTextBoxColumn
            {
                Name = "colLayerName",
                HeaderText = "Tên Layer",
                ReadOnly = true,
                FillWeight = 24,
                MinimumWidth = 110
            });
            dgvLayers.Columns.Add(new DataGridViewTextBoxColumn
            {
                Name = "colSolidCount",
                HeaderText = "Đối tượng",
                ReadOnly = true,
                AutoSizeMode = DataGridViewAutoSizeColumnMode.None,
                Width = 85,
                DefaultCellStyle = new DataGridViewCellStyle { Alignment = DataGridViewContentAlignment.MiddleCenter }
            });
            dgvLayers.Columns.Add(new DataGridViewTextBoxColumn
            {
                Name = "colCauKien",
                HeaderText = "Tên cấu kiện",
                FillWeight = 18,
                MinimumWidth = 90
            });
            dgvLayers.Columns.Add(new DataGridViewComboBoxColumn
            {
                Name = "colVatLieu",
                HeaderText = "Loại vật liệu",
                FillWeight = 24,
                MinimumWidth = 140,
                FlatStyle = FlatStyle.Flat,
                DisplayStyle = DataGridViewComboBoxDisplayStyle.DropDownButton
            });
            dgvLayers.Columns.Add(new DataGridViewTextBoxColumn
            {
                Name = "colDoChat",
                HeaderText = "Độ chặt",
                AutoSizeMode = DataGridViewAutoSizeColumnMode.None,
                Width = 70,
                DefaultCellStyle = new DataGridViewCellStyle { Alignment = DataGridViewContentAlignment.MiddleCenter }
            });
            dgvLayers.Columns.Add(new DataGridViewTextBoxColumn
            {
                Name = "colBeDay",
                HeaderText = "Bề dày (m)",
                AutoSizeMode = DataGridViewAutoSizeColumnMode.None,
                Width = 85,
                DefaultCellStyle = new DataGridViewCellStyle
                {
                    Alignment = DataGridViewContentAlignment.MiddleRight,
                    Font = StandardFonts.Bold
                }
            });
            dgvLayers.Columns.Add(new DataGridViewTextBoxColumn
            {
                Name = "colNewColorPreview",
                HeaderText = "Màu mới (Click đổi)",
                ReadOnly = true,
                AutoSizeMode = DataGridViewAutoSizeColumnMode.None,
                Width = 135,
                ToolTipText = "Click để tự chọn màu tùy chỉnh cho Layer"
            });

            dgvLayers.CellPainting += DgvLayers_CellPainting;
            dgvLayers.CellClick += DgvLayers_CellClick;
            dgvLayers.EditingControlShowing += DgvLayers_EditingControlShowing;
            dgvLayers.CellValidating += DgvLayers_CellValidating;
            dgvLayers.CellValueChanged += DgvLayers_CellValueChanged;
            dgvLayers.DataError += (s, e) => e.ThrowException = false;
            dgvLayers.CurrentCellDirtyStateChanged += (s, e) =>
            {
                if (dgvLayers.IsCurrentCellDirty && dgvLayers.CurrentCell is DataGridViewCheckBoxCell)
                    dgvLayers.CommitEdit(DataGridViewDataErrorContexts.Commit);
            };
        }

        private GroupBox BuildOptionsGroup()
        {
            var grp = new GroupBox
            {
                Text = "3. Tùy chọn",
                Dock = DockStyle.Fill,
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                Font = StandardFonts.Bold,
                Padding = new Padding(8, 2, 8, 4),
                Margin = new Padding(0)
            };

            var flow = new FlowLayoutPanel
            {
                Dock = DockStyle.Fill,
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                WrapContents = true,
                Font = StandardFonts.Regular
            };

            chkUpdateColor = FormBuilder.CheckBox("Đổi màu Layer", _lastUpdateColor);
            chkApplyByLayer = FormBuilder.CheckBox("Đưa đối tượng về ByLayer", _lastApplyByLayer);
            chkUpdatePropertySet = FormBuilder.CheckBox("Cập nhật Property Set", _lastUpdatePropertySet);
            chkOnlyMissing = FormBuilder.CheckBox("Chỉ điền thuộc tính còn thiếu", _lastOnlyMissing);

            _toolTip.SetToolTip(chkApplyByLayer, "Đưa màu, Material, Transparency về ByLayer và làm sạch màu mặt (Face Color) của 3D Solid.");
            _toolTip.SetToolTip(chkOnlyMissing, "Bảo toàn các thuộc tính đã có dữ liệu trên đối tượng (trừ Nhóm cấu kiện luôn khóa cứng).");

            flow.Controls.AddRange(new Control[]
            {
                chkUpdateColor, chkApplyByLayer, chkUpdatePropertySet, chkOnlyMissing
            });
            grp.Controls.Add(flow);
            return grp;
        }

        private void BuildTabPresetReference()
        {
            var layout = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 1,
                RowCount = 2,
                Padding = new Padding(8),
                Font = StandardFonts.Regular
            };
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));

            var toolbar = new FlowLayoutPanel
            {
                Dock = DockStyle.Fill,
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                WrapContents = true,
                Margin = new Padding(0, 0, 0, 6)
            };

            btnAddPreset = CreateToolbarButton("+ Thêm mẫu", DrawingColor.FromArgb(25, 135, 84));
            btnAddPreset.Click += BtnAddPreset_Click;

            btnDeletePreset = CreateToolbarButton("Xóa mẫu", DrawingColor.FromArgb(220, 53, 69));
            btnDeletePreset.Click += BtnDeletePreset_Click;

            btnSavePresets = CreateToolbarButton("Lưu bảng mẫu", DrawingColor.FromArgb(13, 110, 253));
            btnSavePresets.Click += BtnSavePresets_Click;

            btnImportPresetExcel = CreateToolbarButton("Nạp từ Excel...", DrawingColor.FromArgb(10, 88, 202));
            btnImportPresetExcel.Click += BtnImportPresetExcel_Click;

            btnExportPresetExcel = CreateToolbarButton("Xuất Excel...", DrawingColor.FromArgb(20, 108, 67));
            btnExportPresetExcel.Click += BtnExportPresetExcel_Click;

            btnResetPresets = CreateToolbarButton("Khôi phục mặc định", DrawingColor.FromArgb(108, 117, 125));
            btnResetPresets.Click += BtnResetPresets_Click;

            lblPresetStats = FormBuilder.Label("0 mẫu", bold: true);
            lblPresetStats.Margin = new Padding(8, 10, 4, 4);

            toolbar.Controls.AddRange(new Control[]
            {
                btnAddPreset, btnDeletePreset, btnSavePresets,
                btnImportPresetExcel, btnExportPresetExcel, btnResetPresets, lblPresetStats
            });

            dgvPresets = new DataGridView
            {
                Dock = DockStyle.Fill,
                AllowUserToAddRows = false,
                AllowUserToDeleteRows = false,
                AllowUserToResizeRows = false,
                RowHeadersVisible = false,
                SelectionMode = DataGridViewSelectionMode.FullRowSelect,
                AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill,
                BackgroundColor = DrawingColor.White,
                BorderStyle = BorderStyle.FixedSingle,
                GridColor = DrawingColor.FromArgb(228, 232, 238),
                RowTemplate = { Height = 28 },
                Font = StandardFonts.Regular,
                EnableHeadersVisualStyles = false
            };

            dgvPresets.ColumnHeadersDefaultCellStyle.BackColor = DrawingColor.FromArgb(238, 242, 248);
            dgvPresets.ColumnHeadersDefaultCellStyle.ForeColor = DrawingColor.FromArgb(20, 35, 60);
            dgvPresets.ColumnHeadersDefaultCellStyle.Font = StandardFonts.Bold;
            dgvPresets.ColumnHeadersHeight = 32;

            dgvPresets.Columns.Add(new DataGridViewTextBoxColumn { Name = "colPCode", HeaderText = "Mã Mẫu", AutoSizeMode = DataGridViewAutoSizeColumnMode.None, Width = 70 });
            dgvPresets.Columns.Add(new DataGridViewTextBoxColumn { Name = "colPGroup", HeaderText = "Hạng Mục", FillWeight = 22 });
            dgvPresets.Columns.Add(new DataGridViewTextBoxColumn { Name = "colPMaterial", HeaderText = "Cấu Kiện / Vật Liệu", FillWeight = 28 });
            dgvPresets.Columns.Add(new DataGridViewTextBoxColumn { Name = "colPColor", HeaderText = "Màu", ReadOnly = true, AutoSizeMode = DataGridViewAutoSizeColumnMode.None, Width = 70 });
            dgvPresets.Columns.Add(new DataGridViewTextBoxColumn { Name = "colPRgb", HeaderText = "RGB", ReadOnly = true, AutoSizeMode = DataGridViewAutoSizeColumnMode.None, Width = 105 });
            dgvPresets.Columns.Add(new DataGridViewTextBoxColumn { Name = "colPHex", HeaderText = "Mã HEX", AutoSizeMode = DataGridViewAutoSizeColumnMode.None, Width = 95 });
            dgvPresets.Columns.Add(new DataGridViewTextBoxColumn { Name = "colPKeywords", HeaderText = "Từ Khóa Nhận Diện Tự Động", FillWeight = 30 });

            dgvPresets.CellPainting += DgvPresets_CellPainting;
            dgvPresets.CellClick += DgvPresets_CellClick;
            dgvPresets.CellDoubleClick += DgvPresets_CellDoubleClick;
            dgvPresets.CellValueChanged += DgvPresets_CellValueChanged;

            layout.Controls.Add(toolbar, 0, 0);
            layout.Controls.Add(dgvPresets, 0, 1);
            tabPresetReference.Controls.Add(layout);
        }

        private Control BuildFooter()
        {
            var footer = new TableLayoutPanel
            {
                Dock = DockStyle.Bottom,
                ColumnCount = 3,
                RowCount = 1,
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                Padding = new Padding(8, 4, 8, 8),
                BackColor = DrawingColor.FromArgb(246, 248, 250)
            };
            footer.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            footer.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            footer.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));

            lblSummary = FormBuilder.Label("Đang tải...", bold: true);
            lblSummary.ForeColor = DrawingColor.FromArgb(10, 65, 130);
            lblSummary.Margin = new Padding(2, 12, 8, 4);

            btnExecute = FormBuilder.ActionButton("Cập nhật ngay", ButtonKind.Primary, 160);
            btnExecute.Click += BtnExecute_Click;

            btnClose = FormBuilder.ActionButton("Đóng", ButtonKind.Normal, 100);
            btnClose.Click += (s, e) => Close();

            footer.Controls.Add(lblSummary, 0, 0);
            footer.Controls.Add(btnExecute, 1, 0);
            footer.Controls.Add(btnClose, 2, 0);
            return footer;
        }

        private static Button CreateToolbarButton(string text, DrawingColor bgColor)
        {
            var btn = new Button
            {
                Text = text,
                UseMnemonic = false,
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowOnly,
                Height = 36,
                MinimumSize = new Size(76, 36),
                Padding = new Padding(8, 0, 8, 0),
                Margin = new Padding(3, 2, 3, 2),
                BackColor = bgColor,
                ForeColor = DrawingColor.White,
                FlatStyle = FlatStyle.Flat,
                Font = StandardFonts.Regular,
                Cursor = Cursors.Hand
            };
            btn.FlatAppearance.BorderSize = 0;
            return btn;
        }

        private void DgvLayers_CellPainting(object? sender, DataGridViewCellPaintingEventArgs e)
        {
            if (e.RowIndex < 0 || e.ColumnIndex < 0) return;
            if (dgvLayers.Columns[e.ColumnIndex].Name != "colNewColorPreview") return;

            e.PaintBackground(e.ClipBounds, true);
            if (dgvLayers.Rows[e.RowIndex].Tag is LayerBimRowModel model)
            {
                if (model.NewColor.HasValue)
                {
                    var swatch = new Rectangle(e.CellBounds.X + 6, e.CellBounds.Y + 4, 28, Math.Max(10, e.CellBounds.Height - 8));
                    using (var brush = new SolidBrush(model.NewColor.Value))
                    using (var pen = new Pen(DrawingColor.FromArgb(90, 90, 90), 1))
                    {
                        e.Graphics.FillRectangle(brush, swatch);
                        e.Graphics.DrawRectangle(pen, swatch);
                    }

                    var textRect = new Rectangle(e.CellBounds.X + 38, e.CellBounds.Y, Math.Max(0, e.CellBounds.Width - 40), e.CellBounds.Height);
                    string rgbLabel = $"{model.NewR},{model.NewG},{model.NewB}";
                    TextRenderer.DrawText(e.Graphics, rgbLabel, StandardFonts.Small, textRect,
                        e.CellStyle.ForeColor, TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.NoPrefix);
                }
                else
                {
                    TextRenderer.DrawText(e.Graphics, "Giữ nguyên", StandardFonts.Small, e.CellBounds,
                        SystemColors.GrayText, TextFormatFlags.VerticalCenter | TextFormatFlags.HorizontalCenter | TextFormatFlags.NoPrefix);
                }
            }
            e.Handled = true;
        }

        private void DgvPresets_CellPainting(object? sender, DataGridViewCellPaintingEventArgs e)
        {
            if (e.RowIndex < 0 || e.ColumnIndex < 0) return;
            if (dgvPresets.Columns[e.ColumnIndex].Name != "colPColor") return;

            e.PaintBackground(e.ClipBounds, true);
            if (dgvPresets.Rows[e.RowIndex].Tag is BimStandardPreset preset)
            {
                var rect = new Rectangle(e.CellBounds.X + 6, e.CellBounds.Y + 4, Math.Max(12, e.CellBounds.Width - 12), Math.Max(10, e.CellBounds.Height - 8));
                using var brush = new SolidBrush(preset.DrawingColor);
                using var pen = new Pen(DrawingColor.FromArgb(90, 90, 90), 1);
                e.Graphics.FillRectangle(brush, rect);
                e.Graphics.DrawRectangle(pen, rect);
            }
            e.Handled = true;
        }
    }
}
