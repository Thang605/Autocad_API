using Autodesk.AutoCAD.Runtime;

using MyFirstProject.Shared.Cad;

using Application = Autodesk.AutoCAD.ApplicationServices.Application;

[assembly: CommandClass(typeof(MyFirstProject.Commands.AT.VeKyHieuTaluy.AT_Ve_Ky_Hieu_Taluy_Command))]

namespace MyFirstProject.Commands.AT.VeKyHieuTaluy
{
    /// <summary>
    /// [TL] Vẽ ký hiệu taluy.
    /// File lệnh CHỈ mở Form và gọi Service - không viết logic xử lý ở đây.
    /// </summary>
    public class AT_Ve_Ky_Hieu_Taluy_Command
    {
        [CommandMethod("AT_Ve_Ky_Hieu_Taluy")]
        public static void Execute()
        {
            CommandGuard.Run("AT_Ve_Ky_Hieu_Taluy", (doc, db, ed) =>
            {
                VeKyHieuTaluyOptions options;
                using (var form = new VeKyHieuTaluyForm(db, ed))
                {
                    if (Application.ShowModalDialog(form) != System.Windows.Forms.DialogResult.OK)
                    {
                        ed.WriteMessage("\n[AT_Ve_Ky_Hieu_Taluy] Đã hủy lệnh.");
                        return;
                    }
                    options = form.Options;
                }

                int processed = VeKyHieuTaluyService.Execute(db, ed, options);
                ed.WriteMessage($"\n[AT_Ve_Ky_Hieu_Taluy] Hoàn thành: {processed} đối tượng.");
            });
        }
    }
}
