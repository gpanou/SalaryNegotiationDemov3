# Salary Negotiation Live

A fictional, audience-controlled hiring negotiation in Athens. It keeps the original EUR 65,000 HR ceiling and EUR 63,000 candidate minimum, with five rounds and a private limit for each role.

## Quick start

Install the [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0), extract this project, and open a terminal in the folder containing `SalaryNegotiationDemo.csproj`.

```bash
dotnet run -- --offline
```

No NuGet packages or API key are needed for offline mode. This mode uses explicit numeric rules and prerecorded dialogue. The screen and transcript label it **OFFLINE SCRIPTED**. Audience choices still change its behavior. It is not a recording of a live AI session.

If you prefer your existing project, replace its `Program.cs` with the supplied file. The source works with .NET 8 or later; the included project targets .NET 10. Remove the old entry point if your project contains another `Main` or top-level program.

## Run with live AI

In Windows PowerShell, set the key for the current terminal session:

```powershell
$env:OPENAI_API_KEY = "your-api-key"
dotnet run
```

On macOS or Linux:

```bash
export OPENAI_API_KEY="your-api-key"
dotnet run
```

Live mode makes billable requests to the OpenAI API. Keep the key out of source files and presentation screenshots. Without a key, the app starts in visibly labelled offline mode.

The default model is the original `gpt-6.1-sol`. You can override it with `OPENAI_MODEL` or `--model NAME`. An alternative model must support Chat Completions, strict JSON-schema outputs, and `reasoning_effort: low`. The app does not silently substitute a different model.

## Presenting the demo

1. Choose **Audience coaches the candidate** or **Watch the two sides negotiate**.
2. Ask viewers whether a deal will happen and, optionally, their predicted salary.
3. Advance HR's turns with Enter. For the candidate, choose hold firm, explain value, make a concession, try to close, or walk away.
4. After two complete rounds, choose one twist: extra HR budget, a shorter deadline, or no change.
5. At the end, reveal the limits, the feasible salary range, offer movements, and the audience prediction result.

A show of hands is sufficient: the presenter enters the audience's choice. The application does not include phone-based voting.

The budget twist raises HR's private ceiling by EUR 2,000. The candidate sees that extra budget was approved but is not told the amount. The deadline twist reduces the limit from five rounds to four, leaving two rounds after the twist. The model can reach a valid agreement or walk away before the twist; the program does not force it to continue for show.

The opening offers are fixed at EUR 60,000 for HR and EUR 68,000 for the candidate, to make rehearsals comparable. All salaries are fictional annual gross **base salary**. Bonuses, benefits, net pay, and market benchmarking are outside this version's rules.

Maximize the terminal and use a readable font size. The screen uses two columns when there is room and stacks them in narrower windows. Use `--plain` if your terminal does not handle refreshing well. Dialogues are not clipped to a fixed number of lines.

## Options

| Option | Behavior |
| --- | --- |
| `--offline` | Scripted rehearsal with no API calls |
| `--auto` | Automatic turns with a balanced strategy and the extra-budget twist |
| `--plain` | Scrolling output instead of clearing the screen |
| `--diagnostics` | Show tactics, tones, model, request counts, and token totals |
| `--model NAME` | Override the default model |
| `--help` | Show available options |

For a quick rehearsal:

```bash
dotnet run -- --offline --auto
```

Enter `q` at a prompt or press Ctrl+C to stop. JSON and text transcripts are written into a `transcripts` folder beneath the current working directory, using unique filenames. They include the private limits after the session for the debrief, but never the API key. Each turn records whether it came from live AI, the offline script, or an audience decision.

## Reliability choices

- Each API call receives only that role's private limit and the shared public dialogue. It does not receive the opposing limit or the opponent's private strategy.
- Strict JSON schema constrains the output shape. Local validation additionally checks amounts, required fields, accepted offer IDs, allowed actions, and dialogue length.
- Acceptance must explicitly reference the current opposing offer and its exact salary. Matching numeric offers alone do not end the negotiation.
- Each successful action consumes exactly one turn. Rejected replies and failed API calls consume none.
- Each API attempt has a 20-second timeout. Transient network/server failures and unusable outputs get at most one automatic retry. Authentication/configuration errors and refusals return directly to the recovery menu.
- On failure, the presenter can retry, switch to clearly labelled offline continuation, or end the session. Automatic mode selects the labelled offline continuation.
- Every candidate has a reachable higher-flexibility phase from their fourth turn. The offline firm strategy deliberately holds its position; the live model receives strategy guidance but its tactical decisions are generative, subject to hard salary and acceptance validation.
- The gap bar measures closure of the initial quoted gap. It is not an estimated probability of a deal or a psychological score.

The model generates dialogue and tactical decisions. The program enforces the salary and agreement rules. Structured output cannot guarantee the truth of every sentence; the prompts keep dialogue within this fictional scenario and prohibit unsupported market claims and invented compensation terms.

## Verification

The package includes a dependency-free verification harness:

```bash
dotnet run --project tests/SmokeTests.csproj
```

It checks role boundaries, explicit/stale acceptance, turn limits, flexibility timing, private-context separation, different audience strategies and twists, no-overlap scenarios, malformed replies, timeouts, refusals, authentication failures, retries, terminal layout, and transcript export. The API tests use a mock HTTP handler and make no live API calls.

The source was built and checked with .NET 10 on Linux. Live model behavior and Windows terminal rendering require rehearsal in your own environment; no live API session was used for verification.

## Official references

- [OpenAI Structured Outputs](https://developers.openai.com/api/docs/guides/structured-outputs)
- [Chat Completions API](https://developers.openai.com/api/reference/resources/chat/subresources/completions/methods/create)
- [GPT-6.1 Sol model](https://developers.openai.com/api/docs/models/gpt-6.1-sol)
