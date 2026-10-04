using GuessWho.Catalog.Domain.Persons;

namespace GuessWho.Catalog.UnitTests.Domain;

public class PersonTests
{
    private static readonly DateTimeOffset Now = new(2026, 10, 1, 12, 0, 0, TimeSpan.Zero);

    private static WikipediaArticle Article(string title = "Marie_Curie") =>
        WikipediaArticle.Create("en", title).Value;

    private static Person NewPerson(string name = "Marie Curie", params string[] aliases) =>
        Person.Create(name, aliases, Article()).Value;

    [Fact]
    public void Create_WithValidData_IsActiveWithoutKnowledgeOrImage()
    {
        var person = NewPerson("  Marie Curie ", "Maria Skłodowska");

        person.Id.ShouldNotBe(Guid.Empty);
        person.DisplayName.ShouldBe("Marie Curie");
        person.Aliases.ShouldBe(["Maria Skłodowska"]);
        person.Article.ShouldBe(Article());
        person.IsActive.ShouldBeTrue();
        person.Knowledge.ShouldBeNull();
        person.Summary.ShouldBeNull();
        person.Image.ShouldBeNull();
        person.IsPlayable.ShouldBeFalse();
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void Create_WithBlankName_Fails(string name)
    {
        var result = Person.Create(name, [], Article());

        result.IsFailure.ShouldBeTrue();
        result.Error.ShouldBe(PersonErrors.DisplayNameInvalid);
    }

    [Fact]
    public void Create_WithTooLongName_Fails()
    {
        var result = Person.Create(new string('a', Person.MaxNameLength + 1), [], Article());

        result.Error.ShouldBe(PersonErrors.DisplayNameInvalid);
    }

    [Fact]
    public void Create_NormalizesAliases_TrimsDropsBlanksDuplicatesAndDisplayName()
    {
        var person = NewPerson("Marie Curie", " Madame Curie ", "", "madame curie", "MARIE CURIE", "Maria Skłodowska");

        person.Aliases.ShouldBe(["Madame Curie", "Maria Skłodowska"]);
    }

    [Fact]
    public void Create_WithTooManyAliases_Fails()
    {
        var aliases = Enumerable.Range(0, Person.MaxAliases + 1).Select(i => $"Alias {i}").ToArray();

        var result = Person.Create("Marie Curie", aliases, Article());

        result.Error.ShouldBe(PersonErrors.TooManyAliases);
    }

    [Fact]
    public void Create_WithTooLongAlias_Fails()
    {
        var result = Person.Create("Marie Curie", [new string('a', Person.MaxNameLength + 1)], Article());

        result.Error.ShouldBe(PersonErrors.AliasInvalid);
    }

    [Fact]
    public void KnowledgeAndSummary_MakeActivePersonPlayable()
    {
        var person = NewPerson();

        person.AttachKnowledge("knowledge/x/1.txt", 1, 1234, Now);

        person.Knowledge.ShouldBe(new PersonKnowledge("knowledge/x/1.txt", 1, 1234, Now));
        person.IsPlayable.ShouldBeFalse("the answer engine needs the summary");

        person.AttachSummary(new PersonKnowledgeSummary("knowledge/x/1.summary.json", 1, 300, Now));

        person.IsPlayable.ShouldBeTrue();
    }

    [Fact]
    public void AttachSummary_ReturnsPreviousObjectKey()
    {
        var person = NewPerson();
        person.AttachSummary(new PersonKnowledgeSummary("s1", 1, 10, Now)).ShouldBeNull();

        person.AttachSummary(new PersonKnowledgeSummary("s1", 1, 12, Now)).ShouldBeNull();
        person.AttachSummary(new PersonKnowledgeSummary("s2", 2, 10, Now)).ShouldBe("s1");
    }

    [Fact]
    public void AttachKnowledge_ReturnsPreviousObjectKey()
    {
        var person = NewPerson();
        person.AttachKnowledge("knowledge/x/1.txt", 1, 10, Now).ShouldBeNull();

        var previous = person.AttachKnowledge("knowledge/x/2.txt", 2, 10, Now);

        previous.ShouldBe("knowledge/x/1.txt");
    }

    [Fact]
    public void Deactivate_MakesPersonUnplayable()
    {
        var person = NewPerson();
        person.AttachKnowledge("k", 1, 10, Now);
        person.AttachSummary(new PersonKnowledgeSummary("s", 1, 10, Now));

        person.Deactivate();

        person.IsActive.ShouldBeFalse();
        person.IsPlayable.ShouldBeFalse();

        person.Activate();
        person.IsPlayable.ShouldBeTrue();
    }

    [Fact]
    public void Update_WithSameArticle_KeepsKnowledge()
    {
        var person = NewPerson();
        person.AttachKnowledge("k", 1, 10, Now);
        person.AttachSummary(new PersonKnowledgeSummary("s", 1, 10, Now));

        var result = person.Update("Marie Skłodowska-Curie", ["Marie Curie"], Article());

        result.Value.ShouldBeEmpty();
        person.DisplayName.ShouldBe("Marie Skłodowska-Curie");
        person.Aliases.ShouldBe(["Marie Curie"]);
        person.Knowledge.ShouldNotBeNull();
        person.Summary.ShouldNotBeNull();
    }

    [Fact]
    public void Update_WithDifferentArticle_ClearsKnowledgeAndSummaryAndReportsStaleKeys()
    {
        var person = NewPerson();
        person.AttachKnowledge("k", 1, 10, Now);
        person.AttachSummary(new PersonKnowledgeSummary("s", 1, 10, Now));

        var result = person.Update("Pierre Curie", [], Article("Pierre_Curie"));

        result.Value.ShouldBe(["k", "s"]);
        person.Knowledge.ShouldBeNull();
        person.Summary.ShouldBeNull();
        person.IsPlayable.ShouldBeFalse();
    }

    [Fact]
    public void Update_WithInvalidName_FailsAndLeavesPersonUnchanged()
    {
        var person = NewPerson();

        var result = person.Update(" ", [], Article("Other"));

        result.Error.ShouldBe(PersonErrors.DisplayNameInvalid);
        person.DisplayName.ShouldBe("Marie Curie");
        person.Article.ShouldBe(Article());
    }

    [Fact]
    public void AttachImage_ReturnsPreviousObjectKey()
    {
        var person = NewPerson();

        person.AttachImage(new PersonImage("images/a.jpg", "image/jpeg")).ShouldBeNull();
        var previous = person.AttachImage(new PersonImage("images/b.png", "image/png"));

        previous.ShouldBe("images/a.jpg");
        person.Image.ShouldBe(new PersonImage("images/b.png", "image/png"));
    }

    [Fact]
    public void AllNames_ContainsDisplayNameAndAliases()
    {
        var person = NewPerson("Marie Curie", "Maria Skłodowska");

        person.AllNames.ShouldBe(["Marie Curie", "Maria Skłodowska"]);
    }
}
