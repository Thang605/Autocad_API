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

        private void BtnSelectCorridors_Click(object sender, EventArgs e)
        {
            try
            {
                this.Hide();

                try
                {
                    ObjectId corridorId = UserInput.GCorridorId("\nChọn corridor để thêm vào danh sách:");

                    if (corridorId != ObjectId.Null)
                    {
                        using (var tr = A.Db.TransactionManager.StartTransaction())
                        {
                            if (tr.GetObject(corridorId, OpenMode.ForRead) is Corridor corridor)
                            {
                                string corridorName = corridor.Name ?? "Unnamed Corridor";

                                // Check if already exists
                                bool exists = false;
                                foreach (CorridorItem item in lstCorridors.Items)
                                {
                                    if (item.CorridorId == corridorId)
                                    {
                                        exists = true;
                                        break;
                                    }
                                }

                                if (!exists)
                                {
                                    var corridorItem = new CorridorItem(corridorName, corridorId);
                                    lstCorridors.Items.Add(corridorItem);
                                    lstCorridors.SelectedItem = corridorItem;
                                }
                                else
                                {
                                    MessageBox.Show("Corridor này đã có trong danh sách.", "Thông báo", MessageBoxButtons.OK, MessageBoxIcon.Information);
                                }
                            }
                            tr.Commit();
                        }
                    }
                }
                catch (System.Exception ex)
                {
                    MessageBox.Show($"Lỗi khi chọn corridor: {ex.Message}", "Lỗi", MessageBoxButtons.OK, MessageBoxIcon.Error);
                }

                this.Show();
            }
            catch (System.Exception ex)
            {
                MessageBox.Show($"Lỗi khi chọn corridor: {ex.Message}", "Lỗi", MessageBoxButtons.OK, MessageBoxIcon.Error);
                this.Show();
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
            CorridorIds.Clear();
            CorridorNames.Clear();

            foreach (CorridorItem selectedItem in lstCorridors.SelectedItems)
            {
                CorridorIds.Add(selectedItem.CorridorId);
                CorridorNames.Add(selectedItem.CorridorName);
            }

            // Auto-load link codes from selected corridors
            if (CorridorIds.Count > 0)
            {
                LoadLinkCodesFromCorridors();
            }
        }

    }
}
