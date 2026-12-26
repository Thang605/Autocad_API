using MyFirstProject.Commands.CT.ChuyenNtd;

namespace MyFirstProject.Commands.CT.ChuyenNtdHangLoat;

internal static class ChuyenNtdHangLoatService
{
    public static Task<IReadOnlyList<BatchResult>> RunAsync(IReadOnlyList<ChuyenNtdOptions> rows,
        IProgress<string> progress, CancellationToken token)
    {
        var items = rows.ToArray();
        var checks = items.Select(o => new RoadBatchRow(o.Input, o.Template, o.Output, o.Route,
            o.East, o.North, o.Azimuth, o.Local, o.CadSource)).ToArray();
        // Không truyền token cho Task.Run: cả khi hủy sớm vẫn phải trả trạng thái từng hàng.
        return Task.Run(() => RoadBatch.RunAsync(checks, BuildReviewedAsync, progress, token));

        async Task<string> BuildReviewedAsync(int index, string stage)
        {
            var options = items[index] with { Output = stage };
            var rowProgress = new RowProgress(index + 1, options.Route, progress);
            rowProgress.Report("Đọc cao độ tim, mặt cắt và lập biên TIN…");
            var model = await ChuyenNtdService.PrepareAsync(options, rowProgress, token).ConfigureAwait(false);
            string summary = $"{model.Profile[^1][0]:N2} m • {model.Axis.Length} đỉnh • {model.Profile.Length} PVI • " +
                $"{model.Sections.Length} mặt cắt • {model.Points.Length} điểm TIN" +
                (options.Local ? " • cục bộ (0, 0), hướng Đông" : "");
            rowProgress.Report(summary);
            foreach (string warning in model.Warnings) rowProgress.Report(warning);
            token.ThrowIfCancellationRequested();
            // Dịch vụ đơn chỉ xuất sau khi Civil đã mở lại và đối soát trên bản sao.
            await ChuyenNtdService.ExecuteAsync(options, model, rowProgress, token).ConfigureAwait(false);
            return string.Join("\n", model.Warnings.Prepend(summary));
        }
    }

    private sealed class RowProgress(int number, string route, IProgress<string> progress) : IProgress<string>
    {
        public void Report(string value) => progress.Report($"Hàng {number} • {route}: {value}");
    }
}
