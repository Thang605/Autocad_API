using Autodesk.AutoCAD.Runtime;

using MyFirstProject.Shared.Cad;

using Application = Autodesk.AutoCAD.ApplicationServices.Application;

[assembly: CommandClass(typeof(MyFirstProject.Commands.AT.GhiCaoDo.AT_Ghi_Cao_Do_Command))]

namespace MyFirstProject.Commands.AT.GhiCaoDo
{
    /// <summary>
    /// [CD] Ghi cao độ theo mốc.
    /// File lệnh CHỈ mở Form và gọi Service - không viết logic xử lý ở đây.
    /// </summary>
    public class AT_Ghi_Cao_Do_Command
    {
        [CommandMethod("AT_Ghi_Cao_Do")]
        public static void Execute()
        {
            CommandGuard.Run("AT_Ghi_Cao_Do", (doc, db, ed) =>
            {
                GhiCaoDoOptions options;
                using (var form = new GhiCaoDoForm(db, ed))
                {
                    if (Application.ShowModalDialog(form) != System.Windows.Forms.DialogResult.OK)
                    {
                        ed.WriteMessage("\n[AT_Ghi_Cao_Do] Đã hủy lệnh.");
                        return;
                    }
                    options = form.Options;
                }

                int processed = GhiCaoDoService.Execute(db, ed, options);
                ed.WriteMessage($"\n[AT_Ghi_Cao_Do] Hoàn thành: {processed} đối tượng.");
            });
        }
    }
}
