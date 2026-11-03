# YhLibrary 매뉴얼

모듈별 사용 가이드. 솔루션 전체 개요는 [../README.md](../README.md) 참고.

---

## 목차



1. [`YhLibrary.Shared`](#yhlibraryshared)
2. [`YhLibrary.Framing`](#yhlibraryframing)
3. [`YhLibrary.Serialization`](#yhlibraryserialization)
4. [`YhLibrary.Http`](#yhlibraryhttp)
5. [`YhLibrary.Grpc`](#yhlibrarygrpc)
6. [`YhLibrary.Sockets`](#yhlibrarysockets)
7. [`YhLibrary.Serial`](#yhlibraryserial)
8. [`YhLibrary.Mdb`](#yhlibrarymdb)
9. [`YhLibrary.Native`](#yhlibrarynative)
10. [사이드 프로젝트 통합 패턴 (DI / `IHttpClientFactory`)](#사이드-프로젝트-통합-패턴-di--ihttpclientfactory)

---

## `YhLibrary.Shared`

모듈 간에 진짜로 공유되는 작은 상수 모음. 별도 코드 로직 없음 — 같은 문자열/숫자가 두 군데 이상에 등장할 때만 여기로.

### `AuthScheme`

```csharp
public static class AuthScheme
{
    public const string AuthorizationHeader = "Authorization"; // HTTP 헤더 / gRPC metadata key
    public const string Bearer = "Bearer";                     // RFC 6750 scheme
}
```

`Http.ApiClient.SetBearerToken` 와 `Grpc.GrpcChannelFactory.SetBearerToken` 가 모두 이걸 사용해서 헤더 이름·스킴 이름이 두 모듈에서 일치.

### `RetryDefaults`

```csharp
public static class RetryDefaults
{
    public const int MaxAttempts = 3;
    public const double BackoffMultiplier = 2.0;
    public static readonly TimeSpan InitialBackoff = TimeSpan.FromMilliseconds(200);
    public static readonly TimeSpan MaxBackoff = TimeSpan.FromSeconds(5);
}
```

`Http.RetryOptions` 의 기본값과 `Grpc.GrpcRetryPolicy.CreateDefaultServiceConfig` 의 기본 인자가 모두 이걸 가리킴. 한 번 바꾸면 두 모듈의 디폴트가 함께 움직임.

### 추가 정책

`Shared` 는 의도적으로 작게 유지. 들어가는 기준:

- **같은 상수가 두 모듈 이상에 하드코딩됨** → 옮길 후보
- 한 모듈에서만 쓰는 상수 → 그 모듈에 둠
- 로직(메서드, 클래스, 인터페이스) → 의존 그래프가 부풀어서 반대. 진짜 공유 인터페이스가 필요하면 그 자리를 차지하는 별도 모듈 (`Serialization` 의 `ISerializer` 처럼) 을 만듦.

---

## `YhLibrary.Framing`

스트림 기반 바이트 트랜스포트(TCP, RS-232)는 메시지 경계가 없습니다. `IFrameCodec`이 경계 찾기 전략을 정의하고, `FramedStreamClient`가 어떤 `Stream`에든 codec을 적용합니다.

### `IFrameCodec`

```csharp
public interface IFrameCodec
{
    byte[] Encode(ReadOnlySpan<byte> payload);
    FrameReadResult TryDecode(ReadOnlySpan<byte> buffer);
}
```

`FrameReadResult`는 `Incomplete`(바이트 더 필요) 또는 `Complete(payload, bytesConsumed)`.

### Codecs

| Codec | 사용 시점 |
|---|---|
| `DelimiterFrameCodec(byte)` 또는 `(byte[])` | 텍스트/줄 기반 프로토콜 (`\n`, `\r\n`, `ETX`). delimiter는 payload에서 제거됨. |
| `LengthPrefixedFrameCodec(prefixLength: 1 \| 2 \| 4, bigEndian: true \| false)` | 대부분의 바이너리 프로토콜. 기본: 2-byte big-endian. |
| `FixedSizeFrameCodec(size: N)` | 고정 크기 프레임 (예: 8바이트 상태 패킷). |

### `FramedStreamClient`

```csharp
var stream = /* 어떤 Stream이든 — SerialPort.BaseStream, TcpClient.GetStream(), MemoryStream, SslStream, ... */;
var client = new FramedStreamClient(stream, new LengthPrefixedFrameCodec());

await client.SendFrameAsync(payload);                // 인코드 후 전송
byte[] received = await client.ReceiveFrameAsync(); // codec이 Complete 반환할 때까지 버퍼링
```

스트림 EOF 시 `EndOfStreamException`, 내부 버퍼(기본 4096바이트)가 완전한 프레임 디코드 전 소진되면 `InvalidOperationException`.

---

## `YhLibrary.Serialization`

두 인터페이스 — 텍스트는 `ISerializer`, 바이트는 `IBinarySerializer`.

### `ISerializer`

```csharp
public interface ISerializer
{
    string ContentType { get; }                  // 예: "application/json"
    string Serialize<T>(T value);
    T? Deserialize<T>(string data);
}
```

구현체:

| 클래스 | ContentType | 기본 옵션 |
|---|---|---|
| `JsonSerializer` | `application/json` | camelCase, case-insensitive 역직렬화, null 프로퍼티 생략, enum→camelCase 문자열 |
| `XmlSerializer` | `application/xml` | 컴팩트, xsi/xsd 네임스페이스 제거, XML 선언 포함 |
| `YamlSerializer` | `application/yaml` | camelCase, null 생략, 매칭 안 되는 프로퍼티 무시 |

세 가지 모두 **3-mode 생성자 패턴** 사용:

```csharp
// 1. 기본값
var s1 = new JsonSerializer();

// 2. 옵션 통째로 커스텀
var custom = new JsonSerializerOptions { /* ... */ };
var s2 = new JsonSerializer(custom);

// 3. 기본값 + 일부만 변경 (CreateDefaultOptions는 mutable 복사본 반환)
var opts = JsonSerializer.CreateDefaultOptions();
opts.WriteIndented = true;
var s3 = new JsonSerializer(opts);
```

### `IBinarySerializer`

```csharp
public interface IBinarySerializer
{
    string ContentType { get; }
    byte[] Serialize<T>(T value);
    T? Deserialize<T>(byte[] data);
}
```

구현체:

| 클래스 | ContentType | 타입 요구사항 |
|---|---|---|
| `ProtobufSerializer` | `application/x-protobuf` | 타입에 `[ProtoContract]`, `[ProtoMember(N)]` 필요 (protobuf-net) |
| `MessagePackSerializer` | `application/x-msgpack` | 기본은 `ContractlessStandardResolver` — 속성 없는 POCO도 동작. 속성 기반은 `MessagePackSerializerOptions.Standard` 전달. |

### 라운드트립 예시

```csharp
public record Person(string Name, int Age);

var s = new YamlSerializer();
var yaml = s.Serialize(new Person("Alice", 30));
var person = s.Deserialize<Person>(yaml);
```

---

## `YhLibrary.Http`

`ApiClient`는 `HttpClient`를 감싸면서 주입된 직렬화기로 content-type negotiation 수행.

### 생성

```csharp
var http = new HttpClient { BaseAddress = new Uri("https://api.example.com") };

// 텍스트 직렬화기 (JSON, XML, YAML)
var jsonClient = new ApiClient(http, new JsonSerializer());

// 바이너리 직렬화기 (Protobuf, MessagePack) — static factory 로 생성
var protoClient = ApiClient.ForBinary(http, new ProtobufSerializer());
```

`Accept`/`Content-Type` 헤더는 `serializer.ContentType`에서 자동 설정. 바이너리 직렬화기를 쓰면 응답 본문도 `byte[]`에서 직접 역직렬화 (string 우회 없음).

### 표준 메서드 (typed API)

```csharp
// GET
var user = await client.GetAsync<User>("/users/42");

// POST (body + 응답)
var created = await client.PostAsync<NewUser, User>("/users", newUser);

// POST (응답 본문 무시)
await client.PostAsync("/events", eventPayload);

// PUT
await client.PutAsync<User, User>("/users/42", updated);

// DELETE
await client.DeleteAsync("/users/42");
```

모든 메서드가 `CancellationToken`을 받습니다. non-success 상태는 `HttpRequestException` throw — 정책은 내부 `SendCoreAsync` 로 통합되어 있어 typed API 전체에 동일하게 적용됩니다.

### Raw 전송 — `SendRawAsync`

```csharp
public Task<HttpResponseMessage> SendRawAsync(
    HttpRequestMessage request,
    CancellationToken cancellationToken = default);
```

`HttpClient.SendAsync` 를 직접 호출하고 **`EnsureSuccessStatusCode` 를 부르지 않습니다** — 4xx/5xx 응답도 그대로 반환되어 호출자가 status / headers / body 를 직접 검사합니다. 반환된 `HttpResponseMessage` 의 dispose 책임은 호출자에 있습니다.

인증 설정(`SetBearerToken` / `SetApiKey` / `ClearAuthorization`)은 typed API 와 동일하게 그대로 적용됩니다.

```csharp
using var req = new HttpRequestMessage(HttpMethod.Patch, "/users/42")
{
    Content = new StringContent("{\"name\":\"Alice\"}", Encoding.UTF8, "application/merge-patch+json"),
};
req.Headers.Add("X-Trace-Id", "abc-123");

using var resp = await client.SendRawAsync(req, ct);
// 4xx/5xx 도 throw 안 함 — 직접 분기
if ((int)resp.StatusCode >= 400)
{
    var body = await resp.Content.ReadAsStringAsync(ct);
    // ...
}
```

### 언제 무엇을 쓰나

| 시나리오 | 사용 |
|---|---|
| JSON-in / JSON-out, 에러는 예외로 | typed API (`GetAsync<T>`, `PostAsync<TReq, TResp>`, ...) |
| 임의 verb (`PATCH`, `HEAD`, `OPTIONS`) | `SendRawAsync` |
| 임의 `Content-Type` (form-urlencoded, merge-patch, raw text 등) | `SendRawAsync` |
| 커스텀 요청 헤더가 핵심 | `SendRawAsync` |
| 비-2xx 응답 본문 / 헤더 검사 | `SendRawAsync` |
| Postman-like 디버깅 / 탐색 호출 | `SendRawAsync` |

### 인증

```csharp
client.SetBearerToken("eyJhbGc...");
client.SetApiKey("X-Api-Key", "secret-key");
client.ClearAuthorization();
```

주의: `HttpClient.DefaultRequestHeaders`를 mutate하므로, auth가 다른 `ApiClient` 인스턴스끼리 `HttpClient`를 공유하지 마세요.

### 멀티파트 업로드

```csharp
var form = new MultipartFormBuilder()
    .AddText("description", "프로필 사진")
    .AddFile("avatar", "me.jpg", File.ReadAllBytes("me.jpg"), "image/jpeg")
    .AddFile("data", "blob.bin", largeStream, "application/octet-stream");

await client.PostMultipartAsync("/upload", form);

// 또는 응답 타입 지정
var result = await client.PostMultipartAsync<UploadResult>("/upload", form);
```

### 바이너리 본문 (파일 업로드, 스트리밍)

```csharp
// raw 바이트 + 명시적 Content-Type
await client.PostBytesAsync("/upload", fileBytes, "image/png");

// raw 바이트 수신
byte[] image = await client.GetBytesAsync("/files/logo.png");

// 대용량 파일 스트리밍 (HttpCompletionOption.ResponseHeadersRead 사용)
using var stream = await client.GetStreamAsync("/files/big.zip");
await stream.CopyToAsync(localFile);
```

### 재시도 정책 (`RetryHandler`)

```csharp
var retry = new RetryHandler(
    new RetryOptions
    {
        MaxAttempts = 5,
        BaseDelay = TimeSpan.FromMilliseconds(200),
        RetryNonIdempotent = false, // POST/PATCH은 기본 스킵
    },
    new HttpClientHandler());

var http = new HttpClient(retry) { BaseAddress = new Uri("...") };
var client = new ApiClient(http, new JsonSerializer());
```

`408`, `429`, `500`, `502`, `503`, `504`, 그리고 `HttpRequestException`(네트워크 에러)에서 재시도. 지수 백오프: `BaseDelay * 2^(attempt - 1)`. 기본은 idempotent 메서드만; POST/PATCH도 재시도하려면 `RetryNonIdempotent = true`.

---

## `YhLibrary.Grpc`

`Grpc.Net.Client` 위의 얇은 팩토리. 채널 생성 + deadline + 인증 metadata + (선택) 재시도 `ServiceConfig` 만 다루고, 직렬화·서비스 stub 은 사용자가 자기 `.proto` 에서 codegen 해서 가져옵니다. `Http` 모듈과는 의존 관계가 없습니다 — gRPC 는 status code 의미가 다르고 (`Unavailable`, `DeadlineExceeded` 등) HTTP/2 위에서 자체 retry semantics 가 있어서 분리.

### 의존성 (consumer 프로젝트)

`.proto` 를 codegen 하려면 보통 `Grpc.AspNetCore`(서버) 또는 `Grpc.Net.ClientFactory` + `Grpc.Tools` + `Google.Protobuf` 를 같이 추가:

```xml
<ItemGroup>
  <PackageReference Include="Grpc.AspNetCore" Version="2.70.0" />  <!-- 서버 + Tools + Google.Protobuf 메타패키지 -->
</ItemGroup>
<ItemGroup>
  <Protobuf Include="Protos\my_service.proto" GrpcServices="Both" />
</ItemGroup>
```

### `GrpcChannelFactory`

3-mode 생성자:

```csharp
// 1. 기본값 — 30초 deadline, 4MiB 수신 한도, 압축 off
var factory = new GrpcChannelFactory();

// 2. 옵션 통째로 커스텀
var factory = new GrpcChannelFactory(new GrpcChannelOptions
{
    DefaultDeadline = TimeSpan.FromSeconds(60),
    MaxReceiveMessageSize = 16 * 1024 * 1024,
    UseCompression = true,
});

// 3. 기본값 + 일부 변경
var opts = GrpcChannelFactory.CreateDefaultOptions() with { UseCompression = true };
var factory = new GrpcChannelFactory(opts);
```

### 채널 + 호출

```csharp
using var channel = factory.CreateChannel("https://api.example.com:5001");
var client = new Greeter.GreeterClient(channel);

// CallOptions 에 deadline + cancellation + 인증 헤더 자동 주입
var reply = await client.SayHelloAsync(
    new HelloRequest { Name = "Alice" },
    factory.CreateCallOptions(cancellationToken));
```

### 인증 (`Http` 와 동일한 API 모양)

```csharp
factory.SetBearerToken("eyJhbGc...");        // Authorization: Bearer ...
factory.SetApiKey("X-Api-Key", "secret-key"); // 임의 metadata header
factory.ClearAuthorization();
```

내부적으로 `Metadata` 컬렉션에 저장해서 매 호출 `CreateCallOptions()` 에서 `CallOptions.Headers` 로 주입. `HttpClient.DefaultRequestHeaders` 와 달리 채널 자체는 mutate 하지 않으므로 채널을 여러 인스턴스가 공유해도 안전.

### 재시도 정책 (gRPC service config)

```csharp
var factory = new GrpcChannelFactory(new GrpcChannelOptions
{
    ServiceConfig = GrpcRetryPolicy.CreateDefaultServiceConfig(
        maxAttempts: 5,
        initialBackoff: TimeSpan.FromMilliseconds(200),
        maxBackoff: TimeSpan.FromSeconds(5)),
});
```

기본 retryable status codes: `Unavailable`, `DeadlineExceeded`, `ResourceExhausted`. `RetryHandler`(HTTP) 와 다르게, gRPC 는 채널 레벨 service config 으로 재시도하므로 `DelegatingHandler` 가 필요 없음.

### Streaming

채널 팩토리는 streaming 도 그대로 지원 (gRPC client stub 자체가 처리):

```csharp
using var call = client.SayHellos(request, factory.CreateCallOptions(ct));
await foreach (var reply in call.ResponseStream.ReadAllAsync(ct))
{
    // ...
}
```

---

## `YhLibrary.Sockets`

### `TcpFramedClient`

```csharp
var codec = new LengthPrefixedFrameCodec(prefixLength: 4);

using var client = new TcpFramedClient(codec);
await client.ConnectAsync("api.example.com", 9000);
await client.SendFrameAsync(payload);
var response = await client.ReceiveFrameAsync();
```

### `TcpFramedServer`

```csharp
using var server = new TcpFramedServer(new IPEndPoint(IPAddress.Any, 9000), codec);
server.Start();

while (!stoppingToken.IsCancellationRequested)
{
    var conn = await server.AcceptAsync(stoppingToken);
    _ = Task.Run(async () =>
    {
        using (conn)
        {
            while (true)
            {
                var frame = await conn.ReceiveFrameAsync();
                await conn.SendFrameAsync(/* response */);
            }
        }
    });
}
```

로컬 테스트에는 `IPAddress.Loopback` + 포트 `0`(ephemeral) 사용 — `server.LocalEndPoint.Port`로 실제 바인딩된 포트 확인.

### `UdpDatagramClient`

UDP는 메시지 기반이라 프레이밍 불필요.

```csharp
using var udp = new UdpDatagramClient(localPort: 5000);

await udp.SendAsync(payload, new IPEndPoint(IPAddress.Parse("192.168.1.10"), 5001));

var result = await udp.ReceiveAsync();
// result.Buffer, result.RemoteEndPoint
```

### TLS

`SslStream`은 어떤 `Stream`이든 받으니, 감싸서 프레임:

```csharp
var tcp = new TcpClient();
await tcp.ConnectAsync("example.com", 443);
var ssl = new SslStream(tcp.GetStream());
await ssl.AuthenticateAsClientAsync("example.com");
var framed = new FramedStreamClient(ssl, codec);
```

---

## `YhLibrary.Serial`

`SerialPortClient`는 `System.IO.Ports.SerialPort`의 얇은 래퍼로 `FramedStreamClient`용 `Stream`을 노출.

```csharp
var settings = new SerialPortSettings
{
    PortName = "COM3",
    BaudRate = 9600,
    Parity = Parity.None,
    DataBits = 8,
    StopBits = StopBits.One,
    Handshake = Handshake.None,
    ReadTimeout = TimeSpan.FromSeconds(1),
    WriteTimeout = TimeSpan.FromSeconds(1),
};

using var port = new SerialPortClient(settings);
port.Open();

var framed = new FramedStreamClient(port.Stream, new DelimiterFrameCodec((byte)'\n'));
await framed.SendFrameAsync(Encoding.UTF8.GetBytes("AT+VERSION"));
var reply = await framed.ReceiveFrameAsync();
```

사용 가능한 포트 목록은 BCL의 `SerialPort.GetPortNames()`로.

---

## `YhLibrary.Mdb`

Multi-Drop Bus 프로토콜 primitives — 자판기 주변기기(코인 체인저, 지폐 검증기, 캐시리스 리더)용. RS-232 ↔ MDB 하드웨어 컨버터가 버스 측의 9-bit 주소 처리를 가져가고, 호스트 측에는 일반 바이트만 들어온다고 가정.

### 프레임 primitives

```csharp
var frame = new MdbFrame(MdbPeripheralAddress.BillValidator, new byte[] { 0x05, 0x01 });
byte[] wire = frame.ToBytes();   // [0x30, 0x05, 0x01, 0x36] — address + data + checksum
byte cks = frame.Checksum;       // 0x36 (address + data 합 mod 256)

var parsed = MdbFrame.FromBytes(wire);  // 체크섬 미스매치 시 MdbChecksumException
```

`MdbPeripheralAddress` enum: `CoinChanger=0x08`, `Cashless1=0x10`, `CommunicationsGateway=0x18`, `Display=0x20`, `EnergyManagement=0x40`, `BillValidator=0x30`, `Cashless2=0x60`, `UsdcValidator=0x70`.

### `IMdbTransport` + `ConverterMdbTransport`

```csharp
using var port = new SerialPortClient(new SerialPortSettings { PortName = "COM3", BaudRate = 9600 });
port.Open();

// codec은 사용 중인 컨버터의 호스트 측 framing에 맞춰야 함.
// 일반적으로 1-byte length-prefix 또는 CR-delimited.
var framed = new FramedStreamClient(port.Stream, new LengthPrefixedFrameCodec(prefixLength: 1));
var mdb = new ConverterMdbTransport(framed);

// 지폐 검증기에 RESET (address byte만, data 없음)
await mdb.SendAsync(new MdbFrame(MdbPeripheralAddress.BillValidator, ReadOnlyMemory<byte>.Empty));

// 다음 프레임 수신; 체크섬 자동 검증
try
{
    var response = await mdb.ReceiveAsync();
    Console.WriteLine($"addr=0x{response.Address:X2}, data=[{string.Join(' ', response.Data.ToArray())}]");
}
catch (MdbChecksumException ex)
{
    Console.WriteLine($"체크섬 오류: 받음 0x{ex.Received:X2}, 예상 0x{ex.Expected:X2}");
}
```

컨버터가 MDB가 아닌 호스트 측 프로토콜(텍스트 명령 framing, JSON 등)을 쓴다면 `ConverterMdbTransport` 대신 자체 `IMdbTransport`를 구현하세요 — `ConverterMdbTransport`는 raw MDB 바이트가 그대로 통과한다고 가정합니다.

---

## `YhLibrary.Native`

네이티브 DLL 호출용 P/Invoke 편의 기능.

### 동적 로딩: `NativeDll`

```csharp
[UnmanagedFunctionPointer(CallingConvention.StdCall)]
delegate uint GetCurrentProcessIdDelegate();

using var lib = new NativeDll("kernel32.dll");
var getPid = lib.GetFunction<GetCurrentProcessIdDelegate>("GetCurrentProcessId");
uint pid = getPid();

// 또는 옵션 체크
if (lib.TryGetFunction<GetCurrentProcessIdDelegate>("Bogus", out var fn))
{
    fn();
}
```

### 타입 바인딩: `NativeDllBinding`

여러 export가 있는 SDK는 서브클래스로 만들고 `[CallerMemberName]`이 property 이름을 export로 매핑하게:

```csharp
public sealed class VendorSdk : NativeDllBinding
{
    public VendorSdk() : base("vendor.dll") { }

    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    public delegate int InitDelegate(IntPtr context);

    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    public delegate int ReadDataDelegate(IntPtr name, IntPtr buffer, int bufferSize);

    public InitDelegate Vendor_Init => GetCached<InitDelegate>();
    public ReadDataDelegate Vendor_ReadData => GetCached<ReadDataDelegate>();
}

using var sdk = new VendorSdk();
Win32Helper.ThrowIfFailed(sdk.Vendor_Init(IntPtr.Zero), "Vendor_Init");
```

property 이름(`Vendor_Init`)이 export 이름으로 사용됨. 이름이 다를 경우 `GetCached<T>("real_export")`로 명시 전달.

### 마샬링: `Utf8StringPin`, `NativeBuffer`

```csharp
// UTF-8 + null terminator, using 스코프 동안 GCHandle pinned
using var name = new Utf8StringPin("hello");

// 안전을 위한 finalizer 포함된 unmanaged 버퍼 (Marshal.AllocHGlobal)
using var output = new NativeBuffer(256);
output.AsSpan().Fill(0);  // 또는 output.CopyFrom(someSpan);

var ret = sdk.Vendor_ReadData(name.Ptr, output.Ptr, output.Size);
Win32Helper.ThrowIfFailed(ret, "Vendor_ReadData");

byte[] response = output.ToArray();
```

### 에러 처리: `Win32Helper`, `Hresult`

```csharp
// Win32 리턴 코드 스타일 (0=성공, non-zero=에러)
Win32Helper.ThrowIfFailed(returnCode, "MyApi");

// P/Invoke 실패 후 Win32 LastError
Win32Helper.CheckBool(success, "RegisterClassEx");

// HRESULT (음수=실패) — Marshal.ThrowExceptionForHR로 위임
// → COM-typed 예외 (UnauthorizedAccessException, FileNotFoundException 등)
Hresult.ThrowIfFailed(hr);

// 수동 체크
if (Hresult.Failed(hr)) { /* ... */ }
```

`NativeException`은 `Win32Helper`가 던지는 커스텀 예외로 `ErrorCode`, `LibraryName`, `FunctionName` 프로퍼티를 가지며 메시지를 `"<message> [lib!func] (error 0x<hex>)"` 형식으로 포맷.

---

## 사이드 프로젝트 통합 패턴 (DI / `IHttpClientFactory`)

`samples/YhLibrary.WpfDemo` 는 일부러 DI 없이 click 핸들러 안에서 `new ApiClient(...)` 를 호출합니다 — "한 파일만 열면 라이브러리 사용법이 다 보이도록" 의 데모용 결정. 실제 사이드 프로젝트(WPF / ASP.NET / Worker / Console)에서 라이브러리를 쓸 때는 아래 권장 패턴을 따르세요.

### 권장 NuGet (consumer 프로젝트)

| 패키지 | 용도 |
|---|---|
| `Microsoft.Extensions.Hosting` | Generic Host (DI 컨테이너 + 설정 + 라이프사이클) |
| `Microsoft.Extensions.Http` | `IHttpClientFactory` + `AddHttpClient<TClient>()` |

### 핵심: `ApiClient` 를 typed client 로 등록

```csharp
using Microsoft.Extensions.DependencyInjection;
using YhLibrary.Http;
using YhLibrary.Serialization;

services.AddSingleton<ISerializer, JsonSerializer>();   // 또는 XmlSerializer / YamlSerializer

services.AddHttpClient<ApiClient>(client =>
{
    client.BaseAddress = new Uri("https://api.example.com");
    client.Timeout = TimeSpan.FromSeconds(30);
});
```

`AddHttpClient<ApiClient>` 는 `ApiClient` 의 첫 번째 `HttpClient` 인자에 factory 가 만든 핸들러 파이프라인을 주입하고, 나머지 생성자 인자(`ISerializer`)는 DI 컨테이너에서 해소합니다. `HttpClient` 의 라이프사이클(소켓 재사용, DNS 갱신)은 factory 가 관리하므로 직접 `new HttpClient()` 하지 않습니다.

### 재시도 추가

`RetryHandler` 는 `DelegatingHandler` 라서 핸들러 파이프라인에 끼우면 됩니다.

```csharp
using YhLibrary.Http;

services.AddSingleton(new RetryOptions
{
    MaxAttempts = 5,
    BaseDelay = TimeSpan.FromMilliseconds(200),
    RetryNonIdempotent = false,
});
services.AddTransient<RetryHandler>();

services.AddHttpClient<ApiClient>(client => client.BaseAddress = new Uri("https://api.example.com"))
        .AddHttpMessageHandler<RetryHandler>();
```

`AddHttpMessageHandler<T>` 는 `RetryHandler(RetryOptions)` 단일-인자 생성자를 사용합니다. inner handler 는 factory 가 자동 연결.

### 바이너리 직렬화기를 쓸 때

```csharp
services.AddSingleton<IBinarySerializer, ProtobufSerializer>();   // 또는 MessagePackSerializer

services
    .AddHttpClient<ApiClient>(c => c.BaseAddress = new Uri("..."))
    .AddTypedClient((http, sp) => ApiClient.ForBinary(http, sp.GetRequiredService<IBinarySerializer>()));
```

`ApiClient` 의 public 생성자는 `(HttpClient, ISerializer)` 단 하나입니다 — typed factory 의 ambiguous 충돌을 막기 위함. 바이너리 경로는 `ApiClient.ForBinary(...)` static factory + `AddTypedClient` 람다로 명시적으로 구성.

### WPF 통합 — Generic Host + ViewModel 주입

`App.xaml.cs`:

```csharp
public partial class App : Application
{
    public IHost AppHost { get; private set; } = default!;

    protected override async void OnStartup(StartupEventArgs e)
    {
        AppHost = Host.CreateDefaultBuilder()
            .ConfigureServices(services =>
            {
                services.AddSingleton<ISerializer, JsonSerializer>();
                services.AddHttpClient<ApiClient>(c => c.BaseAddress = new Uri("https://api.example.com"));

                services.AddTransient<MainViewModel>();
                services.AddTransient<MainWindow>();
            })
            .Build();

        await AppHost.StartAsync();
        AppHost.Services.GetRequiredService<MainWindow>().Show();
        base.OnStartup(e);
    }

    protected override async void OnExit(ExitEventArgs e)
    {
        await AppHost.StopAsync();
        AppHost.Dispose();
        base.OnExit(e);
    }
}
```

ViewModel 은 `ApiClient` 를 생성자 주입:

```csharp
public sealed class MainViewModel
{
    private readonly ApiClient _api;
    public MainViewModel(ApiClient api) => _api = api;

    public async Task LoadUserAsync(int id, CancellationToken ct)
    {
        var user = await _api.GetAsync<User>($"/users/{id}", ct);
        // ...
    }
}
```

`MainWindow.xaml.cs`:

```csharp
public partial class MainWindow : Window
{
    public MainWindow(MainViewModel vm)
    {
        InitializeComponent();
        DataContext = vm;
    }
}
```

XAML 에서 `App.xaml` 의 `StartupUri` 는 제거합니다 — `AppHost` 가 윈도우를 활성화.

`ICommand` / `INotifyPropertyChanged` / async 명령 패턴은 라이브러리 범위 밖이므로 `CommunityToolkit.Mvvm` 같은 별도 MVVM 프레임워크를 권장.

### ASP.NET Core / Worker 변형

위와 동일한 `services.AddHttpClient<ApiClient>(...)` + `AddHttpMessageHandler<RetryHandler>()` 등록을 그대로 사용. 컨트롤러/`BackgroundService` 가 `ApiClient` 를 생성자 주입받습니다.

```csharp
public sealed class SyncWorker(ApiClient api) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            var batch = await api.GetAsync<Batch>("/jobs/next", ct);
            // ...
        }
    }
}
```

### 권장 vs `WpfDemo` 비교

| | `WpfDemo` (read-one-file) | 권장 (사이드 프로젝트) |
|---|---|---|
| `HttpClient` 생성 | `private static readonly HttpClient SharedHttpClient = new();` | `IHttpClientFactory` (`AddHttpClient<ApiClient>`) |
| `ApiClient` 생성 | 클릭 핸들러마다 `new ApiClient(...)` | DI 가 typed client 로 1회 활성화 |
| 직렬화기 선택 | `new JsonSerializer()` 직접 | `services.AddSingleton<ISerializer, ...>` |
| 재시도 | 미사용 | `AddHttpMessageHandler<RetryHandler>` |
| 테스트성 | 탭 테스트 X (라이브러리만 테스트) | ViewModel 단위 테스트에 `ApiClient` mock 가능 |

---

## 솔루션 전체 명령어

```bash
# 7개 src + 6개 tests + 1개 sample 전체 빌드
dotnet build YhLibrary.slnx

# 304개 단위 테스트 실행
dotnet test YhLibrary.slnx

# 단일 프로젝트 테스트
dotnet test tests/YhLibrary.Http.Tests/YhLibrary.Http.Tests.csproj

# WPF 데모 실행 (Windows 전용)
dotnet run --project samples/YhLibrary.WpfDemo
```

---

## 개발 도구 — Claude Code 서브에이전트

저장소에는 테스트 작업을 자동화하는 두 개의 프로젝트 전용 서브에이전트가 `.claude/agents/`에 정의되어 있습니다:

- **`test-author`** — 모듈/타입을 지정하면 미커버 분기·경계·예외 경로에 대한 테스트를 작성 → `dotnet test`로 실행 → 4섹션 리포트(추가된 테스트 / 실행 결과 / 커버리지 갭 / 제안)를 반환. 모듈별로 호출하면 됨.
- **`test-reviewer`** — 테스트 실패나 `test-author`가 발견한 갭을 입력으로 받아, 4가지(Bug / API smell / Test brittleness / Dead code)로 분류한 뒤 `src/`를 수정하고 영향받은 테스트를 재실행. 비자명 수정은 사용자 승인 필요. **테스트를 약화/`[Ignore]`로 빌드 통과시키는 행위 금지**.

호출 예:

```
Use the test-author agent to write tests for YhLibrary.Mdb's frame parser
Use the test-reviewer agent to act on test-author's "Coverage gaps" for YhLibrary.Native
```

권한 설정·하드 룰·페어 워크플로 등 상세는 **[AGENTS.md](AGENTS.md)** 참고.

> 새 에이전트 파일을 추가/수정하면 Claude Code 세션을 재시작해야 등록됩니다.
