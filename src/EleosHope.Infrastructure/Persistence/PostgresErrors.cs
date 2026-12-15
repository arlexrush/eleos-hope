using Npgsql;

namespace EleosHope.Infrastructure.Persistence;

/// <summary>
/// PostgreSQL error classification. Only a genuine unique-violation
/// (SQLSTATE 23505) means "this inbox claim already exists"; every other
/// database failure must propagate so the message is retried instead of
/// being silently treated as a duplicate.
/// </summary>
public static class PostgresErrors
{
    public const string UniqueViolationSqlState = "23505";

    public static bool IsUniqueViolation(Exception exception)
    {
        for (var current = exception; current is not null; current = current.InnerException)
        {
            if (current is PostgresException { SqlState: UniqueViolationSqlState })
                return true;
        }
        return false;
    }
}
