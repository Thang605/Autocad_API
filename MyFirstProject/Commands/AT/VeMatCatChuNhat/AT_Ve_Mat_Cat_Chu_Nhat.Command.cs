using Autodesk.AutoCAD.Runtime;

using MyFirstProject.Shared.Cad;

using Application = Autodesk.AutoCAD.ApplicationServices.Application;

[assembly: CommandClass(typeof(MyFirstProject.Commands.AT.VeMatCatChuNhat.AT_Ve_Mat_Cat_Chu_Nhat_Command))]

namespace MyFirstProject.Commands.AT.VeMatCatChuNhat
{
    /// <summary>
    /// [RC] Vẽ mặt cắt chữ nhật.
    /// File lệnh CHỈ mở Form và gọi Service - không viết logic xử lý ở đây.
    /// </summary>
    public class AT_Ve_Mat_Cat_Chu_Nhat_Command
    {
        [CommandMethod("AT_Ve_Mat_Cat_Chu_Nhat")]
        public static void Execute()
        {
            CommandGuard.Run("AT_Ve_Mat_Cat_Chu_Nhat", (doc, db, ed) =>
            {
                VeMatCatChuNhatOptions options;
                using (var form = new VeMatCatChuNhatForm(db, ed))
                {
                    if (Application.ShowModalDialog(form) != System.Windows.Forms.DialogResult.OK)
                    {
                        ed.WriteMessage("\n[AT_Ve_Mat_Cat_Chu_Nhat] Đã hủy lệnh.");
                        return;
                    }
                    options = form.Options;
                }

                int processed = VeMatCatChuNhatService.Execute(db, ed, options);
                ed.WriteMessage($"\n[AT_Ve_Mat_Cat_Chu_Nhat] Hoàn thành: {processed} đối tượng.");
            });
        }
    }
}
