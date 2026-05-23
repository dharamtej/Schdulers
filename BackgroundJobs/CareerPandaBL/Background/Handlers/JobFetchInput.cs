// CareerPandaBL/Background/Handlers/JobFetchInput.cs
namespace CareerPanda.BL.Background.Handlers;

public class JobFetchInput
{
    /// <summary>How many hours back to fetch jobs. Default 25 (slight overlap between daily runs).</summary>
    public int HoursBack { get; set; } = 25;

    /// <summary>Maximum API pages to fetch per run. Default 50 (~500 jobs).</summary>
    public int MaxPages { get; set; } = 50;

    /// <summary>
    /// Number of API pages fetched simultaneously per run.
    /// Higher = faster but risks hitting API rate limits. Recommended: 3-5.
    /// </summary>
    public int ParallelPages { get; set; } = 3;

    /// <summary>Optional keyword filter sent to the API.</summary>
    public string? SearchQuery { get; set; }

    /// <summary>Location filter. Default "United States".</summary>
    public string? Location { get; set; } = "United States";
}
