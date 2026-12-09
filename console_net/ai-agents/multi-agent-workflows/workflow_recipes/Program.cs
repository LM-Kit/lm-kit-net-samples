using LMKit.Agents;
using LMKit.Agents.Blueprints;
using LMKit.Agents.Knowledge;
using LMKit.Agents.Runs;
using LMKit.Agents.Tools;
using LMKit.Agents.Tools.BuiltIn;
using LMKit.Agents.Tools.BuiltIn.Net;
using LMKit.Agents.Tools.Http;
using LMKit.Agents.Workflows;
using LMKit.Embeddings;
using LMKit.Model;
using LMKit.Retrieval;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using workflow_recipes.Tools;

namespace workflow_recipes
{
    internal class Program
    {
        // Set your license key here, or leave it empty for the community edition.
        // LMKit.Licensing.LicenseManager.SetLicenseKey("");

        static bool _isDownloading;

        // Clearing needs a real console; piped or redirected output keeps scrolling.
        static void ClearScreen()
        {
            if (!Console.IsOutputRedirected)
                Console.Clear();
        }

        static bool OnDownloadProgress(string path, long? contentLength, long bytesRead)
        {
            _isDownloading = true;
            if (contentLength.HasValue)
                Console.Write($"\rDownloading model {Math.Round((double)bytesRead / contentLength.Value * 100, 2):0.00}%");
            else
                Console.Write($"\rDownloading model {bytesRead} bytes");
            return true;
        }

        static bool OnLoadProgress(float progress)
        {
            if (_isDownloading) { ClearScreen(); _isDownloading = false; }
            Console.Write($"\rLoading model {Math.Round(progress * 100)}%");
            return true;
        }

        static LM LoadModel(string input)
        {
            string? modelId = input?.Trim() switch
            {
                "0" => "qwen3.5:9b",
                "1" => "gemma4:e4b",
                "2" => "gptoss:20b",
                "3" => "glm4.7-flash",
                "4" => "qwen3.8:27b",
                _ => null
            };

            if (modelId != null)
                return LM.LoadFromModelID(modelId, downloadingProgress: OnDownloadProgress, loadingProgress: OnLoadProgress);

            string uri = !string.IsNullOrWhiteSpace(input) ? input.Trim('"') : "qwen3.5:9b";
            if (!uri.Contains("://"))
                return LM.LoadFromModelID(uri, downloadingProgress: OnDownloadProgress, loadingProgress: OnLoadProgress);

            return new LM(new Uri(uri), downloadingProgress: OnDownloadProgress, loadingProgress: OnLoadProgress);
        }

        /// <summary>One agent of a recipe: its blueprint and instructions, or its own instructions.</summary>
        static AgentDefinition ReadAgent(JsonElement agent)
        {
            string name = agent.GetProperty("name").GetString()!;
            AgentDefinition definition;
            if (agent.TryGetProperty("blueprint", out JsonElement blueprint))
            {
                string blueprintId = blueprint.GetString()!;
                definition = AgentBlueprint.Find(blueprintId).CreateDefinition(name);
                if (blueprintId == "customer-support") definition.Knowledge.Sources = ["help-center"];
                if (blueprintId == "internal-knowledge") definition.Knowledge.Sources = ["handbook"];
                if (agent.TryGetProperty("instructions", out JsonElement instructions))
                    definition.System = definition.System.TrimEnd() + "\n\n" + instructions.GetString();
            }
            else
            {
                definition = new AgentDefinition { Name = name, System = agent.GetProperty("system").GetString()! };
            }

            definition.Tools = new List<string>();
            return definition;
        }

        static RagEngineKnowledgeRetriever IndexFixture(LM model, string source)
        {
            var index = new RagEngine(new Embedder(model));
            string folder = Path.Combine(AppContext.BaseDirectory, "fixtures", source);
            foreach (string file in Directory.GetFiles(folder, "*.md").OrderBy(file => file, StringComparer.Ordinal))
            {
                index.ImportText(File.ReadAllText(file), source, Path.GetFileName(file));
            }

            return new RagEngineKnowledgeRetriever(index);
        }

        /// <summary>
        /// The recipe's HTTP tools. With the system's address and credential they call it; without,
        /// every call answers with a simulation, so the workflow runs end to end without the system.
        /// </summary>
        static List<ITool> ReadHttpTools(JsonElement recipe)
        {
            var tools = new List<ITool>();
            if (recipe.GetProperty("tools").GetArrayLength() == 0)
                return tools;

            var values = new Dictionary<string, string>();
            Console.WriteLine("Enter the system's values, or press Enter at the first one to simulate every call:\n");
            foreach (JsonElement input in recipe.GetProperty("inputs").EnumerateArray())
            {
                Console.Write($"{input.GetProperty("label").GetString()} ({input.GetProperty("placeholder").GetString()}): ");
                string value = (Console.ReadLine() ?? "").Trim().TrimEnd('/');
                if (values.Count == 0 && value.Length == 0)
                    break;
                values[input.GetProperty("name").GetString()!] = value;
            }

            bool simulate = values.Count == 0;
            string Fill(string text) => Regex.Replace(text, @"\{\{([a-z0-9_]+)\}\}",
                m => simulate ? (m.Groups[1].Value == "base_url" ? "https://system.example.com" : "simulated") : values.GetValueOrDefault(m.Groups[1].Value, ""));

            foreach (JsonElement raw in recipe.GetProperty("tools").EnumerateArray())
            {
                HttpApiToolDefinition definition = HttpApiToolDefinition.FromJson(raw.GetRawText());
                definition.Url = Fill(definition.Url);
                foreach (string header in definition.Headers?.Keys.ToList() ?? new List<string>())
                    definition.Headers![header] = Fill(definition.Headers[header]);

                ITool tool = new HttpApiTool(definition);
                tools.Add(simulate ? new SimulatedTool(tool) : tool);
            }

            return tools;
        }

        private static async Task Main(string[] args)
        {
            Console.InputEncoding = Encoding.UTF8;
            Console.OutputEncoding = Encoding.UTF8;

            ClearScreen();
            Console.WriteLine("Which workflow do you want to run?\n");
            Console.WriteLine("0 - Helpdesk ticket intake: draft a reply, post it once approved, escalate what needs a person");
            Console.WriteLine("1 - Weekly knowledge review: ask the review questions, email the gaps");
            Console.WriteLine("2 - Document intake: extract a document's values, review the unsure ones, send the record");
            Console.WriteLine("3 - Account escalation: brief the account from the helpdesk and the CRM, wait for the ticket's resolution");
            Console.Write("\n> ");
            string recipeFile = (Console.ReadLine()?.Trim()) switch
            {
                "1" => "knowledge-review.json",
                "2" => "document-intake.json",
                "3" => "escalation.json",
                _ => "helpdesk.json",
            };

            using JsonDocument document = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "recipes", recipeFile)));
            JsonElement recipe = document.RootElement;
            JsonElement template = recipe.GetProperty("workflow");
            WorkflowDefinition workflow = WorkflowDefinition.FromJson(template.GetProperty("definition").GetRawText());

            ClearScreen();
            Console.WriteLine("Please select the model you want to use:\n");
            Console.WriteLine("0 - Alibaba Qwen 3.5 9B        (~7 GB VRAM) [Recommended]");
            Console.WriteLine("1 - Google Gemma 4 E4B         (~6 GB VRAM)");
            Console.WriteLine("2 - OpenAI GPT OSS 20B          (~16 GB VRAM)");
            Console.WriteLine("3 - Z.ai GLM 4.7 Flash 30B      (~18 GB VRAM)");
            Console.WriteLine("4 - Alibaba Qwen 3.8 27B        (~18 GB VRAM)");
            Console.Write("Other: Custom model URI or model ID\n\n> ");
            LM model = LoadModel(Console.ReadLine() ?? "");
            ClearScreen();

            // The agents the workflow's steps name: the recipe's own, then the ones only its workflow uses.
            var agents = new Dictionary<string, AgentDefinition>(StringComparer.OrdinalIgnoreCase);
            if (recipe.TryGetProperty("agent", out JsonElement own))
                agents[own.GetProperty("name").GetString()!] = ReadAgent(own);
            if (template.TryGetProperty("agents", out JsonElement more))
                foreach (JsonElement agent in more.EnumerateArray())
                    agents[agent.GetProperty("name").GetString()!] = ReadAgent(agent);

            string[] sources = agents.Values.SelectMany(agent => agent.Knowledge?.Sources ?? [])
                .Distinct(StringComparer.Ordinal).ToArray();
            using LM? embeddingModel = sources.Length == 0 ? null : LM.LoadFromModelID("embeddinggemma-2");
            var retrievers = sources.ToDictionary(source => source, source => IndexFixture(embeddingModel!, source), StringComparer.Ordinal);

            // The tools its steps call. A recipe may use another recipe's tools (an escalation reads
            // the helpdesk and the CRM): every recipe's tools are there, simulated, and the chosen
            // recipe's own call the system when its address is given. The email is always simulated.
            var tools = new Dictionary<string, ITool>(StringComparer.OrdinalIgnoreCase);
            foreach (string other in Directory.GetFiles(Path.Combine(AppContext.BaseDirectory, "recipes"), "*.json"))
            {
                using JsonDocument otherRecipe = JsonDocument.Parse(File.ReadAllText(other));
                foreach (JsonElement raw in otherRecipe.RootElement.GetProperty("tools").EnumerateArray())
                {
                    HttpApiToolDefinition definition = HttpApiToolDefinition.FromJson(raw.GetRawText());
                    definition.Url = Regex.Replace(definition.Url, @"\{\{base_url\}\}", "https://system.example.com");
                    foreach (string header in definition.Headers?.Keys.ToList() ?? new List<string>())
                        definition.Headers![header] = "simulated";
                    tools[definition.Name] = new SimulatedTool(new HttpApiTool(definition));
                }
            }

            try
            {
                foreach (ITool tool in ReadHttpTools(recipe))
                    tools[tool.Name] = tool;
            }
            catch (ArgumentException ex)
            {
                Console.ForegroundColor = ConsoleColor.Red;
                Console.WriteLine();
                Console.WriteLine(ex.Message);
                Console.ResetColor();
                return;
            }
            tools["file_ingest"] = new FileIngestTool();
            tools["document_extract_fields"] = new ExtractFieldsTool(model);
            tools["smtp_send"] = new SimulatedTool(BuiltInTools.CreateSmtpSend(new SmtpToolOptions { Host = "smtp.example.com" }));

            var orchestrator = new WorkflowOrchestrator(
                workflow,
                (name, revision) => agents.TryGetValue(name, out AgentDefinition? definition)
                    ? Agent.CreateBuilder(model).WithDefinition(definition, resolveKnowledge: bindings => retrievers[bindings.Single()]).Build()
                    : null!,
                name => tools.GetValueOrDefault(name)!)
            {
                // A call that writes waits for a person, as on LM-Kit One.
                ToolNeedsApproval = tool => !SimulatedTool.OnlyReads(tool is SimulatedTool simulated ? simulated.Inner : tool),
            };

            Console.ForegroundColor = ConsoleColor.Cyan;
            Console.WriteLine($"Workflow '{workflow.Name}': {workflow.Description}");
            Console.WriteLine($"Steps: {string.Join(" > ", workflow.AllSteps().Select(s => $"{s.Id} ({s.Type})"))}");
            Console.ResetColor();

            // What the run receives: the recipe's sample, or a file for document intake.
            string input = template.GetProperty("sample").GetString()!;
            var variables = new Dictionary<string, string>();
            if (recipeFile == "document-intake.json")
            {
                Console.Write("\nDocument path, or press Enter to use the sample invoice: ");
                string path = (Console.ReadLine() ?? "").Trim().Trim('"');
                if (path.Length == 0) path = Path.Combine(AppContext.BaseDirectory, "fixtures", "invoice.txt");
                variables["file_path"] = path;
                variables["file_name"] = Path.GetFileName(path);
            }
            else
            {
                Console.WriteLine($"\nSample input: {input}");
                Console.Write("Press Enter to run on it, or type another input: ");
                string typed = Console.ReadLine() ?? "";
                if (!string.IsNullOrWhiteSpace(typed))
                    input = typed;
            }

            IReadOnlyList<string> unmet = workflow.CheckInput(input);
            if (unmet.Count > 0)
            {
                Console.ForegroundColor = ConsoleColor.Red;
                Console.WriteLine(string.Join("\n", unmet));
                Console.ResetColor();
                return;
            }

            var clock = System.Diagnostics.Stopwatch.StartNew();
            WorkflowResult result = await orchestrator.RunAsync(input, variables);

            // The run stops whenever a person decides (an approval step, or a call that writes), or
            // while it waits for an event another system delivers.
            while (result.Status == AgentExecutionStatus.AwaitingApproval || result.Status == AgentExecutionStatus.AwaitingEvent)
            {
                if (result.Status == AgentExecutionStatus.AwaitingEvent)
                {
                    AgentRunWait wait = result.RunState.WaitingFor;
                    Console.ForegroundColor = ConsoleColor.Yellow;
                    Console.Write($"\nThe run waits for '{wait.Event}' ({wait.Correlation}). Deliver it now? (y/n) ");
                    Console.ResetColor();
                    if (!string.Equals(Console.ReadLine()?.Trim(), "y", StringComparison.OrdinalIgnoreCase))
                        break;
                    WorkflowOrchestrator.DeliverEvent(result.RunState, wait.Event, wait.Correlation, "{\"status\":\"resolved\"}");
                    result = await orchestrator.ResumeAsync(result.RunState);
                    continue;
                }

                var decisions = new AgentRunInput();
                foreach (AgentRunToolCall call in result.RunState.PendingRound.Where(c => c.AwaitingApproval))
                {
                    Console.ForegroundColor = ConsoleColor.Yellow;
                    Console.WriteLine(call.Name == WorkflowOrchestrator.ApprovalGateName
                        ? $"\nReview: {JsonDocument.Parse(call.ArgumentsJson).RootElement.GetProperty("message").GetString()}"
                        : $"\n{call.Name} wants to run with {call.ArgumentsJson}");
                    Console.Write("Approve? (y/n) ");
                    Console.ResetColor();
                    bool approved = string.Equals(Console.ReadLine()?.Trim(), "y", StringComparison.OrdinalIgnoreCase);
                    decisions.Approvals.Add(approved
                        ? ToolApprovalDecision.Approve(call, "console")
                        : ToolApprovalDecision.Deny(call, "The user declined.", "console"));
                }

                result = await orchestrator.ResumeAsync(result.RunState, decisions);
            }

            Console.WriteLine();
            foreach (KeyValuePair<string, string> step in result.StepOutputs)
            {
                Console.ForegroundColor = ConsoleColor.DarkGray;
                Console.WriteLine($"[{step.Key}] {step.Value}");
            }

            Console.ForegroundColor = result.Status == AgentExecutionStatus.Failed ? ConsoleColor.Red : ConsoleColor.White;
            Console.WriteLine($"\nRun {result.Status} in {clock.Elapsed.TotalSeconds:0.0} s.");
            if (result.Handoff != null)
                Console.WriteLine($"Handed to a person: {result.Handoff.Reason}\n{result.Handoff.Summary}");
            else if (!string.IsNullOrEmpty(result.Error))
                Console.WriteLine(result.Error);
            else
                Console.WriteLine(result.Output);
            Console.ResetColor();
        }
    }
}
