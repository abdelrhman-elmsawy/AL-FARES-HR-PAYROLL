using Microsoft.EntityFrameworkCore.Storage;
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

    public static async Task SafeRollbackAsync(IDbContextTransaction transaction)
    {
        ArgumentNullException.ThrowIfNull(transaction);

        try
        {
            // A serialization failure may already have aborted/completed the transaction
            // at COMMIT. Do not let a second rollback exception mask the original 40001.
            await transaction.RollbackAsync(CancellationToken.None);
        }
        catch (InvalidOperationException)
        {
            // Npgsql has already completed the transaction.
        }
        catch (Exception exception) when (
            HasError(exception, "25P01") || HasError(exception, "25P02"))
        {
            // PostgreSQL reports no active transaction or an already-failed transaction.
        }
    }
}
