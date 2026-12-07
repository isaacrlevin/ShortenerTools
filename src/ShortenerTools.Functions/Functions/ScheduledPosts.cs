using Cronos;
using Microsoft.Azure.Functions.Worker;
using Microsoft.Azure.Functions.Worker.Http;
using Microsoft.Extensions.Logging;
using ShortenerTools.Core.Domain;
using ShortenerTools.Core.Messages;
using System.Net;

namespace ShortenerTools.Functions.Functions;

/// <summary>
/// Lists links staged for <see cref="SchedulePost.ShortPostTimer"/> that have not posted yet, oldest first, with
/// the frozen copy for each platform and the timer's next few UTC run times.
/// </summary>
public class ScheduledPosts(ILoggerFactory loggerFactory, ShortenerSettings settings, StorageTableHelper? storage = null)
{
    // Mirrors SchedulePost.ShortPostTimer's trigger: the timer posts at most one link per run.
    private const string TimerCron = "0 0 13,16,19,23 * * 1-5";

    private readonly ILogger _logger = loggerFactory.CreateLogger<ScheduledPosts>();

    [Function("ScheduledPosts")]
    public async Task<HttpResponseData> Run(
        [HttpTrigger(AuthorizationLevel.Anonymous, "get", Route = "api/ScheduledPosts")]
        HttpRequestData req, ExecutionContext context)
    {
        try
        {
            var stgHelper = storage ?? new StorageTableHelper(settings.DataStorage);
            var host = string.IsNullOrEmpty(settings.CustomDomain) ? req.Url.Host : settings.CustomDomain;
            var queued = (await stgHelper.GetAllShortUrlEntities())
                .Where(item => !item.Posted)
                .OrderBy(item => item.Timestamp)
                .ToList();

            var result = new ScheduledPostsResponse { UpcomingRunsUtc = NextRunsUtc(DateTimeOffset.UtcNow, queued.Count).ToList() };
            foreach (var item in queued)
            {
                var shortUrl = Utility.GetShortUrl(host, item.RowKey);
                var versions = SchedulePost.LatestVersionPerPlatform(await stgHelper.GetPostVersions(item.RowKey));
                var platforms = versions.Count > 0
                    ? versions.Select(pair => new ScheduledPostPlatformText
                    {
                        Platform = pair.Key,
                        Text = pair.Value.Text.Replace(PostVersionEntity.ShortUrlToken, shortUrl)
                    }).ToList()
                    : [new ScheduledPostPlatformText { Platform = "all", Text = $"{item.Message}\n\n{shortUrl}".Trim() }];

                result.Items.Add(new ScheduledPostItem
                {
                    RowKey = item.RowKey,
                    ShortUrl = shortUrl,
                    Title = item.Title,
                    Url = item.Url,
                    CreatedAtUtc = item.Timestamp,
                    Platforms = platforms
                });
            }

            var response = req.CreateResponse(HttpStatusCode.OK);
            await response.WriteAsJsonAsync(result);
            return response;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "An unexpected error was encountered.");
            var badResponse = req.CreateResponse(HttpStatusCode.BadRequest);
            await badResponse.WriteAsJsonAsync(new { ex.Message });
            return badResponse;
        }
    }

    /// <summary>The next <paramref name="count"/> UTC times the timer runs, one per queued link.</summary>
    internal static IEnumerable<DateTimeOffset> NextRunsUtc(DateTimeOffset from, int count)
    {
        if (count <= 0) yield break;
        var expression = CronExpression.Parse(TimerCron, CronFormat.IncludeSeconds);
        var cursor = from.UtcDateTime;
        for (var i = 0; i < count; i++)
        {
            if (expression.GetNextOccurrence(cursor) is not { } occurrence) yield break;
            yield return new DateTimeOffset(occurrence, TimeSpan.Zero);
            cursor = occurrence;
        }
    }
}
