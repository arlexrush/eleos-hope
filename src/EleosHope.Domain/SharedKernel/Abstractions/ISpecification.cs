namespace EleosHope.Domain.SharedKernel.Abstractions;

public interface ISpecification<T>
{
    bool IsSatisfiedBy(T candidate);
}
