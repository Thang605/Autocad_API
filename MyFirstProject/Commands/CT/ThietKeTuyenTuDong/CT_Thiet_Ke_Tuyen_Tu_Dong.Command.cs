using Autodesk.AutoCAD.Runtime;
using MyFirstProject.Shared.Cad;
using Application = Autodesk.AutoCAD.ApplicationServices.Application;
[assembly: CommandClass(typeof(MyFirstProject.Commands.CT.ThietKeTuyenTuDong.CT_Thiet_Ke_Tuyen_Tu_Dong_Command))]
namespace MyFirstProject.Commands.CT.ThietKeTuyenTuDong;
public class CT_Thiet_Ke_Tuyen_Tu_Dong_Command
{
    private static bool _running;
    [CommandMethod("CT_Thiet_Ke_Tuyen_Tu_Dong", CommandFlags.Session)]
    public static void Execute()
    {
        CommandGuard.Run("CT_Thiet_Ke_Tuyen_Tu_Dong", (doc, db, ed) =>
        {
            if(_running) { ed.WriteMessage("\nĐang xử lý tuyến."); return; }
            _running=true;
            try
            {
                using var form=new ThietKeTuyenTuDongForm();
                if(Application.ShowModalDialog(form)!=System.Windows.Forms.DialogResult.OK) return;
                using var cancel=new CancellationTokenSource();
                using var progress=new RouteProgress(cancel);
                Application.ShowModelessDialog(progress);
                string result=ThietKeTuyenTuDongService.Execute(form.Options,progress.Report,cancel.Token);
                progress.CloseAfterRun();
                ed.WriteMessage("\n"+result);
                Application.ShowAlertDialog(result);
            }
            finally { _running=false; }
        });
    }
}
