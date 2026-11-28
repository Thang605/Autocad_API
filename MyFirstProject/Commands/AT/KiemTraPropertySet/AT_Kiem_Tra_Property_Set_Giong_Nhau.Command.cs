using System;
using System.Collections.Generic;
using System.Windows.Forms;

using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Runtime;

using MyFirstProject.Shared.Cad;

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
        [CommandMethod("AT_Kiem_Tra_Property_Set_Giong_Nhau", CommandFlags.Modal | CommandFlags.UsePickSet | CommandFlags.Redraw)]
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
                    SelectionApplyResult sel = SelectionHelper.SelectAndOptionallyZoom(db, ed, selectedIds, zoomAfterClose);
                    sel.WriteSummary(ed, "AT_Kiem_Tra_Property_Set_Giong_Nhau");
                }
            });
        }
    }
}
