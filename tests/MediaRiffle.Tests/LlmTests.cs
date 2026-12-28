using System.Net;
using System.Text.Json.Nodes;
using MediaRiffle.Server.Llm;

namespace MediaRiffle.Tests;

public class LlmTests
{
    private static readonly LlmSettings Main = new() { Enabled = true, Url = "http://main:1", BackupUrl = "http://backup:1", Model = "m", TimeoutSeconds = 10 };

    private sealed class Fake(Func<HttpRequestMessage, string, HttpResponseMessage> answer) : HttpMessageHandler
    {
        public List<string> Asked { get; } = [];
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage r, CancellationToken ct)
        {
            Asked.Add(r.RequestUri!.ToString());
            return answer(r, await r.Content!.ReadAsStringAsync(ct));
        }
    }

    private static HttpResponseMessage Reply(string json, HttpStatusCode status = HttpStatusCode.OK) => new(status) { Content = new StringContent(json) };
    private static HttpResponseMessage Says(string content) =>
        Reply(new JsonObject { ["message"] = new JsonObject { ["content"] = content } }.ToJsonString());
    private static Task<JsonObject> Ask(LlmClient c, LlmSettings s, string? key = null) => c.AskAsync(s, key, "sys", "q", new JsonObject { ["type"] = "object" }, default);

    [Theory]
    [InlineData("{\"a\":1}")]
    [InlineData("```json\n{\"a\":1}\n```")]
    [InlineData("<think>{\"a\":2}</think>Here you go: {\"a\":1}")]
    public async Task TheAnswerIsFoundInWhatTheModelSays(string content) =>
        Assert.Equal("1", (await Ask(new LlmClient(new Fake((_, _) => Says(content))), Main))["a"]!.ToString());

    [Theory]
    [InlineData("no idea")]
    [InlineData("")]
    [InlineData("[1]")]
    public async Task AnAnswerWithoutAnObjectIsAnError(string content) =>
        await Assert.ThrowsAsync<LlmException>(() => Ask(new LlmClient(new Fake((_, _) => Says(content))), Main));

    [Fact]
    public async Task AnOddReplyIsAnErrorNotACrash()
    {
        foreach (var json in new[] { "[]", "<html>", "{\"choices\":[]}", "{\"choices\":3}", "{\"message\":\"x\"}" })
            foreach (var kind in new[] { LlmApi.Ollama, LlmApi.OpenAI })
                await Assert.ThrowsAsync<LlmException>(() => Ask(new LlmClient(new Fake((_, _) => Reply(json))), Main with { Api = kind }));
    }

    [Fact]
    public async Task TheBackupIsAskedAndThenGoesFirst()
    {
        var fake = new Fake((r, _) => r.RequestUri!.Host == "main" ? throw new HttpRequestException("refused") : Says("{}"));
        var client = new LlmClient(fake);
        await Ask(client, Main);
        await Ask(client, Main);
        Assert.Equal(["http://main:1/api/chat", "http://backup:1/api/chat", "http://backup:1/api/chat"], fake.Asked);
    }

    [Fact]
    public async Task ARefusedQuestionIsntAskedAgain()
    {
        var fake = new Fake((_, _) => Reply("{\"error\":\"model 'm' not found\"}", HttpStatusCode.NotFound));
        var ex = await Assert.ThrowsAsync<LlmServerException>(() => Ask(new LlmClient(fake), Main));
        Assert.Contains("model 'm' not found", ex.Message);
        Assert.Single(fake.Asked);
    }

    [Fact]
    public async Task OpenAiStyleServersAreAskedTheirWay()
    {
        string? sent = null, auth = null;
        var fake = new Fake((r, body) =>
        {
            (sent, auth) = (body, r.Headers.Authorization?.ToString());
            return Reply("""{"choices":[{"message":{"content":"{\"a\":1}"}}]}""");
        });
        await Ask(new LlmClient(fake), Main with { Api = LlmApi.OpenAI, Think = "low" }, "secret");
        Assert.Equal("http://main:1/v1/chat/completions", fake.Asked[0]);
        Assert.Equal("Bearer secret", auth);
        var body = JsonNode.Parse(sent!)!;
        Assert.Equal("low", body["reasoning_effort"]!.ToString());
        Assert.Equal("json_schema", body["response_format"]!["type"]!.ToString());
    }

    [Theory]
    [InlineData("http://server:11434/", "http://server:11434")]
    [InlineData("https://server/v1", "https://server")]
    [InlineData("server:11434", null)]
    [InlineData("file:///etc/passwd", null)]
    [InlineData("http://user:pw@server", null)]
    public void AddressesAreChecked(string raw, string? kept) =>
        Assert.Equal(kept, LlmSettings.Check(Main with { Url = raw }).Settings?.Url);

    [Fact]
    public void SwitchedOnItNeedsAServerAndAModel()
    {
        Assert.NotNull(LlmSettings.Check(Main with { Model = " " }).Error);
        Assert.Null(LlmSettings.Check(new LlmSettings()).Error);
    }
}
