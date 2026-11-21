using System;
using System.Drawing;
using System.Windows.Forms;

using MyFirstProject.Shared.UI;

using WinFormsButton = System.Windows.Forms.Button;
using WinFormsComboBox = System.Windows.Forms.ComboBox;
using WinFormsLabel = System.Windows.Forms.Label;
using WinFormsTextBox = System.Windows.Forms.TextBox;

namespace MyFirstProject.Commands.CTC.BatTatCorridorRegionPolyline
{
    /// <summary>Form lệnh CTC_Bat_Tat_Corridor_Region_Polyline - phần BỐ CỤC.</summary>
    public partial class BatTatCorridorRegionPolylineForm
    {
        private WinFormsComboBox cmbCorridor = null!;
        private WinFormsButton btnPickCorridor = null!;
        private WinFormsTextBox txtPolylineInfo = null!;
        private WinFormsButton btnPickPolyline = null!;
        private WinFormsLabel lblModeInfo = null!;
        private WinFormsLabel lblSummary = null!;
        private CheckBox chkAutoRebuild = null!;
        private WinFormsButton btnApply = null!;
        private WinFormsButton btnCancel = null!;

        private void BuildLayout()
        {
            FormBuilder.ApplyStandardStyle(this, "CTC - Bật Region Corridor trong Polyline", new Size(580, 340));
            Size = new Size(620, 420);
            ToolTip toolTip = FormBuilder.CreateToolTip(this);

            FieldGroup grpInput = BuildInputGroup(toolTip);
            FieldGroup grpResult = BuildResultGroup(toolTip);

            btnApply = FormBuilder.ActionButton("Thực thi", ButtonKind.Primary, 120);
            btnApply.Click += BtnApply_Click;
            btnCancel = FormBuilder.ActionButton("Đóng", ButtonKind.Normal, 95);
            btnCancel.DialogResult = DialogResult.Cancel;

            AcceptButton = btnApply;
            CancelButton = btnCancel;
            FormBuilder.BuildBody(this, FormBuilder.ButtonBar(btnApply, btnCancel), grpInput.Box, grpResult.Box);

            ClientSizeChanged += (_, _) =>
            {
                int w = Math.Max(460, ClientSize.Width - 65);
                lblModeInfo.MaximumSize = new Size(w, 0);
                lblSummary.MaximumSize = new Size(w, 0);
            };
        }

        private FieldGroup BuildInputGroup(ToolTip toolTip)
        {
            cmbCorridor = DrawingComboBoxes.CreateDropDown(260);
            cmbCorridor.AccessibleName = "Danh sách Corridor";
            cmbCorridor.SelectedIndexChanged += (_, _) =>
            {
                if (_isLoading) return;
                _selectedCorridorId = DrawingComboBoxes.GetSelectedId(cmbCorridor);
                AnalyzeCurrentSelection();
            };

            btnPickCorridor = FormBuilder.ActionButton("Chọn...", ButtonKind.Normal, 95);
            btnPickCorridor.AccessibleName = "Chọn Corridor trên bản vẽ";
            btnPickCorridor.Click += BtnPickCorridor_Click;

            txtPolylineInfo = new WinFormsTextBox
            {
                ReadOnly = true,
                BackColor = Color.WhiteSmoke,
                Text = "Chưa chọn Polyline ranh giới",
                AccessibleName = "Thông tin Polyline ranh giới"
            };

            btnPickPolyline = FormBuilder.ActionButton("Chọn...", ButtonKind.Normal, 95);
            btnPickPolyline.AccessibleName = "Chọn Polyline ranh giới trên bản vẽ";
            btnPickPolyline.Click += BtnPickPolyline_Click;

            return new FieldGroup("1. Đối tượng đầu vào", toolTip)
                .AddRow("Corridor:", cmbCorridor, btnPickCorridor, "Chọn Corridor cần lọc bật/tắt Region")
                .AddRow("Polyline ranh giới:", txtPolylineInfo, btnPickPolyline, "Chọn Polyline bao vùng Region cần bật");
        }

        private FieldGroup BuildResultGroup(ToolTip toolTip)
        {
            lblModeInfo = FormBuilder.Label(
                "Chế độ: Chỉ BẬT các Region nằm bên trong hoặc bị Polyline cắt qua; tự động TẮT các Region bên ngoài.");
            lblModeInfo.ForeColor = Color.FromArgb(15, 75, 140);
            lblModeInfo.MaximumSize = new Size(540, 0);
            lblModeInfo.Margin = new Padding(3, 4, 3, 8);

            lblSummary = FormBuilder.Label("Chưa phân tích dữ liệu.", bold: true);
            lblSummary.MinimumSize = new Size(0, 42);
            lblSummary.MaximumSize = new Size(540, 0);
            lblSummary.Margin = new Padding(3, 2, 3, 8);

            chkAutoRebuild = FormBuilder.CheckBox("Tự động Rebuild Corridor sau khi áp dụng", true);
            chkAutoRebuild.AccessibleName = "Tự động Rebuild Corridor";

            return new FieldGroup("2. Kết quả phân tích & Tùy chọn", toolTip)
                .AddFullRow(lblModeInfo)
                .AddFullRow(lblSummary)
                .AddFullRow(chkAutoRebuild, "Cập nhật lại mô hình Corridor ngay sau khi đổi trạng thái Region");
        }
    }
}
