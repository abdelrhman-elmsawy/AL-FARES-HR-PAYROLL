using Npgsql;

namespace AlFares.Api.Data;

public static class PostgresErrorHelper
{
    public static bool HasError(
        Exception exception,
        string sqlState,
        string? constraintName = null)
    {
        ArgumentNullException.ThrowIfNull(exception);

        for (Exception? current = exception; current is not null; current = current.InnerException)
        {
            if (current is not PostgresException postgresException
                || postgresException.SqlState != sqlState)
            {
                continue;
            }

            if (constraintName is null
                || string.Equals(postgresException.ConstraintName, constraintName, StringComparison.Ordinal))
            {
                return true;
            }
        }

        return false;
    }
}
