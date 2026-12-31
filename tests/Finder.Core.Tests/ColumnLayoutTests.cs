using Finder.Core.Navigation;

namespace Finder.Core.Tests;

public class ColumnLayoutTests
{
    [Theory]
    [InlineData(720, new double[] { 230, 230 }, 490)]        // zvyšok dostane posledný
    [InlineData(720, new double[] { 230 }, 720)]
    [InlineData(690, new double[] { 230, 230, 230 }, 0)]     // presne vyplnené
    [InlineData(720, new double[] { 230, 230, 230, 230 }, 0)] // posúva sa
    [InlineData(720, new double[] { 230, 600 }, 0)]          // používateľ má posledný širší
    [InlineData(0, new double[] { 230 }, 0)]                 // skrytý panel
    [InlineData(720, new double[0], 0)]
    public void Last_column_fills_the_rest(double viewport, double[] widths, double expected) =>
        Assert.Equal(expected, ColumnLayout.LastColumnFill(viewport, widths));

    [Theory]
    [InlineData(1.25)]
    [InlineData(1.5)]
    [InlineData(1.75)]
    public void Rounded_columns_never_exceed_the_viewport(double scale)
    {
        for (var viewport = 500.0; viewport < 520; viewport += 0.3)
        {
            double[] widths = { 151, 133.4, 120 };
            var fill = ColumnLayout.LastColumnFill(viewport, widths, scale);
            var pixels = Math.Round(widths[0] * scale) + Math.Round(widths[1] * scale) + Math.Round(fill * scale);
            Assert.InRange(pixels, viewport * scale - 1, viewport * scale + 0.01);
        }
    }
}
