using System.Diagnostics;
using App.Application.Common;

namespace App.Api.Endpoints;

public static class ErrorMapping
{
    /// <summary>Maps an expected use-case error to an RFC 9457 problem response.</summary>
    public static IResult ToProblem(this Failure error) => error.Kind switch
    {
        ErrorKind.Validation => TypedResults.ValidationProblem(new Dictionary<string, string[]> { [error.Field] = [error.Message] }),
        ErrorKind.NotFound => TypedResults.Problem(statusCode: StatusCodes.Status404NotFound, title: error.Message),
        ErrorKind.Conflict => TypedResults.Problem(statusCode: StatusCodes.Status409Conflict, title: error.Message),
        _ => throw new UnreachableException(),
    };
}
