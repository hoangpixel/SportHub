namespace SportHub.API.Exceptions;

public sealed class TeamException(int statusCode, string message) : Exception(message)
{
    public int StatusCode { get; } = statusCode;
}
