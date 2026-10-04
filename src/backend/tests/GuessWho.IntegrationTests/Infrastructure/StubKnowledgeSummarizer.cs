using System.Collections.Concurrent;
using GuessWho.Catalog.Application.Abstractions;
using GuessWho.Catalog.Infrastructure.Summaries;
using GuessWho.SharedKernel;

namespace GuessWho.IntegrationTests.Infrastructure;

/// <summary>Summarizes like the app's fake summarizer; people registered as failing get a summarizer error.</summary>
public sealed class StubKnowledgeSummarizer : IKnowledgeSummarizer
{
    private readonly FakeKnowledgeSummarizer _fake = new();
    private readonly ConcurrentDictionary<string, bool> _failing = new();

    public void SetFailing(string personName, bool failing = true) => _failing[personName] = failing;

    public Task<Result<string>> SummarizeAsync(string personName, string knowledgeText, CancellationToken cancellationToken) =>
        _failing.GetValueOrDefault(personName)
            ? Task.FromResult(Result.Failure<string>(KnowledgeSummaryErrors.TimedOut))
            : _fake.SummarizeAsync(personName, knowledgeText, cancellationToken);
}
