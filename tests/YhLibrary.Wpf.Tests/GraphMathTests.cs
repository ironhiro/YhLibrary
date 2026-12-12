using System.Windows;
using YhLibrary.Wpf.Controls;

namespace YhLibrary.Wpf.Tests;

[TestClass]
public sealed class GraphMathTests
{
    [TestMethod]
    [DataRow(50.0, 100.0, 0.5)]
    [DataRow(150.0, 100.0, 1.0)]
    [DataRow(-5.0, 100.0, 0.0)]
    [DataRow(5.0, 0.0, 0.0)]
    [DataRow(double.NaN, 100.0, 0.0)]
    public void Ratio_IsClamped(double value, double max, double expected) =>
        Assert.AreEqual(expected, GraphMath.Ratio(value, max));

    [TestMethod]
    public void ToPoints_AlignsNewestToRightEdge()
    {
        var p = GraphMath.ToPoints([0, 100], capacity: 5, maximum: 100, width: 40, baseline: 20, reach: -20);
        CollectionAssert.AreEqual(new[] { new Point(30, 20), new Point(40, 0) }, p);
    }

    [TestMethod]
    public void ToPoints_DropsOldestBeyondCapacity()
    {
        var p = GraphMath.ToPoints([9, 9, 0, 10], capacity: 2, maximum: 10, width: 10, baseline: 0, reach: 10);
        CollectionAssert.AreEqual(new[] { new Point(0, 0), new Point(10, 10) }, p);
    }

    [TestMethod]
    public void ToPoints_NullIsEmpty() => Assert.IsEmpty(GraphMath.ToPoints(null, 60, 100, 10, 10, -10));
}
