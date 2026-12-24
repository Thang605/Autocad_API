using Autodesk.AutoCAD.Runtime;

using MyFirstProject.Shared.Cad;

using Application = Autodesk.AutoCAD.ApplicationServices.Application;

[assembly: CommandClass(typeof(MyFirstProject.Commands.AT.VeTimGiuaHaiDuong.AT_Ve_Tim_Giua_Hai_Duong_Command))]

namespace MyFirstProject.Commands.AT.VeTimGiuaHaiDuong
{
    /// <summary>
    /// [XX] Vẽ tim giữa hai đường.
    /// File lệnh CHỈ mở Form và gọi Service - không viết logic xử lý ở đây.
    /// </summary>
    public class AT_Ve_Tim_Giua_Hai_Duong_Command
    {
        [CommandMethod("AT_Ve_Tim_Giua_Hai_Duong")]
        public static void Execute()
        {
            CommandGuard.Run("AT_Ve_Tim_Giua_Hai_Duong", (doc, db, ed) =>
            {
                VeTimGiuaHaiDuongOptions options;
                using (var form = new VeTimGiuaHaiDuongForm(db, ed))
                {
                    if (Application.ShowModalDialog(form) != System.Windows.Forms.DialogResult.OK)
                    {
                        ed.WriteMessage("\n[AT_Ve_Tim_Giua_Hai_Duong] Đã hủy lệnh.");
                        return;
                    }
                    options = form.Options;
                }

                int processed = VeTimGiuaHaiDuongService.Execute(db, ed, options);
                ed.WriteMessage($"\n[AT_Ve_Tim_Giua_Hai_Duong] Hoàn thành: {processed} đối tượng.");
            });
        }
    }
}
