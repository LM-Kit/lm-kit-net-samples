using LMKit.Classification.Decisions;
using LMKit.Model;
using System.Diagnostics;
using System.Text;

namespace ticket_triage_with_decision_model
{
    internal class Program
    {
        // The teams a ticket can go to. A description tells the model what belongs with each team;
        // it matters most where two teams are close.
        static readonly Dictionary<string, string> TEAMS = new()
        {
            ["billing"] = "charges, refunds, invoices and payment methods",
            ["shipping"] = "deliveries, tracking and returns",
            ["technical"] = "bugs, errors and things that do not work",
            ["account"] = "sign-in, profile and subscription changes",
            ["other"] = "anything that fits none of the other teams",
        };

        // The levels of the urgency scale, lowest first.
        static readonly string[] URGENCY = ["can wait", "this week", "today", "right now"];

        // Under this confidence the ticket goes to a person instead of the team the model picked.
        const double MINIMUM_CONFIDENCE = 0.5;

        static bool _isDownloading;

        private static bool OnDownloadProgress(string path, long? contentLength, long bytesRead)
        {
            _isDownloading = true;
            if (contentLength.HasValue)
            {
                double progressPercentage = Math.Round((double)bytesRead / contentLength.Value * 100, 2);
                Console.Write($"\rDownloading model {progressPercentage:0.00}%");
            }
            else
            {
                Console.Write($"\rDownloading model {bytesRead} bytes");
            }
            return true;
        }

        private static bool OnLoadProgress(float progress)
        {
            if (_isDownloading)
            {
                Console.Clear();
                _isDownloading = false;
            }
            Console.Write($"\rLoading model {Math.Round(progress * 100)}%");
            return true;
        }

        private static LM LoadModel(string input)
        {
            string? modelId = input?.Trim() switch
            {
                "0" => "laya",
                "1" => "d3-lite",
                "2" => "d3-mini",
                "3" => "d3-flash",
                _ => null
            };

            if (modelId != null)
            {
                return LM.LoadFromModelID(modelId,
                    downloadingProgress: OnDownloadProgress,
                    loadingProgress: OnLoadProgress);
            }

            return new LM(new Uri(input!.Trim().Trim('"')),
                downloadingProgress: OnDownloadProgress,
                loadingProgress: OnLoadProgress);
        }

        static void Main(string[] args)
        {
            // Set an optional license key here if available. A free community license can be obtained from: https://lm-kit.com/products/community-edition/
            // LMKit.Licensing.LicenseManager.SetLicenseKey("");

            Console.InputEncoding = Encoding.UTF8;
            Console.OutputEncoding = Encoding.UTF8;

            Console.Clear();
            Console.WriteLine("Please select the decision model you want to use:\n");
            Console.WriteLine("0 - Convai Laya (English, runs on a CPU, about 0.5 GB)");
            Console.WriteLine("1 - vLLM D3 Lite 0.8B (requires approximately 1.5 GB of VRAM)");
            Console.WriteLine("2 - vLLM D3 Mini 4B (requires approximately 4.5 GB of VRAM)");
            Console.WriteLine("3 - vLLM D3 Flash 9B (requires approximately 8 GB of VRAM)");
            Console.Write("Other: Custom decision model URI\n\n> ");

            string? input = Console.ReadLine();
            LM model = LoadModel(string.IsNullOrWhiteSpace(input) ? "0" : input);

            if (!DecisionEngine.IsSupported(model))
            {
                Console.ForegroundColor = ConsoleColor.Red;
                Console.WriteLine("\nThis model is not a decision model: it cannot answer typed questions with probabilities.");
                Console.ResetColor();
                return;
            }

            var engine = new DecisionEngine(model);

            Console.Clear();
            Console.ForegroundColor = ConsoleColor.Blue;
            Console.WriteLine("Paste a support ticket. A decision model routes it, grades its urgency and says whether a person is needed.");
            Console.WriteLine("No text is generated: each answer is one of the options, with its probability.");
            Console.ResetColor();

            while (true)
            {
                Console.ForegroundColor = ConsoleColor.Green;
                Console.Write("\n\nTicket: ");
                Console.ResetColor();

                string? ticket = Console.ReadLine();

                if (string.IsNullOrWhiteSpace(ticket))
                {
                    break;
                }

                // One request, three questions about the same content. Each is answered on its own.
                var request = new DecisionRequest(ticket)
                    .AddQuestion("team", DecisionQuestion.Choice("Which team should handle this ticket?", TEAMS))
                    .AddQuestion("urgency", DecisionQuestion.Score("How urgent is this ticket?", URGENCY))
                    .AddQuestion("person", DecisionQuestion.YesNo("Must a person handle this ticket: a legal threat, a safety problem, or a customer asking for a person?"));

                Stopwatch sw = Stopwatch.StartNew();
                DecisionResult result = engine.Decide(request);
                sw.Stop();

                DecisionAnswer team = result.Answers["team"];
                DecisionAnswer urgency = result.Answers["urgency"];
                DecisionAnswer person = result.Answers["person"];

                Console.WriteLine();
                PrintAnswer("Team", team.Choice, team.Probabilities);
                PrintAnswer("Urgency", URGENCY[(int)Math.Round(urgency.Score)], urgency.Probabilities, key => URGENCY[int.Parse(key)]);
                Console.WriteLine($"  Needs a person: {(person.Probability >= 0.5 ? "yes" : "no")} ({person.Probability:P0})");

                // The probability is what makes the answer usable: a rule decides what happens next.
                Console.ForegroundColor = ConsoleColor.Yellow;
                if (person.Probability >= 0.5)
                {
                    Console.WriteLine("\n  -> Handed to a person.");
                }
                else if (team.Confidence < MINIMUM_CONFIDENCE)
                {
                    Console.WriteLine($"\n  -> The team is not clear (confidence {team.Confidence:P0}): a person routes this ticket.");
                }
                else
                {
                    Console.WriteLine($"\n  -> Routed to {team.Choice}.");
                }
                Console.ResetColor();

                Console.ForegroundColor = ConsoleColor.DarkGray;
                Console.WriteLine($"  {sw.Elapsed.TotalMilliseconds:0} ms, {result.InputTokenCount} prompt tokens, 0 generated");
                Console.ResetColor();
            }

            Console.WriteLine("Demo ended. Press any key to exit.");
            _ = Console.ReadKey();
        }

        private static void PrintAnswer(string label, string picked, IReadOnlyDictionary<string, double> probabilities, Func<string, string>? nameOf = null)
        {
            Console.ForegroundColor = ConsoleColor.Cyan;
            Console.WriteLine($"  {label}: {picked}");
            Console.ResetColor();

            foreach (var option in probabilities.OrderByDescending(p => p.Value))
            {
                string name = nameOf != null ? nameOf(option.Key) : option.Key;
                string bar = new string('#', (int)Math.Round(option.Value * 30));
                Console.ForegroundColor = ConsoleColor.DarkGray;
                Console.WriteLine($"    {name,-12} {option.Value,6:P1} {bar}");
                Console.ResetColor();
            }
        }
    }
}
