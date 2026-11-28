namespace SportHub.API.Exceptions;

public sealed class TournamentException(int statusCode, string message) : Exception(message)
{
    public int StatusCode { get; } = statusCode;
}
