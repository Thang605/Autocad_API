using System.Drawing;
using System.Windows.Forms;
using MyFirstProject.Shared.UI;
using P = MyFirstProject.Shared.Civil.Catalogs.RoadPackageProfile;

namespace MyFirstProject.Commands.CTC.TaoMatCatDienHinh;

public partial class TaoMatCatDienHinhForm
{
    private static readonly string[] Roles = [P.Lane, P.Shoulder, P.Slope];
    private static readonly string[] Titles = ["Bề rộng mặt (m)", "Dốc mặt (%)", "Bề rộng lề (m)", "Dốc lề (%)",
        "Taluy đắp (V/H)", "Taluy đào (V/H)", "Dày từng lớp (m)"];
    private readonly TextBox _name = new();
    private readonly ComboBox _style = DrawingComboBoxes.CreateDropDown();
    private readonly ComboBox _codes = DrawingComboBoxes.CreateDropDown();
    private readonly Label _point = FormBuilder.Label("Chưa chọn");
    private readonly TextBox[] _paths = [new(), new(), new()];
    private readonly TextBox[] _left = new TextBox[Titles.Length], _right = new TextBox[Titles.Length];
    private readonly CheckBox _trust = FormBuilder.CheckBox("Tôi tin cậy nguồn của cả ba gói PKT cho lần nạp này.");

    private void BuildLayout()
    {
        FormBuilder.ApplyStandardStyle(this, "Tạo mặt cắt điển hình", new Size(720, 540));
        Size = new Size(820, Math.Min(880, Screen.FromControl(this).WorkingArea.Height - 60));
        var tips = FormBuilder.CreateToolTip(this);
        var start = FormBuilder.ActionButton("Xem trước và tạo…", ButtonKind.Primary, 180);
        start.Click += Confirm;
        var cancel = FormBuilder.ActionButton("Hủy");
        cancel.DialogResult = DialogResult.Cancel;
        AcceptButton = start;
        CancelButton = cancel;
        var first = BuildDrawingGroup(tips);
        var second = BuildPackagesGroup(tips);
        var third = BuildSidesGroup(tips);
        first.TabIndex = 0;
        second.TabIndex = 1;
        third.TabIndex = 2;
        FormBuilder.BuildBody(this, FormBuilder.ButtonBar(start, cancel), first, second, third);
    }

    private GroupBox BuildDrawingGroup(ToolTip tips)
    {
        var pick = FormBuilder.ActionButton("Chọn điểm…");
        pick.Click += PickLocation;
        tips.SetToolTip(pick, "Tạm ẩn hộp thoại và chọn tim mặt cắt trên bản vẽ.");
        return new FieldGroup("1. Assembly trong bản vẽ hiện hành", tips)
            .AddRow("Tên mới", _name, null, "Không ghi đè Assembly hoặc cấu kiện trùng tên.")
            .AddRow("Điểm đặt (WCS)", _point, pick, "Gốc tim của hai nhóm.")
            .AddRow("Assembly Style", _style, null, "Kiểu hiển thị Assembly.")
            .AddRow("Code Set Style", _codes, null, "Bộ mã hiển thị điểm, liên kết và vùng.").Box;
    }

    private GroupBox BuildPackagesGroup(ToolTip tips)
    {
        string[] labels = ["Mặt đường", "Lề đất", "Taluy"];
        string[] hints = ["1.MatDuong_V15.pkt", "LeDat_KhongTarget_V2 - CT KH-BMT.pkt", "Taluy_V13-2024.pkt"];
        var group = new FieldGroup("2. Gói SAC • chỉ nhận đúng phiên bản đã kiểm", tips);
        for (int i = 0; i < Roles.Length; i++)
        {
            int row = i;
            var browse = FormBuilder.ActionButton("Chọn PKT…");
            browse.AccessibleName = "Chọn PKT " + labels[i];
            browse.Click += (_, _) => ChoosePackage(row);
            tips.SetToolTip(browse, hints[i]);
            _paths[i].ReadOnly = true;
            _paths[i].PlaceholderText = hints[i];
            group.AddRow(labels[i], _paths[i], browse, "Đối chiếu theo SHA-256, không chỉ theo tên: " + hints[i]);
        }
        return group.AddFullRow(_trust, "Không lưu quyền nạp. Chọn lại tệp sẽ xóa xác nhận.").Box;
    }

    private GroupBox BuildSidesGroup(ToolTip tips)
    {
        var grid = new TableLayoutPanel { ColumnCount = 3, AutoSize = true, Dock = DockStyle.Top };
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        grid.Controls.Add(FormBuilder.Label("Trái", true), 1, 0);
        grid.Controls.Add(FormBuilder.Label("Phải", true), 2, 0);
        for (int i = 0; i < Titles.Length; i++)
        {
            grid.Controls.Add(FormBuilder.Label(Titles[i]), 0, i + 1);
            string hint = i switch
            {
                1 or 3 => "Theo % từ tim ra ngoài. Âm là hạ xuống.",
                4 or 5 => "Độ dốc đứng/ngang dương, nhận cả phân số như 2/3.",
                6 => "Từ trên xuống, phân cách bằng ; ví dụ 0,05; 0,07; 0,18",
                _ => "Bề rộng riêng của phía này, tính bằng mét."
            };
            TextBox Input(string side, int column)
            {
                var box = new TextBox { Dock = DockStyle.Fill, AccessibleName = side + " • " + Titles[i], TabIndex = 2 * i + column };
                tips.SetToolTip(box, hint);
                grid.Controls.Add(box, column, i + 1);
                return box;
            }
            _left[i] = Input("Trái", 1);
            _right[i] = Input("Phải", 2);
        }
        var example = FormBuilder.ActionButton("Điền mẫu thử 9 m");
        example.Click += UseExample;
        return new FieldGroup("3. Thông số từng bên • dốc từ tim ra ngoài, âm là hạ xuống", tips)
            .AddFullRow(grid)
            .AddFullRow(FormBuilder.Label("Dày lớp từ trên xuống, cách bằng dấu ;   •   V/H = đứng/ngang   •   Chưa gán địa hình."))
            .AddFullRow(example, "Thay thông số hai bên bằng mẫu thử, không phải kết cấu được phê duyệt.").Box;
    }
}
