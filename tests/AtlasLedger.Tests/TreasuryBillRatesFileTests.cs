// <copyright file="TreasuryBillRatesFileTests.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Tests
{
    extern alias server;

    using System;
    using server::AtlasLedger.Server.Market;
    using Xunit;

    /// <summary>
    /// The Treasury's daily bill rates file, read: the 13-week coupon equivalent as a fraction; anything that isn't the file
    /// (an error page served with 200) fails loudly, so stored rates are kept rather than replaced by nothing.
    /// </summary>
    public sealed class TreasuryBillRatesFileTests
    {
        [Fact]
        public void TheThirteenWeekCouponEquivalentIsRead()
        {
            const string File = "Date,\"4 WEEKS BANK DISCOUNT\",\"4 WEEKS COUPON EQUIVALENT\",\"13 WEEKS BANK DISCOUNT\",\"13 WEEKS COUPON EQUIVALENT\"\r\n"
                + "12/31/2025,3.59,3.65,3.57,3.65\r\n"
                + "12/30/2025,3.60,3.66,3.58,3.66\r\n";

            var rates = EodhdTreasurySource.ReadTreasuryBillRates(File);

            Assert.Equal([new DailyRate(new DateOnly(2025, 12, 31), 0.0365m), new DailyRate(new DateOnly(2025, 12, 30), 0.0366m)], rates);
        }

        [Fact]
        public void AnErrorPageFails()
        {
            const string Page = "<!doctype html><html lang=en-us><head><meta charset=utf-8><title>Page not found</title></head></html>";

            var exception = Assert.Throws<InvalidOperationException>(() => EodhdTreasurySource.ReadTreasuryBillRates(Page));

            Assert.Contains("<!doctype html>", exception.Message, StringComparison.Ordinal);
        }

        [Fact]
        public void ANewYearsEmptyFileHasNoRates() =>
            Assert.Empty(EodhdTreasurySource.ReadTreasuryBillRates(string.Empty));
    }
}
