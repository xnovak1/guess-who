using GuessWho.SharedKernel.Paging;

namespace GuessWho.SharedKernel.UnitTests;

public class PagingTests
{
    [Fact]
    public void Create_WithoutValues_UsesFirstPageAndDefaultSize()
    {
        var request = PageRequest.Create();

        request.Page.ShouldBe(1);
        request.PageSize.ShouldBe(PageRequest.DefaultPageSize);
        request.Sort.ShouldBeNull();
        request.Descending.ShouldBeFalse();
    }

    [Theory]
    [InlineData(0, 0, 1, 1)]
    [InlineData(-3, 1000, 1, PageRequest.MaxPageSize)]
    [InlineData(4, 10, 4, 10)]
    public void Create_ClampsPageAndSize(int page, int size, int expectedPage, int expectedSize)
    {
        var request = PageRequest.Create(page, size);

        request.Page.ShouldBe(expectedPage);
        request.PageSize.ShouldBe(expectedSize);
    }

    [Fact]
    public void Create_TreatsBlankSortAsDefaultOrder()
    {
        PageRequest.Create(sort: "  ").Sort.ShouldBeNull();
        PageRequest.Create(sort: " name ").Sort.ShouldBe("name");
    }

    [Fact]
    public void ToPage_CutsTheRequestedPage_AndCountsAll()
    {
        var page = Enumerable.Range(1, 25).ToPage(PageRequest.Create(3, 10));

        page.Items.ShouldBe([21, 22, 23, 24, 25]);
        page.Total.ShouldBe(25);
        page.Page.ShouldBe(3);
        page.PageSize.ShouldBe(10);
    }

    [Fact]
    public void ToPage_BeyondTheEnd_IsEmpty()
    {
        var page = Enumerable.Range(1, 5).ToPage(PageRequest.Create(2, 10));

        page.Items.ShouldBeEmpty();
        page.Total.ShouldBe(5);
    }
}
