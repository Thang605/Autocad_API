using System.Globalization;
using System.Windows.Forms;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Geometry;
using MyFirstProject.Shared.Geometry;
using MyFirstProject.Shared.UI;
using P = MyFirstProject.Shared.Civil.Catalogs.RoadPackageProfile;

namespace MyFirstProject.Commands.CTC.TaoMatCatDienHinh;

public partial class TaoMatCatDienHinhForm : Form
{
    private readonly Database _db;
    private readonly Editor _ed;
    private Point3d? _location;
    public TaoMatCatDienHinhOptions? Options { get; private set; }

    public TaoMatCatDienHinhForm(Database db, Editor ed)
    {
        _db = db;
        _ed = ed;
        BuildLayout();
        var styles = TaoMatCatDienHinhService.Styles(db);
        DrawingComboBoxes.Fill(_style, styles.Assemblies);
        DrawingComboBoxes.Fill(_codes, styles.Codes);
        RestoreLastSettings();
        FormClosing += (_, _) => SaveCurrentSettings();
    }

    private void PickLocation(object? sender, EventArgs e)
    {
        using (_ed.StartUserInteraction(this))
        {
            var result = _ed.GetPoint("\nChọn tim mặt cắt điển hình: ");
            if (result.Status != PromptStatus.OK) return;
            _location = result.Value.TransformBy(_ed.CurrentUserCoordinateSystem);
        }
        _point.Text = _location.Value.ToString();
    }

    private void ChoosePackage(int i)
    {
        using var dialog = new OpenFileDialog
        {
            Title = "Chọn gói " + Roles[i], Filter = "Subassembly Composer (*.pkt)|*.pkt",
            CheckFileExists = true, Multiselect = false, RestoreDirectory = true
        };
        if (dialog.ShowDialog(this) != DialogResult.OK) return;
        _paths[i].Text = dialog.FileName;
        _paths[i].SelectionStart = _paths[i].Text.Length;
        _paths[i].ScrollToCaret();
        _trust.Checked = false;
    }

    private void UseExample(object? sender, EventArgs e)
    {
        string[] values = ["3,50", "-2", "1", "-5", "2/3", "1", "0,05; 0,07; 0,18"];
        for (int i = 0; i < values.Length; i++) _left[i].Text = _right[i].Text = values[i];
    }

    private static double Number(string text, string field, bool ratio = false)
    {
        static double Parse(string x) => double.TryParse(x.Trim().Replace(',', '.'),
            NumberStyles.AllowDecimalPoint | NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out double value)
            ? value : double.NaN;
        var parts = text.Split('/');
        var value = ratio && parts.Length == 2 ? Parse(parts[0]) / Parse(parts[1]) : Parse(text);
        return double.IsFinite(value) ? value : throw new ArgumentException($"{field}: cần nhập số hợp lệ.");
    }

    private static (AssemblySideSpec Side, double[] Layers) ReadSide(TextBox[] fields, string name)
    {
        double Read(int i) => Number(fields[i].Text, name + " • " + Titles[i], i is 4 or 5);
        return (new AssemblySideSpec(Read(0), Read(1) / 100, Read(2), Read(3) / 100, Read(4), Read(5)),
            fields[6].Text.Split(';').Select(t => Number(t, name + " • chiều dày lớp")).ToArray());
    }

    private TaoMatCatDienHinhOptions ReadOptionsFromControls()
    {
        if (_location == null) throw new ArgumentException("Hãy chọn điểm đặt tim trên bản vẽ.");
        var style = DrawingComboBoxes.GetSelectedId(_style);
        var codes = DrawingComboBoxes.GetSelectedId(_codes);
        if (!PersistentState.IsAlive(style, _db) || !PersistentState.IsAlive(codes, _db))
            throw new ArgumentException("Cần chọn đầy đủ hai kiểu hiển thị trong bản vẽ hiện hành.");
        if (_paths.Any(p => string.IsNullOrWhiteSpace(p.Text))) throw new ArgumentException("Chọn đủ ba gói PKT.");
        var left = ReadSide(_left, "Trái");
        var right = ReadSide(_right, "Phải");
        return new(_name.Text.Trim(), _location.Value, style, codes, _paths[0].Text, _paths[1].Text, _paths[2].Text,
            left.Side, left.Layers, right.Side, right.Layers, _trust.Checked);
    }

    private static string Describe(string title, int sign, AssemblySideSpec side, double[] layers)
    {
        double a = side.LaneWidth, b = side.ShoulderWidth, h = a * side.LaneSlope;
        return $"{title}: mặt {a:G8} m ({100 * side.LaneSlope:G6} %), lề {b:G8} m ({100 * side.ShoulderSlope:G6} %)\n" +
            $"  P_MD ({sign * a:G8}; {h:G8}) → mép lề ({sign * (a + b):G8}; {h + b * side.ShoulderSlope:G8}) m\n" +
            $"  Đắp/đào (V/H): {side.FillSlope:G8} / {side.CutSlope:G8} • {layers.Length} lớp: {string.Join("; ", layers)} m";
    }

    private void Confirm(object? sender, EventArgs e)
    {
        try
        {
            var o = ReadOptionsFromControls();
            o.Validate();
            var hashes = new List<string>();
            using (FormBuilder.WaitCursor(this))
            {
                for (int i = 0; i < Roles.Length; i++)
                {
                    using var package = P.Open(_paths[i].Text, Roles[i], o.Confirmed);
                    hashes.Add($"{Roles[i]}: {System.IO.Path.GetFileName(package.OriginalPath)} • {package.Hash[..12]}…");
                }
            }
            double width = o.Left.LaneWidth + o.Left.ShoulderWidth + o.Right.LaneWidth + o.Right.ShoulderWidth;
            string message = $"{o.Name} • nền {width:G8} m • tọa độ tương đối với tim\n\n" +
                Describe("Trái", -1, o.Left, o.LeftLayers) + "\n" + Describe("Phải", 1, o.Right, o.RightLayers) +
                "\n\nĐã đối chiếu SHA-256:\n" + string.Join("\n", hashes) +
                "\n\nĐây là hình học dự kiến, chưa gán địa hình. Nạp và nhúng ba gói để tạo Assembly?";
            if (MessageBox.Show(this, message, "Xem trước mặt cắt", MessageBoxButtons.YesNo,
                MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
            Options = o;
            DialogResult = DialogResult.OK;
        }
        catch (Exception ex)
        {
            _trust.Checked = false;
            MessageBox.Show(this, ex.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }
}
