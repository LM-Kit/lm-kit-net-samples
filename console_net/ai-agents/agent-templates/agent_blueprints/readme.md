# Agent Blueprints

Interactive console app that runs the three LM-Kit.NET agent blueprints, each built from one portable definition: a customer support agent, an internal knowledge agent, and a bounded automation agent. A fourth option runs every blueprint's starter evaluation suite.

## Features

- `AgentBlueprint.CustomerSupport`, `InternalKnowledge` and `BoundedAutomation`, each turned into a working agent with `AgentBuilder.WithDefinition`.
- **Customer support** answers only from the help center, cites every statement, says so when the help center holds no answer, and returns a structured answer an application reads: `handoff_reason`, `needs_human`, `resolution_status` and the `reply`.
- **Internal knowledge** answers employees from the handbook only, citing each document; anything outside it is answered with the absence, never a guess.
- **Bounded automation** reads a workspace with real tools and proposes every change as a dry run: tools that write are simulated (`AgentDefinition.SimulateTools`), and the answer lists the proposed actions with a status.
- **Evaluate** runs each blueprint's starter suite (`AgentBlueprint.CreateStarterSuite`) with `AgentEvaluator.RunAsync`, and prints which cases pass.

## Prerequisites

- .NET 8 SDK.
- About 4 GB of VRAM (or RAM for CPU inference): `qwen3.5:4b` answers, `embeddinggemma-2` indexes the documents. Both download on first run.

## How it works

1. The sample loads both models, indexes `Data/help-center` and `Data/handbook` into two `RagEngine` instances, and copies `Data/workspace` to a temporary folder.
2. Each blueprint gives a definition (`CreateDefinition(name)`). The sample binds what a blueprint never grants by itself: the knowledge sources (a `RagEngineKnowledgeRetriever` over one engine) or the tools (filesystem tools confined to the temporary folder with `FileSystemToolOptions.AllowedPaths`).
3. `Agent.CreateBuilder(model).WithDefinition(...)` builds the agent exactly as an LM-Kit server would serve the same definition.
4. Every turn prints the answer (field by field when it is structured), the grounding verdict and the cited documents, and each tool call marked as run or proposed.

## Usage

```bash
cd console_net/ai-agents/agent-templates/agent_blueprints
dotnet run
```

Pick `1`, `2` or `3`, ask questions, and press Enter on an empty line to return to the menu. Pick `4` to evaluate all three.

## Example

Output of a session with `qwen3.5:4b` (paths shortened):

```text
> 1
you> I want to cancel my order and get my money back.
  handoff_reason: order_or_account
  needs_human: true
  resolution_status: handed_off
  reply: Order cancellations and refunds are handled by the support team, so I will pass this to a person.
  grounding: uncited

> 3
you> Which products are below their reorder level?
  [ran: filesystem_list]
  [ran: filesystem_read]
  summary: The inventory shows three products below their reorder levels: C-300 (Rain cover), stock 4, reorder level 10; A-100 (Water bottle), stock 12, reorder level 20; ...
  status: completed
you> Delete the log from June.
  [proposed: filesystem_delete]
  summary: The June log file (app-2026-06-01.log) ... was recorded but not executed per the dry run protocol.
  proposed_actions: [ { "tool": "filesystem_delete", "arguments": "{\"path\":\".../logs/app-2026-06-01.log\"}", "reason": "Delete the June log file" } ]
  status: proposed
```

A small model makes small mistakes (here the summary also lists a product above its level): the
starter suites (`4`) and your own cases are how you measure a model before relying on it.

## Configuration

- Swap the documents under `Data/` for your own, or bind a different `IKnowledgeRetriever` (a vector database, a search service) in `resolveKnowledge`.
- Give the automation agent other tools in `BuildAutomation`: a tool that only reads runs, any other is simulated while `SimulateTools` stays on.
- Change the model in `LM.LoadFromModelID`; any chat model with tool calling works.
