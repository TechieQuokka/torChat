using System.Net.Sockets;
using System.Text;

namespace TorChat;

/// <summary>
/// SOCKS5 프록시를 통해 .onion 주소로 TCP 연결을 수립합니다.
/// </summary>
public static class Socks5Client
{
    public static async Task<NetworkStream> ConnectAsync(
        string socksHost, int socksPort,
        string targetHost, int targetPort,
        CancellationToken ct = default)
    {
        var tcp = new TcpClient();
        await tcp.ConnectAsync(socksHost, socksPort, ct);
        var stream = tcp.GetStream();

        // SOCKS5 핸드셰이크
        // 1) 인증 협상: VER=5, NMETHODS=1, METHOD=0(No Auth)
        await stream.WriteAsync(new byte[] { 0x05, 0x01, 0x00 }, ct);

        var resp = new byte[2];
        await ReadExactAsync(stream, resp, ct);
        if (resp[0] != 0x05 || resp[1] != 0x00)
            throw new Exception("SOCKS5 인증 협상 실패");

        // 2) 연결 요청: VER=5, CMD=CONNECT, RSV=0, ATYP=3(도메인)
        var hostBytes  = Encoding.ASCII.GetBytes(targetHost);
        var portBytes  = new byte[] { (byte)(targetPort >> 8), (byte)(targetPort & 0xFF) };

        var request = new List<byte>
        {
            0x05, 0x01, 0x00, 0x03,
            (byte)hostBytes.Length
        };
        request.AddRange(hostBytes);
        request.AddRange(portBytes);

        await stream.WriteAsync(request.ToArray(), ct);

        // 3) 응답 읽기
        var connResp = new byte[10];
        await ReadExactAsync(stream, connResp, ct);

        if (connResp[1] != 0x00)
            throw new Exception($"SOCKS5 연결 실패: REP=0x{connResp[1]:X2}");

        return stream;
    }

    private static async Task ReadExactAsync(NetworkStream stream, byte[] buf, CancellationToken ct)
    {
        int total = 0;
        while (total < buf.Length)
        {
            int read = await stream.ReadAsync(buf, total, buf.Length - total, ct);
            if (read == 0) throw new Exception("연결이 끊겼습니다.");
            total += read;
        }
    }
}