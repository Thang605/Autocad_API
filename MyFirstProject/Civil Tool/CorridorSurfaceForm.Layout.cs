using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.Civil.DatabaseServices;
using Autodesk.Civil.DatabaseServices.Styles;
using MyFirstProject.Extensions;
namespace MyFirstProject.Civil_Tool
{
    public partial class CorridorSurfaceForm
    {
        private void InitializeComponent()
        {
            // Form setup
            this.Text = "Tạo Corridor Surface cho nhiều Corridor";
            this.Size = new Size(700, 550);
            this.StartPosition = FormStartPosition.CenterScreen;
            this.FormBorderStyle = FormBorderStyle.FixedDialog;
            this.MaximizeBox = false;
            this.MinimizeBox = false;

            int yPos = 10;

            // Corridor group (updated for multiple selection)
            this.groupBoxCorridor = new GroupBox();
            this.groupBoxCorridor.Text = "1. Chọn corridors";
            this.groupBoxCorridor.Location = new System.Drawing.Point(10, yPos);
            this.groupBoxCorridor.Size = new Size(660, 140);

            this.lblCorridor = new System.Windows.Forms.Label();
            this.lblCorridor.Text = "Danh sách corridors:";
            this.lblCorridor.Location = new System.Drawing.Point(15, 25);
            this.lblCorridor.Size = new Size(120, 23);

            this.lstCorridors = new ListBox();
            this.lstCorridors.Location = new System.Drawing.Point(15, 50);
            this.lstCorridors.Size = new Size(550, 80);
            this.lstCorridors.SelectionMode = SelectionMode.MultiExtended;
            this.lstCorridors.SelectedIndexChanged += LstCorridors_SelectedIndexChanged;

            this.btnSelectCorridors = new System.Windows.Forms.Button();
            this.btnSelectCorridors.Text = "Chọn";
            this.btnSelectCorridors.Location = new System.Drawing.Point(575, 50);
            this.btnSelectCorridors.Size = new Size(70, 25);
            this.btnSelectCorridors.Click += BtnSelectCorridors_Click;

            this.btnSelectAllCorridors = new System.Windows.Forms.Button();
            this.btnSelectAllCorridors.Text = "Chọn tất cả";
            this.btnSelectAllCorridors.Location = new System.Drawing.Point(575, 80);
            this.btnSelectAllCorridors.Size = new Size(70, 25);
            this.btnSelectAllCorridors.Click += BtnSelectAllCorridors_Click;

            this.btnClearSelection = new System.Windows.Forms.Button();
            this.btnClearSelection.Text = "Xóa chọn";
            this.btnClearSelection.Location = new System.Drawing.Point(575, 110);
            this.btnClearSelection.Size = new Size(70, 25);
            this.btnClearSelection.Click += BtnClearSelection_Click;

            this.groupBoxCorridor.Controls.AddRange(new Control[] {
                lblCorridor, lstCorridors, btnSelectCorridors, btnSelectAllCorridors, btnClearSelection });
            this.Controls.Add(groupBoxCorridor);

            yPos += 150;

            // Corridor Surface group
            this.groupBoxCorridorSurface = new GroupBox();
            this.groupBoxCorridorSurface.Text = "2. Cấu hình Corridor Surface";
            this.groupBoxCorridorSurface.Location = new System.Drawing.Point(10, yPos);
            this.groupBoxCorridorSurface.Size = new Size(660, 150);

            // Top Surface
            this.chkCreateTopSurface = new CheckBox();
            this.chkCreateTopSurface.Text = "Tạo Top Surface";
            this.chkCreateTopSurface.Location = new System.Drawing.Point(15, 25);
            this.chkCreateTopSurface.Size = new Size(140, 23);
            this.chkCreateTopSurface.Checked = true;

            this.lblTopSurfaceName = new System.Windows.Forms.Label();
            this.lblTopSurfaceName.Text = "Tên:";
            this.lblTopSurfaceName.Location = new System.Drawing.Point(160, 25);
            this.lblTopSurfaceName.Size = new Size(40, 23);

            this.txtTopSurfaceName = new TextBox();
            this.txtTopSurfaceName.Location = new System.Drawing.Point(200, 25);
            this.txtTopSurfaceName.Size = new Size(100, 23);
            this.txtTopSurfaceName.Text = "Top";

            this.lblTopSurfaceStyle = new System.Windows.Forms.Label();
            this.lblTopSurfaceStyle.Text = "Style:";
            this.lblTopSurfaceStyle.Location = new System.Drawing.Point(310, 25);
            this.lblTopSurfaceStyle.Size = new Size(40, 23);

            this.cmbTopSurfaceStyle = new ComboBox();
            this.cmbTopSurfaceStyle.Location = new System.Drawing.Point(355, 25);
            this.cmbTopSurfaceStyle.Size = new Size(280, 23);
            this.cmbTopSurfaceStyle.DropDownStyle = ComboBoxStyle.DropDownList;
            this.cmbTopSurfaceStyle.SelectedIndexChanged += CmbTopSurfaceStyle_SelectedIndexChanged;

            // Datum Surface
            this.chkCreateDatumSurface = new CheckBox();
            this.chkCreateDatumSurface.Text = "Tạo Datum Surface";
            this.chkCreateDatumSurface.Location = new System.Drawing.Point(15, 55);
            this.chkCreateDatumSurface.Size = new Size(140, 23);
            this.chkCreateDatumSurface.Checked = true;

            this.lblDatumSurfaceName = new System.Windows.Forms.Label();
            this.lblDatumSurfaceName.Text = "Tên:";
            this.lblDatumSurfaceName.Location = new System.Drawing.Point(160, 55);
            this.lblDatumSurfaceName.Size = new Size(40, 23);

            this.txtDatumSurfaceName = new TextBox();
            this.txtDatumSurfaceName.Location = new System.Drawing.Point(200, 55);
            this.txtDatumSurfaceName.Size = new Size(100, 23);
            this.txtDatumSurfaceName.Text = "Datum";

            this.lblDatumSurfaceStyle = new System.Windows.Forms.Label();
            this.lblDatumSurfaceStyle.Text = "Style:";
            this.lblDatumSurfaceStyle.Location = new System.Drawing.Point(310, 55);
            this.lblDatumSurfaceStyle.Size = new Size(40, 23);

            this.cmbDatumSurfaceStyle = new ComboBox();
            this.cmbDatumSurfaceStyle.Location = new System.Drawing.Point(355, 55);
            this.cmbDatumSurfaceStyle.Size = new Size(280, 23);
            this.cmbDatumSurfaceStyle.DropDownStyle = ComboBoxStyle.DropDownList;
            this.cmbDatumSurfaceStyle.SelectedIndexChanged += CmbDatumSurfaceStyle_SelectedIndexChanged;

            // Info label (updated text)
            var lblInfo = new System.Windows.Forms.Label();
            lblInfo.Text = "Tên surface sẽ theo định dạng: [CorridorName]-L_Top và [CorridorName]-L_Datum";
            lblInfo.Location = new System.Drawing.Point(15, 85);
            lblInfo.Size = new Size(630, 23);
            lblInfo.ForeColor = Color.DarkBlue;
            lblInfo.Font = new System.Drawing.Font(lblInfo.Font, FontStyle.Italic);

            // Configuration note
            var lblConfig = new System.Windows.Forms.Label();
            lblConfig.Text = "Lưu ý: Sẽ áp dụng cùng cấu hình cho tất cả corridors được chọn";
            lblConfig.Location = new System.Drawing.Point(15, 110);
            lblConfig.Size = new Size(630, 23);
            lblConfig.ForeColor = Color.DarkGreen;
            lblConfig.Font = new System.Drawing.Font(lblConfig.Font, FontStyle.Italic);

            this.groupBoxCorridorSurface.Controls.AddRange(new Control[] {
                chkCreateTopSurface, chkCreateDatumSurface,
                lblTopSurfaceName, txtTopSurfaceName, lblTopSurfaceStyle, cmbTopSurfaceStyle,
                lblDatumSurfaceName, txtDatumSurfaceName, lblDatumSurfaceStyle, cmbDatumSurfaceStyle,
                lblInfo, lblConfig });
            this.Controls.Add(groupBoxCorridorSurface);

            yPos += 160;

            // Link Codes group
            this.groupBoxLinkCodes = new GroupBox();
            this.groupBoxLinkCodes.Text = "3. Cấu hình Link Codes (Add Data)";
            this.groupBoxLinkCodes.Location = new System.Drawing.Point(10, yPos);
            this.groupBoxLinkCodes.Size = new Size(660, 160);

            // Top Link Codes
            this.lblTopLinkCodes = new System.Windows.Forms.Label();
            this.lblTopLinkCodes.Text = "Top Surface Codes:";
            this.lblTopLinkCodes.Location = new System.Drawing.Point(15, 20);
            this.lblTopLinkCodes.Size = new Size(130, 20);

            this.chkListTopLinkCodes = new CheckedListBox();
            this.chkListTopLinkCodes.Location = new System.Drawing.Point(15, 42);
            this.chkListTopLinkCodes.Size = new Size(300, 80);
            this.chkListTopLinkCodes.CheckOnClick = true;

            this.chkTopAddAsBreakline = new CheckBox();
            this.chkTopAddAsBreakline.Text = "Add as Breakline";
            this.chkTopAddAsBreakline.Location = new System.Drawing.Point(15, 125);
            this.chkTopAddAsBreakline.Size = new Size(130, 23);
            this.chkTopAddAsBreakline.Checked = true;

            // Datum Link Codes
            this.lblDatumLinkCodes = new System.Windows.Forms.Label();
            this.lblDatumLinkCodes.Text = "Datum Surface Codes:";
            this.lblDatumLinkCodes.Location = new System.Drawing.Point(340, 20);
            this.lblDatumLinkCodes.Size = new Size(140, 20);

            this.chkListDatumLinkCodes = new CheckedListBox();
            this.chkListDatumLinkCodes.Location = new System.Drawing.Point(340, 42);
            this.chkListDatumLinkCodes.Size = new Size(300, 80);
            this.chkListDatumLinkCodes.CheckOnClick = true;

            this.chkDatumAddAsBreakline = new CheckBox();
            this.chkDatumAddAsBreakline.Text = "Add as Breakline";
            this.chkDatumAddAsBreakline.Location = new System.Drawing.Point(340, 125);
            this.chkDatumAddAsBreakline.Size = new Size(130, 23);
            this.chkDatumAddAsBreakline.Checked = true;

            this.btnLoadCodes = new System.Windows.Forms.Button();
            this.btnLoadCodes.Text = "Load Codes";
            this.btnLoadCodes.Location = new System.Drawing.Point(500, 125);
            this.btnLoadCodes.Size = new Size(100, 25);
            this.btnLoadCodes.Click += BtnLoadCodes_Click;

            this.groupBoxLinkCodes.Controls.AddRange(new Control[] {
                lblTopLinkCodes, chkListTopLinkCodes, chkTopAddAsBreakline,
                lblDatumLinkCodes, chkListDatumLinkCodes, chkDatumAddAsBreakline,
                btnLoadCodes });
            this.Controls.Add(groupBoxLinkCodes);

            yPos += 170;

            // Options group
            this.groupBoxOptions = new GroupBox();
            this.groupBoxOptions.Text = "4. Tùy chọn";
            this.groupBoxOptions.Location = new System.Drawing.Point(10, yPos);
            this.groupBoxOptions.Size = new Size(660, 60);

            this.chkAddToSectionSources = new CheckBox();
            this.chkAddToSectionSources.Text = "Tự động thêm vào Section Sources";
            this.chkAddToSectionSources.Location = new System.Drawing.Point(15, 25);
            this.chkAddToSectionSources.Size = new Size(250, 23);
            this.chkAddToSectionSources.Checked = true;

            this.chkRebuildCorridor = new CheckBox();
            this.chkRebuildCorridor.Text = "Rebuild corridors sau khi tạo";
            this.chkRebuildCorridor.Location = new System.Drawing.Point(300, 25);
            this.chkRebuildCorridor.Size = new Size(250, 23);
            this.chkRebuildCorridor.Checked = true;

            this.groupBoxOptions.Controls.AddRange(new Control[] { chkAddToSectionSources, chkRebuildCorridor });
            this.Controls.Add(groupBoxOptions);

            yPos += 70;

            // OK/Cancel buttons
            this.btnOK = new System.Windows.Forms.Button();
            this.btnOK.Text = "Tạo Surface";
            this.btnOK.Location = new System.Drawing.Point(500, yPos);
            this.btnOK.Size = new Size(80, 35);
            this.btnOK.Font = new System.Drawing.Font("Microsoft Sans Serif", 9F, FontStyle.Bold);
            this.btnOK.Click += BtnOK_Click;

            this.btnCancel = new System.Windows.Forms.Button();
            this.btnCancel.Text = "Hủy";
            this.btnCancel.Location = new System.Drawing.Point(590, yPos);
            this.btnCancel.Size = new Size(80, 35);
            this.btnCancel.Click += (sender, e) =>
            {
                DialogResultOK = false;
                this.DialogResult = DialogResult.Cancel;
                this.Close();
            };

            this.Controls.AddRange(new Control[] { btnOK, btnCancel });

            // Adjust form height
            this.Height = yPos + 80;

            // Pre-populate common link codes
            LoadDefaultLinkCodes();
        }

    }
}
