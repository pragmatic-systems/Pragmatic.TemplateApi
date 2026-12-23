using System;
using System.Collections.Generic;
using System.Text;

namespace Pragmatic.TemplateApi.Core.Options;

public class HangfireOptions
{
    public const string SectionName = "Hangfire";

    public int MaxAttempts { get; set; } = 3;

    public int[]? DelaySeconds { get; set; }

    public int[] DelaySecondsMapped { get => DelaySeconds != null ? DelaySeconds : new[] { 5, 10, 45 }; }

    public int WorkerCount { get; set; } = 5;

    public int SchedulePollingIntervalSeconds { get; set; } = 15;
}
