using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using ShortenerTools.Core.Domain;
using ShortenerTools.Core.Messages;
using ShortenerTools.Functions.Functions;
using System.Net;
using System.Text.Json;

namespace ShortenerTools.Tests;

[TestClass]
public class ScheduledPostsTests
{
    private static readonly ShortenerSettings Settings = new() { CustomDomain = "https://short.example" };

    [TestMethod]
    public async Task OnlyUnpostedLinksAreReturnedOldestFirstWithTokenReplaced()
    {
        var older = new ShortUrlEntity("https://destination.example/a", "older", "Older", "", true)
            { Timestamp = DateTimeOffset.UtcNow.AddHours(-2) };
        var newer = new ShortUrlEntity("https://destination.example/b", "newer", "Newer", "", true)
            { Timestamp = DateTimeOffset.UtcNow.AddHours(-1) };
        var alreadyPosted = new ShortUrlEntity("https://destination.example/c", "posted", "Posted", "", false)
            { Timestamp = DateTimeOffset.UtcNow };
        var storage = new Mock<StorageTableHelper>();
        storage.Setup(x => x.GetAllShortUrlEntities()).ReturnsAsync([newer, alreadyPosted, older]);
        storage.Setup(x => x.GetPostVersions("older", null)).ReturnsAsync([
            new PostVersionEntity("older", "bluesky", $"Hello {PostVersionEntity.ShortUrlToken}") { Timestamp = DateTimeOffset.UtcNow }
        ]);
        storage.Setup(x => x.GetPostVersions("newer", null)).ReturnsAsync(new List<PostVersionEntity>());

        var function = new ScheduledPosts(NullLoggerFactory.Instance, Settings, storage.Object);
        using var request = new FunctionRequest(url: "https://short.example/api/ScheduledPosts");

        var response = await function.Run(request.Request, null!);

        Assert.AreEqual(HttpStatusCode.OK, response.StatusCode);
        var body = JsonSerializer.Deserialize<ScheduledPostsResponse>(await request.ReadBody(),
            new JsonSerializerOptions { PropertyNameCaseInsensitive = true })!;
        Assert.AreEqual(2, body.Items.Count);
        Assert.AreEqual("older", body.Items[0].RowKey, "The oldest queued link posts next.");
        Assert.AreEqual("newer", body.Items[1].RowKey);
        Assert.AreEqual("Hello https://short.example/older", body.Items[0].Platforms.Single().Text);
        Assert.AreEqual("bluesky", body.Items[0].Platforms.Single().Platform);
        Assert.AreEqual("all", body.Items[1].Platforms.Single().Platform, "No versions falls back to the shared message.");
        Assert.AreEqual(2, body.UpcomingRunsUtc.Count);
        Assert.IsTrue(body.UpcomingRunsUtc[0] < body.UpcomingRunsUtc[1]);
    }

    [TestMethod]
    public void NextRunsUtcReturnsTheConfiguredWeekdayHoursInOrder()
    {
        // 2026-12-07 is a Monday, so the next weekday run after 12:00 UTC is 13:00 the same day.
        var from = new DateTimeOffset(2026, 12, 7, 12, 0, 0, TimeSpan.Zero);

        var runs = ScheduledPosts.NextRunsUtc(from, 5).ToList();

        CollectionAssert.AreEqual(new[]
        {
            new DateTimeOffset(2026, 12, 7, 13, 0, 0, TimeSpan.Zero),
            new DateTimeOffset(2026, 12, 7, 16, 0, 0, TimeSpan.Zero),
            new DateTimeOffset(2026, 12, 7, 19, 0, 0, TimeSpan.Zero),
            new DateTimeOffset(2026, 12, 7, 23, 0, 0, TimeSpan.Zero),
            new DateTimeOffset(2026, 12, 8, 13, 0, 0, TimeSpan.Zero),
        }, runs);
    }

    [TestMethod]
    public void NextRunsUtcSkipsWeekends()
    {
        // 2026-12-11 is a Friday; after the last Friday run, the next run is Monday the 14th.
        var from = new DateTimeOffset(2026, 12, 11, 23, 0, 0, TimeSpan.Zero);

        var run = ScheduledPosts.NextRunsUtc(from, 1).Single();

        Assert.AreEqual(new DateTimeOffset(2026, 12, 14, 13, 0, 0, TimeSpan.Zero), run);
    }

    [TestMethod]
    public void NextRunsUtcReturnsNothingWhenNoneAreQueued()
    {
        Assert.AreEqual(0, ScheduledPosts.NextRunsUtc(DateTimeOffset.UtcNow, 0).Count());
    }
}
