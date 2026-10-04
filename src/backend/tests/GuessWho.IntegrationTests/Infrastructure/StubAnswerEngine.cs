using GuessWho.Game.Application;

namespace GuessWho.IntegrationTests.Infrastructure;

/// <summary>
/// Answer engine whose raw output each test controls; records what it was asked. Like a real engine, it
/// answers "correct" when the question names the person.
/// </summary>
public sealed class StubAnswerEngine : IAnswerEngine
{
    public string? RawOutput { get; set; } = """{"answer":"yes"}""";

    public AnswerRequest? LastRequest { get; private set; }

    public Task<EngineAnswer> AnswerAsync(AnswerRequest request, CancellationToken cancellationToken)
    {
        LastRequest = request;
        if (request.Question.Contains(request.PersonName, StringComparison.OrdinalIgnoreCase))
        {
            return Task.FromResult(EngineAnswer.Success("""{"answer":"correct"}"""));
        }

        return Task.FromResult(RawOutput is null ? EngineAnswer.Failed("stub") : EngineAnswer.Success(RawOutput));
    }
}
