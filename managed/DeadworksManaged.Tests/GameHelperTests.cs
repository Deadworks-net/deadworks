using DeadworksManaged.Game;
using Xunit;

namespace DeadworksManaged.Tests;

public class GameHelperTests
{
    [Fact]
    public void ItemOffer_DropsRepeatedItems()
        => Assert.Equal(["a", "b"], ItemOffer.Validate(["a", "b", "a"], _ => true));

    [Fact]
    public void ItemOffer_RejectsEmptyTooManyAndUnknown()
    {
        Assert.Throws<ArgumentException>(() => ItemOffer.Validate([], _ => true));
        Assert.Throws<ArgumentException>(() => ItemOffer.Validate(["a", "b", "c", "d"], _ => true));
        var unknown = Assert.Throws<ArgumentException>(() => ItemOffer.Validate(["a", "typo"], item => item == "a"));
        Assert.Contains("typo", unknown.Message);
    }
}
