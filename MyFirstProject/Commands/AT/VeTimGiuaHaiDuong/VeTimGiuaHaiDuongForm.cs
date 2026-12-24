using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using MyFirstProject.Shared.UI;
using MyFirstProject.Shared.Cad;

namespace MyFirstProject.Commands.AT.VeTimGiuaHaiDuong;

internal sealed partial class VeTimGiuaHaiDuongForm : QuickDraftForm<VeTimGiuaHaiDuongOptions>
{
    public VeTimGiuaHaiDuongForm(Database db, Editor ed) : base(db, ed, "[XX] Vẽ tim giữa hai đường")
    {
        BuildParameters();
        BuildLayout("Chọn hai Line hoặc Polyline mở. Nối trung điểm theo chiều dài tương đối.", "07_TRUC", DraftStyle.Layer);
        BindSettings();
    }

    protected override void PickInputs()
    {
        Select("Chọn hai đường mở", "LINE,LWPOLYLINE", 2);
    }
}
