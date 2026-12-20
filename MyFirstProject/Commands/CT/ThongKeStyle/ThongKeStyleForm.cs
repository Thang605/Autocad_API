using MyFirstProject.Shared.UI;

namespace MyFirstProject.Commands.CT.ThongKeStyle;

internal sealed partial class ThongKeStyleForm : Form
{
    private readonly string _drawing;
    private readonly StyleReport _report;
    private readonly string _blocked;
    private readonly HashSet<long> _chosen = [];
    private StyleRow[] _visible = [];
    internal StyleRow[] Confirmed { get; private set; } = [];

    private sealed record GroupItem(string Name, int Count)
    {
        public override string ToString() => $"{(Name.Length == 0 ? "Tất cả nhóm" : Name)} ({Count})";
    }

    internal ThongKeStyleForm(string drawing, StyleReport report, string blocked)
    {
        _drawing = drawing;
        _report = report;
        _blocked = report.Complete ? blocked : "Chỉ xem: không đọc đủ danh sách style để kiểm tra xóa.";
        BuildLayout();
        _group.Items.Add(new GroupItem("", report.Rows.Length));
        foreach (var group in report.Rows.GroupBy(x => x.Group))
            _group.Items.Add(new GroupItem(group.Key, group.Count()));
        RestoreLastSettings();
        _group.SelectedIndexChanged += (_, _) => Filter();
        _search.TextChanged += (_, _) => Filter();
        _only.CheckedChanged += (_, _) => Filter();
        _clear.Click += (_, _) => { _chosen.Clear(); _grid.Invalidate(); UpdateCount(); };
        _delete.Click += (_, _) => Review();
        _grid.CellContentClick += (_, e) => { if (e.ColumnIndex == 0) Toggle(e.RowIndex); };
        _grid.KeyDown += (_, e) =>
        {
            if (e.KeyCode != Keys.Space) return;
            e.SuppressKeyPress = true;
            Toggle(_grid.CurrentCell?.RowIndex ?? -1);
        };
        FormClosing += (_, _) => SaveCurrentSettings();
        Filter();
    }

    private ThongKeStyleOptions Options => new((_group.SelectedItem as GroupItem)?.Name ?? "", _search.Text, _only.Checked);

    private void Filter()
    {
        var options = Options;
        _visible = _report.Rows.Where(options.Matches).ToArray();
        _grid.RowCount = _visible.Length;
        _grid.Invalidate();
        UpdateCount();
    }

    private void Toggle(int index)
    {
        if (index < 0 || index >= _visible.Length || _blocked.Length > 0) return;
        var row = _visible[index];
        if (!row.Selectable) return;
        if (!_chosen.Add(row.Handle)) _chosen.Remove(row.Handle);
        _grid.InvalidateRow(index);
        UpdateCount();
    }

    private void UpdateCount()
    {
        int hidden = _chosen.Count - _visible.Count(x => _chosen.Contains(x.Handle));
        _count.Text = $"Hiển thị {_visible.Length} / {_report.Rows.Length}   •   Đang dùng: {_visible.Count(x => x.Used == true)}   •   " +
            $"Chưa dùng: {_visible.Count(x => x.Used == false)}   •   Chưa rõ: {_visible.Count(x => x.Used == null)}   •   Đã chọn: {_chosen.Count}" +
            (hidden > 0 ? $" ({hidden} bị ẩn bởi bộ lọc)" : "");
        _clear.Enabled = _delete.Enabled = _chosen.Count > 0 && _blocked.Length == 0;
    }

    private void Review()
    {
        var items = _report.Rows.Where(x => x.Selectable && _chosen.Contains(x.Handle)).ToArray();
        if (items.Length == 0 || items.Length != _chosen.Count || _blocked.Length != 0) return;
        using var popup = new Form();
        FormBuilder.ApplyStandardStyle(popup, "Xác nhận danh sách xóa", new Size(660, 380));
        popup.Size = new Size(860, 480);
        var cancel = FormBuilder.ActionButton("Quay lại");
        cancel.DialogResult = DialogResult.Cancel;
        var yes = FormBuilder.ActionButton($"Xác nhận xóa {items.Length} style", ButtonKind.Danger);
        yes.DialogResult = DialogResult.OK;
        var summary = new TextBox
        {
            Dock = DockStyle.Fill, ReadOnly = true, Multiline = true, ScrollBars = ScrollBars.Both,
            WordWrap = false, AccessibleName = "Bản vẽ và toàn bộ style sẽ xóa",
            Lines = [$"Bản vẽ: {_drawing}", "", ..items.Select(x => $"[{x.Handle:X}]  {x.Group}  →  {x.Name}")]
        };
        var prompt = FormBuilder.Label("Kiểm tra cả các mục bị ẩn bởi bộ lọc. Nếu một mục lỗi, hủy toàn bộ lần xóa.", true);
        prompt.Dock = DockStyle.Top;
        popup.Controls.Add(summary);
        popup.Controls.Add(prompt);
        popup.Controls.Add(FormBuilder.ButtonBar(yes, cancel));
        popup.AcceptButton = popup.CancelButton = cancel;
        popup.AutoScaleDimensions = new SizeF(96, 96);
        popup.AutoScaleMode = AutoScaleMode.Dpi;
        popup.ResumeLayout(true);
        if (popup.ShowDialog(this) != DialogResult.OK) return;
        Confirmed = items;
        DialogResult = DialogResult.OK;
    }
}
