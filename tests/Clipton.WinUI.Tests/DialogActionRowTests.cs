using System.Reflection;

namespace Clipton.WinUI.Tests;

public sealed class DialogActionRowTests
{
    [Theory]
    [InlineData(308, 150, 2, true)]
    [InlineData(307.9, 150, 2, false)]
    [InlineData(1000, 340, 3, false)]
    [InlineData(1016, 340, 3, false)]
    [InlineData(1036, 340, 3, true)]
    [InlineData(10, 100, 1, true)]
    [InlineData(double.PositiveInfinity, 340, 2, true)]
    public void EqualCellsFitOnlyWhenEveryLocalizedLabelFits(double width, double naturalCell, int count, bool expected)
    {
        var type = typeof(MainWindow).Assembly.GetType("Clipton.WinUI.DialogActionRow", throwOnError: true)!;
        var fits = type.GetMethod("FitsHorizontally", BindingFlags.Static | BindingFlags.NonPublic)!;
        Assert.Equal(expected, (bool)fits.Invoke(null, [width, naturalCell, count])!);
    }
}
