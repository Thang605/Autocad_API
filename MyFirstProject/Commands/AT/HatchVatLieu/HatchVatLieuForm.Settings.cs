namespace MyFirstProject.Commands.AT.HatchVatLieu;

internal sealed partial class HatchVatLieuForm
{
    private void BindSettings()
    {
        RestoreLastSettings();
        FormClosing += (_, _) => SaveCurrentSettings();
    }
}
