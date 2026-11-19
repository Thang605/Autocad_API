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
        private void LoadLinkCodesFromCorridors()
        {
            try
            {
                HashSet<string> allLinkCodes = new HashSet<string>();

                using (var tr = A.Db.TransactionManager.StartTransaction())
                {
                    foreach (ObjectId corridorId in CorridorIds)
                    {
                        if (tr.GetObject(corridorId, OpenMode.ForRead) is Corridor corridor)
                        {
                            // Use Corridor.GetLinkCodes() to get all link codes
                            try
                            {
                                string[] linkCodes = corridor.GetLinkCodes();
                                foreach (string code in linkCodes)
                                {
                                    if (!string.IsNullOrWhiteSpace(code))
                                    {
                                        allLinkCodes.Add(code);
                                    }
                                }
                            }
                            catch (System.Exception ex)
                            {
                                A.Ed.WriteMessage($"\nKhông thể lấy link codes từ {corridor.Name}: {ex.Message}");
                            }
                        }
                    }
                    tr.Commit();
                }

                // Clear and repopulate the link code lists
                chkListTopLinkCodes.Items.Clear();
                chkListDatumLinkCodes.Items.Clear();

                // Categorize codes into top/datum based on naming conventions
                foreach (string code in allLinkCodes.OrderBy(c => c))
                {
                    string codeLower = code.ToLower();

                    // Add to Datum if contains datum/bottom/subgrade keywords
                    if (codeLower.Contains("datum") || codeLower.Contains("bottom") ||
                        codeLower.Contains("subgrade") || codeLower.Contains("sub") ||
                        codeLower.Contains("formation") || codeLower == "base")
                    {
                        chkListDatumLinkCodes.Items.Add(code);
                    }
                    // Add to Top if contains top/crown/pave/etc keywords
                    else if (codeLower.Contains("top") || codeLower.Contains("crown") ||
                             codeLower.Contains("pave") || codeLower.Contains("eop") ||
                             codeLower.Contains("shoulder") || codeLower.Contains("curb") ||
                             codeLower.Contains("lane") || codeLower.Contains("edge"))
                    {
                        chkListTopLinkCodes.Items.Add(code);
                    }
                    // Add all codes to both lists (user can select from either)
                    else
                    {
                        // Add to both for flexibility
                        chkListTopLinkCodes.Items.Add(code);
                        chkListDatumLinkCodes.Items.Add(code);
                    }
                }

                // Auto-select some common codes if they exist
                AutoSelectCommonCodes();

                A.Ed.WriteMessage($"\nĐã load {allLinkCodes.Count} link codes từ corridors đã chọn.");
            }
            catch (System.Exception ex)
            {
                A.Ed.WriteMessage($"\nLỗi khi load link codes: {ex.Message}");
            }
        }

        private void AutoSelectCommonCodes()
        {
            // Auto-select common top codes
            string[] commonTopCodes = { "top", "top links", "crown", "eop", "pave" };
            for (int i = 0; i < chkListTopLinkCodes.Items.Count; i++)
            {
                string code = chkListTopLinkCodes.Items[i].ToString().ToLower();
                if (commonTopCodes.Any(c => code.Contains(c)))
                {
                    chkListTopLinkCodes.SetItemChecked(i, true);
                }
            }

            // Auto-select common datum codes
            string[] commonDatumCodes = { "datum", "bottom", "subgrade" };
            for (int i = 0; i < chkListDatumLinkCodes.Items.Count; i++)
            {
                string code = chkListDatumLinkCodes.Items[i].ToString().ToLower();
                if (commonDatumCodes.Any(c => code.Contains(c)))
                {
                    chkListDatumLinkCodes.SetItemChecked(i, true);
                }
            }
        }

        private void LoadDefaultLinkCodes()
        {
            // Clear lists - codes will be loaded when user selects a corridor
            chkListTopLinkCodes.Items.Clear();
            chkListDatumLinkCodes.Items.Clear();

            // Add placeholder message
            chkListTopLinkCodes.Items.Add("(Chọn corridor để load codes)");
            chkListDatumLinkCodes.Items.Add("(Chọn corridor để load codes)");
        }

        private void BtnLoadCodes_Click(object sender, EventArgs e)
        {
            if (CorridorIds.Count == 0)
            {
                MessageBox.Show("Vui lòng chọn ít nhất một corridor để load link codes.", "Thông báo", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            // Reload link codes from corridors
            LoadLinkCodesFromCorridors();

            MessageBox.Show($"Đã reload link codes từ {CorridorIds.Count} corridor(s).", "Thông báo", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
    }
}
