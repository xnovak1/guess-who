using GuessWho.Game.Domain;

namespace GuessWho.Game.UnitTests.Domain;

public class NameGuessMatcherTests
{
    private static readonly string[] Curie = ["Marie Curie", "Madame Curie", "Maria Skłodowska"];

    [Theory]
    [InlineData("Marie Curie")]
    [InlineData("marie curie?")]
    [InlineData("Is it Marie Curie?")]
    [InlineData("is it marie curie")]
    [InlineData("Are you Maria Sklodowska?")]
    [InlineData("Is the person Madame Curie?")]
    [InlineData("Is your person Marie Curie?")]
    [InlineData("Are you thinking of Marie Curie?")]
    [InlineData("I think it's Marie Curie")]
    [InlineData("My guess is Marie Curie")]
    [InlineData("It's Marie Curie!")]
    [InlineData("Is it Marie-Curie?")]
    [InlineData("Curie")]
    [InlineData("Is it Curie?")]
    [InlineData("Is it Marie Curei?")]
    [InlineData("Is it Mari Curie?")]
    public void RecognizesGuessesOfThePerson(string question)
    {
        NameGuessMatcher.IsGuessOf(question, Curie).ShouldBeTrue();
    }

    [Theory]
    [InlineData("Is it Pierre Curie?")]
    [InlineData("Is she related to Marie Curie?")]
    [InlineData("Is it a woman?")]
    [InlineData("Marie")]
    [InlineData("")]
    [InlineData("?")]
    [InlineData("Is it Marie Curie or Einstein?")]
    [InlineData("Is it Albert Einstein?")]
    [InlineData("Is it Cure?")]
    public void RejectsEverythingElse(string question)
    {
        NameGuessMatcher.IsGuessOf(question, Curie).ShouldBeFalse();
    }

    [Theory]
    [InlineData("Is it Martin Luther King?")]
    [InlineData("Martin Luther King Jr")]
    [InlineData("Is it King?")]
    public void IgnoresGenerationalSuffixes(string question)
    {
        NameGuessMatcher.IsGuessOf(question, ["Martin Luther King Jr."]).ShouldBeTrue();
    }

    [Theory]
    [InlineData("Is it Elizabeth II?")]
    [InlineData("Queen Elizabeth")]
    [InlineData("Is it Elizabeth?")]
    public void HandlesRegnalNumbers(string question)
    {
        NameGuessMatcher.IsGuessOf(question, ["Queen Elizabeth II", "Elizabeth II"]).ShouldBeTrue();
    }

    [Theory]
    [InlineData("Cleopatra", true)]
    [InlineData("Is it Cleopatra?", true)]
    [InlineData("Is it Cleopatr?", true)]
    [InlineData("Is it Cleo?", false)]
    public void SingleNamePeople(string question, bool expected)
    {
        NameGuessMatcher.IsGuessOf(question, ["Cleopatra"]).ShouldBe(expected);
    }

    [Fact]
    public void ShortNamesRequireExactSpelling()
    {
        NameGuessMatcher.IsGuessOf("Is it Elvis?", ["Elvis"]).ShouldBeTrue();
        NameGuessMatcher.IsGuessOf("Is it Elves?", ["Elvis"]).ShouldBeFalse();
    }
}
