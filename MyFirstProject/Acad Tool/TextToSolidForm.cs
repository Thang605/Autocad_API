// (C) Copyright 2015 by  
//
using System;
using System.Drawing;
using System.Windows.Forms;
using MyFirstProject.Shared.UI;
using WinFormsButton = System.Windows.Forms.Button;
using WinFormsLabel = System.Windows.Forms.Label;
using AcadColor = Autodesk.AutoCAD.Colors.Color;

namespace Civil3DCsharp
{
    /// <summary>
    /// Form cấu hình cho lệnh AT_TextToSolid
    /// </summary>
    public class TextToSolidForm : Form
    {
        #region Persistent State
        private static bool _lastCreate3DSolid = false;
        private static decimal _lastExtrusionHeight = 1.0m;
        private static bool _lastUseCustomColor = false;
        private static Color _lastColor = Color.Red;
        private static Size _lastFormSize = Size.Empty;
        #endregion

        #region UI Controls
        private ToolTip _toolTip = null!;
        private WinFormsLabel lblInfo = null!;
        private WinFormsLabel lblNote = null!;
        private RadioButton rbHatch = null!;
        private RadioButton rb3DSolid = null!;
        private NumericUpDown nudExtrusionHeight = null!;
        private CheckBox chkUseCustomColor = null!;
        private WinFormsButton btnSelectColor = null!;
        private Panel pnlColorPreview = null!;
        private WinFormsButton btnOK = null!;
        private WinFormsButton btnCancel = null!;
        #endregion

        #region Public Properties
        public int SelectedTextCount { get; set; } = 0;
        public bool DeleteOriginalText => true; // TXTEXP always replaces
        public bool UseCustomColor => chkUseCustomColor?.Checked ?? false;
        public AcadColor? SolidColor { get; private set; }
        public bool Create3DSolid => rb3DSolid?.Checked ?? false;
        public double ExtrusionHeight => nudExtrusionHeight != null && nudExtrusionHeight.Value > 0m
            ? (double)nudExtrusionHeight.Value
            : 1.0;
        #endregion

        private Color _selectedColor = Color.Red;

        public TextToSolidForm()
        {
            InitializeComponent();
            RestoreLastSettings();
        }

        private void InitializeComponent()
        {
            FormBuilder.ApplyStandardStyle(this, "AT_TextToSolid - Chuyển Text thành Solid", new Size(540, 440));
            _toolTip = FormBuilder.CreateToolTip(this);

            // 1. Nhóm thông tin
            lblInfo = FormBuilder.Label("Cấu hình chuyển đổi Text thành Solid", bold: true);
            lblInfo.ForeColor = Color.DarkBlue;
            FormBuilder.SetAccessible(lblInfo, "Số lượng Text đã chọn");

            lblNote = FormBuilder.Label(
                "Hỗ trợ chọn và xử lý hàng loạt nhiều Text/MText cùng lúc.\n" +
                "Tự động xử lý chữ rỗng ruột (O, A, B, 8...) và giữ nguyên Layer/Color.");
            lblNote.Font = StandardFonts.Small;
            lblNote.ForeColor = Color.DarkSlateGray;

            var grpInfo = new FieldGroup("1. Thông tin đối tượng", _toolTip)
                .AddFullRow(lblInfo)
                .AddFullRow(lblNote);

            // 2. Nhóm loại output
            rbHatch = FormBuilder.Radio("Solid Hatch (2D)", isChecked: true);
            FormBuilder.SetAccessible(rbHatch, "Xuất Solid Hatch 2D");

            rb3DSolid = FormBuilder.Radio("3D Solid", isChecked: false);
            rb3DSolid.CheckedChanged += Rb3DSolid_CheckedChanged;
            FormBuilder.SetAccessible(rb3DSolid, "Xuất 3D Solid");

            var outputPanel = new FlowLayoutPanel
            {
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                WrapContents = false,
                Margin = new Padding(0)
            };
            outputPanel.Controls.Add(rbHatch);
            outputPanel.Controls.Add(rb3DSolid);

            nudExtrusionHeight = FormBuilder.Number(0.01m, 100000m, 1.0m, decimalPlaces: 2, increment: 0.5m);
            nudExtrusionHeight.Enabled = false;
            FormBuilder.SetAccessible(nudExtrusionHeight, "Chiều cao extrude 3D Solid");

            var grpOutput = new FieldGroup("2. Loại đối tượng xuất", _toolTip)
                .AddRow("Loại output:", outputPanel, tooltip: "Chọn tạo Solid Hatch 2D hoặc khối 3D Solid")
                .AddRow("Chiều cao extrude (m):", nudExtrusionHeight, tooltip: "Chiều cao đẩy khối khi chọn 3D Solid");

            // 3. Nhóm màu sắc
            chkUseCustomColor = FormBuilder.CheckBox("Sử dụng màu tùy chỉnh (mặc định: giữ màu text)");
            chkUseCustomColor.CheckedChanged += ChkUseCustomColor_CheckedChanged;
            FormBuilder.SetAccessible(chkUseCustomColor, "Sử dụng màu tùy chỉnh");

            btnSelectColor = FormBuilder.ActionButton("Chọn màu...", ButtonKind.Normal, 130);
            btnSelectColor.Enabled = false;
            btnSelectColor.Click += BtnSelectColor_Click;
            FormBuilder.SetAccessible(btnSelectColor, "Mở hộp thoại chọn màu");

            pnlColorPreview = new Panel
            {
                Size = new Size(90, 28),
                BackColor = _selectedColor,
                BorderStyle = BorderStyle.FixedSingle,
                Anchor = AnchorStyles.Left,
                Margin = new Padding(3, 6, 3, 6)
            };
            FormBuilder.SetAccessible(pnlColorPreview, "Xem trước màu đã chọn");

            var grpColor = new FieldGroup("3. Tùy chọn màu sắc", _toolTip)
                .AddFullRow(chkUseCustomColor, "Bật để gán màu cố định cho tất cả Hatch/3D Solid tạo ra")
                .AddRow("Màu hiển thị:", pnlColorPreview, btnSelectColor, "Màu sẽ áp dụng nếu bật tùy chọn màu tùy chỉnh");

            // Thanh nút đáy
            btnOK = FormBuilder.ActionButton("Bắt đầu", ButtonKind.Primary, 130);
            btnOK.Click += BtnOK_Click;
            FormBuilder.SetAccessible(btnOK, "Bắt đầu chuyển Text thành Solid");

            btnCancel = FormBuilder.ActionButton("Hủy", ButtonKind.Normal, 110);
            btnCancel.DialogResult = DialogResult.Cancel;
            FormBuilder.SetAccessible(btnCancel, "Hủy thao tác");

            var buttonBar = FormBuilder.ButtonBar(btnOK, btnCancel);
            FormBuilder.BuildBody(this, buttonBar, grpInfo.Box, grpOutput.Box, grpColor.Box);

            AcceptButton = btnOK;
            CancelButton = btnCancel;
            FormClosing += (s, e) => SaveCurrentSettings();
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            if (lblInfo != null)
            {
                lblInfo.Text = $"Đã chọn {SelectedTextCount} text để chuyển đổi";
            }
        }

        private void Rb3DSolid_CheckedChanged(object? sender, EventArgs e)
        {
            UpdateOutputUiState();
        }

        private void ChkUseCustomColor_CheckedChanged(object? sender, EventArgs e)
        {
            UpdateColorUiState();
        }

        private void UpdateOutputUiState()
        {
            if (nudExtrusionHeight != null)
            {
                nudExtrusionHeight.Enabled = rb3DSolid?.Checked ?? false;
            }
        }

        private void UpdateColorUiState()
        {
            if (btnSelectColor != null)
            {
                btnSelectColor.Enabled = chkUseCustomColor?.Checked ?? false;
            }
        }

        private void BtnSelectColor_Click(object? sender, EventArgs e)
        {
            using (ColorDialog colorDialog = new ColorDialog())
            {
                colorDialog.Color = _selectedColor;
                colorDialog.FullOpen = true;

                if (colorDialog.ShowDialog(this) == DialogResult.OK)
                {
                    _selectedColor = colorDialog.Color;
                    if (pnlColorPreview != null)
                        pnlColorPreview.BackColor = _selectedColor;

                    SolidColor = AcadColor.FromRgb(_selectedColor.R, _selectedColor.G, _selectedColor.B);
                }
            }
        }

        private void BtnOK_Click(object? sender, EventArgs e)
        {
            using (FormBuilder.WaitCursor(this))
            {
                if (UseCustomColor && SolidColor == null)
                {
                    SolidColor = AcadColor.FromRgb(_selectedColor.R, _selectedColor.G, _selectedColor.B);
                }

                SaveCurrentSettings();
                DialogResult = DialogResult.OK;
                Close();
            }
        }

        private void RestoreLastSettings()
        {
            try
            {
                PersistentState.RestoreFormSize(this, _lastFormSize);

                rb3DSolid.Checked = _lastCreate3DSolid;
                rbHatch.Checked = !_lastCreate3DSolid;
                PersistentState.SetValueSafe(nudExtrusionHeight, _lastExtrusionHeight);

                chkUseCustomColor.Checked = _lastUseCustomColor;
                _selectedColor = _lastColor;
                pnlColorPreview.BackColor = _selectedColor;
                SolidColor = AcadColor.FromRgb(_selectedColor.R, _selectedColor.G, _selectedColor.B);

                UpdateOutputUiState();
                UpdateColorUiState();
            }
            catch
            {
                // Giữ mặc định nếu khôi phục lỗi
            }
        }

        private void SaveCurrentSettings()
        {
            try
            {
                _lastCreate3DSolid = rb3DSolid.Checked;
                _lastExtrusionHeight = nudExtrusionHeight.Value;
                _lastUseCustomColor = chkUseCustomColor.Checked;
                _lastColor = _selectedColor;
                _lastFormSize = PersistentState.CaptureFormSize(this, _lastFormSize);
            }
            catch
            {
                // Không chặn việc đóng form
            }
        }
    }
}
