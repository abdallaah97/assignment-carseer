namespace Carseer.Domain.Exceptions;

public sealed class NhtsaDataUnavailableException : Exception
{
    public NhtsaDataUnavailableException(string message) : base(message)
    {
    }

    public NhtsaDataUnavailableException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}
