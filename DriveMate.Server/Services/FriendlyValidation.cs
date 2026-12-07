using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Infrastructure;
using Microsoft.AspNetCore.Mvc.ModelBinding;

namespace DriveMate.Server.Services;

/// <summary>
/// Turns the technical "JSON value could not be converted" errors into plain sentences people can act on.
/// They happen when the request has a value the server doesn't know (e.g. an old server and a new payment
/// method) or isn't valid JSON. Normal validation messages (the [Required] / [Range] ones we write) are kept.
/// </summary>
public static partial class FriendlyValidation
{
    /// <summary>Plain names for the fields people are most likely to see this on.</summary>
    private static readonly Dictionary<string, string> FieldNames = new(StringComparer.OrdinalIgnoreCase)
    {
        ["method"] = "payment method",
        ["handover"] = "way to get the car",
        ["kind"] = "charge type",
        ["type"] = "vehicle type",
        ["transmission"] = "transmission",
        ["fuelType"] = "fuel type",
        ["stage"] = "trip step",
        ["start"] = "pick-up date",
        ["end"] = "return date",
    };

    public static IActionResult Response(ActionContext context)
    {
        var factory = context.HttpContext.RequestServices.GetRequiredService<ProblemDetailsFactory>();
        var problem = factory.CreateValidationProblemDetails(context.HttpContext, context.ModelState);

        // JSON problems have keys like "$.method" or "$.charges[0].kind" (or just "$" if the body isn't JSON).
        var jsonKeys = context.ModelState.Keys.Where(k => k.StartsWith('$')).ToList();
        if (jsonKeys.Count > 0)
        {
            problem.Errors.Clear();
            foreach (var key in jsonKeys)
                problem.Errors[Field(key) ?? "request"] = [Message(key)];
        }

        return new BadRequestObjectResult(problem) { ContentTypes = { "application/problem+json" } };
    }

    /// <summary>"$.charges[0].kind" → "kind"; "$" → null.</summary>
    private static string? Field(string key)
    {
        var last = key.Split('.').Last();
        var name = IndexSuffix().Replace(last, "");
        return name is "" or "$" ? null : name;
    }

    private static string Message(string key) => Field(key) is { } field
        ? $"The {FieldNames.GetValueOrDefault(field, field)} you chose isn't one we accept. Please choose again from the list. If this keeps happening, refresh the page."
        : "Something in the form couldn't be read. Please refresh the page and try again.";

    [GeneratedRegex(@"\[\d+\]")]
    private static partial Regex IndexSuffix();
}
