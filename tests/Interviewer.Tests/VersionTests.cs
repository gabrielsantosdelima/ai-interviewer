using Interviewer.Core;
using Xunit;

namespace Interviewer.Tests;

public class VersionTests
{
    [Fact]
    public void Version_is_0_2_0() => Assert.Equal("0.2.0", VersionInfo.Current);
}
