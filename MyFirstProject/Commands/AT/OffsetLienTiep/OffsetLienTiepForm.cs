using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using MyFirstProject.Shared.UI;
using MyFirstProject.Shared.Cad;

namespace MyFirstProject.Commands.AT.OffsetLienTiep;

internal sealed partial class OffsetLienTiepForm : QuickDraftForm<OffsetLienTiepOptions>
{
    public OffsetLienTiepForm(Database db, Editor ed) : base(db, ed, "[OO] Offset liên tiếp")
    {
        BuildParameters();
        BuildLayout("Chọn đường gốc và một điểm phía cần offset. Các bước được cộng dồn.", "04_BAO_BT", DraftStyle.Layer);
        BindSettings();
    }

    protected override void PickInputs()
    {
        Select("Chọn một đường cần offset", "LINE,LWPOLYLINE,ARC,CIRCLE", 1);
        Point("Chọn phía cần offset");
    }

    protected override void ValidateParameters()
    {
        _ = QuickDraftMath.Offsets(Options.Steps);
    }
}
