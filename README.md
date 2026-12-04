# YhLibrary

직렬화, HTTP, gRPC, 프레임 기반 바이트 스트림(TCP / RS-232 / MDB), P/Invoke 편의 기능을 다루는 개인용 .NET 10 유틸리티 라이브러리. 모든 모듈을 시각적으로 시연할 수 있는 WPF 샘플 앱 포함.

## 기술 스택

- **.NET 10** (최신 LTS, 2025년 11월)
- C# (nullable reference types, implicit usings 활성화)
- 단위 테스트: **MSTest**
- 데모 앱: WPF (`net10.0-windows`)
- 데모 로깅: Serilog
- 솔루션 형식: `.slnx` (.NET 10 기본, XML 기반)

## 솔루션 구조

```
YhLibrary.slnx
├── Directory.Build.props      모든 csproj 공통 설정 (TargetFramework=net10.0, Nullable, ImplicitUsings, MSTest)
├── Directory.Packages.props   Central Package Management — 모든 NuGet 버전 단일 소스
├── src/                       ← 라이브러리 프로젝트
│   ├── YhLibrary.Shared        공유 상수 (AuthScheme, RetryDefaults) — Http/Grpc 가 참조
│   ├── YhLibrary.Framing       스트림 프레이밍 전략 (codec + FramedStreamClient)
│   ├── YhLibrary.Serialization JSON, XML, YAML, Protobuf, MessagePack
│   ├── YhLibrary.Http          ApiClient (HttpClient 래퍼) + 재시도 + 멀티파트 + 인증
│   ├── YhLibrary.Grpc          GrpcChannelFactory (Grpc.Net.Client 래퍼) + 인증 + 재시도 ServiceConfig
│   ├── YhLibrary.Sockets       TCP 프레임 클라이언트/서버 + UDP 데이터그램
│   ├── YhLibrary.Serial        SerialPort 래퍼 (RS-232)
│   ├── YhLibrary.Mdb           MDB(자판기 버스) 프레임 primitives + transport
│   └── YhLibrary.Native        P/Invoke 편의 기능: NativeDll, 마샬링 RAII, 에러 헬퍼
├── tests/                     ← MSTest 프로젝트
│   ├── YhLibrary.Framing.Tests           (49)
│   ├── YhLibrary.Serialization.Tests     (61)
│   ├── YhLibrary.Http.Tests              (65)
│   ├── YhLibrary.Grpc.Tests              (26)
│   ├── YhLibrary.Sockets.Tests           (21)
│   ├── YhLibrary.Mdb.Tests               (40)
│   └── YhLibrary.Native.Tests            (42)
└── samples/
    └── YhLibrary.WpfDemo      모든 모듈을 탭으로 시연하는 WPF 앱 + Serilog 파일 로깅
```

**총 304개 단위 테스트 (7개 테스트 프로젝트).**

## 모듈 의존 관계

```
                  ┌──────────────────────┐
                  │  YhLibrary.Framing    │ ◄────────────────────┐
                  │  IFrameCodec, codecs, │                       │
                  │  FramedStreamClient   │ ◄──────┐              │
                  └──────────────────────┘         │              │
                              ▲                    │              │
                              │                    │              │
              ┌───────────────┼─────────┐          │              │
              │               │         │          │              │
   ┌──────────────────┐ ┌──────────┐  ┌──────────────┐  ┌──────────────────────┐
   │ YhLibrary.Serial │ │YhLib.Mdb │  │YhLib.Sockets │  │ YhLibrary.Serialization│
   │  (SerialPort)    │ │ (frame,  │  │  (TCP, UDP)  │  │  (JSON/XML/YAML/      │
   │                  │ │  cksum,  │  │              │  │   Protobuf/MsgPack)   │
   │                  │ │transport)│  │              │  │  + IBinarySerializer  │
   └──────────────────┘ └──────────┘  └──────────────┘  └──────────────────────┘
                              ▲                                    ▲
                              │                                    │
                              │              ┌─────────────────────┘
                              │              │
                       ┌──────┴──────────────┴─┐    ┌──────────────────┐
                       │  YhLibrary.Http        │    │ YhLibrary.Native │
                       │  (ApiClient + Retry +  │    │  (P/Invoke)      │
                       │   Multipart + Auth)    │    │                  │
                       └────────────────────────┘    └──────────────────┘

                       ┌────────────────────────┐         ┌────────────────────┐
                       │  YhLibrary.Grpc         │ ──────► │  YhLibrary.Shared   │ ◄── Http
                       │  (GrpcChannelFactory +  │         │  (AuthScheme,      │
                       │   Auth + RetryPolicy)   │         │   RetryDefaults)   │
                       └────────────────────────┘         └────────────────────┘
                                    ▲
                                    │
                       ┌────────────┴────────────────────┐
                       │   samples/YhLibrary.WpfDemo      │
                       │   (위 전부 참조)                 │
                       └──────────────────────────────────┘
```

## 빠른 시작

```bash
# 솔루션 전체 빌드
dotnet build

# 304개 단위 테스트 실행
dotnet test

# WPF 데모 실행 (Windows 전용)
dotnet run --project samples/YhLibrary.WpfDemo
```

데모 로그는 `samples/YhLibrary.WpfDemo/bin/Debug/net10.0-windows/logs/demo-YYYYMMDD.log` 에 일별로 기록됩니다.

## 시크릿 / 환경 설정

이 라이브러리 자체는 시크릿이 필요 없습니다 — 라이브러리 코드와 단위 테스트는 외부 자격증명 없이 동작합니다.

### `.gitignore` 가 막는 것 (변경 전 확인)

| 패턴 | 의미 |
|---|---|
| `.env`, `.env.local`, `.env.*.local` | 모든 dotenv 로컬 override |
| `secrets/`, `secrets.local.*` | 시크릿 디렉터리 / 파일 |
| `*.local.json`, `*.local.env`, `*.Secrets.cs` | 일반 로컬 시크릿 패턴 |
| `.claude/*` | Claude Code 개인 설정 (`agents/`, `workflows/` 하네스 정의만 저장소에 포함) |
| `bin/`, `obj/`, `[Ll]ogs/`, `.vs/`, `.idea/` | 빌드/IDE 산출물 |

새 시크릿이 필요한 모듈을 추가하면 위 패턴 중 하나에 맞춰 파일 이름을 짓거나, `.gitignore` 에 새 항목을 추가하세요.

### 절대 경로 정책

라이브러리 소스 / csproj 어디에도 `D:\...` / `C:\...` / `/Users/...` 같은 머신 절대 경로가 박혀있지 않습니다. WpfDemo 의 로그 출력 경로(`logs/demo-*.log`)도 실행 디렉터리 기준 상대 경로입니다.

이 라이브러리를 다른 솔루션에서 참조할 때(예: Mashil-Back) 위치는 호스트 솔루션의 MSBuild property 로 옮겨두세요 — 이 저장소는 위치를 모르는 게 정답입니다.

## 모듈 요약

| 모듈 | 목적 | 핵심 타입 |
|---|---|---|
| `Framing` | 메시지 경계가 없는 바이트 스트림(TCP, serial)에서 프레임 경계 정의 | `IFrameCodec`, `DelimiterFrameCodec`, `LengthPrefixedFrameCodec`, `FixedSizeFrameCodec`, `FramedStreamClient` |
| `Serialization` | `ContentType` 기반 텍스트 직렬화 + 별도 바이너리 인터페이스 | `ISerializer`, `IBinarySerializer`, `JsonSerializer`, `XmlSerializer`, `YamlSerializer`, `ProtobufSerializer`, `MessagePackSerializer` |
| `Http` | `HttpClient` 위에 content negotiation, 재시도, 멀티파트, 인증 추가 | `ApiClient`, `RetryHandler`, `RetryOptions`, `MultipartFormBuilder` |
| `Grpc` | `Grpc.Net.Client` 채널 팩토리; deadline / 인증 metadata / 재시도 ServiceConfig 기본값 | `GrpcChannelFactory`, `GrpcChannelOptions`, `GrpcRetryPolicy` |
| `Shared` | 모듈 간 공유 상수 (auth header / scheme, retry 기본값) | `AuthScheme`, `RetryDefaults` |
| `Sockets` | TCP/UDP 래퍼; TCP는 `Framing`과 조합 | `TcpFramedClient`, `TcpFramedServer`, `UdpDatagramClient` |
| `Serial` | RS-232 래퍼; `FramedStreamClient`와 조합해서 프레임 I/O | `SerialPortClient`, `SerialPortSettings` |
| `Mdb` | MDB(Multi-Drop Bus, 자판기) primitives; transport-agnostic | `MdbFrame`, `MdbChecksum`, `MdbPeripheralAddress`, `IMdbTransport`, `ConverterMdbTransport` |
| `Native` | P/Invoke 편의 기능: 동적 DLL 로딩, 마샬링 RAII, Win32/HRESULT 헬퍼 | `NativeDll`, `NativeDllBinding`, `NativeBuffer`, `Utf8StringPin`, `Win32Helper`, `Hresult`, `NativeException` |

## 가상 시뮬레이션 테스트 툴 (`tools/YhLibrary.Payments.TestTool`)

실제 장비 없이 라이브러리 전체를 검증하는 WPF 툴(`YhPayTestTool.exe`).

| 화면 | 내용 |
|---|---|
| 결제 콘솔 | 가상 VAN 단말 / 가상 PG로 결제·취소·조회 |
| 단말기 시뮬레이터 | TCP로 붙는 가상 결제 단말 (응답 동작·지연 조절) |
| MDB 시뮬레이터 | 컨버터 뒤 가상 주변장치 3대(코인·지폐·캐시리스). 응답 모드(정상/체크섬 깨짐/NAK/무응답), POLL 이벤트 주입, 호스트 콘솔 |
| 시나리오 | 결제 14 + 라이브러리 48 = 62개 회귀 시나리오. 묶음 필터, JSON 내보내기 |

라이브러리 시나리오는 모듈별로: Framing(분할/병합 수신, EOF, 버퍼 초과) · Sockets(TCP 에코·동시 접속·끊김, UDP) · Serial · MDB(RESET/SETUP/POLL, 다중 장치, 체크섬 양방향, 무응답) · Serialization(5종 왕복) · HTTP(루프백 Kestrel: JSON/MessagePack/Protobuf, 인증 헤더, 재시도, POST 비재시도, 멀티파트, 1MB) · gRPC(h2c: 단항, metadata, 스트리밍, deadline, 재시도 정책) · Native(kernel32: 로드, 바인딩, UTF-8 핀, 버퍼, Win32/HRESULT 에러).

```bash
# 헤드리스 (CI·하네스). 실패 시 종료 코드 1, 잘못된 suite 는 2. 건너뜀은 실패 아님.
YhPayTestTool.exe --run-scenarios out.json --suite all        # 기본값
YhPayTestTool.exe --run-scenarios out.json --suite payments   # 결제만
YhPayTestTool.exe --run-scenarios out.json --suite library    # 결제 외 전 모듈
YhPayTestTool.exe --run-scenarios out.json --suite mdb        # 모듈 하나 (framing, sockets, serial, mdb, serialization, http, grpc, native)
```

시리얼 루프백 시나리오만 가상 COM 쌍(com0com 등)이 필요하다: `YH_SERIAL_LOOPBACK=COM5,COM6`. 없으면 건너뜀으로 기록된다.

## 문서

- **[docs/MANUAL.md](docs/MANUAL.md)** — 모듈별 상세 사용법 + 동작하는 코드 예시.

## 설계 컨벤션

라이브러리 전반에 반복되는 패턴이 몇 개 있습니다 — 알고 보면 코드 읽기가 빨라집니다:

1. **직렬화기 3-mode 생성자** — 모든 `ISerializer`/`IBinarySerializer` 구현체는 다음 셋을 노출:
   - `new TheSerializer()` — opinionated 기본값 (camelCase, null 생략, enum-as-string 등)
   - `new TheSerializer(options)` — 호출자가 옵션 전부 소유
   - `TheSerializer.CreateDefaultOptions()` 정적 팩토리 — 기본값의 mutable 복사본을 반환해서 한두 필드만 변경 가능
2. **바이트 스트림에는 어디서나 `IFrameCodec`** — 같은 codec 3개가 serial/TCP/MDB 모두에서 재사용. 새 트랜스포트 추가 = `Stream` 노출 + `FramedStreamClient` 결합
3. **`ApiClient`의 어댑터 기반 content negotiation** — 내부 `IContentAdapter`가 텍스트 `ISerializer`나 바이너리 `IBinarySerializer`를 감싸서, payload 형식과 무관하게 `ApiClient` API는 동일
4. **네이티브 바인딩은 `[UnmanagedFunctionPointer]` 델리게이트** — `NativeDllBinding` 서브클래스가 명시적 calling convention(StdCall/Cdecl/Winapi)으로 델리게이트 선언, `GetCached<T>([CallerMemberName])`이 export를 property 이름으로 자동 resolve + 캐시
5. **빌드 인프라가 단일 소스** — csproj 는 자기 모듈 고유 항목만 (PackageReference / ProjectReference / 특수 property). 공통 사항은 솔루션 루트에 모음:
   - `Directory.Build.props` — `TargetFramework=net10.0` / `Nullable=enable` / `ImplicitUsings=enable` / `LangVersion=latest`. 이름이 `*.Tests` 인 프로젝트는 자동으로 MSTest + `Microsoft.VisualStudio.TestTools.UnitTesting` global using 획득.
   - `Directory.Packages.props` — Central Package Management(`ManagePackageVersionsCentrally=true`). 모든 패키지의 버전이 여기 한 곳에. csproj 의 `<PackageReference>` 는 `Include` 만, `Version` 없음.
   - `YhLibrary.Shared` — 모듈 간 공유 상수만 (예: `AuthScheme.Bearer`, `RetryDefaults.MaxAttempts`). 의존 그래프 부풀리는 걸 막기 위해 모든 모듈이 자동 참조하지는 않고, 실제로 쓰는 모듈(`Http`, `Grpc`)만 `<ProjectReference>`. transitive 로 흘러서 WpfDemo 처럼 상위 consumer 는 추가 참조 불필요.

## 라이선스

[MIT License](LICENSE) © 2026 ironhiro

의존 NuGet 패키지는 모두 MIT 또는 Apache-2.0 입니다 (protobuf-net · Grpc.* · Serilog = Apache-2.0, 나머지 MIT).

## 외주 프로젝트에서 사용하기

소스 경로 참조(`ProjectReference`) 대신 **버전 고정된 NuGet 패키지**로 참조합니다 — 납품받은 고객이 YhLibrary 소스 없이도 빌드할 수 있어야 하기 때문입니다.

```bash
# 1) 패키지 생성 (src/ 라이브러리만 패키징됨)
dotnet pack -c Release -o ./artifacts

# 2) 고객 저장소에 로컬 피드로 동봉: <고객repo>/packages/ 에 필요한 .nupkg 복사 후 nuget.config
#    <add key="local" value="./packages" />
# 3) 고객 csproj
#    <PackageReference Include="YhLibrary.Serial" Version="0.1.0" />
```

납품 계약에는 "YhLibrary 는 수행사가 사전에 보유한 MIT 라이선스 오픈소스이며, 납품물에는 사용권만 포함된다"는 취지의 조항을 넣습니다.
