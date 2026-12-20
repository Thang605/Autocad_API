using MyFirstProject.Shared.UI;
namespace MyFirstProject.Commands.CT.ThietKeTuyenTuDong;
internal sealed partial class ThietKeTuyenTuDongForm
{
    private static string _lastInput="",_lastOutput="";
    private static string[] _lastSelection=[];
    private static Size _lastFormSize;
    private void SaveCurrentSettings()
    {
        _lastInput=_input.Text; _lastOutput=_output.Text; _lastSelection=SelectedCodes();
        _lastFormSize=PersistentState.CaptureFormSize(this,_lastFormSize);
    }
    private void RestoreLastSettings()
    {
        PersistentState.RestoreFormSize(this,_lastFormSize);
        if(File.Exists(_lastInput)) TryAction(()=>LoadKeepingSelection(_lastInput,_lastSelection,_lastOutput));
    }
}
