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

    [Theory]
    [InlineData("https://en.wikipedia.org/wiki/Marie_Curie", "en", "Marie_Curie")]
    [InlineData("  https://en.m.wikipedia.org/wiki/Marie_Curie#Early_life ", "en", "Marie_Curie")]
    [InlineData("http://cs.wikipedia.org/wiki/Karel_%C4%8Capek", "cs", "Karel_Čapek")]
    [InlineData("https://simple.wikipedia.org/wiki/Albert_Einstein?oldid=1", "simple", "Albert_Einstein")]
    [InlineData("https://en.wikipedia.org/w/index.php?title=Prince_(musician)&action=view", "en", "Prince_(musician)")]
    [InlineData("https://EN.Wikipedia.org/wiki/AC%2FDC", "en", "AC/DC")]
    public void FromUrl_ReadsLanguageAndTitle(string url, string language, string title)
    {
        var article = WikipediaArticle.FromUrl(url);

        article.IsSuccess.ShouldBeTrue();
        article.Value.Language.ShouldBe(language);
        article.Value.Title.ShouldBe(title);
    }

    [Theory]
    [InlineData("")]
    [InlineData("Marie Curie")]
    [InlineData("https://en.wikipedia.org/")]
    [InlineData("https://en.wikipedia.org/wiki/")]
    [InlineData("https://en.wikipedia.org.evil.example/wiki/Marie_Curie")]
    [InlineData("https://www.wikipedia.org/wiki/Marie_Curie")]
    [InlineData("ftp://en.wikipedia.org/wiki/Marie_Curie")]
    [InlineData("https://en.wikipedia.org/wiki/Marie%7CCurie")]
    public void FromUrl_WithoutAnArticleLink_Fails(string url)
    {
        WikipediaArticle.FromUrl(url).Error.ShouldBe(PersonErrors.WikipediaUrlInvalid);
    }

    [Theory]
    [InlineData("Marie_Curie", "Marie Curie")]
    [InlineData("Prince_(musician)", "Prince")]
    [InlineData("Diana,_Princess_of_Wales", "Diana, Princess of Wales")]
    public void SuggestedName_DropsUnderscoresAndDisambiguation(string title, string expected)
    {
        WikipediaArticle.Create("en", title).Value.SuggestedName.ShouldBe(expected);
    }
}
