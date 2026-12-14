using Autodesk.AutoCAD.Runtime;

[assembly: CommandClass(typeof(MyFirstProject.Commands.CTS.DieuChinhDuongTuNhien.CTS_Dieu_Chinh_Duong_Tu_Nhien_Command))]

namespace MyFirstProject.Commands.CTS.DieuChinhDuongTuNhien
{
    public class CTS_Dieu_Chinh_Duong_Tu_Nhien_Command
    {
        [CommandMethod("CTS_Dieu_Chinh_Duong_Tu_Nhien")]
        public static void CTSVDieuChinhDuongTuNhien()
        {
            DieuChinhDuongTuNhienService.Execute();
        }
    }
}
