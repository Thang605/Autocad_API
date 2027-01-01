using System;
using System.Drawing;
using System.Windows.Forms;
using MyFirstProject.Shared.UI;
using WinFormsButton = System.Windows.Forms.Button;
using WinFormsComboBox = System.Windows.Forms.ComboBox;
using WinFormsLabel = System.Windows.Forms.Label;
using WinFormsTextBox = System.Windows.Forms.TextBox;

namespace MyFirstProject.Commands.CTC.CorridorMangLuoi;

internal sealed partial class CorridorMangLuoiForm
{
    private readonly DataGridView _grid = new()
    {
        AllowUserToAddRows = false, AllowUserToDeleteRows = false, RowHeadersVisible = false,
        AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill,
        ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.AutoSize,
        EditMode = DataGridViewEditMode.EditOnEnter, MultiSelect = false,
        AccessibleName = "Chọn tuyến, đường đỏ, Assembly và kích thước từng tuyến"
    };
    private readonly WinFormsTextBox _name = new() { Text = "Corridor mạng lưới" };
    private readonly WinFormsComboBox _turn = new() { DropDownStyle = ComboBoxStyle.DropDownList };
    private readonly WinFormsComboBox _surface = new() { DropDownStyle = ComboBoxStyle.DropDownList };
    private readonly NumericUpDown _radius = FormBuilder.Number(0.001m, 100000m, 10m, 3);
    private readonly NumericUpDown _sidewalk = FormBuilder.Number(0, 10000m, 0, 3, 0.5m);
    private readonly WinFormsTextBox _widthTarget = new() { Text = "MepDuong" };
    private readonly WinFormsTextBox _elevationTarget = new() { Text = "CaoDoMepDuong" };
    private readonly WinFormsTextBox _edgeTarget = new() { Text = "OffsetMepLe" };
    private readonly WinFormsLabel _count = FormBuilder.Label("", true);
    private readonly WinFormsLabel _curbCount = FormBuilder.Label("");
    private readonly WinFormsLabel _edgeCount = FormBuilder.Label("");
    private readonly WinFormsTextBox _report = new()
    {
        Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Both, WordWrap = false,
        AccessibleName = "Báo cáo xem trước", BackColor = SystemColors.Window, Dock = DockStyle.Fill
    };
    private readonly WinFormsButton _create = FormBuilder.ActionButton("Tạo Corridor…", ButtonKind.Primary);
    private readonly TabControl _tabs = new() { Dock = DockStyle.Fill };

    private void BuildLayout()
    {
        FormBuilder.ApplyStandardStyle(this, "Tạo Corridor mạng lưới", new Size(840, 520));
        var tip = FormBuilder.CreateToolTip(this);
        var inputs = new TabPage("1. Tuyến và nút giao") { AutoScroll = true, Padding = new Padding(5) };
        var preview = new TabPage("2. Báo cáo xem trước") { Padding = new Padding(5) };
        preview.Controls.Add(_report);
        _tabs.TabPages.AddRange(new[] { inputs, preview });

        var routes = BuildRoutesGroup(tip);
        var settings = new TableLayoutPanel { ColumnCount = 2, RowCount = 1, Dock = DockStyle.Top, AutoSize = true };
        settings.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        settings.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        settings.Controls.Add(BuildGeneralGroup(tip), 0, 0);
        settings.Controls.Add(BuildTargetGroup(tip), 1, 0);
        var picks = BuildPickGroup();
        picks.Dock = settings.Dock = routes.Dock = DockStyle.Top;
        inputs.Controls.Add(picks);
        inputs.Controls.Add(settings);
        inputs.Controls.Add(routes);
        routes.TabIndex = 0;
        settings.TabIndex = 1;
        picks.TabIndex = 2;

        var check = FormBuilder.ActionButton("Xem trước");
        var cancel = FormBuilder.ActionButton("Hủy");
        cancel.DialogResult = DialogResult.Cancel;
        check.Click += (_, _) => Review(false);
        _create.Click += (_, _) => Review(true);
        _create.Enabled = false;
        CancelButton = cancel;
        AcceptButton = check;
        Controls.Add(_tabs);
        Controls.Add(FormBuilder.ButtonBar(check, _create, cancel));
        AutoScaleDimensions = new SizeF(96, 96);
        AutoScaleMode = AutoScaleMode.Dpi;
        ResumeLayout(true);
    }

    private GroupBox BuildRoutesGroup(ToolTip tip)
    {
        _grid.Columns.Add(new DataGridViewCheckBoxColumn { Name = "use", HeaderText = "Chọn", MinimumWidth = 48, FillWeight = 45 });
        _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "line", HeaderText = "Tim tuyến", ReadOnly = true, MinimumWidth = 110, FillWeight = 145 });
        foreach (var (key, text) in new[] { ("fg", "Đường đỏ (FG)"), ("full", "Toàn phần"), ("left", "Nửa trái (T)"), ("right", "Nửa phải (T)") })
            _grid.Columns.Add(new DataGridViewComboBoxColumn
            {
                Name = key, HeaderText = text, MinimumWidth = 115, FillWeight = 135, DropDownWidth = 300,
                DisplayStyleForCurrentCellOnly = true
            });
        foreach (var (key, text) in new[] { ("wl", "Trái (m)"), ("wr", "Phải (m)"), ("slope", "Dốc (%)") })
            _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = key, HeaderText = text, MinimumWidth = 68, FillWeight = 73 });
        foreach (DataGridViewColumn column in _grid.Columns) column.SortMode = DataGridViewColumnSortMode.NotSortable;
        _grid.Columns[0].AutoSizeMode = _grid.Columns[1].AutoSizeMode = DataGridViewAutoSizeColumnMode.None;
        _grid.Columns[0].Width = 50;
        _grid.Columns[1].Width = 145;
        _grid.Columns[1].Frozen = true;
        var all = FormBuilder.ActionButton("Chọn hết", minWidth: 90);
        var none = FormBuilder.ActionButton("Bỏ chọn hết", minWidth: 90);
        var copy = FormBuilder.ActionButton("Chép Assembly, rộng và dốc từ dòng hiện tại sang các dòng đã chọn");
        all.Click += (_, _) => SelectRoutes(true);
        none.Click += (_, _) => SelectRoutes(false);
        copy.Click += (_, _) => CopyRoute();
        var actions = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Fill };
        actions.Controls.AddRange(new Control[] { all, none, copy, _count });
        return new FieldGroup("Nhóm tuyến • Chọn ít nhất hai tim", tip)
            .AddFullRow(FormBuilder.Label("Rộng tính từ tim đến bó vỉa theo chiều tăng lý trình. Dốc từ tim ra mép (âm nếu hạ xuống). Nửa mặt cắt chỉ dùng tại nút T."))
            .AddFullRow(_grid, 216, "Chọn đường đỏ riêng theo từng tim. Kiểm tra kích thước và độ dốc theo hồ sơ thiết kế.")
            .AddFullRow(actions).Box;
    }

    private GroupBox BuildGeneralGroup(ToolTip tip) => new FieldGroup("Corridor chung", tip)
        .AddRow("Tên Corridor", _name)
        .AddRow("Assembly rẽ", _turn)
        .AddRow("Mặt EG", _surface)
        .AddRow("R dự phòng (m)", _radius, tooltip: "Dùng khi không có cung bó vỉa phù hợp.")
        .AddRow("Hè dự phòng (m)", _sidewalk, tooltip: "Nhập 0 để bỏ qua nếu không có đường mép hè.").Box;

    private GroupBox BuildTargetGroup(ToolTip tip) => new FieldGroup("Tên target theo PKT", tip)
        .AddRow("Bề rộng", _widthTarget)
        .AddRow("Cao độ", _elevationTarget)
        .AddRow("Mép ngoài hè", _edgeTarget)
        .AddFullRow(FormBuilder.Label("Hè dự phòng = 0: không tạo mép khi thiếu ranh hè.")).Box;

    private GroupBox BuildPickGroup()
    {
        var group = new FieldGroup("Đường khống chế trên bản vẽ (tùy chọn)");
        var actions = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Fill };
        foreach (bool curb in new[] { true, false })
        {
            var pick = FormBuilder.ActionButton(curb ? "Bó vỉa (ARC / LWPOLYLINE)…" : "Mép ngoài hè (LWPOLYLINE)…");
            var clear = FormBuilder.ActionButton(curb ? "Bỏ bó vỉa" : "Bỏ mép hè", minWidth: 90);
            pick.Click += (_, _) => PickGeometry(curb);
            clear.Click += (_, _) => SetGeometry(curb, Array.Empty<Autodesk.AutoCAD.DatabaseServices.ObjectId>());
            actions.Controls.AddRange(new Control[] { pick, curb ? _curbCount : _edgeCount, clear });
        }
        return group.AddFullRow(actions).Box;
    }
}
