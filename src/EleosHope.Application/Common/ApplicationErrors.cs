using EleosHope.Domain.SharedKernel.Results;

namespace EleosHope.Application.Common;

public static class ApplicationErrors
{
    public static Error Forbidden(string message = "The current actor is not allowed to perform this operation.") =>
        new("auth.forbidden", message);

    public static Error NotFound(string entity) =>
        new("app.not_found", $"{entity} was not found.");

    public static Error Validation(string message) =>
        new("app.validation", message);
}
