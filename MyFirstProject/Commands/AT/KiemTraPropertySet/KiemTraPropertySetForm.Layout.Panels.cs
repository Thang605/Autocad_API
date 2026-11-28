using System;
using System.Drawing;
using System.Reflection;
using System.Windows.Forms;

using MyFirstProject.Shared.UI;

using FlowDirection = System.Windows.Forms.FlowDirection;
using WinFormsTextBox = System.Windows.Forms.TextBox;

namespace MyFirstProject.Commands.AT.KiemTraPropertySet
{
    /// <summary>
    /// Form lệnh AT_Kiem_Tra_Property_Set_Giong_Nhau - bố cục các nhóm trái và khu vực kết quả phải.
    /// </summary>
    public partial class KiemTraPropertySetForm
    {
        private FieldGroup BuildScopeGroup(ToolTip toolTip)
        {
            cboScope = DrawingComboBoxes.CreateDropDown(180);
            cboScope.Items.AddRange(new object[]
            {
                "Toàn bộ bản vẽ (ModelSpace)",
                "Đối tượng đã chọn trên bản vẽ"
            });
            cboScope.SelectedIndex = 0;
            cboScope.SelectedIndexChanged += (_, _) => UpdateControlStates();

            lblSourceSummary = FormBuilder.Label("Chưa chọn đối tượng");
            btnPickSource = FormBuilder.ActionButton("Chọn...", ButtonKind.Normal, 95);
            btnPickSource.Click += BtnPickSource_Click;

            cboLayerFilter = DrawingComboBoxes.CreateDropDown(180);
            cboEntityTypeFilter = DrawingComboBoxes.CreateDropDown(180);

            cboCheckMode = DrawingComboBoxes.CreateDropDown(180);
            cboCheckMode.Items.AddRange(new object[]
            {
                "Phân nhóm giống / khác nhau",
                "So sánh với đối tượng mẫu"
            });
            cboCheckMode.SelectedIndex = 0;
            cboCheckMode.SelectedIndexChanged += (_, _) => UpdateControlStates();

            lblSampleSummary = FormBuilder.Label("(Chưa chọn đối tượng mẫu)");
            lblSampleSummary.MaximumSize = new Size(195, 36);
            btnPickSample = FormBuilder.ActionButton("Chọn mẫu...", ButtonKind.Normal, 110);
            btnPickSample.Click += BtnPickSample_Click;

            return new FieldGroup("1. Phạm vi & Chế độ kiểm tra", toolTip)
                .AddRow("Phạm vi:", cboScope, null, "Kiểm tra toàn bộ ModelSpace hoặc chỉ tập đối tượng bạn chọn")
                .AddRow("Đối tượng:", lblSourceSummary, btnPickSource, "Chọn tập đối tượng trên bản vẽ để kiểm tra")
                .AddRow("Lọc Layer:", cboLayerFilter, null, "Chỉ kiểm tra các đối tượng thuộc Layer đã chọn")
                .AddRow("Lọc loại ĐT:", cboEntityTypeFilter, null, "Chỉ kiểm tra một loại đối tượng CAD/Civil 3D (vd: 3DSOLID)")
                .AddRow("Chế độ:", cboCheckMode, null, "Tự động phân nhóm hoặc đối chiếu mọi đối tượng với 1 đối tượng mẫu")
                .AddRow("Đối tượng mẫu:", lblSampleSummary, btnPickSample, "Chọn 1 đối tượng mẫu làm chuẩn đối chiếu");
        }

        private FieldGroup BuildCriteriaGroup(ToolTip toolTip)
        {
            cboCompareLevel = DrawingComboBoxes.CreateDropDown(180);
            cboCompareLevel.Items.AddRange(new object[]
            {
                "Tên Property Set & Giá trị thuộc tính",
                "Chỉ kiểm tra tên Property Set được gắn"
            });
            cboCompareLevel.SelectedIndex = 0;
            cboCompareLevel.SelectedIndexChanged += (_, _) => UpdateControlStates();

            clbPropertySets = new CheckedListBox
            {
                CheckOnClick = true,
                IntegralHeight = false,
                Dock = DockStyle.Fill,
                BorderStyle = BorderStyle.FixedSingle
            };
            clbPropertySets.ItemCheck += ClbPropertySets_ItemCheck;

            var pnlPsPanel = BuildChecklistContainer(
                "Property Set cần kiểm tra:",
                clbPropertySets,
                96,
                ("Chọn hết", () => SetAllChecked(clbPropertySets, true)),
                ("Bỏ hết", () => SetAllChecked(clbPropertySets, false)));

            clbProperties = new CheckedListBox
            {
                CheckOnClick = true,
                IntegralHeight = false,
                Dock = DockStyle.Fill,
                BorderStyle = BorderStyle.FixedSingle
            };

            var pnlPropPanel = BuildChecklistContainer(
                "Thuộc tính cần so sánh:",
                clbProperties,
                115,
                ("Chọn hết", () => SetAllChecked(clbProperties, true)),
                ("Chỉ Manual", CheckOnlyManualProperties),
                ("Bỏ hết", () => SetAllChecked(clbProperties, false)));

            return new FieldGroup("2. Tiêu chí Property Set", toolTip)
                .AddRow("Mức so sánh:", cboCompareLevel, null, "Chọn so sánh cả giá trị thuộc tính hoặc chỉ so sánh bộ Property Set đang gắn")
                .AddFullRow(pnlPsPanel, 124, "Chỉ xét các Property Set được đánh dấu")
                .AddFullRow(pnlPropPanel, 144, "Chỉ so sánh các thuộc tính được đánh dấu");
        }

        private FieldGroup BuildOptionsGroup(ToolTip toolTip)
        {
            chkIgnoreCase = FormBuilder.CheckBox("Không phân biệt chữ HOA / thường", true);
            chkTrimWhitespace = FormBuilder.CheckBox("Bỏ qua khoảng trắng đầu / cuối", true);
            chkIgnoreAutoProps = FormBuilder.CheckBox("Bỏ qua thuộc tính tự động (Auto / Formula)", false);
            chkIncludeWithoutPs = FormBuilder.CheckBox("Tính cả ĐT chưa gắn Property Set (ModelSpace)", false);
            nudTolerance = FormBuilder.Number(0m, 1000m, 0.001m, 4, 0.001m);
            chkZoomOnSelectClose = FormBuilder.CheckBox("Tự động Zoom khi bấm Chọn trên CAD & Đóng", true);

            return new FieldGroup("3. Tùy chọn so sánh", toolTip)
                .AddFullRow(chkIgnoreCase)
                .AddFullRow(chkTrimWhitespace)
                .AddFullRow(chkIgnoreAutoProps, "Bỏ qua các trường tự động như Handle, Volume, Formula để tập trung vào thuộc tính nhập tay")
                .AddFullRow(chkIncludeWithoutPs, "Trong ModelSpace: hiển thị thêm nhóm đối tượng chưa gắn Property Set nào")
                .AddRow("Sai số số thực:", nudTolerance, null, "Hai giá trị số thực chênh lệch <= sai số này được xem là bằng nhau")
                .AddFullRow(chkZoomOnSelectClose);
        }

        private Control BuildResultsArea(ToolTip toolTip)
        {
            var container = new Panel { Dock = DockStyle.Fill, Padding = new Padding(4, 0, 0, 0) };

            pnlBanner = new Panel
            {
                Dock = DockStyle.Top,
                Height = 58,
                BackColor = Color.FromArgb(242, 246, 252),
                BorderStyle = BorderStyle.FixedSingle,
                Padding = new Padding(10, 6, 10, 6)
            };
            lblBannerTitle = FormBuilder.Label("Sẵn sàng kiểm tra Property Set", bold: true);
            lblBannerTitle.Dock = DockStyle.Top;
            lblBannerSub = FormBuilder.Label("Chọn phạm vi và bấm 'Kiểm tra ngay' để phân nhóm đối tượng.");
            lblBannerSub.Font = StandardFonts.Small;
            lblBannerSub.Dock = DockStyle.Top;
            pnlBanner.Controls.Add(lblBannerSub);
            pnlBanner.Controls.Add(lblBannerTitle);

            var filterBar = new TableLayoutPanel
            {
                Dock = DockStyle.Top,
                Height = 36,
                ColumnCount = 4,
                RowCount = 1,
                Padding = new Padding(0, 6, 0, 4)
            };
            filterBar.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            filterBar.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 210F));
            filterBar.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            filterBar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));

            cboResultFilter = DrawingComboBoxes.CreateDropDown(200);
            cboResultFilter.Items.AddRange(new object[]
            {
                "Tất cả các nhóm",
                "Chỉ nhóm có >= 2 ĐT giống nhau",
                "Chỉ ĐT đơn lẻ (khác biệt)",
                "Chỉ ĐT chưa gắn Property Set",
                "Chỉ ĐT giống đối tượng mẫu",
                "Chỉ ĐT khác đối tượng mẫu"
            });
            cboResultFilter.SelectedIndex = 0;
            cboResultFilter.SelectedIndexChanged += (_, _) => BindGroupsGrid();

            txtSearch = new WinFormsTextBox
            {
                Dock = DockStyle.Fill,
                PlaceholderText = "Tìm nhóm, layer, handle hoặc giá trị..."
            };
            txtSearch.TextChanged += (_, _) => BindGroupsGrid();

            filterBar.Controls.Add(FormBuilder.Label("Lọc nhóm:"), 0, 0);
            filterBar.Controls.Add(cboResultFilter, 1, 0);
            filterBar.Controls.Add(FormBuilder.Label("Tìm nhanh:"), 2, 0);
            filterBar.Controls.Add(txtSearch, 3, 0);
            toolTip.SetToolTip(cboResultFilter, "Lọc nhanh các nhóm giống nhau, đơn lẻ hoặc khác đối tượng mẫu");

            splitResults = new SplitContainer
            {
                Dock = DockStyle.Fill,
                Orientation = Orientation.Horizontal,
                SplitterWidth = 6,
                Panel1MinSize = 130,
                Panel2MinSize = 150
            };

            dgvGroups = CreateReadOnlyGrid();
            dgvGroups.Columns.Add("ColGroup", "Nhóm / Trạng thái");
            dgvGroups.Columns.Add("ColCount", "Số ĐT");
            dgvGroups.Columns.Add("ColLayer", "Layer");
            dgvGroups.Columns.Add("ColSummary", "Tóm tắt Property Set / Điểm khác biệt");
            dgvGroups.Columns["ColGroup"]!.FillWeight = 22;
            dgvGroups.Columns["ColCount"]!.FillWeight = 10;
            dgvGroups.Columns["ColLayer"]!.FillWeight = 20;
            dgvGroups.Columns["ColSummary"]!.FillWeight = 48;
            dgvGroups.SelectionChanged += (_, _) => BindSelectedGroupDetails();
            dgvGroups.CellDoubleClick += (_, _) => ZoomToCurrentSelection();
            splitResults.Panel1.Controls.Add(dgvGroups);

            tabDetails = new TabControl { Dock = DockStyle.Fill };

            var tabProps = new TabPage("Thuộc tính của nhóm");
            dgvProperties = CreateReadOnlyGrid();
            dgvProperties.Columns.Add("ColPs", "Property Set");
            dgvProperties.Columns.Add("ColProp", "Thuộc tính");
            dgvProperties.Columns.Add("ColType", "Kiểu");
            dgvProperties.Columns.Add("ColVal", "Giá trị nhóm");
            dgvProperties.Columns.Add("ColSample", "Giá trị mẫu / Ghi chú");
            dgvProperties.Columns["ColPs"]!.FillWeight = 22;
            dgvProperties.Columns["ColProp"]!.FillWeight = 22;
            dgvProperties.Columns["ColType"]!.FillWeight = 10;
            dgvProperties.Columns["ColVal"]!.FillWeight = 23;
            dgvProperties.Columns["ColSample"]!.FillWeight = 23;
            tabProps.Controls.Add(dgvProperties);

            var tabEntities = new TabPage("Đối tượng trong nhóm (0)");
            dgvEntities = CreateReadOnlyGrid();
            dgvEntities.Columns.Add("ColIdx", "STT");
            dgvEntities.Columns.Add("ColHandle", "Handle");
            dgvEntities.Columns.Add("ColEntType", "Loại đối tượng");
            dgvEntities.Columns.Add("ColEntLayer", "Layer");
            dgvEntities.Columns.Add("ColPsCount", "Số PS");
            dgvEntities.Columns["ColIdx"]!.FillWeight = 10;
            dgvEntities.Columns["ColHandle"]!.FillWeight = 20;
            dgvEntities.Columns["ColEntType"]!.FillWeight = 26;
            dgvEntities.Columns["ColEntLayer"]!.FillWeight = 32;
            dgvEntities.Columns["ColPsCount"]!.FillWeight = 12;
            dgvEntities.CellDoubleClick += (_, _) => ZoomToCurrentSelection();
            tabEntities.Controls.Add(dgvEntities);

            tabDetails.TabPages.Add(tabProps);
            tabDetails.TabPages.Add(tabEntities);
            splitResults.Panel2.Controls.Add(tabDetails);

            // Dock = Fill add trước các control Dock = Top.
            container.Controls.Add(splitResults);
            container.Controls.Add(filterBar);
            container.Controls.Add(pnlBanner);
            return container;
        }

        private static Panel BuildChecklistContainer(
            string title,
            CheckedListBox listBox,
            int listHeight,
            params (string Text, Action OnClick)[] links)
        {
            var panel = new Panel { Dock = DockStyle.Fill, Margin = new Padding(0, 4, 0, 2) };
            var header = new FlowLayoutPanel
            {
                Dock = DockStyle.Top,
                Height = 24,
                FlowDirection = FlowDirection.LeftToRight,
                WrapContents = false
            };
            header.Controls.Add(FormBuilder.Label(title, bold: false));

            foreach (var (text, onClick) in links)
            {
                var link = new LinkLabel
                {
                    Text = text,
                    UseMnemonic = false,
                    AutoSize = true,
                    Margin = new Padding(6, 5, 2, 0)
                };
                link.LinkClicked += (_, _) => onClick();
                header.Controls.Add(link);
            }

            listBox.Height = listHeight;
            panel.Controls.Add(listBox);
            panel.Controls.Add(header);
            return panel;
        }

        private static DataGridView CreateReadOnlyGrid()
        {
            var grid = new DataGridView
            {
                Dock = DockStyle.Fill,
                ReadOnly = true,
                AllowUserToAddRows = false,
                AllowUserToDeleteRows = false,
                AllowUserToResizeRows = false,
                MultiSelect = true,
                SelectionMode = DataGridViewSelectionMode.FullRowSelect,
                AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill,
                RowHeadersVisible = false,
                BackgroundColor = Color.White,
                BorderStyle = BorderStyle.FixedSingle,
                EnableHeadersVisualStyles = true
            };
            typeof(DataGridView)
                .GetProperty("DoubleBuffered", BindingFlags.Instance | BindingFlags.NonPublic)?
                .SetValue(grid, true, null);
            return grid;
        }
    }
}
