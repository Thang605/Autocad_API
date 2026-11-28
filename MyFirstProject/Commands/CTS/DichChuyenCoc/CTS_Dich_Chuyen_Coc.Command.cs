using Autodesk.AutoCAD.Runtime;
using MyFirstProject.Shared.Cad;
using Application = Autodesk.AutoCAD.ApplicationServices.Application;

[assembly: CommandClass(typeof(MyFirstProject.Commands.CTS.DichChuyenCoc.CTS_Dich_Chuyen_Coc_Command))]
namespace MyFirstProject.Commands.CTS.DichChuyenCoc;

/// <summary>Mở một hộp thoại duy nhất để xem trước và dịch cọc.</summary>
public class CTS_Dich_Chuyen_Coc_Command
{
    /// <summary>Chạy workflow modal; không chuyển hướng sang các lệnh legacy.</summary>
    [CommandMethod("CTS_Dich_Chuyen_Coc")]
    public static void Execute()
    {
        CommandGuard.Run("CTS_Dich_Chuyen_Coc", (doc, db, ed) =>
        {
            using var form = new DichChuyenCocForm(db, ed);
            Application.ShowModalDialog(form);
        });
    }
}
