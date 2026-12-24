namespace MyFirstProject.Commands.AT.PhongToChiTiet;

internal sealed partial class PhongToChiTietForm
{
    private void BindSettings()
    {
        RestoreLastSettings();
        FormClosing += (_, _) => SaveCurrentSettings();
    }
}
