using MyFirstProject.Shared.UI;

namespace MyFirstProject.Commands.CT.ThongKeStyle;

internal sealed partial class ThongKeStyleForm
{
    private readonly ComboBox _group = new() { DropDownStyle = ComboBoxStyle.DropDownList, DropDownWidth = 610, Dock = DockStyle.Fill };
    private readonly TextBox _search = new() { PlaceholderText = "Tên style hoặc nhóm…", Dock = DockStyle.Fill };
    private readonly CheckBox _only = FormBuilder.CheckBox("Chỉ mục đủ điều kiện");
    private readonly Label _count = FormBuilder.Label("", true);
    private readonly Button _clear = FormBuilder.ActionButton("Bỏ chọn tất cả");
    private readonly Button _delete = FormBuilder.ActionButton("Thực hiện xóa", ButtonKind.Danger);
    private readonly DataGridView _grid = new()
    {
        Dock = DockStyle.Fill, AccessibleName = "Danh sách style Civil 3D", VirtualMode = true, ReadOnly = true,
        AllowUserToAddRows = false, AllowUserToDeleteRows = false, AllowUserToResizeRows = false,
        RowHeadersVisible = false, MultiSelect = false, SelectionMode = DataGridViewSelectionMode.FullRowSelect,
        BackgroundColor = SystemColors.Window, BorderStyle = BorderStyle.FixedSingle,
        ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.AutoSize,
        RowTemplate = { Height = 28 }, AlternatingRowsDefaultCellStyle = { BackColor = Color.AliceBlue }
    };

    private void BuildLayout()
    {
        FormBuilder.ApplyStandardStyle(this, "Thống kê và xóa style Civil 3D", new Size(860, 470));
        var tips = FormBuilder.CreateToolTip(this);
        var close = FormBuilder.ActionButton("Đóng");
        close.DialogResult = DialogResult.Cancel;
        CancelButton = close;
        tips.SetToolTip(_delete, "Xem lại toàn bộ các mục đã tích trước khi xác nhận.");
        tips.SetToolTip(_grid, "Tích cột Xóa hoặc nhấn phím cách. Mục màu xám bị khóa.");
        var title = FormBuilder.Label(Path.GetFileName(_drawing), true);
        title.Dock = DockStyle.Top;
        title.Font = StandardFonts.Title;
        tips.SetToolTip(title, _drawing);
        var hint = FormBuilder.Label(_blocked.Length > 0 ? _blocked :
            "Tích cột Xóa hoặc nhấn phím cách. Chưa dùng không có nghĩa là không cần giữ trong mẫu.");
        hint.Dock = DockStyle.Top;
        hint.ForeColor = _blocked.Length > 0 ? Color.Firebrick : Color.DarkSlateGray;
        if (_report.Warnings.Length > 0)
            hint.Text += $"\n{_report.Warnings.Length} cảnh báo, xem F2 sau khi đóng bảng.";
        BuildGrid();
        _count.Dock = DockStyle.Bottom;
        _count.Padding = new Padding(0, 6, 0, 0);
        var filters = BuildFilterGroup();
        var bar = FormBuilder.ButtonBar(_clear, _delete, close);
        filters.TabIndex = 0;
        _grid.TabIndex = 1;
        bar.TabIndex = 2;
        Controls.Add(_grid);
        Controls.Add(_count);
        Controls.Add(bar);
        Controls.Add(filters);
        Controls.Add(hint);
        Controls.Add(title);
        AutoScaleDimensions = new SizeF(96, 96);
        AutoScaleMode = AutoScaleMode.Dpi;
        ResumeLayout(true);
    }

    private GroupBox BuildFilterGroup()
    {
        var box = new GroupBox { Text = "Bộ lọc", Dock = DockStyle.Top, AutoSize = true, Padding = new Padding(6) };
        var table = new TableLayoutPanel { Dock = DockStyle.Top, AutoSize = true, ColumnCount = 5, RowCount = 1 };
        table.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        table.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 62));
        table.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        table.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 38));
        table.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        FormBuilder.SetAccessible(_group, "Nhóm style và số lượng");
        FormBuilder.SetAccessible(_search, "Tìm tên style hoặc nhóm");
        table.Controls.Add(FormBuilder.Label("Nhóm"));
        table.Controls.Add(_group);
        table.Controls.Add(FormBuilder.Label("Tìm"));
        table.Controls.Add(_search);
        table.Controls.Add(_only);
        box.Controls.Add(table);
        return box;
    }

    private void BuildGrid()
    {
        _grid.Columns.Add(new DataGridViewCheckBoxColumn { HeaderText = "Xóa", Width = 52 });
        void Add(string title, int width, int fill = 0) => _grid.Columns.Add(new DataGridViewTextBoxColumn
        {
            HeaderText = title, Width = width, MinimumWidth = width, SortMode = DataGridViewColumnSortMode.NotSortable,
            AutoSizeMode = fill > 0 ? DataGridViewAutoSizeColumnMode.Fill : DataGridViewAutoSizeColumnMode.None,
            FillWeight = Math.Max(1, fill)
        });
        Add("Nhóm style", 170, 38);
        Add("Tên style", 180, 36);
        Add("Trạng thái", 105);
        Add("Ghi chú", 155, 26);
        Add("Handle", 80);
        _grid.CellValueNeeded += (_, e) =>
        {
            if (e.RowIndex < 0 || e.RowIndex >= _visible.Length) return;
            var row = _visible[e.RowIndex];
            e.Value = e.ColumnIndex switch
            {
                0 => _chosen.Contains(row.Handle), 1 => row.Group, 2 => row.Name, 3 => row.State,
                4 => row.Reason.Length > 0 ? row.Reason : row.Parent != 0 ? $"Nhãn cha: {row.Parent:X}" : "",
                _ => row.Handle.ToString("X")
            };
        };
        _grid.CellFormatting += (_, e) =>
        {
            if (e.RowIndex < 0 || e.RowIndex >= _visible.Length) return;
            var row = _visible[e.RowIndex];
            if (!row.Selectable || _blocked.Length != 0) e.CellStyle!.ForeColor = Color.DimGray;
            else if (_chosen.Contains(row.Handle)) e.CellStyle!.BackColor = Color.MistyRose;
        };
    }
}
