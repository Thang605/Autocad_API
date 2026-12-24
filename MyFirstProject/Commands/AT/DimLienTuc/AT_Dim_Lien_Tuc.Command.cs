using Autodesk.AutoCAD.Runtime;

using MyFirstProject.Shared.Cad;

using Application = Autodesk.AutoCAD.ApplicationServices.Application;

[assembly: CommandClass(typeof(MyFirstProject.Commands.AT.DimLienTuc.AT_Dim_Lien_Tuc_Command))]

namespace MyFirstProject.Commands.AT.DimLienTuc
{
    /// <summary>
    /// [D1] Dim liên tục qua các điểm.
    /// File lệnh CHỈ mở Form và gọi Service - không viết logic xử lý ở đây.
    /// </summary>
    public class AT_Dim_Lien_Tuc_Command
    {
        [CommandMethod("AT_Dim_Lien_Tuc")]
        public static void Execute()
        {
            CommandGuard.Run("AT_Dim_Lien_Tuc", (doc, db, ed) =>
            {
                DimLienTucOptions options;
                using (var form = new DimLienTucForm(db, ed))
                {
                    if (Application.ShowModalDialog(form) != System.Windows.Forms.DialogResult.OK)
                    {
                        ed.WriteMessage("\n[AT_Dim_Lien_Tuc] Đã hủy lệnh.");
                        return;
                    }
                    options = form.Options;
                }

                int processed = DimLienTucService.Execute(db, ed, options);
                ed.WriteMessage($"\n[AT_Dim_Lien_Tuc] Hoàn thành: {processed} đối tượng.");
            });
        }
    }
}
