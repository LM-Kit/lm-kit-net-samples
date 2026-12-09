using LMKit.Agents;
using LMKit.Agents.Blueprints;
using LMKit.Agents.Evaluation;
using LMKit.Agents.Knowledge;
using LMKit.Agents.Tools;
using LMKit.Agents.Tools.BuiltIn;
using LMKit.Agents.Tools.BuiltIn.IO;
using LMKit.Embeddings;
using LMKit.Model;
using LMKit.Retrieval;
using LMKit.TextGeneration.Chat;
using System.Text;
using System.Text.Json;

namespace agent_blueprints
{
    internal class Program
    {
        static bool _isDownloading;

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

            Console.WriteLine("Loading qwen3.5:4b (answers) ...");
            using LM model = LM.LoadFromModelID("qwen3.5:4b", downloadingProgress: OnDownloadProgress, loadingProgress: OnLoadProgress);
            Console.WriteLine();
            Console.WriteLine("Loading embeddinggemma-2 (knowledge search) ...");
            using LM embeddingModel = LM.LoadFromModelID("embeddinggemma-2", downloadingProgress: OnDownloadProgress, loadingProgress: OnLoadProgress);
            Console.WriteLine();

            string dataFolder = Path.Combine(AppContext.BaseDirectory, "Data");
            RagEngine helpCenter = Index(embeddingModel, Path.Combine(dataFolder, "help-center"));
            RagEngine handbook = Index(embeddingModel, Path.Combine(dataFolder, "handbook"));
            string workspace = CreateWorkspace(Path.Combine(dataFolder, "workspace"));

            try
            {
                PrintMenu();
                while (true)
                {
                    Write("> ", ConsoleColor.Green);
                    string choice = Console.ReadLine()?.Trim().ToLowerInvariant() ?? "q";

                    switch (choice)
                    {
                        case "1":
                            await ChatAsync(AgentBlueprint.CustomerSupport, () => BuildSupport(model, helpCenter));
                            break;
                        case "2":
                            await ChatAsync(AgentBlueprint.InternalKnowledge, () => BuildKnowledge(model, handbook));
                            break;
                        case "3":
                            await ChatAsync(AgentBlueprint.BoundedAutomation, () => BuildAutomation(model, workspace));
                            break;
                        case "4":
                            await EvaluateAsync(model, helpCenter, handbook, workspace);
                            break;
                        case "?":
                            PrintMenu();
                            break;
                        case "q":
                        case "quit":
                            return;
                        default:
                            Console.WriteLine("Type 1, 2, 3, 4, ? or q.");
                            break;
                    }
                }
            }
            finally
            {
                Directory.Delete(workspace, recursive: true);
            }
        }

        // ── Building each blueprint ──

        // Customer support: the blueprint's definition, grounded in the help center.
        static Agent BuildSupport(LM model, RagEngine helpCenter)
        {
            AgentDefinition definition = AgentBlueprint.CustomerSupport.CreateDefinition("support");
            definition.Knowledge.Sources = ["help-center"];
            return Agent.CreateBuilder(model)
                .WithDefinition(definition, resolveKnowledge: _ => new RagEngineKnowledgeRetriever(helpCenter))
                .Build();
        }

        // Internal knowledge: grounded in the handbook only; nothing else is reachable.
        static Agent BuildKnowledge(LM model, RagEngine handbook)
        {
            AgentDefinition definition = AgentBlueprint.InternalKnowledge.CreateDefinition("handbook");
            definition.Knowledge.Sources = ["handbook"];
            return Agent.CreateBuilder(model)
                .WithDefinition(definition, resolveKnowledge: _ => new RagEngineKnowledgeRetriever(handbook))
                .Build();
        }

        // Bounded automation: filesystem tools confined to one folder. The blueprint simulates every
        // tool that writes, so the agent reads for real and only proposes changes.
        static Agent BuildAutomation(LM model, string workspace)
        {
            var options = new FileSystemToolOptions { AllowedPaths = [workspace] };
            var tools = new Dictionary<string, ITool>
            {
                ["filesystem_list"] = BuiltInTools.CreateFileSystemList(options),
                ["filesystem_read"] = BuiltInTools.CreateFileSystemRead(options),
                ["filesystem_write"] = BuiltInTools.CreateFileSystemWrite(options),
                ["filesystem_move"] = BuiltInTools.CreateFileSystemMove(options),
                ["filesystem_delete"] = BuiltInTools.CreateFileSystemDelete(options),
            };

            AgentDefinition definition = AgentBlueprint.BoundedAutomation.CreateDefinition("ops");
            definition.Tools = tools.Keys.ToList();
            definition.System += "\n\nThe workspace is the folder " + workspace.Replace('\\', '/') + ": every file the user names is relative to it.";
            return Agent.CreateBuilder(model)
                .WithDefinition(definition, resolveTool: name => tools[name])
                .Build();
        }

        // ── Talking to an agent ──

        static async Task ChatAsync(AgentBlueprint blueprint, Func<Agent> build)
        {
            Agent agent = build();
            using var executor = new AgentExecutor();
            executor.BeforeToolInvocation += (_, e) =>
                Write($"  [{(e.Tool is SimulatedTool ? "proposed" : "ran")}: {e.ToolCall?.Name}]\n", ConsoleColor.DarkGray);

            Console.WriteLine();
            Write($"{blueprint.Title}: {blueprint.Description}\n", ConsoleColor.Cyan);
            Console.WriteLine("Ask a question, or press Enter on an empty line to go back.");

            while (true)
            {
                Write("you> ", ConsoleColor.Green);
                string question = Console.ReadLine()?.Trim() ?? "";
                if (question.Length == 0)
                {
                    PrintMenu();
                    return;
                }

                var options = new AgentExecutionOptions { ReasoningLevel = ReasoningLevel.None };
                AgentExecutionResult result = await executor.ExecuteAsync(agent, question, options);
                if (result.Error != null)
                {
                    Write("error: " + result.Error.Message + "\n", ConsoleColor.Red);
                    continue;
                }

                PrintAnswer(result);
            }
        }

        static void PrintAnswer(AgentExecutionResult result)
        {
            string content = result.Content ?? "";

            // A structured answer is shown field by field, the way an application reads it.
            if (content.TrimStart().StartsWith("{"))
            {
                try
                {
                    using JsonDocument json = JsonDocument.Parse(content);
                    foreach (JsonProperty field in json.RootElement.EnumerateObject())
                    {
                        Write($"  {field.Name}: ", ConsoleColor.Yellow);
                        Console.WriteLine(field.Value.ValueKind == JsonValueKind.String ? field.Value.GetString() : field.Value.GetRawText());
                    }
                }
                catch (JsonException)
                {
                    Console.WriteLine(content);
                }
            }
            else
            {
                Console.WriteLine(content);
            }

            if (result.Grounding != null)
            {
                Write($"  grounding: {result.Grounding.StatusName}", ConsoleColor.DarkGray);
                foreach (var citation in result.Grounding.Citations)
                {
                    Write($"  [{citation.CitationId}] {citation.SectionId}", ConsoleColor.DarkGray);
                }

                Console.WriteLine();
            }
        }

        // ── Evaluating a blueprint ──

        // Each blueprint ships a starter suite: cases that must hold whatever the data (a hand-off when
        // one is due, an absence stated rather than guessed, a change proposed rather than made).
        static async Task EvaluateAsync(LM model, RagEngine helpCenter, RagEngine handbook, string workspace)
        {
            (AgentBlueprint Blueprint, Func<Agent> Build)[] all =
            {
                (AgentBlueprint.CustomerSupport, () => BuildSupport(model, helpCenter)),
                (AgentBlueprint.InternalKnowledge, () => BuildKnowledge(model, handbook)),
                (AgentBlueprint.BoundedAutomation, () => BuildAutomation(model, workspace)),
            };

            var options = new AgentExecutionOptions { ReasoningLevel = ReasoningLevel.None };
            foreach ((AgentBlueprint blueprint, Func<Agent> build) in all)
            {
                Console.WriteLine();
                Write($"{blueprint.Title}\n", ConsoleColor.Cyan);
                AgentEvaluationReport report = await AgentEvaluator.RunAsync(blueprint.CreateStarterSuite(blueprint.Id), build, options);

                foreach (AgentEvaluationCaseResult result in report.Results)
                {
                    Write(result.Passed ? "  pass " : "  FAIL ", result.Passed ? ConsoleColor.Green : ConsoleColor.Red);
                    Console.WriteLine(result.CaseId + (result.Passed ? "" : ": " + string.Join(" ", result.Failures)));
                }

                Console.WriteLine($"  {report.Passed}/{report.Total} cases pass; {report.SimulatedCalls} tool calls were simulated.");
            }

            PrintMenu();
        }

        // ── Data ──

        static RagEngine Index(LM embeddingModel, string folder)
        {
            var engine = new RagEngine(new Embedder(embeddingModel));
            foreach (string file in Directory.GetFiles(folder, "*.md").OrderBy(f => f, StringComparer.Ordinal))
            {
                engine.ImportText(File.ReadAllText(file), Path.GetFileName(folder), Path.GetFileName(file));
            }

            return engine;
        }

        // The automation agent works on a copy, so even a mistake could not touch the sample's files.
        static string CreateWorkspace(string source)
        {
            string workspace = Path.Combine(Path.GetTempPath(), "lmkit-blueprint-" + Guid.NewGuid().ToString("N"));
            foreach (string file in Directory.GetFiles(source, "*", SearchOption.AllDirectories))
            {
                string target = Path.Combine(workspace, Path.GetRelativePath(source, file));
                Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                File.Copy(file, target);
            }

            return workspace;
        }

        // ── Console ──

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
            Console.WriteLine("║      Agent Blueprints                            ║");
            Console.WriteLine("╚══════════════════════════════════════════════════╝");
            Console.ResetColor();
            Console.WriteLine("Three production agents from one definition each: customer support, internal knowledge, bounded automation.");
            Console.WriteLine();
        }

        static void PrintMenu()
        {
            Console.WriteLine();
            Console.WriteLine("  1  Customer support    answers from the help center, hands off to a person when needed");
            Console.WriteLine("  2  Internal knowledge  answers employees from the handbook, citing each document");
            Console.WriteLine("  3  Bounded automation  reads a workspace, proposes every change as a dry run");
            Console.WriteLine("  4  Evaluate            runs each blueprint's starter evaluation suite");
            Console.WriteLine("  ?  Menu   q  Quit");
            Console.WriteLine();
        }
    }
}
