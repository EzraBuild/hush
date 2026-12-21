using System.Net;
using Hush.Core.Lenso;

namespace Hush.Tests.Lenso;

public sealed class LensoWatcherTests : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "hush-lenso-" + Guid.NewGuid().ToString("N"));
    private readonly FakeLenso _lenso = new();

    public LensoWatcherTests() => Directory.CreateDirectory(_folder);

    public void Dispose() => Directory.Delete(_folder, true);

    private void Runtime(string json) => File.WriteAllText(Path.Combine(_folder, "runtime.json"), json);

    [Fact]
    public void Reads_only_port_and_pid_from_runtime_json()
    {
        Assert.Equal((47801, 22452), LensoWatcher.ReadRuntime("{\"port\": 47801, \"token\": \"secret\", \"pid\": 22452, \"version\": \"1.0.0\"}"));
        Assert.Equal((47801, (int?)null), LensoWatcher.ReadRuntime("{\"port\": 47801}"));
        Assert.Null(LensoWatcher.ReadRuntime("{\"pid\": 1}"));
        Assert.Null(LensoWatcher.ReadRuntime("{\"port\": 0}"));
        Assert.Null(LensoWatcher.ReadRuntime("not json"));
    }

    [Theory]
    [InlineData("{\"streaming\": true, \"camera\": {\"registered\": true, \"in_use\": true}}", true, true)]
    [InlineData("{\"streaming\": false, \"camera\": {\"in_use\": true}}", true, false)]
    [InlineData("{\"streaming\": true, \"camera\": {\"in_use\": false}}", false, true)]
    [InlineData("{\"camera\": null}", false, false)]
    [InlineData("<html>", false, false)]
    public void Reads_camera_in_use_from_status(string json, bool inUse, bool streaming)
    {
        Assert.Equal((inUse, streaming), LensoWatcher.ReadStatus(json));
    }

    [Fact]
    public async Task No_runtime_file_means_off_and_no_request()
    {
        using var watcher = new LensoWatcher(_folder, _lenso);
        await watcher.CheckAsync();
        Assert.Equal(LensoState.Off, watcher.State);
        Assert.Equal(0, _lenso.Requests);
    }

    [Fact]
    public async Task A_running_receiver_with_the_camera_in_use_is_reported()
    {
        Runtime($"{{\"port\": 47801, \"pid\": {Environment.ProcessId}}}");
        _lenso.Status = "{\"streaming\": true, \"camera\": {\"in_use\": true}}";
        using var watcher = new LensoWatcher(_folder, _lenso);
        LensoState? raised = null;
        watcher.Changed += s => raised = s;
        await watcher.CheckAsync();
        Assert.Equal(new LensoState(true, true, true), watcher.State);
        Assert.Equal(watcher.State, raised);
        Assert.Equal("http://127.0.0.1:47801/api/status", _lenso.LastUrl);
        Assert.False(_lenso.SentAuthorization);
    }

    [Fact]
    public async Task A_stale_runtime_file_from_a_stopped_receiver_is_ignored()
    {
        Runtime("{\"port\": 47801, \"pid\": 2147483000}");
        using var watcher = new LensoWatcher(_folder, _lenso);
        await watcher.CheckAsync();
        Assert.False(watcher.State.Running);
        Assert.Equal(0, _lenso.Requests);
    }

    [Fact]
    public async Task An_unreachable_receiver_is_off_not_an_error()
    {
        Runtime($"{{\"port\": 47801, \"pid\": {Environment.ProcessId}}}");
        _lenso.Down = true;
        using var watcher = new LensoWatcher(_folder, _lenso);
        await watcher.CheckAsync();
        Assert.Equal(LensoState.Off, watcher.State);
    }

    private sealed class FakeLenso : HttpMessageHandler
    {
        public string Status { get; set; } = "{}";

        public bool Down { get; set; }

        public int Requests { get; private set; }

        public string? LastUrl { get; private set; }

        public bool SentAuthorization { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Requests++;
            LastUrl = request.RequestUri?.ToString();
            SentAuthorization = request.Headers.Authorization is not null;
            if (Down)
            {
                throw new HttpRequestException("Connection refused");
            }

            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(Status) });
        }
    }
}
