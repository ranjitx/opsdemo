using Microsoft.AspNetCore.Http;

namespace Shared.Utility;

public record ApiResponse<T>(bool Success, T? Data, string? Error, string CorrelationId);

public static class ApiResponses
{
    public static IResult Ok<T>(this HttpContext c, T data, int status = 200) =>
        Results.Json(new ApiResponse<T>(true, data, null, c.TraceIdentifier), statusCode: status);

    public static IResult Fail(this HttpContext c, string error, int status) =>
        Results.Json(new ApiResponse<object>(false, null, error, c.TraceIdentifier), statusCode: status);
}
