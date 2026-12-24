using MyFirstProject.Shared.Cad.Rebar2D;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Geometry;
using Autodesk.AutoCAD.DatabaseServices;
using WinFormsComboBox = System.Windows.Forms.ComboBox;
using WinFormsButton = System.Windows.Forms.Button;

namespace MyFirstProject.Shared.UI;

// Các tùy chọn in và thao tác canvas giống nhau ở ba hộp thoại thép.
internal sealed class RebarFields
{
    private readonly WinFormsComboBox _unit = new() { DropDownStyle = ComboBoxStyle.DropDownList };
    private readonly NumericUpDown _scale = Integer(20, 1, 10000);
    private static readonly int[] Factors = [1, 10, 1000];

    public RebarFields() => _unit.Items.AddRange(["Milimét (1 đơn vị = 1 mm)", "Centimét (1 đơn vị = 10 mm)", "Mét (1 đơn vị = 1.000 mm)"]);
    public FieldGroup BuildGroup(ToolTip tips) => new FieldGroup("Trình bày", tips)
        .AddRow("Đơn vị DWG:", _unit, tooltip: "Đơn vị thực tế khi đo hình vẽ, không đổi INSUNITS.")
        .AddRow("Tỷ lệ in 1 :", _scale, tooltip: "Chỉ thay đổi cỡ chữ, không phóng hình học.");

    public DraftUnits Read() => new(_unit.SelectedIndex < 0 ? 0 : Factors[_unit.SelectedIndex], (int)_scale.Value);
    public DraftUnits Required()
    {
        var u = Read();
        if (u.MmPerUnit == 0) throw new ArgumentException("Chọn đơn vị thực tế của bản vẽ.");
        return u;
    }
    public void Restore(DraftUnits u)
    {
        _unit.SelectedIndex = Array.IndexOf(Factors, u.MmPerUnit);
        PersistentState.SetValueSafe(_scale, u.Scale);
    }
    public static NumericUpDown Integer(int value, int min = 1, int max = 100000) => FormBuilder.Number(min, max, value, 0);

    public static FlowLayoutPanel Buttons(Form form, string title, Action action)
    {
        WinFormsButton ok = FormBuilder.ActionButton(title, ButtonKind.Primary, 175);
        WinFormsButton cancel = FormBuilder.ActionButton("Hủy");
        cancel.DialogResult = DialogResult.Cancel;
        form.AcceptButton = ok;
        form.CancelButton = cancel;
        ok.Click += (_, _) => Try(form, action);
        return FormBuilder.ButtonBar(ok, cancel);
    }

    public static void Try(Form form, Action action)
    {
        try { action(); }
        catch (Exception ex) { MessageBox.Show(form, ex.Message, form.Text, MessageBoxButtons.OK, MessageBoxIcon.Warning); }
    }

    public static Point3d? Point(Form form, Editor ed, string prompt, Point3d? start = null)
    {
        using var interaction = ed.StartUserInteraction(form);
        var opts = new PromptPointOptions("\n" + prompt + ": ");
        // GetPoint và BasePoint dùng UCS, toàn bộ điểm trong dịch vụ vẽ dùng WCS.
        var ucs = ed.CurrentUserCoordinateSystem;
        if (start.HasValue)
        {
            opts.UseBasePoint = true;
            opts.BasePoint = start.Value.TransformBy(ucs.Inverse());
        }
        var result = ed.GetPoint(opts);
        return result.Status == PromptStatus.OK ? result.Value.TransformBy(ucs) : null;
    }
}
