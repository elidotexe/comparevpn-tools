using CompareVPN.Data;
using CompareVPN.Data.Location;
using CompareVPN.Data.Networks;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Options;

namespace CompareVPN.Tools.IspChecker.AspNetCore;

/// <summary>
/// This class answers <c>/healthz</c>, which servers and monitoring tools ask to find out whether the ISP checker can
/// do its job.
///
/// In plain terms, here is what happens:
///   1. If the list of networks isn't loaded yet, it answers "Unhealthy" (status 503), so a server can hold back
///      visitors until lookups work.
///   2. If the list is older than the <c>MaxDataAge</c> setting, it notes that the daily download has probably
///      stopped.
///   3. If location is turned on but the location file isn't loaded, it notes that answers come without a location.
///   4. With anything noted it answers "Degraded" (still status 200, because lookups work), naming every problem;
///      otherwise "Healthy".
///   A self-hoster's own data source, which isn't a reloadable file, always counts as loaded and fresh.
/// </summary>
internal sealed class IspCheckerHealthCheck(
    IAsnDataSource dataSource,
    ILocationDataSource locationSource,
    IOptions<IspCheckerOptions> options,
    TimeProvider timeProvider) : IHealthCheck
{
    /// <summary>Returns how healthy the ISP checker's data is, with the list's date when it is loaded.</summary>
    public Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default) =>
        Task.FromResult(Check());

    private HealthCheckResult Check()
    {
        var data = new Dictionary<string, object>();
        var problems = new List<string>();

        if (dataSource is IReloadableAsnDataSource file)
        {
            // Step 1: Nothing loaded yet.
            if (!file.IsLoaded || file.DataUpdatedAt is not { } updatedAt)
            {
                return HealthCheckResult.Unhealthy("ISP dataset is not loaded.");
            }

            // Step 2: Loaded, but is it fresh enough?
            data["dataUpdatedAt"] = updatedAt;
            if (DescribeAge(updatedAt) is { } ageProblem)
            {
                problems.Add(ageProblem);
            }
        }

        // Step 3: Location is optional, so a missing file only degrades the answers. With location turned off
        // (NoLocationData) there is no file to check.
        if (locationSource is IReloadableDataFile { IsLoaded: false })
        {
            problems.Add("Location dataset is not loaded; lookups answer without a location.");
        }

        // Step 4: Any problem means "Degraded".
        return problems.Count > 0
            ? HealthCheckResult.Degraded(string.Join(" ", problems), data: data)
            : HealthCheckResult.Healthy("ISP dataset is loaded.", data);
    }

    /// <summary>Returns a note when the list is older than <c>MaxDataAge</c>, or <c>null</c> when it is fresh enough.</summary>
    private string? DescribeAge(DateTimeOffset updatedAt)
    {
        var age = timeProvider.GetUtcNow() - updatedAt;
        return age > options.Value.MaxDataAge ? $"ISP dataset is {age.TotalDays:0.#} days old." : null;
    }
}
