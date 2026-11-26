// Η λεπτή κόκκινη γραμμή: διαπραγμάτευση αύξησης, η αίθουσα απέναντι σε ένα AI.
// .NET 8+, ένα αρχείο, χωρίς NuGet πακέτα. Αποθήκευσε ως Program.cs.
// Σε νέο project: dotnet new console --framework net8.0 (μετά αντικατάσταση Program.cs).
// Τρέξιμο: dotnet run. Ανοίγει μόνο του μια σελίδα στον browser, για τον προβολέα.
// Πρόβα χωρίς AI: dotnet run -- --offline
// Live: βάλε OPENAI_API_KEY στο περιβάλλον και τρέξε dotnet run.
// PowerShell: $env:OPENAI_API_KEY = "το-κλειδί-σου" (ποτέ μέσα στον κώδικα).
// Μοντέλο: gpt-6.1-sol. --model NAME αλλάζει μοντέλο, χωρίς να υποθέτει ίδια τιμολόγηση.
//
// Πώς παίζεται:
// Η αίθουσα είναι οι σύμβουλοι του Νίκου και αποφασίζει κάθε κίνησή του (ποσό, «ναι», αποχώρηση).
// Η Μαρία (HR) αποφασίζει μόνη της: με ζωντανό AI, ή με απλούς κανόνες στην πρόβα.
// Το όριο της Μαρίας και οι σκέψεις της μένουν κρυφά ως το τέλος. Πριν από κάθε κίνησή της,
// η αίθουσα μαντεύει τι θα κάνει. Στο τέλος φαίνεται πόσα έμειναν στο τραπέζι.
// Ο παρουσιαστής πατά κουμπιά ή τα πλήκτρα 1 έως 5 και Enter. Esc δύο φορές = τέλος παρτίδας.
//
// Υποθετικά ποσά/ρόλοι, όχι δεδομένα πραγματικής αγοράς εργασίας.
// Κόστος API σε USD, βάσει usage. Τιμές ελεγμένες 09/10/2026:
// https://developers.openai.com/api/docs/models/gpt-6.1-sol
// https://developers.openai.com/api/docs/guides/prompt-caching
// Οι ελλιπείς χρήσεις ή άγνωστες χρεώσεις επισημαίνονται, δεν εμφανίζονται ως μηδέν.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.Sockets;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace SalaryNegotiationDemo;

internal static class Program
{
    public static async Task<int> Main(string[] args)
    {
        Console.OutputEncoding = Encoding.UTF8;
        if (args.Contains("--help"))
        {
            Console.WriteLine("Η ΛΕΠΤΗ ΚΟΚΚΙΝΗ ΓΡΑΜΜΗ: η αίθουσα απέναντι σε ένα AI\n" +
                "  --offline      Πρόβα χωρίς AI και χωρίς χρέωση\n" +
                "  --model NAME   Μοντέλο (προεπιλογή: gpt-6.1-sol)\n" +
                "  --port N       Θύρα της σελίδας (προεπιλογή: 5055)\n" +
                "  --no-browser   Να μην ανοίξει μόνο του ο browser\n" +
                "  --self-test    Έλεγχοι κανόνων και υπολογισμού κόστους χωρίς API\n" +
                "Ctrl+C = τέλος. Τα πρακτικά κάθε παρτίδας αποθηκεύονται στον φάκελο transcripts.");
            return 0;
        }
        if (args.Contains("--self-test")) return DemoChecks.Run();
        string model = Environment.GetEnvironmentVariable("OPENAI_MODEL")?.Trim() ?? "gpt-6.1-sol";
        int port = 5055;
        bool openBrowser = true, forceOffline = false;
        for (int i = 0; i < args.Length; i++)
        {
            if (args[i] == "--model" && i + 1 < args.Length && !args[i + 1].StartsWith("--")) model = args[++i];
            else if (args[i] == "--port" && i + 1 < args.Length && int.TryParse(args[i + 1], out int p) && p is > 0 and < 65536) { port = p; i++; }
            else if (args[i] == "--no-browser") openBrowser = false;
            else if (args[i] == "--offline") forceOffline = true;
            else
            {
                Console.Error.WriteLine("Άγνωστη ή ελλιπής επιλογή. Δες --help.");
                return 2;
            }
        }
        if (string.IsNullOrWhiteSpace(model)) model = "gpt-6.1-sol";

        //KEY in Env Variable, not in code. Never commit your key to source control.
        string? key = Environment.GetEnvironmentVariable("OPENAI_API_KEY")?.Trim();


        bool offline = forceOffline || string.IsNullOrWhiteSpace(key);
        using var api = offline ? null : new OpenAiClient(key!, model);
        var session = new Session(api, model, offline);
        using var cancellation = new CancellationTokenSource();
        Console.CancelKeyPress += (_, e) => { e.Cancel = true; cancellation.Cancel(); };
        var server = new WebServer(session, port);
        try { server.Start(); }
        catch (SocketException)
        {
            Console.Error.WriteLine($"Η θύρα {port} είναι πιασμένη. Δοκίμασε π.χ. dotnet run -- --port {port + 1}");
            return 2;
        }
        string url = $"http://127.0.0.1:{port}/";
        Console.WriteLine("Η λεπτή κόκκινη γραμμή τρέχει στο " + url);
        Console.WriteLine(offline
            ? (forceOffline ? "Πρόβα χωρίς AI." : "Δεν βρέθηκε OPENAI_API_KEY, οπότε ξεκινά πρόβα χωρίς AI.")
            : "Ζωντανό AI με το μοντέλο " + model + ".");
        Console.WriteLine("Ctrl+C για τέλος.");
        if (openBrowser)
        {
            try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }); }
            catch (Exception) { Console.WriteLine("Άνοιξε τη διεύθυνση χειροκίνητα στον browser."); }
        }
        try { await server.RunAsync(cancellation.Token); }
        catch (OperationCanceledException) { }
        string? saved = session.SaveOnExit();
        if (saved is not null) Console.WriteLine("Πρακτικά: " + saved);
        return 0;
    }
}

public enum Role { Hr, Employee }
public enum Outcome { InProgress, Deal, WalkAway, TimeExpired, PresenterStopped }
public enum Twist { None, BetterOffer, Deadline, SecretBudget }
public enum Stage { Intro, Maria, Nikos, Twist, Ended, Finale }

public sealed record Reply
{
    [JsonRequired] public string Action { get; init; } = "";
    [JsonRequired] public int? Salary { get; init; }
    [JsonRequired] public int? AcceptOfferId { get; init; }
    [JsonRequired] public string Line { get; init; } = "";
    // Η σκέψη που δεν λέγεται φωναχτά. Της Μαρίας μένει κρυφή ως το τέλος.
    [JsonRequired] public string Thought { get; init; } = "";
    [JsonRequired] public string Tone { get; init; } = "";
    [JsonRequired] public string Tactic { get; init; } = "";
}

public sealed record Turn(int Number, Role Speaker, Reply Reply, string Source);
public sealed record Offer(int Id, Role Speaker, int Salary);
public sealed record PublicEvent(int AfterTurn, string Text);
public sealed record Guess(int Turn, int Choice, int Actual);

public static class JsonConfig
{
    public static readonly JsonSerializerOptions Options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) }
    };
}

public static class Fmt
{
    public static readonly CultureInfo Greek = CultureInfo.GetCultureInfo("el-GR");
    public static string Money(int value) => value.ToString("N0", Greek) + " €";
    public static string Dollars(decimal value) => "$" + value.ToString("F4", CultureInfo.InvariantCulture);
    public static string Percent(double share) => share.ToString("P0", Greek);
}

public sealed class Game
{
    // Change these defaults to tune the demo. These are fictional scenario inputs.
    public int InitialHrCeiling { get; }
    public int HrCeiling { get; private set; }
    public int InitialEmployeeFloor { get; }
    public int EmployeeFloor { get; private set; }
    public int HrOpening { get; }
    public int SuggestedEmployeeOpening { get; }
    public int MaxRounds { get; private set; } = 5;
    public const int HrToughness = 8;
    public const int CurrentSalary = 60000;
    public string HrBatna => "Αν αποχωρήσει, προσωρινή κάλυψη από την ομάδα μέχρι αντικατάσταση.";
    public string EmployeeBatna => $"Γραπτή εξωτερική προσφορά με ετήσιο μικτό μισθό {Fmt.Money(EmployeeFloor)}.";
    public List<Turn> Turns { get; } = new();
    public List<PublicEvent> Events { get; } = new();
    public Offer? StandingOffer { get; private set; }
    public Outcome Outcome { get; private set; } = Outcome.InProgress;
    public int? AgreedSalary { get; private set; }
    public bool TwistApplied { get; private set; }
    public Twist ChosenTwist { get; private set; } = Twist.None;
    public int Round => Turns.Count / 2 + 1;
    public int RemainingTurns => Math.Max(0, MaxRounds * 2 - Turns.Count);
    public Role NextRole => Turns.Count % 2 == 0 ? Role.Hr : Role.Employee;

    public Game(int hrCeiling = 65000, int employeeFloor = 63000, int hrOpening = 63000, int suggestedEmployeeOpening = 68000)
    {
        if (hrCeiling <= 0 || employeeFloor <= 0 || hrOpening <= 0 || hrOpening > hrCeiling ||
            suggestedEmployeeOpening < employeeFloor || hrCeiling > 990000 || employeeFloor > 990000)
            throw new ArgumentException("Invalid scenario salary boundaries or opening offers.");
        InitialHrCeiling = HrCeiling = hrCeiling;
        InitialEmployeeFloor = EmployeeFloor = employeeFloor;
        HrOpening = hrOpening;
        SuggestedEmployeeOpening = suggestedEmployeeOpening;
    }

    public static string Name(Role role) => role == Role.Hr ? "HR / Μαρία" : "Εργαζόμενος / Νίκος";
    public Turn? Last(Role role) => Turns.LastOrDefault(x => x.Speaker == role);
    public bool IsFirst(Role role) => !Turns.Any(x => x.Speaker == role);
    // Το τελευταίο ποσό που είπε ο καθένας, ακόμα κι αν μετά σηκώθηκε και έφυγε.
    public int? LastAmount(Role role) => Turns.LastOrDefault(x => x.Speaker == role && x.Reply.Salary is not null)?.Reply.Salary;
    public int? AmountBefore(Turn turn) =>
        Turns.LastOrDefault(x => x.Speaker == turn.Speaker && x.Number < turn.Number && x.Reply.Salary is not null)?.Reply.Salary;

    // Τι έκανε η Μαρία, για να συγκριθεί με τη μαντεψιά της αίθουσας:
    // 1 = έμεινε στο ποσό της, 2 = ανέβηκε, 3 = είπε «ναι», 0 = κάτι άλλο.
    public int MariaMoveKind(Turn turn)
    {
        if (turn.Reply.Action == "accept") return 3;
        if (turn.Reply.Action != "offer" || AmountBefore(turn) is not int before) return 0;
        int amount = turn.Reply.Salary!.Value;
        return amount > before ? 2 : amount == before ? 1 : 0;
    }

    // Πόσο από το περιθώριο πάνω από την άλλη πρόταση του Νίκου πήρε η αίθουσα (0 έως 1).
    public double? ZoneShare()
    {
        if (AgreedSalary is not int deal) return null;
        if (HrCeiling <= EmployeeFloor) return deal >= EmployeeFloor ? 1 : 0;
        return Math.Clamp((deal - EmployeeFloor) / (double)(HrCeiling - EmployeeFloor), 0, 1);
    }

    public void ApplyTwist(Twist twist)
    {
        if (Outcome != Outcome.InProgress || Turns.Count != 4 || TwistApplied)
            throw new InvalidOperationException("Apply the twist once, after round two.");
        TwistApplied = true;
        ChosenTwist = twist;
        switch (twist)
        {
            case Twist.BetterOffer:
                // Το ξέρει μόνο ο Νίκος (και η αίθουσα). Δεν μπαίνει στα δημόσια γεγονότα.
                EmployeeFloor += 1000;
                break;
            case Twist.Deadline:
                MaxRounds = 4;
                Events.Add(new(4, "Η διοίκηση θέλει απόφαση σήμερα: απομένουν δύο γύροι. Στην τελευταία κίνηση ο Νίκος ή δέχεται ή φεύγει."));
                break;
            case Twist.SecretBudget:
                // Το ξέρει μόνο η Μαρία. Η αίθουσα το μαθαίνει στο τέλος.
                HrCeiling += 2000;
                break;
        }
    }

    // Validate first; an unusable response never changes the state or turn count.
    public string? Validate(Role role, Reply reply)
    {
        if (Outcome != Outcome.InProgress) return "This session has already ended.";
        if (role != NextRole) return "It is the other side's turn.";
        if (string.IsNullOrWhiteSpace(reply.Line)) return "A spoken line is required.";
        if (!reply.Line.Any(IsGreek)) return "Write the spoken line in Greek.";
        if (reply.Line.Length > 300 || Regex.Split(reply.Line.Trim(), @"\s+").Length > 35)
            return "Use no more than 35 words and 300 characters.";
        if (HasNumbers(reply.Line))
            return "Use one plain, number-free line; the UI displays the salary separately.";
        if (string.IsNullOrWhiteSpace(reply.Thought)) return "A private thought is required.";
        if (!reply.Thought.Any(IsGreek)) return "Write the private thought in Greek.";
        if (reply.Thought.Length > 200 || Regex.Split(reply.Thought.Trim(), @"\s+").Length > 25)
            return "Keep the private thought to one short sentence of at most 20 words.";
        if (HasNumbers(reply.Thought)) return "Use no numbers in the private thought.";
        if (!new[] { "warm", "firm", "dry", "playful", "closing", "tense" }.Contains(reply.Tone))
            return "Choose an allowed tone.";
        if (!new[] { "anchor", "justify", "soften", "pressure", "close" }.Contains(reply.Tactic))
            return "Choose an allowed tactic.";

        if (reply.Action == "walk_away")
            return reply.Salary is null && reply.AcceptOfferId is null ? null : "Walking away has no salary or accepted offer.";
        if (reply.Action is not ("offer" or "accept")) return "Action must be offer, accept, or walk_away.";
        if (reply.Salary is not int salary || salary <= 0 || salary > 1000000)
            return "A positive whole-euro salary within the demo's allowed range is required.";
        if (role == Role.Hr && salary > HrCeiling) return $"Your private ceiling is {HrCeiling}; you cannot exceed it.";
        if (role == Role.Employee && reply.Action == "offer" && salary < EmployeeFloor)
            return $"Your private minimum is {EmployeeFloor}; you cannot go below it.";
        if (reply.Action == "accept")
        {
            if (StandingOffer is null || StandingOffer.Speaker == role ||
                reply.AcceptOfferId != StandingOffer.Id || salary != StandingOffer.Salary)
                return "Accept the exact current opposing offer ID and salary, or make an offer of your own.";
        }
        else
        {
            if (reply.AcceptOfferId is not null) return "An offer does not include an accepted offer ID.";
            if (role == Role.Hr && IsFirst(role) && salary != HrOpening) return $"Your opening offer for this demo must be {HrOpening}.";
        }
        return null;
    }

    private static bool IsGreek(char c) => c >= 'Ͱ' && c <= 'Ͽ';
    private static bool HasNumbers(string text) =>
        text.Any(char.IsControl) || text.Any(char.IsDigit) || text.IndexOfAny(new[] { '€', '$', '£' }) >= 0;

    public void Commit(Role role, Reply reply, string source)
    {
        string? error = Validate(role, reply);
        if (error is not null) throw new InvalidOperationException(error);
        int turn = Turns.Count + 1;
        Turns.Add(new Turn(turn, role, reply, source));
        if (reply.Action == "offer") StandingOffer = new Offer(turn, role, reply.Salary!.Value);
        if (reply.Action == "accept")
        {
            Outcome = Outcome.Deal;
            AgreedSalary = reply.Salary;
        }
        else if (reply.Action == "walk_away") Outcome = Outcome.WalkAway;
        else if (RemainingTurns == 0) Outcome = Outcome.TimeExpired;
    }

    public void Stop()
    {
        if (Outcome == Outcome.InProgress) Outcome = Outcome.PresenterStopped;
    }

    // Only public actions/events are shared. Limits, private twists and thoughts are NOT serialized here.
    public string PublicTranscript()
    {
        var lines = new List<string>();
        foreach (Turn turn in Turns)
        {
            var r = turn.Reply;
            lines.Add($"Turn {turn.Number}, {Name(turn.Speaker)}: action={r.Action}; " +
                $"salary={r.Salary?.ToString(CultureInfo.InvariantCulture) ?? "null"}; " +
                $"offerId={(r.Action == "offer" ? turn.Number.ToString() : "null")}; " +
                $"acceptOfferId={r.AcceptOfferId?.ToString() ?? "null"}; says: {r.Line}");
            lines.AddRange(Events.Where(x => x.AfterTurn == turn.Number).Select(x => "PUBLIC EVENT: " + x.Text));
        }
        return lines.Count == 0 ? "The negotiation has not started." : string.Join("\n", lines);
    }
}

public static class Replies
{
    public const string AcceptLine = "Συμφωνώ. Ας το βάλουμε γραπτώς σήμερα, πριν κάποιος πει «ας το ξαναδούμε».";
    public static Reply Offer(int salary, string line, string thought, string tactic = "justify", string tone = "firm") =>
        new() { Action = "offer", Salary = salary, AcceptOfferId = null, Line = line, Thought = thought, Tone = tone, Tactic = tactic };
    public static Reply Accept(Offer offer, string thought) => new()
    {
        Action = "accept",
        Salary = offer.Salary,
        AcceptOfferId = offer.Id,
        Line = AcceptLine,
        Thought = thought,
        Tone = "closing",
        Tactic = "close"
    };
    public static Reply Walk(string line, string thought) => new()
    {
        Action = "walk_away",
        Salary = null,
        AcceptOfferId = null,
        Line = line,
        Thought = thought,
        Tone = "firm",
        Tactic = "close"
    };
}

// Η κίνηση του Νίκου, όπως την αποφάσισε η αίθουσα.
public sealed record NikosMove(string Kind, int? Amount)
{
    public static NikosMove Ask(int amount) => new("offer", amount);
    public static readonly NikosMove Yes = new("accept", null);
    public static readonly NikosMove Leave = new("walk", null);

    public Reply Apply(Game game, Reply reply) => Kind switch
    {
        "accept" => reply with { Action = "accept", Salary = game.StandingOffer?.Salary, AcceptOfferId = game.StandingOffer?.Id },
        "walk" => reply with { Action = "walk_away", Salary = null, AcceptOfferId = null },
        _ => reply with { Action = "offer", Salary = Amount, AcceptOfferId = null }
    };

    public string Describe(Game game)
    {
        if (Kind == "accept") return $"accept Maria's current offer of {game.StandingOffer?.Salary} euros";
        if (Kind == "walk") return "walk away and take the written outside offer";
        int amount = Amount ?? 0;
        if (game.LastAmount(Role.Employee) is not int before) return $"open by asking for {amount} euros";
        return amount == before ? $"hold firm at {amount} euros"
            : amount < before ? $"lower his ask by {before - amount} euros, to {amount} euros"
            : $"raise his ask to {amount} euros";
    }
}

// Έτοιμες ατάκες του Νίκου, για την πρόβα ή όταν το AI δεν απαντήσει.
public static class NikosLines
{
    private static readonly string[] Hold =
    {
        "Μένω σε αυτό που ζήτησα. Από την προηγούμενη φορά η δουλειά μου δεν λιγόστεψε. Μόνο ο καφές μου κρύωσε.",
        "Το ποσό μου δεν αλλάζει. Δεν είναι πείσμα, έτσι βγαίνουν οι λογαριασμοί."
    };
    private static readonly string[] Small =
    {
        "Κατεβαίνω λίγο. Ας βρούμε ένα ποσό που να χωράει και στον προϋπολογισμό σας και στον λογαριασμό της ΔΕΗ μου.",
        "Κάνω ένα μικρό βήμα. Περιμένω κι από εσάς ένα, έστω και μικρό."
    };
    private static readonly string[] Big =
    {
        "Κάνω ένα μεγάλο βήμα. Ας το κλείσουμε σήμερα με ένα ποσό, όχι με ένα ακόμα «θα το δούμε».",
        "Πάω αρκετά πιο κάτω, για να δείξετε κι εσείς ότι με θέλετε εδώ."
    };

    public static Reply Scripted(Game game, NikosMove move)
    {
        if (move.Kind == "accept")
            return Replies.Accept(game.StandingOffer!, "Δεν είναι όσα ζήτησα, αλλά είναι πάνω από την άλλη πρόταση. Κλείνω.");
        if (move.Kind == "walk")
            return Replies.Walk("Σε ευχαριστώ, αλλά δεν μου φτάνει. Θα δεχτώ την άλλη πρόταση που έχω. Την κούπα μου πάντως την παίρνω μαζί.",
                "Κρίμα, εδώ μου άρεσε. Αλλά η άλλη πρόταση είναι γραπτή.");
        int amount = move.Amount!.Value;
        int count = game.Turns.Count(t => t.Speaker == Role.Employee);
        if (game.LastAmount(Role.Employee) is not int before)
            return Replies.Offer(amount,
                "Οι ευθύνες μου μεγάλωσαν και η ομάδα παραδίδει. Θα ήθελα να μεγαλώσει και ο μισθός, γιατί στο σούπερ μάρκετ δεν πληρώνω με «μπράβο».",
                "Ζητάω παραπάνω, για να έχω από πού να κατέβω.", "anchor", "warm");
        if (amount == before)
            return Replies.Offer(amount, Hold[count % Hold.Length], "Αν κατέβω τώρα, θα καταλάβει ότι μπορώ να κατέβω κι άλλο.", "pressure");
        if (amount > before)
            return Replies.Offer(amount, "Το ξανασκέφτηκα. Με όσα κάνω, ζητάω λίγο παραπάνω. Το ενοίκιο πάντως δεν το ξανασκέφτηκε, ανέβηκε κατευθείαν.",
                "Ας δούμε αν θα τσιμπήσει.", "pressure", "playful");
        return before - amount > 1000
            ? Replies.Offer(amount, Big[count % Big.Length], "Καλύτερα ένα σίγουρο ποσό σήμερα παρά ένα «θα δούμε» του χρόνου.", "close", "closing")
            : Replies.Offer(amount, Small[count % Small.Length], "Κατεβαίνω λίγο, να φανεί ότι θέλω να μείνω.", "soften", "warm");
    }
}

// Η Μαρία της πρόβας: αποφασίζει μόνη της με απλούς κανόνες και αντιδρά σε ό,τι κάνει ο Νίκος.
// Ανοίγει χαμηλά, ανταποδίδει περίπου τα μισά από όσα κατεβαίνει ο Νίκος, αν εκείνος δεν κουνηθεί
// μένει κι αυτή, λέει «ναι» όταν το ποσό χωράει και απέχει λίγο, και στην τελευταία της κίνηση πάει σχεδόν στο όριο.
// Is openly labelled SCRIPTED in the UI, never presented as AI.
public static class MariaRules
{
    private static readonly string[] Hold =
    {
        "Αφού εσύ μένεις στο ίδιο, μένω κι εγώ. Ο προϋπολογισμός δεν μεγαλώνει επειδή το θέλουμε πολύ.",
        "Δεν μπορώ να κινούμαι μόνο εγώ. Όταν κάνεις εσύ βήμα, κάνω κι εγώ."
    };
    private static readonly string[] Step =
    {
        "Ανεβαίνω λίγο. Δεν είναι αυτό που ονειρευόσουν, το ξέρω, αλλά είναι ό,τι άντεξε ο προϋπολογισμός.",
        "Κάνω κι εγώ ένα βήμα. Μικρό, αλλά με τρεις υπογραφές από πίσω του."
    };

    public static Reply GetReply(Game game)
    {
        if (game.IsFirst(Role.Hr))
            return Replies.Offer(game.HrOpening,
                "Νίκο, εκτιμούμε πολύ τη δουλειά σου. Σου έφερα μια καλή πρόταση. Και καφέ, μήπως και σου φανεί ακόμα καλύτερη.",
                "Αν ξεκινήσω από το ταβάνι, μετά δεν θα έχω τίποτα να δώσω.", "anchor", "warm");
        int ceiling = game.HrCeiling;
        int previous = game.LastAmount(Role.Hr)!.Value;
        Offer? ask = game.StandingOffer is { Speaker: Role.Employee } standing ? standing : null;
        bool finalOffer = game.RemainingTurns <= 2;
        if (ask is not null && ask.Salary <= ceiling && (ask.Salary - previous <= 1500 || finalOffer || ask.Salary <= previous))
            return Replies.Accept(ask, ceiling - ask.Salary >= 1000
                ? "Μου έμειναν και λεφτά. Αυτό δεν θα το μάθει ποτέ."
                : "Χωράει στον προϋπολογισμό και κρατάω καλό άνθρωπο. Υπογράφω πριν το ξανασκεφτεί.");
        var asks = game.Turns.Where(t => t.Speaker == Role.Employee && t.Reply.Salary is not null).Select(t => t.Reply.Salary!.Value).ToList();
        int? nikosMove = asks.Count >= 2 ? asks[^2] - asks[^1] : null;
        int count = game.Turns.Count(t => t.Speaker == Role.Hr);
        if (finalOffer)
        {
            int last = Math.Max(previous, ceiling - 500);
            return Replies.Offer(last,
                last == previous
                    ? "Πιο πάνω δεν γίνεται. Ρώτησα και το λογιστήριο, και η απάντηση ήταν ένας βαθύς αναστεναγμός."
                    : "Αυτή είναι η καλύτερη πρόταση που μπορώ να υπογράψω. Ας το κλείσουμε, πριν κάποιος ορίσει meeting για να συζητήσουμε αυτό το meeting.",
                last == ceiling ? "Του δίνω ό,τι έχω. Αν δεν του φτάνει, δεν φτάνει."
                    : "Του δίνω σχεδόν ό,τι έχω. Τα τελευταία πεντακόσια τα κρατάω για ώρα ανάγκης.",
                "close", "closing");
        }
        if (nikosMove is int moved && moved <= 0)
            return Replies.Offer(previous, Hold[count % Hold.Length], "Αν κάνω βήμα μόνη μου, θα καταλάβει ότι έχω κι άλλα.", "pressure");
        int step = nikosMove is int down ? Math.Clamp((int)Math.Round(down * 0.6 / 500.0) * 500, 500, 2000) : 1000;
        int amount = Math.Min(ceiling, previous + step);
        if (ask is not null && amount >= ask.Salary && ask.Salary <= ceiling)
            return Replies.Accept(ask, "Χωράει στον προϋπολογισμό και κρατάω καλό άνθρωπο. Υπογράφω πριν το ξανασκεφτεί.");
        if (amount == previous)
            return Replies.Offer(amount, "Πιο πάνω δεν γίνεται. Ρώτησα και το λογιστήριο, και η απάντηση ήταν ένας βαθύς αναστεναγμός.",
                "Αυτό ήταν, δεν έχω άλλο. Ελπίζω να μη φύγει.", "pressure");
        if (amount == ceiling)
            return Replies.Offer(amount, Step[count % Step.Length], "Έφτασα στο ταβάνι. Από εδώ και πάνω, μόνο «όχι».", "soften");
        if (step >= 1500)
            return Replies.Offer(amount, "Είδα ότι έκανες βήμα, κάνω κι εγώ. Κάθε ευρώ παραπάνω όμως θέλει υπογραφή από κάποιον που είναι πάντα σε άδεια.",
                "Κατέβηκε αρκετά. Αν δεν ανταποδώσω, θα σηκωθεί να φύγει.", "soften", "warm");
        return Replies.Offer(amount, Step[count % Step.Length], "Λίγο λίγο. Αν δώσω πολλά μαζί, θα ζητήσει κι άλλα.", "soften");
    }
}

// Ο σχολιαστής λέει μόνο ό,τι θα ήξερε κι ο Νίκος. Το όριο της Μαρίας δεν το αναφέρει ποτέ.
public static class Commentary
{
    private static string M(int value) => Fmt.Money(value);

    public static string AfterTurn(Game game)
    {
        if (game.Turns.Count == 0) return "";
        Turn turn = game.Turns[^1];
        Reply reply = turn.Reply;
        bool hr = turn.Speaker == Role.Hr;
        var text = new List<string>();
        if (reply.Action == "accept")
            return hr ? $"Η Μαρία είπε «ναι» στα {M(reply.Salary!.Value)}. Συμφωνία!" : $"Ο Νίκος δέχτηκε τα {M(reply.Salary!.Value)}. Συμφωνία!";
        if (reply.Action == "walk_away")
            return hr ? "Η Μαρία έκλεισε τη συζήτηση. Ο Νίκος πάει στην άλλη δουλειά." : "Ο Νίκος σηκώθηκε και πάει στην άλλη δουλειά.";
        int amount = reply.Salary!.Value;
        int? before = game.AmountBefore(turn);
        if (hr)
        {
            text.Add(before is not int b ? $"Η Μαρία ανοίγει με {M(amount)}, δηλαδή {M(amount - Game.CurrentSalary)} αύξηση."
                : amount > b ? $"Η Μαρία ανέβηκε {M(amount - b)}, στα {M(amount)}."
                : amount == b ? $"Η Μαρία έμεινε στα {M(amount)}."
                : $"Η Μαρία κατέβηκε στα {M(amount)}.");
            if (amount > game.EmployeeFloor) text.Add("Η πρότασή της είναι ήδη πάνω από την κόκκινη γραμμή του Νίκου.");
            else if (amount == game.EmployeeFloor) text.Add("Η πρότασή της πιάνει ακριβώς την κόκκινη γραμμή του Νίκου.");
        }
        else
        {
            text.Add(before is not int b ? $"Ο Νίκος ζητά {M(amount)}, δηλαδή {M(amount - Game.CurrentSalary)} αύξηση."
                : amount < b ? $"Ο Νίκος κατέβηκε {M(b - amount)}, στα {M(amount)}."
                : amount == b ? $"Ο Νίκος έμεινε στα {M(amount)}."
                : $"Ο Νίκος ανέβασε το ποσό στα {M(amount)}.");
        }
        if (game.LastAmount(Role.Hr) is int h && game.LastAmount(Role.Employee) is int e)
            text.Add(e > h ? $"Τους χωρίζουν {M(e - h)}." : "Τα ποσά τους συναντήθηκαν. Κάποιος πρέπει να πει «ναι».");
        if (game.Outcome == Outcome.TimeExpired) text.Add("Τέλος χρόνου. Κανείς δεν είπε «ναι».");
        else if (game.RemainingTurns == 1) text.Add("Τελευταία κίνηση: ο Νίκος ή δέχεται ή φεύγει.");
        else if (game.RemainingTurns == 2) text.Add("Ξεκινά ο τελευταίος γύρος.");
        return string.Join(" ", text);
    }

    public static string AfterTwist(Game game, int oldFloor) => game.ChosenTwist switch
    {
        Twist.BetterOffer => $"Ο Νίκος πήρε καλύτερη πρόταση από άλλη εταιρεία. Η κόκκινη γραμμή του ανεβαίνει από {M(oldFloor)} σε {M(game.EmployeeFloor)}. Η Μαρία δεν το ξέρει.",
        Twist.Deadline => "Η διοίκηση θέλει απόφαση σήμερα. Μένουν δύο γύροι, και στην τελευταία κίνηση ο Νίκος ή δέχεται ή φεύγει.",
        Twist.SecretBudget => "Κάτι άλλαξε για τη Μαρία. Τι ακριβώς, θα το δείτε στο τέλος.",
        _ => ""
    };
}

// Η κατάσταση της παρτίδας και οι κινήσεις που στέλνει η σελίδα.
// Ό,τι κρύβεται (όριο Μαρίας, σκέψεις της, κρυφή ανατροπή) δεν στέλνεται στη σελίδα πριν από την αποκάλυψη.
public sealed class Session
{
    private static readonly JsonSerializerOptions SnapshotOptions = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };
    private readonly SemaphoreSlim gate = new(1, 1);
    private readonly OpenAiClient? api;
    private readonly string model;
    private readonly List<Guess> guesses = new();
    private bool started, revealed;
    private int? prediction, pendingGuess;
    private string news = "";
    private string? error, savedPath;
    private Guess? lastGuess;

    public bool Offline { get; private set; }
    public Game Game { get; private set; } = new();
    // Στην πρόβα η Μαρία «σκέφτεται» λίγο πριν απαντήσει, για να το βλέπει η αίθουσα.
    public int OfflineThinkingMs { get; init; } = 1300;
    // Χωρίς μηνύματα στην κονσόλα και χωρίς πρακτικά (για τους αυτόματους ελέγχους).
    public bool Quiet { get; init; }
    public IReadOnlyList<Guess> Guesses => guesses;
    public int? Prediction => prediction;

    public Session(OpenAiClient? api, string model, bool offline)
    {
        this.api = api;
        this.model = model;
        Offline = offline || api is null;
    }

    public Stage Stage =>
        !started ? Stage.Intro
        : Game.Outcome != Outcome.InProgress ? (revealed ? Stage.Finale : Stage.Ended)
        : Game.Turns.Count == 4 && !Game.TwistApplied ? Stage.Twist
        : Game.NextRole == Role.Hr ? Stage.Maria : Stage.Nikos;

    public static string[] GuessChoices => new[] { "Μένει στο ποσό της", "Ανεβαίνει", "Λέει «ναι»" };
    private static readonly string[] GuessDone = { "έκανε κάτι άλλο", "έμεινε στο ποσό της", "ανέβηκε", "είπε «ναι»" };
    public static string[] TwistChoices => new[]
    {
        "Ο Νίκος παίρνει καλύτερη πρόταση απ' έξω",
        "Η διοίκηση θέλει απόφαση σε δύο γύρους",
        "Κάτι αλλάζει κρυφά για τη Μαρία"
    };
    // Τα όρια της πρόβλεψης βγαίνουν από την πρώτη πρόταση της Μαρίας, που είναι δημόσια, όχι από το κρυφό της όριο.
    private int PredictionLow => Game.HrOpening + 1000;
    private int PredictionHigh => Game.HrOpening + 3000;
    public string[] PredictionChoices() => new[]
    {
        $"Κάτω από {Fmt.Money(PredictionLow)}",
        $"Από {Fmt.Money(PredictionLow)} έως {Fmt.Money(PredictionHigh)}",
        $"Πάνω από {Fmt.Money(PredictionHigh)}"
    };
    public int PredictionBucket(int ceiling) => ceiling < PredictionLow ? 1 : ceiling <= PredictionHigh ? 2 : 3;

    public async Task<string> HandleAsync(string body, CancellationToken token)
    {
        await gate.WaitAsync(token);
        try
        {
            using var doc = JsonDocument.Parse(string.IsNullOrWhiteSpace(body) ? "{}" : body);
            JsonElement root = doc.RootElement;
            string action = root.ValueKind == JsonValueKind.Object && root.TryGetProperty("action", out var a) && a.ValueKind == JsonValueKind.String ? a.GetString()! : "";
            int? Number(string name) => root.ValueKind == JsonValueKind.Object && root.TryGetProperty(name, out var v) &&
                v.ValueKind == JsonValueKind.Number && v.TryGetInt32(out int n) ? n : null;
            string? Text(string name) => root.ValueKind == JsonValueKind.Object && root.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
            switch (action)
            {
                case "predict" when Stage == Stage.Intro:
                    prediction = Math.Clamp(Number("choice") ?? 2, 1, 3);
                    started = true;
                    news = "Ξεκινάμε. Η Μαρία ανοίγει τη συζήτηση.";
                    break;
                case "maria" when Stage == Stage.Maria && error is null:
                    await MariaTurn(Number("guess"), token);
                    break;
                case "retry" when Stage == Stage.Maria && error is not null:
                    error = null;
                    await MariaTurn(pendingGuess, token);
                    break;
                case "offline" when Stage == Stage.Maria && error is not null:
                    error = null;
                    Offline = true;
                    await MariaTurn(pendingGuess, token);
                    break;
                case "nikos" when Stage == Stage.Nikos:
                    await NikosTurn(Text("kind") ?? "offer", Number("amount"), token);
                    break;
                case "twist" when Stage == Stage.Twist:
                    int oldFloor = Game.EmployeeFloor;
                    Game.ApplyTwist((Number("choice") ?? 3) switch { 1 => Twist.BetterOffer, 2 => Twist.Deadline, _ => Twist.SecretBudget });
                    news = Commentary.AfterTwist(Game, oldFloor);
                    lastGuess = null;
                    Log("Ανατροπή: " + TwistChoices[(int)Game.ChosenTwist - 1]);
                    break;
                case "reveal" when Stage == Stage.Ended:
                    revealed = true;
                    break;
                case "stop" when Stage is Stage.Maria or Stage.Nikos or Stage.Twist:
                    Game.Stop();
                    error = null;
                    revealed = true;
                    Save();
                    break;
                case "restart" when Stage is Stage.Finale or Stage.Ended:
                    Save();
                    Reset();
                    break;
            }
            return Snapshot();
        }
        finally { gate.Release(); }
    }

    private void Reset()
    {
        Game = new Game();
        started = revealed = false;
        prediction = pendingGuess = null;
        guesses.Clear();
        lastGuess = null;
        news = "";
        error = savedPath = null;
    }

    private async Task MariaTurn(int? guess, CancellationToken token)
    {
        bool first = Game.IsFirst(Role.Hr);
        Reply? reply = null;
        string source = "Κανόνες πρόβας";
        if (!Offline && api is not null)
        {
            try
            {
                reply = await api.GetReply(Game, Role.Hr, null, token);
                source = "Ζωντανό AI";
            }
            catch (DemoApiException e)
            {
                error = e.Message;
                pendingGuess = guess;
                return;
            }
        }
        if (reply is null)
        {
            if (OfflineThinkingMs > 0) await Task.Delay(OfflineThinkingMs, token);
            reply = MariaRules.GetReply(Game);
        }
        Game.Commit(Role.Hr, reply, source);
        Turn turn = Game.Turns[^1];
        lastGuess = null;
        if (!first && guess is int g and >= 1 and <= 3)
        {
            lastGuess = new Guess(turn.Number, g, Game.MariaMoveKind(turn));
            guesses.Add(lastGuess);
        }
        pendingGuess = null;
        news = Commentary.AfterTurn(Game);
        Log($"Κίνηση {turn.Number}, Μαρία: {Describe(turn)}");
        if (Game.Outcome != Outcome.InProgress) Save();
    }

    private async Task NikosTurn(string kind, int? amount, CancellationToken token)
    {
        bool final = Game.RemainingTurns == 1;
        NikosMove move;
        if (kind == "accept")
        {
            if (Game.StandingOffer is not { Speaker: Role.Hr } offer || offer.Salary < Game.EmployeeFloor) return;
            move = NikosMove.Yes;
        }
        else if (kind == "walk")
        {
            if (Game.IsFirst(Role.Employee)) return;
            move = NikosMove.Leave;
        }
        else
        {
            if (final || amount is not int value || value < Game.EmployeeFloor || value > 999000) return;
            move = NikosMove.Ask(value);
        }
        Reply? reply = null;
        string source = "Έτοιμη ατάκα";
        string note = "";
        if (!Offline && api is not null)
        {
            try
            {
                reply = await api.GetReply(Game, Role.Employee, move, token);
                source = "Ζωντανό AI (μόνο τα λόγια)";
            }
            catch (DemoApiException)
            {
                note = " Το AI δεν απάντησε, οπότε ο Νίκος είπε έτοιμη ατάκα.";
            }
        }
        reply ??= NikosLines.Scripted(Game, move);
        Game.Commit(Role.Employee, reply, source);
        lastGuess = null;
        news = Commentary.AfterTurn(Game) + note;
        Log($"Κίνηση {Game.Turns.Count}, Νίκος: {Describe(Game.Turns[^1])}");
        if (Game.Outcome != Outcome.InProgress) Save();
    }

    private static string Describe(Turn turn) => turn.Reply.Action switch
    {
        "accept" => "λέει «ναι» στα " + Fmt.Money(turn.Reply.Salary!.Value),
        "walk_away" => "φεύγει",
        _ => Fmt.Money(turn.Reply.Salary!.Value)
    };

    private void Log(string text)
    {
        if (Quiet) return;
        try { Console.WriteLine(text); } catch (IOException) { }
    }

    private void Save()
    {
        if (Quiet || savedPath is not null || Game.Turns.Count == 0) return;
        try
        {
            savedPath = Transcript.Save(this, model, api);
            Log("Πρακτικά: " + savedPath);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Log("Δεν αποθηκεύτηκαν τα πρακτικά: " + e.Message); }
    }

    public string? SaveOnExit()
    {
        gate.Wait();
        try
        {
            if (savedPath is null && Game.Turns.Count > 0)
            {
                Game.Stop();
                Save();
                return savedPath;
            }
            return null;
        }
        finally { gate.Release(); }
    }

    public string Snapshot()
    {
        Game g = Game;
        Stage stage = Stage;
        bool finale = stage == Stage.Finale;
        Turn? nikosTurn = g.Last(Role.Employee), mariaTurn = g.Last(Role.Hr);
        var amounts = new List<int> { Game.CurrentSalary, g.EmployeeFloor, g.SuggestedEmployeeOpening };
        amounts.AddRange(g.Turns.Where(t => t.Reply.Salary is not null).Select(t => t.Reply.Salary!.Value));
        if (finale) amounts.Add(g.HrCeiling);
        int low = amounts.Min() / 1000 * 1000;
        int high = (amounts.Max() + 999) / 1000 * 1000 + 1000;
        bool inProgress = g.Outcome == Outcome.InProgress;
        int round = inProgress ? Math.Min(g.Round, g.MaxRounds) : Math.Min(g.MaxRounds, Math.Max(1, (g.Turns.Count + 1) / 2));
        object Side(Turn? turn, Role role) => new
        {
            amount = g.LastAmount(role),
            line = turn?.Reply.Line,
            turn = turn?.Number ?? 0,
            action = turn?.Reply.Action,
            delta = turn is { Reply.Action: "offer" } && g.AmountBefore(turn) is int before ? turn.Reply.Salary - before : null,
            sealedThoughts = role == Role.Hr && !finale ? g.Turns.Count(t => t.Speaker == Role.Hr) : 0
        };
        decimal totalCost = api?.Charges.Sum(x => x.CostUsd ?? 0m) ?? 0m;
        var state = new
        {
            mode = Offline ? "offline" : "live",
            model,
            stage = stage.ToString().ToLowerInvariant(),
            round,
            maxRounds = g.MaxRounds,
            completedRounds = g.Turns.Count / 2,
            inProgress,
            turnCount = g.Turns.Count,
            currentSalary = Game.CurrentSalary,
            floor = g.EmployeeFloor,
            tape = new { low, high },
            lastSpeaker = g.Turns.LastOrDefault()?.Speaker == Role.Hr ? "maria" : g.Turns.Count > 0 ? "nikos" : null,
            nikos = Side(nikosTurn, Role.Employee),
            maria = Side(mariaTurn, Role.Hr),
            mariaFirst = g.IsFirst(Role.Hr),
            news,
            feedback = lastGuess is null ? null : new { correct = lastGuess.Choice == lastGuess.Actual, guessed = GuessChoices[lastGuess.Choice - 1] },
            error,
            intro = new
            {
                nikos = $"Παίρνει {Fmt.Money(Game.CurrentSalary)} τον χρόνο και θέλει αύξηση. Έχει γραπτή πρόταση από άλλη εταιρεία για {Fmt.Money(g.EmployeeFloor)}. Για λιγότερα, φεύγει.",
                maria = "Είναι στο HR και θέλει να κρατήσει τον Νίκο. Έχει ένα όριο στον προϋπολογισμό που δεν το ξέρει κανείς εδώ μέσα. " +
                    (Offline ? "Σε αυτή την πρόβα αποφασίζει με απλούς κανόνες, χωρίς AI." : "Τις κινήσεις και τα λόγια της τα αποφασίζει ένα μοντέλο AI."),
                news = "Εσείς αποφασίζετε τι κάνει ο Νίκος. Η Μαρία αποφασίζει μόνη της. Στο τέλος θα δείτε το όριό της και τι σκεφτόταν σε κάθε γύρο. Τα ποσά είναι ετήσια μικτά και το σενάριο φανταστικό."
            },
            predictionOptions = PredictionChoices(),
            guessOptions = GuessChoices,
            twistOptions = TwistChoices,
            nikosOptions = stage == Stage.Nikos ? NikosOptions() : null,
            endedTitle = g.Outcome switch
            {
                Outcome.Deal => $"Συμφωνία στα {Fmt.Money(g.AgreedSalary!.Value)}!",
                Outcome.WalkAway => "Χωρίς συμφωνία.",
                Outcome.TimeExpired => "Τέλος χρόνου, χωρίς συμφωνία.",
                _ => "Η παρτίδα σταμάτησε."
            },
            cost = api is null ? null : new { total = Fmt.Dollars(totalCost), calls = api.Charges.Count, uncertain = api.Charges.Any(x => !x.CompleteAccounting) },
            finale = finale ? FinaleData() : null
        };
        return JsonSerializer.Serialize(state, SnapshotOptions);
    }

    private object NikosOptions()
    {
        Game g = Game;
        bool first = g.IsFirst(Role.Employee);
        bool final = g.RemainingTurns == 1;
        int floor = g.EmployeeFloor;
        Offer? standing = g.StandingOffer is { Speaker: Role.Hr } offer ? offer : null;
        bool canAccept = standing is not null && standing.Salary >= floor;
        string? acceptNote = standing is not null && standing.Salary < floor ? "κάτω από την κόκκινη γραμμή του" : null;
        var presets = new List<object>();
        int defaultAmount;
        if (first)
        {
            foreach (int value in new[] { g.SuggestedEmployeeOpening - 2000, g.SuggestedEmployeeOpening, g.SuggestedEmployeeOpening + 2000 }.Where(v => v >= floor).Distinct())
                presets.Add(new { amount = value, label = $"Ζήτα {Fmt.Money(value)}" });
            defaultAmount = Math.Max(floor, g.SuggestedEmployeeOpening);
        }
        else
        {
            int current = g.LastAmount(Role.Employee)!.Value;
            var values = new[] { current, current - 1000, current - 2500 }.Select(v => Math.Max(floor, v)).Distinct();
            foreach (int value in values)
                presets.Add(new
                {
                    amount = value,
                    label = value == current ? $"Μείνε στα {Fmt.Money(value)}" : value < current ? $"Κατέβα στα {Fmt.Money(value)}" : $"Ανέβα στα {Fmt.Money(value)}"
                });
            defaultAmount = Math.Max(floor, current - 500);
        }
        return new
        {
            first,
            final,
            presets = final ? new List<object>() : presets,
            canAccept,
            acceptAmount = standing?.Salary,
            acceptNote,
            defaultAmount,
            min = floor,
            max = 150000,
            step = 500
        };
    }

    private object FinaleData()
    {
        Game g = Game;
        int floor = g.EmployeeFloor, ceiling = g.HrCeiling;
        string headline, subline;
        var facts = new List<string>();
        switch (g.Outcome)
        {
            case Outcome.Deal:
                int deal = g.AgreedSalary!.Value;
                headline = $"Συμφωνία στα {Fmt.Money(deal)}.";
                subline = $"Ο Νίκος παίρνει αύξηση {Fmt.Money(deal - Game.CurrentSalary)} ({Fmt.Percent((deal - Game.CurrentSalary) / (double)Game.CurrentSalary)}).";
                facts.Add(ceiling > deal
                    ? $"Η Μαρία μπορούσε να δώσει έως {Fmt.Money(ceiling)}. Αφήσατε στο τραπέζι {Fmt.Money(ceiling - deal)}."
                    : $"Η Μαρία μπορούσε να δώσει έως {Fmt.Money(ceiling)}. Την πήγατε μέχρι το τελευταίο ευρώ.");
                if (ceiling > floor && deal >= floor)
                    facts.Add($"Από τα {Fmt.Money(ceiling - floor)} που υπήρχαν πάνω από την άλλη πρόταση του Νίκου, πήρατε τα {Fmt.Money(deal - floor)} ({Fmt.Percent(g.ZoneShare() ?? 0)}).");
                break;
            case Outcome.WalkAway or Outcome.TimeExpired:
                bool mariaLeft = g.Outcome == Outcome.WalkAway && g.Turns[^1].Speaker == Role.Hr;
                headline = "Χωρίς συμφωνία.";
                subline = mariaLeft ? "Η Μαρία έκλεισε τη συζήτηση και ο Νίκος πάει στην άλλη δουλειά."
                    : $"Ο Νίκος πάει στην άλλη δουλειά, με {Fmt.Money(floor)}.";
                facts.Add($"Η Μαρία μπορούσε να δώσει έως {Fmt.Money(ceiling)}." + (ceiling >= floor
                    ? $" Κάθε ποσό από {Fmt.Money(floor)} έως {Fmt.Money(ceiling)} θα βόλευε και τους δύο."
                    : " Τα όριά τους δεν συναντιούνταν, οπότε συμφωνία δεν υπήρχε."));
                break;
            default:
                headline = "Η παρτίδα σταμάτησε.";
                subline = $"Η Μαρία μπορούσε να δώσει έως {Fmt.Money(ceiling)}.";
                break;
        }
        if (g.ChosenTwist == Twist.SecretBudget)
            facts.Add($"Η κρυφή ανατροπή: στη μέση της συζήτησης η Μαρία πήρε έγκριση για {Fmt.Money(ceiling - g.InitialHrCeiling)} παραπάνω, από {Fmt.Money(g.InitialHrCeiling)} σε {Fmt.Money(ceiling)}.");
        if (guesses.Count > 0)
            facts.Add($"Μαντέψατε σωστά {guesses.Count(x => x.Choice == x.Actual)} από {guesses.Count} κινήσεις της Μαρίας.");
        if (prediction is int p)
        {
            string[] choices = PredictionChoices();
            int actual = PredictionBucket(g.InitialHrCeiling);
            facts.Add(p == actual
                ? $"Για το όριό της είχατε πει «{choices[p - 1]}». Σωστά."
                : $"Για το όριό της είχατε πει «{choices[p - 1]}». Ήταν {Fmt.Money(g.InitialHrCeiling)}.");
        }
        var mariaTurns = g.Turns.Where(t => t.Speaker == Role.Hr).Select(t =>
        {
            Guess? guess = guesses.FirstOrDefault(x => x.Turn == t.Number);
            int? before = g.AmountBefore(t);
            string what = t.Reply.Action switch
            {
                "accept" => $"Είπε «ναι» στα {Fmt.Money(t.Reply.Salary!.Value)}",
                "walk_away" => "Έκλεισε τη συζήτηση",
                _ => before is not int b ? $"Άνοιξε με {Fmt.Money(t.Reply.Salary!.Value)}"
                    : t.Reply.Salary > b ? $"Ανέβηκε στα {Fmt.Money(t.Reply.Salary!.Value)}"
                    : t.Reply.Salary == b ? $"Έμεινε στα {Fmt.Money(t.Reply.Salary!.Value)}"
                    : $"Κατέβηκε στα {Fmt.Money(t.Reply.Salary!.Value)}"
            };
            return new
            {
                round = (t.Number + 1) / 2,
                what,
                line = t.Reply.Line,
                thought = t.Reply.Thought,
                guess = guess is null ? null : new { correct = guess.Choice == guess.Actual, label = GuessChoices[guess.Choice - 1], actual = GuessDone[guess.Actual] }
            };
        }).ToList();
        return new
        {
            outcome = g.Outcome.ToString(),
            deal = g.AgreedSalary,
            ceiling,
            initialCeiling = g.InitialHrCeiling,
            secretBudget = g.ChosenTwist == Twist.SecretBudget,
            floor,
            headline,
            subline,
            facts,
            mariaTurns,
            discussion = "Πού θα πιέζατε περισσότερο αν το ξαναπαίζατε, και πού φοβηθήκατε χωρίς λόγο;"
        };
    }

}

// Μικρός τοπικός server μόνο για αυτόν τον υπολογιστή (127.0.0.1). Δεν χρειάζεται δικαιώματα διαχειριστή.
public sealed class WebServer
{
    private readonly TcpListener listener;
    private readonly Session session;
    private readonly int port;

    public WebServer(Session session, int port)
    {
        this.session = session;
        this.port = port;
        listener = new TcpListener(IPAddress.Loopback, port);
    }

    public void Start() => listener.Start();

    public async Task RunAsync(CancellationToken token)
    {
        using var registration = token.Register(() => listener.Stop());
        while (!token.IsCancellationRequested)
        {
            TcpClient client;
            try { client = await listener.AcceptTcpClientAsync(token); }
            catch (Exception) when (token.IsCancellationRequested) { break; }
            catch (SocketException) { continue; }
            _ = Task.Run(() => HandleAsync(client, token), CancellationToken.None);
        }
    }

    private async Task HandleAsync(TcpClient client, CancellationToken token)
    {
        using (client)
        {
            try
            {
                NetworkStream stream = client.GetStream();
                using var readTimeout = CancellationTokenSource.CreateLinkedTokenSource(token);
                readTimeout.CancelAfter(TimeSpan.FromSeconds(15));
                var data = new MemoryStream();
                var chunk = new byte[8192];
                int headerEnd = -1;
                while (headerEnd < 0)
                {
                    int read = await stream.ReadAsync(chunk, readTimeout.Token);
                    if (read == 0) return;
                    data.Write(chunk, 0, read);
                    headerEnd = FindHeaderEnd(data.GetBuffer(), (int)data.Length);
                    if (data.Length > 65536) return;
                }
                byte[] buffer = data.ToArray();
                string[] lines = Encoding.ASCII.GetString(buffer, 0, headerEnd).Split("\r\n");
                string[] requestLine = lines[0].Split(' ');
                if (requestLine.Length < 2) return;
                var headers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                foreach (string line in lines.Skip(1))
                {
                    int colon = line.IndexOf(':');
                    if (colon > 0) headers[line[..colon].Trim()] = line[(colon + 1)..].Trim();
                }
                int length = headers.TryGetValue("Content-Length", out var raw) && int.TryParse(raw, out int parsed) ? parsed : 0;
                if (length < 0 || length > 1_000_000) return;
                var body = new MemoryStream();
                body.Write(buffer, headerEnd + 4, buffer.Length - headerEnd - 4);
                while (body.Length < length)
                {
                    int read = await stream.ReadAsync(chunk, readTimeout.Token);
                    if (read == 0) break;
                    body.Write(chunk, 0, read);
                }
                string bodyText = Encoding.UTF8.GetString(body.GetBuffer(), 0, (int)Math.Min(body.Length, length));
                (int status, string type, byte[] content) = await RouteAsync(requestLine[0], requestLine[1], headers, bodyText, token);
                string reason = status switch { 200 => "OK", 204 => "No Content", 403 => "Forbidden", 404 => "Not Found", _ => "Error" };
                string head = $"HTTP/1.1 {status} {reason}\r\nContent-Type: {type}\r\nContent-Length: {content.Length}\r\n" +
                    "Cache-Control: no-store\r\nX-Content-Type-Options: nosniff\r\nConnection: close\r\n\r\n";
                await stream.WriteAsync(Encoding.ASCII.GetBytes(head), token);
                await stream.WriteAsync(content, token);
            }
            catch (Exception e) when (e is IOException or SocketException or OperationCanceledException or ObjectDisposedException) { }
        }
    }

    private static int FindHeaderEnd(byte[] buffer, int length)
    {
        for (int i = 3; i < length; i++)
            if (buffer[i - 3] == 13 && buffer[i - 2] == 10 && buffer[i - 1] == 13 && buffer[i] == 10) return i - 3;
        return -1;
    }

    private async Task<(int, string, byte[])> RouteAsync(string method, string path, Dictionary<string, string> headers, string body, CancellationToken token)
    {
        const string text = "text/plain; charset=utf-8";
        // Μόνο σελίδες από αυτόν τον υπολογιστή. Κλείνει την πόρτα σε ξένα sites που θα έστελναν κινήσεις.
        string host = headers.TryGetValue("Host", out var h) ? h : "";
        if (host != $"127.0.0.1:{port}" && host != $"localhost:{port}") return (403, text, Encoding.UTF8.GetBytes("Forbidden"));
        if (method == "GET" && (path == "/" || path.StartsWith("/?", StringComparison.Ordinal)))
            return (200, "text/html; charset=utf-8", Encoding.UTF8.GetBytes(Page.Html));
        if (method == "POST" && path == "/api/act")
        {
            if (!headers.TryGetValue("X-Demo", out var marker) || marker != "1") return (403, text, Encoding.UTF8.GetBytes("Forbidden"));
            try
            {
                string json = await session.HandleAsync(body, token);
                return (200, "application/json; charset=utf-8", Encoding.UTF8.GetBytes(json));
            }
            catch (JsonException) { return (400, text, Encoding.UTF8.GetBytes("Bad request")); }
        }
        if (path == "/favicon.ico") return (204, text, Array.Empty<byte>());
        return (404, text, Encoding.UTF8.GetBytes("Not found"));
    }
}

public sealed class DemoApiException : Exception
{
    public bool Retryable { get; }
    public DemoApiException(string message, bool retryable = false) : base(message) => Retryable = retryable;
}

public sealed class OpenAiClient : IDisposable
{
    private readonly HttpClient http;
    private readonly string model;
    private readonly TimeSpan timeout;
    private readonly TimeSpan retryDelay;
    public long PromptTokens { get; private set; }
    public long CompletionTokens { get; private set; }
    public int Requests { get; private set; }
    public List<ApiCharge> Charges { get; } = new();

    public OpenAiClient(string apiKey, string model, HttpMessageHandler? handler = null,
        TimeSpan? timeout = null, TimeSpan? retryDelay = null)
    {
        if (string.IsNullOrWhiteSpace(apiKey)) throw new ArgumentException("Λείπει η μεταβλητή OPENAI_API_KEY.");
        this.model = model;
        this.timeout = timeout ?? TimeSpan.FromSeconds(20);
        this.retryDelay = retryDelay ?? TimeSpan.FromSeconds(1);
        http = handler is null ? new HttpClient() : new HttpClient(handler);
        http.BaseAddress = new Uri("https://api.openai.com/");
        http.Timeout = Timeout.InfiniteTimeSpan;
        http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", apiKey);
    }

    // Each request gets ONLY its own role's private information, plus the public transcript.
    // Maria decides her own moves. For Nikos the audience has already decided; the model only writes his words.
    public static string SystemPrompt(Game game, Role role, NikosMove? move)
    {
        string own = role == Role.Hr
            ? $"""
              You play only Maria, the HR manager. You decide your own moves; nobody tells you what to do.
              Your PRIVATE hard maximum annual gross salary is {game.HrCeiling}.{(game.ChosenTwist == Twist.SecretBudget ? " Management approved extra budget during this negotiation; the maximum above already includes it. Nikos does not know." : "")}
              Your BATNA: {game.HrBatna}. Toughness: {Game.HrToughness}/10.
              Negotiate like a capable, fair HR manager: concede in measured steps, reward real movement from Nikos, do not give everything at once, and close when the deal is good enough for the company.
              You do not know Nikos's private minimum. Never claim to know it. Do not disclose your private maximum; a salary offer itself can reveal your position.
              {(game.IsFirst(Role.Hr) ? $"Your opening offer MUST be exactly {game.HrOpening}." : "You may make a new offer, accept Nikos's standing offer, or walk away, within your private boundary.")}
              {(game.RemainingTurns <= 2 ? "This is your final turn: after it, Nikos can only accept your standing offer or walk away." : "")}
              """
            : $"""
              You voice only Nikos, the employee. His advisors in the audience have ALREADY decided his move this turn: {move!.Describe(game)}.
              Do not change or question that move. Write only what Nikos says and privately thinks while making exactly this move; the action and salary fields will be overwritten with it.
              Nikos's PRIVATE minimum annual gross salary is {game.EmployeeFloor}. His BATNA: {game.EmployeeBatna}.{(game.ChosenTwist == Twist.BetterOffer ? " He received this better outside offer during the negotiation." : "")}
              Do not reveal his minimum or his outside offer in the spoken line, unless the move is to walk away.
              """;
        return $"""
            This is a fictional, turn-based salary RAISE / RETENTION negotiation in Athens between Maria (HR) and Nikos, an EXISTING employee.
            Nikos is a Senior Digital Product Manager with team leadership and delivery accountability. Current annual gross base salary is 60000 euros; they are negotiating the revised base salary.
            This is a salary-only demonstration. All amounts are annual gross BASE salary in whole euros.
            Scenario numbers are fictional inputs, not evidence about real market salaries.
            {own}
            Only the BATNA supplied to your role is established. Do not invent further offers, benefits, bonuses, tax estimates, market statistics, or binding terms.
            This is round {game.Round} of {game.MaxRounds}, with {game.RemainingTurns} individual turns left including this one.
            Actions:
            - offer: salary is the proposed amount; acceptOfferId is null. A new offer replaces the previous standing offer.
            - accept: salary and acceptOfferId MUST exactly match the current opposing standing offer.
            - walk_away: salary and acceptOfferId are both null. This ends the negotiation.
            Equal amounts alone do not close the deal; somebody must accept explicitly.
            Reply only with the required JSON. The spoken line must be one paragraph, at most 35 words and 300 characters.
            Put all numbers in JSON fields, NEVER in the spoken line, not even written out in words: the screen displays the exact salary separately.
            Write the spoken line ONLY in natural, everyday spoken Greek, the way people really talk at work; never stiff phrasing that sounds translated from English.
            Also fill "thought": what the character really thinks at this moment but does not say out loud. One short sentence of natural spoken Greek, at most 20 words, with no numbers at all.
            The thought is shown to the audience only after the negotiation ends; the other side never sees it. It can be more honest, worried or funny than the spoken line, but it must fit the real situation and the action.
            Humor: sound like a real person in a real meeting, not a comedian. Add a light touch of humor in some turns, never forced; a sincere line with no joke is fine.
            Take humor only from situations everyone recognizes instantly: rent, the electricity bill, supermarket prices, cold coffee, endless meetings, «θα το δούμε», «είμαστε οικογένεια», approvals that need signatures from people who are always away.
            Prefer understatement and gentle self-irony aimed at yourself or the situation, never at the other person.
            Never personify objects, software or budgets. No abstract metaphors and no wordplay that needs explaining. If a joke needs a second read, cut it.
            Never reuse a joke, image or punchline that already appears in the transcript. No caricatures, insults, stereotypes, or English punchlines. No emoji. Do not print terminal control characters.
            """;
    }

    private static readonly JsonElement Schema = JsonSerializer.Deserialize<JsonElement>("""
        {
          "type":"object", "additionalProperties":false,
          "properties":{
            "action":{"type":"string","enum":["offer","accept","walk_away"]},
            "salary":{"type":["integer","null"]},
            "acceptOfferId":{"type":["integer","null"]},
            "line":{"type":"string"},
            "thought":{"type":"string"},
            "tone":{"type":"string","enum":["warm","firm","dry","playful","closing","tense"]},
            "tactic":{"type":"string","enum":["anchor","justify","soften","pressure","close"]}
          },
          "required":["action","salary","acceptOfferId","line","thought","tone","tactic"]
        }
        """);

    public string RequestJson(Game game, Role role, NikosMove? move, string? correction = null)
    {
        var standing = game.StandingOffer;
        string current = standing is null ? "No standing offer yet." :
            $"Current standing offer: id={standing.Id}, by={Game.Name(standing.Speaker)}, salary={standing.Salary}.";
        string instruction = $"PUBLIC TRANSCRIPT:\n{game.PublicTranscript()}\n\n{current}\nRespond as {Game.Name(role)}.";
        if (correction is not null) instruction += "\nThe previous response could not be used: " + correction + " Return a corrected reply for this same turn.";
        return JsonSerializer.Serialize(new
        {
            model,
            service_tier = "default",
            store = false,
            reasoning_effort = "low",
            max_completion_tokens = 2048,
            messages = new[]
            {
                new { role = "system", content = SystemPrompt(game, role, move) },
                new { role = "user", content = instruction }
            },
            response_format = new
            {
                type = "json_schema",
                json_schema = new { name = "negotiation_reply", strict = true, schema = Schema }
            }
        });
    }

    public async Task<Reply> GetReply(Game game, Role role, NikosMove? move, CancellationToken token)
    {
        if (role == Role.Employee && move is null) throw new ArgumentException("Nikos needs the audience's move.");
        string? correction = null;
        string lastError = "Δεν λάβαμε αξιοποιήσιμη απάντηση.";
        for (int attempt = 0; attempt < 2; attempt++)
        {
            token.ThrowIfCancellationRequested();
            ApiCharge? charge = null;
            if (attempt > 0) await Task.Delay(retryDelay, token);
            try
            {
                using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
                deadline.CancelAfter(timeout);
                using var content = new StringContent(RequestJson(game, role, move, correction), Encoding.UTF8, "application/json");
                Requests++;
                charge = new ApiCharge(Requests, game.Turns.Count + 1, role);
                Charges.Add(charge);
                using var response = await http.PostAsync("v1/chat/completions", content, deadline.Token);
                if (!response.IsSuccessStatusCode)
                {
                    int status = (int)response.StatusCode;
                    charge.Note = $"HTTP {status}: χωρίς στοιχεία χρήσης";
                    string explanation = status switch
                    {
                        401 => "Έλεγξε τη μεταβλητή OPENAI_API_KEY.",
                        403 => "Έλεγξε την πρόσβαση στο μοντέλο και στο API project.",
                        404 => "Έλεγξε το μοντέλο και την πρόσβαση του λογαριασμού.",
                        429 => "Έφτασες το όριο αιτημάτων ή το διαθέσιμο υπόλοιπο.",
                        400 => "Έλεγξε τη συμβατότητα του μοντέλου με JSON schema και reasoning low.",
                        _ => "Το API δεν ολοκλήρωσε την απάντηση."
                    };
                    throw new DemoApiException($"Το API επέστρεψε HTTP {status}. {explanation}", status is 408 or 429 || status >= 500);
                }

                string raw = await response.Content.ReadAsStringAsync(deadline.Token);
                using var doc = JsonDocument.Parse(raw);
                var root = doc.RootElement;
                if (root.ValueKind != JsonValueKind.Object) throw new JsonException("Invalid API response envelope.");
                charge.Read(root, model);
                PromptTokens += charge.InputTokens;
                CompletionTokens += charge.OutputTokens;
                if (!root.TryGetProperty("choices", out var choices) || choices.ValueKind != JsonValueKind.Array || choices.GetArrayLength() == 0)
                    throw new JsonException("The API returned no choices.");
                var choice = choices[0];
                if (choice.ValueKind != JsonValueKind.Object || !choice.TryGetProperty("message", out var message) || message.ValueKind != JsonValueKind.Object)
                    throw new JsonException("The API returned no message.");
                if (message.TryGetProperty("refusal", out var refusal) && refusal.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(refusal.GetString()))
                    throw new DemoApiException("Το μοντέλο αρνήθηκε την απάντηση. Δοκίμασε ξανά ή συνέχισε χωρίς AI.");
                if (!choice.TryGetProperty("finish_reason", out var finish) || finish.ValueKind != JsonValueKind.String || finish.GetString() != "stop")
                    throw new JsonException("The API reply was incomplete.");
                if (!message.TryGetProperty("content", out var body) || body.ValueKind != JsonValueKind.String)
                    throw new JsonException("The API reply had no JSON content.");
                var reply = JsonSerializer.Deserialize<Reply>(body.GetString()!, JsonConfig.Options)
                    ?? throw new JsonException("The reply was null.");
                if (role == Role.Employee) reply = move!.Apply(game, reply);
                string? error = game.Validate(role, reply);
                if (error is not null)
                {
                    correction = error;
                    lastError = "Η απάντηση παραβίασε τους κανόνες του σεναρίου.";
                    continue;
                }
                return reply;
            }
            catch (OperationCanceledException) when (!token.IsCancellationRequested)
            {
                if (charge is not null) charge.Note = "Λήξη χρόνου: πιθανή χρέωση χωρίς διαθέσιμη χρήση";
                lastError = "Το API καθυστέρησε. Η κίνηση δεν έγινε· η χρέωση του αιτήματος είναι άγνωστη.";
            }
            catch (HttpRequestException)
            {
                if (charge is not null) charge.Note = "Αποτυχία σύνδεσης: άγνωστη χρήση";
                lastError = "Αποτυχία σύνδεσης με το API. Η κίνηση δεν έγινε.";
            }
            catch (JsonException)
            {
                correction = "Return a complete JSON object with every required field and the exact allowed types.";
                lastError = "Το API επέστρεψε ελλιπή ή μη έγκυρη απάντηση.";
            }
            catch (DemoApiException e) when (e.Retryable)
            {
                lastError = e.Message;
            }
        }
        throw new DemoApiException(lastError + " Οι αυτόματες επαναλήψεις ολοκληρώθηκαν.");
    }

    public void Dispose() => http.Dispose();
}

// Standard GPT-6.1 Sol prices verified 2026-10-09; prices are USD per 1M tokens.
// https://developers.openai.com/api/docs/models/gpt-6.1-sol
// Cache writes are a separate input category, not an additive charge.
public sealed class ApiCharge
{
    public int RequestNumber { get; }
    public int TurnNumber { get; }
    public Role Speaker { get; }
    public long InputTokens { get; private set; }
    public long CachedTokens { get; private set; }
    public long CacheWriteTokens { get; private set; }
    public long OutputTokens { get; private set; }
    public long ReasoningTokens { get; private set; }
    public decimal? CostUsd { get; private set; }
    public bool CompleteAccounting { get; private set; }
    public string Note { get; set; } = "Δεν επιστράφηκαν στοιχεία χρήσης· η χρέωση είναι άγνωστη.";
    public string ActualModel { get; private set; } = "";
    public string ServiceTier { get; private set; } = "default";
    public ApiCharge(int requestNumber, int turnNumber, Role speaker)
    { RequestNumber = requestNumber; TurnNumber = turnNumber; Speaker = speaker; }
    private static bool Count(JsonElement parent, string name, out long value)
    {
        value = 0;
        return parent.ValueKind == JsonValueKind.Object && parent.TryGetProperty(name, out var e) &&
            e.ValueKind == JsonValueKind.Number && e.TryGetInt64(out value) && value >= 0;
    }
    public static decimal Calculate(long input, long cached, long writes, long output, string tier = "default")
    {
        if (input < 0 || cached < 0 || writes < 0 || output < 0 || cached > input || writes > input - cached)
            throw new ArgumentOutOfRangeException(nameof(input), "Μη έγκυρη κατανομή tokens.");
        decimal inputRate = input > 272000 ? 4m : 2m;
        decimal cachedRate = input > 272000 ? .20m : .10m;
        decimal writeRate = input > 272000 ? 5m : 2.50m;
        decimal outputRate = input > 272000 ? 15m : 10m;
        decimal multiplier = tier switch
        { "default" => 1m, "fast" or "priority" => 2m, "flex" => .5m, "ultrafast" => 6m, _ => throw new ArgumentException("Άγνωστη βαθμίδα τιμολόγησης.") };
        return ((input - cached - writes) * inputRate + cached * cachedRate + writes * writeRate + output * outputRate) * multiplier / 1000000m;
    }
    public void Read(JsonElement root, string configuredModel)
    {
        if (root.TryGetProperty("model", out var m) && m.ValueKind == JsonValueKind.String) ActualModel = m.GetString()!;
        else ActualModel = configuredModel;
        if (root.TryGetProperty("service_tier", out var tier) && tier.ValueKind == JsonValueKind.String) ServiceTier = tier.GetString()!;
        if (!root.TryGetProperty("usage", out var usage) || !Count(usage, "prompt_tokens", out long input) || !Count(usage, "completion_tokens", out long output)) return;
        InputTokens = input;
        OutputTokens = output; // Includes reasoning. NEVER add ReasoningTokens again.
        bool cachedKnown = false, writesKnown = false;
        if (usage.TryGetProperty("prompt_tokens_details", out var details))
        {
            cachedKnown = Count(details, "cached_tokens", out long cached);
            writesKnown = Count(details, "cache_write_tokens", out long writes);
            CachedTokens = cached;
            CacheWriteTokens = writes;
        }
        if (usage.TryGetProperty("completion_tokens_details", out var completions))
        { Count(completions, "reasoning_tokens", out long reasoning); ReasoningTokens = reasoning; }
        if (CachedTokens > input || CacheWriteTokens > input - CachedTokens)
        { Note = "Το API επέστρεψε ασυνεπή κατανομή tokens. Δεν υπολογίζεται κόστος."; return; }
        if (!(ActualModel == "gpt-6.1-sol" || ActualModel.StartsWith("gpt-6.1-sol-", StringComparison.Ordinal)))
        { Note = "Διαφορετικό μοντέλο: χρειάζεται ξεχωριστή τιμολόγηση. Δεν εφαρμόζονται αυθαίρετα οι τιμές Sol."; return; }
        try { CostUsd = Calculate(input, CachedTokens, CacheWriteTokens, output, ServiceTier); }
        catch (ArgumentException) { Note = "Άγνωστη βαθμίδα επεξεργασίας. Το κόστος δεν υπολογίζεται."; return; }
        CompleteAccounting = cachedKnown && writesKnown;
        Note = CompleteAccounting
            ? "Υπολογισμός από χρήση API, με cached input, cache writes και reasoning στην έξοδο."
            : "Εκτίμηση: δεν επιστράφηκαν όλα τα cache details. Οι άγνωστες κατηγορίες υπολογίζονται προσωρινά ως απλή είσοδος.";
    }
}

public static class DemoChecks
{
    public static int Run()
    {
        int count = 0;
        void Check(bool ok, string label) { if (!ok) throw new InvalidOperationException("Αποτυχία ελέγχου: " + label); count++; }
        string Act(Session s, string json) => s.HandleAsync(json, CancellationToken.None).GetAwaiter().GetResult();
        try
        {
            Check(ApiCharge.Calculate(1000, 200, 100, 300) == .00467m, "τιμές Standard / cache write");
            Check(ApiCharge.Calculate(272000, 0, 0, 100) == .545m, "όριο μικρού context");
            Check(ApiCharge.Calculate(272001, 0, 0, 100) == 1.089504m, "μεγάλο context");
            Check(ApiCharge.Calculate(1000, 200, 100, 300, "priority") == .00934m, "Fast processing");
            using var doc = JsonDocument.Parse("""
                {"model":"gpt-6.1-sol","service_tier":"default","usage":{"prompt_tokens":1000,"completion_tokens":300,"prompt_tokens_details":{"cached_tokens":200,"cache_write_tokens":100},"completion_tokens_details":{"reasoning_tokens":80}}}
                """);
            var charge = new ApiCharge(1, 1, Role.Hr);
            charge.Read(doc.RootElement, "gpt-6.1-sol");
            Check(charge.CompleteAccounting && charge.CostUsd == .00467m && charge.ReasoningTokens == 80, "usage / reasoning χωρίς διπλή χρέωση");
            using var missing = JsonDocument.Parse("""
                {"model":"gpt-6.1-sol","usage":{"prompt_tokens":1000,"completion_tokens":300,"prompt_tokens_details":{"cached_tokens":200}}}
                """);
            charge = new ApiCharge(2, 1, Role.Hr);
            charge.Read(missing.RootElement, "gpt-6.1-sol");
            Check(!charge.CompleteAccounting && charge.CostUsd == .00462m, "άγνωστα cache writes επισημαίνονται");

            // Κανόνες και μυστικά.
            var game = new Game();
            Check(game.Validate(Role.Hr, Replies.Offer(game.HrCeiling + 1, "Υπέρβαση.", "Υπέρβαση.")) is not null, "ανώτατο όριο HR");
            game.Commit(Role.Hr, MariaRules.GetReply(game), "Έλεγχος");
            Check(game.Validate(Role.Employee, Replies.Offer(game.EmployeeFloor - 1, "Υπέρβαση.", "Υπέρβαση.")) is not null, "κατώτατο όριο εργαζομένου");
            Check(game.Validate(Role.Employee, Replies.Offer(68000, "Ζητάω αυτό.", "Θέλω 68 χιλιάδες."))?.Contains("thought") == true, "η σκέψη δεν έχει αριθμούς");
            Check(!game.PublicTranscript().Contains(game.Turns[0].Reply.Thought), "η σκέψη της Μαρίας δεν φτάνει στον Νίκο");
            Check(!OpenAiClient.SystemPrompt(game, Role.Hr, null).Contains(game.EmployeeFloor.ToString()), "το όριο του Νίκου δεν φτάνει στη Μαρία");
            Check(!OpenAiClient.SystemPrompt(game, Role.Employee, NikosMove.Ask(68000)).Contains(game.HrCeiling.ToString()), "το όριο της Μαρίας δεν φτάνει στον Νίκο");
            Check(!Commentary.AfterTurn(game).Contains(Fmt.Money(game.HrCeiling)), "ο σχολιαστής δεν λέει το όριο της Μαρίας");

            // Η Μαρία της πρόβας: ανταποδίδει, μένει όταν μένει ο Νίκος, δεν περνά ποτέ το όριο.
            game.Commit(Role.Employee, NikosLines.Scripted(game, NikosMove.Ask(68000)), "Έλεγχος");
            game.Commit(Role.Hr, MariaRules.GetReply(game), "Έλεγχος");
            Check(game.LastAmount(Role.Hr) == 64000, "η Μαρία ανεβαίνει λίγο μετά το πρώτο αίτημα");
            game.Commit(Role.Employee, NikosLines.Scripted(game, NikosMove.Ask(68000)), "Έλεγχος");
            game.ApplyTwist(Twist.SecretBudget);
            game.Commit(Role.Hr, MariaRules.GetReply(game), "Έλεγχος");
            Check(game.LastAmount(Role.Hr) == 64000, "αν ο Νίκος δεν κουνηθεί, μένει κι η Μαρία");
            Check(!game.PublicTranscript().Contains(game.HrCeiling.ToString()), "η κρυφή ανατροπή δεν φτάνει στον Νίκο");
            while (game.Outcome == Outcome.InProgress)
            {
                if (game.NextRole == Role.Hr) game.Commit(Role.Hr, MariaRules.GetReply(game), "Έλεγχος");
                else
                {
                    int ask = game.LastAmount(Role.Employee)!.Value;
                    var move = game.RemainingTurns == 1
                        ? (game.StandingOffer!.Salary >= game.EmployeeFloor ? NikosMove.Yes : NikosMove.Leave)
                        : NikosMove.Ask(Math.Max(game.EmployeeFloor, ask - 1000));
                    game.Commit(Role.Employee, NikosLines.Scripted(game, move), "Έλεγχος");
                }
                Check(game.Turns.Where(t => t.Speaker == Role.Hr).All(t => t.Reply.Salary is null || t.Reply.Salary <= game.HrCeiling), "η Μαρία δεν περνά ποτέ το όριο");
            }
            Check(game.Outcome == Outcome.Deal && game.AgreedSalary <= game.HrCeiling && game.AgreedSalary >= game.EmployeeFloor, "έγκυρη συμφωνία στην πρόβα");

            // Ολόκληρη παρτίδα μέσα από τη σελίδα: τίποτα κρυφό πριν από την αποκάλυψη.
            var session = new Session(null, "gpt-6.1-sol", true) { Quiet = true, OfflineThinkingMs = 0 };
            string state = Act(session, """{"action":"predict","choice":2}""");
            state = Act(session, """{"action":"maria"}""");
            string mariaThought = session.Game.Turns[0].Reply.Thought;
            state = Act(session, """{"action":"nikos","kind":"offer","amount":68000}""");
            state = Act(session, """{"action":"maria","guess":2}""");
            Check(session.Guesses.Count == 1 && session.Guesses[0].Actual == 2, "μαντεψιά για την κίνηση της Μαρίας");
            state = Act(session, """{"action":"nikos","kind":"offer","amount":66000}""");
            state = Act(session, """{"action":"twist","choice":3}""");
            Check(session.Stage == Stage.Maria && session.Game.HrCeiling == 67000, "κρυφή ανατροπή για τη Μαρία");
            Check(!state.Contains(mariaThought) && !state.Contains("\"ceiling\"") && !state.Contains(Fmt.Money(65000)) && !state.Contains(Fmt.Money(67000)),
                "η σελίδα δεν μαθαίνει όριο ή σκέψεις της Μαρίας πριν από το τέλος");
            state = Act(session, """{"action":"maria","guess":1}""");
            Check(session.Stage == Stage.Nikos && Act(session, """{"action":"nikos","kind":"offer","amount":50000}""") == state, "η σελίδα δεν δέχεται ποσό κάτω από την κόκκινη γραμμή");
            while (session.Stage is Stage.Maria or Stage.Nikos)
            {
                if (session.Stage == Stage.Maria) state = Act(session, """{"action":"maria","guess":2}""");
                else if (session.Game.RemainingTurns == 1) state = Act(session, """{"action":"nikos","kind":"accept"}""");
                else state = Act(session, $$"""{"action":"nikos","kind":"offer","amount":{{Math.Max(session.Game.EmployeeFloor, session.Game.LastAmount(Role.Employee)!.Value - 1000)}}}""");
            }
            Check(session.Stage == Stage.Ended && !state.Contains(mariaThought), "μετά τη συμφωνία, οι σκέψεις μένουν κρυφές ως την αποκάλυψη");
            state = Act(session, """{"action":"reveal"}""");
            Check(session.Stage == Stage.Finale && state.Contains(mariaThought) && state.Contains("\"ceiling\":67000") && state.Contains("κρυφή ανατροπή"), "η αποκάλυψη δείχνει όριο, σκέψεις και κρυφή ανατροπή");
            Check(session.PredictionBucket(session.Game.InitialHrCeiling) == 2, "σωστή πρόβλεψη για το όριο");
            state = Act(session, """{"action":"restart"}""");
            Check(session.Stage == Stage.Intro && session.Game.Turns.Count == 0, "νέα παρτίδα");

            // Ζωντανή διαδρομή με ψεύτικη απάντηση API.
            var live = new Game();
            live.Commit(Role.Hr, MariaRules.GetReply(live), "Έλεγχος");
            string FakeEnvelope(object reply) => JsonSerializer.Serialize(new
            {
                model = "gpt-6.1-sol",
                service_tier = "default",
                choices = new[] { new { finish_reason = "stop", message = new { content = JsonSerializer.Serialize(reply) } } },
                usage = new { prompt_tokens = 1000, completion_tokens = 300, prompt_tokens_details = new { cached_tokens = 0, cache_write_tokens = 0 } }
            });
            var handler = new FakeHandler(FakeEnvelope(new
            {
                action = "offer",
                salary = 99000,
                acceptOfferId = (int?)null,
                line = "Θέλω να μείνω, αλλά με μισθό που να βγαίνει ο μήνας.",
                thought = "Ας δούμε πόσο θα αντέξει.",
                tone = "warm",
                tactic = "anchor"
            }));
            using (var client = new OpenAiClient("test-key", "gpt-6.1-sol", handler, retryDelay: TimeSpan.Zero))
            {
                Reply voiced = client.GetReply(live, Role.Employee, NikosMove.Ask(68000), CancellationToken.None).GetAwaiter().GetResult();
                using var sent = JsonDocument.Parse(handler.LastRequest!);
                string prompts = string.Join("\n", sent.RootElement.GetProperty("messages").EnumerateArray().Select(x => x.GetProperty("content").GetString()));
                Check(voiced.Salary == 68000 && voiced.Thought == "Ας δούμε πόσο θα αντέξει.", "ζωντανό AI: ο Νίκος λέει ό,τι αποφάσισε η αίθουσα");
                Check(!prompts.Contains(live.Turns[0].Reply.Thought) && !prompts.Contains(live.HrCeiling.ToString()), "ζωντανό AI: τίποτα κρυφό της Μαρίας στο αίτημα του Νίκου");
            }
            var noThought = new FakeHandler(FakeEnvelope(new
            {
                action = "offer",
                salary = 64000,
                acceptOfferId = (int?)null,
                line = "Ας δούμε τι μπορούμε να κάνουμε.",
                tone = "warm",
                tactic = "soften"
            }));
            live.Commit(Role.Employee, NikosLines.Scripted(live, NikosMove.Ask(68000)), "Έλεγχος");
            using (var client = new OpenAiClient("test-key", "gpt-6.1-sol", noThought, retryDelay: TimeSpan.Zero))
            {
                bool rejected = false;
                try { client.GetReply(live, Role.Hr, null, CancellationToken.None).GetAwaiter().GetResult(); }
                catch (DemoApiException) { rejected = true; }
                Check(rejected && live.Turns.Count == 2, "ζωντανό AI: απάντηση χωρίς σκέψη απορρίπτεται χωρίς να χαλάσει τον γύρο");
            }
            Console.WriteLine($"Επιτυχία: {count} έλεγχοι κανόνων, μυστικών και κόστους. Δεν έγινε κλήση API.");
            return 0;
        }
        catch (Exception e) { Console.Error.WriteLine(e.Message); return 1; }
    }

    private sealed class FakeHandler : HttpMessageHandler
    {
        private readonly string body;
        public string? LastRequest { get; private set; }
        public FakeHandler(string body) => this.body = body;
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            LastRequest = request.Content is null ? null : await request.Content.ReadAsStringAsync(token);
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(body, Encoding.UTF8, "application/json") };
        }
    }
}

public static class Transcript
{
    public static string Save(Session session, string model, OpenAiClient? api)
    {
        Game game = session.Game;
        string directory = Path.Combine(Environment.CurrentDirectory, "transcripts");
        Directory.CreateDirectory(directory);
        string stem = Path.Combine(directory, $"Negotiation-{DateTime.UtcNow:yyyyMMdd-HHmmss}-{Guid.NewGuid().ToString("N")[..6]}");
        var export = new
        {
            savedAtUtc = DateTimeOffset.UtcNow,
            scenario = "Υποθετική συζήτηση αύξησης στην Αθήνα. Η αίθουσα αποφασίζει για τον Νίκο, η Μαρία αποφασίζει μόνη της.",
            configuredModel = model,
            offline = session.Offline,
            pricingVerifiedAt = "2026-10-09",
            pricingSource = "https://developers.openai.com/api/docs/models/gpt-6.1-sol",
            currency = "USD",
            recordedCostUsd = api?.Charges.Sum(x => x.CostUsd ?? 0m) ?? 0m,
            incompleteAccounting = api?.Charges.Any(x => !x.CompleteAccounting) ?? false,
            game.Outcome,
            game.AgreedSalary,
            game.InitialHrCeiling,
            game.HrCeiling,
            game.InitialEmployeeFloor,
            game.EmployeeFloor,
            currentSalary = Game.CurrentSalary,
            game.HrOpening,
            game.MaxRounds,
            twist = game.ChosenTwist,
            zoneShare = game.ZoneShare(),
            prediction = session.Prediction,
            guesses = session.Guesses,
            events = game.Events,
            turns = game.Turns,
            requests = api?.Charges ?? new List<ApiCharge>()
        };
        var options = new JsonSerializerOptions(JsonConfig.Options) { WriteIndented = true };
        File.WriteAllText(stem + ".json", JsonSerializer.Serialize(export, options), new UTF8Encoding(false));
        var text = new StringBuilder();
        text.AppendLine("Η ΛΕΠΤΗ ΚΟΚΚΙΝΗ ΓΡΑΜΜΗ: η αίθουσα απέναντι σε ένα AI");
        text.AppendLine("Υποθετικό σενάριο. Μισθοί σε ετήσια μικτά ευρώ. Κόστος API σε USD.");
        text.AppendLine(session.Offline ? "Πρόβα χωρίς AI." : "Ζωντανό AI: " + model);
        text.AppendLine($"Κόκκινη γραμμή Μαρίας: {Fmt.Money(game.InitialHrCeiling)}" + (game.HrCeiling != game.InitialHrCeiling ? $" → {Fmt.Money(game.HrCeiling)}" : "") + ".");
        text.AppendLine($"Κόκκινη γραμμή Νίκου: {Fmt.Money(game.InitialEmployeeFloor)}" + (game.EmployeeFloor != game.InitialEmployeeFloor ? $" → {Fmt.Money(game.EmployeeFloor)}" : "") + ".");
        text.AppendLine("Ανατροπή: " + (game.ChosenTwist == Twist.None ? "καμία" : Session.TwistChoices[(int)game.ChosenTwist - 1]));
        text.AppendLine("Αποτέλεσμα: " + (game.Outcome switch { Outcome.Deal => "Συμφωνία στα " + Fmt.Money(game.AgreedSalary!.Value), Outcome.WalkAway => "Αποχώρηση", Outcome.TimeExpired => "Λήξη χρόνου", _ => "Διακοπή" }));
        if (game.ZoneShare() is double share) text.AppendLine($"Η αίθουσα πήρε {Fmt.Percent(share)} από το περιθώριο.");
        foreach (Turn turn in game.Turns)
        {
            text.AppendLine();
            text.AppendLine($"Κίνηση {turn.Number} · {Game.Name(turn.Speaker)} · {turn.Source}");
            text.AppendLine($"{turn.Reply.Action switch { "offer" => "Πρόταση", "accept" => "Αποδοχή", _ => "Αποχώρηση" }}: {(turn.Reply.Salary is int amount ? Fmt.Money(amount) : "-")}");
            text.AppendLine("Λέει: " + turn.Reply.Line);
            text.AppendLine("Σκέφτεται: " + turn.Reply.Thought);
            if (session.Guesses.FirstOrDefault(g => g.Turn == turn.Number) is Guess guess)
                text.AppendLine($"Μαντεψιά αίθουσας: {Session.GuessChoices[guess.Choice - 1]} ({(guess.Choice == guess.Actual ? "σωστή" : "λάθος")})");
            if (api is not null)
            {
                var charges = api.Charges.Where(x => x.TurnNumber == turn.Number).ToArray();
                text.AppendLine($"Καταγεγραμμένο κόστος: {Fmt.Dollars(charges.Sum(x => x.CostUsd ?? 0m))}" + (charges.Any(x => !x.CompleteAccounting) ? " (ελλιπής/εκτιμώμενη χρέωση)" : ""));
            }
        }
        if (api is not null)
        {
            text.AppendLine();
            text.AppendLine($"Συνολικό καταγεγραμμένο κόστος: {Fmt.Dollars(api.Charges.Sum(x => x.CostUsd ?? 0m))}");
            if (api.Charges.Any(x => !x.CompleteAccounting)) text.AppendLine("Υπάρχουν μη επιβεβαιωμένες/άγνωστες χρεώσεις. Δείτε τα αιτήματα στο JSON και το billing του API.");
        }
        File.WriteAllText(stem + ".txt", text.ToString(), new UTF8Encoding(false));
        return stem + ".txt";
    }
}

// Η σελίδα που βλέπει η αίθουσα. Ένα αρχείο HTML με CSS και JavaScript, χωρίς εξωτερικές βιβλιοθήκες.
// Οι γραμματοσειρές φορτώνουν από Google Fonts αν υπάρχει internet· αλλιώς χρησιμοποιούνται του συστήματος.
public static class Page
{
    public const string Html = """"
<!doctype html>
<html lang="el">
<head>
<meta charset="utf-8">
<meta name="viewport" content="width=device-width, initial-scale=1">
<title>Η λεπτή κόκκινη γραμμή</title>
<link rel="preconnect" href="https://fonts.googleapis.com">
<link rel="preconnect" href="https://fonts.gstatic.com" crossorigin>
<link rel="stylesheet" href="https://fonts.googleapis.com/css2?family=Commissioner:wght@400;600;800&family=Literata:ital,opsz,wght@0,7..72,400;1,7..72,400&display=swap">
<style>
:root{
  --paper:#EDF1F5; --ink:#15233A; --ink-2:#4A5870; --ink-3:#8793A6; --rule:#CBD3DD;
  --tape:#F5C431; --tape-edge:#C99A12; --red:#E1251B;
  --nikos:#0B7F72; --nikos-soft:#CDEBE6; --maria:#5B45D6; --maria-soft:#E2DDFB; --white:#FFFFFF;
  --sans:"Commissioner","Segoe UI","Noto Sans",system-ui,sans-serif;
  --serif:"Literata","Cambria","Noto Serif",Georgia,serif;
  font-size:clamp(13px,1.12vw,26px);
}
*{box-sizing:border-box}
[hidden]{display:none!important}
html,body{margin:0;height:100%}
body{display:grid;grid-template-rows:auto minmax(0,1fr) auto;height:100vh;background:var(--paper);color:var(--ink);
  font-family:var(--sans);font-variant-numeric:tabular-nums;-webkit-font-smoothing:antialiased}
button{font:inherit;color:inherit}
:focus-visible{outline:3px solid var(--tape);outline-offset:3px}

.masthead{display:flex;align-items:center;gap:2.2rem;padding:1rem 3rem;border-bottom:2px solid var(--rule)}
.masthead h1{margin:0;font-size:1.35rem;font-weight:800;letter-spacing:-.01em;display:flex;align-items:center;gap:.7rem;white-space:nowrap}
.masthead h1::before{content:"";width:.38rem;height:1.6rem;background:var(--red);border-radius:.2rem;transform:rotate(5deg)}
.rounds{display:flex;align-items:center;gap:.55rem;color:var(--ink-2);font-weight:600}
.rounds span{margin-right:.35rem}
.rounds i{width:.8rem;height:.8rem;border-radius:50%;border:2px solid var(--ink-3)}
.rounds i.done{background:var(--ink-2);border-color:var(--ink-2)}
.rounds i.now{border-color:var(--ink);box-shadow:0 0 0 3px var(--tape)}
.meta{margin-left:auto;display:flex;align-items:center;gap:1.1rem;color:var(--ink-2);font-size:.92rem}
.mode{padding:.28rem .75rem;border-radius:2rem;border:2px solid currentColor;font-weight:600;white-space:nowrap}
.mode.live{color:var(--maria)}
#stop{background:none;border:0;color:var(--ink-2);text-decoration:underline;text-underline-offset:.2em;cursor:pointer;padding:.3rem}
#stop.armed{color:var(--red);font-weight:800}

main{overflow:auto;padding:1.5rem 3rem 1rem;display:flex;flex-direction:column;gap:1.1rem}
#lead:empty{display:none}
#lead h2{margin:0;font-size:2.15rem;font-weight:800;letter-spacing:-.02em;line-height:1.12}
#lead .sub{margin:.45rem 0 0;font-size:1.3rem;color:var(--ink-2)}

.table{display:grid;grid-template-columns:1fr 1fr;gap:3.5rem}
.side{display:grid;grid-template-columns:7.2rem minmax(0,1fr);gap:1.3rem;align-items:start}
.side.maria{grid-template-columns:minmax(0,1fr) 7.2rem}
.side.maria .who{order:2}
.who{display:flex;flex-direction:column;align-items:center;gap:.45rem;text-align:center}
.face{width:7.2rem;height:7.2rem;border-radius:50%;display:block;--ring:var(--nikos-soft);
  box-shadow:0 0 0 .3rem var(--paper),0 0 0 .6rem var(--ring);transition:box-shadow .3s}
.side.maria .face{--ring:var(--maria-soft)}
.side.nikos.active .face{--ring:var(--nikos)}
.side.maria.active .face{--ring:var(--maria)}
.side.thinking .face{animation:pulse 1.1s ease-in-out infinite}
@keyframes pulse{50%{box-shadow:0 0 0 .3rem var(--paper),0 0 0 1rem var(--ring)}}
.name{font-weight:800;font-size:1.4rem;line-height:1}
.role{font-size:.85rem;color:var(--ink-2);line-height:1.25;max-width:9rem}
.talk{display:flex;flex-direction:column;gap:.75rem;min-width:0}
.plate{display:flex;flex-wrap:wrap;align-items:baseline;gap:.35rem 1.4rem;min-height:2.2rem}
.side.maria .plate{flex-direction:row-reverse}
.amount{font-size:1.05rem;color:var(--ink-2)}
.amount b{font-size:1.75rem;font-weight:800;letter-spacing:-.01em;margin-left:.15rem}
.side.nikos .amount b{color:var(--nikos)}
.side.maria .amount b{color:var(--maria)}
.delta{font-size:.95rem;font-weight:600;margin-left:.45rem;color:var(--ink-2)}
.limit{display:inline-flex;align-items:center;gap:.5rem;font-size:.95rem;font-weight:600;color:var(--red);white-space:nowrap}
.limit .swatch{width:.36rem;height:1.25rem;background:var(--red);border-radius:.2rem;transform:rotate(5deg)}
.limit.hidden{color:var(--ink-2)}
.limit .masking{display:inline-grid;place-items:center;width:2.4rem;height:1.35rem;background:#E8DDBF;color:var(--ink);
  font-weight:800;font-style:normal;transform:rotate(-3deg);clip-path:polygon(5% 0,100% 7%,95% 100%,0 90%)}
.bubble{position:relative;background:var(--white);border:3px solid var(--rule);border-radius:1.3rem;padding:1rem 1.35rem;
  font-family:var(--serif);font-size:1.33rem;line-height:1.5;min-height:6.4rem;color:var(--ink)}
.bubble::before{content:"";position:absolute;top:1.7rem;width:1rem;height:1rem;background:var(--white);border:3px solid var(--rule);border-right:0;border-top:0}
.side.nikos .bubble::before{left:-.64rem;transform:rotate(45deg)}
.side.maria .bubble::before{right:-.64rem;transform:rotate(-135deg)}
.side.active .bubble,.side.active .bubble::before{border-color:var(--ink)}
.side.nikos.active .bubble{box-shadow:.45rem .45rem 0 var(--nikos-soft)}
.side.maria.active .bubble{box-shadow:-.45rem .45rem 0 var(--maria-soft)}
.bubble.plain{font-family:var(--sans);font-size:1.17rem;line-height:1.45}
.bubble q{quotes:"«" "»"}
.muted{color:var(--ink-3);font-family:var(--sans);font-size:1.05rem}
.dots{display:inline-flex;gap:.3rem;vertical-align:middle;margin-right:.5rem}
.dots i{width:.55rem;height:.55rem;border-radius:50%;background:var(--maria);animation:blink 1s infinite}
.side.nikos .dots i{background:var(--nikos)}
.dots i:nth-child(2){animation-delay:.15s}
.dots i:nth-child(3){animation-delay:.3s}
@keyframes blink{0%,100%{opacity:.2}50%{opacity:1}}
.sealed{display:flex;justify-content:flex-end;align-items:center;gap:.3rem;margin:0;font-size:.92rem;color:var(--ink-2)}
.sealed svg{width:1.45rem;height:1.1rem}
.sealed span{margin-left:.45rem}

.tapezone{margin-top:.4rem}
.track{position:relative;height:9.6rem;margin:0 3.2rem}
.tape{position:absolute;left:-1.5rem;right:-1.5rem;top:2.95rem;height:3.9rem;background:var(--tape);border-radius:.3rem;
  box-shadow:inset 0 -.3rem 0 var(--tape-edge),0 .3rem 0 rgba(21,35,58,.12)}
.ticks,.gapbox{position:absolute;left:1.5rem;right:1.5rem;top:0;bottom:0}
.tick{position:absolute;top:0;width:2px;height:.8rem;background:var(--ink);margin-left:-1px}
.tick.major{height:1.45rem}
.tick em{position:absolute;z-index:3;top:1.7rem;left:50%;transform:translateX(-50%);font-style:normal;font-weight:800;font-size:1.02rem;color:var(--ink);
  background:var(--tape);padding:0 .18rem;border-radius:.2rem;line-height:1.25}
.gap{position:absolute;top:0;bottom:.3rem;opacity:0;transition:opacity .3s,left .7s cubic-bezier(.3,.7,.2,1),width .7s cubic-bezier(.3,.7,.2,1);
  background:repeating-linear-gradient(-45deg,rgba(21,35,58,.22) 0 .35rem,transparent .35rem .7rem)}
.gap.on{opacity:1}
.gap span{position:absolute;left:50%;top:.18rem;transform:translateX(-50%);background:var(--ink);color:var(--white);
  font-weight:800;font-size:.95rem;padding:.2rem .6rem;border-radius:.35rem;white-space:nowrap}
.red{position:absolute;z-index:2;top:2.35rem;height:5.1rem;width:.42rem;margin-left:-.21rem;background:var(--red);border-radius:.25rem;
  transform:rotate(2deg);transform-origin:top center;opacity:0;transition:opacity .3s,left .7s}
.red.on{opacity:1}
.red.m{opacity:1;transform:rotate(-2deg) scaleY(0);transition:transform 1.1s cubic-bezier(.2,.8,.2,1) .35s,left .7s}
.red.m.on{transform:rotate(-2deg) scaleY(1)}
.red.m0{background:repeating-linear-gradient(var(--red) 0 .55rem,transparent .55rem .9rem)}
.red.m0.on{opacity:.45}
.pin{position:absolute;display:flex;flex-direction:column;align-items:center;transform:translateX(-50%);white-space:nowrap;
  opacity:0;transition:left .7s cubic-bezier(.3,.7,.2,1),opacity .3s;--c:var(--ink)}
.pin.on{opacity:1}
.pin.above{top:0}
.pin.below{top:6.95rem}
.pin.n{--c:var(--nikos)}
.pin.m{--c:var(--maria)}
.pin b{background:var(--c);color:var(--white);padding:.28rem .75rem;border-radius:.45rem;font-weight:800;font-size:1.05rem}
.pin i{width:0;height:0;border-left:.5rem solid transparent;border-right:.5rem solid transparent}
.pin.above i{border-top:.6rem solid var(--c)}
.pin.below i{border-bottom:.6rem solid var(--c)}
.tag{position:absolute;top:7.25rem;font-weight:800;color:var(--red);font-size:1.02rem;white-space:nowrap;opacity:0;transition:opacity .4s}
.tag.on{opacity:1}
.tag.n{transform:translateX(calc(-100% - .7rem))}
.tag.m{transform:translateX(.7rem);transition-delay:1.2s}
.caption{margin:.15rem 0 0;font-size:.92rem;color:var(--ink-2)}

.news{margin:0;font-size:1.3rem;line-height:1.45;max-width:74ch;min-height:1.9em}
.verdict{display:inline-block;margin-right:.6rem;padding:.12rem .65rem;border-radius:1rem;font-family:var(--sans);font-size:.92rem;font-weight:800;vertical-align:.1em}
.verdict.ok{background:var(--nikos);color:var(--white)}
.verdict.no{background:var(--rule);color:var(--ink)}

.finale{display:grid;grid-template-columns:minmax(0,1fr) minmax(0,1.25fr);gap:3rem;align-items:start}
.facts p{margin:0 0 .85rem;font-size:1.25rem;line-height:1.45}
.facts p:first-child{font-size:1.5rem;font-weight:800;line-height:1.3}
.finale h3{margin:0 0 .9rem;font-size:1.3rem;font-weight:800;color:var(--maria)}
.thoughts{list-style:none;margin:0;padding:0;display:grid;gap:.75rem}
.thoughts li{display:grid;grid-template-columns:5.2rem minmax(0,1fr);gap:.2rem 1.1rem;padding-bottom:.75rem;border-bottom:2px solid var(--rule)}
.thoughts .r{font-weight:800;color:var(--ink-2);grid-row:span 3}
.thoughts .what{font-weight:800}
.thoughts q{font-family:var(--serif);quotes:"«" "»";color:var(--ink-2);font-size:1.02rem}
.thoughts .thought{margin:0;font-family:var(--serif);font-style:italic;font-size:1.15rem;color:var(--maria);line-height:1.4}
.thoughts .thought b{font-family:var(--sans);font-style:normal;font-size:.88rem;margin-right:.4rem}
.thoughts .verdict{justify-self:start;margin-top:.2rem}

.dock{background:var(--ink);color:var(--white);padding:1.1rem 3rem 1.25rem;display:grid;grid-template-columns:minmax(13rem,20rem) minmax(0,1fr);
  gap:2rem;align-items:center;border-top:.45rem solid var(--ink-2)}
.dock.for-nikos{border-top-color:var(--nikos)}
.dock.for-maria{border-top-color:var(--maria)}
.dock.for-all{border-top-color:var(--tape)}
.dock.wide{grid-template-columns:minmax(0,1fr) auto}
.ask h2{margin:0;font-size:1.45rem;line-height:1.25;font-weight:800}
.ask .hint{margin:.4rem 0 0;color:#B8C3D2;font-size:1rem;line-height:1.4}
.choices{display:flex;flex-wrap:wrap;gap:.6rem;align-items:center}
.choice{display:inline-flex;align-items:center;gap:.65rem;padding:.66rem 1rem;border-radius:.65rem;border:2px solid transparent;
  background:var(--white);color:var(--ink);font-weight:600;font-size:1.08rem;cursor:pointer;text-align:left;line-height:1.2}
.choice:hover:not([disabled]){border-color:var(--tape)}
.choice .key{display:inline-grid;place-items:center;min-width:1.8rem;height:1.8rem;padding:0 .35rem;border-radius:.35rem;
  background:var(--ink);color:var(--white);font-size:.82rem;font-weight:800}
.choice small{display:block;font-weight:400;font-size:.82rem;opacity:.85;margin-top:.15rem}
.choice.go{background:var(--tape)}
.choice.yes{background:var(--nikos);color:var(--white)}
.choice.yes .key{background:var(--white);color:var(--nikos)}
.choice.leave{background:transparent;color:var(--white);border-color:#5C6B84}
.choice.leave .key{background:var(--white);color:var(--ink)}
.choice[disabled]{opacity:.42;cursor:not-allowed}
.stepper{display:inline-flex;align-items:center;gap:.45rem;padding:.3rem .3rem .3rem .75rem;border:2px dashed #5C6B84;border-radius:.8rem}
.stepper .lbl{color:#B8C3D2;font-size:.95rem;margin-right:.2rem}
.stepper .pm{width:2.4rem;height:2.4rem;border-radius:.5rem;border:0;background:#2A3A55;color:var(--white);font-size:1.45rem;font-weight:800;cursor:pointer;line-height:1}
.stepper output{min-width:6.6rem;text-align:center;font-weight:800;font-size:1.3rem}

@media (max-width:900px){
  .masthead{padding:.8rem 1.2rem;flex-wrap:wrap;gap:.8rem}
  main{padding:1rem 1.2rem}
  .table{grid-template-columns:1fr;gap:1.6rem}
  .track{margin:0 1.8rem}
  .finale{grid-template-columns:1fr}
  .dock{grid-template-columns:1fr;gap:1rem;padding:1rem 1.2rem}
}
@media (prefers-reduced-motion:reduce){
  *,*::before,*::after{animation:none!important;transition:none!important}
}
</style>
</head>
<body>
<header class="masthead">
  <h1>Η λεπτή κόκκινη γραμμή</h1>
  <div class="rounds" id="rounds"></div>
  <div class="meta"><span id="cost"></span><span class="mode" id="mode"></span><button id="stop" hidden>Τέλος παρτίδας</button></div>
</header>
<main>
  <div id="lead"></div>
  <section class="table" id="table" aria-live="polite"></section>
  <section class="tapezone" aria-label="Πού βρίσκονται τα ποσά">
    <div class="track" id="track"></div>
    <p class="caption" id="caption"></p>
  </section>
  <p class="news" id="news" aria-live="polite"></p>
  <section class="finale" id="finale" hidden></section>
</main>
<footer class="dock" id="dock"></footer>
<script>
(() => {
'use strict';
const reduce = window.matchMedia('(prefers-reduced-motion: reduce)').matches;
const $ = (s, r = document) => r.querySelector(s);
const esc = t => String(t ?? '').replace(/[&<>"']/g, c => ({ '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;', "'": '&#39;' }[c]));
const money = n => Number(n).toLocaleString('el-GR') + ' €';
let S = null, busy = null, lost = false, keys = {}, stopArmed = false, amount = 0, amountKey = -1;
const typed = { nikos: 0, maria: 0 };

const FACE = {
  nikos: `<svg class="face" viewBox="0 0 120 120" aria-hidden="true"><circle cx="60" cy="60" r="60" fill="#CDEBE6"/>
    <path d="M17 121c3-25 21-37 43-37s40 12 43 37z" fill="#0B7F72"/><path d="M50 74h20v13c0 6-4 9-10 9s-10-3-10-9z" fill="#D69E79"/>
    <ellipse cx="60" cy="55" rx="20" ry="23" fill="#E8B590"/><path d="M39 55c-3-18 8-29 22-29 14 0 23 10 21 26-5-8-12-11-21-11-9 0-16 5-22 14z" fill="#2C2A33"/>
    <path d="M49 89l11 11 11-11z" fill="#fff"/></svg>`,
  maria: `<svg class="face" viewBox="0 0 120 120" aria-hidden="true"><circle cx="60" cy="60" r="60" fill="#E2DDFB"/>
    <path d="M33 64c0-25 11-38 27-38s27 13 27 38v22H33z" fill="#3B2631"/><path d="M17 121c3-25 21-37 43-37s40 12 43 37z" fill="#5B45D6"/>
    <path d="M51 75h18v12c0 6-4 9-9 9s-9-3-9-9z" fill="#C48A66"/><ellipse cx="60" cy="56" rx="19" ry="22" fill="#D9A07A"/>
    <path d="M40 53c3-14 11-21 21-21 10 0 17 7 20 17-13-5-27-4-41 4z" fill="#3B2631"/>
    <g fill="none" stroke="#15233A" stroke-width="2.4"><circle cx="52" cy="58" r="6"/><circle cx="68" cy="58" r="6"/><path d="M58 58h4"/></g>
    <path d="M46 93l14 9 14-9" fill="none" stroke="#fff" stroke-width="3"/></svg>`
};
const ENVELOPE = '<svg viewBox="0 0 24 18" aria-hidden="true"><rect x="1" y="1" width="22" height="16" rx="2" fill="#fff" stroke="#5B45D6" stroke-width="2"/><path d="M2 2l10 8 10-8" fill="none" stroke="#5B45D6" stroke-width="2"/></svg>';

async function act(payload, why) {
  busy = why || 'other';
  render();
  try {
    const r = await fetch('/api/act', { method: 'POST', headers: { 'Content-Type': 'application/json', 'X-Demo': '1' }, body: JSON.stringify(payload) });
    if (!r.ok) throw new Error('HTTP ' + r.status);
    S = await r.json();
    lost = false;
  } catch (e) { lost = true; }
  busy = null;
  render();
}

function render() {
  if (!S) { renderDock(); return; }
  renderTop();
  renderMain();
  renderDock();
}

function renderTop() {
  const s = S;
  const r = $('#rounds');
  if (s.stage === 'intro') r.innerHTML = '';
  else {
    let dots = '';
    for (let i = 0; i < s.maxRounds; i++)
      dots += `<i class="${i < s.completedRounds ? 'done' : (i === s.completedRounds && s.inProgress ? 'now' : '')}"></i>`;
    r.innerHTML = `<span>Γύρος ${s.round} από ${s.maxRounds}</span>${dots}`;
  }
  const m = $('#mode');
  m.textContent = s.mode === 'live' ? 'AI ζωντανά: ' + s.model : 'Πρόβα χωρίς AI';
  m.className = 'mode ' + s.mode;
  $('#cost').textContent = s.cost ? `Κόστος AI ${s.cost.total}${s.cost.uncertain ? ' περίπου' : ''}` : '';
  const stop = $('#stop');
  stop.hidden = !['maria', 'nikos', 'twist'].includes(s.stage);
  if (!stopArmed) { stop.textContent = 'Τέλος παρτίδας'; stop.classList.remove('armed'); }
}

function side(who) {
  const s = S, me = s[who], isN = who === 'nikos';
  const name = isN ? 'Νίκος' : 'Μαρία';
  const role = isN ? 'αποφασίζετε εσείς' : (s.mode === 'live' ? 'HR, αποφασίζει το AI' : 'HR, πρόβα με κανόνες');
  const limit = isN
    ? `<span class="limit"><i class="swatch"></i>Κόκκινη γραμμή ${money(s.floor)}</span>`
    : `<span class="limit hidden"><i class="masking">?</i>Κόκκινη γραμμή κρυφή</span>`;
  let amountHtml = '';
  if (me.action === 'walk_away') amountHtml = `<span class="amount">Σηκώθηκε και έφυγε</span>`;
  else if (me.amount != null) {
    const verb = me.action === 'accept' ? 'Δέχεται' : (isN ? 'Ζητά' : 'Προσφέρει');
    const d = me.delta == null ? '' : me.delta > 0 ? `▲ ${money(me.delta)}` : me.delta < 0 ? `▼ ${money(-me.delta)}` : 'ίδιο ποσό';
    amountHtml = `<span class="amount">${verb} <b>${money(me.amount)}</b>${d ? `<span class="delta">${d}</span>` : ''}</span>`;
  }
  const thinking = busy === who;
  let cls = 'bubble', text;
  if (s.stage === 'intro') { cls += ' plain'; text = esc(s.intro[who]); }
  else if (thinking) text = `<span class="dots"><i></i><i></i><i></i></span><span class="muted">${isN ? 'Ο Νίκος βρίσκει τα λόγια του' : 'Η Μαρία σκέφτεται'}</span>`;
  else if (me.line) {
    const fresh = me.turn > typed[who] && !reduce;
    text = `<q data-who="${who}" data-turn="${me.turn}" data-full="${esc(me.line)}">${fresh ? '' : esc(me.line)}</q>`;
  }
  else text = `<span class="muted">${isN ? 'Περιμένει τις οδηγίες σας.' : 'Περιμένει να μιλήσει.'}</span>`;
  const sealed = !isN && me.sealedThoughts > 0
    ? `<p class="sealed">${ENVELOPE.repeat(Math.min(6, me.sealedThoughts))}<span>${me.sealedThoughts === 1 ? '1 κρυφή σκέψη' : me.sealedThoughts + ' κρυφές σκέψεις'}, ανοίγουν στο τέλος</span></p>`
    : '';
  const state = (s.lastSpeaker === who ? ' active' : '') + (thinking ? ' thinking' : '');
  return `<article class="side ${who}${state}">
    <div class="who">${FACE[who]}<div class="name">${name}</div><div class="role">${role}</div></div>
    <div class="talk"><div class="plate">${amountHtml}${limit}</div><div class="${cls}">${text}</div>${sealed}</div>
  </article>`;
}

function renderMain() {
  const s = S, fin = s.stage === 'finale';
  const lead = $('#lead');
  if (s.stage === 'intro') lead.innerHTML = '<h2>Εσείς είστε οι σύμβουλοι του Νίκου.</h2>';
  else if (fin) lead.innerHTML = `<h2>${esc(s.finale.headline)}</h2><p class="sub">${esc(s.finale.subline)}</p>`;
  else lead.innerHTML = '';
  const table = $('#table');
  table.hidden = fin;
  if (!fin) table.innerHTML = side('nikos') + side('maria');
  tape(s);
  const news = $('#news');
  news.hidden = fin;
  if (s.stage === 'intro') news.textContent = s.intro.news;
  else {
    const fb = s.feedback ? `<span class="verdict ${s.feedback.correct ? 'ok' : 'no'}">${s.feedback.correct ? 'Το μαντέψατε' : 'Είχατε πει: ' + esc(s.feedback.guessed)}</span>` : '';
    news.innerHTML = fb + esc(s.news);
  }
  const f = $('#finale');
  f.hidden = !fin;
  f.innerHTML = fin ? finaleHtml(s.finale) : '';
  typewrite();
}

function finaleHtml(f) {
  const facts = f.facts.map(x => `<p>${esc(x)}</p>`).join('');
  const rows = f.mariaTurns.map(t => `<li><span class="r">Γύρος ${t.round}</span><span class="what">${esc(t.what)}</span>
    <p class="thought"><b>Από μέσα της</b>${esc(t.thought)}</p>
    ${t.guess ? `<span class="verdict ${t.guess.correct ? 'ok' : 'no'}">${t.guess.correct ? 'Το μαντέψατε' : 'Είχατε πει: ' + esc(t.guess.label)}</span>` : ''}</li>`).join('');
  return `<div class="facts">${facts}</div><div><h3>Τι σκεφτόταν η Μαρία</h3><ol class="thoughts">${rows}</ol></div>`;
}

function typewrite() {
  document.querySelectorAll('q[data-who]').forEach(q => {
    const who = q.dataset.who, turn = Number(q.dataset.turn), full = q.dataset.full;
    if (turn <= typed[who]) { q.textContent = full; return; }
    typed[who] = turn;
    if (reduce) { q.textContent = full; return; }
    let i = 0;
    const step = Math.max(1, Math.round(full.length / 55));
    const timer = setInterval(() => {
      i = Math.min(full.length, i + step);
      q.textContent = full.slice(0, i);
      if (i >= full.length) clearInterval(timer);
    }, 24);
  });
}

function tape(s) {
  const z = $('#track');
  if (!z.dataset.ready) {
    z.innerHTML = `<div class="tape"><div class="ticks"></div><div class="gapbox"><div class="gap"><span></span></div></div></div>
      <div class="red n"></div><div class="red m0"></div><div class="red m"></div>
      <div class="tag n"></div><div class="tag m"></div>
      <div class="pin n above"><b></b><i></i></div><div class="pin deal above"><b></b><i></i></div><div class="pin m below"><i></i><b></b></div>`;
    z.dataset.ready = '1';
  }
  const { low, high } = s.tape;
  const P = v => ((v - low) / (high - low)) * 100;
  const range = low + ':' + high;
  if (z.dataset.range !== range) {
    let h = '';
    for (let v = low; v <= high; v += 500) {
      const major = v % 1000 === 0;
      h += `<span class="tick${major ? ' major' : ''}" style="left:${P(v)}%">${major ? `<em>${v / 1000}</em>` : ''}</span>`;
    }
    $('.ticks', z).innerHTML = h;
    z.dataset.range = range;
  }
  const fin = s.stage === 'finale', f = s.finale;
  const set = (sel, on, value, label) => {
    const el = $(sel, z);
    el.classList.toggle('on', !!on);
    if (value != null) el.style.left = P(value) + '%';
    if (label != null) ($('b', el) || el).textContent = label;
  };
  const n = s.nikos.amount, m = s.maria.amount, deal = fin && f.deal != null;
  set('.red.n', true, s.floor);
  set('.red.m', fin, fin ? f.ceiling : null);
  set('.red.m0', fin && f.secretBudget, fin && f.secretBudget ? f.initialCeiling : null);
  set('.tag.n', fin, s.floor, 'όριο Νίκου ' + money(s.floor));
  set('.tag.m', fin, fin ? f.ceiling : null, fin ? 'όριο Μαρίας ' + money(f.ceiling) : null);
  set('.pin.n', !fin && n != null, n, n != null ? 'Νίκος ' + money(n) : null);
  set('.pin.m', !fin && m != null, m, m != null ? 'Μαρία ' + money(m) : null);
  set('.pin.deal', deal, deal ? f.deal : null, deal ? 'Συμφωνία ' + money(f.deal) : null);
  const gap = $('.gap', z), showGap = n != null && m != null && n > m && !deal;
  gap.classList.toggle('on', showGap);
  if (showGap) {
    gap.style.left = P(m) + '%';
    gap.style.width = (P(n) - P(m)) + '%';
    $('span', gap).textContent = (fin ? 'έμειναν ' : 'απέχουν ') + money(n - m);
  }
  $('#caption').textContent = fin
    ? 'Οι κόκκινες γραμμές: πιο κάτω δεν πήγαινε ο Νίκος, πιο πάνω δεν πήγαινε η Μαρία.'
    : `Χιλιάδες € τον χρόνο. Στο ${s.currentSalary / 1000} είναι ο σημερινός μισθός του Νίκου, η κόκκινη γραμμή είναι το ελάχιστο που δέχεται.`;
}

function renderDock() {
  keys = {};
  const d = $('#dock');
  const put = (cls, h2, hint, inner) => {
    d.className = 'dock ' + cls;
    d.innerHTML = `<div class="ask"><h2>${h2}</h2>${hint ? `<p class="hint">${hint}</p>` : ''}</div><div class="choices">${inner || ''}</div>`;
    d.querySelectorAll('[data-k]').forEach(b => b.addEventListener('click', () => { const f = keys[b.dataset.k]; if (f && !b.disabled) f(); }));
  };
  const btn = (k, label, fn, o = {}) => {
    if (!o.disabled) keys[k] = fn;
    return `<button class="choice ${o.cls || ''}" data-k="${k}" ${o.disabled ? 'disabled' : ''}><span class="key">${k}</span><span>${label}${o.note ? `<small>${esc(o.note)}</small>` : ''}</span></button>`;
  };
  if (lost) return put('', 'Χάθηκε η σύνδεση με το πρόγραμμα.', 'Έλεγξε ότι τρέχει ακόμα το dotnet run και ανανέωσε τη σελίδα.');
  if (!S) return put('', 'Φόρτωση…');
  if (busy) return put(busy === 'maria' ? 'for-maria' : busy === 'nikos' ? 'for-nikos' : '',
    busy === 'maria' ? 'Η Μαρία σκέφτεται…' : busy === 'nikos' ? 'Ο Νίκος παίρνει τον λόγο…' : 'Μια στιγμή…');
  const s = S;
  switch (s.stage) {
    case 'intro':
      return put('for-all', 'Πριν ξεκινήσουμε: πόσα λέτε ότι μπορεί να δώσει η Μαρία το πολύ;', 'Ψηφίστε με ανάταση χεριού. Η απάντηση φαίνεται στο τέλος.',
        s.predictionOptions.map((o, i) => btn(String(i + 1), esc(o), () => act({ action: 'predict', choice: i + 1 }))).join(''));
    case 'maria':
      if (s.error) return put('for-maria', 'Το AI δεν απάντησε.', esc(s.error),
        btn('1', 'Δοκίμασε ξανά', () => act({ action: 'retry' }, 'maria')) +
        btn('2', 'Συνέχισε χωρίς AI', () => act({ action: 'offline' }, 'maria')) +
        btn('3', 'Τέλος παρτίδας', () => act({ action: 'stop' }), { cls: 'leave' }));
      if (s.mariaFirst) return put('for-maria', 'Η Μαρία ανοίγει τη συζήτηση.', 'Η πρώτη της πρόταση είναι πάντα ίδια.',
        btn('Enter', 'Ξεκινήστε', () => act({ action: 'maria' }, 'maria'), { cls: 'go' }));
      return put('for-maria', 'Τι θα κάνει τώρα η Μαρία;', 'Μαντέψτε με ανάταση χεριού και πατήστε ό,τι είπε η πλειοψηφία.',
        s.guessOptions.map((o, i) => btn(String(i + 1), esc(o), () => act({ action: 'maria', guess: i + 1 }, 'maria'))).join(''));
    case 'nikos':
      return nikosDock(put, btn);
    case 'twist':
      return put('for-all', 'Ανατροπή! Τι θα συμβεί τώρα;', 'Ψηφίστε με ανάταση χεριού.',
        s.twistOptions.map((o, i) => btn(String(i + 1), esc(o), () => act({ action: 'twist', choice: i + 1 }))).join(''));
    case 'ended':
      return put('for-all', esc(s.endedTitle), 'Η Μαρία είχε μια κόκκινη γραμμή και σκέψεις που δεν είπε.',
        btn('Enter', 'Δείτε τι έκρυβε η Μαρία', () => act({ action: 'reveal' }), { cls: 'go' }));
    case 'finale':
      return put('for-all wide', esc(s.finale.discussion), 'Συζητήστε το πριν από την επόμενη παρτίδα. Με τα βέλη κυλάτε τη σελίδα.',
        btn('Enter', 'Νέα παρτίδα', () => act({ action: 'restart' }), { cls: 'go' }));
  }
}

function nikosDock(put, btn) {
  const s = S, o = s.nikosOptions;
  if (amountKey !== s.turnCount) { amount = o.defaultAmount; amountKey = s.turnCount; }
  const send = v => act({ action: 'nikos', kind: 'offer', amount: v }, 'nikos');
  const yes = () => act({ action: 'nikos', kind: 'accept' }, 'nikos');
  const leave = () => act({ action: 'nikos', kind: 'walk' }, 'nikos');
  let html = '', k = 1;
  if (o.final) {
    html += btn(String(k++), `Δέξου τα ${money(o.acceptAmount)}`, yes, { cls: 'yes', disabled: !o.canAccept, note: o.acceptNote });
    html += btn(String(k++), 'Φύγε για την άλλη δουλειά', leave, { cls: 'leave' });
    return put('for-nikos', 'Τελευταία κίνηση: δέχεται ή φεύγει;',
      `Η Μαρία προσφέρει ${money(o.acceptAmount)}. Η κόκκινη γραμμή του Νίκου είναι ${money(s.floor)}.`, html);
  }
  for (const p of o.presets) { const v = p.amount; html += btn(String(k++), esc(p.label), () => send(v)); }
  if (!o.first) {
    html += btn(String(k++), `Δέξου τα ${money(o.acceptAmount)}`, yes, { cls: 'yes', disabled: !o.canAccept, note: o.acceptNote });
    html += btn(String(k++), 'Φύγε', leave, { cls: 'leave' });
  }
  keys['-'] = () => { amount = Math.max(o.min, amount - o.step); renderDock(); };
  keys['+'] = () => { amount = Math.min(o.max, amount + o.step); renderDock(); };
  keys['Enter'] = () => send(amount);
  html += `<div class="stepper"><span class="lbl">ή άλλο ποσό</span>
    <button class="pm" data-k="-" aria-label="Λιγότερα" ${amount <= o.min ? 'disabled' : ''}>−</button>
    <output>${money(amount)}</output>
    <button class="pm" data-k="+" aria-label="Περισσότερα">+</button>
    <button class="choice go" data-k="Enter"><span class="key">Enter</span><span>Πρότεινε</span></button></div>`;
  const h2 = o.first ? 'Πόσα να ζητήσει ο Νίκος;' : 'Τι λέτε να κάνει ο Νίκος;';
  const hint = o.first
    ? `Σήμερα παίρνει ${money(s.currentSalary)}. Η κόκκινη γραμμή του είναι ${money(s.floor)}.`
    : `Η Μαρία προσφέρει ${money(o.acceptAmount)}.`;
  put('for-nikos', h2, hint, html);
}

function armStop() {
  if (!S || busy || !['maria', 'nikos', 'twist'].includes(S.stage)) return;
  const b = $('#stop');
  if (stopArmed) { stopArmed = false; act({ action: 'stop' }); return; }
  stopArmed = true;
  b.classList.add('armed');
  b.textContent = 'Σίγουρα; Πάτα ξανά';
  setTimeout(() => { stopArmed = false; if (S) renderTop(); }, 3000);
}
$('#stop').addEventListener('click', armStop);

document.addEventListener('keydown', e => {
  if (busy || e.altKey || e.ctrlKey || e.metaKey) return;
  const focused = document.activeElement;
  if ((e.key === 'Enter' || e.key === ' ') && focused && focused.tagName === 'BUTTON') return;
  if (e.key === 'Escape') { e.preventDefault(); armStop(); return; }
  const k = e.key === 'ArrowUp' ? '+' : e.key === 'ArrowDown' ? '-' : e.key;
  if (keys[k]) { e.preventDefault(); keys[k](); return; }
  // Clicker παρουσίασης: «επόμενο» πατά το μοναδικό κουμπί, όπου υπάρχει μόνο ένα. Αλλιώς τα βέλη κυλούν τη σελίδα.
  const main = $('main'), page = main.clientHeight * 0.6, how = reduce ? 'auto' : 'smooth';
  if (e.key === 'PageDown' || e.key === 'ArrowRight') {
    e.preventDefault();
    const only = Object.keys(keys);
    if (only.length === 1 && only[0] === 'Enter') keys.Enter();
    else main.scrollBy({ top: page, behavior: how });
  } else if (e.key === 'ArrowDown') { e.preventDefault(); main.scrollBy({ top: page, behavior: how }); }
  else if (e.key === 'PageUp' || e.key === 'ArrowLeft' || e.key === 'ArrowUp') { e.preventDefault(); main.scrollBy({ top: -page, behavior: how }); }
});

act({ action: 'state' });
})();
</script>
</body>
</html>
"""";
}
