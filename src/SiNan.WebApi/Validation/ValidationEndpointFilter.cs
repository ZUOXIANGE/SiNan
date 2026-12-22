using FluentValidation;
using FluentValidation.Results;
using Microsoft.AspNetCore.Http;

namespace SiNan.WebApi.Validation;

/// <summary>
/// Validates the request body of an endpoint before the handler runs and answers
/// with a validation problem instead of letting invalid input reach the domain.
/// </summary>
internal sealed class ValidationEndpointFilter<TRequest> : IEndpointFilter
    where TRequest : class
{
    public async ValueTask<object?> InvokeAsync(
        EndpointFilterInvocationContext context,
        EndpointFilterDelegate next)
    {
        var request = context.Arguments.OfType<TRequest>().FirstOrDefault();

        if (request is null)
        {
            return await next(context);
        }

        var validator = context.HttpContext.RequestServices.GetService<IValidator<TRequest>>();

        if (validator is null)
        {
            return await next(context);
        }

        var result = await validator.ValidateAsync(request, context.HttpContext.RequestAborted);

        if (result.IsValid)
        {
            return await next(context);
        }

        return Results.ValidationProblem(ToErrors(result));
    }

    private static Dictionary<string, string[]> ToErrors(ValidationResult result) =>
        result.Errors
            .GroupBy(error => error.PropertyName, StringComparer.Ordinal)
            .ToDictionary(
                group => group.Key,
                group => group.Select(error => error.ErrorMessage).Distinct(StringComparer.Ordinal).ToArray(),
                StringComparer.Ordinal);
}

internal static class ValidationEndpointExtensions
{
    /// <summary>Runs the registered validator for <typeparamref name="TRequest"/> before the handler.</summary>
    public static RouteHandlerBuilder WithValidation<TRequest>(this RouteHandlerBuilder builder)
        where TRequest : class =>
        builder.AddEndpointFilter(new ValidationEndpointFilter<TRequest>());
}
