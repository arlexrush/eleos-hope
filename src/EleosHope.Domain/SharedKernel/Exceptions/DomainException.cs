namespace EleosHope.Domain.SharedKernel.Exceptions;

/// <summary>An invariant was violated in a way the caller cannot recover from as data.</summary>
public class DomainException(string message) : Exception(message);
