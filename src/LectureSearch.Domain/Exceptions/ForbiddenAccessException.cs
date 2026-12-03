namespace LectureSearch.Domain.Exceptions;

public sealed class ForbiddenAccessException : Exception
{
    public ForbiddenAccessException(string message = "Access denied") : base(message) { }
}
