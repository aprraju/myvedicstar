using MyVedicStar.Kundali.Calculation;

namespace MyVedicStar.Kundali.Tests.Unit;

/// <summary>
/// Regression for the Ashtakoota sign tables (rules version 1 put the varnas on the wrong signs and misclassed several
/// vashyas). Expected values: BPHS 4.6-24 (Santhanam) for varna; Muhurta Chintamani, Vivaha Prakarana 23 koota classes
/// with the BPHS 4.17-20 half-sign rule for vashya.
/// </summary>
public sealed class RashiClassesTests
{
    [Theory]
    [InlineData(0, "Kshatriya")] [InlineData(1, "Vaishya")] [InlineData(2, "Shudra")] [InlineData(3, "Brahmin")]
    [InlineData(4, "Kshatriya")] [InlineData(5, "Vaishya")] [InlineData(6, "Shudra")] [InlineData(7, "Brahmin")]
    [InlineData(8, "Kshatriya")] [InlineData(9, "Vaishya")] [InlineData(10, "Shudra")] [InlineData(11, "Brahmin")]
    public void Varna_follows_the_triplicity(int sign, string varna) => Assert.Equal(varna, RashiClasses.VarnaOf(sign));

    [Theory]
    [InlineData(0, 10.0, "Chatushpada")] [InlineData(1, 10.0, "Chatushpada")] [InlineData(2, 10.0, "Manava")]
    [InlineData(3, 10.0, "Jalachara")] [InlineData(4, 10.0, "Vanachara")] [InlineData(5, 10.0, "Manava")]
    [InlineData(6, 10.0, "Manava")] [InlineData(7, 10.0, "Keeta")] [InlineData(8, 14.99, "Manava")]
    [InlineData(8, 15.0, "Chatushpada")] [InlineData(9, 14.99, "Chatushpada")] [InlineData(9, 15.0, "Jalachara")]
    [InlineData(10, 10.0, "Manava")] [InlineData(11, 10.0, "Jalachara")]
    public void Vashya_uses_the_koota_classes_with_the_half_sign_rule(int sign, double degree, string vashya) =>
        Assert.Equal(vashya, RashiClasses.VashyaOf(sign, degree));

    [Fact]
    public void Avakhada_and_ashtakoota_read_the_same_classes()
    {
        // Moon 2 deg Cancer (Punarvasu) against Moon 2 deg Gemini (Mrigashira): Brahmin vs Shudra.
        var cancer = Ashtakoota.Side.FromMoon(92.0);
        var gemini = Ashtakoota.Side.FromMoon(62.0);
        var result = Ashtakoota.Assess(cancer, gemini);
        Assert.Equal("ashtakoota-parashari-2", result.RulesVersion);

        var varna = result.Categories.Single(category => category.Code == "Varna");
        Assert.Equal(1, varna.Score); // Brahmin (3) is not below Shudra (0). Version 1 scored this 0.
        Assert.Equal("Brahmin", Avakhada.Compute(92.0, 0, 0, null).Varna);

        // Leo against Leo: the same vashya class, 2 of 2.
        var leo = Ashtakoota.Side.FromMoon(125.0);
        Assert.Equal(2, Ashtakoota.Assess(leo, leo).Categories.Single(category => category.Code == "Vashya").Score);

        // Sagittarius second half is Chatushpada: against Aries (Chatushpada) that is the same class.
        var sagittariusLate = Ashtakoota.Side.FromMoon(262.0);
        var aries = Ashtakoota.Side.FromMoon(5.0);
        Assert.Equal(2, Ashtakoota.Assess(sagittariusLate, aries).Categories.Single(c => c.Code == "Vashya").Score);
        Assert.Equal("Chatushpada", Avakhada.Compute(262.0, 0, 0, null).Vashya);
    }
}
