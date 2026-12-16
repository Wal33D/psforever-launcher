using System.Diagnostics;
using System.IO;
using System.Net.Sockets;
using System.Text;

namespace PSForeverLauncher.Helpers;

/// <summary>
/// The few APIs that differ between .NET 8 and .NET Framework 4.8 (the Windows 7 build).
/// Each method behaves the same on both targets; only the implementation differs.
/// </summary>
internal static class Compat
{
    /// <summary>
    /// Windows 7 does not offer TLS 1.2 to .NET Framework by default; ask for it explicitly.
    /// .NET 8 already uses the OS default (TLS 1.2+), so this is a no-op there.
    /// </summary>
    public static void EnableTls12()
    {
#if NETFRAMEWORK
        System.Net.ServicePointManager.SecurityProtocol |= System.Net.SecurityProtocolType.Tls12;
#endif
    }

    public static Task<string> ReadAllTextAsync(string path)
    {
#if NETFRAMEWORK
        return ReadAllTextFrameworkAsync(path);
#else
        return File.ReadAllTextAsync(path);
#endif
    }

    public static Task WriteAllTextAsync(string path, string contents)
    {
#if NETFRAMEWORK
        return WriteAllTextFrameworkAsync(path, contents);
#else
        return File.WriteAllTextAsync(path, contents);
#endif
    }

    /// <summary>Connects, throwing <see cref="OperationCanceledException"/> when <paramref name="ct"/> fires.</summary>
    public static Task ConnectAsync(TcpClient client, string host, int port, CancellationToken ct)
    {
#if NETFRAMEWORK
        return WithCancellation(client.ConnectAsync(host, port), ct);
#else
        return client.ConnectAsync(host, port, ct).AsTask();
#endif
    }

    /// <summary>
    /// Reads, throwing <see cref="OperationCanceledException"/> when <paramref name="ct"/> fires.
    /// .NET Framework's NetworkStream ignores the token once a read has started, so the
    /// wait is cancelled here instead; the caller disposes the stream to end the read.
    /// </summary>
    public static Task<int> ReadAsync(Stream stream, byte[] buffer, CancellationToken ct)
    {
#if NETFRAMEWORK
        return WithCancellation(stream.ReadAsync(buffer, 0, buffer.Length, ct), ct);
#else
        return stream.ReadAsync(buffer.AsMemory(), ct).AsTask();
#endif
    }

    public static Task WriteAsync(Stream stream, byte[] buffer, CancellationToken ct)
    {
#if NETFRAMEWORK
        return WithCancellation(stream.WriteAsync(buffer, 0, buffer.Length, ct), ct);
#else
        return stream.WriteAsync(buffer.AsMemory(), ct).AsTask();
#endif
    }

    /// <summary>Kills the process and every process it started.</summary>
    public static void KillProcessTree(Process process)
    {
#if NETFRAMEWORK
        // Process.Kill(entireProcessTree) does not exist on .NET Framework; taskkill /T does
        // the same walk and ships with Windows 7.
        try
        {
            using var taskkill = Process.Start(new ProcessStartInfo
            {
                FileName = "taskkill.exe",
                Arguments = $"/PID {process.Id} /T /F",
                UseShellExecute = false,
                CreateNoWindow = true,
            });
            taskkill?.WaitForExit(10_000);
        }
        catch (System.ComponentModel.Win32Exception)
        {
            // taskkill unavailable: fall through to killing the root process.
        }

        if (!process.HasExited)
            process.Kill();
#else
        process.Kill(entireProcessTree: true);
#endif
    }

#if NETFRAMEWORK
    private static async Task<string> ReadAllTextFrameworkAsync(string path)
    {
        using var reader = new StreamReader(path, Encoding.UTF8, detectEncodingFromByteOrderMarks: true);
        return await reader.ReadToEndAsync().ConfigureAwait(false);
    }

    private static async Task WriteAllTextFrameworkAsync(string path, string contents)
    {
        // UTF-8 without BOM, matching File.WriteAllTextAsync on .NET 8.
        using var writer = new StreamWriter(path, append: false, new UTF8Encoding(false));
        await writer.WriteAsync(contents).ConfigureAwait(false);
    }

    private static async Task<T> WithCancellation<T>(Task<T> task, CancellationToken ct)
    {
        await WithCancellation((Task)task, ct).ConfigureAwait(false);
        return await task.ConfigureAwait(false);
    }

    private static async Task WithCancellation(Task task, CancellationToken ct)
    {
        if (!task.IsCompleted && ct.CanBeCanceled)
        {
            var cancelled = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            using (ct.Register(() => cancelled.TrySetResult(true)))
            {
                if (await Task.WhenAny(task, cancelled.Task).ConfigureAwait(false) != task)
                {
                    // Observe the abandoned operation's eventual failure (the caller disposes
                    // the socket) so it is not reported as an unobserved task exception.
                    _ = task.ContinueWith(t => _ = t.Exception, TaskContinuationOptions.OnlyOnFaulted);
                    throw new OperationCanceledException(ct);
                }
            }
        }

        await task.ConfigureAwait(false);
    }
#endif
}
