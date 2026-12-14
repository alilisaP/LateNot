using FluentValidation;
using Microsoft.AspNetCore.Http;

namespace LateNot.Schedule.Features;

internal static class ValidationResults
{
    public static IResult? ToProblem<T>(this IValidator<T> validator, T instance)
    {
        var result = validator.Validate(instance);
        return result.IsValid ? null : Results.ValidationProblem(result.ToDictionary());
    }
}
