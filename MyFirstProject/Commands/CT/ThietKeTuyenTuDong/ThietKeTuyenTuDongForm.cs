using MyFirstProject.Shared.UI;
using System.Diagnostics;
using System.Windows.Forms;
namespace MyFirstProject.Commands.CT.ThietKeTuyenTuDong;

internal sealed partial class ThietKeTuyenTuDongForm : Form
{
    private RouteProject? _loaded;
    private string _hash="";
    public ThietKeTuyenTuDongOptions Options { get; private set; }=null!;
    public ThietKeTuyenTuDongForm()
    {
        BuildLayout();
        RestoreLastSettings();
        FormClosing+=(_,_)=>SaveCurrentSettings();
    }
    private void TryAction(Action action)
    {
        try { action(); }
        catch(Exception e) { _status.Text=e.Message; MessageBox.Show(this,e.Message,"Kiểm tra cấu hình",MessageBoxButtons.OK,MessageBoxIcon.Warning); }
    }
    private void LoadProject(string path)
    {
        string hash=RouteRunner.FileHash(path);
        var project=RouteConfig.Load(path);
        if(hash!=RouteRunner.FileHash(path)) throw new IOException("Cấu hình vừa thay đổi. Hãy nạp lại.");
        _loaded=project; _hash=hash; _input.Text=path;
        _grid.Rows.Clear();
        foreach(var r in project.Routes)
        {
            var row=_grid.Rows[_grid.Rows.Add(true,r.Code,r.Drawing,r.Axis.Alignment,r.Axis.Surface,RouteConfig.Check(r))];
            row.Tag=r;
        }
        _output.Text=Path.Combine(Path.GetDirectoryName(path)!,"Ket_qua_thiet_ke");
        _status.Text=$"{project.Project} · {project.Routes.Length} tuyến. Kiểm tra tệp chưa bao gồm kiểm tra hình học Civil 3D.";
    }
    private void Browse()
    {
        using var f=new OpenFileDialog {Filter="Cấu hình tuyến (*.json)|*.json",FileName=_input.Text};
        if(f.ShowDialog(this)==DialogResult.OK) LoadProject(f.FileName);
    }
    private void Export()
    {
        using var f=new SaveFileDialog {Filter="Cấu hình tuyến (*.json)|*.json",FileName="Cau_hinh_tuyen_mau.json"};
        if(f.ShowDialog(this)!=DialogResult.OK) return;
        RoadJson.Write(f.FileName,RouteConfig.Example());
        _status.Text="Đã tạo mẫu minh họa. Thay thông số và xác nhận nguồn trước khi nhập lại: "+f.FileName;
    }
    private void Start(bool resume)
    {
        if(_loaded==null || RouteRunner.FileHash(_input.Text)!=_hash) throw new InvalidDataException("Nhập hoặc nạp lại cấu hình tuyến trước khi chạy.");
        var selected=SelectedCodes();
        if(selected.Length==0) throw new InvalidDataException("Chọn ít nhất một tuyến.");
        if(!Path.IsPathFullyQualified(_output.Text)) throw new InvalidDataException("Chọn thư mục kết quả.");
        if(!_trusted.Checked) throw new InvalidDataException("Chỉ chạy với tệp nguồn và mẫu đã xác nhận tin cậy.");
        Options=new(_loaded,selected,Path.GetFullPath(_output.Text),resume,_input.Text,_hash);
        DialogResult=DialogResult.OK;
    }
    private string[] SelectedCodes()
    {
        _grid.EndEdit();
        return _grid.Rows.Cast<DataGridViewRow>().Where(x=>x.Cells[0].Value is true).Select(x=>((RouteSpec)x.Tag!).Code).ToArray();
    }
    private void CheckFiles()
    {
        var codes=SelectedCodes();
        if(!File.Exists(_input.Text)) throw new InvalidDataException("Chọn cấu hình cần kiểm tra.");
        LoadKeepingSelection(_input.Text,codes,_output.Text);
        _trusted.Checked=false;
    }
    private void LoadKeepingSelection(string path,string[] selected,string output)
    {
        LoadProject(path);
        foreach(DataGridViewRow row in _grid.Rows) row.Cells[0].Value=selected.Contains(((RouteSpec)row.Tag!).Code);
        if(!string.IsNullOrEmpty(output)) _output.Text=output;
    }
    private void OpenResults()
    {
        if(!Directory.Exists(_output.Text)) throw new DirectoryNotFoundException("Chưa có thư mục kết quả.");
        Process.Start(new ProcessStartInfo(Path.GetFullPath(_output.Text)){UseShellExecute=true})?.Dispose();
    }
}
