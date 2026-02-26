using System.Net.Sockets;
using System.Text;

namespace TorChat;

/// <summary>
/// 상대방의 .onion 주소로 SOCKS5를 통해 연결하고 메시지를 송신합니다.
/// P2P: 내가 상대방 .onion으로 연결합니다.
/// </summary>
public class PeerConnector
{
    private readonly int _socksPort;
    private readonly Action<string> _onMessageReceived;
    private NetworkStream? _stream;

    public bool IsConnected => _stream != null;

    public PeerConnector(int socksPort, Action<string> onMessageReceived)
    {
        _socksPort         = socksPort;
        _onMessageReceived = onMessageReceived;
    }

    public async Task ConnectAsync(string onionAddress, int remotePort = 9999, CancellationToken ct = default)
    {
        Console.WriteLine($"[연결] {onionAddress}:{remotePort} 에 연결 시도 중...");

        _stream = await Socks5Client.ConnectAsync(
            "127.0.0.1", _socksPort,
            onionAddress, remotePort,
            ct);

        Console.WriteLine("[연결] 성공!");

        // 수신 루프 시작
        _ = Task.Run(() => ReceiveLoopAsync(ct), ct);
    }

    private async Task ReceiveLoopAsync(CancellationToken ct)
    {
        if (_stream == null) return;

        var buf = new byte[4096];
        var sb  = new StringBuilder();

        while (!ct.IsCancellationRequested)
        {
            try
            {
                int read = await _stream.ReadAsync(buf, ct);
                if (read == 0) { Console.WriteLine("\n[알림] 연결이 끊겼습니다."); break; }

                sb.Append(Encoding.UTF8.GetString(buf, 0, read));

                string data = sb.ToString();
                int newlineIdx;
                while ((newlineIdx = data.IndexOf('\n')) >= 0)
                {
                    var line = data[..newlineIdx].TrimEnd('\r');
                    data = data[(newlineIdx + 1)..];
                    if (!string.IsNullOrEmpty(line))
                        _onMessageReceived(line);
                }
                sb.Clear();
                sb.Append(data);
            }
            catch (OperationCanceledException) { break; }
            catch (Exception ex)
            {
                Console.WriteLine($"\n[수신 오류] {ex.Message}");
                break;
            }
        }
        _stream = null;
    }

    public async Task SendAsync(string message, CancellationToken ct = default)
    {
        if (_stream == null)
        {
            Console.WriteLine("[오류] 연결되지 않았습니다.");
            return;
        }
        var data = Encoding.UTF8.GetBytes(message + "\n");
        await _stream.WriteAsync(data, ct);
    }

    public void Disconnect()
    {
        _stream?.Close();
        _stream = null;
    }
}