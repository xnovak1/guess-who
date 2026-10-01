using GuessWho.Catalog.Domain.Persons;

namespace GuessWho.Catalog.UnitTests.Domain;

public class WikipediaArticleTests
{
    [Theory]
    [InlineData("en", "Marie Curie", "Marie_Curie")]
    [InlineData("EN", "  Marie_Curie ", "Marie_Curie")]
    [InlineData("cs", "Karel  Čapek", "Karel_Čapek")]
    [InlineData("simple", "Albert Einstein", "Albert_Einstein")]
    public void Create_NormalizesLanguageAndTitle(string language, string title, string expectedTitle)
    {
        var article = WikipediaArticle.Create(language, title);

        article.IsSuccess.ShouldBeTrue();
        article.Value.Language.ShouldBe(language.Trim().ToLowerInvariant());
        article.Value.Title.ShouldBe(expectedTitle);
    }

    [Theory]
    [InlineData("")]
    [InlineData("e")]
    [InlineData("english-language-code")]
    [InlineData("e n")]
    [InlineData("en/")]
    public void Create_WithInvalidLanguage_Fails(string language)
    {
        WikipediaArticle.Create(language, "Marie_Curie").Error.ShouldBe(PersonErrors.WikipediaLanguageInvalid);
    }

    [Theory]
    [InlineData("")]
    [InlineData("  ")]
    [InlineData("Marie|Curie")]
    [InlineData("Marie#Curie")]
    [InlineData("Marie[Curie]")]
    public void Create_WithInvalidTitle_Fails(string title)
    {
        WikipediaArticle.Create("en", title).Error.ShouldBe(PersonErrors.WikipediaTitleInvalid);
    }

    [Fact]
    public void Url_PointsToArticle()
    {
        WikipediaArticle.Create("en", "Marie Curie").Value.Url.ShouldBe(new Uri("https://en.wikipedia.org/wiki/Marie_Curie"));
    }
}
