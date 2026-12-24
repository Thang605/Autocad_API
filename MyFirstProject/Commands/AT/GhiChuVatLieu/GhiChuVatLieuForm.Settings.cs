namespace MyFirstProject.Commands.AT.GhiChuVatLieu;

internal sealed partial class GhiChuVatLieuForm
{
    private void BindSettings()
    {
        RestoreLastSettings();
        FormClosing += (_, _) => SaveCurrentSettings();
    }
}
