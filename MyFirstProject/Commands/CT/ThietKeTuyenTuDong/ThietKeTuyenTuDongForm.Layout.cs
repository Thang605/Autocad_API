using MyFirstProject.Shared.UI;
using System.Windows.Forms;
using WinFormsButton=System.Windows.Forms.Button;
namespace MyFirstProject.Commands.CT.ThietKeTuyenTuDong;
internal sealed partial class ThietKeTuyenTuDongForm
{
    private readonly TextBox _input=new(){ReadOnly=true, Dock=DockStyle.Fill, AccessibleName="Tệp cấu hình"};
    private readonly TextBox _output=new(){ReadOnly=true, Dock=DockStyle.Fill, AccessibleName="Thư mục kết quả"};
    private readonly Label _status=FormBuilder.Label("Nhập cấu hình hoặc xuất mẫu để chuẩn bị dữ liệu.");
    private readonly CheckBox _trusted=FormBuilder.CheckBox("Tôi đã kiểm tra nguồn DWG, tham chiếu và mẫu Excel tin cậy cho lần chạy này.");
    private readonly DataGridView _grid=new(){Dock=DockStyle.Fill,AllowUserToAddRows=false, AllowUserToDeleteRows=false, RowHeadersVisible=false,
        AutoSizeRowsMode=DataGridViewAutoSizeRowsMode.AllCells,AccessibleName="Tuyến trong công trình",MultiSelect=false};
    private WinFormsButton ButtonFor(string label,Action action,ButtonKind kind=ButtonKind.Normal)
    {
        var b=FormBuilder.ActionButton(label,kind,114);
        b.Click+=(_,_)=>TryAction(action);
        return b;
    }
    private void BuildLayout()
    {
        FormBuilder.ApplyStandardStyle(this,"Thiết kế tuyến tự động • 7 bước",new Size(960,560));
        var layout=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=1,RowCount=5};
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent,100));
        for(int i=2;i<5;i++) layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.Controls.Add(BuildFilesGroup());
        _grid.Columns.Add(new DataGridViewCheckBoxColumn {HeaderText="Chạy",Width=58});
        foreach(string title in new[]{"Tuyến","DWG nguồn","Tim thiết kế","Mặt tự nhiên","Kiểm tra tệp"})
            _grid.Columns.Add(new DataGridViewTextBoxColumn {HeaderText=title,AutoSizeMode=DataGridViewAutoSizeColumnMode.Fill,
                ReadOnly=true,SortMode=DataGridViewColumnSortMode.NotSortable,FillWeight=title=="DWG nguồn"?170:100});
        _grid.DefaultCellStyle.WrapMode=DataGridViewTriState.True;
        layout.Controls.Add(_grid);
        _status.MaximumSize=new Size(875,0); _status.AutoSize=true;
        layout.Controls.Add(_status); layout.Controls.Add(_trusted);
        var close=FormBuilder.ActionButton("Đóng"); close.DialogResult=DialogResult.Cancel;
        var resume=ButtonFor("Tiếp tục",()=>Start(true),ButtonKind.Primary);
        layout.Controls.Add(FormBuilder.ButtonBar(close,ButtonFor("Mở kết quả",OpenResults),ButtonFor("Kiểm tra tệp",CheckFiles),ButtonFor("Chạy mới",()=>Start(false)),resume));
        Controls.Add(layout); AcceptButton=resume; CancelButton=close;
        ResumeLayout(true);
    }
    private GroupBox BuildFilesGroup()
    {
        var box=new GroupBox{Text="Công trình • chỉ ghi vào bản sao",AutoSize=true,Dock=DockStyle.Fill};
        var table=new TableLayoutPanel{AutoSize=true,ColumnCount=4,RowCount=2,Dock=DockStyle.Fill};
        table.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize)); table.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
        table.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize)); table.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        table.Controls.Add(FormBuilder.Label("Cấu hình"),0,0); table.Controls.Add(_input,1,0);
        table.Controls.Add(ButtonFor("Nhập JSON",()=>{_trusted.Checked=false; Browse();}),2,0); table.Controls.Add(ButtonFor("Xuất mẫu",Export),3,0);
        table.Controls.Add(FormBuilder.Label("Kết quả"),0,1); table.Controls.Add(_output,1,1);
        table.Controls.Add(ButtonFor("Chọn nơi lưu",()=>{
            using var f=new FolderBrowserDialog{SelectedPath=_output.Text};
            if(f.ShowDialog(this)==DialogResult.OK) _output.Text=f.SelectedPath;
        }),2,1);
        box.Controls.Add(table); return box;
    }
}
