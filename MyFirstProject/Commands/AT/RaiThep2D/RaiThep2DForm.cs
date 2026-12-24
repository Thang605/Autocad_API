using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Geometry;
using MyFirstProject.Shared.Cad.Rebar2D;
using MyFirstProject.Shared.UI;

namespace MyFirstProject.Commands.AT.RaiThep2D;

internal sealed partial class RaiThep2DForm : Form
{
    private readonly Database _db;
    private readonly Editor _ed;
    private ObjectId _source = ObjectId.Null;
    public RaiThep2DOptions Options { get; private set; } = null!;

    public RaiThep2DForm(Database db, Editor ed)
    {
        _db = db;
        _ed = ed;
        BuildLayout();
        RestoreLastSettings();
        _mode.SelectedIndexChanged += (_, _) => UpdateMode();
        UpdateMode();
        UpdateSource();
        FormClosing += (_, _) => SaveCurrentSettings();
    }

    private void UpdateMode()
    {
        _step.Enabled = _mode.SelectedIndex == 0;
        _count.Enabled = !_step.Enabled;
    }

    private void UpdateSource() => _sourceLabel.Text = _source.IsNull ? "Chưa chọn" : $"Đã chọn: {_source.Handle}";

    private void Pick()
    {
        var opts = new PromptEntityOptions("\nChọn Line hoặc Polyline 2D làm tim một thanh: ");
        opts.SetRejectMessage("\nChỉ nhận Line hoặc Polyline 2D.");
        opts.AddAllowedClass(typeof(Line), true);
        opts.AddAllowedClass(typeof(Polyline), true);
        using var interaction = _ed.StartUserInteraction(this);
        var result = _ed.GetEntity(opts);
        if (result.Status != PromptStatus.OK) return;
        _source = result.ObjectId;
        UpdateSource();
    }

    private RaiThep2DOptions Read() => new(_name.Text.Trim(), _mark.Text.Trim(), (int)_members.Value,
        (int)_dia.Value, _mode.SelectedIndex == 0, (int)_step.Value, (int)_count.Value,
        (int)_extra.Value, _fields.Read(), _source);

    private void Insert()
    {
        _fields.Required();
        if (!PersistentState.IsAlive(_source, _db)) throw new ArgumentException("Hãy chọn đường tim thanh mẫu.");
        if (RebarFields.Point(this, _ed, "Chọn tim thanh đầu tiên") is not Point3d a) return;
        if (RebarFields.Point(this, _ed, "Chọn tim thanh cuối cùng", a) is not Point3d b) return;
        var o = Read() with { First = a, Last = b };
        using var tr = _db.TransactionManager.StartTransaction();
        var (bar, dist) = RaiThep2DService.Measure(_db, tr, o);
        tr.Commit();
        string note = $"{bar.Member} ({bar.Mark}) • {bar.Count}Ø{bar.Diameter}/CK • a={dist.Pitch:0.##} mm\n" +
            $"L một thanh = {bar.LengthMm:0.##} mm. Tổng {bar.Members} CK: {bar.WeightKg:N2} kg.\nVẽ dãy thép?";
        if (MessageBox.Show(this, note, Text, MessageBoxButtons.OKCancel, MessageBoxIcon.Information) != DialogResult.OK) return;
        Options = o;
        DialogResult = DialogResult.OK;
    }
}
