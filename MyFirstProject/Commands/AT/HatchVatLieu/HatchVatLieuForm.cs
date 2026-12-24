using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using MyFirstProject.Shared.UI;
using MyFirstProject.Shared.Cad;

namespace MyFirstProject.Commands.AT.HatchVatLieu;

internal sealed partial class HatchVatLieuForm : QuickDraftForm<HatchVatLieuOptions>
{
    public HatchVatLieuForm(Database db, Editor ed) : base(db, ed, "[HT] Hatch vật liệu")
    {
        BuildParameters();
        BuildLayout("BTCT: chọn cả biên ngoài và đai kín. Các mẫu khác chỉ dùng cho biên riêng, không có lõi.", "09_HATCH", DraftStyle.Layer);
        BindSettings();
    }

    protected override void PickInputs()
    {
        if (Options.Material == 0)
            Select("Chọn đúng hai biên kín: bao ngoài và đai (lõi trống)", "LWPOLYLINE,CIRCLE", 2);
        else
            Select("Chọn các biên kín riêng biệt, không có lõi thép", "LWPOLYLINE,CIRCLE");
    }
}
