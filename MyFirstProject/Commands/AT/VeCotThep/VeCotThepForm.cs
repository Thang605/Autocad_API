using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using MyFirstProject.Shared.UI;
using MyFirstProject.Shared.Cad;

namespace MyFirstProject.Commands.AT.VeCotThep;

internal sealed partial class VeCotThepForm : QuickDraftForm<VeCotThepOptions>
{
    public VeCotThepForm(Database db, Editor ed) : base(db, ed, "[VC] Vẽ thép chủ và đai")
    {
        BuildParameters();
        BuildLayout("Chọn góc trái dưới tiết diện chữ nhật. Bố trí hai hàng thép và đai kín.", "06_THEP", DraftStyle.Layer);
        BindSettings();
    }

    protected override void PickInputs()
    {
        Point("Góc trái dưới tiết diện bê tông");
    }

    protected override void ValidateParameters()
    {
        _ = QuickDraftMath.Bars(Options.Width, Options.Height, Options.Cover, Options.Tie, Options.Diameter, Options.Count);
    }
}
