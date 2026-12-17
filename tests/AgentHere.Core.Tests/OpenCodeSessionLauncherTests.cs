using System.Net;
using System.Text.Json;
using AgentHere.Core.Config;
using AgentHere.Core.Execution;
using AgentHere.Core.History;
using Xunit;

namespace AgentHere.Core.Tests;

public sealed class OpenCodeSessionLauncherTests
{
    private static readonly TargetProfile Target =
        DefaultConfigFactory.CreateBuiltInPresets().Single(t => t.Id == "opencode-desktop");
    private static readonly OpenCodeDesktopLaunchPlan Plan = OpenCodeDesktopDeepLinkBuilder.Build(
        Target, new InvocationPayload(@"D:\work", [], "review", Target.Id, ModelId: "vendor/model"));
    private static readonly OpenCodeServiceEndpoint Endpoint = new("http://localhost:1234", "test", null, "2.6.0");

    private sealed class Service(params Func<JsonElement, HttpResponseMessage>[] responses) : HttpMessageHandler
    {
        public List<(string Path, string Body)> Requests { get; } = [];
        public List<string> Links { get; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            Assert.Equal(HttpMethod.Post, request.Method);
            Assert.Equal("Basic", request.Headers.Authorization?.Scheme);
            var body = await request.Content!.ReadAsStringAsync(token);
            Requests.Add((request.RequestUri!.AbsolutePath, body));
            using var json = JsonDocument.Parse(body);
            return responses[Requests.Count - 1](json.RootElement);
        }

        public async Task<PromptLaunchResult> LaunchAsync(
            bool failNavigation = false, string? version = "2.6.0", CancellationToken token = default,
            OpenCodeDesktopLaunchPlan? plan = null)
        {
            using var client = new HttpClient(this, disposeHandler: false);
            var launcher = new OpenCodeSessionLauncher(client, _ => { });
            return await launcher.LaunchAsync(Target, plan ?? Plan, Endpoint with { Version = version }, link =>
            {
                Links.Add(link);
                if (failNavigation)
                {
                    throw new InvalidOperationException("Window unavailable");
                }
            }, token);
        }
    }

    private static HttpResponseMessage Created(JsonElement request) =>
        new(HttpStatusCode.OK) { Content = new StringContent(JsonSerializer.Serialize(new { data = new { id = request.GetProperty("id") } })) };

    private static HttpResponseMessage Timeout(JsonElement _) => throw new TaskCanceledException("Timeout");

    [Fact]
    public async Task RetriesReuseSessionAndMessageIdsAndOpenExactlyOneSession()
    {
        using var service = new Service(Timeout, Created, _ => throw new HttpRequestException(), Created);
        Assert.Equal(PromptLaunchResult.Succeeded, await service.LaunchAsync());
        var requests = service.Requests;
        Assert.Equal(4, requests.Count);
        Assert.Equal(requests[0], requests[1]);
        Assert.Equal(requests[2], requests[3]);
        Assert.Equal("/api/session", requests[0].Path);
        using var session = JsonDocument.Parse(requests[0].Body);
        var id = session.RootElement.GetProperty("id").GetString();
        Assert.StartsWith("ses_", id);
        Assert.Equal("vendor", session.RootElement.GetProperty("model").GetProperty("providerID").GetString());
        Assert.Equal(@"D:\work", session.RootElement.GetProperty("location").GetProperty("directory").GetString());
        Assert.Equal($"/api/session/{id}/prompt", requests[2].Path);
        using var prompt = JsonDocument.Parse(requests[2].Body);
        Assert.StartsWith("msg_", prompt.RootElement.GetProperty("id").GetString());
        Assert.Equal("review", prompt.RootElement.GetProperty("text").GetString());
        Assert.Equal($"opencode://session/{id}", Assert.Single(service.Links));
    }

    [Fact]
    public async Task NavigationFailureAfterConfirmationNeverOpensDraft()
    {
        using var service = new Service(Created, Created);
        Assert.Equal(PromptLaunchResult.SentButNotOpened, await service.LaunchAsync(failNavigation: true));
        Assert.Equal(2, service.Requests.Count);
        Assert.StartsWith("opencode://session/", Assert.Single(service.Links));
    }

    [Theory]
    [InlineData(HttpStatusCode.BadGateway, false)]
    [InlineData(HttpStatusCode.RequestTimeout, true)]
    [InlineData(HttpStatusCode.Unauthorized, false)]
    [InlineData(HttpStatusCode.OK, false)]
    public async Task LostReceiptThenInconclusiveRetryOpensOriginalOnly(HttpStatusCode status, bool failNavigation)
    {
        using var service = new Service(Created, Timeout, _ => new HttpResponseMessage(status));
        Assert.Equal(PromptLaunchResult.DeliveryUnconfirmed, await service.LaunchAsync(failNavigation));
        Assert.Equal(3, service.Requests.Count);
        Assert.Equal(service.Requests[1], service.Requests[2]);
        var sessionId = service.Requests[1].Path.Split('/')[3];
        Assert.Equal($"opencode://session/{sessionId}", Assert.Single(service.Links));
    }

    [Fact]
    public async Task ExplicitRejectionUsesManualPrefillWithoutRetry()
    {
        using var service = new Service(Created, _ => new HttpResponseMessage(HttpStatusCode.BadRequest));
        Assert.Equal(PromptLaunchResult.PrefillOnly, await service.LaunchAsync());
        Assert.Equal(2, service.Requests.Count);
        Assert.Equal(Plan.DeepLinkUri, Assert.Single(service.Links));
    }

    [Fact]
    public async Task FailureBeforePromptAllowsManualPrefill()
    {
        using var service = new Service(Timeout, Timeout);
        Assert.Equal(PromptLaunchResult.PrefillOnly, await service.LaunchAsync());
        Assert.Equal(2, service.Requests.Count);
        Assert.All(service.Requests, request => Assert.Equal("/api/session", request.Path));
        Assert.Equal(Plan.DeepLinkUri, Assert.Single(service.Links));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("2.5.1")]
    public async Task OlderOrUnknownServiceDoesNotRetryAmbiguousDelivery(string? version)
    {
        using var service = new Service(
            _ => new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("""{"id":"ses_legacy"}""") },
            Timeout);
        Assert.Equal(PromptLaunchResult.DeliveryUnconfirmed, await service.LaunchAsync(version: version));
        Assert.Equal(2, service.Requests.Count);
        Assert.All(service.Requests, request =>
        {
            using var json = JsonDocument.Parse(request.Body);
            Assert.False(json.RootElement.TryGetProperty("id", out _));
        });
        Assert.Equal("opencode://session/ses_legacy", Assert.Single(service.Links));
    }

    [Fact]
    public async Task DifferentMessageIdDoesNotTriggerAnotherPost()
    {
        using var service = new Service(Created,
            _ => new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("""{"data":{"id":"msg_other"}}""") });
        Assert.Equal(PromptLaunchResult.DeliveryUnconfirmed, await service.LaunchAsync());
        Assert.Equal(2, service.Requests.Count);
        Assert.StartsWith("opencode://session/", Assert.Single(service.Links));
    }

    [Fact]
    public async Task LegacyServiceAcceptsSuccessWithoutReceipt()
    {
        using var service = new Service(
            _ => new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("""{"id":"ses_legacy"}""") },
            _ => new HttpResponseMessage(HttpStatusCode.NoContent));
        Assert.Equal(PromptLaunchResult.Succeeded, await service.LaunchAsync(version: "2.5.1"));
        Assert.Equal("opencode://session/ses_legacy", Assert.Single(service.Links));
    }

    [Fact]
    public async Task OpenOnlyNeverPostsPrompt()
    {
        using var service = new Service(Created);
        Assert.Equal(PromptLaunchResult.Succeeded, await service.LaunchAsync(plan: Plan with { ComposedPrompt = "" }));
        Assert.Equal("/api/session", Assert.Single(service.Requests).Path);
        Assert.StartsWith("opencode://session/", Assert.Single(service.Links));
    }

    [Fact]
    public async Task CallerCancellationStopsRetryAndNavigation()
    {
        using var cancellation = new CancellationTokenSource();
        using var service = new Service(Created, _ =>
        {
            cancellation.Cancel();
            throw new OperationCanceledException(cancellation.Token);
        });
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => service.LaunchAsync(token: cancellation.Token));
        Assert.Equal(2, service.Requests.Count);
        Assert.Empty(service.Links);
    }
}
