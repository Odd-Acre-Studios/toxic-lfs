using Estranged.Lfs.Api.Filters;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace Estranged.Lfs.Api.Controllers
{
    // toxic-lfs: locking is not supported. Every locks route git-lfs calls answers 501 Not Implemented,
    // which git-lfs treats as "no locking API" and stops checking locks for that remote.
    [Route("{project}/locks")]
    [ValidateProject]
    public class LocksController : ControllerBase
    {
        public const string Message = "File locking is not supported by this Git LFS server.";

        [HttpGet]
        [HttpPost]
        [HttpPost("verify")]
        [HttpPost("{id}/unlock")]
        public IActionResult NotImplemented()
        {
            return StatusCode(StatusCodes.Status501NotImplemented, new { message = Message });
        }
    }
}
