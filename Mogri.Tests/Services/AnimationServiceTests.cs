using Mogri.Services;
using Xunit;

namespace Mogri.Tests.Services;

public class AnimationServiceTests
{
    [Fact]
    public void AnimateProgress_WhenCurrentPageIsNull_DoesNotThrowAndUpdatesToEndValue()
    {
        // Arrange
        var service = new AnimationService(
            getCurrentPage: () => null,
            beginInvokeOnMainThread: action => action());
        float? reportedValue = null;

        // Act
        var exception = Record.Exception(() =>
            service.AnimateProgress(0.1f, 0.75f, value => reportedValue = value));

        // Assert
        Assert.Null(exception);
        Assert.Equal(0.75f, reportedValue);
    }

    [Fact]
    public void AnimateProgress_WhenOnUpdateIsNull_ThrowsArgumentNullException()
    {
        // Arrange
        var service = new AnimationService(
            getCurrentPage: () => null,
            beginInvokeOnMainThread: action => action());

        // Act & Assert
        Assert.Throws<ArgumentNullException>(() => service.AnimateProgress(0f, 1f, null!));
    }
}
