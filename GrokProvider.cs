using System;
using System.Threading;
using System.Threading.Tasks;

namespace AIQuotaMonitor;

// Simulation only: no authentication, network calls or external dependencies.
internal sealed class GrokProvider : IQuotaProvider
{
    private static readonly TimeSpan SessionLength = TimeSpan.FromHours(5);
    private static readonly TimeSpan WeekLength = TimeSpan.FromDays(7);

    public Task<QuotaSnapshot> ReadAsync(CancellationToken cancellationToken)
    {
        var now = DateTimeOffset.UtcNow;
        var sessionStart = new DateTimeOffset(now.UtcTicks - now.UtcTicks % SessionLength.Ticks, TimeSpan.Zero);
        var weekStart = now.Date.AddDays(-(((int)now.DayOfWeek + 6) % 7));
        var weekStartUtc = new DateTimeOffset(weekStart, TimeSpan.Zero);

        return Task.FromResult(new QuotaSnapshot(ProviderStatus.Sim, "Simulated Grok quota · no account connected",
            Window(now, sessionStart, SessionLength, 64), Window(now, weekStartUtc, WeekLength, 58)));
    }

    private static QuotaWindow Window(DateTimeOffset now, DateTimeOffset start, TimeSpan length, double maxUse)
    {
        var elapsed = (now - start) / length;
        return new(Math.Round(100 - maxUse * Math.Clamp(elapsed, 0, 1)), start + length);
    }
}
