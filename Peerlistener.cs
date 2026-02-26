using System.Net;
using System.Net.Sockets;
using System.Text;

namespace TorChat;

/// <summary>
/// Hidden Service 포트에서 연결을 수락하고 메시지를 수신합니다.
/// P2P: 상대방이 내 .onion으로 연결해 옵니다.
/// </summary>
public class PeerListener
{
    private readonly int _listenPort;
    private readonly Action<string> _onMessageReceived;
    private TcpListener? _listener;
    private NetworkStream? _peerStream;
    private bool _running;

    public bool IsConnected => _peerStream != null;

    public PeerListener(int listenPort, Action<string> onMessageReceived)
    {
        _listenPort       = listenPort;
        _onMessageReceived = onMessageReceived;
    }

    public void Start(CancellationToken ct)
    {
        _running  = true;
        _listener = new TcpListener(IPAddress.Loopback, _listenPort);
        _listener.Start();

        _ = Task.Run(() => AcceptLoopAsync(ct), ct);
    }

    private async Task AcceptLoopAsync(CancellationToken ct)
    {
        while (_running && !ct.IsCancellationRequested)
        {
            try
            {
                var client = await _listener!.AcceptTcpClientAsync(ct);
                _peerStream = client.GetStream();
                Console.WriteLine("\n[알림] 상대방이 연결되었습니다!");
                _ = Task.Run(() => ReceiveLoopAsync(_peerStream, ct), ct);
            }
            catch (OperationCanceledException) { break; }
            catch (Exception ex)
            {
                if (_running) Console.WriteLine($"[PeerListener 오류] {ex.Message}");
            }
        }
    }

    private async Task ReceiveLoopAsync(NetworkStream stream, CancellationToken ct)
    {
        var buf = new byte[4096];
        var sb  = new StringBuilder();

        while (!ct.IsCancellationRequested)
        {
            try
            {
                int read = await stream.ReadAsync(buf, ct);
                if (read == 0) { Console.WriteLine("\n[알림] 상대방 연결이 끊겼습니다."); break; }

                sb.Append(Encoding.UTF8.GetString(buf, 0, read));

                // 줄 단위로 처리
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
        _peerStream = null;
    }

    public async Task SendAsync(string message, CancellationToken ct = default)
    {
        if (_peerStream == null)
        {
            Console.WriteLine("[오류] 연결된 상대방이 없습니다.");
            return;
        }
        var data = Encoding.UTF8.GetBytes(message + "\n");
        await _peerStream.WriteAsync(data, ct);
    }

    public void Stop()
    {
        _running = false;
        _listener?.Stop();
    }
}