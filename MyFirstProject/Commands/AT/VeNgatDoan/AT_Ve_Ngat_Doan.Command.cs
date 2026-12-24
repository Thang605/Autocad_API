using Autodesk.AutoCAD.Runtime;

using MyFirstProject.Shared.Cad;

using Application = Autodesk.AutoCAD.ApplicationServices.Application;

[assembly: CommandClass(typeof(MyFirstProject.Commands.AT.VeNgatDoan.AT_Ve_Ngat_Doan_Command))]

namespace MyFirstProject.Commands.AT.VeNgatDoan
{
    /// <summary>
    /// [NG] Vẽ ký hiệu ngắt đoạn.
    /// File lệnh CHỈ mở Form và gọi Service - không viết logic xử lý ở đây.
    /// </summary>
    public class AT_Ve_Ngat_Doan_Command
    {
        [CommandMethod("AT_Ve_Ngat_Doan")]
        public static void Execute()
        {
            CommandGuard.Run("AT_Ve_Ngat_Doan", (doc, db, ed) =>
            {
                VeNgatDoanOptions options;
                using (var form = new VeNgatDoanForm(db, ed))
                {
                    if (Application.ShowModalDialog(form) != System.Windows.Forms.DialogResult.OK)
                    {
                        ed.WriteMessage("\n[AT_Ve_Ngat_Doan] Đã hủy lệnh.");
                        return;
                    }
                    options = form.Options;
                }

                int processed = VeNgatDoanService.Execute(db, ed, options);
                ed.WriteMessage($"\n[AT_Ve_Ngat_Doan] Hoàn thành: {processed} đối tượng.");
            });
        }
    }
}
