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
        private void CmbTopSurfaceStyle_SelectedIndexChanged(object sender, EventArgs e)
        {
            if (cmbTopSurfaceStyle.SelectedItem is StyleItem selectedStyle)
            {
                TopSurfaceStyleId = selectedStyle.StyleId;
                A.Ed.WriteMessage($"\nĐã chọn Top Surface Style: {selectedStyle.Name}");
            }
        }

        private void CmbDatumSurfaceStyle_SelectedIndexChanged(object sender, EventArgs e)
        {
            if (cmbDatumSurfaceStyle.SelectedItem is StyleItem selectedStyle)
            {
                DatumSurfaceStyleId = selectedStyle.StyleId;
                A.Ed.WriteMessage($"\nĐã chọn Datum Surface Style: {selectedStyle.Name}");
            }
        }

        private void BtnOK_Click(object sender, EventArgs e)
        {
            try
            {
                if (!ValidateSelection()) return;
                // Validate inputs
                if (CorridorIds.Count == 0)
                {
                    MessageBox.Show("Vui lòng chọn ít nhất một corridor.", "Lỗi", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }

                if (!chkCreateTopSurface.Checked && !chkCreateDatumSurface.Checked)
                {
                    MessageBox.Show("Vui lòng chọn ít nhất một loại surface để tạo.", "Lỗi", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }

                // Get user inputs
                CreateTopSurface = chkCreateTopSurface.Checked;
                CreateDatumSurface = chkCreateDatumSurface.Checked;
                TopSurfaceName = txtTopSurfaceName.Text;
                DatumSurfaceName = txtDatumSurfaceName.Text;
                AddToSectionSources = chkAddToSectionSources.Checked;
                RebuildCorridor = chkRebuildCorridor.Checked;

                // Get selected styles
                if (cmbTopSurfaceStyle.SelectedItem is StyleItem topStyle)
                    TopSurfaceStyleId = topStyle.StyleId;
                if (cmbDatumSurfaceStyle.SelectedItem is StyleItem datumStyle)
                    DatumSurfaceStyleId = datumStyle.StyleId;

                // Get selected link codes (filter out placeholder items)
                TopLinkCodes.Clear();
                foreach (var item in chkListTopLinkCodes.CheckedItems)
                {
                    string code = item.ToString();
                    // Skip placeholder items
                    if (!code.StartsWith("(") && !string.IsNullOrWhiteSpace(code))
                    {
                        TopLinkCodes.Add(code);
                    }
                }

                DatumLinkCodes.Clear();
                foreach (var item in chkListDatumLinkCodes.CheckedItems)
                {
                    string code = item.ToString();
                    // Skip placeholder items
                    if (!code.StartsWith("(") && !string.IsNullOrWhiteSpace(code))
                    {
                        DatumLinkCodes.Add(code);
                    }
                }

                // Debug log
                A.Ed.WriteMessage($"\n🔍 DEBUG: Top Link Codes selected: {TopLinkCodes.Count}");
                foreach (string code in TopLinkCodes)
                {
                    A.Ed.WriteMessage($"\n   - '{code}'");
                }
                A.Ed.WriteMessage($"\n🔍 DEBUG: Datum Link Codes selected: {DatumLinkCodes.Count}");
                foreach (string code in DatumLinkCodes)
                {
                    A.Ed.WriteMessage($"\n   - '{code}'");
                }

                TopAddAsBreakline = chkTopAddAsBreakline.Checked;
                DatumAddAsBreakline = chkDatumAddAsBreakline.Checked;

                DialogResultOK = true;
                this.DialogResult = DialogResult.OK;
                this.Close();
            }
            catch (System.Exception ex)
            {
                MessageBox.Show($"Lỗi: {ex.Message}", "Lỗi", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

    }
}
