using AwesomeAssertions;
using Oire.Sic.Services;
using Xunit;

namespace Oire.Sic.Tests;

public class UpdateExitTests {
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void MayExit_FollowsTheAnswer(bool answer) {
        UpdateService.MayExit(() => answer).Should().Be(answer);
    }

    [Fact]
    public void MayExit_TakesAFailureForANo() {
        UpdateService.MayExit(() => throw new InvalidOperationException("No window")).Should().BeFalse();
    }
}
