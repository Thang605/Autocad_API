using System.Collections.Generic;

using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.Runtime;

using MyFirstProject.Shared.Cad;
using MyFirstProject.Shared.Civil;
using MyFirstProject.Shared.UI;

using Application = Autodesk.AutoCAD.ApplicationServices.Application;

[assembly: CommandClass(typeof(MyFirstProject.Commands.CTA.ZoomVeProfileView.CTA_Zoom_Ve_ProfileView_Command))]

namespace MyFirstProject.Commands.CTA.ZoomVeProfileView
{
    /// <summary>
    /// Lệnh mở Form liệt kê các ProfileView của Alignment kèm nút bấm zoom nhanh,
    /// đồng thời hỗ trợ thực thi zoom trực tiếp từ Flymenu chuột phải.
    /// </summary>
    public class CTA_Zoom_Ve_ProfileView_Command
    {
        [CommandMethod("CTA_Zoom_Ve_ProfileView", CommandFlags.Modal | CommandFlags.UsePickSet)]
        public static void Execute()
        {
            CommandGuard.Run("CTA_Zoom_Ve_ProfileView", (doc, db, ed) =>
            {
                if (ZoomContextMenuManager.TryConsumePendingZoom(db, out List<ObjectId> directIds, out string statusMessage))
                {
                    bool ok = AlignmentHelpers.ZoomToEntitiesSafe(
                        db, ed, directIds, margin: 1.25, selectEntities: true);
                    ed.WriteMessage(ok
                        ? $"\n[CTA_Zoom_Ve_ProfileView] {statusMessage}"
                        : "\n[CTA_Zoom_Ve_ProfileView] Không lấy được khung bao hình học để zoom.");
                    return;
                }

                ObjectId preselectedAlignmentId = ZoomVeProfileViewService.TryGetPreselectedAlignmentId(db, ed);

                using (var form = new ZoomVeProfileViewForm(db, ed, preselectedAlignmentId))
                {
                    Application.ShowModalDialog(form);

                    if (form.Options.SelectAfterZoom && form.LastZoomedIds.Count > 0)
                    {
                        List<ObjectId> alive = PersistentState.FilterAlive(form.LastZoomedIds, db);
                        if (alive.Count > 0)
                        {
                            try
                            {
                                ed.SetImpliedSelection(alive.ToArray());
                                ed.UpdateScreen();
                            }
                            catch
                            {
                                // Bỏ qua nếu editor không nhận implied selection khi đóng dialog.
                            }
                        }
                    }
                }
            });
        }
    }
}
