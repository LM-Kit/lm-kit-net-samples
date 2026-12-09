# Ticket Triage with a Decision Model

A demo that triages support tickets with a decision model using LM-Kit.NET. A decision model does not write: it answers typed questions about a content in one forward pass and returns the probability of every answer.

## Features

- Routes a ticket to a team (one option among several)
- Grades its urgency on an ordered scale
- Decides whether a person is needed (yes or no)
- Shows the probability of every option and acts on it with a confidence cutoff
- No text is generated: every answer is one of the options you gave

## Prerequisites

- .NET 8.0 or later
- LM-Kit.NET SDK
- A decision model: the smallest choice runs on a CPU, the others need 1.5 to 8 GB of VRAM

## How It Works

1. `DecisionEngine` wraps a decision model (`DecisionEngine.IsSupported` tells whether a model is one).
2. A `DecisionRequest` carries the ticket and three questions built with `DecisionQuestion.Choice`, `DecisionQuestion.Score` and `DecisionQuestion.YesNo`.
3. `engine.Decide(request)` returns one `DecisionAnswer` per question: the chosen option, the probability of every option and a confidence.
4. A rule turns the probabilities into an action: a ticket that needs a person, or whose team the model is not sure of, goes to a person; the others are routed.

```csharp
var engine = new DecisionEngine(model);

var request = new DecisionRequest(ticket)
    .AddQuestion("team", DecisionQuestion.Choice("Which team should handle this ticket?", TEAMS))
    .AddQuestion("urgency", DecisionQuestion.Score("How urgent is this ticket?", "can wait", "this week", "today", "right now"))
    .AddQuestion("person", DecisionQuestion.YesNo("Must a person handle this ticket?"));

DecisionResult result = engine.Decide(request);

string team = result.Answers["team"].Choice;
double confidence = result.Answers["team"].Confidence;
double needsPerson = result.Answers["person"].Probability;
```

## Usage

1. Run the application
2. Select a decision model
3. Paste a support ticket
4. Read the answers, their probabilities and the action taken

## Example

```
Ticket: I was charged twice for order 7731 this morning. Can you refund one of the two charges?

  Team: billing
  Urgency: today
  Needs a person: no

  -> Routed to billing.
```

The probabilities printed beside each option depend on the model you selected.

## Configuration

- `TEAMS`: the options of the routing question, each with a description of what belongs there. Descriptions matter most where two teams are close.
- `URGENCY`: the levels of the urgency scale, lowest first.
- `MINIMUM_CONFIDENCE`: under this confidence a ticket goes to a person instead of the team the model picked. Choose it on your own tickets: models differ in how sure they sound.

## When to Use a Decision Model

Use one where a flow branches (routing, triage, gating, checks). Keep a chat model where something has to be written or explained. A decision model cannot answer outside the options it is given, so include an honest way out (`other`) when the options may not cover a case.
