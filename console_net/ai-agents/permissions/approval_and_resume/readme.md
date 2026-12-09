# Approval and Resume

Interactive console app where an agent stops before every refund it wants to issue. The run is saved to disk; a person approves or denies the refund now, or after closing and reopening the program, and the run continues exactly where it stopped.

## Features

- `AgentExecutionOptions.DeferToolApprovals`: a tool call that needs approval stops the run (`AgentExecutionStatus.AwaitingApproval`) instead of waiting on an event.
- `FileAgentRunStore` keeps every run's `AgentRunState` (its history, the pending tool round, its checkpoints) as one JSON file: a stopped run survives a restart.
- `AgentExecutor.ResumeAsync` continues a run on a fresh executor with `ToolApprovalDecision.Approve` or `ToolApprovalDecision.Deny`. A decision is bound to the call and to the exact arguments it was made on; a denied call never runs and the model is told why.
- The refund tool declares itself idempotent and reads `AgentRunContext.Current.IdempotencyKey`, the key a payment provider uses to recognize a call sent twice.

## Prerequisites

- .NET 8 SDK.
- About 3 GB of VRAM (or RAM for CPU inference) for `qwen3.5:4b`, downloaded on first run.

## How it works

1. The agent gets one tool, `issue_refund`, and a permission policy that requires approval for it (`ToolPermissionPolicy.RequireApproval`).
2. Option `1` runs a customer request with `DeferToolApprovals = true` and a `FileAgentRunStore`. When the agent decides to refund, the run stops before the call: nothing has been refunded, and the run is saved under `runs/`.
3. Option `2` lists the runs waiting for an approval (`IAgentRunStore.ListAsync`), shows each pending call with its arguments, and asks for a decision.
4. A new `AgentExecutor` resumes the run with the decisions. An approved refund runs once, a denied one never runs, and the agent tells the customer what happened.

## Usage

```bash
cd console_net/ai-agents/permissions/approval_and_resume
dotnet run
```

Type `1` and a customer request (or press Enter for a sample one), then `2` to review the waiting runs. Quit with `q` before deciding, start the program again, and the run is still waiting under option `2`.

## Configuration

- `RunsFolder` in `Program.cs`: where the run states are kept.
- `AgentExecutionOptions.ApprovalTimeout` and `ApprovalTimeoutAction`: give approvals a deadline, after which undecided calls are denied or the run is marked escalated.
