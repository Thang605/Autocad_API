namespace MyFirstProject.Commands.AT.DimTheoDuongQuet;

internal sealed partial class DimTheoDuongQuetForm
{
    private void BuildParameters()
    {
        Choice("Phạm vi đo", ["Giữa các giao điểm", "Tính cả hai đầu đoạn quét"],
            Last.Endpoints, v => Options.Endpoints = v);
    }
}
