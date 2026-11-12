using YhLibrary.Payments.Testing.FakePg;
using YhLibrary.Payments.Testing.FakeVan;

namespace YhLibrary.Payments.TestTool.Services;

/// <summary>
/// 테스트 툴이 아는 결제사 목록. 실제 결제사 패키지(YhLibrary.Payments.Kicc 등)를 만들면 여기에 한 줄 추가하면 된다.
/// </summary>
public static class ProviderCatalog
{
    public static IReadOnlyList<IPaymentProvider> Create(TimeSpan responseTimeout) =>
    [
        new FakeVanProvider(responseTimeout),
        new FakePgProvider(),
    ];
}
