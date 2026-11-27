using Autodesk.AutoCAD.Runtime;

using MyFirstProject.Shared.Cad;

using Application = Autodesk.AutoCAD.ApplicationServices.Application;
using DialogResult = System.Windows.Forms.DialogResult;

[assembly: CommandClass(typeof(MyFirstProject.Commands.CTC.BatTatCorridorRegionPolyline.CTC_Bat_Tat_Corridor_Region_Polyline_Command))]

namespace MyFirstProject.Commands.CTC.BatTatCorridorRegionPolyline
{
    /// <summary>
    /// Bật các Region Corridor nằm bên trong hoặc bị Polyline cắt qua, tắt các Region bên ngoài.
    /// File lệnh CHỈ mở Form và gọi Service.
    /// </summary>
    public class CTC_Bat_Tat_Corridor_Region_Polyline_Command
    {
        [CommandMethod("CTC_Bat_Tat_Corridor_Region_Polyline")]
        public static void Execute()
        {
            CommandGuard.Run("CTC_Bat_Tat_Corridor_Region_Polyline", (doc, db, ed) =>
            {
                ed.WriteMessage("\n=======================================================");
                ed.WriteMessage("\n [CTC] BẬT CORRIDOR REGION TRONG / CẮT QUA POLYLINE");
                ed.WriteMessage("\n=======================================================\n");

                BatTatCorridorRegionPolylineOptions options;
                using (var form = new BatTatCorridorRegionPolylineForm(db, ed))
                {
                    if (Application.ShowModalDialog(form) != DialogResult.OK)
                    {
                        ed.WriteMessage("\nĐã hủy lệnh.");
                        return;
                    }
                    options = form.Options;
                }

                BatTatCorridorRegionPolylineService.Execute(db, ed, options);
            });
        }
    }
}
