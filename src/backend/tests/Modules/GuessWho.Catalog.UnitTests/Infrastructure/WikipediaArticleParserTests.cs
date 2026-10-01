using GuessWho.Catalog.Infrastructure.Wikipedia;

namespace GuessWho.Catalog.UnitTests.Infrastructure;

public class WikipediaArticleParserTests
{
    private static readonly Lazy<string> ParsoidPerson = new(() =>
        WikipediaArticleParser.Parse(Fixture("parsoid-person.html"), "Testa_Personová"));

    private static string Fixture(string name) =>
        File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Infrastructure", "Fixtures", "wikipedia", name));

    private static string[] Lines(string text) => text.Split('\n');

    [Fact]
    public void StartsWithTitleHeading()
    {
        Lines(ParsoidPerson.Value)[0].ShouldBe("# Testa Personová");
    }

    [Fact]
    public void Infobox_BecomesKeyValueLinesBeforeTheArticle()
    {
        var text = ParsoidPerson.Value;

        text.ShouldContain(
            """
            ## Infobox
            Born: Testa Salomea Personová, 7 November 1867, Warsaw, Congress Poland
            Died: 4 July 1934 (aged 66)
            Cause of death: Aplastic anaemia
            Citizenship: Russian Empire (until 1895), France (from 1895)
            Spouse: Test Husband (m. 1895; died 1906)
            Fields: Physics, Chemistry
            """.ReplaceLineEndings("\n"));
        text.IndexOf("## Infobox", StringComparison.Ordinal)
            .ShouldBeLessThan(text.IndexOf("## Overview", StringComparison.Ordinal));
    }

    [Fact]
    public void Infobox_SkipsImagesCaptionsHeadersAndHiddenValues()
    {
        var text = ParsoidPerson.Value;

        text.ShouldNotContain("Personová in 1920");
        text.ShouldNotContain("Scientific career");
        text.ShouldNotContain("1867-11-07");
        text.ShouldNotContain("1934-07-04");
    }

    [Fact]
    public void Lead_IsWrittenAsOverviewWithoutReferenceMarkers()
    {
        ParsoidPerson.Value.ShouldContain(
            """
            ## Overview
            Testa Personová (7 November 1867 – 4 July 1934) was a physicist and chemist who conducted research on radioactivity. She was the first woman to win a Nobel Prize.

            She was born in Warsaw, in what was then the Russian Empire.
            """.ReplaceLineEndings("\n"));
    }

    [Fact]
    public void Sections_KeepHeadingHierarchyAndNormalizeWhitespace()
    {
        ParsoidPerson.Value.ShouldContain(
            """
            ## Life and career

            ### Early years
            Personová was the youngest of five children. Her father taught mathematics and physics.
            """.ReplaceLineEndings("\n"));
    }

    [Fact]
    public void Lists_BecomeBulletsWithNesting_AndQuotesArePrefixed()
    {
        ParsoidPerson.Value.ShouldContain(
            """
            ### Awards
            - Nobel Prize in Physics (1903)
            - Nobel Prize in Chemistry (1911)
              - Shared with nobody

            > Nothing in life is to be feared, it is only to be understood.
            """.ReplaceLineEndings("\n"));
    }

    [Theory]
    [InlineData("See also")]
    [InlineData("List of physicists")]
    [InlineData("Notes")]
    [InlineData("Cause of death note")]
    [InlineData("References")]
    [InlineData("Some book")]
    [InlineData("Further reading")]
    [InlineData("External links")]
    [InlineData("Nobel laureates")]
    [InlineData("Commons")]
    public void ExcludedSectionsAndTheirSubsections_AreDropped(string fragment)
    {
        ParsoidPerson.Value.ShouldNotContain(fragment);
    }

    [Theory]
    [InlineData("For the ship")]
    [InlineData("Main article")]
    [InlineData("Birthplace on Freta Street")]
    [InlineData("Davy Medal")]
    [InlineData("Fictional physicist")]
    [InlineData("edit")]
    [InlineData("citation needed")]
    [InlineData("[")]
    [InlineData("list-style")]
    public void Noise_IsRemoved(string fragment)
    {
        ParsoidPerson.Value.ShouldNotContain(fragment);
    }

    [Fact]
    public void Output_HasNoRedundantBlankLinesOrNonBreakingSpaces()
    {
        var text = ParsoidPerson.Value;

        text.ShouldNotContain("\n\n\n");
        text.ShouldNotContain(" ");
        text.ShouldNotContain("​");
        text.ShouldNotContain("​");
        text.ShouldNotContain("\r");
        text.ShouldEndWith("\n");
        Lines(text).ShouldAllBe(line => line == line.Trim() || line.StartsWith("  - ", StringComparison.Ordinal));
    }

    [Fact]
    public void ArticleWithoutSectionsOrInfobox_StillProducesOverview()
    {
        const string html = """
            <html><body>
            <p>First paragraph.</p>
            <h2>Career</h2>
            <p>Second <br/>paragraph.</p>
            <h2>References</h2>
            <p>Dropped.</p>
            <h2>Legacy</h2>
            <p>Kept.</p>
            </body></html>
            """;

        var text = WikipediaArticleParser.Parse(html, "Plain Person");

        text.ShouldBe(
            """
            # Plain Person

            ## Overview
            First paragraph.

            ## Career
            Second paragraph.

            ## Legacy
            Kept.

            """.ReplaceLineEndings("\n"));
    }
}
