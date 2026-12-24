namespace MyFirstProject.Commands.AT.VeMatCatChuNhat;

internal sealed partial class VeMatCatChuNhatForm
{
    private void BindSettings()
    {
        RestoreLastSettings();
        FormClosing += (_, _) => SaveCurrentSettings();
    }
}
