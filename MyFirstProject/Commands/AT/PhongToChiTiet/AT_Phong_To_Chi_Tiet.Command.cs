using Autodesk.AutoCAD.Runtime;

using MyFirstProject.Shared.Cad;

using Application = Autodesk.AutoCAD.ApplicationServices.Application;

[assembly: CommandClass(typeof(MyFirstProject.Commands.AT.PhongToChiTiet.AT_Phong_To_Chi_Tiet_Command))]

namespace MyFirstProject.Commands.AT.PhongToChiTiet
{
    /// <summary>
    /// [CT] Phóng to chi tiết.
    /// File lệnh CHỈ mở Form và gọi Service - không viết logic xử lý ở đây.
    /// </summary>
    public class AT_Phong_To_Chi_Tiet_Command
    {
        [CommandMethod("AT_Phong_To_Chi_Tiet")]
        public static void Execute()
        {
            CommandGuard.Run("AT_Phong_To_Chi_Tiet", (doc, db, ed) =>
            {
                PhongToChiTietOptions options;
                using (var form = new PhongToChiTietForm(db, ed))
                {
                    if (Application.ShowModalDialog(form) != System.Windows.Forms.DialogResult.OK)
                    {
                        ed.WriteMessage("\n[AT_Phong_To_Chi_Tiet] Đã hủy lệnh.");
                        return;
                    }
                    options = form.Options;
                }

                int processed = PhongToChiTietService.Execute(db, ed, options);
                ed.WriteMessage($"\n[AT_Phong_To_Chi_Tiet] Hoàn thành: {processed} đối tượng.");
            });
        }
    }
}
