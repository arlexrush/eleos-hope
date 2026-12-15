using EleosHope.Domain.Cases.Enums;
using EleosHope.Domain.SharedKernel.Base;

namespace EleosHope.Domain.Cases.ValueObjects;

public sealed class Consent : ValueObject
{
    // For EF Core materialisation.
    protected Consent() { }

    private Consent(ConsentStatus status, string? note)
    {
        Status = status;
        Note = note;
    }

    public ConsentStatus Status { get; private set; }
    public string? Note { get; private set; }

    public static Consent Unknown() => new(ConsentStatus.Unknown, null);
    public static Consent Granted(string? note = null) => new(ConsentStatus.Granted, note);
    public static Consent Refused(string? note = null) => new(ConsentStatus.Refused, note);

    protected override IEnumerable<object?> GetEqualityComponents()
    {
        yield return Status;
        yield return Note;
    }
}
