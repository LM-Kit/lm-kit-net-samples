# Workflow Recipes

Runs four LM-Kit One recipes in process with `WorkflowOrchestrator`:
helpdesk ticket intake, a weekly knowledge review, document intake, and an account escalation that
waits for an event. The sample reads the SAME recipe
files the server installs (`LM-Kit.One/Recipes/*.json`), so a workflow tested here is the workflow an
operator publishes there.

## Features

- One portable workflow definition (`WorkflowDefinition.FromJson`) per automation, with typed input,
  conditions, `foreach` with bounded concurrency, approval and document review steps, hand-offs,
  timeouts and retries.
- Agents built from the SDK blueprints (`AgentBlueprint.CreateDefinition`) and the recipe's own
  instructions, bound with `AgentBuilder.WithDefinition`.
- Every call that writes waits for your decision in the console, as it waits in LM-Kit One's
  approvals inbox (`ToolNeedsApproval`, `ResumeAsync`).
- Without the system's address, every HTTP call answers with `SimulatedTool`: the workflow runs end to
  end without touching anything. The email is always simulated.
- Document intake reads the fields with `TextExtraction` on your own file, and asks for a review only
  when the extraction says a person should check it.

## Prerequisites

- .NET 8.0 or later.
- A model with tool and structured-output support: about 7 GB of VRAM for the recommended
  `qwen3.5:9b`, more for the larger choices.

## How It Works

1. You choose a workflow; the sample reads its recipe file and parses the workflow definition.
2. It builds the agents the steps name (the recipe's agent, then the ones only the workflow uses) and
   binds the tools the steps call: the recipe's HTTP tools, and local stand-ins for the server's
   `file_ingest` and `document_extract_fields`.
3. It checks the input against the workflow's `input_schema`, runs the workflow, and asks you at every
   stop for a person.
4. It prints every step's output and the run's answer, or the hand-off a person receives.

```
input -> WorkflowOrchestrator -> agent / tool / condition / foreach steps
                     |                        |
                     +-- stops for a person --+-- console: approve or deny -> ResumeAsync
```

## Usage

```bash
dotnet run
```

Choose a workflow, then a model. Press Enter at the first system value to simulate every call.
In Document intake, press Enter at the document prompt to use the bundled synthetic invoice.

## Example

```
Workflow 'helpdesk-ticket-intake': Drafts the reply to a new helpdesk ticket, posts it once a person approves, and escalates a ticket that needs a person.
Steps: answer (agent) > route (condition) > post (tool) > escalate (tool) > assign (handoff)

helpdesk_escalate_ticket wants to run with {"ticket_id":"48213","reason":"order_or_account: Charged twice"}
Approve? (y/n) y

[answer] {"handoff_reason": "order_or_account", "needs_human": true, "resolution_status": "handed_off", "reply": "I'm sorry to see the duplicate charge on order 7731. ..."}
[escalate] {"simulated":true,"tool":"helpdesk_escalate_ticket", ...}

Run HandedOff.
Handed to a person: Ticket 48213 needs a person (order_or_account).
```

## Configuration

- In LM-Kit One, bind the Helpdesk and Knowledge Review agents to Search collections containing the
  `help-center` and `handbook` fixtures. The SDK sample indexes the same bundled documents with
  `embeddinggemma-2` and binds each agent to its own source. Change the fixture folders to rehearse
  with your own local documents.
- To run against your systems, enter their address and credential when asked: the recipe's tools then
  call them for real, and each write still waits for your approval.
