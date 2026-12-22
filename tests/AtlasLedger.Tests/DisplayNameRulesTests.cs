// <copyright file="DisplayNameRulesTests.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Tests
{
    using AtlasLedger.Model;
    using Xunit;

    /// <summary>Which portfolio names may be shown to others.</summary>
    public sealed class DisplayNameRulesTests
    {
        [Theory]
        [InlineData("Growth & Income (10%)")]
        [InlineData("成長")]
        [InlineData("José Núñez")]
        [InlineData("Scunthorpe Fan")]
        [InlineData("Matsushita")]
        [InlineData("Nazir")]
        [InlineData("push it")]
        [InlineData("Joe 10")]
        [InlineData("1")]
        public void OrdinaryNamesAreAllowed(string name) => Assert.Empty(DisplayNameRules.ProblemsWith(name));

        [Theory]
        [InlineData("")]
        [InlineData("A portfolio name of more than 32 c")]
        [InlineData("Don\nAirey")]
        [InlineData("abc\u202Edef")] // reverses the text after it
        [InlineData("Tangent Atlas")]
        [InlineData("TangentAtIas Help")]
        [InlineData("s.h.i.t")]
        [InlineData("shit list")]
        [InlineData("FuckYou")]
        public void OtherNamesAreRefusedWithAReason(string name) => Assert.NotEmpty(DisplayNameRules.ProblemsWith(DisplayNameRules.Clean(name)));

        [Fact]
        public void HalfACharacterIsRefused() => Assert.NotEmpty(DisplayNameRules.ProblemsWith(DisplayNameRules.Clean("Don \uD800")));   // a theory's data can't carry one

        [Fact]
        public void SpacesAreTidied() => Assert.Equal("Steady Growth", DisplayNameRules.Clean("  Steady   Growth "));
    }
}
