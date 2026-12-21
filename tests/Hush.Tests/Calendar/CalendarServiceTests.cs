using System.Net;
using Hush.Core.Calendar;

namespace Hush.Tests.Calendar;

public sealed class CalendarServiceTests : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "hush-cal-" + Guid.NewGuid().ToString("N"));
    private readonly FakeServer _server = new();
    private readonly DateTimeOffset _now = new(2026, 12, 21, 13, 0, 0, TimeSpan.Zero);

    private const string Link = "https://calendar.example.com/private-abc/basic.ics";

    private CalendarService Service() => new(_folder, _server, () => _now);

    private string Good => Ics.Calendar(Ics.Event("a", "Design sync", "DTSTART:20261221T140000Z", "DTEND:20261221T143000Z", "LOCATION:https://meet.google.com/abc-defg-hij"));

    public void Dispose()
    {
        if (Directory.Exists(_folder))
        {
            Directory.Delete(_folder, true);
        }
    }

    [Fact]
    public async Task Connecting_a_good_link_saves_it_encrypted_and_lists_meetings()
    {
        _server.Reply(HttpStatusCode.OK, Good);
        using var service = Service();
        var (ok, _) = await service.ConnectAsync(Link);
        Assert.True(ok);
        Assert.Equal(CalendarStatus.Ready, service.State.Status);
        Assert.Equal("Design sync", Assert.Single(service.State.Meetings).Title);
        var stored = File.ReadAllBytes(Path.Combine(_folder, "calendar.link"));
        Assert.DoesNotContain("private-abc", System.Text.Encoding.UTF8.GetString(stored));
        Assert.True(File.Exists(Path.Combine(_folder, "calendar.cache")));
    }

    [Theory]
    [InlineData(HttpStatusCode.NotFound)]
    [InlineData(HttpStatusCode.Forbidden)]
    [InlineData(HttpStatusCode.Gone)]
    public async Task A_refused_link_is_not_saved_and_says_to_paste_a_new_one(HttpStatusCode code)
    {
        _server.Reply(code, "nope");
        using var service = Service();
        var (ok, message) = await service.ConnectAsync(Link);
        Assert.False(ok);
        Assert.Contains("no longer works", message);
        Assert.False(service.HasLink);
    }

    [Fact]
    public async Task A_web_page_instead_of_a_calendar_is_explained()
    {
        _server.Reply(HttpStatusCode.OK, "<!doctype html><title>Sign in</title>");
        using var service = Service();
        var (ok, message) = await service.ConnectAsync(Link);
        Assert.False(ok);
        Assert.Contains("web page", message);
    }

    [Fact]
    public async Task Offline_keeps_the_last_meetings_and_says_from_when()
    {
        _server.Reply(HttpStatusCode.OK, Good);
        using (var first = Service())
        {
            Assert.True((await first.ConnectAsync(Link)).Ok);
        }

        _server.Fail();
        using var service = Service();
        service.Start(); // loads the encrypted cache first
        await service.RefreshAsync();
        Assert.Equal(CalendarStatus.Offline, service.State.Status);
        Assert.Contains("offline", service.State.Message);
        Assert.Contains("Showing your calendar from", service.State.Message);
        Assert.Equal("Design sync", Assert.Single(service.State.Meetings).Title);
    }

    [Fact]
    public async Task A_link_reset_later_is_reported_without_losing_the_meetings()
    {
        _server.Reply(HttpStatusCode.OK, Good);
        using var service = Service();
        await service.ConnectAsync(Link);
        _server.Reply(HttpStatusCode.NotFound, string.Empty);
        await service.RefreshAsync();
        Assert.Equal(CalendarStatus.LinkProblem, service.State.Status);
        Assert.Single(service.State.Meetings);
    }

    [Fact]
    public async Task Disconnect_forgets_link_and_cache()
    {
        _server.Reply(HttpStatusCode.OK, Good);
        using var service = Service();
        await service.ConnectAsync(Link);
        service.Disconnect();
        Assert.False(service.HasLink);
        Assert.False(File.Exists(Path.Combine(_folder, "calendar.cache")));
        Assert.Equal(CalendarStatus.NotConnected, service.State.Status);
    }

    [Fact]
    public async Task Bad_pasted_text_never_reaches_the_network()
    {
        using var service = Service();
        var (ok, _) = await service.ConnectAsync("not a link");
        Assert.False(ok);
        Assert.Equal(0, _server.Requests);
    }

    private sealed class FakeServer : HttpMessageHandler
    {
        private HttpStatusCode _code = HttpStatusCode.OK;
        private string _body = string.Empty;
        private bool _fail;

        public int Requests { get; private set; }

        public void Reply(HttpStatusCode code, string body)
        {
            _code = code;
            _body = body;
            _fail = false;
        }

        public void Fail() => _fail = true;

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Requests++;
            if (_fail)
            {
                throw new HttpRequestException("No such host");
            }

            return Task.FromResult(new HttpResponseMessage(_code) { Content = new StringContent(_body) });
        }
    }
}
