using System;
using System.Buffers;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Threading;
using MyFirstProject.Shared.Cad;

namespace MyFirstProject.Commands.CT.TaoCongTrinh;

internal static partial class RoadProject
{
    public static ProjectResult Apply(ProjectPlan plan, CancellationToken token)
    {
        var completed = new List<ProjectItem>();
        string current = plan.Root;
        try
        {
            token.ThrowIfCancellationRequested();
            RejectConflicts(plan);
            var fresh = Preview(plan.Request, token);
            RejectConflicts(fresh);
            for (int i = 0; i < fresh.Items.Count; i++)
                if (fresh.Items[i] != plan.Items[i])
                    throw new IOException($"Dữ liệu đã thay đổi, hãy xem lại: {fresh.Items[i].Location}");

            foreach (var item in plan.Items)
            {
                token.ThrowIfCancellationRequested();
                current = item.Location;
                switch (item.Kind)
                {
                    case ProjectAction.Create:
                        OutputPaths.CheckedPath(item.Target, directory: true);
                        Directory.CreateDirectory(item.Target);
                        OutputPaths.CheckedPath(item.Target, directory: true);
                        break;
                    case ProjectAction.Keep:
                        OutputPaths.CheckedPath(item.Target, directory: true);
                        if (!Directory.Exists(item.Target)) throw new DirectoryNotFoundException(item.Target);
                        break;
                    case ProjectAction.Copy:
                        Publish(item, token);
                        break;
                    case ProjectAction.Skip:
                        break;
                    default:
                        throw new IOException("Không thể áp dụng mục này.");
                }
                completed.Add(item);
            }
            return new(completed.AsReadOnly(), false, null);
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            return new(completed.AsReadOnly(), true, null);
        }
        catch (Exception ex) when (IsFileError(ex))
        {
            return new(completed.AsReadOnly(), false, $"{current}: {ex.Message}");
        }
    }

    private static void RejectConflicts(ProjectPlan plan)
    {
        var error = plan.Items.FirstOrDefault(i => i.Kind == ProjectAction.Conflict);
        if (error != null) throw new IOException($"{error.Location}: {error.Description}");
    }

    private static void Publish(ProjectItem item, CancellationToken token)
    {
        string source = OutputPaths.CheckedPath(item.Source!);
        OutputPaths.RequireUnlocked(source);
        OutputPaths.RequireNew(item.Target);
        using var input = OpenSource(source); // Không chia sẻ ghi/xóa cho tới khi chuyển xong.
        string temp = OutputPaths.Child(Path.GetDirectoryName(item.Target)!, $".ct-{Guid.NewGuid():N}.tmp");
        bool owned = false;
        try
        {
            using (var output = new FileStream(temp, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None))
            {
                owned = true;
                if (Fingerprint(input, token, output) != item.Hash) throw new IOException("Nội dung nguồn đã đổi.");
                output.Flush(true);
                output.Position = 0;
                if (Fingerprint(output, token) != item.Hash) throw new IOException("Bản sao không khớp SHA-256.");
            }
            OutputPaths.CheckedPath(temp);
            OutputPaths.CheckedPath(source);
            OutputPaths.RequireUnlocked(source);
            OutputPaths.RequireNew(item.Target);
            token.ThrowIfCancellationRequested();
            File.Move(temp, item.Target, overwrite: false);
            owned = false;
        }
        finally
        {
            // Chỉ dọn tệp tạm đã tạo thành công, không xóa thư mục hay tệp đích.
            if (owned) File.Delete(OutputPaths.CheckedPath(temp));
        }
    }

    private static FileStream OpenSource(string file) => new(file, FileMode.Open, FileAccess.Read,
        FileShare.Read, 65536, FileOptions.SequentialScan);

    private static string Fingerprint(Stream source, CancellationToken token, Stream? copy = null)
    {
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        byte[] buffer = ArrayPool<byte>.Shared.Rent(128 * 1024);
        try
        {
            while (true)
            {
                token.ThrowIfCancellationRequested();
                int count = source.Read(buffer, 0, buffer.Length);
                if (count == 0) break;
                hash.AppendData(buffer, 0, count);
                copy?.Write(buffer, 0, count);
            }
            return Convert.ToHexString(hash.GetHashAndReset());
        }
        finally { ArrayPool<byte>.Shared.Return(buffer, clearArray: true); }
    }
}
