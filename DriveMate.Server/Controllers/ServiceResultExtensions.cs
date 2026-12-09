using DriveMate.Server.Services;
using Microsoft.AspNetCore.Mvc;

namespace DriveMate.Server.Controllers;

/// <summary>Turns a service's answer into an HTTP response, the same way for every controller.</summary>
public static class ServiceResultExtensions
{
    public static ActionResult<T> ToActionResult<T>(this ControllerBase controller, ServiceResult<T> result)
    {
        if (result.Ok) return result.Value!;
        var error = result.Error!;
        // Not found has no message on purpose: it doesn't reveal whether someone else's booking exists.
        if (error.Status == StatusCodes.Status404NotFound && error.Title is null) return controller.NotFound();
        return controller.Problem(statusCode: error.Status, title: error.Title);
    }
}
