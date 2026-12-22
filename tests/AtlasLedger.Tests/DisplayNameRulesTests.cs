// <copyright file="DisplayNameRulesTests.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Tests
{
    using AtlasLedger.Model;
    using Xunit;

    /// <summary>What a public name may be, and which names look the same.</summary>
    public sealed class DisplayNameRulesTests
    {
        [Theory]
        [InlineData("Don Airey")]
        [InlineData("José Núñez")]
        [InlineData("a_b-c.9")]
        [InlineData("Scunthorpe Fan")]
        [InlineData("Matsushita")]
        [InlineData("Nazir")]
        [InlineData("push it")]
        [InlineData("Joey")]
        [InlineData("Joe Smith")]
        [InlineData("123")]
        public void OrdinaryNamesAreAllowed(string name) => Assert.Empty(DisplayNameRules.ProblemsWith(name));

        [Theory]
        [InlineData("ab")]
        [InlineData("a name of twenty-five char")]
        [InlineData("---")]
        [InlineData("don@example.com")]
        [InlineData("Dоn Airey")] // a Cyrillic о
        [InlineData("Don\nAirey")]
        [InlineData("Don \uD800")]
        [InlineData("Tangent Atlas")]
        [InlineData("TangentAtIas Help")]
        [InlineData("Adm1n")]
        [InlineData("joe")]
        [InlineData("J0e 10")]
        [InlineData("s.h.i.t")]
        [InlineData("FuckYou")]
        public void OtherNamesAreRefusedWithAReason(string name) => Assert.NotEmpty(DisplayNameRules.ProblemsWith(DisplayNameRules.Clean(name)));

        [Theory]
        [InlineData("Don Airey", "D0n A1rey")]
        [InlineData("Don Airey", "DON_AIREY")]
        [InlineData("Don Airey", "don.airey")]
        [InlineData("José", "Jose")]
        [InlineData("Bill", "BiII")]
        [InlineData("Morning", "Moming")]
        [InlineData("Åse Bjørn", "ase bjorn")]
        public void NamesThatLookAlikeHaveOneKey(string name, string other) => Assert.Equal(DisplayNameRules.KeyOf(name), DisplayNameRules.KeyOf(other));

        [Fact]
        public void DifferentDigitsAreDifferentNames()
        {
            var keys = new System.Collections.Generic.HashSet<string>();
            for (var digit = 0; digit <= 9; digit++)
            {
                Assert.True(keys.Add(DisplayNameRules.KeyOf($"Team {digit}")));
            }
        }

        [Fact]
        public void TheLongestNameFitsItsKey()
        {
            var name = new string('Æ', DisplayNameRules.LongestDisplayName);
            Assert.Empty(DisplayNameRules.ProblemsWith(name));
            Assert.Equal(DisplayNameRules.LongestKey, DisplayNameRules.KeyOf(name).Length);
        }

        [Fact]
        public void SpacesAreTidied() => Assert.Equal("Don Airey", DisplayNameRules.Clean("  Don   Airey "));

        [Theory]
        [InlineData("Growth & Income (10%)", true)]
        [InlineData("成長", true)]
        [InlineData("", false)]
        [InlineData("A portfolio name of more than 32 c", false)]
        [InlineData("abc\u202Edef", false)] // reverses the text after it
        [InlineData("shit list", false)]
        public void PortfolioNamesAreFreer(string name, bool allowed) => Assert.Equal(allowed, DisplayNameRules.ProblemsWithPortfolioName(name).Count == 0);
    }
}
