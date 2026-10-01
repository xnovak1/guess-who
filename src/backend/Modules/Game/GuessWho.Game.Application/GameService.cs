using GuessWho.Catalog.Contracts;
using GuessWho.Game.Domain;
using GuessWho.SharedKernel;
using Microsoft.Extensions.Logging;

namespace GuessWho.Game.Application;

/// <summary>Playing today's game: asking questions and revealing the person once guessed.</summary>
public sealed partial class GameService(
    IGameSessionRepository sessions,
    IGameUnitOfWork unitOfWork,
    ICatalogApi catalog,
    IAnswerEngine engine,
    IClock clock,
    StatisticsReporter statistics,
    ILogger<GameService> logger)
{
    public async Task<Result<GameState>> GetTodayAsync(Guid playerId, CancellationToken cancellationToken)
    {
        var today = clock.Today;
        var puzzle = await catalog.GetPuzzleAsync(today, cancellationToken);
        if (puzzle is null)
        {
            return GameErrors.NoPuzzleToday;
        }

        var session = await sessions.GetAsync(playerId, today, cancellationToken);
        return GameState.Of(today, session, puzzle.DisplayName);
    }

    public async Task<Result<AskOutcome>> AskAsync(Guid playerId, string? questionText, CancellationToken cancellationToken)
    {
        var question = GameSession.NormalizeQuestion(questionText);
        if (question.IsFailure)
        {
            return question.Error;
        }

        var today = clock.Today;
        var puzzle = await catalog.GetPuzzleAsync(today, cancellationToken);
        if (puzzle is null)
        {
            return GameErrors.NoPuzzleToday;
        }

        var session = await sessions.GetAsync(playerId, today, cancellationToken);
        if (session is null)
        {
            session = GameSession.Start(playerId, today, puzzle.PersonId);
            sessions.Add(session);
        }

        var canAsk = session.EnsureCanAsk();
        if (canAsk.IsFailure)
        {
            return canAsk.Error;
        }

        var answer = await AnswerAsync(question.Value, puzzle, cancellationToken);
        var asked = session.Ask(question.Value, answer, clock.UtcNow);
        if (asked.IsFailure)
        {
            return asked.Error;
        }

        if (!await unitOfWork.TrySaveChangesAsync(cancellationToken))
        {
            return GameErrors.ConcurrentRequest;
        }

        await statistics.ReportAsync(session, cancellationToken);

        return new AskOutcome(QuestionView.From(asked.Value), GameState.Of(today, session, puzzle.DisplayName));
    }

    /// <summary>The photo is only served once the player has guessed the person.</summary>
    public async Task<Result<PersonImageContent>> OpenSolvedImageAsync(Guid playerId, CancellationToken cancellationToken)
    {
        var session = await sessions.GetAsync(playerId, clock.Today, cancellationToken);
        if (session?.Status != GameStatus.Solved)
        {
            return GameErrors.NotSolved;
        }

        var image = await catalog.OpenPersonImageAsync(session.PersonId, cancellationToken);
        return image is null ? GameErrors.ImageMissing : image;
    }

    private async Task<Answer> AnswerAsync(string question, PuzzleDto puzzle, CancellationToken cancellationToken)
    {
        string[] personNames = [puzzle.DisplayName, .. puzzle.Aliases];
        if (NameGuessMatcher.IsGuessOf(question, personNames))
        {
            return Answer.Correct;
        }

        var knowledge = await catalog.GetPersonKnowledgeAsync(puzzle.PersonId, cancellationToken);
        EngineAnswer output;
        if (knowledge is null)
        {
            LogKnowledgeMissing(puzzle.PersonId);
            output = EngineAnswer.Failed("knowledge_missing");
        }
        else
        {
            output = await engine.AnswerAsync(new AnswerRequest(question, puzzle.DisplayName, knowledge), cancellationToken);
        }

        var catalogNames = await catalog.GetAllPersonNamesAsync(cancellationToken);
        var verdict = AnswerVerifier.Verify(new AnswerCandidate(question, output.RawOutput), personNames, catalogNames);
        LogVerdict(verdict.Answer, verdict.Rule, output.FailureReason);

        return verdict.Answer;
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "Knowledge of today's person {PersonId} is missing")]
    private partial void LogKnowledgeMissing(Guid personId);

    [LoggerMessage(Level = LogLevel.Information, Message = "Answered {Answer} by rule {Rule} (engine failure: {FailureReason})")]
    private partial void LogVerdict(Answer answer, string rule, string? failureReason);
}
