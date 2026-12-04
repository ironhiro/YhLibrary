using YhLibrary.Payments.Testing.Scenarios;

namespace YhLibrary.Payments.Tests;

/// <summary>WPF 테스트 툴의 시나리오 목록을 그대로 회귀 테스트로 돌린다. 시나리오 하나 = 테스트 케이스 하나.</summary>
[TestClass]
public sealed class ScenarioCatalogTests
{
    public static IEnumerable<object[]> Scenarios => ScenarioCatalog.All.Select(s => new object[] { s.Id });

    [TestMethod]
    [DynamicData(nameof(Scenarios))]
    public async Task Scenario_Passes(string id)
    {
        var scenario = ScenarioCatalog.All.Single(s => s.Id == id);

        var results = await ScenarioCatalog.RunAsync([scenario]);

        var result = results.Single();
        Assert.IsTrue(result.Passed, $"{result.Title}: expected {result.Expected}, actual {result.Actual}\n{result.Error}");
    }

    [TestMethod]
    public void All_IdsAreUnique()
    {
        var ids = ScenarioCatalog.All.Select(s => s.Id).ToList();

        Assert.HasCount(ids.Count, ids.Distinct());
    }
}
