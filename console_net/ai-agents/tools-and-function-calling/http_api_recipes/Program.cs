using LMKit.Agents;
using LMKit.Agents.Tools;
using LMKit.Agents.Tools.Http;
using LMKit.Model;
using LMKit.TextGeneration.Events;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace http_api_recipes
{
    internal class Program
    {
        static bool _isDownloading;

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
            if (_isDownloading) { Console.Clear(); _isDownloading = false; }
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

        /// <summary>
        /// Reads a recipe: its tools, with the values the user enters in place of the {{name}}
        /// placeholders of their URLs and headers, and the instructions of its agent.
        /// </summary>
        static (List<HttpApiTool> Tools, string Instructions, string Title) ReadRecipe(string path)
        {
            using JsonDocument recipe = JsonDocument.Parse(File.ReadAllText(path));
            JsonElement root = recipe.RootElement;
            var values = new Dictionary<string, string>();
            foreach (JsonElement input in root.GetProperty("inputs").EnumerateArray())
            {
                Console.Write($"{input.GetProperty("label").GetString()} ({input.GetProperty("placeholder").GetString()}): ");
                values[input.GetProperty("name").GetString()!] = (Console.ReadLine() ?? "").Trim().TrimEnd('/');
            }

            string Fill(string text) => Regex.Replace(text, @"\{\{([a-z0-9_]+)\}\}", m => values.GetValueOrDefault(m.Groups[1].Value, ""));

            var tools = new List<HttpApiTool>();
            foreach (JsonElement raw in root.GetProperty("tools").EnumerateArray())
            {
                HttpApiToolDefinition definition = HttpApiToolDefinition.FromJson(raw.GetRawText());
                definition.Url = Fill(definition.Url);
                foreach (string header in definition.Headers?.Keys.ToList() ?? new List<string>())
                {
                    definition.Headers![header] = Fill(definition.Headers[header]);
                }

                tools.Add(new HttpApiTool(definition));
            }

            JsonElement agent = root.GetProperty("agent");
            string instructions = agent.TryGetProperty("system", out JsonElement system)
                ? system.GetString()!
                : "You are a support assistant. " + agent.GetProperty("instructions").GetString();
            return (tools, instructions, root.GetProperty("title").GetString()!);
        }

        private static async Task Main(string[] args)
        {
            Console.InputEncoding = Encoding.UTF8;
            Console.OutputEncoding = Encoding.UTF8;

            Console.Clear();
            Console.WriteLine("Which system do you want the agent to work with?\n");
            Console.WriteLine("0 - Helpdesk: look up, open, annotate and escalate tickets");
            Console.WriteLine("1 - CRM: find customers and log activities");
            Console.Write("\n> ");
            string recipeFile = Console.ReadLine()?.Trim() == "1" ? "crm.json" : "helpdesk.json";

            Console.WriteLine();
            var (tools, instructions, title) = ReadRecipe(Path.Combine(AppContext.BaseDirectory, "recipes", recipeFile));

            Console.Clear();
            Console.WriteLine("Please select the model you want to use:\n");
            Console.WriteLine("0 - Alibaba Qwen 3.5 9B        (~7 GB VRAM) [Recommended]");
            Console.WriteLine("1 - Google Gemma 4 E4B         (~6 GB VRAM)");
            Console.WriteLine("2 - OpenAI GPT OSS 20B          (~16 GB VRAM)");
            Console.WriteLine("3 - Z.ai GLM 4.7 Flash 30B      (~18 GB VRAM)");
            Console.WriteLine("4 - Alibaba Qwen 3.8 27B        (~18 GB VRAM)");
            Console.Write("Other: Custom model URI or model ID\n\n> ");
            LM model = LoadModel(Console.ReadLine() ?? "");

            // A policy makes each tool's own approval rule count: the recipe's write tools ask first.
            Agent agent = Agent.CreateBuilder(model)
                .WithInstruction(instructions)
                .WithTools(registry =>
                {
                    foreach (HttpApiTool tool in tools)
                    {
                        registry.Register(tool);
                    }
                })
                .WithPermissionPolicy(new ToolPermissionPolicy())
                .Build();

            using var executor = new AgentExecutor();
            executor.ToolApprovalRequired += OnToolApprovalRequired;

            Console.Clear();
            Console.ForegroundColor = ConsoleColor.Cyan;
            Console.WriteLine($"{title} agent ready with {tools.Count} tools: {string.Join(", ", tools.Select(t => t.Name))}.");
            Console.WriteLine("Every call that writes asks you first. Type a request, or an empty line to quit.");
            Console.ResetColor();

            while (true)
            {
                Console.ForegroundColor = ConsoleColor.Green;
                Console.Write("\nYou: ");
                Console.ResetColor();
                string? prompt = Console.ReadLine();
                if (string.IsNullOrWhiteSpace(prompt))
                {
                    break;
                }

                try
                {
                    AgentExecutionResult result = await executor.ExecuteAsync(agent, prompt);
                    Console.ForegroundColor = ConsoleColor.White;
                    Console.WriteLine($"\nAgent: {result.Content}");
                    Console.ResetColor();
                }
                catch (Exception ex)
                {
                    Console.ForegroundColor = ConsoleColor.Red;
                    Console.WriteLine($"\nError: {ex.Message}");
                    Console.ResetColor();
                }
            }
        }

        // The agent wants to call a tool that writes: show what it would send and let the user decide.
        static void OnToolApprovalRequired(object? sender, ToolApprovalRequestEventArgs e)
        {
            Console.ForegroundColor = ConsoleColor.Yellow;
            Console.WriteLine($"\n{e.Tool.Name} wants to run with {e.ToolCall.ArgumentsJson}");
            Console.Write("Approve? (y/n) ");
            Console.ResetColor();
            e.Approved = string.Equals(Console.ReadLine()?.Trim(), "y", StringComparison.OrdinalIgnoreCase);
            if (!e.Approved)
            {
                e.DenialReason = "The user declined this call.";
            }
        }
    }
}
