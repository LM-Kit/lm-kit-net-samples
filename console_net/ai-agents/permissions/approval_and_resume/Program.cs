using LMKit.Agents;
using LMKit.Agents.Runs;
using LMKit.Agents.Tools;
using LMKit.Model;
using LMKit.TextGeneration.Chat;
using System.Text;

namespace approval_and_resume
{
    internal class Program
    {
        static bool _isDownloading;

        // Runs that stop for an approval are saved here: close the program, start it again, and they
        // are still waiting.
        static readonly string RunsFolder = Path.Combine(AppContext.BaseDirectory, "runs");

        static async Task Main()
        {
            // Set your license key here, or leave it empty to run in community mode.
            // LMKit.Licensing.LicenseManager.SetLicenseKey("");

            Console.InputEncoding = Encoding.UTF8;
            Console.OutputEncoding = Encoding.UTF8;
            if (!Console.IsOutputRedirected)
            {
                Console.Clear();
            }

            WriteHeader();

            Console.WriteLine("Loading qwen3.5:4b ...");
            using LM model = LM.LoadFromModelID("qwen3.5:4b", downloadingProgress: OnDownloadProgress, loadingProgress: OnLoadProgress);
            Console.WriteLine();
            Console.WriteLine();

            var store = new FileAgentRunStore(RunsFolder);
            var refunds = new RefundTool();
            PrintMenu();

            while (true)
            {
                Write("> ", ConsoleColor.Green);
                string choice = Console.ReadLine()?.Trim().ToLowerInvariant() ?? "q";

                switch (choice)
                {
                    case "1":
                        await AskAsync(model, refunds, store);
                        break;
                    case "2":
                        await ReviewAsync(model, refunds, store);
                        break;
                    case "?":
                        PrintMenu();
                        break;
                    case "q":
                    case "quit":
                        return;
                    default:
                        Console.WriteLine("Type 1, 2, ? or q.");
                        break;
                }
            }
        }

        // The agent: it may refund, but every refund waits for a person.
        static Agent BuildAgent(LM model, RefundTool refunds) =>
            Agent.CreateBuilder(model)
                .WithInstruction(
                    "You are a support agent for an online store. When a customer is owed money, issue the refund " +
                    "with issue_refund. After the tool answers, tell the customer in one or two sentences what happened.")
                .WithTools(tools => tools.Register(refunds))
                .WithPermissionPolicy(policy => policy.RequireApproval("issue_refund"))
                .Build();

        static AgentExecutionOptions Options(IAgentRunStore store) => new()
        {
            DeferToolApprovals = true,
            RunStore = store,
            ReasoningLevel = ReasoningLevel.None,
            MaxCompletionTokens = 512,
            RunMetadata = new Dictionary<string, string> { ["agent"] = "refunds" },
        };

        static async Task AskAsync(LM model, RefundTool refunds, IAgentRunStore store)
        {
            Write("Customer: ", ConsoleColor.Yellow);
            string request = Console.ReadLine()?.Trim() ?? "";
            if (request.Length == 0)
            {
                request = "Order 4417 arrived broken. I paid 89.90 EUR. Please refund me.";
                Console.WriteLine(request);
            }

            using var executor = new AgentExecutor();
            AgentExecutionResult result = await executor.ExecuteAsync(BuildAgent(model, refunds), request, Options(store));
            Report(result);
        }

        // Every run waiting for a decision, from this session or an earlier one.
        static async Task ReviewAsync(LM model, RefundTool refunds, IAgentRunStore store)
        {
            List<AgentRunState> waiting = (await store.ListAsync()).Where(r => r.Status == AgentExecutionStatus.AwaitingApproval).ToList();
            if (waiting.Count == 0)
            {
                Console.WriteLine("No run is waiting for an approval.");
                return;
            }

            foreach (AgentRunState run in waiting)
            {
                Console.WriteLine();
                Write($"Run {run.RunId}", ConsoleColor.Cyan);
                Console.WriteLine($"  (started {run.CreatedUtc.ToLocalTime():g})");
                Console.WriteLine($"  Customer: {run.Input}");

                var decisions = new List<ToolApprovalDecision>();
                foreach (AgentRunToolCall call in run.PendingRound.Where(c => c.AwaitingApproval))
                {
                    Console.WriteLine($"  Wants to call {call.Name} with {call.ArgumentsJson}");
                    Write("  Approve? [y]es / [n]o / [l]ater: ", ConsoleColor.Green);
                    string answer = Console.ReadLine()?.Trim().ToLowerInvariant() ?? "l";

                    if (answer.StartsWith("y"))
                    {
                        decisions.Add(ToolApprovalDecision.Approve(call, Environment.UserName));
                    }
                    else if (answer.StartsWith("n"))
                    {
                        Write("  Why? ", ConsoleColor.Green);
                        decisions.Add(ToolApprovalDecision.Deny(call, Console.ReadLine()?.Trim() ?? "Refused by support.", Environment.UserName));
                    }
                }

                if (decisions.Count == 0)
                {
                    Console.WriteLine("  Left waiting.");
                    continue;
                }

                // A new executor continues the run from its saved state, exactly where it stopped.
                using var executor = new AgentExecutor();
                AgentExecutionResult result = await executor.ResumeAsync(BuildAgent(model, refunds), run, new AgentRunInput { Approvals = decisions }, Options(store));
                Report(result);
            }
        }

        static void Report(AgentExecutionResult result)
        {
            switch (result.Status)
            {
                case AgentExecutionStatus.AwaitingApproval:
                    AgentRunToolCall call = result.RunState.PendingRound.First(c => c.AwaitingApproval);
                    Write("Waiting for approval: ", ConsoleColor.Magenta);
                    Console.WriteLine($"{call.Name} {call.ArgumentsJson}");
                    Console.WriteLine($"Saved as run {result.RunId}. Review it with option 2, now or after a restart.");
                    break;
                case AgentExecutionStatus.Completed:
                    Write("Agent: ", ConsoleColor.Cyan);
                    Console.WriteLine(result.Content);
                    break;
                default:
                    Write($"{result.Status}: ", ConsoleColor.Red);
                    Console.WriteLine(result.Error?.Message ?? result.Content);
                    break;
            }

            Console.WriteLine();
        }

        static void PrintMenu()
        {
            Console.WriteLine("1  A customer asks for something (refunds wait for approval)");
            Console.WriteLine("2  Review the runs waiting for an approval");
            Console.WriteLine("?  This menu     q  Quit");
            Console.WriteLine();
        }

        static void Write(string text, ConsoleColor color)
        {
            Console.ForegroundColor = color;
            Console.Write(text);
            Console.ResetColor();
        }

        static bool OnDownloadProgress(string path, long? contentLength, long bytesRead)
        {
            _isDownloading = true;
            if (contentLength.HasValue) { Console.Write($"\rDownloading {Math.Round((double)bytesRead / contentLength.Value * 100, 2):0.00}%"); }
            return true;
        }

        static bool OnLoadProgress(float progress)
        {
            if (_isDownloading) { Console.WriteLine(); _isDownloading = false; }
            Console.Write($"\rLoading {Math.Round(progress * 100)}%");
            return true;
        }

        static void WriteHeader()
        {
            Console.ForegroundColor = ConsoleColor.Cyan;
            Console.WriteLine("╔══════════════════════════════════════════════════╗");
            Console.WriteLine("║      Approval and Resume                         ║");
            Console.WriteLine("╚══════════════════════════════════════════════════╝");
            Console.ResetColor();
            Console.WriteLine("An agent stops before every refund; a person decides, now or after a restart, and the run continues.");
            Console.WriteLine();
        }
    }
}
