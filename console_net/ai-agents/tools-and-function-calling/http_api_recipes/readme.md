# HTTP API Recipes

An agent that works through your own REST APIs: a helpdesk (look up, open, annotate and escalate
tickets) or a CRM (find customers, log activities). Each API operation is declared as data, an
`HttpApiToolDefinition`, run by `HttpApiTool`; nothing is coded per endpoint. The definitions are the
recipes LM-Kit One installs from its admin panel, read here as they are.

## Features

- Tools declared as JSON: URL with `{placeholders}`, headers, argument schema, where each argument goes.
- Your address and credential filled into the definitions at start (`{{base_url}}`, `{{authorization}}`).
- Every call that writes (POST, PUT, PATCH, DELETE) asks you first, with the arguments it would send.
- Calls that only read (GET) run at once.

## Prerequisites

- .NET 8.0 or later.
- About 6 to 18 GB of VRAM, depending on the model you choose (Qwen 3.5 9B needs about 7 GB).
- A helpdesk or CRM API reachable from this machine, or a stub that answers the same paths.

## How It Works

1. The sample reads `recipes/helpdesk.json` or `recipes/crm.json`, asks for the values it names
   (the API address and the `Authorization` header), and fills them in.
2. Each tool definition becomes an `HttpApiTool`. A read is low risk and runs; a write declares that
   it needs approval.
3. The agent gets a `ToolPermissionPolicy`, so each tool's own approval rule counts, and
   `AgentExecutor.ToolApprovalRequired` asks you before every write.

```csharp
var definition = HttpApiToolDefinition.FromJson(json);
Agent agent = Agent.CreateBuilder(model)
    .WithTools(tools => tools.Register(new HttpApiTool(definition)))
    .WithPermissionPolicy(new ToolPermissionPolicy())
    .Build();
```

## Usage

```bash
dotnet run
```

1. Choose the helpdesk or the CRM.
2. Enter the API address (for example `https://helpdesk.example.com/api/v2`) and the
   `Authorization` header value (for example `Bearer <token>`).
3. Choose a model, then ask.

## Example

```
You: The customer dana@example.com says the printer jams again after the repair. Open a ticket.

helpdesk_create_ticket wants to run with {"subject":"Printer jams again after repair","description":"...","requester_email":"dana@example.com","priority":"high"}
Approve? (y/n) y

Agent: I opened ticket T-9001 for the repeated printer jam, at high priority.
```

## Configuration

- Adapt a tool to your system by editing its definition: the paths, the fields, `response_path` to keep
  only the part of the answer the model needs.
- `requires_approval` set to `false` lets a write run without asking; `true` makes a read ask.
- Pass a `WebEgressPolicy` to `HttpApiTool` to restrict the addresses the tools may reach.
