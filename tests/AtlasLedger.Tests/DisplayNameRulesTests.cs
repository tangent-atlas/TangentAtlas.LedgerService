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
        [InlineData("Tangent Atlas")]
        [InlineData("TangentAtIas Help")]
        [InlineData("Adm1n")]
        [InlineData("joe")]
        [InlineData("J0e 10")]
        [InlineData("s.h.i.t")]
        [InlineData("FuckYou")]
        public void OtherNamesAreRefusedWithAReason(string name) => Assert.NotEmpty(DisplayNameRules.ProblemsWith(DisplayNameRules.Clean(name)));

        [Fact]
        public void HalfACharacterIsRefused() => Assert.NotEmpty(DisplayNameRules.ProblemsWith(DisplayNameRules.Clean("Don \uD800")));   // a theory's data can't carry one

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
    }
}
