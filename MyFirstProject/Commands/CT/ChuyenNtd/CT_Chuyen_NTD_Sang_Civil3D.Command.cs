using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.Runtime;
using MyFirstProject.Shared.Cad;
using Application = Autodesk.AutoCAD.ApplicationServices.Application;

[assembly: CommandClass(typeof(MyFirstProject.Commands.CT.ChuyenNtd.CT_Chuyen_NTD_Sang_Civil3D_Command))]

namespace MyFirstProject.Commands.CT.ChuyenNtd;

public class CT_Chuyen_NTD_Sang_Civil3D_Command
{
    [CommandMethod("CT_Chuyen_NTD_Sang_Civil3D")]
    public static void Execute()
    {
        CommandGuard.Run("CT_Chuyen_NTD_Sang_Civil3D", (doc, db, ed) =>
        {
            using var form = new ChuyenNtdForm(ed);
            if (Application.ShowModalDialog(form) != DialogResult.OK || form.Result is not { } result) return;

            ed.WriteMessage($"\n[NTD] Đã tạo và kiểm tra: {result.Summary}");
            // Chuyển tài liệu trong ngữ cảnh ứng dụng, không phải trong sự kiện của form.
            Application.DocumentManager.ExecuteInApplicationContext(OpenDrawing, result.Path);
        });
    }

    private static void OpenDrawing(object state)
    {
        var path = (string)state;
        try
        {
            if (!File.Exists(path)) throw new FileNotFoundException("Không tìm thấy tệp tại đường dẫn đã lưu.");
            var documents = Application.DocumentManager;
            var drawing = documents.Open(path, false)
                ?? throw new IOException("Civil 3D không trả về bản vẽ.");
            documents.MdiActiveDocument = drawing;
        }
        catch (System.Exception ex)
        {
            Application.ShowAlertDialog($"Đã xuất DWG nhưng không thể tự mở hoặc chuyển sang bản vẽ mới.\n{ex.Message}\n\nMở thủ công: {path}");
        }
    }
}
