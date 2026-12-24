using Autodesk.AutoCAD.Runtime;

using MyFirstProject.Shared.Cad;

using Application = Autodesk.AutoCAD.ApplicationServices.Application;

[assembly: CommandClass(typeof(MyFirstProject.Commands.AT.OffsetLienTiep.AT_Offset_Lien_Tiep_Command))]

namespace MyFirstProject.Commands.AT.OffsetLienTiep
{
    /// <summary>
    /// [OO] Offset liên tiếp.
    /// File lệnh CHỈ mở Form và gọi Service - không viết logic xử lý ở đây.
    /// </summary>
    public class AT_Offset_Lien_Tiep_Command
    {
        [CommandMethod("AT_Offset_Lien_Tiep")]
        public static void Execute()
        {
            CommandGuard.Run("AT_Offset_Lien_Tiep", (doc, db, ed) =>
            {
                OffsetLienTiepOptions options;
                using (var form = new OffsetLienTiepForm(db, ed))
                {
                    if (Application.ShowModalDialog(form) != System.Windows.Forms.DialogResult.OK)
                    {
                        ed.WriteMessage("\n[AT_Offset_Lien_Tiep] Đã hủy lệnh.");
                        return;
                    }
                    options = form.Options;
                }

                int processed = OffsetLienTiepService.Execute(db, ed, options);
                ed.WriteMessage($"\n[AT_Offset_Lien_Tiep] Hoàn thành: {processed} đối tượng.");
            });
        }
    }
}
