using GuessWho.SharedKernel.Infrastructure;

namespace GuessWho.SharedKernel.UnitTests;

public class ResultHttpExtensionsTests
{
    [Theory]
    [InlineData(ErrorType.Validation, 400)]
    [InlineData(ErrorType.Unauthorized, 401)]
    [InlineData(ErrorType.Forbidden, 403)]
    [InlineData(ErrorType.NotFound, 404)]
    [InlineData(ErrorType.Conflict, 409)]
    [InlineData(ErrorType.TooManyRequests, 429)]
    [InlineData(ErrorType.Unexpected, 500)]
    [InlineData(ErrorType.Unavailable, 503)]
    public void ToProblem_MapsTheErrorTypeToAStatusAndKeepsTheCode(ErrorType type, int status)
    {
        var problem = new Error("some.code", "What happened.", type).ToProblem();

        problem.StatusCode.ShouldBe(status);
        problem.ProblemDetails.Detail.ShouldBe("What happened.");
        problem.ProblemDetails.Extensions["code"].ShouldBe("some.code");
    }
}
