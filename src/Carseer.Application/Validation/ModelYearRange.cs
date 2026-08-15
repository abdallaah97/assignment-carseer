namespace Carseer.Application.Validation;

public static class ModelYearRange
{
    public const int MinYear = 1900;

    public static int MaxYear => DateTime.UtcNow.Year + 1;

    public static bool IsValid(int year) => year >= MinYear && year <= MaxYear;
}
