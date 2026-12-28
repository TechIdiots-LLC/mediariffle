using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace MediaRiffle.Server.Llm;

/// <summary>What went wrong asking the model, in words an admin can act on.</summary>
public class LlmException(string message) : Exception(message);

/// <summary>The server couldn't be asked, or refused: the message names it, so it's for admins only.</summary>
public sealed class LlmServerException(string message) : LlmException(message);

/// <summary>Asks the model set under Admin → AI a question whose answer is a JSON object of a given shape.</summary>
public sealed partial class LlmClient(HttpMessageHandler? handler = null)
{
    private static readonly TimeSpan MainDownFor = TimeSpan.FromMinutes(2);

    // Redirects aren't followed: the key and the question go only to the address the admin gave
    private readonly HttpClient _http = new(handler ?? new SocketsHttpHandler { AllowAutoRedirect = false, ConnectTimeout = TimeSpan.FromSeconds(10) })
        { Timeout = Timeout.InfiniteTimeSpan, MaxResponseContentBufferSize = 8 * 1024 * 1024 };
    private long _mainDownUntil;

    /// <summary>The model's answer. The backup server is asked when the main one can't be reached, takes too long or fails (5xx).</summary>
    public async Task<JsonObject> AskAsync(LlmSettings s, string? key, string system, string question, JsonObject schema, CancellationToken ct)
    {
        var body = Body(s, system, question, schema).ToJsonString();
        var servers = new List<string> { s.Url };
        if (s.BackupUrl.Length > 0 && s.BackupUrl != s.Url) servers.Add(s.BackupUrl);
        // After the main one failed, the backup goes first for a while, so each question doesn't wait on it
        if (servers.Count > 1 && Environment.TickCount64 < Interlocked.Read(ref _mainDownUntil)) servers.Reverse();

        var failed = new List<string>();
        foreach (var server in servers)
        {
            try
            {
                var answer = await PostAsync(server, s, key, body, ct);
                if (server == s.Url) Interlocked.Exchange(ref _mainDownUntil, 0);
                return answer;
            }
            catch (ServerDownException ex)
            {
                failed.Add($"{server} {ex.Message}");
                if (server == s.Url) Interlocked.Exchange(ref _mainDownUntil, Environment.TickCount64 + (long)MainDownFor.TotalMilliseconds);
            }
        }
        throw new LlmServerException(string.Join("; ", failed));
    }

    private sealed class ServerDownException(string message) : Exception(message);

    private async Task<JsonObject> PostAsync(string server, LlmSettings s, string? key, string body, CancellationToken ct)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(s.TimeoutSeconds));
        string text;
        int status;
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, server + (s.Api == LlmApi.Ollama ? "/api/chat" : "/v1/chat/completions"))
                { Content = new StringContent(body, Encoding.UTF8, "application/json") };
            if (!string.IsNullOrEmpty(key)) request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", key);
            using var response = await _http.SendAsync(request, timeout.Token);
            text = await response.Content.ReadAsStringAsync(timeout.Token);
            status = (int)response.StatusCode;
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            // Connecting has its own, shorter limit
            throw new ServerDownException(timeout.IsCancellationRequested ? $"didn't answer within {s.TimeoutSeconds} seconds" : "couldn't be reached");
        }
        catch (Exception ex) when (ex is HttpRequestException or IOException)
        {
            throw new ServerDownException($"couldn't be reached ({ex.Message})");
        }

        var reply = Parse(text) as JsonObject;
        if (status >= 500) throw new ServerDownException($"answered {status}{ErrorIn(reply)}");
        if (status != 200) throw new LlmServerException($"{server} answered {status}{ErrorIn(reply)}");
        return ReadAnswer(s.Api, reply);
    }

    internal static JsonObject Body(LlmSettings s, string system, string question, JsonObject schema)
    {
        var body = new JsonObject
        {
            ["model"] = s.Model,
            ["messages"] = new JsonArray(
                new JsonObject { ["role"] = "system", ["content"] = system },
                new JsonObject { ["role"] = "user", ["content"] = question }),
            ["stream"] = false,
        };
        if (s.Api == LlmApi.Ollama)
        {
            body["format"] = schema.DeepClone();
            if (s.Think.Length > 0) body["think"] = s.Think == "off" ? false : s.Think;
            if (s.Context is { } context) body["options"] = new JsonObject { ["num_ctx"] = context };
            return body;
        }
        body["response_format"] = new JsonObject
        {
            ["type"] = "json_schema",
            ["json_schema"] = new JsonObject { ["name"] = "answer", ["schema"] = schema.DeepClone() },
        };
        // llama.cpp and vLLM switch thinking off in the chat template; OpenAI's API has only the effort
        if (s.Think == "off") body["chat_template_kwargs"] = new JsonObject { ["enable_thinking"] = false };
        else if (s.Think.Length > 0) body["reasoning_effort"] = s.Think;
        return body;
    }

    /// <summary>The object in a server's reply: also in a code fence, after the model's thinking, or among other words.</summary>
    internal static JsonObject ReadAnswer(LlmApi api, JsonObject? reply)
    {
        JsonNode? message, reason;
        try
        {
            var choice = api == LlmApi.Ollama ? reply : reply?["choices"]?[0] as JsonObject;
            message = choice?["message"]?["content"];
            reason = choice?[api == LlmApi.Ollama ? "done_reason" : "finish_reason"];
        }
        catch (Exception ex) when (ex is InvalidOperationException or ArgumentOutOfRangeException)
        {
            throw new LlmException("The server's reply wasn't a chat answer: is it the right kind of server (Ollama or OpenAI-style)?");
        }
        var content = Thinking().Replace(message is JsonValue v && v.TryGetValue<string>(out var text) ? text : "", "").Trim();
        if (Parse(content) is JsonObject answer) return answer;
        var (from, to) = (content.IndexOf('{'), content.LastIndexOf('}'));
        if (from >= 0 && to > from && Parse(content[from..(to + 1)]) is JsonObject inside) return inside;
        throw new LlmException(reason?.ToString() == "length"
            ? "The model ran out of room before finishing its answer: a bigger context, or less thinking, helps."
            : "The model didn't answer in the form it was asked for.");
    }

    private static JsonNode? Parse(string text)
    {
        try { return JsonNode.Parse(text); } catch (JsonException) { return null; }
    }

    private static string ErrorIn(JsonObject? reply)
    {
        var error = reply?["error"] is JsonObject o ? o["message"] : reply?["error"];
        var text = error?.ToString() ?? "";
        return text.Length == 0 ? "" : ": " + (text.Length > 300 ? text[..300] + "…" : text);
    }

    [GeneratedRegex("<think>.*?</think>", RegexOptions.Singleline)]
    private static partial Regex Thinking();
}
