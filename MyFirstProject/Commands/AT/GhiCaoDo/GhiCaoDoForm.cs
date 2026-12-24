using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using MyFirstProject.Shared.UI;
using MyFirstProject.Shared.Cad;

namespace MyFirstProject.Commands.AT.GhiCaoDo;

internal sealed partial class GhiCaoDoForm : QuickDraftForm<GhiCaoDoOptions>
{
    public GhiCaoDoForm(Database db, Editor ed) : base(db, ed, "[CD] Ghi cao độ theo mốc")
    {
        BuildParameters();
        BuildLayout("Chọn mốc rồi chọn các điểm ghi cao độ theo chênh lệch Y trên bản vẽ.", "01_TEXT", DraftStyle.Text);
        BindSettings();
    }

    protected override void PickInputs()
    {
        Point("Chọn điểm mốc cao độ");
        Series("Chọn điểm cần ghi cao độ", 1);
    }
}
