using System.Drawing;
using System.Windows.Forms;

using MyFirstProject.Shared.UI;

using ColumnStyle = System.Windows.Forms.ColumnStyle;
using FlowDirection = System.Windows.Forms.FlowDirection;
using Size = System.Drawing.Size;
using WinFormsButton = System.Windows.Forms.Button;
using WinFormsComboBox = System.Windows.Forms.ComboBox;
using WinFormsLabel = System.Windows.Forms.Label;
using WinFormsTextBox = System.Windows.Forms.TextBox;

namespace MyFirstProject.Commands.CTC.TaoCorridorTheoCauKien
{
    public partial class TaoCorridorTheoCauKienForm
    {
        private void BuildLayout()
        {
            SuspendLayout();
            Text = "CTC_Tao_Corridor_Theo_Cau_Kien — Corridor cấu kiện (chung Mặt cắt & Target)";
            Font = StandardFonts.Regular;
            StartPosition = FormStartPosition.CenterScreen;
            FormBorderStyle = FormBorderStyle.Sizable;
            MinimizeBox = false;
            MaximizeBox = true;
            ShowInTaskbar = false;
            MinimumSize = new Size(760, 600);
            _toolTip = FormBuilder.CreateToolTip(this);
            FormClosing += (s, e) => SaveCurrentSettings();

            var main = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 4, Padding = new Padding(10, 8, 10, 8) };
            main.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            main.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            main.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            main.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
            main.RowStyles.Add(new RowStyle(SizeType.AutoSize));

            main.Controls.Add(BuildCorridorGroup(), 0, 0);
            main.Controls.Add(BuildCommonGroup(), 0, 1);
            main.Controls.Add(BuildBaselineGroup(), 0, 2);
            main.Controls.Add(BuildFooter(), 0, 3);

            Controls.Add(main);
            AcceptButton = btnExecute;
            CancelButton = btnCancel;
            AutoScaleDimensions = new SizeF(96F, 96F);
            AutoScaleMode = AutoScaleMode.Dpi;
            ResumeLayout(false);
            PerformLayout();

            PersistentState.RestoreFormSize(this, _lastFormSize);
        }

        private GroupBox BuildCorridorGroup()
        {
            cmbCorridor = new WinFormsComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 320, AccessibleName = "Corridor" };
            cmbCorridor.Items.Add(NewCorridorItem);
            foreach (var c in _corridorList) cmbCorridor.Items.Add(c.Name);
            cmbCorridor.SelectedIndex = 0;
            cmbCorridor.SelectedIndexChanged += (s, e) => { if (!_suppressEvents) OnCorridorChanged(applyCorridorSettings: true); };

            btnPickCorridor = FormBuilder.ActionButton("Pick Corridor...", ButtonKind.Normal, 130);
            btnPickCorridor.Click += BtnPickCorridor_Click;

            txtNewName = new WinFormsTextBox { Text = "COR_CauKien", AccessibleName = "Tên Corridor mới" };
            txtNewName.TextChanged += (s, e) => UpdateUiState();

            var grp = new FieldGroup("1. Corridor", _toolTip)
                .AddRow("Corridor:", cmbCorridor, btnPickCorridor, "Chọn Corridor có sẵn để cập nhật, hoặc <Tạo Corridor mới>.")
                .AddRow("Tên Corridor mới:", txtNewName, null, "Chỉ dùng khi chọn <Tạo Corridor mới>.");
            grp.Box.Dock = DockStyle.Fill;
            return grp.Box;
        }

        private GroupBox BuildCommonGroup()
        {
            cmbAssembly = new WinFormsComboBox { DropDownStyle = ComboBoxStyle.DropDownList, AccessibleName = "Mặt cắt chung" };
            foreach (var a in _assemblyList) cmbAssembly.Items.Add(a.Name);
            if (cmbAssembly.Items.Count > 0) cmbAssembly.SelectedIndex = 0;

            btnPickAssembly = FormBuilder.ActionButton("Pick Assembly...", ButtonKind.Normal, 130);
            btnPickAssembly.Click += BtnPickAssembly_Click;

            cmbSurface = new WinFormsComboBox { DropDownStyle = ComboBoxStyle.DropDownList, AccessibleName = "Bề mặt target" };
            cmbSurface.Items.Add(SurfaceNoneItem);
            foreach (var s in _surfaceList) cmbSurface.Items.Add(s.Name);
            int egIdx = _surfaceList.FindIndex(x => x.Name.Contains("EG", System.StringComparison.OrdinalIgnoreCase) ||
                                                    x.Name.Contains("TN", System.StringComparison.OrdinalIgnoreCase));
            cmbSurface.SelectedIndex = egIdx >= 0 ? egIdx + 1 : 0;

            lblOffsetTargets = FormBuilder.Label("(Không có)");
            btnPickOffsetTargets = FormBuilder.ActionButton("Chọn...", ButtonKind.Normal, 90);
            btnPickOffsetTargets.Click += BtnPickOffsetTargets_Click;
            btnClearOffsetTargets = FormBuilder.ActionButton("Xóa", ButtonKind.Normal, 70);
            btnClearOffsetTargets.Click += (s, e) => SetOffsetTargets(new Autodesk.AutoCAD.DatabaseServices.ObjectId[0]);

            numFreqTangent = FormBuilder.Number(1m, 200m, 10m, 1, 1m);
            numFreqTangent.Width = 70;
            numFreqTangent.AccessibleName = "Bước cọc đoạn thẳng (m)";
            numFreqCurve = FormBuilder.Number(0.5m, 200m, 5m, 1, 0.5m);
            numFreqCurve.Width = 70;
            numFreqCurve.AccessibleName = "Bước cọc đoạn cong (m)";

            var grp = new FieldGroup("2. Mặt cắt & Target chung cho cả Corridor", _toolTip)
                .AddRow("Mặt cắt (Assembly):", cmbAssembly, btnPickAssembly, "Mọi Region của Corridor dùng chung Mặt cắt này.")
                .AddRow("Bề mặt target:", cmbSurface, null, "Gán cho mọi Target kiểu Surface của Mặt cắt.")
                .AddRow("Target mở rộng / cao độ:", lblOffsetTargets, Flow(btnPickOffsetTargets, btnClearOffsetTargets),
                    "Không bắt buộc. Alignment / FeatureLine / Polyline / Profile dùng làm Target Offset, Width, Elevation.")
                .AddRow("Bước cọc thẳng / cong (m):", Flow(numFreqTangent, numFreqCurve));
            grp.Box.Dock = DockStyle.Fill;
            return grp.Box;
        }

        private GroupBox BuildBaselineGroup()
        {
            var grp = new GroupBox
            {
                Text = "3. Đường cơ sở (FeatureLine / Alignment có Profile)",
                Dock = DockStyle.Fill,
                Font = StandardFonts.Bold,
                Padding = new Padding(10, 6, 10, 8),
                Margin = new Padding(0, 0, 0, 6)
            };

            var layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2, Font = StandardFonts.Regular };
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));

            dgvBaselines = BuildBaselineGrid();

            btnAddFeatureLines = FormBuilder.ActionButton("+ FeatureLine...", ButtonKind.Normal, 140);
            btnAddFeatureLines.Click += BtnAddFeatureLines_Click;
            btnAddAlignments = FormBuilder.ActionButton("+ Alignment...", ButtonKind.Normal, 140);
            btnAddAlignments.Click += BtnAddAlignments_Click;
            btnZoomRows = FormBuilder.ActionButton("Zoom", ButtonKind.Normal, 90);
            btnZoomRows.Click += BtnZoomRows_Click;
            btnRemoveRows = FormBuilder.ActionButton("Xóa dòng", ButtonKind.Danger, 110);
            btnRemoveRows.Click += BtnRemoveRows_Click;

            _toolTip.SetToolTip(btnRemoveRows, "Dòng 'Đã có' bị xóa sẽ gỡ Baseline đó khỏi Corridor khi bấm Thực hiện.");

            var bar = Flow(btnAddFeatureLines, btnAddAlignments, btnZoomRows, btnRemoveRows);
            bar.Dock = DockStyle.Fill;

            layout.Controls.Add(dgvBaselines, 0, 0);
            layout.Controls.Add(bar, 0, 1);
            grp.Controls.Add(layout);
            return grp;
        }

        private DataGridView BuildBaselineGrid()
        {
            var dgv = new DataGridView
            {
                Dock = DockStyle.Fill,
                AllowUserToAddRows = false,
                AllowUserToDeleteRows = false,
                AllowUserToResizeRows = false,
                RowHeadersVisible = false,
                SelectionMode = DataGridViewSelectionMode.FullRowSelect,
                MultiSelect = true,
                AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill,
                BackgroundColor = SystemColors.Window,
                EditMode = DataGridViewEditMode.EditOnEnter,
                AccessibleName = "Danh sách đường cơ sở"
            };

            dgv.Columns.Add(new DataGridViewTextBoxColumn { Name = "colType", HeaderText = "Loại", ReadOnly = true, FillWeight = 18 });
            dgv.Columns.Add(new DataGridViewTextBoxColumn { Name = "colName", HeaderText = "Tên", ReadOnly = true, FillWeight = 42 });
            dgv.Columns.Add(new DataGridViewComboBoxColumn
            {
                Name = "colProfile",
                HeaderText = "Profile (Trắc dọc)",
                FillWeight = 28,
                FlatStyle = FlatStyle.Flat,
                DisplayStyle = DataGridViewComboBoxDisplayStyle.DropDownButton
            });
            dgv.Columns.Add(new DataGridViewTextBoxColumn { Name = "colStatus", HeaderText = "Trạng thái", ReadOnly = true, FillWeight = 14 });

            dgv.CurrentCellDirtyStateChanged += (s, e) =>
            {
                if (dgv.IsCurrentCellDirty && dgv.CurrentCell is DataGridViewComboBoxCell)
                    dgv.CommitEdit(DataGridViewDataErrorContexts.Commit);
            };
            dgv.CellValueChanged += DgvBaselines_CellValueChanged;
            dgv.DataError += (s, e) => e.ThrowException = false;
            return dgv;
        }

        private Control BuildFooter()
        {
            var footer = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 3, RowCount = 1, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink };
            footer.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            footer.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            footer.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));

            lblSummary = new WinFormsLabel
            {
                AutoSize = true,
                Font = StandardFonts.Bold,
                ForeColor = Color.FromArgb(0, 100, 60),
                UseMnemonic = false,
                Anchor = AnchorStyles.Left,
                Margin = new Padding(2, 10, 8, 0)
            };

            btnExecute = FormBuilder.ActionButton("🏗 Tạo Corridor", ButtonKind.Primary, 190);
            btnExecute.Click += BtnExecute_Click;
            btnCancel = FormBuilder.ActionButton("Đóng", ButtonKind.Normal, 100);
            btnCancel.Click += (s, e) => { FormAccepted = false; DialogResult = DialogResult.Cancel; Close(); };

            footer.Controls.Add(lblSummary, 0, 0);
            footer.Controls.Add(btnExecute, 1, 0);
            footer.Controls.Add(btnCancel, 2, 0);
            return footer;
        }

        private static FlowLayoutPanel Flow(params Control[] controls)
        {
            var pnl = new FlowLayoutPanel
            {
                FlowDirection = FlowDirection.LeftToRight,
                WrapContents = false,
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                Margin = new Padding(0)
            };
            pnl.Controls.AddRange(controls);
            return pnl;
        }
    }
}
