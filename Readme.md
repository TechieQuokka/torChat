# TorChat - P2P Console Chat over Tor

중앙 서버 없는 순수 P2P 채팅. 각 인스턴스가 Tor Hidden Service를 통해 직접 통신합니다.

## 사전 준비

### 1. Tor Expert Bundle 다운로드

https://www.torproject.org/download/tor/

Windows용 `tor-expert-bundle-windows-x86_64-*.tar.gz` 다운로드 후 압축 해제.  
`tor.exe`를 TorChat.exe와 같은 폴더에 넣거나 PATH에 추가.

### 2. 빌드

```
dotnet build -c Release
```

## 실행 방법 (같은 PC에서 2개 인스턴스 테스트)

**터미널 1 (Alice)**

```
TorChat.exe 9050
```

**터미널 2 (Bob)**

```
TorChat.exe 9060
```

각 인스턴스 시작 시 `.onion` 주소가 출력됩니다.

## 연결 방법

```
> connect xxxxxxxxxxxxxxxxxxxx.onion
```

Alice 터미널에서 Bob의 .onion 주소로 connect, 또는 그 반대.  
한쪽만 connect하면 됩니다. 연결되면 양방향 채팅 시작.

## 포트 규칙

| basePort | SOCKS | Control | Service |
| -------- | ----- | ------- | ------- |
| 9050     | 9050  | 9051    | 9052    |
| 9060     | 9060  | 9061    | 9062    |

## 주의사항

- Tor 부트스트랩에 **30~90초** 소요됩니다 (첫 실행 시 더 걸릴 수 있음)
- 테스트 환경: Windows 10/11, .NET 8
- 모든 트래픽은 Tor 네트워크를 경유합니다 (같은 PC라도 localhost 직접 연결 X)
