using NyshimuraDiag.Core.Models;
using NyshimuraDiag.Core.Services;

namespace NyshimuraDiag.App.Services;

/// <summary>
/// Holds shared state across all workbench pages so the AI Assistant and Before/After Report see everything collected.
/// </summary>
public sealed class WorkbenchState
{
    public SystemOverviewModel? CurrentOverview { get; set; }
    public List<StressTestResult> StressResults { get; } = new();
    public BenchSnapshot? BeforeSnapshot { get; set; }
    public int DriverErrorCount { get; set; }
    public List<DriverItem> ProblemDrivers { get; set; } = new();
    public int PendingUpdatesCount { get; set; }
    public int BsodCount { get; set; }
    public List<string> BsodMinidumps { get; set; } = new();
    public List<EventLogIssue> CriticalEvents { get; set; } = new();
    public List<BsodGuideEntry> MatchedBsodGuides { get; set; } = new();

    public event Action<AiActionLink>? ActionLinkRequested;
    public void RequestActionLink(AiActionLink link) => ActionLinkRequested?.Invoke(link);
}
