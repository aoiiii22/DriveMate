namespace DriveMate.Server.Services;

/// <summary>
/// Why a service said no: the HTTP status and the message for the user.
/// Services don't know about HTTP responses; the controller turns this into one (see ServiceResultExtensions).
/// </summary>
public record ServiceError(int Status, string? Title)
{
    public static ServiceError NotFound() => new(StatusCodes.Status404NotFound, null);
    public static ServiceError BadRequest(string title) => new(StatusCodes.Status400BadRequest, title);
    public static ServiceError Forbidden(string title) => new(StatusCodes.Status403Forbidden, title);
    public static ServiceError Conflict(string title) => new(StatusCodes.Status409Conflict, title);
}

/// <summary>Either a value (it worked) or a <see cref="ServiceError"/> (it didn't).</summary>
public readonly record struct ServiceResult<T>(T? Value, ServiceError? Error)
{
    public bool Ok => Error is null;

    // "return dto;" or "return ServiceError.NotFound();" both work inside a service method.
    public static implicit operator ServiceResult<T>(T value) => new(value, null);
    public static implicit operator ServiceResult<T>(ServiceError error) => new(default, error);
}
