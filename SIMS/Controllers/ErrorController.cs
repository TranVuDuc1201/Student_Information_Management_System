
using System.Diagnostics;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SIMS.Models;

namespace SIMS.Controllers
{
    [AllowAnonymous]
    [IgnoreAntiforgeryToken]
    [ResponseCache(
        Duration = 0,
        Location = ResponseCacheLocation.None,
        NoStore = true)]
    public class ErrorController : Controller
    {
        [Route("Error/{statusCode:int}")]
        public IActionResult HandleError(int statusCode)
        {
            if (statusCode < 400 || statusCode > 599)
            {
                statusCode = 404;
            }

            Response.StatusCode = statusCode;

            var model = new ErrorViewModel
            {
                RequestId = Activity.Current?.Id
                    ?? HttpContext.TraceIdentifier
            };

            switch (statusCode)
            {
                case 404:
                    return View("~/Views/Shared/NotFound.cshtml");

                case 403:
                    return View("~/Views/Shared/AccessDenied.cshtml");

                default:
                    return View("~/Views/Shared/Error.cshtml", model);
            }
        }
    }
}
