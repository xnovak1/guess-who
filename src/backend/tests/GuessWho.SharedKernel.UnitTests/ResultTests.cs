using GuessWho.SharedKernel;

namespace GuessWho.SharedKernel.UnitTests;

public class ResultTests
{
    private static readonly Error SampleError = Error.Validation("sample.invalid", "Sample is invalid.");

    [Fact]
    public void Success_IsSuccessWithoutError()
    {
        var result = Result.Success();

        result.IsSuccess.ShouldBeTrue();
        result.IsFailure.ShouldBeFalse();
        result.Error.ShouldBe(Error.None);
    }

    [Fact]
    public void Failure_CarriesError()
    {
        var result = Result.Failure(SampleError);

        result.IsFailure.ShouldBeTrue();
        result.Error.ShouldBe(SampleError);
    }

    [Fact]
    public void Failure_WithNoneError_Throws()
    {
        Should.Throw<ArgumentException>(() => Result.Failure(Error.None));
    }

    [Fact]
    public void GenericSuccess_ExposesValue()
    {
        var result = Result.Success(42);

        result.IsSuccess.ShouldBeTrue();
        result.Value.ShouldBe(42);
    }

    [Fact]
    public void GenericFailure_AccessingValue_Throws()
    {
        var result = Result.Failure<int>(SampleError);

        result.Error.ShouldBe(SampleError);
        Should.Throw<InvalidOperationException>(() => result.Value);
    }

    [Fact]
    public void ImplicitConversions_CreateResults()
    {
        Result<string> success = "value";
        Result<string> failure = SampleError;

        success.Value.ShouldBe("value");
        failure.Error.ShouldBe(SampleError);
    }

    [Fact]
    public void Match_InvokesBranchForOutcome()
    {
        Result.Success(2).Match(v => v * 10, _ => -1).ShouldBe(20);
        Result.Failure<int>(SampleError).Match(v => v * 10, e => e.Code.Length).ShouldBe(SampleError.Code.Length);
    }
}
