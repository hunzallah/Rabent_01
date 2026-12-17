using Microsoft.Data.SqlClient;

namespace Rabbent.Api.Helpers;

public static class SqlErrors
{
    public static bool IsDeadlock(Exception exception) => Find(exception, sql => sql.Number == 1205);

    public static bool IsUniqueViolation(Exception exception, string indexName) =>
        Find(exception, sql => sql.Number is 2601 or 2627 && sql.Message.Contains(indexName, StringComparison.OrdinalIgnoreCase));

    private static bool Find(Exception? exception, Func<SqlException, bool> match)
    {
        for (; exception is not null; exception = exception.InnerException)
            if (exception is SqlException sql && match(sql)) return true;
        return false;
    }
}
