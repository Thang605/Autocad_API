using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Geometry;
using MyFirstProject.Shared.Cad.Rebar2D;
using MyFirstProject.Shared.UI;

namespace MyFirstProject.Commands.AT.BoTriThep2D;

internal sealed partial class BoTriThep2DForm : Form
{
    private readonly Database _db;
    private readonly Editor _ed;
    public BoTriThep2DOptions Options { get; private set; } = null!;

    public BoTriThep2DForm(Database db, Editor ed)
    {
        _db = db;
        _ed = ed;
        BuildLayout();
        RestoreLastSettings();
        foreach (var n in Inputs()) n.ValueChanged += (_, _) => Preview();
        _members.ValueChanged += (_, _) => Preview();
        _name.TextChanged += (_, _) => Preview();
        Preview();
        FormClosing += (_, _) => SaveCurrentSettings();
    }

    private BoTriThep2DOptions Read() => new(_name.Text.Trim(), (int)_members.Value,
        new BeamSpec((int)_width.Value, (int)_height.Value, (int)_length.Value, (int)_cover.Value,
            (int)_topCount.Value, (int)_topDia.Value, (int)_bottomCount.Value, (int)_bottomDia.Value,
            (int)_tieDia.Value, (int)_step.Value, (int)_tieExtra.Value, (int)_topExtra.Value, (int)_bottomExtra.Value),
        _fields.Read(), _auto.Checked);

    private void Preview()
    {
        var o = Read();
        try
        {
            var b = o.Spec.Layout(o.Name, o.Members);
            _summary.Text = $"{b.Stirrups.Count} đai/CK, a thực = {b.Stirrups.Pitch:0.##} mm   |   {o.Members} CK: {b.Bars.Sum(x => x.WeightKg):N2} kg";
        }
        catch (ArgumentException ex) { _summary.Text = ex.Message; }
    }

    private void Insert()
    {
        var o = Read();
        var u = _fields.Required();
        o.Spec.Layout(o.Name, o.Members);
        var first = RebarFields.Point(this, _ed, "Chọn góc trái dưới mặt cắt ngang");
        if (first is not Point3d section) return;
        double gap = u.U(o.Spec.Width + (88 + o.Name.Length * 4) * u.Scale);
        Point3d? next = o.AutoPlace ? section + Vector3d.XAxis * gap :
            RebarFields.Point(this, _ed, "Chọn góc trái dưới mặt cắt dọc");
        if (next is not Point3d elevation) return;
        if (elevation.DistanceTo(section) < 1e-8) throw new ArgumentException("Hai điểm chèn bị trùng.");
        Options = o with { Section = section, Elevation = elevation };
        DialogResult = DialogResult.OK;
    }
}
