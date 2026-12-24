namespace MyFirstProject.Commands.AT.VeCotThep;

internal sealed partial class VeCotThepForm
{
    private void BindSettings()
    {
        RestoreLastSettings();
        FormClosing += (_, _) => SaveCurrentSettings();
    }
}
