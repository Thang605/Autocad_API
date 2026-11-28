using System;
using System.Drawing;
using System.Windows.Forms;

using MyFirstProject.Shared.UI;

using WinFormsButton = System.Windows.Forms.Button;
using WinFormsComboBox = System.Windows.Forms.ComboBox;
using WinFormsLabel = System.Windows.Forms.Label;
using WinFormsTextBox = System.Windows.Forms.TextBox;

namespace MyFirstProject.Commands.AT.KiemTraPropertySet
{
    /// <summary>
    /// Form lệnh AT_Kiem_Tra_Property_Set_Giong_Nhau - phần BỐ CỤC chính.
    /// </summary>
    public partial class KiemTraPropertySetForm
    {
        private const int MainPanelMinWidth = 480;
        private const int ResultsPanelMinWidth = 480;

        private SplitContainer splitMain = null!;
        private SplitContainer splitResults = null!;

        private WinFormsComboBox cboScope = null!;
        private WinFormsLabel lblSourceSummary = null!;
        private WinFormsButton btnPickSource = null!;
        private WinFormsComboBox cboLayerFilter = null!;
        private WinFormsComboBox cboEntityTypeFilter = null!;
        private WinFormsComboBox cboCheckMode = null!;
        private WinFormsLabel lblSampleSummary = null!;
        private WinFormsButton btnPickSample = null!;

        private WinFormsComboBox cboCompareLevel = null!;
        private CheckedListBox clbPropertySets = null!;
        private CheckedListBox clbProperties = null!;

        private CheckBox chkIgnoreCase = null!;
        private CheckBox chkTrimWhitespace = null!;
        private CheckBox chkIgnoreAutoProps = null!;
        private CheckBox chkIncludeWithoutPs = null!;
        private NumericUpDown nudTolerance = null!;
        private CheckBox chkZoomOnSelectClose = null!;

        private Panel pnlBanner = null!;
        private WinFormsLabel lblBannerTitle = null!;
        private WinFormsLabel lblBannerSub = null!;
        private WinFormsComboBox cboResultFilter = null!;
        private WinFormsTextBox txtSearch = null!;
        private DataGridView dgvGroups = null!;
        private TabControl tabDetails = null!;
        private DataGridView dgvProperties = null!;
        private DataGridView dgvEntities = null!;

        private WinFormsButton btnCheck = null!;
        private WinFormsButton btnZoom = null!;
        private WinFormsButton btnSelectAndClose = null!;
        private WinFormsButton btnExportExcel = null!;
        private WinFormsButton btnClose = null!;

        private void BuildLayout()
        {
            FormBuilder.ApplyStandardStyle(this, "Kiểm tra đối tượng có Property Set giống nhau", new Size(1040, 660));
            Size = new Size(1160, 740);
            ToolTip toolTip = FormBuilder.CreateToolTip(this);

            splitMain = new SplitContainer
            {
                Dock = DockStyle.Fill,
                Orientation = Orientation.Vertical,
                FixedPanel = FixedPanel.Panel1,
                SplitterWidth = 6,
                Panel1MinSize = 0,
                Panel2MinSize = 0
            };

            var leftScroll = new Panel
            {
                Dock = DockStyle.Fill,
                AutoScroll = true,
                Padding = new Padding(0, 0, 6, 0)
            };

            FieldGroup grpScope = BuildScopeGroup(toolTip);
            FieldGroup grpCriteria = BuildCriteriaGroup(toolTip);
            FieldGroup grpOptions = BuildOptionsGroup(toolTip);

            // Dock = Top xếp từ dưới lên theo thứ tự Add nên add ngược để grpScope ở trên cùng.
            leftScroll.Controls.Add(grpOptions.Box);
            leftScroll.Controls.Add(grpCriteria.Box);
            leftScroll.Controls.Add(grpScope.Box);
            splitMain.Panel1.Controls.Add(leftScroll);

            Control rightPanel = BuildResultsArea(toolTip);
            rightPanel.Dock = DockStyle.Fill;
            splitMain.Panel2.Controls.Add(rightPanel);

            btnCheck = FormBuilder.ActionButton("Kiểm tra ngay", ButtonKind.Primary, 145);
            btnCheck.Click += (_, _) => RunCheck();

            btnZoom = FormBuilder.ActionButton("Zoom xem", ButtonKind.Normal, 115);
            btnZoom.Click += BtnZoom_Click;
            btnZoom.Enabled = false;

            btnSelectAndClose = FormBuilder.ActionButton("Chọn trên CAD & Đóng", ButtonKind.Normal, 185);
            btnSelectAndClose.Click += BtnSelectAndClose_Click;
            btnSelectAndClose.Enabled = false;

            btnExportExcel = FormBuilder.ActionButton("Xuất Excel...", ButtonKind.Normal, 125);
            btnExportExcel.Click += BtnExportExcel_Click;
            btnExportExcel.Enabled = false;

            btnClose = FormBuilder.ActionButton("Đóng", ButtonKind.Normal, 100);
            btnClose.DialogResult = DialogResult.Cancel;

            AcceptButton = btnCheck;
            CancelButton = btnClose;

            FlowLayoutPanel buttonBar = FormBuilder.ButtonBar(btnCheck, btnZoom, btnSelectAndClose, btnExportExcel, btnClose);

            Controls.Add(splitMain);
            Controls.Add(buttonBar);

            AutoScaleDimensions = new SizeF(96F, 96F);
            AutoScaleMode = AutoScaleMode.Dpi;
            ResumeLayout(false);
            PerformLayout();
        }

        private void ApplyPendingSplitters()
        {
            ConfigureSplitterSafe(splitMain, LogicalToDeviceUnits(MainPanelMinWidth),
                LogicalToDeviceUnits(ResultsPanelMinWidth), LogicalToDeviceUnits(_pendingMainSplitter));
            ConfigureSplitterSafe(splitResults, LogicalToDeviceUnits(130),
                LogicalToDeviceUnits(150), LogicalToDeviceUnits(_pendingResultSplitter));
        }

        private static void ConfigureSplitterSafe(SplitContainer splitter, int panel1Min, int panel2Min, int desiredDistance)
        {
            int total = splitter.Orientation == Orientation.Vertical ? splitter.Width : splitter.Height;
            int usable = total - splitter.SplitterWidth;
            if (usable <= 40) return;

            int safeMin1 = panel1Min;
            int safeMin2 = panel2Min;
            int minimumTotal = panel1Min + panel2Min;
            // Keep the requested minimums whenever the laid-out container can fit them.
            // Only relax them proportionally during a genuinely smaller layout pass.
            if (usable < minimumTotal)
            {
                safeMin1 = (int)((long)usable * panel1Min / minimumTotal);
                safeMin2 = usable - safeMin1;
            }
            int maxDistance = usable - safeMin2;

            splitter.Panel1MinSize = 0;
            splitter.Panel2MinSize = 0;
            splitter.SplitterDistance = Math.Max(safeMin1, Math.Min(maxDistance, desiredDistance));
            splitter.Panel1MinSize = safeMin1;
            splitter.Panel2MinSize = safeMin2;
        }
    }
}
