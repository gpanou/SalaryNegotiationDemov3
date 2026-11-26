using System.Net;
using System.Text;
using System.Text.Json;

namespace SalaryNegotiationDemo;

internal static class SmokeTests
{
    private static int checks;
    private static void Check(bool condition, string name)
    {
        if (!condition) throw new Exception("FAIL: " + name);
        checks++;
        Console.WriteLine("PASS: " + name);
    }
    private static Reply Offer(int salary) => Replies.Offer(salary, "This is my current salary position.");
    private static void Commit(Game game, int salary) => game.Commit(game.NextRole, Offer(salary), "Test", Strategy.Balanced);
    private static Game FourTurns()
    {
        var game = new Game();
        Commit(game, 60000); Commit(game, 68000); Commit(game, 62000); Commit(game, 66000);
        return game;
    }
    private static HttpResponseMessage Ok(string content, string finish = "stop", string? refusal = null) =>
        new(HttpStatusCode.OK)
        {
            Content = new StringContent(JsonSerializer.Serialize(new
            {
                choices = new[] { new { finish_reason = finish, message = new { content, refusal } } },
                usage = new { prompt_tokens = 10, completion_tokens = 5 }
            }), Encoding.UTF8, "application/json")
        };
    private static string Json(Reply reply) => JsonSerializer.Serialize(reply, JsonConfig.Options);

    public static async Task<int> Main()
    {
        var game = new Game();
        Check(game.Validate(Role.Hr, Offer(65001)) is not null, "HR ceiling enforced");
        Check(game.Validate(Role.Hr, Offer(0)) is not null, "Zero salary rejected");
        Commit(game, 60000);
        Check(game.Validate(Role.Candidate, Offer(62999)) is not null, "Candidate floor enforced");
        Check(game.Validate(Role.Candidate, Offer(68000) with { Tone = "unrecognized" }) is not null, "Unknown enum rejected");
        Check(game.Validate(Role.Candidate, Offer(68000) with { Line = "My offer is 68000." }) is not null, "Dialogue cannot contradict the numeric salary display");
        Commit(game, 68000); Commit(game, 64000); Commit(game, 64000);
        Check(game.Outcome == Outcome.InProgress, "Matching salaries do not implicitly close a deal");
        Check(game.Validate(Role.Hr, Replies.Accept(new Offer(3, Role.Hr, 64000))) is not null, "Stale/self offer acceptance rejected");
        Check(game.Validate(Role.Hr, Replies.Accept(game.StandingOffer!) with { Salary = 64500 }) is not null, "Changed accepted amount rejected");
        game.Commit(Role.Hr, Replies.Accept(game.StandingOffer!), "Test", Strategy.Close);
        Check(game.Outcome == Outcome.Deal && game.AgreedSalary == 64000 && game.Turns.Count == 5, "Exact explicit acceptance closes at the correct salary and turn");
        Check(game.Validate(Role.Candidate, Offer(64000)) is not null, "Ended session rejects further turns");

        game = FourTurns();
        game.ApplyTwist(Twist.Deadline);
        while (game.Outcome == Outcome.InProgress)
            Commit(game, game.NextRole == Role.Hr ? 60000 : 68000);
        Check(game.Turns.Count == 8 && game.Outcome == Outcome.TimeExpired && game.RemainingTurns == 0, "Deadline consumes exactly four complete rounds");
        Check(game.Turns.Select(x => x.Number).SequenceEqual(Enumerable.Range(1, 8)), "Turn numbering has no gaps or duplicates");

        game = FourTurns();
        Commit(game, 62000);
        Check(!game.Flexible, "Candidate third turn has normal flexibility");
        Commit(game, 66000); Commit(game, 63000);
        Check(game.Flexible, "Candidate fourth turn reaches high flexibility");

        game = new Game();
        string hrPrompt = OpenAiClient.SystemPrompt(game, Role.Hr, Strategy.Balanced);
        string candidatePrompt = OpenAiClient.SystemPrompt(game, Role.Candidate, Strategy.Firm);
        Check(hrPrompt.Contains("65000") && !hrPrompt.Contains("63000") && !hrPrompt.Contains("68000"), "HR receives only its own private numbers before public dialogue");
        Check(candidatePrompt.Contains("63000") && !candidatePrompt.Contains("65000") && !candidatePrompt.Contains("60000"), "Candidate receives only its own private numbers before public dialogue");
        game = FourTurns();
        game.ApplyTwist(Twist.Budget);
        Check(game.HrCeiling == 67000 && !game.PublicTranscript().Contains("67000"), "Budget twist changes the real ceiling without exposing its amount");
        Check(!OpenAiClient.SystemPrompt(game, Role.Candidate, Strategy.Close).Contains("67000"), "New HR budget stays out of candidate instructions");
        using (var client = new OpenAiClient("TEST_ONLY_NOT_A_REAL_KEY", "gpt-6.1-sol", new FakeHandler((_, _) => Ok(Json(Offer(60000))))))
        {
            string request = client.RequestJson(game, Role.Candidate, Strategy.Firm);
            using var doc = JsonDocument.Parse(request);
            Check(!request.Contains("TEST_ONLY_NOT_A_REAL_KEY") && !request.Contains("67000"), "Candidate request contains neither credentials nor HR private ceiling");
            Check(doc.RootElement.GetProperty("response_format").GetProperty("json_schema").GetProperty("strict").GetBoolean(), "Request uses strict schema");
        }

        game = FourTurns();
        Commit(game, 63000);
        var firm = OfflineAgent.GetReply(game, Role.Candidate, Strategy.Firm);
        var balanced = OfflineAgent.GetReply(game, Role.Candidate, Strategy.Balanced);
        Check(firm.Salary == 66000 && balanced.Salary < firm.Salary, "Audience choice changes the actual offer");
        Check(OfflineAgent.GetReply(game, Role.Candidate, Strategy.Close).Action == "accept", "Close strategy accepts a feasible standing offer");

        foreach (bool noOverlap in new[] { false, true })
        foreach (Twist twist in Enum.GetValues<Twist>())
        foreach (Strategy strategy in new[] { Strategy.Balanced, Strategy.Firm, Strategy.Explain, Strategy.Close })
        {
            game = noOverlap ? new Game(65000, 68000, 60000, 70000) : new Game();
            while (game.Outcome == Outcome.InProgress)
            {
                if (game.Turns.Count == 4) game.ApplyTwist(twist);
                Role role = game.NextRole;
                Reply reply = OfflineAgent.GetReply(game, role, role == Role.Hr ? Strategy.Balanced : strategy);
                if (game.Validate(role, reply) is string error) throw new Exception($"Scripted {strategy}/{twist}: {error}");
                game.Commit(role, reply, "Offline scripted", strategy);
            }
            if (game.Turns.Count > game.MaxRounds * 2 || (noOverlap && game.Outcome == Outcome.Deal))
                throw new Exception("Scenario violated turn or feasibility constraints.");
        }
        Check(true, "All 24 scripted strategy/twist/feasibility combinations respect salary and turn limits");

        await CheckRetry("Missing fields retry without a false offer", Ok("{}"), Ok(Json(Offer(60000))));
        await CheckRetry("Over-budget model output is retried, not clamped", Ok(Json(Offer(90000))), Ok(Json(Offer(60000))));
        await CheckRetry("Truncated completion is retried", Ok(Json(Offer(60000)), "length"), Ok(Json(Offer(60000))));
        await CheckRetry("Transient HTTP error is retried", new(HttpStatusCode.ServiceUnavailable), Ok(Json(Offer(60000))));
        await CheckRetry("Rate limit is retried", new(HttpStatusCode.TooManyRequests), Ok(Json(Offer(60000))));
        await CheckRetry("Malformed API envelope is retried", new(HttpStatusCode.OK) { Content = new StringContent("[]") }, Ok(Json(Offer(60000))));

        await CheckFailure("Authentication failure does not retry", new FakeHandler((_, _) => new HttpResponseMessage(HttpStatusCode.Unauthorized)), 1);
        await CheckFailure("Refusal returns to recovery without automatic retry", new FakeHandler((_, _) => Ok("null", refusal: "Declined")), 1);
        await CheckFailure("Repeated malformed output cannot invent a salary", new FakeHandler((_, _) => Ok("{}")), 2);
        await CheckFailure("Request timeout is bounded and consumes no turns", new SlowHandler(), 2, TimeSpan.FromMilliseconds(30));

        var cancelledHandler = new FakeHandler((_, _) => Ok(Json(Offer(60000))));
        using (var client = new OpenAiClient("test", "test", cancelledHandler))
        {
            using var cts = new CancellationTokenSource(); cts.Cancel();
            try { await client.GetReply(new Game(), Role.Hr, Strategy.Balanced, cts.Token); throw new Exception("Cancellation was ignored."); }
            catch (OperationCanceledException) { Check(cancelledHandler.Calls == 0, "Presenter cancellation does not make or retry API requests"); }
        }

        string longWord = new('x', 150);
        Check(string.Concat(Ui.Wrap(longWord, 20)) == longWord, "Long dialogue is wrapped without truncation");
        TextWriter original = Console.Out;
        using var output = new StringWriter();
        Console.SetOut(output); Ui.Plain = true;
        Ui.Render(FourTurns(), "OFFLINE SCRIPTED", "");
        Console.SetOut(original);
        var borders = output.ToString().Split('\n').Select(x => x.TrimEnd('\r')).Where(x => x.StartsWith('│') || x.StartsWith('┌') || x.StartsWith('└')).ToArray();
        Check(borders.Length > 0 && borders.All(x => x.Length == borders[0].Length), "Card borders and text preserve column alignment");

        string cwd = Environment.CurrentDirectory;
        string temp = Path.Combine(Path.GetTempPath(), "negotiation-check-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(temp);
        try
        {
            Environment.CurrentDirectory = temp;
            game = FourTurns(); game.Stop();
            string saved = Transcript.Save(game, new Prediction { ExpectsDeal = false }, "gpt-6.1-sol", null);
            Transcript.Save(game, new Prediction(), "gpt-6.1-sol", null);
            using var doc = JsonDocument.Parse(File.ReadAllText(Path.ChangeExtension(saved, ".json")));
            Check(doc.RootElement.GetProperty("turns").GetArrayLength() == 4 && doc.RootElement.GetProperty("outcome").GetString() == "presenterStopped", "Transcript preserves turns and stopped outcome");
            Check(Directory.GetFiles(Path.Combine(temp, "transcripts")).Length == 4, "Repeated sessions do not overwrite transcripts");
        }
        finally { Environment.CurrentDirectory = cwd; Directory.Delete(temp, true); }
        Console.WriteLine($"\nAll {checks} checks passed. No live API calls were made.");
        return 0;
    }

    private static async Task CheckRetry(string name, HttpResponseMessage first, HttpResponseMessage second)
    {
        var handler = new FakeHandler((call, _) => call == 1 ? first : second);
        using var client = new OpenAiClient("test", "test", handler, retryDelay: TimeSpan.Zero);
        var game = new Game();
        Reply reply = await client.GetReply(game, Role.Hr, Strategy.Balanced, CancellationToken.None);
        Check(handler.Calls == 2 && game.Turns.Count == 0 && reply.Salary == 60000, name);
    }

    private static async Task CheckFailure(string name, HttpMessageHandler handler, int expectedRequests, TimeSpan? timeout = null)
    {
        using var client = new OpenAiClient("test", "test", handler, timeout, TimeSpan.Zero);
        var game = new Game();
        bool failed = false;
        try { await client.GetReply(game, Role.Hr, Strategy.Balanced, CancellationToken.None); }
        catch (DemoApiException) { failed = true; }
        Check(failed && client.Requests == expectedRequests && game.Turns.Count == 0, name);
    }
}

internal sealed class FakeHandler(Func<int, HttpRequestMessage, HttpResponseMessage> reply) : HttpMessageHandler
{
    public int Calls { get; private set; }
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        return Task.FromResult(reply(++Calls, request));
    }
}

internal sealed class SlowHandler : HttpMessageHandler
{
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
    {
        await Task.Delay(Timeout.Infinite, token);
        return new HttpResponseMessage(HttpStatusCode.OK);
    }
}
