using Estranged.Lfs.Data;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;

namespace Estranged.Lfs.Api.Filters
{
    /// <summary>
    /// toxic-lfs: rejects requests whose {project} route value is not a valid project name, before the
    /// action runs. It runs after the global BasicAuthFilter, so unauthenticated callers always get a 401.
    /// </summary>
    public sealed class ValidateProjectAttribute : ActionFilterAttribute
    {
        public const string RouteKey = "project";

        public override void OnActionExecuting(ActionExecutingContext context)
        {
            string project = context.RouteData.Values.TryGetValue(RouteKey, out object value) ? value as string : null;

            if (!LfsProject.IsValid(project))
            {
                context.Result = new ObjectResult(new { message = $"Invalid project name. Use the URL .../lfs/<project>, where <project> matches {LfsProject.Pattern}." })
                {
                    StatusCode = StatusCodes.Status400BadRequest
                };
            }
        }
    }
}
