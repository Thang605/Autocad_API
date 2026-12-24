using Autodesk.AutoCAD.Runtime;

using MyFirstProject.Shared.Cad;

using Application = Autodesk.AutoCAD.ApplicationServices.Application;

[assembly: CommandClass(typeof(MyFirstProject.Commands.AT.GhiChuVatLieu.AT_Ghi_Chu_Vat_Lieu_Command))]

namespace MyFirstProject.Commands.AT.GhiChuVatLieu
{
    /// <summary>
    /// [ML] Ghi chú vật liệu.
    /// File lệnh CHỈ mở Form và gọi Service - không viết logic xử lý ở đây.
    /// </summary>
    public class AT_Ghi_Chu_Vat_Lieu_Command
    {
        [CommandMethod("AT_Ghi_Chu_Vat_Lieu")]
        public static void Execute()
        {
            CommandGuard.Run("AT_Ghi_Chu_Vat_Lieu", (doc, db, ed) =>
            {
                GhiChuVatLieuOptions options;
                using (var form = new GhiChuVatLieuForm(db, ed))
                {
                    if (Application.ShowModalDialog(form) != System.Windows.Forms.DialogResult.OK)
                    {
                        ed.WriteMessage("\n[AT_Ghi_Chu_Vat_Lieu] Đã hủy lệnh.");
                        return;
                    }
                    options = form.Options;
                }

                int processed = GhiChuVatLieuService.Execute(db, ed, options);
                ed.WriteMessage($"\n[AT_Ghi_Chu_Vat_Lieu] Hoàn thành: {processed} đối tượng.");
            });
        }
    }
}
