# PSForever Launcher v2

A WPF launcher for PlanetSide on the [PSForever](https://psforever.net) server: it shows which servers are up and how
many players each faction has, writes `client.ini` for the server you pick, and starts `planetside.exe`.

## Builds

The app is built for two .NET targets from the same code:

| Build | Runs on | Artifact |
|-------|---------|----------|
| `net8.0-windows` | Windows 10 and 11 | `PSForeverLauncher-net8-win-x64` (one self-contained `PSForeverLauncher.exe`) |
| `net48` | Windows 7 SP1 and later | `PSForeverLauncher-net48-win7` (a folder: unzip it and run `PSForeverLauncher.exe`) |

Every push builds both targets, runs the tests on both, and uploads both artifacts on GitHub Actions
(`.github/workflows/build.yml`, Windows runner). Download them from the run's **Artifacts** section.

Build locally on Windows with the .NET 8 SDK:

```powershell
dotnet build PSForeverLauncher.sln -c Release
dotnet test PSForeverLauncher.sln -c Release
dotnet publish src/PSForeverLauncher/PSForeverLauncher.csproj -c Release -f net48 -o out/net48-win7
```

## Windows 7

Use the `PSForeverLauncher-net48-win7` build. The .NET 8 build does not run on Windows 7.

1. **Install .NET Framework 4.8.** Windows 7 ships with an older .NET Framework (often 4.5.2), which is not enough.
   .NET Framework 4.8 supports Windows 7 SP1. Get the offline installer from Microsoft:
   <https://dotnet.microsoft.com/download/dotnet-framework/net48> (choose **Runtime, Offline installer**;
   Microsoft documents it as KB4503548). Reboot after installing. If the launcher is started without 4.8,
   Windows says which .NET Framework version it needs.
2. **Unzip** `PSForeverLauncher-net48-win7.zip` into its own folder, for example `C:\Games\PSForeverLauncher`, and run
   `PSForeverLauncher.exe`. Keep all the files in the folder together.
3. **Game folder.** The launcher looks for `planetside.exe` in the registry and then in these folders:
   `C:\Games\PlanetSide` (the folder on the Windows 7 laptop), `C:\PlanetSide`, `D:\Games\PlanetSide`, `D:\PlanetSide`,
   and the Sony Online Entertainment folders under `Program Files`. If it is somewhere else, pick it in **Settings**.
4. **Server.** The game connects to `play.psforever.net:51000` (UDP); the launcher writes that into `client.ini` in the
   game folder. Server status and player counts come from TCP port 51002 on the same host.

The Windows 7 build turns on TLS 1.2 at startup, because .NET Framework on Windows 7 does not use it by default.

## What differs between the two builds

The behaviour is the same; only these calls have a separate .NET Framework path (all in
`src/PSForeverLauncher/Helpers/Compat.cs`):

- `File.ReadAllTextAsync` / `File.WriteAllTextAsync`: StreamReader/StreamWriter (UTF-8, no BOM on write).
- `TcpClient.ConnectAsync(host, port, token)`, `Stream.ReadAsync/WriteAsync(Memory, token)`: the .NET Framework
  overloads, with the cancellation token enforced by the helper (the Framework's NetworkStream ignores it once a read
  has started, so the 5 s status timeout would otherwise never fire).
- `Process.Kill(entireProcessTree: true)`: `taskkill /T /F` on .NET Framework.
- TLS 1.2: `ServicePointManager.SecurityProtocol` on .NET Framework only.

The net48 build also takes `System.Text.Json` from NuGet and uses PolySharp for C# features the Framework lacks
(`init`, ranges, nullable attributes).
