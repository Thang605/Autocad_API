using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using MyFirstProject.Shared.UI;
using MyFirstProject.Shared.Cad;

namespace MyFirstProject.Commands.AT.PhongToChiTiet;

internal sealed partial class PhongToChiTietForm : QuickDraftForm<PhongToChiTietOptions>
{
    public PhongToChiTietForm(Database db, Editor ed) : base(db, ed, "[CT] Phóng to chi tiết")
    {
        BuildParameters();
        BuildLayout("Sao chép chi tiết từ điểm gốc đến vị trí mới, hiệu chỉnh chữ và Dim.", "01_TEXT", DraftStyle.Detail);
        BindSettings();
    }

    protected override void PickInputs()
    {
        Select("Chọn đường, chữ, Dim, MLeader hoặc Hatch để phóng", "LINE,LWPOLYLINE,ARC,CIRCLE,ELLIPSE,SPLINE,TEXT,MTEXT,DIMENSION,MULTILEADER,HATCH");
        Point("Điểm gốc của chi tiết");
        Point("Điểm đặt bản phóng");
    }
}
