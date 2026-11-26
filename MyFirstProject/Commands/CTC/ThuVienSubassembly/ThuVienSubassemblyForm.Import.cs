using System;
using System.Drawing;
using System.Windows.Forms;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Geometry;
using MyFirstProject.Shared.Civil.Catalogs;
using MyFirstProject.Shared.UI;
using CivilAssembly = Autodesk.Civil.DatabaseServices.Assembly;

namespace MyFirstProject.Commands.CTC.ThuVienSubassembly;

public sealed partial class ThuVienSubassemblyForm
{
    private TextBox _importName = null!;
    private ComboBox _targetAssembly = null!;
    private CheckBox _attach = null!;
    private Button _create = null!;
    private string _loadedRoot = "";

    private void BuildImportTab(ToolTip tips)
    {
        var page = new TabPage("Nhập PKT / ghép Assembly");
        _importName = new TextBox { AccessibleName = "Tên Subassembly mới", MaxLength = 200 };
        _attach = FormBuilder.CheckBox("Ghép tại gốc Assembly hiện có (nhóm mới)");
        _targetAssembly = DrawingComboBoxes.CreateDropDown();
        var pick = FormBuilder.ActionButton("Chọn Assembly");
        pick.Click += (_, _) => Guard(PickTargetAssembly);
        _attach.CheckedChanged += (_, _) => { _targetAssembly.Enabled = pick.Enabled = _attach.Checked; };
        _targetAssembly.Enabled = pick.Enabled = false;
        var group = new FieldGroup("Nhập mục đang chọn ở trang Subassembly", tips)
            .AddRow("Tên mới:", _importName)
            .AddFullRow(_attach)
            .AddRow("Assembly đích:", _targetAssembly, pick);
        var information = ReadOnlyText("Điều kiện nhập và giới hạn");
        information.Text = "Chọn một mục PKT ở trang Subassembly trước khi nhập.\r\n\r\n" +
            "Chỉ Civil 3D 2027, bản vẽ Meters và gói Subassemblies/Metric có Units=m, Tool ID hợp lệ, một Tool.\r\n" +
            "Đối chiếu SHA256 với bản Autodesk trong ProgramData; API luôn nhập từ bản gốc đã đối chiếu, không từ bản sao.\r\n" +
            "Không nhập ATC rời, PKT nhiều Tool hoặc gói thiếu DLL/XAML. Không đổi SECURELOAD/TRUSTEDPATHS.\r\n\r\n" +
            "Độc lập: chọn điểm trên canvas (UCS được đổi sang WCS). Ghép: đặt chính xác tại gốc Assembly, tạo nhóm mới.\r\n" +
            "Chưa hỗ trợ móc vào điểm trên Subassembly con, sửa tham số đầu vào hay đặt target. Giữ mặc định trong PKT.\r\n" +
            "API Civil có thể nạp/chạy mã của gói Autodesk và ghi cache nhập gói; chỉ tiếp tục khi bạn xác nhận.\r\n" +
            "SHA256 khớp xác nhận bản sao giống bản cài đặt, không thay thế chữ ký số hoặc bảo đảm bản cài đặt chưa bị sửa.\r\n" +
            "Thử trên bản vẽ test trước; không tự rebuild Corridor hoặc lưu DWG.";
        _create = FormBuilder.ActionButton("Kiểm tra và tạo Subassembly…", ButtonKind.Primary);
        _create.Click += (_, _) => Guard(ImportSelected);
        page.Controls.Add(information);
        page.Controls.Add(group.Box);
        page.Controls.Add(FormBuilder.ButtonBar(_create));
        _tabs.TabPages.Add(page);
    }

    private void RefreshTargetAssemblies()
    {
        var previous = DrawingComboBoxes.GetSelectedId(_targetAssembly);
        if (!PersistentState.IsAlive(previous, _db)) previous = _last.TargetAssemblyId;
        var objects = ThuVienSubassemblyService.GetDrawingObjects(_db);
        DrawingComboBoxes.Fill(_targetAssembly, objects.FindAll(o => o.Name.StartsWith("Assembly: ", StringComparison.Ordinal)));
        if (PersistentState.IsAlive(previous, _db))
            foreach (NamedObjectItem item in _targetAssembly.Items)
                if (item.Id == previous) { _targetAssembly.SelectedItem = item; break; }
    }

    private void PickTargetAssembly()
    {
        using (_ed.StartUserInteraction(this))
        {
            var options = new PromptEntityOptions("\nChọn Assembly đích: ");
            options.SetRejectMessage("\nChỉ chọn Assembly.");
            options.AddAllowedClass(typeof(CivilAssembly), true);
            var result = _ed.GetEntity(options);
            if (result.Status != PromptStatus.OK) return;
            RefreshTargetAssemblies();
            foreach (NamedObjectItem item in _targetAssembly.Items)
                if (item.Id == result.ObjectId) { _targetAssembly.SelectedItem = item; break; }
        }
    }

    private void ImportSelected()
    {
        if (_loading) throw new InvalidOperationException("Chờ nạp thư viện hoàn tất.");
        var entry = SelectedEntry ?? throw new InvalidOperationException("Chọn một PKT ở trang Subassembly.");
        ThuVienSubassemblyService.ValidateDrawing(_db);
        using var package = ValidatedCatalogPackage.Open(entry, _loadedRoot);
        string name = _importName.Text.Trim();
        if (name.Length == 0) { name = entry.Name; _importName.Text = name; }
        ObjectId target = _attach.Checked ? DrawingComboBoxes.GetSelectedId(_targetAssembly) : ObjectId.Null;
        Point3d point;
        if (_attach.Checked) point = ThuVienSubassemblyService.GetAssemblyLocation(_db, target);
        else
        {
            using (_ed.StartUserInteraction(this))
            {
                var result = _ed.GetPoint("\nChọn điểm chèn Subassembly độc lập: ");
                if (result.Status != PromptStatus.OK) return;
                point = result.Value.TransformBy(_ed.CurrentUserCoordinateSystem);
            }
        }
        string summary = $"Tạo: {name}\r\nGói: {entry.Name}\r\nTool ID: {entry.ToolId}\r\nUnits ATC: {entry.Units}; bản vẽ: Meters\r\n" +
            $"Nguồn bản sao: {entry.Source}\r\nBản gốc nhập: {package.OriginalPath}\r\nSHA256: {package.Hash}\r\n" +
            $"Vị trí WCS: {point}\r\nĐích: {(_attach.Checked ? _targetAssembly.Text + " — gốc/nhóm mới" : "độc lập")}\r\n\r\n" +
            "Giữ toàn bộ tham số mặc định PKT. Civil sẽ nhập và có thể chạy mã Autodesk trong gói.\r\nKhông đổi thiết lập bảo mật; không đặt target/rebuild Corridor.\r\n\r\nBạn xác nhận TẠO Subassembly này?";
        if (MessageBox.Show(this, summary, "Xác nhận tạo Subassembly", MessageBoxButtons.YesNo,
            MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
        _create.Enabled = false;
        UseWaitCursor = true;
        SaveCurrentSettings();
        try
        {
            _status.Text = ThuVienSubassemblyService.Import(_db, package, name, point, target);
            _ed.WriteMessage("\n" + _status.Text);
            _ed.Regen();
        }
        finally { _create.Enabled = true; UseWaitCursor = false; }
    }
}
