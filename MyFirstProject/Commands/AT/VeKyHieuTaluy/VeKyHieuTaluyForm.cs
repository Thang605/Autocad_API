using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using MyFirstProject.Shared.UI;
using MyFirstProject.Shared.Cad;

namespace MyFirstProject.Commands.AT.VeKyHieuTaluy;

internal sealed partial class VeKyHieuTaluyForm : QuickDraftForm<VeKyHieuTaluyOptions>
{
    public VeKyHieuTaluyForm(Database db, Editor ed) : base(db, ed, "[TL] Vẽ ký hiệu taluy")
    {
        BuildParameters();
        BuildLayout("Chọn đường đỉnh mái và một điểm phía chân để rải vạch dài, ngắn.", "14_HA_TANG_TALUY", DraftStyle.Layer);
        BindSettings();
    }

    protected override void PickInputs()
    {
        Select("Chọn đường đỉnh mái", "LINE,LWPOLYLINE,ARC,CIRCLE", 1);
        Point("Chọn phía chân mái");
    }
}
