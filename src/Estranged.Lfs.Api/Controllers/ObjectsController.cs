using Estranged.Lfs.Api.Entities;
using Estranged.Lfs.Api.Filters;
using Estranged.Lfs.Data;
using Microsoft.AspNetCore.Mvc;
using System;
using System.Threading;
using System.Threading.Tasks;

namespace Estranged.Lfs.Api.Controllers
{
    // toxic-lfs: every route is scoped to a project, e.g. /lfs/<project>/objects/batch.
    [Route("{project}/objects")]
    [ValidateProject]
    public class ObjectsController : ControllerBase
    {
        private readonly IObjectManager objectManager;

        public ObjectsController(IObjectManager objectManager)
        {
            this.objectManager = objectManager;
        }

        private CancellationToken GenerateTimeoutToken() => new CancellationTokenSource(TimeSpan.FromSeconds(25)).Token;

        [HttpPost("batch")]
        public async Task<BatchResponse> BatchAsync(string project, [FromBody] BatchRequest request)
        {
            if (request.Operation == LfsOperation.Upload)
            {
                return new BatchResponse
                {
                    Transfer = "basic",
                    Objects = await objectManager.UploadObjects(project, request.Objects, GenerateTimeoutToken())
                                                 .ConfigureAwait(false)
                };
            }

            if (request.Operation == LfsOperation.Download)
            {
                return new BatchResponse
                {
                    Transfer = "basic",
                    Objects = await objectManager.DownloadObjects(project, request.Objects, GenerateTimeoutToken())
                                                 .ConfigureAwait(false)
                };
            }

            throw new Exception("Method not implemented");
        }
    }
}
