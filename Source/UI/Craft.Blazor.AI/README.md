# Craft.Blazor.AI

Include Craft.CSS and use AiChat and AiSources in an interactive Blazor application.

```razor
@using Craft.Blazor.AI
@using Craft.AI
<AiChat SessionKey="@sessionKey" Send="AnswerAsync" OpenSource="OpenAsync" />
```

AnswerAsync accepts a string prompt, IReadOnlyList of AiTurn and CancellationToken and returns Task of AiAnswer.
Forward cancellation and reauthorize every request. For grounded conversations retrieve fresh evidence and
omit history that may no longer be visible. OpenAsync receives an AiReference and must resolve an authorized
destination on the server. Never render raw model HTML or follow a model-provided link.

Change SessionKey on identity or scope changes. Conversation state is limited to 20 exchanges with at most
eight sent to the callback. Stop and Clear cancel pending work. Use AskAsync for suggested questions.
The Work → Assistant sample uses local guide excerpts without an external service.
