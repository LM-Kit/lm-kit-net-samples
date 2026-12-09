using LMKit.Agents.Tools;
using LMKit.Data;
using LMKit.Extraction;
using LMKit.Model;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace workflow_recipes.Tools
{
    /// <summary>
    /// The sample's stand-in for LM-Kit One's <c>document_extract_fields</c>: it reads the fields a
    /// JSON schema describes from a local document with <see cref="TextExtraction"/>, and answers them
    /// with the extraction's confidence and whether a person should check them.
    /// </summary>
    internal sealed class ExtractFieldsTool(LM model) : ITool, IToolMetadata
    {
        public string Name => "document_extract_fields";

        public string Description => "Extracts the fields a JSON schema describes from a document.";

        public string InputSchema => """
            {
              "type": "object",
              "properties": {
                "file_id": { "type": "string", "description": "The document, as file_ingest returned it." },
                "json_schema": { "type": "object", "description": "The fields to extract." }
              },
              "required": ["file_id", "json_schema"]
            }
            """;

        public string Category => "document";

        public ToolSideEffect SideEffect => ToolSideEffect.LocalRead;

        public ToolRiskLevel RiskLevel => ToolRiskLevel.Low;

        public ToolApprovalMode DefaultApproval => ToolApprovalMode.Never;

        public bool IsIdempotent => true;

        public bool IsReadOnly => true;

        public async Task<string> InvokeAsync(string arguments, CancellationToken cancellationToken = default)
        {
            JsonElement root = JsonDocument.Parse(arguments).RootElement;
            var extraction = new TextExtraction(model);
            extraction.SetElementsFromJsonSchema(root.GetProperty("json_schema").GetRawText());
            extraction.SetContent(new Attachment(root.GetProperty("file_id").GetString()!));

            TextExtractionResult result = await extraction.ParseAsync(cancellationToken);
            return new JsonObject
            {
                ["confidence"] = result.Confidence,
                ["human_verification_required"] = result.HumanVerificationRequired,
                ["fields"] = JsonNode.Parse(result.Json),
                ["json"] = result.Json,
            }.ToJsonString();
        }
    }
}
