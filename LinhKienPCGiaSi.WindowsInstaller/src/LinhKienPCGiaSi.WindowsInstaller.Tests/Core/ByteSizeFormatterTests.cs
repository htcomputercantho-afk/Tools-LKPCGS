using LinhKienPCGiaSi.WindowsInstaller.Core.Common;

namespace LinhKienPCGiaSi.WindowsInstaller.Tests.Core;

public class ByteSizeFormatterTests
{
    [Theory]
    [InlineData(0, "0 B")]
    [InlineData(1023, "1023 B")]
    [InlineData(1024, "1 KB")]
    [InlineData(1536, "1.5 KB")]
    [InlineData(1073741824, "1 GB")]
    [InlineData(512110190592, "476.94 GB")]
    public void Format_ReturnsExpectedText(long bytes, string expected) =>
        Assert.Equal(expected, ByteSizeFormatter.Format(bytes));

    [Fact]
    public void Format_Negative_Throws() =>
        Assert.Throws<ArgumentOutOfRangeException>(() => ByteSizeFormatter.Format(-1));
}
