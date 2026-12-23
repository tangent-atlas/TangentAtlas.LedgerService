// <copyright file="PersonDetailsRules.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Server.People
{
    using System;
    using System.Collections.Generic;
    using System.Linq;
    using System.Net.Mail;
    using System.Text.RegularExpressions;

    /// <summary>What a person's details may say.  Nothing is required; what is given must be the kind of thing it is.</summary>
    public static partial class PersonDetailsRules
    {
        /// <summary>The most characters in any one answer.</summary>
        public const int Longest = 100;

        /// <summary>Tidies the details: spaces trimmed, blanks dropped, numbers reduced to what identifies them.</summary>
        /// <param name="details">The details as typed.</param>
        /// <returns>The details to check and keep.</returns>
        public static PersonDetails Clean(PersonDetails details)
        {
            ArgumentNullException.ThrowIfNull(details);
            var clean = Trimmed(details with { });
            clean.HomeAddress = Clean(details.HomeAddress);
            clean.MailingAddress = Clean(details.MailingAddress);
            clean.EmployerAddress = Clean(details.EmployerAddress);
            clean.TrustedContactAddress = Clean(details.TrustedContactAddress);
            clean.TaxId = clean.TaxIdType is "Ssn" or "Itin" ? clean.TaxId?.Replace("-", string.Empty, StringComparison.Ordinal).Replace(" ", string.Empty, StringComparison.Ordinal) : clean.TaxId;
            return clean;
        }

        /// <summary>
        /// Completes a change with the numbers it leaves alone.  A number goes with its kind: a different kind needs its own
        /// number, and no kind means no number.
        /// </summary>
        /// <param name="change">The details as changed, cleaned.</param>
        /// <param name="current">The details as kept.</param>
        /// <returns>The details to keep.</returns>
        public static PersonDetails Merge(PersonDetails change, PersonDetails current)
        {
            ArgumentNullException.ThrowIfNull(change);
            ArgumentNullException.ThrowIfNull(current);
            return change with
            {
                TaxId = change.TaxIdType == null ? null : change.TaxId ?? (change.TaxIdType == current.TaxIdType ? current.TaxId : null),
                DocumentNumber = change.DocumentType == null ? null : change.DocumentNumber ?? (change.DocumentType == current.DocumentType ? current.DocumentNumber : null),
                TaxIdEnding = null,
                DocumentNumberEnding = null,
            };
        }

        /// <summary>The details as they are answered: the numbers by their endings only.</summary>
        /// <param name="details">The details as kept.</param>
        /// <returns>The details to answer with.</returns>
        public static PersonDetails Mask(PersonDetails details)
        {
            ArgumentNullException.ThrowIfNull(details);
            return details with { TaxId = null, TaxIdEnding = Ending(details.TaxId), DocumentNumber = null, DocumentNumberEnding = Ending(details.DocumentNumber) };
        }

        /// <summary>Why details can't be kept.</summary>
        /// <param name="details">The details, cleaned.</param>
        /// <param name="today">The date.</param>
        /// <returns>The reasons, in words for the person and never repeating what they typed; none if they can be.</returns>
        public static IReadOnlyList<string> ProblemsWith(PersonDetails details, DateOnly today)
        {
            ArgumentNullException.ThrowIfNull(details);
            var problems = new List<string>();
            void Check(bool isWrong, string reason)
            {
                if (isWrong && !problems.Contains(reason))
                {
                    problems.Add(reason);
                }
            }

            PersonAddress?[] addresses = [details.HomeAddress, details.MailingAddress, details.EmployerAddress, details.TrustedContactAddress];
            Check(Texts(details).Concat(addresses.OfType<PersonAddress>().SelectMany(Texts)).Any(text => text.Length > Longest || text.Any(char.IsControl)), $"Use at most {Longest} characters in each box, on one line.");

            var earliest = new DateOnly(1900, 1, 1);
            Check(details.DateOfBirth is { } born && (born < earliest || born > today), "Check your date of birth.");
            Check(details.DocumentIssuedOn is { } issued && (issued < earliest || issued > today), "Check the date your ID was issued.");
            Check(details.DocumentExpiresOn is { } expires && expires < (details.DocumentIssuedOn ?? earliest), "Check the date your ID expires.");
            Check(details.VisaExpiresOn < earliest, "Check the date your visa expires.");
            Check(details.Dependents is < 0 or > 30, "Check the number of dependents.");

            Check(details.TaxIdType == "Ssn" && details.TaxId is { } ssn && !SocialSecurityNumber().IsMatch(ssn), "Check your Social Security number.");
            Check(details.TaxIdType == "Itin" && details.TaxId is { } itin && !TaxpayerNumber().IsMatch(itin), "Check your ITIN: it has nine digits and starts with 9.");
            Check(details.TaxIdType != null && details.TaxId == null, "Enter your taxpayer number.");
            Check(details.DocumentType != null && details.DocumentNumber == null, "Enter your ID's number.");

            Check(new[] { details.Phone, details.TrustedContactPhone }.OfType<string>().Any(phone => !Telephone().IsMatch(phone) || phone.Count(char.IsAsciiDigit) is < 7 or > 15), "Check the phone number.");
            Check(details.TrustedContactEmail is { } email && !(MailAddress.TryCreate(email, out var parsed) && parsed.Address == email), "Check your trusted contact's email address.");
            foreach (var address in addresses.OfType<PersonAddress>().Where(address => address.Country == "USA"))
            {
                Check(address.State is { } state && !TwoLetters().IsMatch(state), "Choose a state.");
                Check(address.PostalCode is { } code && !ZipCode().IsMatch(code), "Check the ZIP code.");
            }

            Check(details.HomeAddress?.Street is { } street && PostOfficeBox().IsMatch(street), "Your home address can't be a PO box. Give it as your mailing address.");

            var countries = new[] { details.CountryOfBirth, details.CountryOfCitizenship, details.CountryOfTaxResidence, details.DocumentCountry }.Concat(addresses.Select(address => address?.Country));
            (string? Answer, IReadOnlyList<string> Choices)[] choices =
            [
                (details.UnitedStatesStatus, PersonChoices.UnitedStatesStatuses),
                (details.MaritalStatus, PersonChoices.MaritalStatuses),
                (details.TaxIdType, PersonChoices.TaxIdTypes),
                (details.DocumentType, PersonChoices.DocumentTypes),
                (details.EmploymentStatus, PersonChoices.EmploymentStatuses),
                (details.AnnualIncome, PersonChoices.Amounts),
                (details.LiquidNetWorth, PersonChoices.Amounts),
                (details.TotalNetWorth, PersonChoices.Amounts),
                (details.SourceOfFunds, PersonChoices.SourcesOfFunds),
                (details.StockExperience, PersonChoices.Experience),
                (details.OptionExperience, PersonChoices.Experience),
                (details.InvestmentObjective, PersonChoices.Objectives),
                (details.TimeHorizon, PersonChoices.Horizons),
                (details.RiskTolerance, PersonChoices.RiskTolerances),
                (details.LiquidityNeed, PersonChoices.LiquidityNeeds),
            ];
            Check(countries.OfType<string>().Any(country => !ThreeLetters().IsMatch(country)) || choices.Any(choice => choice.Answer != null && !choice.Choices.Contains(choice.Answer)), "Choose from the list.");
            return problems;
        }

        private static string? Ending(string? number) => number is { Length: > 4 } ? number[^4..] : number == null ? null : "****";

        private static PersonAddress? Clean(PersonAddress? address) =>
            address == null || Trimmed(address with { }) is not { } clean || !Texts(clean with { Country = null }).Any() ? null : clean;

        private static T Trimmed<T>(T row)
            where T : class
        {
            foreach (var property in typeof(T).GetProperties().Where(property => property.PropertyType == typeof(string)))
            {
                property.SetValue(row, ((string?)property.GetValue(row))?.Trim() is { Length: > 0 } text ? text : null);
            }

            return row;
        }

        private static IEnumerable<string> Texts<T>(T row)
            where T : class =>
            typeof(T).GetProperties().Where(property => property.PropertyType == typeof(string)).Select(property => (string?)property.GetValue(row)).OfType<string>();

        // Numbers the Social Security Administration never issues are mistakes.
        [GeneratedRegex("^(?!000|666|9)[0-9]{3}(?!00)[0-9]{2}(?!0000)[0-9]{4}$")]
        private static partial Regex SocialSecurityNumber();

        [GeneratedRegex("^9[0-9]{8}$")]
        private static partial Regex TaxpayerNumber();

        [GeneratedRegex("^[+]?[0-9 ().-]+$")]
        private static partial Regex Telephone();

        [GeneratedRegex("^[0-9]{5}(-[0-9]{4})?$")]
        private static partial Regex ZipCode();

        [GeneratedRegex("^[A-Z]{2}$")]
        private static partial Regex TwoLetters();

        [GeneratedRegex("^[A-Z]{3}$")]
        private static partial Regex ThreeLetters();

        [GeneratedRegex(@"^\s*p\.?\s*o\.?\s*box\b", RegexOptions.IgnoreCase)]
        private static partial Regex PostOfficeBox();
    }
}
