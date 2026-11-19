using System.Drawing;
using System.Windows.Forms;
using MyFirstProject.Shared.UI;

namespace MyFirstProject.Civil_Tool;

public partial class CorridorSurfaceForm
{
    private ComboBox _modeSelector = null!;
    private System.Windows.Forms.Label _quickDescription = null!;

    /// <summary>Builds a responsive modal surface with one selection workflow.</summary>
    private void InitializeComponent()
    {
        FormBuilder.ApplyStandardStyle(this, "Tạo Corridor Surface", new Size(760, 620));
        btnOK = FormBuilder.ActionButton("Thực hiện", ButtonKind.Primary);
        btnCancel = FormBuilder.ActionButton("Hủy");
        btnCancel.DialogResult = DialogResult.Cancel;
        btnOK.Click += BtnOK_Click;
        AcceptButton = btnOK;
        CancelButton = btnCancel;
        FormBuilder.BuildBody(this, FormBuilder.ButtonBar(btnOK, btnCancel),
            BuildModeGroup(), BuildCorridorGroup(), BuildSurfaceGroup(), BuildCodesGroup(), BuildOptionsGroup());
        LoadDefaultLinkCodes();
    }

    /// <summary>Explains the fixed quick-mode effects separately from editable settings.</summary>
    private GroupBox BuildModeGroup()
    {
        _modeSelector = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, AccessibleName = "Chế độ tạo Surface" };
        _modeSelector.Items.AddRange(new object[] { "Cấu hình một/nhiều Corridor", "Tạo nhanh một Corridor (thiết lập cũ)" });
        _quickDescription = FormBuilder.Label("Tạo nhanh: Top và Datum, breakline, rebuild và thêm Section Sources. " +
            "Cả hai dùng style mặc định Top. Link Top: " + string.Join(", ", CorridorSurfaceQuickPreset.TopCodes) +
            "; Datum: " + string.Join(", ", CorridorSurfaceQuickPreset.DatumCodes) + ".");
        _quickDescription.MaximumSize = new Size(650, 0);
        return new FieldGroup("Chế độ").AddRow("Thao tác:", _modeSelector).AddFullRow(_quickDescription).Box;
    }

    /// <summary>Uses the same drawing-backed list for single and multiple selection.</summary>
    private GroupBox BuildCorridorGroup()
    {
        lstCorridors = new ListBox { SelectionMode = SelectionMode.MultiExtended, AccessibleName = "Corridor được chọn" };
        lstCorridors.SelectedIndexChanged += LstCorridors_SelectedIndexChanged;
        btnSelectCorridors = FormBuilder.ActionButton("Chọn từ bản vẽ");
        btnSelectAllCorridors = FormBuilder.ActionButton("Chọn tất cả");
        btnClearSelection = FormBuilder.ActionButton("Bỏ chọn");
        btnSelectCorridors.Click += BtnSelectCorridors_Click;
        btnSelectAllCorridors.Click += BtnSelectAllCorridors_Click;
        btnClearSelection.Click += BtnClearSelection_Click;
        groupBoxCorridor = new FieldGroup("Corridor").AddFullRow(lstCorridors, 120)
            .AddFullRow(FormBuilder.ButtonBar(btnSelectCorridors, btnSelectAllCorridors, btnClearSelection)).Box;
        return groupBoxCorridor;
    }

    /// <summary>Keeps names explicit and fixed because execution has never used custom names.</summary>
    private GroupBox BuildSurfaceGroup()
    {
        chkCreateTopSurface = FormBuilder.CheckBox("Tạo Top Surface", true);
        chkCreateDatumSurface = FormBuilder.CheckBox("Tạo Datum Surface", true);
        txtTopSurfaceName = new TextBox { Text = "<Corridor>-L_Top", ReadOnly = true };
        txtDatumSurfaceName = new TextBox { Text = "<Corridor>-L_Datum", ReadOnly = true };
        cmbTopSurfaceStyle = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList };
        cmbDatumSurfaceStyle = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList };
        cmbTopSurfaceStyle.SelectedIndexChanged += CmbTopSurfaceStyle_SelectedIndexChanged;
        cmbDatumSurfaceStyle.SelectedIndexChanged += CmbDatumSurfaceStyle_SelectedIndexChanged;
        groupBoxCorridorSurface = new FieldGroup("Bề mặt")
            .AddFullRow(chkCreateTopSurface).AddRow("Tên cố định Top:", txtTopSurfaceName)
            .AddRow("Style Top:", cmbTopSurfaceStyle).AddFullRow(chkCreateDatumSurface)
            .AddRow("Tên cố định Datum:", txtDatumSurfaceName).AddRow("Style Datum:", cmbDatumSurfaceStyle).Box;
        return groupBoxCorridorSurface;
    }

    /// <summary>Provides independent checked link codes and breakline choices.</summary>
    private GroupBox BuildCodesGroup()
    {
        chkListTopLinkCodes = new CheckedListBox { CheckOnClick = true, AccessibleName = "Link codes Top" };
        chkListDatumLinkCodes = new CheckedListBox { CheckOnClick = true, AccessibleName = "Link codes Datum" };
        chkTopAddAsBreakline = FormBuilder.CheckBox("Top: thêm dưới dạng breakline", true);
        chkDatumAddAsBreakline = FormBuilder.CheckBox("Datum: thêm dưới dạng breakline", true);
        btnLoadCodes = FormBuilder.ActionButton("Nạp lại link codes");
        btnLoadCodes.Click += BtnLoadCodes_Click;
        groupBoxLinkCodes = new FieldGroup("Link codes")
            .AddFullRow(FormBuilder.Label("Top:")).AddFullRow(chkListTopLinkCodes, 100).AddFullRow(chkTopAddAsBreakline)
            .AddFullRow(FormBuilder.Label("Datum:")).AddFullRow(chkListDatumLinkCodes, 100).AddFullRow(chkDatumAddAsBreakline)
            .AddFullRow(btnLoadCodes).Box;
        return groupBoxLinkCodes;
    }

    /// <summary>Separates post-creation side effects from surface definitions.</summary>
    private GroupBox BuildOptionsGroup()
    {
        chkAddToSectionSources = FormBuilder.CheckBox("Thêm vào Section Sources", true);
        chkRebuildCorridor = FormBuilder.CheckBox("Rebuild Corridor", true);
        groupBoxOptions = new FieldGroup("Sau khi tạo").AddFullRow(chkAddToSectionSources).AddFullRow(chkRebuildCorridor).Box;
        return groupBoxOptions;
    }
}
