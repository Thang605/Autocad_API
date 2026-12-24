using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Geometry;
using MyFirstProject.Shared.UI;

namespace MyFirstProject.Commands.AT.ThongKeThep;

internal sealed partial class ThongKeThepForm : Form
{
    private readonly Database _db;
    private readonly Editor _ed;
    private ObjectId[] _sources = [];
    public ThongKeThepOptions Options { get; private set; } = null!;

    public ThongKeThepForm(Database db, Editor ed)
    {
        _db = db;
        _ed = ed;
        BuildLayout();
        RestoreLastSettings();
        RebarFields.Try(this, RefreshSummary);
        FormClosing += (_, _) => SaveCurrentSettings();
    }

    private void Pick()
    {
        var filter = new SelectionFilter([new TypedValue((int)DxfCode.Start, "INSERT")]);
        var prompt = new PromptSelectionOptions { MessageForAdding = "\nChọn block mặt cắt ngang, dọc hoặc dãy thép: " };
        PromptSelectionResult selection;
        using (_ed.StartUserInteraction(this)) selection = _ed.GetSelection(prompt, filter);
        if (selection.Status != PromptStatus.OK) return;
        _sources = selection.Value.GetObjectIds();
        RefreshSummary();
    }

    private void RefreshSummary()
    {
        _summary.Text = "Chưa có dữ liệu thép hợp lệ";
        _quantity.Text = "";
        if (_sources.Length == 0) return;
        using var wait = FormBuilder.WaitCursor(this);
        var data = ThongKeThepService.Scan(_db, _sources);
        _summary.Text = $"{data.Views} hình / {data.Groups} bộ • bỏ qua {data.Ignored} block";
        _quantity.Text = $"{data.Rows.Length} dòng • {data.Rows.Sum(x => x.TotalCount)} thanh • {data.Rows.Sum(x => x.TotalM):N3} m • {data.Rows.Sum(x => x.WeightKg):N2} kg";
    }

    private void Insert()
    {
        var units = _fields.Required();
        if (_sources.Length == 0) throw new ArgumentException("Chọn các block thép cần thống kê.");
        RefreshSummary();
        if (RebarFields.Point(this, _ed, "Chọn góc trên bên trái bảng thống kê") is not Point3d insertion) return;
        Options = new(_sources, units, _byDia.Checked, insertion);
        DialogResult = DialogResult.OK;
    }
}
