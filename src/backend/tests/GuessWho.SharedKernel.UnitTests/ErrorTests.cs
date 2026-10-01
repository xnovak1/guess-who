using GuessWho.SharedKernel;

namespace GuessWho.SharedKernel.UnitTests;

public class ErrorTests
{
    [Theory]
    [InlineData(ErrorType.Validation)]
    [InlineData(ErrorType.Unauthorized)]
    [InlineData(ErrorType.TooManyRequests)]
    [InlineData(ErrorType.NotFound)]
    [InlineData(ErrorType.Conflict)]
    [InlineData(ErrorType.Forbidden)]
    [InlineData(ErrorType.Unavailable)]
    [InlineData(ErrorType.Unexpected)]
    public void Factories_SetType(ErrorType type)
    {
        var error = type switch
        {
            ErrorType.Validation => Error.Validation("c", "d"),
            ErrorType.Unauthorized => Error.Unauthorized("c", "d"),
            ErrorType.TooManyRequests => Error.TooManyRequests("c", "d"),
            ErrorType.NotFound => Error.NotFound("c", "d"),
            ErrorType.Conflict => Error.Conflict("c", "d"),
            ErrorType.Forbidden => Error.Forbidden("c", "d"),
            ErrorType.Unavailable => Error.Unavailable("c", "d"),
            _ => Error.Unexpected("c", "d"),
        };

        error.Type.ShouldBe(type);
        error.Code.ShouldBe("c");
        error.Description.ShouldBe("d");
    }

    [Fact]
    public void Errors_WithSameValues_AreEqual()
    {
        Error.NotFound("x", "y").ShouldBe(Error.NotFound("x", "y"));
    }
}
