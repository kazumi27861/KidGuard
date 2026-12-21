// Dùng mock HttpMessageHandler hoàn toàn, không kết nối Firebase/Worker production.
// Không khởi tạo WPF Window trong [Fact] để tránh lỗi STA thread.
using System.Net;
using System.Text;
using KidGuard.Shared.Models;
using KidGuard.Shared.Services;
using Xunit;

namespace KidGuard.Tests;

public sealed class AgreementRequestViewModelTests
{
    private sealed class MockHttpMessageHandler : HttpMessageHandler
    {
        private readonly Func<HttpRequestMessage, HttpResponseMessage> _responder;
        public int CallCount { get; private set; }
        public HttpRequestMessage? LastRequest { get; private set; }

        public MockHttpMessageHandler(Func<HttpRequestMessage, HttpResponseMessage> responder)
        {
            _responder = responder;
        }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            CallCount++;
            LastRequest = request;
            return Task.FromResult(_responder(request));
        }
    }

    [Fact]
    public void Configure_WhenExperimentalAgreementModeTrue_ShowsSection()
    {
        var cfg = GlobalConfig.CreateDefault();
        cfg.ExperimentalAgreementMode = true;
        var vm = new AgreementRequestViewModel();

        vm.Configure(cfg.ExperimentalAgreementMode, "https://mock.relay.local", "tok", "fam1", "pc1");

        Assert.True(vm.IsAgreementSectionVisible);
    }

    [Fact]
    public async Task Configure_WhenExperimentalAgreementModeFalse_HidesSectionAndSendsNoHttp()
    {
        var handler = new MockHttpMessageHandler(_ => new HttpResponseMessage(HttpStatusCode.OK));
        using var client = new HttpClient(handler);
        var cfg = GlobalConfig.CreateDefault();
        var vm = new AgreementRequestViewModel(client);

        vm.Configure(cfg.ExperimentalAgreementMode, "https://mock.relay.local", "tok", "fam1", "pc1");
        var result = await vm.SendAsync();

        Assert.False(vm.IsAgreementSectionVisible);
        Assert.False(result.Succeeded);
        Assert.Equal(0, handler.CallCount);
    }

    [Fact]
    public async Task SendAsync_Http200_SetsSuccessClosesFormAndSendsIdempotencyKey()
    {
        var handler = new MockHttpMessageHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent("""{"status":"ok","requestId":"r1"}""", Encoding.UTF8, "application/json")
        });
        using var client = new HttpClient(handler);
        var vm = new AgreementRequestViewModel(client);
        vm.Configure(true, "https://mock.relay.local", "mock-token", "fam-1", "pc-1");
        vm.IsFormOpen = true;
        vm.SelectedRequestType = "extend_screen_time";
        vm.Note = "Con xin thêm 15 phút làm bài";

        var result = await vm.SendAsync();

        Assert.True(result.Succeeded);
        Assert.Equal("Đã gửi, bố/mẹ sẽ nhận được thông báo.", vm.StatusMessage);
        Assert.False(vm.IsFormOpen);
        Assert.Equal(1, handler.CallCount);
        Assert.NotNull(handler.LastRequest);
        Assert.True(handler.LastRequest!.Headers.Contains("X-Idempotency-Key"));
        Assert.True(Guid.TryParse(vm.LastIdempotencyKey, out _));
    }

    [Fact]
    public async Task SendAsync_Http429_ShowsCountdownAndDisablesSendButton()
    {
        DateTimeOffset fixedNow = new(2026, 12, 21, 2, 0, 0, TimeSpan.Zero);
        var handler = new MockHttpMessageHandler(_ => new HttpResponseMessage((HttpStatusCode)429)
        {
            Content = new StringContent("""{"error":"rate_limited","retryAfter":300}""", Encoding.UTF8, "application/json")
        });
        using var client = new HttpClient(handler);
        var vm = new AgreementRequestViewModel(client, () => fixedNow);
        vm.Configure(true, "https://mock.relay.local", "mock-token", "fam-1", "pc-1");

        var result = await vm.SendAsync();

        Assert.False(result.Succeeded);
        Assert.Equal(429, result.StatusCode);
        Assert.Contains("05 phút 00 giây", vm.CooldownDisplayText);
        Assert.False(vm.IsSendButtonEnabled);
    }

    [Fact]
    public async Task SendAsync_NoteOver500Chars_DisablesSendAndSkipsHttp()
    {
        var handler = new MockHttpMessageHandler(_ => new HttpResponseMessage(HttpStatusCode.OK));
        using var client = new HttpClient(handler);
        var vm = new AgreementRequestViewModel(client);
        vm.Configure(true, "https://mock.relay.local", "mock-token", "fam-1", "pc-1");
        vm.Note = new string('x', 501);

        Assert.False(vm.IsSendButtonEnabled);
        var result = await vm.SendAsync();

        Assert.False(result.Succeeded);
        Assert.Equal(0, handler.CallCount);
    }

    [Fact]
    public async Task SendAsync_CalledTwiceWithin1Second_SendsOnlyOneHttpRequest()
    {
        DateTimeOffset fixedNow = new(2026, 12, 21, 2, 0, 0, TimeSpan.Zero);
        var handler = new MockHttpMessageHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent("""{"status":"ok","requestId":"r2"}""", Encoding.UTF8, "application/json")
        });
        using var client = new HttpClient(handler);
        var vm = new AgreementRequestViewModel(client, () => fixedNow);
        vm.Configure(true, "https://mock.relay.local", "mock-token", "fam-1", "pc-1");

        var r1 = await vm.SendAsync();
        fixedNow = fixedNow.AddSeconds(1);
        var r2 = await vm.SendAsync();

        Assert.True(r1.Succeeded);
        Assert.False(r2.Succeeded);
        Assert.Equal(1, handler.CallCount);
    }
}
