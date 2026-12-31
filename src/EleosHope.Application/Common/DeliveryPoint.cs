using EleosHope.Domain.Cases.Aggregates;

namespace EleosHope.Application.Common;

/// <summary>
/// Exact meeting point for a delivery (real failure 2026-12-31: the
/// provider accepted and still only had the neighbourhood, so the
/// resource could not be brought anywhere). This is the reporting
/// monitor's consented scene point — where the monitor waits to
/// receive the resource — never the identity or data of the person
/// affected. It is revealed only after acceptance, only to the
/// provider who accepted (and to the reporting monitor, whose point
/// it is): never in a proposal, never to third parties, and never
/// through email/Telegram/inbox summaries, only in authenticated
/// agent responses (accept_commitment, get_case_status,
/// list_my_incidents).
/// </summary>
public sealed record DeliveryPoint(
    double Latitude,
    double Longitude,
    string PublicArea,
    string Instructions)
{
    public static DeliveryPoint For(CareCase careCase) => new(
        careCase.ExactLocation.Latitude,
        careCase.ExactLocation.Longitude,
        careCase.PublicLocation.Area,
        "Punto de encuentro del monitor que reportó la incidencia, " +
        "en " + careCase.PublicLocation.Area + ": lleva el recurso a " +
        "estas coordenadas y entrégaselo al monitor. Es el punto que " +
        "el monitor consintió al reportar; no identifica a la persona " +
        "afectada. No lo compartas con nadie más que con quien lleva " +
        "el recurso.");
}
