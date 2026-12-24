using MyVedicStar.Kundali.Calculation;

namespace MyVedicStar.Kundali.Tests.Unit;

public sealed class YogaCatalogueTests
{
    /// <summary>api#317: Shared cannot reference the Calculation project; this seam keeps the two lists from drifting.</summary>
    [Fact]
    public void The_shared_catalogue_list_agrees_with_the_engine_catalogue() =>
        Assert.Equal(Yogas.CatalogueCodes, MyVedicStar.Kundali.Shared.KundaliYogaCatalogue.Codes);
}
