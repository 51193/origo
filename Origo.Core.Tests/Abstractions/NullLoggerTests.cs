using Origo.Core.Abstractions.Logging;
using Origo.Core.Logging;
using Xunit;

namespace Origo.Core.Tests;

public class NullLoggerTests
{
    [Fact]
    public void NullLogger_Instance_IsSingleton() => Assert.Same(NullLogger.Instance, NullLogger.Instance);

    [Fact]
    public void NullLogger_Log_AcceptsAllLevelsWithoutThrowing()
    {
        ILogger logger = NullLogger.Instance;
        var ex = Record.Exception(() =>
        {
            logger.Log(LogLevel.Debug, "tag", "debug");
            logger.Log(LogLevel.Info, "tag", "info");
            logger.Log(LogLevel.Warning, "tag", "warning");
            logger.Log(LogLevel.Error, "tag", "error");
        });
        Assert.Null(ex);
    }
}
