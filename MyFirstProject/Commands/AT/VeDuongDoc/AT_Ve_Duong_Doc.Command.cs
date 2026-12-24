using Autodesk.AutoCAD.Runtime;

using MyFirstProject.Shared.Cad;

using Application = Autodesk.AutoCAD.ApplicationServices.Application;

[assembly: CommandClass(typeof(MyFirstProject.Commands.AT.VeDuongDoc.AT_Ve_Duong_Doc_Command))]

namespace MyFirstProject.Commands.AT.VeDuongDoc
{
    /// <summary>
    /// [DD] Vẽ đường theo độ dốc.
    /// File lệnh CHỈ mở Form và gọi Service - không viết logic xử lý ở đây.
    /// </summary>
    public class AT_Ve_Duong_Doc_Command
    {
        [CommandMethod("AT_Ve_Duong_Doc")]
        public static void Execute()
        {
            CommandGuard.Run("AT_Ve_Duong_Doc", (doc, db, ed) =>
            {
                VeDuongDocOptions options;
                using (var form = new VeDuongDocForm(db, ed))
                {
                    if (Application.ShowModalDialog(form) != System.Windows.Forms.DialogResult.OK)
                    {
                        ed.WriteMessage("\n[AT_Ve_Duong_Doc] Đã hủy lệnh.");
                        return;
                    }
                    options = form.Options;
                }

                int processed = VeDuongDocService.Execute(db, ed, options);
                ed.WriteMessage($"\n[AT_Ve_Duong_Doc] Hoàn thành: {processed} đối tượng.");
            });
        }
    }
}
