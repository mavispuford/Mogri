namespace Mogri.Models;

/// <summary>
/// Represents the outcome of testing connectivity to a configured backend.
/// </summary>
public sealed record BackendConnectionTestResult(bool IsSuccess, string Message)
{
    public static BackendConnectionTestResult Success(string message) => new(true, message);

    public static BackendConnectionTestResult Failure(string message) => new(false, message);
}
