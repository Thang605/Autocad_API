using Autodesk.AutoCAD.Runtime;

using MyFirstProject.Shared.Cad;

using Application = Autodesk.AutoCAD.ApplicationServices.Application;

[assembly: CommandClass(typeof(MyFirstProject.Commands.AT.DimPolyline.AT_Dim_Polyline_Command))]

namespace MyFirstProject.Commands.AT.DimPolyline
{
    /// <summary>
    /// [D2] Dim toàn bộ Polyline.
    /// File lệnh CHỈ mở Form và gọi Service - không viết logic xử lý ở đây.
    /// </summary>
    public class AT_Dim_Polyline_Command
    {
        [CommandMethod("AT_Dim_Polyline")]
        public static void Execute()
        {
            CommandGuard.Run("AT_Dim_Polyline", (doc, db, ed) =>
            {
                DimPolylineOptions options;
                using (var form = new DimPolylineForm(db, ed))
                {
                    if (Application.ShowModalDialog(form) != System.Windows.Forms.DialogResult.OK)
                    {
                        ed.WriteMessage("\n[AT_Dim_Polyline] Đã hủy lệnh.");
                        return;
                    }
                    options = form.Options;
                }

                int processed = DimPolylineService.Execute(db, ed, options);
                ed.WriteMessage($"\n[AT_Dim_Polyline] Hoàn thành: {processed} đối tượng.");
            });
        }
    }
}
