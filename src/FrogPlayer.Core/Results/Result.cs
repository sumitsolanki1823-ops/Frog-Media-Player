namespace FrogPlayer.Core.Results;

public enum MediaErrorCode
{
    Unknown = 0,
    NotFound = 1,
    InvalidInput = 2,
    UnsupportedFormat = 3,
    SecurityViolation = 4,
    ProcessFailed = 5,
    HardwareDecodeFailed = 6,
    Cancelled = 7,
}

public sealed record MediaError(MediaErrorCode Code, string Message, Exception? Exception = null);

public readonly record struct Result<T, TError>
{
    private readonly T? _value;
    private readonly TError? _error;

    public Result(T value)
    {
        IsSuccess = true;
        _value = value;
        _error = default;
    }

    public Result(TError error)
    {
        IsSuccess = false;
        _value = default;
        _error = error;
    }

    public bool IsSuccess { get; }
    public bool IsFailure => !IsSuccess;

    public T Value => IsSuccess
        ? _value!
        : throw new InvalidOperationException("Cannot access Value on a failed Result.");

    public TError Error => IsFailure
        ? _error!
        : throw new InvalidOperationException("Cannot access Error on a successful Result.");
}

public static class Result
{
    public static Result<T, TError> Success<T, TError>(T value) => new(value);
    public static Result<T, TError> Failure<T, TError>(TError error) => new(error);
}
