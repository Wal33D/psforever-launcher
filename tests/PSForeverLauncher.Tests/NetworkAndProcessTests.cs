using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Text;
using PSForeverLauncher.Helpers;
using PSForeverLauncher.Models;
using PSForeverLauncher.Services;
using Xunit;

namespace PSForeverLauncher.Tests;

public sealed class NetworkAndProcessTests
{
    private static ServerEntry Local(int port) => new() { Id = "local", Host = "127.0.0.1", AdminPort = port };

    [Fact]
    public async Task Query_ReadsListPlayersReply()
    {
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;
        var server = Task.Run(async () =>
        {
            using var socket = await listener.AcceptTcpClientAsync();
            var stream = socket.GetStream();
            var buffer = new byte[64];
            var read = await stream.ReadAsync(buffer, 0, buffer.Length);
            Assert.Equal("list_players\n", Encoding.UTF8.GetString(buffer, 0, read));
            var reply = Encoding.UTF8.GetBytes("{\"count\":1,\"players\":[{\"name\":\"x\",\"faction\":\"VS\",\"char_id\":7}]}\n");
            await stream.WriteAsync(reply, 0, reply.Length);
        });

        try
        {
            var service = new ServerQueryService();
            await service.QueryServerAsync(Local(port));
            await server;

            var status = service.GetStatus(Local(port));
            Assert.Equal(ServerConnectionState.Online, status.State);
            Assert.Equal(1, status.VSCount);
        }
        finally
        {
            listener.Stop();
        }
    }

    [Fact]
    public async Task Query_SilentServerTimesOutAsOffline()
    {
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;
        try
        {
            var service = new ServerQueryService();
            var watch = Stopwatch.StartNew();
            await service.QueryServerAsync(Local(port));

            // The 5 s read timeout must fire on both targets (net48's NetworkStream ignores the token).
            Assert.InRange(watch.Elapsed, TimeSpan.FromSeconds(4), TimeSpan.FromSeconds(20));
            var status = service.GetStatus(Local(port));
            Assert.Equal(ServerConnectionState.Offline, status.State);
            Assert.Equal("Empty response", status.ErrorMessage);
        }
        finally
        {
            listener.Stop();
        }
    }

    [Fact]
    public async Task Query_RefusedPortIsUnreachable()
    {
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;
        listener.Stop();

        var service = new ServerQueryService();
        await service.QueryServerAsync(Local(port));

        var status = service.GetStatus(Local(port));
        Assert.Equal(ServerConnectionState.Unknown, status.State);
        Assert.Equal("Server unreachable", status.ErrorMessage);
    }

    [Fact]
    public async Task Query_CallerCancellationPropagates()
    {
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;
        try
        {
            using var cts = new CancellationTokenSource(TimeSpan.FromMilliseconds(500));
            await Assert.ThrowsAnyAsync<OperationCanceledException>(
                () => new ServerQueryService().QueryServerAsync(Local(port), cts.Token));
        }
        finally
        {
            listener.Stop();
        }
    }

    [Fact]
    public void KillProcessTree_KillsChildren()
    {
        var before = new HashSet<int>(Process.GetProcessesByName("PING").Select(p => p.Id));
        using var root = Process.Start(new ProcessStartInfo
        {
            FileName = "cmd.exe",
            Arguments = "/c ping -n 120 127.0.0.1 >nul",
            UseShellExecute = false,
            CreateNoWindow = true,
        })!;

        Process? child = null;
        var deadline = DateTime.UtcNow.AddSeconds(10);
        while (child is null && DateTime.UtcNow < deadline)
        {
            child = Process.GetProcessesByName("PING").FirstOrDefault(p => !before.Contains(p.Id));
            if (child is null) Thread.Sleep(100);
        }
        Assert.NotNull(child);

        Compat.KillProcessTree(root);

        Assert.True(root.WaitForExit(10_000), "root still running");
        Assert.True(child!.WaitForExit(10_000), "child still running");
    }
}
