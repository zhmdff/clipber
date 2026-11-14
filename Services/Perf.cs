using System.Diagnostics;
using System.Diagnostics.Metrics;
using System.IO;
using Serilog;
using Serilog.Formatting.Compact;

namespace Clipber.Services;

public static class Perf
{
    private static readonly Meter s_meter = new("Clipber");
    private static readonly Histogram<double> s_duration = s_meter.CreateHistogram<double>("clipber.op.duration", "ms");

    public static void Init()
    {
        if (Log.Logger == Serilog.Core.Logger.None || Log.Logger.GetType().Name.Contains("Silent"))
        {
            var appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
            var logDir = Path.Combine(appData, "ClipboardVault", "logs");
            Directory.CreateDirectory(logDir);
            var logPath = Path.Combine(logDir, "perf-.json");
            Log.Logger = new LoggerConfiguration()
                .MinimumLevel.Debug()
                .WriteTo.File(new CompactJsonFormatter(), logPath, rollingInterval: RollingInterval.Day, retainedFileCountLimit: 7)
                .CreateLogger();
        }

        s_meter.CreateObservableGauge("clipber.memory.working_set_mb", () => (double)Environment.WorkingSet / (1024 * 1024));
        s_meter.CreateObservableGauge("clipber.memory.gc_heap_mb", () => (double)GC.GetTotalMemory(false) / (1024 * 1024));
        s_meter.CreateObservableGauge("clipber.gc.gen2_count", () => GC.CollectionCount(2));
    }

    public static IDisposable Measure(string op)
    {
        return new PerfScope(op, Stopwatch.GetTimestamp());
    }

    private sealed class PerfScope : IDisposable
    {
        private readonly string _op;
        private readonly long _startTimestamp;
        private bool _disposed;

        public PerfScope(string op, long startTimestamp)
        {
            _op = op;
            _startTimestamp = startTimestamp;
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;

            var elapsed = Stopwatch.GetElapsedTime(_startTimestamp);
            var ms = Math.Round(elapsed.TotalMilliseconds, 2);
            s_duration.Record(ms, new KeyValuePair<string, object?>("op", _op));
            Log.Information("{Op} {Ms}ms", _op, ms);
        }
    }
}
