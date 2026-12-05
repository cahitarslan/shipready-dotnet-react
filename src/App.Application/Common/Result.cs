namespace App.Application.Common;

public enum ErrorKind
{
    Validation,
    NotFound,
    Conflict,
}

/// <summary>An expected failure of a use case. Messages are safe to show to the caller.</summary>
public sealed record Failure(ErrorKind Kind, string Field, string Message)
{
    public static Failure Validation(string field, string message) => new(ErrorKind.Validation, field, message);

    public static Failure NotFound() => new(ErrorKind.NotFound, string.Empty, "The resource was not found.");

    public static Failure Conflict(string message) => new(ErrorKind.Conflict, string.Empty, message);
}

/// <summary>Success value or an expected <see cref="Failure"/>; unexpected failures stay exceptions.</summary>
public sealed class Result<T>
{
    private Result(T? value, Failure? error)
    {
        Value = value;
        Error = error;
    }

    public T? Value { get; }

    public Failure? Error { get; }

    public bool IsSuccess => Error is null;

#pragma warning disable CA1000 // Static factories on a generic result type are the clearest call site.
    public static Result<T> Success(T value) => new(value, null);

    public static Result<T> Fail(Failure error) => new(default, error);
#pragma warning restore CA1000
}
