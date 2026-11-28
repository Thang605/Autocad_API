using System;
using System.Collections.Generic;
using System.Windows.Forms;

using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Runtime;

using MyFirstProject.Shared.Cad;
using MyFirstProject.Shared.UI;

using Application = Autodesk.AutoCAD.ApplicationServices.Application;

[assembly: CommandClass(typeof(MyFirstProject.Commands.AT.KiemTraPropertySet.AT_Kiem_Tra_Property_Set_Giong_Nhau_Command))]

namespace MyFirstProject.Commands.AT.KiemTraPropertySet
{
    /// <summary>
    /// Kiểm tra các đối tượng trong bản vẽ có Property Set giống nhau hay không.
    /// File lệnh CHỈ mở Form và áp dụng kết quả chọn/zoom trên CAD.
    /// </summary>
    public class AT_Kiem_Tra_Property_Set_Giong_Nhau_Command
    {
        // UsePickSet alone clears the output selection when the command ends.
        // Redraw preserves the selected objects and their grips after the form closes.
        [CommandMethod("AT_Kiem_Tra_Property_Set_Giong_Nhau", CommandFlags.UsePickSet | CommandFlags.Redraw)]
        public static void Execute()
        {
            CommandGuard.Run("AT_Kiem_Tra_Property_Set_Giong_Nhau", (doc, db, ed) =>
            {
                var preselectedIds = new List<ObjectId>();
                PromptSelectionResult implied = ed.SelectImplied();
                if (implied.Status == PromptStatus.OK && implied.Value != null)
                {
                    preselectedIds.AddRange(implied.Value.GetObjectIds());
                    ed.SetImpliedSelection(Array.Empty<ObjectId>());
                }

                DialogResult dialogResult;
                List<ObjectId> selectedIds;
                bool zoomAfterClose;
                CadPropertyCompareReport? report;

                using (var form = new KiemTraPropertySetForm(db, ed, preselectedIds))
                {
                    dialogResult = Application.ShowModalDialog(form);
                    selectedIds = form.SelectedResultObjectIds;
                    zoomAfterClose = form.ZoomAfterClose;
                    report = form.LastReport;
                }

                if (report != null)
                {
                    var r = report.Result;
                    ed.WriteMessage($"\n[AT_Kiem_Tra_Property_Set_Giong_Nhau] Đã kiểm tra {r.TotalEvaluatedCount}/{r.TotalScannedCount} đối tượng -> {r.Groups.Count} nhóm ({report.ElapsedMilliseconds} ms).");
                }

                if (dialogResult == DialogResult.OK && selectedIds.Count > 0)
                {
                    List<ObjectId> aliveIds = PersistentState.FilterAlive(selectedIds, db);
                    if (aliveIds.Count > 0)
                    {
                        ed.SetImpliedSelection(aliveIds.ToArray());
                        if (zoomAfterClose)
                        {
                            ZoomHelper.ZoomToEntities(ed, aliveIds);
                        }
                        ed.UpdateScreen();
                        ed.WriteMessage($"\n[AT_Kiem_Tra_Property_Set_Giong_Nhau] Đã chọn {aliveIds.Count} đối tượng trên bản vẽ.");
                    }
                }
            });
        }
    }
}
