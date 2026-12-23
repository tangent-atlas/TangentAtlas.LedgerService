// <copyright file="AvatarController.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Server.Community
{
    using System;
    using System.Threading;
    using System.Threading.Tasks;
    using Microsoft.AspNetCore.Authorization;
    using Microsoft.AspNetCore.Mvc;

    /// <summary>Serves people's pictures.  A picture's key is random and says nothing of whose it is.</summary>
    [ApiController]
    [Authorize]
    [Route("v1/avatars/{avatarId:guid}")]
    public sealed class AvatarController : ControllerBase
    {
        private readonly ICommunityStore store;

        /// <summary>Initializes a new instance of the <see cref="AvatarController"/> class.</summary>
        /// <param name="store">The pictures.</param>
        public AvatarController(ICommunityStore store)
        {
            this.store = store;
        }

        /// <summary>Gets a picture.</summary>
        /// <param name="avatarId">Its key.</param>
        /// <param name="cancellationToken">Cancels the request.</param>
        /// <returns>The PNG; 404 if there is none, or no longer.</returns>
        [HttpGet]
        [Authorize(Policy = CommunityAccess.Read)]
        public async Task<IActionResult> GetAsync(Guid avatarId, CancellationToken cancellationToken)
        {
            if (await this.store.ReadAvatarAsync(avatarId, cancellationToken).ConfigureAwait(false) is not { } png)
            {
                return this.NotFound();
            }

            // A new picture has a new key, so this one never changes.
            this.Response.Headers.CacheControl = "private, max-age=31536000, immutable";
            this.Response.Headers.XContentTypeOptions = "nosniff";
            return this.File(png, "image/png");
        }
    }
}
