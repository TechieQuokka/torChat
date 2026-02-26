using System.Diagnostics;
using System.Net.Sockets;
using System.Text;

namespace TorChat;

/// <summary>
/// Tor 프로세스를 실행하고 Hidden Service를 관리합니다.
/// 포트 규칙: base=9050 → SOCKS=base, Control=base+1, Service=base+2
/// </summary>
public class TorManager : IDisposable
{
    private readonly int _socksPort;
    private readonly int _controlPort;
    private readonly int _servicePort;
    private readonly string _dataDir;
    private readonly string _torExePath;
    private Process? _torProcess;
    private bool _bootstrapDone = false;

    public int SocksPort => _socksPort;
    public int ServicePort => _servicePort;
    public string? OnionAddress { get; private set; }

    public TorManager(int basePort, string torExePath = "tor.exe")
    {
        _socksPort   = basePort;
        _controlPort = basePort + 1;
        _servicePort = basePort + 2;
        _dataDir     = Path.GetFullPath($"tordata_{basePort}");
        _torExePath  = torExePath;
    }

    public async Task StartAsync(CancellationToken ct = default)
    {
        var hsDir = Path.Combine(_dataDir, "hidden_service");
        Directory.CreateDirectory(_dataDir);
        Directory.CreateDirectory(hsDir);

        var torrcPath = Path.Combine(_dataDir, "torrc");
        var torrc = $"""
            SocksPort {_socksPort}
            ControlPort {_controlPort}
            DataDirectory {_dataDir.Replace("\\", "/")}
            HiddenServiceDir {hsDir.Replace("\\", "/")}
            HiddenServicePort 9999 127.0.0.1:{_servicePort}
            Log notice stdout
            """;
        await File.WriteAllTextAsync(torrcPath, torrc, ct);

        _torProcess = new Process
        {
            StartInfo = new ProcessStartInfo
            {
                FileName               = _torExePath,
                Arguments              = $"-f \"{torrcPath}\"",
                RedirectStandardOutput = true,
                RedirectStandardError  = true,
                UseShellExecute        = false,
                CreateNoWindow         = true,
            }
        };

        // stdout 실시간 출력
        _torProcess.OutputDataReceived += (_, e) =>
        {
            if (e.Data == null) return;

            // Bootstrapped 라인만 파싱해서 깔끔하게 출력
            if (e.Data.Contains("Bootstrapped"))
            {
                var idx = e.Data.IndexOf("Bootstrapped");
                Console.WriteLine($"[Tor] {e.Data[idx..]}");

                if (e.Data.Contains("Bootstrapped 100%"))
                    _bootstrapDone = true;
            }
            else if (e.Data.Contains("[warn]") || e.Data.Contains("[err]"))
            {
                Console.WriteLine($"[Tor] {e.Data}");
            }
        };

        _torProcess.Start();
        _torProcess.BeginOutputReadLine();

        Console.WriteLine($"[Tor] 시작 중... (SOCKS:{_socksPort} Control:{_controlPort} Service:{_servicePort})");

        // 부트스트랩 완료 대기
        await WaitForBootstrapAsync(ct);

        // .onion 주소 읽기
        var hostnameFile = Path.Combine(_dataDir, "hidden_service", "hostname");
        for (int i = 0; i < 30; i++)
        {
            if (File.Exists(hostnameFile))
            {
                OnionAddress = (await File.ReadAllTextAsync(hostnameFile, ct)).Trim();
                break;
            }
            await Task.Delay(1000, ct);
        }

        if (OnionAddress == null)
            throw new Exception("Hidden Service .onion 주소를 가져올 수 없습니다.");
    }

    private async Task WaitForBootstrapAsync(CancellationToken ct)
    {
        var deadline = DateTime.UtcNow.AddSeconds(180);
        while (DateTime.UtcNow < deadline && !ct.IsCancellationRequested)
        {
            if (_bootstrapDone) return;
            await Task.Delay(500, ct);
        }
        throw new TimeoutException("Tor 부트스트랩 타임아웃 (180초)");
    }

    public async Task<string> SendControlCommandAsync(string command)
    {
        using var tcp = new TcpClient();
        await tcp.ConnectAsync("127.0.0.1", _controlPort);
        using var stream = tcp.GetStream();

        var auth = Encoding.ASCII.GetBytes("AUTHENTICATE\r\n");
        await stream.WriteAsync(auth);
        await stream.FlushAsync();

        var buf = new byte[1024];
        _ = await stream.ReadAsync(buf.AsMemory());

        var cmd = Encoding.ASCII.GetBytes(command);
        await stream.WriteAsync(cmd);
        await stream.FlushAsync();

        var responseBuf = new byte[4096];
        int read = await stream.ReadAsync(responseBuf.AsMemory());
        return Encoding.ASCII.GetString(responseBuf, 0, read);
    }

    public void Stop()
    {
        try { _torProcess?.Kill(); } catch { }
        _torProcess = null;
    }

    public void Dispose() => Stop();
}