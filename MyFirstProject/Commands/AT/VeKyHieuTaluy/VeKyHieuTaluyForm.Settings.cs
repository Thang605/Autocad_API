namespace MyFirstProject.Commands.AT.VeKyHieuTaluy;

internal sealed partial class VeKyHieuTaluyForm
{
    private void BindSettings()
    {
        RestoreLastSettings();
        FormClosing += (_, _) => SaveCurrentSettings();
    }
}
