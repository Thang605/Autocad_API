using Autodesk.AutoCAD.EditorInput;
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
        private void LstCorridors_SelectedIndexChanged(object sender, EventArgs e)
        {
            UpdateSelectedCorridors();
        }

        /// <summary>Selects an existing list item through a modal canvas interaction.</summary>
        private void BtnSelectCorridors_Click(object sender, EventArgs e)
        {
            if (A.Db.BlockTableId != _databaseIdentity) return;
            try
            {
                ObjectId id;
                using (A.Ed.StartUserInteraction(this))
                    id = UserInput.GCorridorId("\nChọn corridor để thêm vào danh sách:");
                if (!MyFirstProject.Shared.UI.PersistentState.IsAlive(id, A.Db)) return;
                using var tr = A.Db.TransactionManager.StartTransaction();
                if (tr.GetObject(id, OpenMode.ForRead) is not Corridor corridor) return;
                var item = lstCorridors.Items.Cast<CorridorItem>().FirstOrDefault(x => x.CorridorId == id);
                if (item == null)
                {
                    item = new CorridorItem(corridor.Name, id);
                    lstCorridors.Items.Add(item);
                }
                lstCorridors.SetSelected(lstCorridors.Items.IndexOf(item), true);
                tr.Commit();
            }
            catch (System.Exception ex)
            {
                MessageBox.Show($"Lỗi khi chọn corridor: {ex.Message}", "Lỗi", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }
        private void BtnSelectAllCorridors_Click(object sender, EventArgs e)
        {
            for (int i = 0; i < lstCorridors.Items.Count; i++)
            {
                lstCorridors.SetSelected(i, true);
            }
            UpdateSelectedCorridors();
        }

        private void BtnClearSelection_Click(object sender, EventArgs e)
        {
            lstCorridors.ClearSelected();
            UpdateSelectedCorridors();
        }

        private void UpdateSelectedCorridors()
        {
            bool hadCodes = chkListTopLinkCodes.Items.Cast<object>().Any(x => !x.ToString()!.StartsWith("("));
            var top = chkListTopLinkCodes.CheckedItems.Cast<object>().Select(x => x.ToString()!).ToArray();
            var datum = chkListDatumLinkCodes.CheckedItems.Cast<object>().Select(x => x.ToString()!).ToArray();
            CorridorIds.Clear();
            CorridorNames.Clear();

            foreach (CorridorItem selectedItem in lstCorridors.SelectedItems)
            {
                CorridorIds.Add(selectedItem.CorridorId);
                CorridorNames.Add(selectedItem.CorridorName);
            }

            // Auto-load link codes from selected corridors
            if (!_restoring && CorridorIds.Count > 0)
            {
                LoadLinkCodesFromCorridors();
                if (hadCodes)
                {
                    RestoreCodes(chkListTopLinkCodes, top);
                    RestoreCodes(chkListDatumLinkCodes, datum);
                    if (top.Except(chkListTopLinkCodes.Items.Cast<object>().Select(x => x.ToString()!)).Any() ||
                        datum.Except(chkListDatumLinkCodes.Items.Cast<object>().Select(x => x.ToString()!)).Any())
                        MessageBox.Show("Một số link code đã chọn không còn có trong Corridor mới. Hãy kiểm tra lại danh sách.");
                }
            }
        }

    }
}
