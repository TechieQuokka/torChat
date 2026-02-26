using TorChat;

// ─── 인자 파싱 ───────────────────────────────────────────────
if (args.Length == 0 || !int.TryParse(args[0], out int basePort))
{
    Console.WriteLine("사용법: TorChat.exe <basePort> [tor.exe 경로]");
    Console.WriteLine("예시:   dotnet run -- 9050 \"C:\\tools\\tor\\tor.exe\"");
    Console.WriteLine("        dotnet run -- 9060 \"C:\\tools\\tor\\tor.exe\"  (두 번째 인스턴스)");
    return;
}

var torExePath = args.Length >= 2 ? args[1] : "tor.exe";

var cts = new CancellationTokenSource();
Console.CancelKeyPress += (_, e) => { e.Cancel = true; cts.Cancel(); };

// ─── Tor 시작 ────────────────────────────────────────────────
using var torManager = new TorManager(basePort, torExePath: torExePath);

try
{
    await torManager.StartAsync(cts.Token);
}
catch (Exception ex)
{
    Console.WriteLine($"[오류] Tor 시작 실패: {ex.Message}");
    Console.WriteLine($"tor.exe 경로를 확인하세요: {torExePath}");
    return;
}

Console.WriteLine();
Console.WriteLine("╔══════════════════════════════════════════════════════╗");
Console.WriteLine("║                   TorChat P2P                       ║");
Console.WriteLine("╚══════════════════════════════════════════════════════╝");
Console.WriteLine($"  내 주소: {torManager.OnionAddress}");
Console.WriteLine($"  SOCKS 포트: {torManager.SocksPort}");
Console.WriteLine();

// ─── PeerListener (수신 대기) + PeerConnector (발신) ─────────
PeerConnector? connector = null;
PeerListener?  listener  = null;
bool isConnected = false;

void OnMessageReceived(string msg)
{
    Console.Write("\r" + new string(' ', Console.WindowWidth - 1) + "\r");
    Console.WriteLine($"[상대방] {msg}");
    Console.Write("> ");
}

// 항상 수신 대기 (P2P: 나도 서버)
listener = new PeerListener(torManager.ServicePort, OnMessageReceived);
listener.Start(cts.Token);

// ─── 메인 UI 루프 ────────────────────────────────────────────
Console.WriteLine("명령어:");
Console.WriteLine("  connect <상대방.onion>  - 상대방에게 연결");
Console.WriteLine("  quit                   - 종료");
Console.WriteLine("  (연결 후 메시지 입력)");
Console.WriteLine();

while (!cts.Token.IsCancellationRequested)
{
    Console.Write("> ");
    string? input;
    try { input = Console.ReadLine(); }
    catch { break; }

    if (input == null) break;
    input = input.Trim();
    if (string.IsNullOrEmpty(input)) continue;

    // ── quit ────────────────────────────────────────────────
    if (input.Equals("quit", StringComparison.OrdinalIgnoreCase) ||
        input.Equals("exit", StringComparison.OrdinalIgnoreCase))
    {
        cts.Cancel();
        break;
    }

    // ── connect <onion> ─────────────────────────────────────
    if (input.StartsWith("connect ", StringComparison.OrdinalIgnoreCase))
    {
        var parts = input.Split(' ', 2);
        if (parts.Length < 2 || string.IsNullOrWhiteSpace(parts[1]))
        {
            Console.WriteLine("[오류] 사용법: connect <상대방.onion>");
            continue;
        }

        var onionAddr = parts[1].Trim();
        connector = new PeerConnector(torManager.SocksPort, OnMessageReceived);

        try
        {
            await connector.ConnectAsync(onionAddr, remotePort: 9999, cts.Token);
            isConnected = true;
        }
        catch (Exception ex)
        {
            Console.WriteLine($"[오류] 연결 실패: {ex.Message}");
            connector = null;
        }
        continue;
    }

    // ── 메시지 전송 ─────────────────────────────────────────
    if (isConnected)
    {
        bool sent = false;

        if (connector?.IsConnected == true)
        {
            await connector.SendAsync(input, cts.Token);
            sent = true;
        }

        if (listener?.IsConnected == true)
        {
            await listener.SendAsync(input, cts.Token);
            sent = true;
        }

        if (!sent)
            Console.WriteLine("[알림] 연결된 상대방이 없습니다.");
    }
    else
    {
        if (listener?.IsConnected == true)
        {
            await listener.SendAsync(input, cts.Token);
            isConnected = true;
        }
        else
        {
            Console.WriteLine("[알림] 먼저 'connect <상대방.onion>' 으로 연결하거나, 상대방이 연결할 때까지 기다리세요.");
        }
    }
}

// ─── 정리 ────────────────────────────────────────────────────
Console.WriteLine("\n[종료 중...]");
listener?.Stop();
connector?.Disconnect();