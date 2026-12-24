namespace MyFirstProject.Commands.AT.DimTheoDuongQuet;

internal sealed partial class DimTheoDuongQuetForm
{
    private void BindSettings()
    {
        RestoreLastSettings();
        FormClosing += (_, _) => SaveCurrentSettings();
    }
}
