using FluentValidation;
using Microsoft.AspNetCore.Http;

namespace LateNot.Schedule.Features;

internal static class ValidationResults
{
    /// <summary>Returns a 400 ValidationProblem when <paramref name="instance"/> is invalid, otherwise null.</summary>
    public static IResult? ToProblem<T>(this IValidator<T> validator, T instance)
    {
        var result = validator.Validate(instance);
        return result.IsValid ? null : Results.ValidationProblem(result.ToDictionary());
    }
}
