// <copyright file="ProfileController.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Server.Community
{
    using System;
    using System.Threading;
    using System.Threading.Tasks;
    using AtlasLedger.Model;
    using Microsoft.AspNetCore.Authorization;
    using Microsoft.AspNetCore.Http;
    using Microsoft.AspNetCore.Mvc;

    /// <summary>A person's own public profile: the name and picture others see.  Nobody can read or change another's here.</summary>
    [ApiController]
    [Authorize]
    [Route("v1/me/profile")]
    public sealed class ProfileController : ControllerBase
    {
        /// <summary>The side of an avatar, in pixels: our page crops to it before sending.</summary>
        public const int AvatarSide = 256;

        /// <summary>The most bytes in an uploaded avatar.</summary>
        public const int LargestAvatar = 300 * 1024;

        private readonly ICommunityStore store;

        private readonly TimeProvider timeProvider;

        /// <summary>Initializes a new instance of the <see cref="ProfileController"/> class.</summary>
        /// <param name="store">The profiles.</param>
        /// <param name="timeProvider">The clock.</param>
        public ProfileController(ICommunityStore store, TimeProvider timeProvider)
        {
            this.store = store;
            this.timeProvider = timeProvider;
        }

        /// <summary>Gets the caller's profile.</summary>
        /// <param name="cancellationToken">Cancels the request.</param>
        /// <returns>The profile; 404 for a caller with none, a tool included.</returns>
        [HttpGet]
        [Authorize(Policy = CommunityAccess.Read)]
        public async Task<ActionResult<PublicProfile>> GetAsync(CancellationToken cancellationToken) =>
            this.User.TryGetPerson(out var person) && await this.store.FindProfileAsync(person.Value, cancellationToken).ConfigureAwait(false) is { } profile
                ? ToPublic(profile)
                : this.NotFound();

        /// <summary>Sets the caller's display name, making their profile the first time.</summary>
        /// <param name="request">The name.</param>
        /// <param name="cancellationToken">Cancels the request.</param>
        /// <returns>The profile; 409 for a name someone else has; 422, with the reasons, for one that isn't allowed or was changed too recently.</returns>
        [HttpPut]
        [Authorize(Policy = CommunityAccess.Write)]
        public async Task<ActionResult<PublicProfile>> SetDisplayNameAsync([FromBody] DisplayNameRequest request, CancellationToken cancellationToken)
        {
            ArgumentNullException.ThrowIfNull(request);
            if (!this.User.TryGetPerson(out var person))
            {
                return this.NotFound();
            }

            var name = DisplayNameRules.Clean(request.DisplayName);
            if (DisplayNameRules.ProblemsWith(name) is { Count: > 0 } problems)
            {
                return this.NotAllowed(problems);
            }

            var (outcome, profile) = await this.store.SetDisplayNameAsync(person.Value, name, this.timeProvider.GetUtcNow(), cancellationToken).ConfigureAwait(false);
            return outcome switch
            {
                DisplayNameOutcome.Taken => this.Problem(statusCode: StatusCodes.Status409Conflict, title: "That name is taken.", detail: "Someone has that name, or one that looks like it."),
                DisplayNameOutcome.TooSoon => this.NotAllowed([$"You can change your name once every {CommunityRules.NameChangeWait.Days} days."]),
                _ => ToPublic(profile!),
            };
        }

        /// <summary>
        /// Replaces the caller's picture.  What is kept is a new file made from the picture's pixels, so nothing else in the
        /// upload (a place, a script, another file) is ever served.
        /// </summary>
        /// <param name="cancellationToken">Cancels the request.</param>
        /// <returns>The profile; 413 for a file too large; 422 for one that isn't a PNG of the right size, or with no profile to put it on.</returns>
        [HttpPut("avatar")]
        [Authorize(Policy = CommunityAccess.Write)]
        [Consumes("image/png")]
        public async Task<ActionResult<PublicProfile>> SetAvatarAsync(CancellationToken cancellationToken)
        {
            if (!this.User.TryGetPerson(out var person))
            {
                return this.NotFound();
            }

            // Read one byte past the limit and no further, whatever length the request claims.
            var upload = new byte[LargestAvatar + 1];
            var length = this.Request.ContentLength > LargestAvatar ? upload.Length : await this.Request.Body.ReadAtLeastAsync(upload, upload.Length, throwOnEndOfStream: false, cancellationToken).ConfigureAwait(false);
            if (length > LargestAvatar)
            {
                return this.Problem(statusCode: StatusCodes.Status413PayloadTooLarge, title: "That picture is too large.", detail: $"Send at most {LargestAvatar / 1024} KB.");
            }

            if (PngPicture.Decode(upload[..length], (width, height) => width == AvatarSide && height == AvatarSide) is not { } picture)
            {
                return this.NotAllowed([$"Send a PNG, {AvatarSide} by {AvatarSide} pixels."]);
            }

            return await this.store.SetAvatarAsync(person.Value, picture.Encode(), this.timeProvider.GetUtcNow(), cancellationToken).ConfigureAwait(false) is { } profile
                ? ToPublic(profile)
                : this.NotAllowed(["Choose a display name first."]);
        }

        /// <summary>Removes the caller's picture, leaving their initials.</summary>
        /// <param name="cancellationToken">Cancels the request.</param>
        /// <returns>204, whether or not there was one.</returns>
        [HttpDelete("avatar")]
        [Authorize(Policy = CommunityAccess.Write)]
        public async Task<IActionResult> RemoveAvatarAsync(CancellationToken cancellationToken)
        {
            if (!this.User.TryGetPerson(out var person))
            {
                return this.NotFound();
            }

            await this.store.SetAvatarAsync(person.Value, null, this.timeProvider.GetUtcNow(), cancellationToken).ConfigureAwait(false);
            return this.NoContent();
        }

        private static PublicProfile ToPublic(StoredProfile profile) =>
            new(profile.ProfileId, profile.DisplayName, profile.AvatarId, profile.NameChangedAt + CommunityRules.NameChangeWait);
    }
}
