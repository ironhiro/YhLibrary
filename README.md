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
│   ├── YhLibrary.Native        P/Invoke 편의 기능: NativeDll, 마샬링 RAII, 에러 헬퍼
│   └── YhLibrary.Wpf           WPF 공용 조각 (net10.0-windows): 변환기, Motion·부착 동작, TransitionContent, 전역 단축키, 맨 앞 창 감시
├── tests/                     ← MSTest 프로젝트
│   ├── YhLibrary.Framing.Tests           (49)
│   ├── YhLibrary.Serialization.Tests     (61)
│   ├── YhLibrary.Http.Tests              (65)
│   ├── YhLibrary.Grpc.Tests              (26)
│   ├── YhLibrary.Sockets.Tests           (21)
│   ├── YhLibrary.Mdb.Tests               (40)
│   ├── YhLibrary.Native.Tests            (42)
│   └── YhLibrary.Wpf.Tests               (29)
└── samples/
    └── YhLibrary.WpfDemo      모든 모듈을 탭으로 시연하는 WPF 앱 + Serilog 파일 로깅
```

**총 333개 단위 테스트 (8개 테스트 프로젝트).**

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
| `.claude/` | Claude Code 개인 설정/에이전트 (개인 도구 — 저장소에 포함하지 않음) |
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

개인 프로젝트, 라이선스 미지정.

## YhLibrary.Wpf

WPF 앱에서 되풀이해 쓰는 조각. `net10.0-windows`, 외부 패키지 없음. XAML에서는 네임스페이스 하나로 쓴다:
`xmlns:yh="https://github.com/ironhiro/YhLibrary/wpf"`.

| 네임스페이스 | 형식 | 하는 일 |
|---|---|---|
| `YhLibrary.Wpf.Converters` | `InverseBoolConverter`, `InverseBoolToVisibilityConverter`, `BoolToIndexConverter`, `IndexToNumberConverter` | bool 반전, true면 숨김, bool ↔ 0/1, 0부터 순번 → "01" |
| `YhLibrary.Wpf.Animation` | `Motion` | 200ms ease-out 공용 움직임(`To`, `FadeIn`), 부착 동작 `Motion.FadeOnShow`, Windows 애니메이션 설정 존중(`ApplySystemSetting`) |
| `YhLibrary.Wpf.Controls` | `TransitionContent`, `SlidingIndicator` | 페이지 교차 전환(이전 화면을 그림으로 찍어 흐리게) + ViewModel 형식별 화면 캐시·`Prewarm`, 고른 항목 표시를 미끄러뜨리기 |
| `YhLibrary.Wpf.Controls` | `HistoryGraph`, `BarStrip`, `SegmentMeter` | 최근 값 흐름(위아래 두 계열 가능), 값마다 세로 막대, 가로 양 표시(칸·이어진 막대). 색은 `Fill`·`Stroke`·`Track`으로 받는다 |
| `YhLibrary.Wpf.Controls` | `MotionIcon` | 값(0~100)이 클수록 빨리 움직이는 그림: 달리는 고양이(`Cat`), 값만큼 차는 물(`Water`), 도는 팬(`Fan`) |
| `YhLibrary.Wpf.Controls` | `TrayIcon` | 트레이 아이콘: `Source`·`Text`·`ContextMenu`·`Click`. 탐색기가 다시 시작돼도 유지 |
| `YhLibrary.Wpf.Behaviors` | `FocusVisual` | `DisableGlobally()`: 앱 전체 포커스 테두리 끄기 |
| `YhLibrary.Wpf.Behaviors` | `ClickMenu` | `ClickMenu.IsEnabled`: 단추를 왼쪽 클릭해도 자기 `ContextMenu` 열기 |
| `YhLibrary.Wpf.Behaviors` | `FloatingWindow` | 떠 있는 위젯 창: 끌어 옮기기·가장자리 붙기, 위치(`X`·`Y`)와 배율(`Zoom`, Ctrl+휠) 양방향 바인딩, 처음에는 세로 모니터 오른쪽 위 |
| `YhLibrary.Wpf.Theming` | `DarkPalette` | 어두운 색 묶음 `MintBlack`·`Mono`를 실행 중에 바꿔 끼우기(`Yh.*` 키를 `DynamicResource`로). `Theming/DarkMenu.xaml`을 합치면 컨텍스트 메뉴, `Theming/DarkInputs.xaml`을 합치면 `TextBox`·`CheckBox`·`ScrollBar`도 같은 색 |
| `YhLibrary.Wpf.Input` | `Hotkey`, `HotkeyBox`, `GlobalHotkeyService` | "Ctrl+Alt+R" 파싱·표시, 키 조합 입력 상자, RegisterHotKey 전역 단축키 |
| `YhLibrary.Wpf.Interop` | `ForegroundWatcher` | 맨 앞 창이 이 프로세스의 창인지 감시(SetWinEventHook) |
| `YhLibrary.Wpf.Interop` | `Monitors`, `PixelRect` | 모니터별 작업 영역 조회, 물리 픽셀 사각형의 붙이기·가두기 계산 |
| `YhLibrary.Wpf.Imaging` | `ImageHelper` | `LoadUnlocked`: 파일을 잠그지 않고 이미지 읽기 |
