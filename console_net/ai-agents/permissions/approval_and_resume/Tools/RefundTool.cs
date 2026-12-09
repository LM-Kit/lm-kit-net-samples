using LMKit.Agents.Runs;
using LMKit.Agents.Tools;

namespace approval_and_resume
{
    /// <summary>A refund tool that writes: it declares its side effect, so the run journals every call.</summary>
    internal sealed class RefundTool : ITool, IToolMetadata
    {
        public string Name => "issue_refund";

        public string Description => "Issues a refund to a customer for an order.";

        public string InputSchema => @"{""type"":""object"",""properties"":{""order_id"":{""type"":""string""},""amount"":{""type"":""number""},""currency"":{""type"":""string""}},""required"":[""order_id"",""amount"",""currency""]}";

        public string Category => "net";

        public ToolSideEffect SideEffect => ToolSideEffect.Irreversible;

        public ToolRiskLevel RiskLevel => ToolRiskLevel.High;

        public ToolApprovalMode DefaultApproval => ToolApprovalMode.Always;

        // A payment provider that honors idempotency keys lets a resumed run send a call again safely.
        public bool IsIdempotent => true;

        public bool IsReadOnly => false;

        public Task<string> InvokeAsync(string arguments, CancellationToken cancellationToken = default)
        {
            // A real integration passes the key on, for instance as an Idempotency-Key header.
            string key = AgentRunContext.Current?.IdempotencyKey ?? "";
            return Task.FromResult($"{{\"refunded\":true,\"reference\":\"RF-{key.Substring(Math.Max(0, key.Length - 8))}\"}}");
        }
    }
}
