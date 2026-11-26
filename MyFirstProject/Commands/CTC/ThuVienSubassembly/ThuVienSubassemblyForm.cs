using System;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using MyFirstProject.Shared.Civil.Catalogs;
using MyFirstProject.Shared.UI;
using CivilAssembly = Autodesk.Civil.DatabaseServices.Assembly;
using Corridor = Autodesk.Civil.DatabaseServices.Corridor;

namespace MyFirstProject.Commands.CTC.ThuVienSubassembly;

public sealed partial class ThuVienSubassemblyForm : Form
{
    private readonly Database _db;
    private readonly Editor _ed;
    private readonly CancellationTokenSource _cancel = new();
    private CatalogSnapshot _catalog = new();
    private bool _loading;
    private CatalogEntry? SelectedEntry => _entries.SelectedItems.Count == 1 ? _entries.SelectedItems[0].Tag as CatalogEntry : null;

    public ThuVienSubassemblyForm(Database db, Editor ed)
    {
        _db = db;
        _ed = ed;
        BuildLayout();
        RestoreLastSettings();
        _search.TextChanged += (_, _) => ApplyFilters();
        _units.SelectedIndexChanged += (_, _) => ApplyFilters();
        _entries.SelectedIndexChanged += (_, _) => ShowEntry();
        FormClosing += (_, _) => { SaveCurrentSettings(); _cancel.Cancel(); };
        Shown += async (_, _) => { Guard(RefreshDrawingObjects); await LoadCatalogAsync(); };
        Disposed += (_, _) => { _cancel.Cancel(); _cancel.Dispose(); };
    }

    private void Guard(Action action)
    {
        try { action(); }
        catch (Exception ex) { _status.Text = "Lỗi: " + ex.Message; }
    }

    private void ChooseFolder()
    {
        using var dialog = new FolderBrowserDialog { Description = "Chọn thư mục enu có Subassemblies / XamlSubassemblies", SelectedPath = _root.Text };
        if (dialog.ShowDialog(this) == DialogResult.OK) _root.Text = dialog.SelectedPath;
    }

    private async Task LoadCatalogAsync()
    {
        if (_loading) return;
        string root = _root.Text.Trim();
        _loading = true;
        _load.Enabled = false;
        UseWaitCursor = true;
        _status.Text = "Đang đọc metadata PKT/ATC…";
        var token = _cancel.Token;
        try
        {
            var snapshot = await Task.Run(() => CatalogReader.Load(root, token), token);
            if (IsDisposed || token.IsCancellationRequested) return;
            _catalog = snapshot;
            _loadedRoot = System.IO.Path.GetFullPath(root);
            ApplyFilters();
            _status.Text = $"Đã nạp {_catalog.Entries.Count} Subassembly, {_catalog.Codes.Count} dòng mã; {_catalog.Warnings.Count} cảnh báo.";
            _sourceReport.Text = $"Nguồn đã nạp: {System.IO.Path.GetFullPath(root)}\r\n{_catalog.Entries.Count} mục, {_catalog.Codes.Count} dòng mã.\r\n{_catalog.Entries.Count(e => e.UnitMismatch)} mục có Units khác nhánh thư mục — chỉ cảnh báo, không sửa/đổi đơn vị.\r\n\r\n" +
                string.Join(Environment.NewLine, _catalog.Warnings);
        }
        catch (OperationCanceledException) { }
        catch (Exception ex) { if (!IsDisposed && !token.IsCancellationRequested) _status.Text = "Không nạp được (giữ kết quả cũ, xem trang Nguồn): " + ex.Message; }
        finally
        {
            _loading = false;
            if (!IsDisposed && !token.IsCancellationRequested) { _load.Enabled = true; UseWaitCursor = false; }
        }
    }

    private void ApplyFilters()
    {
        string key = SelectedEntry?.Key ?? _last.EntryKey;
        string search = _search.Text.Trim();
        _entries.BeginUpdate();
        _codes.BeginUpdate();
        try
        {
            _entries.Items.Clear();
            foreach (var entry in _catalog.Entries.Where(e => e.Matches(search) && MatchesUnits(e.Family)).OrderBy(e => e.Name))
            {
                var item = new ListViewItem(new[] { entry.Name, entry.Family + " / " + entry.Units + (entry.UnitMismatch ? " ⚠" : ""), entry.Kind, entry.Source }) { Tag = entry };
                _entries.Items.Add(item);
                if (entry.Key == key) item.Selected = true;
            }
            _codes.Items.Clear();
            foreach (var c in _catalog.Codes.Where(c => new[] { c.Code, c.Original, c.Description }.Any(s => s.Contains(search, StringComparison.OrdinalIgnoreCase))))
                _codes.Items.Add(new ListViewItem(new[] { c.Code, c.Original, c.Description, c.Source }));
            if (_entries.SelectedItems.Count == 0 && _entries.Items.Count > 0) _entries.Items[0].Selected = true;
            _status.Text = $"Hiển thị {_entries.Items.Count}/{_catalog.Entries.Count} Subassembly; {_codes.Items.Count} dòng mã tham khảo.";
        }
        finally { _entries.EndUpdate(); _codes.EndUpdate(); }
        ShowEntry();
    }

    private bool MatchesUnits(string family) => _units.SelectedIndex switch
    {
        0 => family.Equals("Metric", StringComparison.OrdinalIgnoreCase),
        1 => family.Equals("Imperial", StringComparison.OrdinalIgnoreCase),
        _ => true
    };

    private void ShowEntry()
    {
        if (SelectedEntry is not { } e) { _details.Clear(); return; }
        var text = new StringBuilder();
        text.AppendLine($"{e.Name} | {e.Units} | {e.Kind}\r\n{e.Description}\r\nNguồn: {e.Source}\r\nATC trong gói: {e.Member}");
        text.AppendLine($"Class: {e.ClassName}\r\nDLL metadata (không nạp): {e.AssemblyName}");
        if (e.UnitMismatch) text.AppendLine("CẢNH BÁO: nhánh thư mục " + e.Family + " khác đơn vị ATC (" + e.Units + "). Không suy luận hay tự chuyển đổi giá trị.");
        text.AppendLine("\r\nTHAM SỐ MẶC ĐỊNH ATC — chỉ đọc; không phải giá trị đang dùng trong bản vẽ.");
        foreach (var p in e.Parameters)
        {
            text.AppendLine($"\r\n{p.Label} ({p.Name}, {p.DataType}) = {p.DefaultValue}\r\n  {p.Description}");
            if (p.Choices.Length > 0) text.AppendLine("  Lựa chọn: " + p.Choices);
        }
        text.AppendLine($"\r\nTool ID: {e.ToolId}");
        text.AppendLine("Nhập tại trang 'Nhập PKT / ghép Assembly': chỉ gói Metric có Units=m khớp SHA256 bản Autodesk cài đặt.");
        _details.Text = text.ToString();
    }

    private async Task ReadXamlAsync()
    {
        if (SelectedEntry is not { } entry) return;
        _xaml.Enabled = false;
        var token = _cancel.Token;
        try
        {
            var expressions = await Task.Run(() => CatalogReader.ReadXamlCodes(entry), token);
            if (IsDisposed || token.IsCancellationRequested || SelectedEntry?.Key != entry.Key) return;
            ShowEntry();
            _details.AppendText("\r\nBIỂU THỨC MÃ XAML — nguyên văn, không đánh giá; có nhánh điều kiện, KHÔNG phải mã Corridor thực tế.\r\n" +
                (expressions.Count > 0 ? string.Join(Environment.NewLine, expressions) : "Không tìm thấy biểu thức mã trong XAML đi kèm."));
        }
        catch (OperationCanceledException) { }
        catch (Exception ex) { if (!IsDisposed && !token.IsCancellationRequested) _status.Text = "Không đọc được XAML: " + ex.Message; }
        finally { if (!IsDisposed && !token.IsCancellationRequested) _xaml.Enabled = true; }
    }

    private void RefreshDrawingObjects()
    {
        var previous = DrawingComboBoxes.GetSelectedId(_drawing);
        if (!PersistentState.IsAlive(previous, _db)) previous = _last.DrawingObjectId;
        DrawingComboBoxes.Fill(_drawing, ThuVienSubassemblyService.GetDrawingObjects(_db));
        RefreshTargetAssemblies();
        if (PersistentState.IsAlive(previous, _db))
            foreach (NamedObjectItem item in _drawing.Items)
                if (item.Id == previous) { _drawing.SelectedItem = item; break; }
    }

    private void PickDrawingObject()
    {
        using (_ed.StartUserInteraction(this))
        {
            var options = new PromptEntityOptions("\nChọn Assembly hoặc Corridor: ");
            options.SetRejectMessage("\nChỉ chọn Assembly hoặc Corridor.");
            options.AddAllowedClass(typeof(CivilAssembly), true);
            options.AddAllowedClass(typeof(Corridor), true);
            var result = _ed.GetEntity(options);
            if (result.Status != PromptStatus.OK) return;
            RefreshDrawingObjects();
            foreach (NamedObjectItem item in _drawing.Items)
                if (item.Id == result.ObjectId) { _drawing.SelectedItem = item; break; }
        }
    }

    private void InspectDrawing()
    {
        UseWaitCursor = true;
        try { _drawingReport.Text = ThuVienSubassemblyService.Inspect(_db, DrawingComboBoxes.GetSelectedId(_drawing), _catalog); }
        finally { UseWaitCursor = false; }
    }
}
