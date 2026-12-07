namespace ShortenerTools.Core.Messages
{
    /// <summary>Links staged for the <c>ShortPostTimer</c> function that have not been posted yet.</summary>
    public class ScheduledPostsResponse
    {
        /// <summary>Queued links, oldest first; the next timer run posts the first one.</summary>
        public List<ScheduledPostItem> Items { get; set; } = new();

        /// <summary>The next timer runs, UTC, one per queued item so each can be matched to an expected run.</summary>
        public List<DateTimeOffset> UpcomingRunsUtc { get; set; } = new();
    }

    /// <summary>One queued link with the copy that will be posted to each platform.</summary>
    public class ScheduledPostItem
    {
        public string RowKey { get; set; } = string.Empty;
        public string ShortUrl { get; set; } = string.Empty;
        public string Title { get; set; } = string.Empty;
        public string Url { get; set; } = string.Empty;
        public DateTimeOffset? CreatedAtUtc { get; set; }
        public List<ScheduledPostPlatformText> Platforms { get; set; } = new();
    }

    /// <summary>The frozen copy for one platform (or "all" for a link with no per-platform versions).</summary>
    public class ScheduledPostPlatformText
    {
        public string Platform { get; set; } = string.Empty;
        public string Text { get; set; } = string.Empty;
    }
}
