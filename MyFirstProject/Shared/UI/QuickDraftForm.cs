using System.Runtime.CompilerServices;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Geometry;
using MyFirstProject.Shared.Cad;
using WinFormsComboBox = System.Windows.Forms.ComboBox;
using WinFormsTextBox = System.Windows.Forms.TextBox;
using WinFormsLabel = System.Windows.Forms.Label;
using WinFormsButton = System.Windows.Forms.Button;

namespace MyFirstProject.Shared.UI;

internal enum DraftStyle { Layer, Dim, Text, Detail }

/// <summary>Hộp thoại chung. Mỗi kiểu Options có lịch sử riêng theo Database; không giữ DWG đã đóng.</summary>
internal abstract partial class QuickDraftForm<T> : Form where T : QuickDraftOptions, new()
{
    private static readonly ConditionalWeakTable<Database, T> _last = new();
    private static Size _lastFormSize;
    private readonly Database _db;
    private readonly Editor _ed;
    private readonly FieldGroup _parameters;
    private readonly List<Action> _save = [];
    private readonly WinFormsLabel _summary = FormBuilder.Label("");
    private readonly WinFormsLabel _error = FormBuilder.Label("");
    private readonly ToolTip _tip;
    protected double DrawingScale { get; }
    private readonly WinFormsButton _draw = FormBuilder.ActionButton("Vẽ ngay", ButtonKind.Primary);
    private bool _ready;
    protected T Last => _last.GetValue(_db, _ => new T());
    public T Options { get; } = new();

    protected QuickDraftForm(Database db, Editor ed, string title)
    {
        _db = db;
        _ed = ed;
        using var tr = db.TransactionManager.StartOpenCloseTransaction();
        var style = (DimStyleTableRecord)tr.GetObject(db.Dimstyle, OpenMode.ForRead);
        DrawingScale = Math.Clamp(QuickDraftMath.ScaleFromName(style.Name, db.Dimscale), 1, 1000000);
        Options.SpaceId = db.CurrentSpaceId;
        tr.Commit();
        _tip = FormBuilder.CreateToolTip(this);
        _parameters = new FieldGroup("2. Thông số", _tip);
        FormBuilder.ApplyStandardStyle(this, "Vẽ nhanh 2D   •   " + title, new Size(640, 490));
    }

    protected void BuildLayout(string instructions, string layer, DraftStyle style, bool separateDim = false)
    {
        var output = BuildOutputGroup(layer, style, separateDim);
        var selection = BuildSelectionGroup(instructions);
        var cancel = FormBuilder.ActionButton("Hủy");
        cancel.DialogResult = DialogResult.Cancel;
        CancelButton = cancel;
        _draw.Click += (_, _) => Complete();
        _error.ForeColor = Color.Firebrick;
        _error.MaximumSize = new Size(555, 0);
        var status = new FieldGroup("Kiểm tra", _tip).AddFullRow(_error).Box;
        status.Visible = false;
        _error.TextChanged += (_, _) => status.Visible = _error.Text.Length > 0;

        if (!_hasParameters) _parameters.AddFullRow(FormBuilder.Label("Dùng tỷ lệ và kiểu trình bày đã chọn ở trên."));
        GroupBox[] groups = [output, _parameters.Box, selection, status];
        for (int i = 0; i < groups.Length; ++i) groups[i].TabIndex = i;
        FormBuilder.BuildBody(this, FormBuilder.ButtonBar(_draw, cancel), groups);
        Size = new Size(680, Math.Min(720, Screen.FromControl(this).WorkingArea.Height - 60));
    }

    protected void RestoreLastSettings()
    {
        PersistentState.RestoreFormSize(this, _lastFormSize);
        Options.Sources = PersistentState.FilterAlive(Last.Sources, _db);
        Options.Points = [.. Last.Points];
        if (Last.SpaceId != Options.SpaceId || Options.Sources.Count != Last.Sources.Count)
        {
            Options.Sources.Clear();
            Options.Points.Clear();
        }
        UpdateSummary();
        _ready = true;
    }

    protected void SaveCurrentSettings()
    {
        if (!_ready) return;
        foreach (var save in _save) save();
        _last.Remove(_db);
        _last.Add(_db, Options);
        _lastFormSize = PersistentState.CaptureFormSize(this, _lastFormSize);
    }

    protected virtual void ValidateParameters() { }
    protected abstract void PickInputs();

    private void EnsureActiveSpace()
    {
        var doc = Autodesk.AutoCAD.ApplicationServices.Application.DocumentManager.MdiActiveDocument;
        if (doc == null || doc.Database != _db || _db.CurrentSpaceId != Options.SpaceId)
            throw new InvalidOperationException("Đã đổi bản vẽ hoặc không gian. Hãy mở lại lệnh.");
    }

    private void Complete()
    {
        try
        {
            foreach (var save in _save) save();
            EnsureActiveSpace();
            ValidateParameters();
            if (Options.Sources.Count == 0 && Options.Points.Count == 0 && !Pick()) return;
            DialogResult = DialogResult.OK;
        }
        catch (Exception e) { _error.Text = e.Message; }
    }

    bool _hasParameters;
    protected void Number(string label, double initial, Action<double> setter, double min = .0001,
        double max = 1000000, int decimals = 4)
    {
        _hasParameters = true;
        var field = FormBuilder.Number((decimal)min, (decimal)max, (decimal)initial, decimals, decimals == 0 ? 1 : .01m);
        field.Width = 162;
        _parameters.AddRow(label, field, tooltip: label);
        _save.Add(() => setter((double)field.Value));
    }

    protected WinFormsComboBox Choice(string label, string[] choices, int index, Action<int> setter)
    {
        _hasParameters = true;
        var field = DrawingComboBoxes.CreateDropDown();
        field.Items.AddRange(choices);
        field.SelectedIndex = Math.Clamp(index, 0, choices.Length - 1);
        _parameters.AddRow(label, field, tooltip: label);
        _save.Add(() => setter(field.SelectedIndex));
        return field;
    }

    protected WinFormsTextBox Input(string label, string initial, Action<string> setter)
    {
        _hasParameters = true;
        var field = new WinFormsTextBox { Text = initial, MaxLength = 1024 };
        _parameters.AddRow(label, field, tooltip: label);
        _save.Add(() => setter(field.Text.Trim()));
        return field;
    }

    private GroupBox BuildOutputGroup(string layer, DraftStyle mode, bool separateDim)
    {
        var group = new FieldGroup("1. Trình bày   ·   T27 (đơn vị mô hình: m)", _tip);
        using var tr = _db.TransactionManager.StartOpenCloseTransaction();
        string Name(ObjectId id) => ((SymbolTableRecord)tr.GetObject(id, OpenMode.ForRead)).Name;
        string currentDim = Name(_db.Dimstyle);
        var layers = DrawingComboBoxes.GetLayerNames(_db);
        WinFormsComboBox List(string label, List<string> names, string saved, string preferred, string fallback, Action<string> setter)
        {
            var combo = DrawingComboBoxes.CreateDropDown();
            string selection = names.Contains(saved) ? saved : names.Contains(preferred) ? preferred : fallback;
            DrawingComboBoxes.Fill(combo, names, selection);
            group.AddRow(label, combo, tooltip: "Danh sách lấy từ bản vẽ hiện tại.");
            _save.Add(() => setter(DrawingComboBoxes.GetSelectedName(combo)));
            return combo;
        }
        if (mode != DraftStyle.Detail)
            List("Layer kết quả", layers, Last.Layer, layer, Name(_db.Clayer), v => Options.Layer = v);
        else group.AddFullRow(FormBuilder.Label("Giữ layer nguồn. Tỷ lệ dưới đây là tỷ lệ trình bày bản phóng."));
        if (separateDim) List("Layer kích thước", layers, Last.DimensionLayer, "03_DIM", Name(_db.Clayer), v => Options.DimensionLayer = v);
        var scale = FormBuilder.Number(1, 1000000, (decimal)(Last.Scale > 0 ? Last.Scale :
            DrawingScale), 0);
        if (mode == DraftStyle.Dim)
        {
            var style = List("Kiểu kích thước", DrawingComboBoxes.GetDimStyleNames(_db), Last.Style,
                currentDim, "1-1000", v => Options.Style = v);
            style.SelectedIndexChanged += (_, _) => PersistentState.SetValueSafe(scale,
                (decimal)QuickDraftMath.ScaleFromName(style.Text, (double)scale.Value / 1000));
        }
        if (mode == DraftStyle.Text)
            List("Kiểu chữ", DrawingComboBoxes.GetTextStyleNames(_db), Last.Style, "Standard", Name(_db.Textstyle), v => Options.Style = v);
        group.AddRow("Tỷ lệ 1 :", scale, tooltip: "k = N / 1000. Ví dụ 1:100 → k = 0,1. Không đổi tỷ lệ toàn bản vẽ.");
        _save.Add(() => Options.Scale = (double)scale.Value);
        tr.Commit();
        return group.Box;
    }
}
