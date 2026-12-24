using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Geometry;
using MyFirstProject.Shared.Cad;

namespace MyFirstProject.Shared.UI;

internal abstract partial class QuickDraftForm<T>
{
    private readonly System.Windows.Forms.Button _pick = FormBuilder.ActionButton("Chọn trên bản vẽ");
    private GroupBox BuildSelectionGroup(string instructions)
    {
        var group = new FieldGroup("3. Chọn dữ liệu   ·   XY theo WCS", _tip);
        var help = FormBuilder.Label(instructions);
        help.MaximumSize = new Size(550, 0);
        group.AddFullRow(help);
        _pick.Click += (_, _) => Pick();
        group.AddRow("Đã chọn", _summary, _pick, "Chọn lại thay thế toàn bộ dữ liệu lần trước. Esc giữ nguyên lựa chọn cũ.");
        return group.Box;
    }

    protected void ClearSelection()
    {
        Options.Sources.Clear();
        Options.Points.Clear();
        UpdateSummary();
    }

    private void UpdateSummary()
    {
        bool any = Options.Sources.Count > 0 || Options.Points.Count > 0;
        _summary.Text = any ? $"{Options.Sources.Count} đối tượng, {Options.Points.Count} điểm" : "Chưa có dữ liệu";
        _pick.Text = any ? "Chọn lại" : "Chọn trên bản vẽ";
        _draw.Text = any ? "Vẽ theo lựa chọn" : "Chọn và vẽ";
        AcceptButton = any ? _pick : _draw;
    }

    private bool Pick()
    {
        var savedIds = Options.Sources;
        var savedPoints = Options.Points;
        Options.Sources = [];
        Options.Points = [];
        try
        {
            _error.Text = "";
            EnsureActiveSpace();
            using (_ed.StartUserInteraction(this)) PickInputs();
            EnsureActiveSpace();
            UpdateSummary();
            return true;
        }
        catch (Exception ex)
        {
            Options.Sources = savedIds;
            Options.Points = savedPoints;
            _error.Text = ex is OperationCanceledException ? "Đã hủy chọn; giữ dữ liệu cũ." : ex.Message;
            return false;
        }
    }

    protected void Select(string prompt, string dxf, int exact = 0)
    {
        var opts = new PromptSelectionOptions { MessageForAdding = "\n" + prompt + ": ", AllowDuplicates = false,
            SingleOnly = exact == 1, SinglePickInSpace = exact == 1 };
        var filter = new SelectionFilter([new TypedValue((int)DxfCode.Start, dxf)]);
        var res = _ed.GetSelection(opts, filter);
        if (res.Status != PromptStatus.OK) throw new OperationCanceledException();
        Options.Sources = PersistentState.FilterAlive(res.Value.GetObjectIds(), _db);
        if (exact > 0 && Options.Sources.Count != exact)
            throw new ArgumentException($"Cần chọn đúng {exact} đối tượng khác nhau.");
        if (Options.Sources.Count is 0 or > 10000) throw new ArgumentException("Chọn từ 1 đến 10.000 đối tượng phù hợp.");
    }

    protected void Point(string prompt) => ReadPoint(prompt, false);

    protected void Series(string prompt, int minimum)
    {
        int start = Options.Points.Count;
        while (ReadPoint(prompt + " (Enter để kết thúc)", true)) { }
        if (Options.Points.Count - start < minimum) throw new ArgumentException($"Cần ít nhất {minimum} điểm.");
    }

    private bool ReadPoint(string prompt, bool allowEnd)
    {
        var opts = new PromptPointOptions("\n" + prompt + ": ") { AllowNone = allowEnd };
        if (Options.Points.Count != 0)
        {
            opts.UseBasePoint = true;
            opts.BasePoint = Options.Points[^1].TransformBy(_ed.CurrentUserCoordinateSystem.Inverse());
        }
        var result = _ed.GetPoint(opts);
        if (result.Status == PromptStatus.None && allowEnd) return false;
        if (result.Status != PromptStatus.OK) throw new OperationCanceledException();
        if (Options.Points.Count >= 10002) throw new ArgumentException("Quá nhiều điểm.");
        Options.Points.Add(result.Value.TransformBy(_ed.CurrentUserCoordinateSystem));
        return true;
    }
}
