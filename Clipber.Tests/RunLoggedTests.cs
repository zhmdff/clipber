using System.Collections.Concurrent;
using Serilog;
using Serilog.Core;
using Serilog.Events;
using Xunit;

namespace Clipber.Tests;

public class RunLoggedTests
{
    private sealed class Sink : ILogEventSink
    {
        public ConcurrentQueue<LogEvent> Events { get; } = new();
        public void Emit(LogEvent logEvent) => Events.Enqueue(logEvent);
    }

    [Fact]
    public async Task Failure_is_logged_instead_of_lost()
    {
        var sink = new Sink();
        var previous = Log.Logger;
        Log.Logger = new LoggerConfiguration().WriteTo.Sink(sink).CreateLogger();
        try
        {
            await Clipber.App.RunLogged("popup.open", async () =>
            {
                await Task.Yield();
                throw new InvalidOperationException("boom");
            });
        }
        finally
        {
            Log.Logger = previous;
        }

        var error = Assert.Single(sink.Events, e => e.Exception?.Message == "boom");
        Assert.Equal(LogEventLevel.Error, error.Level);
        Assert.Contains("popup.open", error.RenderMessage());
    }
}
