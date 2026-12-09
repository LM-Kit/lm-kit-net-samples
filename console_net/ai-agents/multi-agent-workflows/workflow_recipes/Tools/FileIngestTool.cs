using LMKit.Agents.Tools;
using System.Text.Json;

namespace workflow_recipes.Tools
{
    /// <summary>
    /// The sample's stand-in for LM-Kit One's <c>file_ingest</c>: it checks that a local file exists
    /// and answers its path as the <c>file_id</c> the next step reads.
    /// </summary>
    internal sealed class FileIngestTool : ITool, IToolMetadata
    {
        public string Name => "file_ingest";

        public string Description => "Registers a local file and returns its file_id.";

        public string InputSchema => """
            { "type": "object", "properties": { "path": { "type": "string", "description": "The file's path." } }, "required": ["path"] }
            """;

        public string Category => "document";

        public ToolSideEffect SideEffect => ToolSideEffect.LocalRead;

        public ToolRiskLevel RiskLevel => ToolRiskLevel.Low;

        public ToolApprovalMode DefaultApproval => ToolApprovalMode.Never;

        public bool IsIdempotent => true;

        public bool IsReadOnly => true;

        public Task<string> InvokeAsync(string arguments, CancellationToken cancellationToken = default)
        {
            string path = JsonDocument.Parse(arguments).RootElement.GetProperty("path").GetString() ?? "";
            string answer = File.Exists(path)
                ? JsonSerializer.Serialize(new { file_id = Path.GetFullPath(path), name = Path.GetFileName(path) })
                : JsonSerializer.Serialize(new { error = $"There is no file at '{path}'." });
            return Task.FromResult(answer);
        }
    }
}
