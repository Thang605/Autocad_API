using MyFirstProject.Shared.UI;
namespace MyFirstProject.Commands.CT.ThietKeTuyenTuDong;
internal sealed class RouteProgress : Form
{
    private readonly TextBox _log=new(){Dock=DockStyle.Fill,ReadOnly=true,Multiline=true,ScrollBars=ScrollBars.Vertical,AccessibleName="Nhật ký chạy"};
    private bool _done;
    private static Size _lastSize;
    public RouteProgress(CancellationTokenSource cancel)
    {
        FormBuilder.ApplyStandardStyle(this,"Thiết kế tuyến • không chuyển bản vẽ trong lúc chạy",new Size(620,315));
        var button=FormBuilder.ActionButton("Hủy sau bước này",ButtonKind.Danger,180);
        button.Dock=DockStyle.Bottom;
        button.Click+=(_,_)=>{cancel.Cancel();button.Enabled=false;};
        Controls.Add(_log); Controls.Add(button);
        FormClosing+=(_,e)=>{_lastSize=PersistentState.CaptureFormSize(this,_lastSize); if(!_done){cancel.Cancel();e.Cancel=true;}};
        PersistentState.RestoreFormSize(this,_lastSize);
        ResumeLayout(true);
    }
    public void Report(string text)
    {
        _log.AppendText(text+Environment.NewLine);
        Refresh();
        // Chỉ xử lý yêu cầu hủy ngoài khóa và giao dịch bản vẽ.
        System.Windows.Forms.Application.DoEvents();
    }
    public void CloseAfterRun() { _done=true; Close(); }
}
