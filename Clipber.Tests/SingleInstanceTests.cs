using Clipber.Services;
using Xunit;

namespace Clipber.Tests;

public class SingleInstanceTests
{
    private readonly string _name = $@"Local\Clipber.Test.{Guid.NewGuid():N}";

    [Fact]
    public void Only_the_first_holder_is_first()
    {
        using var first = new SingleInstance(_name);
        using var second = new SingleInstance(_name);

        Assert.True(first.IsFirst);
        Assert.False(second.IsFirst);
    }

    [Fact]
    public void Second_launch_notifies_the_first_every_time()
    {
        using var first = new SingleInstance(_name);
        using var calls = new SemaphoreSlim(0);
        first.OnSecondLaunch(() => calls.Release());

        for (var launch = 0; launch < 2; launch++)
        {
            using var second = new SingleInstance(_name);
            second.SignalFirst();
            Assert.True(calls.Wait(TimeSpan.FromSeconds(5)), $"launch {launch} was not delivered");
        }
    }

    [Fact]
    public void Signal_sent_during_startup_is_not_lost()
    {
        using var first = new SingleInstance(_name);
        using var second = new SingleInstance(_name);
        second.SignalFirst();
        using var called = new ManualResetEventSlim();

        first.OnSecondLaunch(called.Set);

        Assert.True(called.Wait(TimeSpan.FromSeconds(5)));
    }
}
