using Autodesk.AutoCAD.Runtime;

using MyFirstProject.Shared.Cad;

using Application = Autodesk.AutoCAD.ApplicationServices.Application;

[assembly: CommandClass(typeof(MyFirstProject.Commands.AT.TongDaiLuong.AT_Tong_Dai_Luong_Command))]

namespace MyFirstProject.Commands.AT.TongDaiLuong
{
    /// <summary>
    /// Tổng đại lượng.
    /// File lệnh CHỈ mở Form và gọi Service - không viết logic xử lý ở đây.
    /// </summary>
    public class AT_Tong_Dai_Luong_Command
    {
        [CommandMethod("AT_Tong_Dai_Luong")]
        public static void Execute()
        {
            CommandGuard.Run("AT_Tong_Dai_Luong", (doc, db, ed) =>
            {
                TongDaiLuongOptions options;
                using (var form = new TongDaiLuongForm(doc))
                {
                    if (Application.ShowModalDialog(form) != System.Windows.Forms.DialogResult.OK || !form.ValidateInputs())
                    {
                        ed.WriteMessage("\n[AT_Tong_Dai_Luong] Đã hủy lệnh.");
                        return;
                    }
                    options = form.Options;
                }

                TongDaiLuongService.Execute(doc, options);
                ed.WriteMessage($"\n[AT_Tong_Dai_Luong] Hoàn thành: {options.SourceIds.Length} đối tượng.");
            });
        }
    }
}
